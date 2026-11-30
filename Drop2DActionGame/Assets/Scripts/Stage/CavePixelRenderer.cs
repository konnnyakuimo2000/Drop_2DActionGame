using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;
using Use = Drop.CaveRandom.Use;

namespace Drop
{
    // 洞窟の見た目を 1 ピクセルずつ描く(32 ピクセルで 1 マス)。当たり判定は StageGenerator の Tilemap のまま
    // 岩の形はマスの境目をなめらかにしてノイズで崩し、地表の苔や熾火、垂れ下がる苔、鉱石の粒、奥の壁を描く
    // 模様の乱数は CaveRandom を使う(座標とステージのシード値で決まるので、どの区画から描いても絵がつながる)
    // カメラのまわりの区画(16×16 マス)だけを別のスレッドで作って表示し、離れた区画は捨てる
    // 地形が壊れたら(Carve)、まわりの狭い範囲だけを別のスレッドで描き直し、表示中の区画の絵に重ねる
    public class CavePixelRenderer : MonoBehaviour
    {
        public const int PixelsPerUnit = 32;

        // 生成した洞窟の、絵を描くのに要る情報(作ったあとは変えない。壊れたときは写しを作って差し替える)
        public class Snapshot
        {
            public int XMin, YMin, Width, Height;
            public bool[] Solid;
            public int SafeHalfWidth, TerrainEnd, Seed;
            // この値(中央からのマス数)以上の外側は、壊れない岩盤(見た目を変える)。外枠も岩盤
            public int BedrockFrom;
            // 裏ボスの部屋(中の空間)。そのまわりの壁・床は、壊れない岩盤の見た目
            public bool HasSecret;
            public RectInt Secret;
            public BiomePalette[] Palettes;
            // 模様の乱数の鍵(CaveRandom.Keys(Seed))
            public uint[] Keys;

            public Snapshot WithSolid(bool[] solid) => new Snapshot
            {
                XMin = XMin, YMin = YMin, Width = Width, Height = Height, Solid = solid,
                SafeHalfWidth = SafeHalfWidth, TerrainEnd = TerrainEnd, BedrockFrom = BedrockFrom, HasSecret = HasSecret, Secret = Secret, Seed = Seed, Palettes = Palettes, Keys = Keys,
            };
        }

        private class Chunk
        {
            public GameObject Root;
            public Texture2D Back, Front, Glow;
            public Task<Pixels> Job;
            // 作り始めたときの地形の版(作っている間に壊れたら、その場所を描き直す)
            public int JobVersion;
            // 作るのに失敗した(作り直さない)
            public bool Failed;
        }

        private class Pixels
        {
            public Color32[] Back, Front, Glow;
            public bool HasGlow;
        }

        // 描き直し中の範囲(ピクセル)
        private class RegionJob
        {
            public RectInt Rect;
            public Task<Pixels> Job;
        }

        [SerializeField] private int chunkUnits = 16;
        // 見えている範囲からこれだけ(マス)外まで、先に作っておく
        [SerializeField] private float loadMargin = 10f;
        // これより(マス)離れた区画は捨てる
        [SerializeField] private float unloadMargin = 20f;
        // 同時に作る区画の数の上限。CPU のコア数が少なければ、それに合わせて減らす
        [SerializeField, Min(1)] private int maxJobs = 6;
        [SerializeField, Min(1)] private int uploadsPerFrame = 2;
        // プレイヤーが一度にこれより(マス)動いたら(復活など)、行き先をその場で作る
        [SerializeField] private float jumpDistance = 8f;
        [SerializeField] private Material litMaterial;

        private readonly Dictionary<Vector2Int, Chunk> chunks = new Dictionary<Vector2Int, Chunk>();
        private readonly List<Vector2Int> keyBuffer = new List<Vector2Int>();
        private readonly List<Vector2Int> removeList = new List<Vector2Int>();
        // 地形が壊れた記録(版, 描き直す範囲)と、まだ描き直していない範囲
        private readonly List<(int version, RectInt rect)> carveLog = new List<(int, RectInt)>();
        private readonly List<RectInt> dirty = new List<RectInt>();
        private RegionJob regionJob;
        private Snapshot snapshot;
        private int version;
        private Vector2 lastCamera, lastPlayer;
        private bool hasLastPlayer;

        public void SetMaterial(Material material)
        {
            if (material != null) litMaterial = material;
        }

        // 新しい洞窟に切り替える。前の区画はすべて捨てる
        public void Rebuild(Snapshot s)
        {
            Clear();
            // 模様の鍵がなければ、シード値から作る
            if (s != null && s.Keys == null) s.Keys = CaveRandom.Keys(s.Seed);
            snapshot = s;
            version++;
            carveLog.Clear();
            dirty.Clear();
            regionJob = null;
            hasLastPlayer = false;
        }

