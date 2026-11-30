using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Tilemaps;
using Random = System.Random;
using Use = Drop.CaveRandom.Use;

namespace Drop
{
    // 左右に広い洞窟を自動で作る。真ん中が「灯火の祠」(安全地帯)、左が菌糸の洞、右が熾火の坑道、両端がボスの巣
    // 真ん中から両端まで、段差 maxStep 以内・天井まで 5 マス以上の通り道を必ず通す。そのまわりを岩で埋めて、
    // 大きな空洞(足場の階段つき)、上の抜け道(最後は縦穴で通り道へ戻る)、岩の中の小さな穴、つらら、光る飾りを足す
    // ほかの仕組みより先に Awake で作り、プレイヤーを真ん中に移す。同じシード値なら同じ地形になる
    // エディタでは右クリックメニューの「生成」で試せる。試したあとのシーンは保存しない(実行時に作ったタイルは保存できない)
    // 地形は壊せる(DestroyTerrain)。外枠の岩盤だけは壊れない。プレイヤーには、落下蹴りで地形を壊す KickTerrainBreaker を付ける
    [DefaultExecutionOrder(-100)]
    public class StageGenerator : MonoBehaviour
    {
        [Serializable]
        public struct DecorSprites
        {
            public Sprite crystalBlue;
            public Sprite crystalAmber;
            public Sprite mushroomBig;
            public Sprite mushroomSmall;
            public Sprite hangingMoss;
            public Sprite emberRock;
            public Sprite lantern;
            public Sprite monolith;
            public Sprite skullTotem;
            public Sprite bones;
            public Sprite stalagmite;
        }

        private struct Chamber
        {
            public int CenterX;
            public int Half;
            public int Dir;
        }

        [SerializeField] private Tilemap tilemap;
        // 0 なら毎回ランダム
        [SerializeField] private int seed;
        [Header("幅(マス)")]
        [SerializeField, Min(6)] private int safeHalfWidth = 12;
        [SerializeField, Min(20)] private int terrainWidth = 150;
        [SerializeField, Min(16)] private int bossRoomWidth = 44;
        [Header("高さ(マス)")]
        [SerializeField] private int worldBottom = -44;
        [SerializeField] private int worldTop = 40;
        [SerializeField] private int floorMin = -26;
        [SerializeField] private int floorMax = 14;
        [SerializeField, Min(1)] private int maxStep = 2;
        // 足場どうしの高さの差。ジャンプの高さ(約 3.3)より低くする
        [SerializeField, Min(2)] private int jumpReach = 3;
        // 通り道の床から天井までの高さ(最小, 最大)。広めにして、動きやすくする
        [SerializeField] private Vector2Int clearance = new Vector2Int(10, 15);
        // 床が高くなる所でも、通り道に残す高さの最小値(天井は、床にこれを足した高さより低くならない)
        [SerializeField, Min(5)] private int minHeadroom = 10;
        [Header("洞窟")]
        [SerializeField] private Vector2Int chamberGap = new Vector2Int(14, 30);
        [SerializeField] private Vector2Int chamberWidth = new Vector2Int(24, 38);
        [SerializeField] private Vector2Int chamberHeight = new Vector2Int(18, 28);
        [SerializeField, Range(0f, 1f)] private float tunnelChance = 0.1f;
        // 空洞の中に積む足場(浮島)の数(最小, 最大)。0 なら足場なし。少ないほど、広く開けた空洞になる
        [SerializeField] private Vector2Int ledgeCount = new Vector2Int(1, 3);
        // 浮島どうしの、横の間隔(マス。最小, 最大)。連ならないよう、あける
        [SerializeField] private Vector2Int ledgeGap = new Vector2Int(4, 8);
        // 浮島の長さ(マス。最小, 最大)。長いほど、乗りやすい
        [SerializeField] private Vector2Int ledgeLength = new Vector2Int(8, 14);
        // 浮島のまわり(上・下・横)に空けておく、岩のない幅(マス)。岩壁や、ほかの地面から離す
        [SerializeField, Min(1)] private int ledgeClearance = 3;
        // 浮島どうしの高さの差(最小, 最大)。大きく上下をつける(ジャンプ台で上がれるので、ジャンプの高さより大きくてよい)
        [SerializeField] private Vector2Int ledgeRise = new Vector2Int(7, 10);
        // ボスの巣の入口から、この幅(マス)手前までを、壊せない岩にする。巣のまわりを、壊れない壁で囲う
        [SerializeField, Min(0)] private int bossWallMargin = 4;
        [Header("裏ボス")]
        // 地下深くに、壊れない壁で囲んだ部屋を作り、プレイヤーを写した裏ボスを置く(上から掘り進めると入れる)
        [SerializeField] private bool secretBoss = true;
        [SerializeField, Min(16)] private int secretWidth = 30;
        [SerializeField, Min(8)] private int secretHeight = 13;
        [SerializeField, Range(0f, 1f)] private float pocketAmount = 0.05f;
        [SerializeField, Range(0f, 1f)] private float stalactiteChance = 0.05f;
        [Header("見た目")]
        [SerializeField] private DecorSprites decor;
        [SerializeField, Min(0f)] private float decorDensity = 1f;
        // 光る飾りの光の強さにかける倍率
        [SerializeField, Min(0f)] private float decorLightBoost = 1.6f;
        // true なら、見た目を 1 ピクセルずつ描く(CavePixelRenderer)。false ならマスのタイルで描く
        [SerializeField] private bool pixelArt = true;
        [Header("最初から置くアイテム")]
        [SerializeField] private GameObject[] itemPrefabs = Array.Empty<GameObject>();
        // 空洞の一番上の足場や抜け道など、ごほうびの場所に置く数(左右それぞれ)
        [SerializeField, Min(0)] private int itemsPerSide = 5;
        [SerializeField] private Transform itemsParent;
        // 落下したときの復帰場所(GameManager の respawnPoint)。真ん中に移す
        [SerializeField] private Transform respawnPoint;

