using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;

namespace Drop
{
    // 洞窟の見た目を 1 ピクセルずつ描く(32 ピクセルで 1 マス)。当たり判定は StageGenerator の Tilemap のまま
    // 岩の形はマスの境目をなめらかにしてノイズで崩し、地表の苔や熾火、垂れ下がる苔、鉱石の粒、奥の壁を描く
    // カメラのまわりの区画(16×16 マス)だけを別のスレッドで作って表示し、離れた区画は捨てる
    public class CavePixelRenderer : MonoBehaviour
    {
        public const int PixelsPerUnit = 32;

        // 生成した洞窟の、絵を描くのに要る情報(作ったあとは変えない)
        public class Snapshot
        {
            public int XMin, YMin, Width, Height;
            public bool[] Solid;
            public int SafeHalfWidth, TerrainEnd, Seed;
            public BiomePalette[] Palettes;
        }

        private class Chunk
        {
            public GameObject Root;
            public Texture2D Back, Front, Glow;
            public Task<Pixels> Job;
            // 作るのに失敗した(作り直さない)
            public bool Failed;
        }

        private class Pixels
        {
            public Color32[] Back, Front, Glow;
            public bool HasGlow;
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
        private Snapshot snapshot;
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
            snapshot = s;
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
                var chunk = new Chunk { Job = StartJob(key) };
                chunks[key] = chunk;
                waits.Add((key, chunk));
            }
            foreach (var (key, chunk) in waits) Finish(key, chunk);
        }

        private void OnDestroy() => Clear();