        // 中心のまわりの区画を、すぐに作って表示する(読み込み中や、プレイヤーが飛んだときに呼ぶ)
        public void WarmUp(Vector2 center, Vector2 halfSize)
        {
            if (snapshot == null) return;
            var waits = new List<(Vector2Int, Chunk)>();
            foreach (var key in KeysIn(center - halfSize, center + halfSize))
            {
                if (chunks.TryGetValue(key, out var existing))
                {
                    // 作っている途中のものは、できるのを待つ
                    if (existing.Root == null && existing.Job != null) waits.Add((key, existing));
                    continue;
                }
                var chunk = new Chunk();
                StartJob(key, chunk);
                chunks[key] = chunk;
                waits.Add((key, chunk));
            }
            foreach (var (key, chunk) in waits) Finish(key, chunk);
        }

        // 地形が壊れた。cells は空いたマス、rect はその範囲(マス)。見た目はあとで描き直す
        public void Carve(IReadOnlyList<Vector2Int> cells, RectInt rect)
        {
            if (snapshot == null || cells == null || cells.Count == 0) return;
            // 別のスレッドが読んでいる情報は変えず、写しを作って差し替える
            var solid = (bool[])snapshot.Solid.Clone();
            foreach (var c in cells)
            {
                int ix = c.x - snapshot.XMin, iy = c.y - snapshot.YMin;
                if (ix >= 0 && iy >= 0 && ix < snapshot.Width && iy < snapshot.Height) solid[iy * snapshot.Width + ix] = false;
            }
            snapshot = snapshot.WithSolid(solid);
            version++;
            // マスの形はとなりのマスまで、苔や垂れ苔は数ピクセル先まで変わるので、2 マス広く描き直す
            var pixelRect = new RectInt((rect.xMin - 2) * PixelsPerUnit, (rect.yMin - 2) * PixelsPerUnit,
                (rect.width + 4) * PixelsPerUnit, (rect.height + 4) * PixelsPerUnit);
            carveLog.Add((version, pixelRect));
            if (carveLog.Count > 128) carveLog.RemoveAt(0);
            AddDirty(pixelRect);
        }

        private void AddDirty(RectInt rect)
        {
            // 重なる範囲はまとめる
            for (int i = dirty.Count - 1; i >= 0; i--)
            {
                if (!dirty[i].Overlaps(rect)) continue;
                rect = Union(rect, dirty[i]);
                dirty.RemoveAt(i);
            }
            dirty.Add(rect);
        }

        private void OnDestroy() => Clear();

        private void LateUpdate()
        {
            if (snapshot == null) return;
            UpdateRegions();
            var cam = Camera.main;
            if (cam == null) return;
            var view = new Vector2(cam.orthographicSize * cam.aspect, cam.orthographicSize);
            Vector2 c = cam.transform.position;

            // プレイヤーが一度に大きく動いたら(復活など)、カメラが着く前に行き先の見える区画を作っておく
            var player = PlayerController.Current;
            if (player != null)
            {
                Vector2 p = player.transform.position;
                if (hasLastPlayer && (p - lastPlayer).sqrMagnitude > jumpDistance * jumpDistance) WarmUp(p, view + Vector2.one * 2f);
                lastPlayer = p;
                hasLastPlayer = true;
            }

            // カメラがほぼ止まっているのに、見える所がまだ空いていたら、その場で埋める
            float speed = (c - lastCamera).magnitude / Mathf.Max(Time.unscaledDeltaTime, 0.001f);
            lastCamera = c;
            if (speed < 2f && HasHole(c - view, c + view)) WarmUp(c, view);

            // 見えている範囲のまわりを、別のスレッドで作る(近い区画から)
            int running = 0;
            foreach (var chunk in chunks.Values)
                if (chunk.Job != null && !chunk.Job.IsCompleted) running++;
            int limit = Mathf.Clamp(SystemInfo.processorCount - 2, 1, maxJobs);
            var margin = view + Vector2.one * loadMargin;
            foreach (var key in KeysIn(c - margin, c + margin))
            {
                if (running >= limit) break;
                if (chunks.ContainsKey(key)) continue;
                var chunk = new Chunk();
                StartJob(key, chunk);
                chunks[key] = chunk;
                running++;
            }

            // できた区画を表示する(1 フレームに少しずつ)
            int uploads = 0;
            foreach (var pair in chunks)
            {
                if (uploads >= uploadsPerFrame) break;
                var chunk = pair.Value;
                if (chunk.Job == null || !chunk.Job.IsCompleted) continue;
                Finish(pair.Key, chunk);
                uploads++;
            }

            // 遠い区画を捨てる
            removeList.Clear();
            var far = view + Vector2.one * unloadMargin;
            var keep = new Rect(c - far, far * 2f);
            foreach (var pair in chunks)
            {
                var r = new Rect(pair.Key.x * chunkUnits, pair.Key.y * chunkUnits, chunkUnits, chunkUnits);
                if (!keep.Overlaps(r) && (pair.Value.Job == null || pair.Value.Job.IsCompleted)) removeList.Add(pair.Key);
            }
            foreach (var key in removeList)
            {
                Release(chunks[key]);
                chunks.Remove(key);
            }
        }