        private readonly List<Chamber> chambers = new List<Chamber>();
        private readonly List<Vector3> spotsLeft = new List<Vector3>();
        private readonly List<Vector3> spotsRight = new List<Vector3>();
        // タイルの絵は作るのに時間がかかるので、シーンをまたいで使い回す
        private static readonly Dictionary<Biome, CaveTileSet> tileSets = new Dictionary<Biome, CaveTileSet>();
        private int xMin;
        private int width;
        private int height;
        private bool[] solid;
        // 通り道として空けた場所(穴やつららの処理で埋めない)
        private bool[] carved;
        private int[] floorY;
        private int[] ceilY;
        private Random rng;
        private Tilemap backTilemap;
        private CavePixelRenderer pixels;
        private static Tile collisionTile;
        private Transform decorRoot;
        // 飾りが立っている(ぶら下がっている)マスと、その飾り。マスが壊れたら飾りも崩す
        private readonly Dictionary<Vector2Int, List<GameObject>> decorAnchors = new Dictionary<Vector2Int, List<GameObject>>();
        private readonly List<Vector2Int> carveBuffer = new List<Vector2Int>();
        // 見た目の模様の乱数の鍵(CaveRandom.Keys(Seed))。地形の形には使わない
        private uint[] patternKeys;

        public int Seed { get; private set; }
        public Tilemap Tilemap => tilemap;
        public int HalfWidth => safeHalfWidth + terrainWidth + bossRoomWidth;
        public float MinX => -HalfWidth;
        public float MaxX => HalfWidth;
        // ボスの巣の入口(地形との境目)
        public float LeftBossRoomEdge => -(safeHalfWidth + terrainWidth);
        public float RightBossRoomEdge => safeHalfWidth + terrainWidth;
        // 壁を含む全体のマスの範囲
        public RectInt CellBounds => new RectInt(xMin, worldBottom, width, height);
        public bool IsGenerated => solid != null;

        private int TerrainEnd => safeHalfWidth + terrainWidth;

        // 地形が壊れたとき(壊れたマスの範囲)。ミニマップなどが合わせて描き直す
        public event Action<RectInt> TerrainChanged;

        private void Awake()
        {
            Generate();
            var start = StandingPoint(1f, 0.8f);
            // 最初に見える区画は、読み込み中に作っておく
            if (pixels != null) pixels.WarmUp(start, new Vector2(22f, 14f));
            var player = FindAnyObjectByType<PlayerController>();
            if (player != null)
            {
                player.transform.position = start;
                if (!player.TryGetComponent(out KickTerrainBreaker _)) player.gameObject.AddComponent<KickTerrainBreaker>();
            }
            if (respawnPoint != null) respawnPoint.position = start;
        }

        // ---------- 地形の破壊 ----------

        // 外枠(一番外側のマス)は壊れない。洞窟の外へ出られないように
        public bool IsDestructible(int x, int y) => solid != null && x > xMin && x < xMin + width - 1 && y > worldBottom && y < worldTop;

        // 蹴りなどで壊せるか。ボスの巣(と、その入口の手前 bossWallMargin マス)は、床・天井・壁のすべてが壊れない
        public bool IsBreakable(int x, int y) => IsDestructible(x, y) && Offset(x) < TerrainEnd - bossWallMargin && !InSecretWall(x, y);

        // 裏ボスの部屋(の中)。生成のあとに決まる
        public RectInt SecretRoom { get; private set; }
        private bool hasSecret;
        private GameObject secretHost;

        // 部屋のまわりの壁・床(部屋の幅から 3 マス外まで、部屋の一番上の行まで)。天井から上は壊せる(ここから掘り進めて入る)
        private bool InSecretWall(int x, int y)
        {
            if (!hasSecret) return false;
            var r = SecretRoom;
            return x >= r.xMin - 3 && x <= r.xMax + 2 && y >= r.yMin - 3 && y <= r.yMax - 1;
        }

        // center のまわり radius(マス)の岩を壊す。壊したマスの数を返す
        // 当たり判定はすぐ消え、見た目(CavePixelRenderer)とミニマップは少しあとに描き直される
        public int DestroyTerrain(Vector2 center, float radius)
        {
            if (solid == null || radius <= 0f) return 0;
            carveBuffer.Clear();
            int x0 = Mathf.FloorToInt(center.x - radius), x1 = Mathf.FloorToInt(center.x + radius);
            int y0 = Mathf.FloorToInt(center.y - radius), y1 = Mathf.FloorToInt(center.y + radius);
            float r2 = radius * radius;
            for (int y = y0; y <= y1; y++)
                for (int x = x0; x <= x1; x++)
                {
                    float dx = x + 0.5f - center.x, dy = y + 0.5f - center.y;
                    if (dx * dx + dy * dy > r2 || !IsBreakable(x, y) || !IsSolid(x, y)) continue;
                    solid[Idx(x, y)] = false;
                    carveBuffer.Add(new Vector2Int(x, y));
                }
            if (carveBuffer.Count == 0) return 0;

            var positions = new Vector3Int[carveBuffer.Count];
            for (int i = 0; i < carveBuffer.Count; i++) positions[i] = new Vector3Int(carveBuffer[i].x, carveBuffer[i].y, 0);
            tilemap.SetTiles(positions, new TileBase[positions.Length]);
            foreach (var c in carveBuffer) BreakDecor(c);

            int minX = int.MaxValue, minY = int.MaxValue, maxX = int.MinValue, maxY = int.MinValue;
            foreach (var c in carveBuffer)
            {
                minX = Mathf.Min(minX, c.x);
                minY = Mathf.Min(minY, c.y);
                maxX = Mathf.Max(maxX, c.x);
                maxY = Mathf.Max(maxY, c.y);
            }
            var rect = new RectInt(minX, minY, maxX - minX + 1, maxY - minY + 1);
            if (pixels != null) pixels.Carve(carveBuffer, rect);
            TerrainChanged?.Invoke(rect);
            return carveBuffer.Count;
        }