        private void LateUpdate()
        {
            if (snapshot == null) return;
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
                chunks[key] = new Chunk { Job = StartJob(key) };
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

        private Task<Pixels> StartJob(Vector2Int key)
        {
            var s = snapshot;
            int units = chunkUnits;
            return Task.Run(() => Build(s, key.x, key.y, units));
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
        }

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

        private static Pixels Build(Snapshot s, int cx, int cy, int chunkUnits)
        {
            int n = chunkUnits * PixelsPerUnit;
            int pn = n + Margin * 2;
            int gx0 = cx * n - Margin, gy0 = cy * n - Margin;

            // 余白つきで、ピクセルごとの「岩か」を決める
            var solid = new bool[pn * pn];
            for (int y = 0; y < pn; y++)
                for (int x = 0; x < pn; x++)
                    solid[y * pn + x] = IsRock(s, gx0 + x, gy0 + y);

            // 上下に何ピクセル続いているか(地表・天井・垂れ苔に使う)
            var airAbove = new byte[pn * pn];   // 岩: 上の空気までの距離 / 空気: 0
            var solidBelow = new byte[pn * pn]; // 空気: 下の岩までの距離 / 岩: 0
            var solidAbove = new byte[pn * pn]; // 空気: 上の岩までの距離
            var airBelow = new byte[pn * pn];   // 岩: 下の空気までの距離
            for (int x = 0; x < pn; x++)
            {
                byte run = 7;
                for (int y = pn - 1; y >= 0; y--)
                {
                    int i = y * pn + x;
                    run = solid[i] ? (byte)Math.Min(run + 1, 30) : (byte)0;
                    airAbove[i] = solid[i] ? run : (byte)0;
                }
                run = 7;
                for (int y = pn - 1; y >= 0; y--)
                {
                    int i = y * pn + x;
                    run = solid[i] ? (byte)0 : (byte)Math.Min(run + 1, 30);
                    solidAbove[i] = solid[i] ? (byte)0 : run;
                }
                run = 7;
                for (int y = 0; y < pn; y++)
                {
                    int i = y * pn + x;
                    run = solid[i] ? (byte)0 : (byte)Math.Min(run + 1, 30);
                    solidBelow[i] = solid[i] ? (byte)0 : run;
                }
                run = 7;
                for (int y = 0; y < pn; y++)
                {
                    int i = y * pn + x;
                    run = solid[i] ? (byte)Math.Min(run + 1, 30) : (byte)0;
                    airBelow[i] = solid[i] ? run : (byte)0;
                }
            }

            // 地表の外皮の厚さは、列ごとに決める
            var crustDepth = new int[n];
            for (int x = 0; x < n; x++)
            {
                float wx = (gx0 + Margin + x + 0.5f) / PixelsPerUnit;
                crustDepth[x] = 2 + (int)(Noise(wx * 2f, 0.5f, 31) * 3.5f);
            }

            var back = new Color32[n * n];
            var front = new Color32[n * n];
            var glow = new Color32[n * n];
            bool hasGlow = false;
            for (int y = 0; y < n; y++)
            {
                for (int x = 0; x < n; x++)
                {
                    int gx = gx0 + Margin + x, gy = gy0 + Margin + y;
                    int pi = (y + Margin) * pn + (x + Margin);
                    int oi = y * n + x;
                    float wx = (gx + 0.5f) / PixelsPerUnit, wy = (gy + 0.5f) / PixelsPerUnit;
                    int biome = BiomeAt(s, wx, wy, gx, gy);
                    var pal = s.Palettes[biome];

                    if (solid[pi])
                    {
                        // 岩は不透明なので、奥の壁は描かない
                        bool leftAir = !solid[pi - 1], rightAir = !solid[pi + 1];
                        front[oi] = RockColor(pal, biome, wx, wy, gx, gy, airAbove[pi], airBelow[pi], crustDepth[x], leftAir || rightAir, out var g);
                        if (g.a > 0)
                        {
                            glow[oi] = g;
                            hasGlow = true;
                        }
                    }
                    else
                    {
                        back[oi] = BackColor(pal, wx, wy, gx, gy);
                        // 地表から生える草・苔と、天井から垂れる苔
                        var c = AirDetail(pal, biome, gx, gy, solidBelow[pi], solidAbove[pi], out var g);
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

        // マスの中心どうしをなめらかにつなぎ、ノイズで縁を崩して、岩かどうかを決める
        private static bool IsRock(Snapshot s, int gx, int gy)
        {
            float wx = (gx + 0.5f) / PixelsPerUnit, wy = (gy + 0.5f) / PixelsPerUnit;
            float fx = wx - 0.5f, fy = wy - 0.5f;
            int x0 = Floor(fx), y0 = Floor(fy);
            float tx = fx - x0, ty = fy - y0;
            float a = Cell(s, x0, y0), b = Cell(s, x0 + 1, y0), c = Cell(s, x0, y0 + 1), d = Cell(s, x0 + 1, y0 + 1);
            float o = (a + (b - a) * tx) * (1f - ty) + (c + (d - c) * tx) * ty;
            if (o <= 0.001f) return false;
            if (o >= 0.999f) return true;
            float n = (Noise(wx * 1.1f, wy * 1.1f, s.Seed) - 0.5f) * 0.26f + (Noise(wx * 3.7f, wy * 3.7f, s.Seed + 7) - 0.5f) * 0.12f;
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
            // 境目のゆらぎの幅(±3.5)より遠ければ、ノイズを使わずに決まる
            const float reach = band + 3.6f;
            bool right = wx >= 0f;
            float o = right ? wx : -wx;
            int side = right ? (int)Biome.Ember : (int)Biome.Fungal;
            int lair = right ? (int)Biome.EmberLair : (int)Biome.FungalLair;
            if (o < s.SafeHalfWidth - reach) return (int)Biome.Shrine;
            if (o > s.SafeHalfWidth + reach && o < s.TerrainEnd - reach) return side;
            if (o > s.TerrainEnd + reach) return lair;

            float wobble = (Noise(wy * 0.15f + (right ? 17.3f : 0f), wx * 0.05f, 3) - 0.5f) * 7f;
            float of = o + wobble;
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
            return Hash(gx, gy, 91) < t ? outer : inner;
        }

        private static Color32 RockColor(BiomePalette p, int biome, float wx, float wy, int gx, int gy, int airAbove, int airBelow, int crust, bool side, out Color32 glow)
        {
            glow = default;
            float b = Noise(wx * 1.6f, wy * 1.6f, 11) * 0.65f + Noise(wx * 4.2f, wy * 4.2f, 12) * 0.35f;
            var c = Lerp(p.deep, p.mid, SmoothStep(b));
            // 地層の筋
            if (Noise(wx * 0.35f, wy * 2.4f, 13) > 0.74f) c = Lerp(c, p.light, 0.2f);
            float h = Hash(gx, gy, 17);
            if (h < 0.03f) c = Lerp(c, p.light, 0.55f);
            else if (h < 0.07f) c = Lerp(c, new Color32(0, 0, 0, 255), 0.18f);

            // 鉱石の粒: ところどころの鉱脈にだけ、小さくまばらに。光るのは一部の粒だけ
            if (airAbove > 5 && Hash(gx, gy, 23) < 0.45f && Noise(wx * 0.3f + 9f, wy * 0.3f, 97) > 0.6f
                && Noise(wx * 3.2f + 40f, wy * 3.2f + 40f, 19) > 0.86f)
            {
                bool sparkle = Hash(gx, gy, 29) < 0.25f;
                c = sparkle ? Lerp(p.accent, new Color32(255, 255, 255, 255), 0.45f) : Lerp(c, p.accent, 0.7f);
                if (sparkle) glow = c;
            }

            // 地表の外皮(苔・熾火・すり減った石)
            if (airAbove >= 1 && airAbove <= crust)
            {
                c = airAbove == 1 ? p.crustLight : (Hash(gx, gy, 37) < 0.2f ? p.crustLight : p.crust);
                // 熾火の地表はところどころ赤く光る
                if ((biome == (int)Biome.Ember || biome == (int)Biome.EmberLair) && Hash(gx, gy, 41) < 0.18f)
                    glow = Lerp(p.crustLight, new Color32(255, 220, 120, 255), 0.3f);
            }
            else if (airAbove == crust + 1) c = Lerp(c, p.deep, 0.5f);

            // 天井の下側は暗く、左右の縁は明るく
            if (airBelow >= 1 && airBelow <= 2) c = Lerp(c, new Color32(0, 0, 0, 255), airBelow == 1 ? 0.35f : 0.18f);
            if (side) c = Lerp(c, p.light, 0.22f);
            c.a = 255;
            return c;
        }

        private static Color32 AirDetail(BiomePalette p, int biome, int gx, int gy, int solidBelow, int solidAbove, out Color32 glow)
        {
            glow = default;
            // 地表から生える草や苔(柱ごとに高さを決める)
            if (solidBelow >= 1 && solidBelow <= 4)
            {
                float hc = Hash(gx, 7, 43);
                int tuft = hc < 0.5f ? 1 + (int)(Hash(gx, 9, 47) * 3.5f) : 0;
                if (biome == (int)Biome.Shrine) tuft = hc < 0.15f ? 1 : 0;
                if (solidBelow <= tuft)
                {
                    var c = solidBelow == tuft ? p.crustLight : p.crust;
                    if (biome == (int)Biome.Ember || biome == (int)Biome.EmberLair)
                    {
                        // 熾火の坑道では、地表の上にゆらぐ火の粉
                        if (solidBelow == tuft && Hash(gx, gy, 53) < 0.25f) glow = new Color32(255, 170, 70, 255);
                    }
                    else if (solidBelow == tuft && Hash(gx, gy, 59) < 0.12f) glow = p.accent;
                    return c;
                }
            }
            // 天井から垂れる苔(菌糸の洞は先が光る)
            if (solidAbove >= 1 && solidAbove <= 7)
            {
                float hd = Hash(gx, 21, 61);
                int drip = hd < 0.22f ? 1 + (int)(Hash(gx, 23, 67) * 6f) : 0;
                if (biome == (int)Biome.Shrine || biome == (int)Biome.Ember) drip = hd < 0.08f ? 1 + (int)(Hash(gx, 23, 67) * 2f) : 0;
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

        private static Color32 BackColor(BiomePalette p, float wx, float wy, int gx, int gy)
        {
            var deep = Lerp(p.deep, new Color32(0, 0, 0, 255), 0.55f);
            var mid = Lerp(p.mid, new Color32(0, 0, 0, 255), 0.6f);
            float b = Noise(wx * 0.9f + 100f, wy * 0.9f, 71) * 0.7f + Noise(wx * 3f, wy * 3f, 73) * 0.3f;
            var c = Lerp(deep, mid, SmoothStep(b));
            // 奥の壁の割れ目
            if (Noise(wx * 5f, wy * 0.7f, 79) > 0.78f) c = Lerp(c, new Color32(0, 0, 0, 255), 0.35f);
            if (Hash(gx, gy, 83) < 0.02f) c = Lerp(c, p.light, 0.15f);
            c.a = 255;
            return c;
        }

        // ---------- 数の部品 ----------

        public static float Hash(int x, int y, int seed)
        {
            unchecked
            {
                uint h = (uint)(x * 374761393 + y * 668265263 + seed * 2147483647);
                h = (h ^ (h >> 13)) * 1274126177u;
                h ^= h >> 16;
                return (h & 0xffffff) / 16777216f;
            }
        }

        public static float Noise(float x, float y, int seed)
        {
            int x0 = Floor(x), y0 = Floor(y);
            float fx = x - x0, fy = y - y0;
            fx = fx * fx * (3f - 2f * fx);
            fy = fy * fy * (3f - 2f * fy);
            float a = Hash(x0, y0, seed), b = Hash(x0 + 1, y0, seed), c = Hash(x0, y0 + 1, seed), d = Hash(x0 + 1, y0 + 1, seed);
            return (a + (b - a) * fx) * (1f - fy) + (c + (d - c) * fx) * fy;
        }

        // Math.Floor より速い切り捨て(負の整数ちょうどでは 1 小さくなるが、補間の結果は同じ)
        private static int Floor(float v) => v >= 0f ? (int)v : (int)v - 1;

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