        private void StartJob(Vector2Int key, Chunk chunk)
        {
            var s = snapshot;
            int n = chunkUnits * PixelsPerUnit;
            chunk.JobVersion = version;
            chunk.Job = Task.Run(() => BuildRegion(s, key.x * n, key.y * n, n, n));
        }

        // できた区画を表示する(できていなければ待つ)。失敗したものは作り直さない
        private void Finish(Vector2Int key, Chunk chunk)
        {
            var job = chunk.Job;
            chunk.Job = null;
            Pixels pixels;
            try
            {
                pixels = job.Result;
            }
            catch (AggregateException e)
            {
                chunk.Failed = true;
                Debug.LogException(e.InnerException ?? e);
                return;
            }
            Upload(key, chunk, pixels);
            // 作っている間に壊れた場所は、描き直す
            var chunkRect = ChunkPixelRect(key);
            foreach (var (v, rect) in carveLog)
                if (v > chunk.JobVersion && rect.Overlaps(chunkRect)) AddDirty(rect);
        }

        // ---------- 壊れた範囲の描き直し ----------

        private void UpdateRegions()
        {
            if (regionJob != null)
            {
                if (!regionJob.Job.IsCompleted) return;
                var done = regionJob;
                regionJob = null;
                try
                {
                    ApplyRegion(done.Rect, done.Job.Result);
                }
                catch (AggregateException e)
                {
                    Debug.LogException(e.InnerException ?? e);
                }
            }
            if (dirty.Count == 0) return;
            var rect = dirty[0];
            dirty.RemoveAt(0);
            // 表示中の区画にかからない範囲は、描き直さなくてよい(あとで区画を作るときに新しい地形で作られる)
            if (!TouchesShownChunk(rect)) return;
            var s = snapshot;
            regionJob = new RegionJob { Rect = rect, Job = Task.Run(() => BuildRegion(s, rect.x, rect.y, rect.width, rect.height)) };
        }

        private bool TouchesShownChunk(RectInt rect)
        {
            int n = chunkUnits * PixelsPerUnit;
            for (int cy = FloorDiv(rect.yMin, n); cy <= FloorDiv(rect.yMax - 1, n); cy++)
                for (int cx = FloorDiv(rect.xMin, n); cx <= FloorDiv(rect.xMax - 1, n); cx++)
                    if (chunks.TryGetValue(new Vector2Int(cx, cy), out var chunk) && chunk.Root != null) return true;
            return false;
        }

        // 描き直した絵を、重なる区画の絵へ GPU 上で写す(区画の絵は読み書きできない設定なので、CopyTexture を使う)
        private void ApplyRegion(RectInt rect, Pixels p)
        {
            int n = chunkUnits * PixelsPerUnit;
            Texture2D back = null, front = null, glow = null;
            try
            {
                back = Temp(p.Back, rect);
                front = Temp(p.Front, rect);
                if (p.HasGlow) glow = Temp(p.Glow, rect);
                for (int cy = FloorDiv(rect.yMin, n); cy <= FloorDiv(rect.yMax - 1, n); cy++)
                    for (int cx = FloorDiv(rect.xMin, n); cx <= FloorDiv(rect.xMax - 1, n); cx++)
                    {
                        var key = new Vector2Int(cx, cy);
                        if (!chunks.TryGetValue(key, out var chunk) || chunk.Root == null) continue;
                        var chunkRect = ChunkPixelRect(key);
                        int x0 = Mathf.Max(rect.xMin, chunkRect.xMin), x1 = Mathf.Min(rect.xMax, chunkRect.xMax);
                        int y0 = Mathf.Max(rect.yMin, chunkRect.yMin), y1 = Mathf.Min(rect.yMax, chunkRect.yMax);
                        if (x1 <= x0 || y1 <= y0) continue;
                        int sx = x0 - rect.xMin, sy = y0 - rect.yMin, dx = x0 - chunkRect.xMin, dy = y0 - chunkRect.yMin, w = x1 - x0, h = y1 - y0;
                        Graphics.CopyTexture(back, 0, 0, sx, sy, w, h, chunk.Back, 0, 0, dx, dy);
                        Graphics.CopyTexture(front, 0, 0, sx, sy, w, h, chunk.Front, 0, 0, dx, dy);
                        // 光る粒: 新しく光るものがあれば光の層を作る。前に光っていた所を消すため、層があれば必ず写す
                        if (chunk.Glow == null && glow != null)
                            chunk.Glow = Layer(chunk.Root.transform, "Glow", ClearPixels(n), n, 1, Lighting.Unlit);
                        if (chunk.Glow != null)
                        {
                            if (glow == null) glow = Temp(new Color32[rect.width * rect.height], rect);
                            Graphics.CopyTexture(glow, 0, 0, sx, sy, w, h, chunk.Glow, 0, 0, dx, dy);
                        }
                    }
            }
            finally
            {
                if (back != null) Destroy(back);
                if (front != null) Destroy(front);
                if (glow != null) Destroy(glow);
            }
        }