        // 支えのマスが壊れた飾りを、破片にして消す
        private void BreakDecor(Vector2Int cell)
        {
            if (!decorAnchors.TryGetValue(cell, out var list)) return;
            foreach (var go in list)
            {
                if (go == null) continue;
                Fx.Burst(go.transform.position, new Color(0.7f, 0.66f, 0.6f), 10, 4f, 0.1f, 0.6f);
                Destroy(go);
            }
            decorAnchors.Remove(cell);
        }

        [ContextMenu("生成")]
        public void Generate()
        {
            Seed = seed != 0 ? seed : Environment.TickCount & 0x7fffffff;
            rng = new Random(Seed);
            patternKeys = CaveRandom.Keys(Seed);
            xMin = -HalfWidth - 1;
            width = HalfWidth * 2 + 2;
            height = worldTop - worldBottom + 1;
            solid = new bool[width * height];
            carved = new bool[width * height];
            for (int i = 0; i < solid.Length; i++) solid[i] = true;
            floorY = new int[width];
            ceilY = new int[width];
            chambers.Clear();
            spotsLeft.Clear();
            spotsRight.Clear();

            BuildFloors();
            BuildCeilings();
            BuildChambers();
            FinishCeilings();
            CarvePath();
            BuildLedgesAndTunnels();
            CarvePockets();
            AddStalactites();
            OpenTightSpots();
            CarveSecretRoom();
            WriteTiles();
            BuildDecor();
            if (Application.isPlaying) PlaceItems();
            if (Application.isPlaying) SetupSecretBoss();
        }

        // ---------- 通り道 ----------

        // 中央は高さ 0 の平ら。そこから外へ、上り下りの傾向を変えながら床の高さを決める。ボスの巣は平ら
        // 床の高さ: 平地・坂・くぼみ(盆地)・丘・段々を、区間としてランダムにつなぐ(区間の長さは数十マス)
        //  平地: 一定の高さが続く / 坂: 2〜4 マスごとに 1 段ずつ上がる(下がる)/ くぼみ: 坂で下り、底が平らで、坂で戻る
        //  丘: 坂で上がり、てっぺんが平らで、坂で戻る / 段々: 2 段ずつ上がる(下がる)平らな踊り場の連なり
        // 高低差が大きくなってよい(ジャンプ台があるため)。floorMin〜floorMax の外には出ない
        private void BuildFloors()
        {
            for (int o = 0; o < safeHalfWidth; o++)
            {
                floorY[Ci(Column(o, 1))] = 0;
                floorY[Ci(Column(o, -1))] = 0;
            }
            for (int dir = -1; dir <= 1; dir += 2)
            {
                int f = 0;
                int o = safeHalfWidth;
                // 入口の 4 マスは、平ら
                for (; o < safeHalfWidth + 4; o++) floorY[Ci(Column(o, dir))] = f;

                // 1 列分の床を書く。行き過ぎた高さは、範囲内にそろえる
                void Put(int h)
                {
                    if (o >= HalfWidth) return;
                    f = Mathf.Clamp(h, floorMin, floorMax);
                    floorY[Ci(Column(o, dir))] = f;
                    o++;
                }
                void Flat(int n) { for (int i = 0; i < n && o < TerrainEnd; i++) Put(f); }
                // 坂: 幅 per マスごとに 1 段(向き sign)。段数 steps
                void Ramp(int sign, int steps, int per)
                {
                    for (int k = 0; k < steps; k++)
                    {
                        int next = f + sign;
                        if (next < floorMin || next > floorMax) break;
                        for (int i = 0; i < per && o < TerrainEnd; i++) Put(i == 0 ? next : f);
                    }
                }

                while (o < TerrainEnd)
                {
                    // 上限・下限に近いほど、戻る向きに選ぶ
                    float mid = (floorMin + floorMax) * 0.5f;
                    int towardMid = f < mid ? 1 : -1;
                    int sign = rng.NextDouble() < 0.7 ? towardMid : -towardMid;
                    int kind = rng.Next(8);
                    switch (kind)
                    {
                        case 0: Flat(rng.Next(10, 26)); break;
                        case 1: Flat(rng.Next(6, 14)); Ramp(sign, rng.Next(3, 9), rng.Next(2, 5)); break;
                        case 2:
                        {
                            // くぼみ: 下って、底が平らで、上って戻る
                            int depth = rng.Next(3, 8), per = rng.Next(2, 4);
                            int start = f;
                            Ramp(-1, depth, per);
                            Flat(rng.Next(6, 15));
                            Ramp(1, depth, per);
                            if (f < start) Ramp(1, start - f, per);
                            break;
                        }
                        case 3:
                        {
                            // 丘: 上って、てっぺんが平らで、下って戻る
                            int height = rng.Next(3, 8), per = rng.Next(2, 4);
                            int start = f;
                            Ramp(1, height, per);
                            Flat(rng.Next(6, 15));
                            Ramp(-1, height, per);
                            if (f > start) Ramp(-1, f - start, per);
                            break;
                        }
                        case 4:
                        {
                            // 段々: 2 段ずつの踊り場
                            int count = rng.Next(2, 5);
                            for (int t = 0; t < count; t++)
                            {
                                Put(f + sign * 2);
                                Flat(rng.Next(5, 10));
                            }
                            break;
                        }
                        case 6:
                        case 7:
                        {
                            // 崖: 平らな所のあと、一気に 4〜6 マス上がる(ジャンプでは届かない。ジャンプ台で上がる)。下りのときは、飛び降りる
                            Flat(rng.Next(5, 10));
                            Put(f + sign * rng.Next(4, 7));
                            Flat(rng.Next(8, 16));
                            break;
                        }
                        default: Flat(rng.Next(8, 20)); Ramp(sign, rng.Next(2, 5), rng.Next(3, 5)); break;
                    }
                }
                // ボスの巣は、平らにする
                for (; o < HalfWidth; o++) floorY[Ci(Column(o, dir))] = f;
            }
        }

        private void BuildCeilings()
        {
            float noiseOffset = (Seed % 1000) * 0.37f;
            for (int x = -HalfWidth; x < HalfWidth; x++)
            {
                int o = Offset(x);
                int room;
                if (o < safeHalfWidth) room = 10;
                else if (o >= TerrainEnd) room = 22; // ボスの巣は、広く高く
                else room = Mathf.RoundToInt(Mathf.Lerp(clearance.x, clearance.y, Mathf.PerlinNoise(x * 0.07f + noiseOffset, 0.37f)));
                ceilY[Ci(x)] = floorY[Ci(x)] + room;
            }
        }

        // 大きな空洞: 床はそのままで、天井をドームのように高くする
        private void BuildChambers()
        {
            for (int dir = -1; dir <= 1; dir += 2)
            {
                int o = safeHalfWidth + rng.Next(6, 16);
                while (true)
                {
                    int w = rng.Next(chamberWidth.x, chamberWidth.y + 1);
                    int half = w / 2;
                    int h = rng.Next(chamberHeight.x, chamberHeight.y + 1);
                    int center = o + half;
                    if (center + half >= TerrainEnd - 4) break;
                    int cx = Column(center, dir);
                    int baseY = floorY[Ci(cx)];
                    for (int i = -half; i <= half; i++)
                    {
                        float t = i / (float)(half + 1);
                        int dome = baseY + Mathf.RoundToInt(h * Mathf.Sqrt(Mathf.Max(0f, 1f - t * t)));
                        int ci = Ci(cx + i);
                        ceilY[ci] = Mathf.Max(ceilY[ci], dome);
                    }
                    chambers.Add(new Chamber { CenterX = cx, Half = half, Dir = dir });
                    o += w + rng.Next(chamberGap.x, chamberGap.y + 1);
                }
            }
        }

        // 隣の床が高くても、くぐれるだけの高さを残す
        private void FinishCeilings()
        {
            for (int x = -HalfWidth; x < HalfWidth; x++)
            {
                int ci = Ci(x);
                int highest = floorY[ci];
                if (x > -HalfWidth) highest = Mathf.Max(highest, floorY[ci - 1]);
                if (x < HalfWidth - 1) highest = Mathf.Max(highest, floorY[ci + 1]);
                ceilY[ci] = Mathf.Clamp(Mathf.Max(ceilY[ci], highest + minHeadroom), floorY[ci] + minHeadroom, worldTop - 2);
            }
        }

        private void CarvePath()
        {
            for (int x = -HalfWidth; x < HalfWidth; x++)
                for (int y = floorY[Ci(x)] + 1; y < ceilY[Ci(x)]; y++)
                    SetAir(x, y, true);
        }

        // ---------- 空洞の足場と、上の抜け道 ----------

        private void BuildLedgesAndTunnels()
        {
            foreach (var c in chambers)
            {
                int top = BuildLedges(c, out int topX, out int topLen);
                if (top == int.MinValue) continue;
                AddSpot(c.Dir, new Vector3(topX + topLen / 2f, top + 1.6f, 0f));
                if (rng.NextDouble() < tunnelChance) BuildTunnel(c, topX, topLen, top);
            }
        }

        // 左右交互に足場を積む。足場の下は 2 マス空け、上には跳べるだけの高さを残す。一番上の足場の高さを返す
        private int BuildLedges(Chamber c, out int topX, out int topLen)
        {
            topX = 0;
            topLen = 0;
            int lo = c.CenterX - c.Half + 2, hi = c.CenterX + c.Half - 2;
            int len = rng.Next(ledgeLength.x, ledgeLength.y + 1);
            int lx = c.CenterX - len / 2 + rng.Next(-2, 3);
            // 最初の足場は、すぐ横の床から跳べる高さにする
            int y = MaxFloor(lx - 1, lx + len) + rng.Next(ledgeRise.x, ledgeRise.y + 1);
            bool right = rng.Next(2) == 0;
            int top = int.MinValue;
            int steps = rng.Next(ledgeCount.x, ledgeCount.y + 1);
            for (int k = 0; k < steps; k++)
            {
                if (!LedgeFits(lx, len, y)) break;
                for (int i = 0; i < len; i++) SetSolid(lx + i, y);
                top = y;
                topX = lx;
                topLen = len;

                // 次の足場は、今の足場のすぐ横の 3 マス上
                int nextLen = rng.Next(ledgeLength.x, ledgeLength.y + 1);
                int gap = rng.Next(ledgeGap.x, ledgeGap.y + 1);
                int nx = right ? lx + len + gap : lx - gap - nextLen;
                if (nx < lo || nx + nextLen - 1 > hi)
                {
                    right = !right;
                    nx = right ? lx + len + gap : lx - gap - nextLen;
                    if (nx < lo || nx + nextLen - 1 > hi) break;
                }
                lx = nx;
                len = nextLen;
                y += rng.Next(ledgeRise.x, ledgeRise.y + 1);
                right = !right;
            }
            return top;
        }

        private bool LedgeFits(int lx, int len, int y)
        {
            for (int x = lx - 1; x <= lx + len; x++)
            {
                if (x <= -HalfWidth || x >= HalfWidth - 1) return false;
                int ci = Ci(x);
                if (x >= lx && x < lx + len && y < floorY[ci] + jumpReach) return false;
                // 足場の上で跳べるように、上に 4 マスの空きが要る
                if (ceilY[ci] < y + 5) return false;
                if (!IsAir(x, y + 1) || !IsAir(x, y + 2)) return false;
            }
            // まわり(上下左右 ledgeClearance マス)に、岩や、ほかの地面がない
            for (int x = lx - ledgeClearance; x < lx + len + ledgeClearance; x++)
                for (int yy = y - ledgeClearance; yy <= y + ledgeClearance; yy++)
                    if (!IsAir(x, yy)) return false;
            return true;
        }