        private static Texture2D Temp(Color32[] pixels, RectInt rect)
        {
            var tex = new Texture2D(rect.width, rect.height, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, hideFlags = HideFlags.DontSave };
            tex.SetPixels32(pixels);
            tex.Apply(false);
            return tex;
        }

        private static Color32[] ClearPixels(int n) => new Color32[n * n];

        private RectInt ChunkPixelRect(Vector2Int key)
        {
            int n = chunkUnits * PixelsPerUnit;
            return new RectInt(key.x * n, key.y * n, n, n);
        }

        private static int FloorDiv(int a, int b) => a >= 0 ? a / b : -((-a + b - 1) / b);

        private static RectInt Union(RectInt a, RectInt b)
        {
            int x0 = Mathf.Min(a.xMin, b.xMin), y0 = Mathf.Min(a.yMin, b.yMin);
            int x1 = Mathf.Max(a.xMax, b.xMax), y1 = Mathf.Max(a.yMax, b.yMax);
            return new RectInt(x0, y0, x1 - x0, y1 - y0);
        }

        // ---------- 区画の管理 ----------

        // 範囲にかかる区画の番号の範囲(洞窟の外は除く)
        private void GridRange(Vector2 min, Vector2 max, out int x0, out int x1, out int y0, out int y1)
        {
            x0 = Mathf.Max(Mathf.FloorToInt(min.x / chunkUnits), Mathf.FloorToInt((float)snapshot.XMin / chunkUnits));
            x1 = Mathf.Min(Mathf.FloorToInt(max.x / chunkUnits), Mathf.FloorToInt((float)(snapshot.XMin + snapshot.Width) / chunkUnits));
            y0 = Mathf.Max(Mathf.FloorToInt(min.y / chunkUnits), Mathf.FloorToInt((float)snapshot.YMin / chunkUnits));
            y1 = Mathf.Min(Mathf.FloorToInt(max.y / chunkUnits), Mathf.FloorToInt((float)(snapshot.YMin + snapshot.Height) / chunkUnits));
        }

        // 範囲にかかる区画を、中心に近い順に並べて返す(使い回しのリスト)
        private List<Vector2Int> KeysIn(Vector2 min, Vector2 max)
        {
            GridRange(min, max, out int x0, out int x1, out int y0, out int y1);
            keyBuffer.Clear();
            for (int y = y0; y <= y1; y++)
                for (int x = x0; x <= x1; x++)
                    keyBuffer.Add(new Vector2Int(x, y));
            // 区画の中心どうしで比べる
            var center = (min + max) * 0.5f / chunkUnits - new Vector2(0.5f, 0.5f);
            keyBuffer.Sort((a, b) => (a - center).sqrMagnitude.CompareTo((b - center).sqrMagnitude));
            return keyBuffer;
        }

        // 範囲の中に、まだ表示していない区画があるか
        private bool HasHole(Vector2 min, Vector2 max)
        {
            GridRange(min, max, out int x0, out int x1, out int y0, out int y1);
            for (int y = y0; y <= y1; y++)
                for (int x = x0; x <= x1; x++)
                    if (!chunks.TryGetValue(new Vector2Int(x, y), out var chunk) || (chunk.Root == null && !chunk.Failed)) return true;
            return false;
        }

        private void Upload(Vector2Int key, Chunk chunk, Pixels p)
        {
            int n = chunkUnits * PixelsPerUnit;
            var root = new GameObject($"CaveChunk {key.x},{key.y}");
            root.transform.SetParent(transform, false);
            root.transform.position = new Vector3(key.x * chunkUnits, key.y * chunkUnits, 0f);
            if (!Application.isPlaying) root.hideFlags = HideFlags.DontSave;
            chunk.Root = root;
            chunk.Back = Layer(root.transform, "Back", p.Back, n, -50, litMaterial);
            chunk.Front = Layer(root.transform, "Front", p.Front, n, 0, litMaterial);
            if (p.HasGlow) chunk.Glow = Layer(root.transform, "Glow", p.Glow, n, 1, Lighting.Unlit);
        }

        private static Texture2D Layer(Transform parent, string name, Color32[] pixels, int n, int order, Material material)
        {
            var tex = new Texture2D(n, n, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.DontSave, name = name };
            tex.SetPixels32(pixels);
            tex.Apply(false, true);
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var sr = go.AddComponent<SpriteRenderer>();
            var sprite = Sprite.Create(tex, new Rect(0, 0, n, n), Vector2.zero, PixelsPerUnit, 0, SpriteMeshType.FullRect);
            sprite.hideFlags = HideFlags.DontSave;
            sr.sprite = sprite;
            sr.sortingOrder = order;
            if (material != null) sr.sharedMaterial = material;
            return tex;
        }