        // 一番上の足場から外側へ横穴を掘る。最後は縦穴で通り道へ降りられるようにする。途中にアイテム
        private void BuildTunnel(Chamber c, int topX, int topLen, int top)
        {
            int dir = c.Dir;
            int x = dir > 0 ? topX + topLen : topX - 1;
            int ty = top;
            int length = rng.Next(16, 31);
            int nextBend = rng.Next(4, 8);
            for (int walked = 0; walked < length; walked++, x += dir)
            {
                if (x <= -HalfWidth + 1 || x >= HalfWidth - 2 || Offset(x) >= TerrainEnd - 2) break;
                // ときどき 1 段だけ上下する
                if (walked == nextBend)
                {
                    int next = ty + rng.Next(-1, 2);
                    if (next + 6 < worldTop - 1 && next > floorY[Ci(x)] + jumpReach) ty = next;
                    nextBend += rng.Next(4, 8);
                }
                SetSolidIfNotPath(x, ty);
                for (int y = ty + 1; y <= ty + 4; y++) SetAir(x, y, true);
                if (walked == length / 2) AddSpot(dir, new Vector3(x + 0.5f, ty + 1.6f, 0f));
            }
            // 縦穴(2 マス幅)で、通り道まで降りる
            for (int i = 0; i < 2; i++)
            {
                int sx = x - dir * (i + 1);
                if (sx <= -HalfWidth || sx >= HalfWidth - 1) continue;
                int floor = floorY[Ci(sx)];
                for (int y = ty + 4; y > floor; y--) SetAir(sx, y, true);
            }
        }

        // ---------- 岩の中の穴とつらら ----------

        // 通り道から 2 マス以上離れた岩に、ノイズで小さな穴をあける(見た目だけ。出入りはできない)
        private void CarvePockets()
        {
            var near = new bool[solid.Length];
            for (int y = worldBottom; y <= worldTop; y++)
                for (int x = xMin; x < xMin + width; x++)
                {
                    if (!carved[Idx(x, y)]) continue;
                    for (int dy = -2; dy <= 2; dy++)
                        for (int dx = -2; dx <= 2; dx++)
                            if (InBounds(x + dx, y + dy)) near[Idx(x + dx, y + dy)] = true;
                }
            float threshold = Mathf.Lerp(0.86f, 0.56f, pocketAmount);
            float ox = (Seed % 977) * 0.13f, oy = (Seed % 613) * 0.17f;
            for (int y = worldBottom + 2; y <= worldTop - 2; y++)
                for (int x = xMin + 2; x < xMin + width - 2; x++)
                {
                    int i = Idx(x, y);
                    if (near[i] || !solid[i]) continue;
                    float n = Mathf.PerlinNoise(x * 0.13f + ox, y * 0.19f + oy);
                    if (n > threshold) solid[i] = false;
                }
        }

        // 裏ボスの部屋: 中央(祠)の真下、世界の底に近い所に、広い空間をあける
        private void CarveSecretRoom()
        {
            hasSecret = secretBoss;
            if (!hasSecret) return;
            int x0 = -secretWidth / 2, y0 = worldBottom + 5;
            SecretRoom = new RectInt(x0, y0, secretWidth, secretHeight);
            for (int y = y0; y < y0 + secretHeight; y++)
                for (int x = x0; x < x0 + secretWidth; x++)
                    if (InBounds(x, y)) solid[Idx(x, y)] = false;
        }

        // 遊んでいるときだけ、裏ボスの出現を受け持つ部品を置く
        private void SetupSecretBoss()
        {
            if (secretHost != null) Destroy(secretHost);
            secretHost = null;
            if (!hasSecret) return;
            secretHost = new GameObject("SecretBoss");
            secretHost.AddComponent<Enemy_SecretBoss>().Setup(SecretRoom);
        }

        // 通れない隙間をなくす(プレイヤーは幅 0.8・高さ 1.4 なので、高さ 2 マスあれば通れる)
        //  ・横に続く高さ 1 マスだけの隙間は、上の岩を 1 マス掘って高さ 2 にする
        //  ・斜めにしかつながらない隙間(2x2 の対角だけが空いている)は、上側の岩を 1 マス掘って、まっすぐ通れるようにする
        // 行き止まりの 1 マスの穴(まわりが全部岩)は、そのままにする。外枠の岩盤は掘らない
        private void OpenTightSpots()
        {
            for (int pass = 0; pass < 3; pass++)
            {
                bool changed = false;
                for (int y = worldBottom + 1; y < worldTop - 1; y++)
                    for (int x = xMin + 1; x < xMin + width - 2; x++)
                    {
                        if (!IsSolid(x, y))
                        {
                            bool tunnel = !IsSolid(x - 1, y) || !IsSolid(x + 1, y);
                            if (tunnel && IsSolid(x, y - 1) && IsSolid(x, y + 1) && IsDestructible(x, y + 1))
                            {
                                solid[Idx(x, y + 1)] = false;
                                changed = true;
                            }
                        }
                        // 2x2 の対角だけが空いている
                        bool a = !IsSolid(x, y), b = !IsSolid(x + 1, y), c = !IsSolid(x, y + 1), d = !IsSolid(x + 1, y + 1);
                        if (a && d && !b && !c && IsDestructible(x, y + 1)) { solid[Idx(x, y + 1)] = false; changed = true; }
                        else if (b && c && !a && !d && IsDestructible(x + 1, y + 1)) { solid[Idx(x + 1, y + 1)] = false; changed = true; }
                    }
                if (!changed) break;
            }
        }

        private void AddStalactites()
        {
            for (int x = -HalfWidth + 1; x < HalfWidth - 1; x++)
            {
                int ci = Ci(x);
                if (Offset(x) < safeHalfWidth || ceilY[ci] - floorY[ci] < 8 || rng.NextDouble() > stalactiteChance) continue;
                int length = rng.Next(1, 3);
                for (int k = 1; k <= length; k++)
                {
                    int y = ceilY[ci] - k;
                    if (y <= floorY[ci] + 5 || !IsSolid(x, y + 1)) break;
                    solid[Idx(x, y)] = true;
                }
            }
        }

        // ---------- タイル ----------

        private void WriteTiles()
        {
            if (pixelArt)
            {
                WritePixelArt();
                return;
            }
            if (pixels != null) pixels.Rebuild(null);
            if (tilemap.TryGetComponent(out TilemapRenderer groundRenderer)) groundRenderer.enabled = true;
            // タイルの絵はステージをまたいで使い回すので、模様はシード値ではなくバイオームの番号で決める
            foreach (Biome b in Enum.GetValues(typeof(Biome)))
                if (!tileSets.TryGetValue(b, out var cached) || !cached.IsValid) tileSets[b] = new CaveTileSet(CaveTileSet.DefaultPalette(b), (int)b);

            var bounds = new BoundsInt(xMin, worldBottom, 0, width, height, 1);
            var ground = new TileBase[width * height];
            var back = new TileBase[width * height];
            for (int y = worldBottom; y <= worldTop; y++)
                for (int x = xMin; x < xMin + width; x++)
                {
                    int i = Idx(x, y);
                    var set = tileSets[CellBiome(x, y)];
                    float h = CaveRandom.Value(x, y, patternKeys[(int)Use.TileVariant]);
                    // 大きなむらで明るさの段を決め、境目は点をまぜてぼかす(同じ模様の繰り返しを目立たなくする)
                    float broad = CaveRandom.Noise(x * 0.07f, y * 0.07f, patternKeys[(int)Use.TileShade]) * (CaveTileSet.Shades - 0.01f);
                    int shade = Mathf.FloorToInt(broad + (CaveRandom.Value(x, y, patternKeys[(int)Use.TileShadeDither]) - 0.5f) * 0.6f);
                    back[i] = set.Background((int)(h * 4f), shade);
                    if (!solid[i]) continue;
                    int mask = 0;
                    if (!IsSolid(x, y + 1)) mask |= CaveTileSet.OpenUp;
                    if (!IsSolid(x, y - 1)) mask |= CaveTileSet.OpenDown;
                    if (!IsSolid(x - 1, y)) mask |= CaveTileSet.OpenLeft;
                    if (!IsSolid(x + 1, y)) mask |= CaveTileSet.OpenRight;
                    int variant = h < 0.05f ? 2 : h < 0.55f ? 0 : 1;
                    ground[i] = set.Ground(mask, variant, shade);
                }
            tilemap.ClearAllTiles();
            tilemap.SetTilesBlock(bounds, ground);
            tilemap.CompressBounds();
            var backMap = EnsureBackground();
            backMap.ClearAllTiles();
            backMap.SetTilesBlock(bounds, back);
        }

        // 当たり判定だけのタイルを置き、見た目は CavePixelRenderer に任せる
        private void WritePixelArt()
        {
            if (collisionTile == null)
            {
                collisionTile = ScriptableObject.CreateInstance<Tile>();
                collisionTile.hideFlags = HideFlags.DontSave;
                collisionTile.colliderType = Tile.ColliderType.Grid;
            }
            var bounds = new BoundsInt(xMin, worldBottom, 0, width, height, 1);
            var ground = new TileBase[width * height];
            for (int i = 0; i < ground.Length; i++)
                if (solid[i]) ground[i] = collisionTile;
            tilemap.ClearAllTiles();
            tilemap.SetTilesBlock(bounds, ground);
            tilemap.CompressBounds();
            var groundRenderer = tilemap.GetComponent<TilemapRenderer>();
            if (groundRenderer != null) groundRenderer.enabled = false;
            var parent = tilemap.transform.parent != null ? tilemap.transform.parent : tilemap.transform;
            var oldBack = parent.Find("CaveBackground");
            if (oldBack != null) oldBack.gameObject.SetActive(false);

            if (pixels == null && !TryGetComponent(out pixels)) pixels = gameObject.AddComponent<CavePixelRenderer>();
            if (groundRenderer != null) pixels.SetMaterial(groundRenderer.sharedMaterial);
            var palettes = new BiomePalette[Enum.GetValues(typeof(Biome)).Length];
            for (int b = 0; b < palettes.Length; b++) palettes[b] = CaveTileSet.DefaultPalette((Biome)b);
            pixels.Rebuild(new CavePixelRenderer.Snapshot
            {
                XMin = xMin,
                YMin = worldBottom,
                Width = width,
                Height = height,
                Solid = (bool[])solid.Clone(),
                SafeHalfWidth = safeHalfWidth,
                TerrainEnd = TerrainEnd,
                BedrockFrom = TerrainEnd - bossWallMargin,
                HasSecret = hasSecret,
                Secret = SecretRoom,
                Seed = Seed,
                Palettes = palettes,
                Keys = patternKeys,
            });
        }

        private Tilemap EnsureBackground()
        {
            if (backTilemap != null) return backTilemap;
            var parent = tilemap.transform.parent != null ? tilemap.transform.parent : tilemap.transform;
            var found = parent.Find("CaveBackground");
            GameObject go;
            if (found != null) go = found.gameObject;
            else
            {
                go = new GameObject("CaveBackground", typeof(Tilemap), typeof(TilemapRenderer));
                go.transform.SetParent(parent, false);
            }
            if (!Application.isPlaying) go.hideFlags = HideFlags.DontSave;
            var renderer = go.GetComponent<TilemapRenderer>();
            var groundRenderer = tilemap.GetComponent<TilemapRenderer>();
            if (groundRenderer != null)
            {
                renderer.sharedMaterial = groundRenderer.sharedMaterial;
                renderer.sortingLayerID = groundRenderer.sortingLayerID;
            }
            renderer.sortingOrder = -50;
            backTilemap = go.GetComponent<Tilemap>();
            return backTilemap;
        }

        // ---------- 飾り ----------