        private void Clear()
        {
            foreach (var chunk in chunks.Values) Release(chunk);
            chunks.Clear();
        }

        private static void Release(Chunk chunk)
        {
            void Kill(UnityEngine.Object o)
            {
                if (o == null) return;
                if (Application.isPlaying) Destroy(o);
                else DestroyImmediate(o);
            }
            if (chunk.Root != null)
            {
                foreach (var sr in chunk.Root.GetComponentsInChildren<SpriteRenderer>()) Kill(sr.sprite);
                Kill(chunk.Root);
            }
            Kill(chunk.Back);
            Kill(chunk.Front);
            Kill(chunk.Glow);
        }

        // ---------- ここから下は別のスレッドで動く(Unity の機能は使わない) ----------

        private const int Margin = 7;

        // 洞窟の絵のうち、左下が (px0, py0) ピクセル、大きさが w×h の範囲を描く。同じ場所はいつ描いても同じ絵になる
        private static Pixels BuildRegion(Snapshot s, int px0, int py0, int w, int h)
        {
            int pw = w + Margin * 2, ph = h + Margin * 2;
            int gx0 = px0 - Margin, gy0 = py0 - Margin;

            // 余白つきで、ピクセルごとの「岩か」を決める
            var solid = new bool[pw * ph];
            for (int y = 0; y < ph; y++)
                for (int x = 0; x < pw; x++)
                    solid[y * pw + x] = IsRock(s, gx0 + x, gy0 + y);

            // 上下に何ピクセル続いているか(地表・天井・垂れ苔に使う)
            var airAbove = new byte[pw * ph];   // 岩: 上の空気までの距離 / 空気: 0
            var solidBelow = new byte[pw * ph]; // 空気: 下の岩までの距離 / 岩: 0
            var solidAbove = new byte[pw * ph]; // 空気: 上の岩までの距離
            var airBelow = new byte[pw * ph];   // 岩: 下の空気までの距離
            for (int x = 0; x < pw; x++)
            {
                byte run = 7;
                for (int y = ph - 1; y >= 0; y--)
                {
                    int i = y * pw + x;
                    run = solid[i] ? (byte)Math.Min(run + 1, 30) : (byte)0;
                    airAbove[i] = solid[i] ? run : (byte)0;
                }
                run = 7;
                for (int y = ph - 1; y >= 0; y--)
                {
                    int i = y * pw + x;
                    run = solid[i] ? (byte)0 : (byte)Math.Min(run + 1, 30);
                    solidAbove[i] = solid[i] ? (byte)0 : run;
                }
                run = 7;
                for (int y = 0; y < ph; y++)
                {
                    int i = y * pw + x;
                    run = solid[i] ? (byte)0 : (byte)Math.Min(run + 1, 30);
                    solidBelow[i] = solid[i] ? (byte)0 : run;
                }
                run = 7;
                for (int y = 0; y < ph; y++)
                {
                    int i = y * pw + x;
                    run = solid[i] ? (byte)Math.Min(run + 1, 30) : (byte)0;
                    airBelow[i] = solid[i] ? run : (byte)0;
                }
            }

            // 地表の外皮の厚さは、列ごとに決める
            var crustDepth = new int[w];
            for (int x = 0; x < w; x++)
            {
                float wx = (px0 + x + 0.5f) / PixelsPerUnit;
                crustDepth[x] = 2 + (int)(CaveRandom.Noise(wx * 2f, 0.5f, s.Keys[(int)Use.CrustDepth]) * 3.5f);
            }

            var back = new Color32[w * h];
            var front = new Color32[w * h];
            var glow = new Color32[w * h];
            bool hasGlow = false;
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    int gx = px0 + x, gy = py0 + y;
                    int pi = (y + Margin) * pw + (x + Margin);
                    int oi = y * w + x;
                    float wx = (gx + 0.5f) / PixelsPerUnit, wy = (gy + 0.5f) / PixelsPerUnit;
                    int biome = BiomeAt(s, wx, wy, gx, gy);
                    var pal = s.Palettes[biome];

                    if (solid[pi])
                    {
                        // 岩は不透明なので、奥の壁は描かない
                        bool leftAir = !solid[pi - 1], rightAir = !solid[pi + 1];
                        front[oi] = RockColor(s.Keys, pal, biome, wx, wy, gx, gy, airAbove[pi], airBelow[pi], crustDepth[x], leftAir || rightAir, out var g);
                        // 壊れない岩盤は、石積みの見た目にして、壊せる岩と区別する
                        if (IsBedrock(s, wx, wy))
                        {
                            front[oi] = Bedrock(gx, gy, airAbove[pi], airBelow[pi], leftAir || rightAir, out g);
                        }
                        if (g.a > 0)
                        {
                            glow[oi] = g;
                            hasGlow = true;
                        }
                    }
                    else
                    {
                        back[oi] = BackColor(s.Keys, pal, wx, wy, gx, gy);
                        // 地表から生える草・苔と、天井から垂れる苔
                        var c = AirDetail(s.Keys, pal, biome, gx, gy, solidBelow[pi], solidAbove[pi], out var g);
                        front[oi] = c;
                        if (g.a > 0)
                        {
                            glow[oi] = g;
                            hasGlow = true;
                        }
                    }
                }
            }
            return new Pixels { Back = back, Front = front, Glow = glow, HasGlow = hasGlow };
        }

        // 壊れない岩盤か(ボスの巣と入口の手前、外枠)
        private static bool IsBedrock(Snapshot s, float wx, float wy)
        {
            if (s.BedrockFrom <= 0) return false;
            int cx = CaveRandom.Floor(wx), cy = CaveRandom.Floor(wy);
            if (cx <= s.XMin || cx >= s.XMin + s.Width - 1 || cy <= s.YMin || cy >= s.YMin + s.Height - 1) return true;
            if (s.HasSecret && cx >= s.Secret.xMin - 3 && cx <= s.Secret.xMax + 2 && cy >= s.Secret.yMin - 3 && cy <= s.Secret.yMax - 1) return true;
            int offset = cx >= 0 ? cx : -cx - 1;
            return offset >= s.BedrockFrom;
        }

        // 壊れない岩盤の絵: 青黒い石を、段をずらして積んだ見た目。目地は暗く、上と左の縁は明るい(面取り)。ところどころに青白い刻印が光る
        // 空気に接する縁(airAbove / airBelow / 横)は、磨かれたように明るくする
        private static Color32 Bedrock(int gx, int gy, int airAbove, int airBelow, bool sideEdge, out Color32 glow)
        {
            glow = default;
            const int brickW = 24, brickH = 12;
            int row = gy >= 0 ? gy / brickH : (gy - brickH + 1) / brickH;
            int shift = (row & 1) * (brickW / 2);
            int lx = gx + shift, ly = gy - row * brickH;
            int col = lx >= 0 ? lx / brickW : (lx - brickW + 1) / brickW;
            int cx = lx - col * brickW;

            uint h = (uint)(col * 73856093) ^ (uint)(row * 19349663);
            h ^= h >> 13; h *= 0x5bd1e995u; h ^= h >> 15;
            float tone = ((h & 255) / 255f - 0.5f) * 0.07f;

            float r = 0.15f + tone, g = 0.17f + tone, b = 0.26f + tone * 1.2f;
            bool mortar = cx == 0 || ly == 0;
            if (mortar) { r *= 0.45f; g *= 0.45f; b *= 0.55f; }
            else if (ly == brickH - 1) { r += 0.12f; g += 0.13f; b += 0.17f; }          // 上の縁は明るく
            else if (cx == 1) { r += 0.06f; g += 0.06f; b += 0.09f; }                    // 左の縁は少し明るく
            else if (ly == 1) { r *= 0.8f; g *= 0.8f; b *= 0.85f; }                      // 下の縁は少し暗く

            // 空気に接する縁を、冷たく明るく
            if (airAbove > 0 && airAbove < 4) { float k = (4 - airAbove) / 4f * 0.25f; r += k * 0.5f; g += k * 0.7f; b += k; }
            else if (airBelow > 0 && airBelow < 3) { r *= 0.75f; g *= 0.75f; b *= 0.85f; }
            if (sideEdge) { r += 0.05f; g += 0.07f; b += 0.1f; }

            // 刻印: 煉瓦の真ん中に、ときどき光る点(十字形)
            bool rune = !mortar && (h >> 20 & 15) == 0;
            int dx = cx - brickW / 2, dy = ly - brickH / 2;
            if (rune && (dx == 0 && dy >= -2 && dy <= 2 || dy == 0 && dx >= -2 && dx <= 2))
            {
                r = 0.55f; g = 0.7f; b = 1f;
                glow = new Color32(110, 150, 255, 150);
            }
            return new Color32((byte)(Math.Min(r, 1f) * 255f), (byte)(Math.Min(g, 1f) * 255f), (byte)(Math.Min(b, 1f) * 255f), 255);
        }

        // マスの中心どうしをなめらかにつなぎ、ノイズで縁を崩して、岩かどうかを決める
        private static bool IsRock(Snapshot s, int gx, int gy)
        {
            float wx = (gx + 0.5f) / PixelsPerUnit, wy = (gy + 0.5f) / PixelsPerUnit;
            float fx = wx - 0.5f, fy = wy - 0.5f;
            int x0 = CaveRandom.Floor(fx), y0 = CaveRandom.Floor(fy);
            float tx = fx - x0, ty = fy - y0;
            float a = Cell(s, x0, y0), b = Cell(s, x0 + 1, y0), c = Cell(s, x0, y0 + 1), d = Cell(s, x0 + 1, y0 + 1);
            float o = (a + (b - a) * tx) * (1f - ty) + (c + (d - c) * tx) * ty;
            if (o <= 0.001f) return false;
            if (o >= 0.999f) return true;
            float n = (CaveRandom.Noise(wx * 1.1f, wy * 1.1f, s.Keys[(int)Use.RockEdge]) - 0.5f) * 0.26f
                + (CaveRandom.Noise(wx * 3.7f, wy * 3.7f, s.Keys[(int)Use.RockEdgeFine]) - 0.5f) * 0.12f;
            return o + n > 0.5f;
        }

        private static float Cell(Snapshot s, int x, int y)
        {
            int ix = x - s.XMin, iy = y - s.YMin;
            if (ix < 0 || iy < 0 || ix >= s.Width || iy >= s.Height) return 1f;
            return s.Solid[iy * s.Width + ix] ? 1f : 0f;
        }

        // StageGenerator のバイオームの決め方と同じ形を、ピクセル単位でぼかす
        private static int BiomeAt(Snapshot s, float wx, float wy, int gx, int gy)
        {
            const float band = 3f;
            // 境目のゆらぎの幅より遠ければ、ノイズを使わずに決まる
            const float reach = band + CaveRandom.BiomeWobbleRange + 0.1f;
            bool right = wx >= 0f;
            float o = right ? wx : -wx;
            int side = right ? (int)Biome.Ember : (int)Biome.Fungal;
            int lair = right ? (int)Biome.EmberLair : (int)Biome.FungalLair;
            if (o < s.SafeHalfWidth - reach) return (int)Biome.Shrine;
            if (o > s.SafeHalfWidth + reach && o < s.TerrainEnd - reach) return side;
            if (o > s.TerrainEnd + reach) return lair;

            float of = o + CaveRandom.BiomeWobble(wx, wy, s.Keys[(int)Use.BiomeEdge]);
            int inner, outer;
            float edge;
            if (of < s.SafeHalfWidth + band)
            {
                inner = (int)Biome.Shrine;
                outer = side;
                edge = s.SafeHalfWidth;
            }
            else if (of > s.TerrainEnd - band)
            {
                inner = side;
                outer = lair;
                edge = s.TerrainEnd;
            }
            else return side;
            float t = Clamp01((of - (edge - band)) / (band * 2f));
            return CaveRandom.Value(gx, gy, s.Keys[(int)Use.BiomeDither]) < t ? outer : inner;
        }

        private static Color32 RockColor(uint[] k, BiomePalette p, int biome, float wx, float wy, int gx, int gy, int airAbove, int airBelow, int crust, bool side, out Color32 glow)
        {
            glow = default;
            float b = CaveRandom.Noise(wx * 1.6f, wy * 1.6f, k[(int)Use.RockShade]) * 0.65f
                + CaveRandom.Noise(wx * 4.2f, wy * 4.2f, k[(int)Use.RockShadeFine]) * 0.35f;
            var c = Lerp(p.deep, p.mid, SmoothStep(b));
            // 地層の筋
            if (CaveRandom.Noise(wx * 0.35f, wy * 2.4f, k[(int)Use.Strata]) > 0.74f) c = Lerp(c, p.light, 0.2f);
            float h = CaveRandom.Value(gx, gy, k[(int)Use.Grain]);
            if (h < 0.03f) c = Lerp(c, p.light, 0.55f);
            else if (h < 0.07f) c = Lerp(c, new Color32(0, 0, 0, 255), 0.18f);

            // 鉱石の粒: ところどころの鉱脈にだけ、小さくまばらに。光るのは一部の粒だけ
            if (airAbove > 5 && CaveRandom.Value(gx, gy, k[(int)Use.OreChance]) < 0.45f
                && CaveRandom.Noise(wx * 0.3f, wy * 0.3f, k[(int)Use.OreRegion]) > 0.6f
                && CaveRandom.Noise(wx * 3.2f, wy * 3.2f, k[(int)Use.OreBlob]) > 0.86f)
            {
                bool sparkle = CaveRandom.Value(gx, gy, k[(int)Use.OreSparkle]) < 0.25f;
                c = sparkle ? Lerp(p.accent, new Color32(255, 255, 255, 255), 0.45f) : Lerp(c, p.accent, 0.7f);
                if (sparkle) glow = c;
            }

            // 地表の外皮(苔・熾火・すり減った石)
            if (airAbove >= 1 && airAbove <= crust)
            {
                c = airAbove == 1 ? p.crustLight : (CaveRandom.Value(gx, gy, k[(int)Use.CrustSpeck]) < 0.2f ? p.crustLight : p.crust);
                // 熾火の地表はところどころ赤く光る
                if ((biome == (int)Biome.Ember || biome == (int)Biome.EmberLair) && CaveRandom.Value(gx, gy, k[(int)Use.EmberGlow]) < 0.18f)
                    glow = Lerp(p.crustLight, new Color32(255, 220, 120, 255), 0.3f);
            }
            else if (airAbove == crust + 1) c = Lerp(c, p.deep, 0.5f);

            // 天井の下側は暗く、左右の縁は明るく
            if (airBelow >= 1 && airBelow <= 2) c = Lerp(c, new Color32(0, 0, 0, 255), airBelow == 1 ? 0.35f : 0.18f);
            if (side) c = Lerp(c, p.light, 0.22f);
            c.a = 255;
            return c;
        }

        private static Color32 AirDetail(uint[] k, BiomePalette p, int biome, int gx, int gy, int solidBelow, int solidAbove, out Color32 glow)
        {
            glow = default;
            // 地表から生える草や苔(柱ごとに高さを決めるので、y は 0 で引く)
            if (solidBelow >= 1 && solidBelow <= 4)
            {
                float hc = CaveRandom.Value(gx, 0, k[(int)Use.Tuft]);
                int tuft = hc < 0.5f ? 1 + (int)(CaveRandom.Value(gx, 0, k[(int)Use.TuftHeight]) * 3.5f) : 0;
                if (biome == (int)Biome.Shrine) tuft = hc < 0.15f ? 1 : 0;
                if (solidBelow <= tuft)
                {
                    var c = solidBelow == tuft ? p.crustLight : p.crust;
                    if (biome == (int)Biome.Ember || biome == (int)Biome.EmberLair)
                    {
                        // 熾火の坑道では、地表の上にゆらぐ火の粉
                        if (solidBelow == tuft && CaveRandom.Value(gx, gy, k[(int)Use.EmberSpark]) < 0.25f) glow = new Color32(255, 170, 70, 255);
                    }
                    else if (solidBelow == tuft && CaveRandom.Value(gx, gy, k[(int)Use.TuftGlow]) < 0.12f) glow = p.accent;
                    return c;
                }
            }
            // 天井から垂れる苔(菌糸の洞は先が光る)。これも柱ごとに決める
            if (solidAbove >= 1 && solidAbove <= 7)
            {
                float hd = CaveRandom.Value(gx, 0, k[(int)Use.Drip]);
                float length = CaveRandom.Value(gx, 0, k[(int)Use.DripLength]);
                int drip = hd < 0.22f ? 1 + (int)(length * 6f) : 0;
                if (biome == (int)Biome.Shrine || biome == (int)Biome.Ember) drip = hd < 0.08f ? 1 + (int)(length * 2f) : 0;
                if (solidAbove <= drip)
                {
                    bool tip = solidAbove == drip;
                    var c = tip ? p.crustLight : p.crust;
                    if (tip && (biome == (int)Biome.Fungal || biome == (int)Biome.FungalLair)) glow = Lerp(p.crustLight, new Color32(255, 255, 255, 255), 0.3f);
                    return c;
                }
            }
            return default;
        }

        private static Color32 BackColor(uint[] k, BiomePalette p, float wx, float wy, int gx, int gy)
        {
            var deep = Lerp(p.deep, new Color32(0, 0, 0, 255), 0.55f);
            var mid = Lerp(p.mid, new Color32(0, 0, 0, 255), 0.6f);
            float b = CaveRandom.Noise(wx * 0.9f, wy * 0.9f, k[(int)Use.BackShade]) * 0.7f
                + CaveRandom.Noise(wx * 3f, wy * 3f, k[(int)Use.BackShadeFine]) * 0.3f;
            var c = Lerp(deep, mid, SmoothStep(b));
            // 奥の壁の割れ目
            if (CaveRandom.Noise(wx * 5f, wy * 0.7f, k[(int)Use.BackCrack]) > 0.78f) c = Lerp(c, new Color32(0, 0, 0, 255), 0.35f);
            if (CaveRandom.Value(gx, gy, k[(int)Use.BackSpeck]) < 0.02f) c = Lerp(c, p.light, 0.15f);
            c.a = 255;
            return c;
        }

        // ---------- 数の部品 ----------

        private static float SmoothStep(float t)
        {
            t = Clamp01(t);
            return t * t * (3f - 2f * t);
        }

        private static float Clamp01(float t) => t < 0f ? 0f : t > 1f ? 1f : t;

        private static Color32 Lerp(Color32 a, Color32 b, float t)
        {
            t = Clamp01(t);
            return new Color32((byte)(a.r + (b.r - a.r) * t), (byte)(a.g + (b.g - a.g) * t), (byte)(a.b + (b.b - a.b) * t), (byte)(a.a + (b.a - a.a) * t));
        }
    }
}