        private void BuildDecor()
        {
            if (decorRoot == null)
            {
                var found = transform.Find("Decor");
                decorRoot = found != null ? found : new GameObject("Decor").transform;
                decorRoot.SetParent(transform, false);
            }
            if (!Application.isPlaying) decorRoot.gameObject.hideFlags = HideFlags.DontSave;
            decorAnchors.Clear();
            for (int i = decorRoot.childCount - 1; i >= 0; i--)
            {
                if (Application.isPlaying) Destroy(decorRoot.GetChild(i).gameObject);
                else DestroyImmediate(decorRoot.GetChild(i).gameObject);
            }

            var drng = new Random(Seed ^ 0x5bd1e995);
            BuildShrine();
            int lastFloor = int.MinValue, lastCeil = int.MinValue;
            for (int x = -HalfWidth + 2; x < HalfWidth - 2; x++)
            {
                int o = Offset(x);
                if (o < safeHalfWidth) continue;
                var biome = ColumnBiome(x);
                int floor = floorY[Ci(x)];
                bool flat = floorY[Ci(x - 1)] == floor && floorY[Ci(x + 1)] == floor && IsAir(x, floor + 1) && IsAir(x, floor + 2);
                float cx = x + 0.5f;

                // ボスの巣の入口に骨のトーテム
                if (o == TerrainEnd - 2)
                {
                    Place(decor.skullTotem, cx, floor + 1, false, true, new Color(0.75f, 0.7f, 1f), 3.5f, 0.9f);
                    continue;
                }

                if (flat && x - lastFloor >= 3 && drng.NextDouble() < 0.22 * decorDensity)
                {
                    lastFloor = x;
                    PlaceFloorDecor(biome, cx, floor + 1, drng);
                }

                int ceil = ActualCeiling(x, floor);
                if (ceil - floor > 6 && x - lastCeil >= 4 && drng.NextDouble() < 0.1 * decorDensity)
                {
                    lastCeil = x;
                    if (biome == Biome.Fungal || biome == Biome.FungalLair)
                        Place(decor.hangingMoss, cx, ceil, true, true, new Color(0.55f, 1f, 0.6f), 2.6f, 0.7f, new Vector3(0f, -0.35f, 0f));
                    else if (biome == Biome.Ember)
                        Place(decor.crystalAmber, cx, ceil, true, true, new Color(1f, 0.7f, 0.3f), 2.8f, 0.8f, Vector3.zero, flipY: true);
                }
            }
        }

        private void PlaceFloorDecor(Biome biome, float x, float y, Random r)
        {
            double pick = r.NextDouble();
            switch (biome)
            {
                case Biome.Fungal:
                    if (pick < 0.35) Place(decor.mushroomSmall, x, y, false, true, new Color(0.45f, 1f, 0.9f), 2.2f, 0.7f);
                    else if (pick < 0.6) Place(decor.mushroomBig, x, y, false, true, new Color(0.3f, 1f, 0.85f), 4f, 0.9f, new Vector3(0f, 0.25f, 0f));
                    else if (pick < 0.85) Place(decor.crystalBlue, x, y, false, true, new Color(0.4f, 0.85f, 1f), 3.2f, 0.9f);
                    else Place(decor.stalagmite, x, y, false, false, Color.clear, 0f, 0f);
                    break;
                case Biome.Ember:
                    if (pick < 0.4) Place(decor.emberRock, x, y, false, true, new Color(1f, 0.5f, 0.15f), 2.6f, 0.9f);
                    else if (pick < 0.65) Place(decor.crystalAmber, x, y, false, true, new Color(1f, 0.72f, 0.3f), 3.2f, 0.9f);
                    else Place(decor.stalagmite, x, y, false, false, Color.clear, 0f, 0f);
                    break;
                case Biome.FungalLair:
                    if (pick < 0.5) Place(decor.bones, x, y, false, false, Color.clear, 0f, 0f);
                    else Place(decor.mushroomSmall, x, y, false, true, new Color(0.8f, 0.5f, 1f), 2.4f, 0.8f);
                    break;
                case Biome.EmberLair:
                    if (pick < 0.5) Place(decor.bones, x, y, false, false, Color.clear, 0f, 0f);
                    else Place(decor.emberRock, x, y, false, true, new Color(1f, 0.35f, 0.15f), 2.6f, 0.9f);
                    break;
            }
        }

        // 真ん中の祠: 石碑と、左右の石灯籠
        private void BuildShrine()
        {
            Place(decor.monolith, -3.5f, 1f, false, true, new Color(1f, 0.82f, 0.4f), 5f, 0.9f, new Vector3(0f, 0.2f, 0f), sortingOrder: -8);
            foreach (float lx in new[] { -9.5f, 8.5f })
                Place(decor.lantern, lx, 1f, false, true, new Color(1f, 0.75f, 0.45f), 5.5f, 1f, new Vector3(0f, 0.15f, 0f));
        }

        private void Place(Sprite sprite, float x, float y, bool hanging, bool glow, Color lightColor, float lightRadius, float lightIntensity,
            Vector3 lightOffset = default, bool flipY = false, int sortingOrder = -5)
        {
            if (sprite == null) return;
            var go = new GameObject(sprite.name);
            go.transform.SetParent(decorRoot, false);
            float h = sprite.bounds.size.y;
            go.transform.position = new Vector3(x, hanging ? y - h / 2f : y + h / 2f, 0f);
            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = sprite;
            sr.sortingOrder = sortingOrder;
            // 向きは置いたマスで決める(同じシード値なら同じ向き)
            sr.flipX = CaveRandom.Value(Mathf.FloorToInt(x), Mathf.FloorToInt(y), patternKeys[(int)Use.DecorFlip]) < 0.5f;
            sr.flipY = flipY;
            if (glow) sr.sharedMaterial = Lighting.Unlit;
            else if (tilemap.TryGetComponent(out TilemapRenderer tr)) sr.sharedMaterial = tr.sharedMaterial;
            if (lightRadius > 0f) Lighting.PointLight(go.transform, lightOffset, lightColor, lightIntensity * decorLightBoost, lightRadius * 1.2f);
            // 立っている飾りは足元のマス、ぶら下がる飾りは上のマスに支えられている
            var anchor = new Vector2Int(Mathf.FloorToInt(x), hanging ? Mathf.FloorToInt(y + 0.01f) : Mathf.FloorToInt(y - 0.01f));
            if (!decorAnchors.TryGetValue(anchor, out var list)) decorAnchors[anchor] = list = new List<GameObject>();
            list.Add(go);
        }

        // 床から上へたどって、最初の岩(つららを含む)の高さ
        private int ActualCeiling(int x, int floor)
        {
            int y = floor + 1;
            while (y < worldTop && !IsSolid(x, y)) y++;
            return y;
        }

        // ---------- アイテム ----------

        private void AddSpot(int dir, Vector3 spot) => (dir > 0 ? spotsRight : spotsLeft).Add(spot);

        // 置くアイテムを選ぶ。出やすさは、敵が落とすときと同じ(難易度の設定の drops.itemWeights。表にないものは 1)
        private GameObject PickItem()
        {
            float total = 0f;
            foreach (var p in itemPrefabs)
                if (p != null) total += Mathf.Max(0f, DifficultyConfig.Current.ItemWeightOf(p.name));
            if (total <= 0f) return itemPrefabs[rng.Next(itemPrefabs.Length)];
            double pick = rng.NextDouble() * total;
            foreach (var p in itemPrefabs)
            {
                if (p == null) continue;
                pick -= Mathf.Max(0f, DifficultyConfig.Current.ItemWeightOf(p.name));
                if (pick < 0.0) return p;
            }
            return itemPrefabs[itemPrefabs.Length - 1];
        }

        private void PlaceItems()
        {
            if (itemPrefabs.Length == 0) return;
            for (int side = -1; side <= 1; side += 2)
            {
                var spots = side > 0 ? spotsRight : spotsLeft;
                // ごほうびの場所が足りなければ、通り道の床にも置く
                while (spots.Count < itemsPerSide)
                {
                    float x = side * (safeHalfWidth + (float)rng.NextDouble() * terrainWidth);
                    spots.Add(StandingPoint(x, 0.6f));
                }
                for (int i = 0; i < itemsPerSide && spots.Count > 0; i++)
                {
                    int k = rng.Next(spots.Count);
                    var prefab = PickItem();
                    if (prefab != null) Instantiate(prefab, spots[k], Quaternion.identity, itemsParent);
                    spots.RemoveAt(k);
                }
            }
        }

        // ---------- 外から使う ----------

        // x の位置の通り道の床の上。heightAboveGround は床からの高さ
        public Vector3 StandingPoint(float x, float heightAboveGround)
        {
            int column = Mathf.Clamp(Mathf.FloorToInt(x), -HalfWidth, HalfWidth - 1);
            int top = floorY != null ? floorY[Ci(column)] : 0;
            return new Vector3(column + 0.5f, top + 1 + heightAboveGround, 0f);
        }

        public int FloorAt(float x) => floorY != null ? floorY[Ci(Mathf.Clamp(Mathf.FloorToInt(x), -HalfWidth, HalfWidth - 1))] : 0;

        public bool IsSolid(int x, int y) => !InBounds(x, y) || solid == null || solid[Idx(x, y)];

        public Biome BiomeAt(float x) => ColumnBiome(Mathf.FloorToInt(x));

        // ---------- 内部 ----------

        private Biome ColumnBiome(int x)
        {
            int o = Offset(x);
            if (o < safeHalfWidth) return Biome.Shrine;
            bool right = x >= 0;
            if (o >= TerrainEnd) return right ? Biome.EmberLair : Biome.FungalLair;
            return right ? Biome.Ember : Biome.Fungal;
        }

        // バイオームの境目は、ゆらぎを付けたうえで点をまぜてぼかす(CavePixelRenderer と同じ式)
        private Biome CellBiome(int x, int y)
        {
            const float band = 3f;
            int o = Offset(x);
            bool right = x >= 0;
            float of = o + CaveRandom.BiomeWobble(x, y, patternKeys[(int)Use.BiomeEdge]);
            Biome inner, outer;
            float edge;
            if (of < safeHalfWidth + band)
            {
                inner = Biome.Shrine;
                outer = right ? Biome.Ember : Biome.Fungal;
                edge = safeHalfWidth;
            }
            else if (of > TerrainEnd - band)
            {
                inner = right ? Biome.Ember : Biome.Fungal;
                outer = right ? Biome.EmberLair : Biome.FungalLair;
                edge = TerrainEnd;
            }
            else return right ? Biome.Ember : Biome.Fungal;
            float t = Mathf.InverseLerp(edge - band, edge + band, of);
            return CaveRandom.Value(x, y, patternKeys[(int)Use.BiomeDither]) < t ? outer : inner;
        }

        private int MaxFloor(int a, int b)
        {
            int m = int.MinValue;
            for (int x = a; x <= b; x++)
                if (x >= -HalfWidth && x < HalfWidth) m = Mathf.Max(m, floorY[Ci(x)]);
            return m == int.MinValue ? 0 : m;
        }

        private void SetAir(int x, int y, bool asPath)
        {
            if (!InBounds(x, y) || x <= xMin || x >= xMin + width - 1 || y <= worldBottom) return;
            int i = Idx(x, y);
            solid[i] = false;
            if (asPath) carved[i] = true;
        }

        private void SetSolid(int x, int y)
        {
            if (!InBounds(x, y)) return;
            solid[Idx(x, y)] = true;
            carved[Idx(x, y)] = true;
        }

        // 抜け道の床。下の通り道の床そのものは変えない
        private void SetSolidIfNotPath(int x, int y)
        {
            if (!InBounds(x, y)) return;
            if (y <= floorY[Ci(x)] + 2) return;
            SetSolid(x, y);
        }

        private bool IsAir(int x, int y) => InBounds(x, y) && !solid[Idx(x, y)];

        private bool InBounds(int x, int y) => x >= xMin && x < xMin + width && y >= worldBottom && y <= worldTop;

        private int Idx(int x, int y) => (x - xMin) + (y - worldBottom) * width;

        private int Ci(int x) => x - xMin;

        // 中央からの距離。右は x、左は -x-1
        private static int Offset(int x) => x >= 0 ? x : -x - 1;

        private static int Column(int offset, int dir) => dir > 0 ? offset : -offset - 1;
    }
}
