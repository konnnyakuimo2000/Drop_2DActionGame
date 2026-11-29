using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Tilemaps;
using Random = System.Random;

namespace Drop
{
    public enum StageSegment { Walk, Hill, Valley, Tower, Cave, Pillars, IslandPit }

    // 左右に広いステージを自動で作る。真ん中が安全地帯、両端がボス部屋、その外が壁
    // 地形は、起伏・丘・谷・足場の塔・洞窟・柱・浮島の穴といった区間をランダムにつないで作る
    // どの区間も、地面の段差は maxStep 以内、足場は地面から jumpReach 以内にして、プレイヤーが進めるようにする
    // ほかの仕組みより先に Awake で作り、プレイヤーを真ん中に移す。同じシード値なら同じ地形になる
    [DefaultExecutionOrder(-100)]
    public class StageGenerator : MonoBehaviour
    {
        [Serializable]
        private struct SegmentWeight
        {
            public StageSegment segment;
            [Min(0f)] public float weight;
        }

        [SerializeField] private Tilemap tilemap;
        [SerializeField] private TileBase groundTile;
        // 0 なら毎回ランダム
        [SerializeField] private int seed;
        [Header("幅(マス)")]
        [SerializeField, Min(4)] private int safeHalfWidth = 10;
        [SerializeField, Min(10)] private int terrainWidth = 150;
        [SerializeField, Min(10)] private int bossRoomWidth = 30;
        [Header("高さ(マス)")]
        [SerializeField] private int baseHeight = -4;
        // カメラの下の限界(CameraFollow の minY)から見える範囲にする
        [SerializeField] private int minHeight = -8;
        [SerializeField] private int maxHeight = 2;
        [SerializeField, Min(1)] private int maxStep = 2;
        // 地面から足場までの高さの上限。ジャンプの高さ(約 3.3)より低くする
        [SerializeField, Min(2)] private int jumpReach = 3;
        [SerializeField] private int bottom = -18;
        [SerializeField, Min(2)] private int wallHeight = 16;
        [Header("区間の出やすさ")]
        [SerializeField] private SegmentWeight[] segments =
        {
            new SegmentWeight { segment = StageSegment.Walk, weight = 3f },
            new SegmentWeight { segment = StageSegment.Hill, weight = 1.5f },
            new SegmentWeight { segment = StageSegment.Valley, weight = 1.5f },
            new SegmentWeight { segment = StageSegment.Tower, weight = 1f },
            new SegmentWeight { segment = StageSegment.Cave, weight = 1f },
            new SegmentWeight { segment = StageSegment.Pillars, weight = 1f },
            new SegmentWeight { segment = StageSegment.IslandPit, weight = 1f },
        };
        [Header("最初から置くアイテム")]
        [SerializeField] private GameObject[] itemPrefabs = Array.Empty<GameObject>();
        // 足場の塔のてっぺんなど、ごほうびの場所に置く数(左右それぞれ)
        [SerializeField, Min(0)] private int itemsPerSide = 4;
        [SerializeField] private Transform itemsParent;
        // 落下したときの復帰場所(GameManager の respawnPoint)。真ん中に移す
        [SerializeField] private Transform respawnPoint;

        public int Seed { get; private set; }
        public Tilemap Tilemap => tilemap;
        public float MinX => -HalfWidth;
        public float MaxX => HalfWidth;
        public int HalfWidth => safeHalfWidth + terrainWidth + bossRoomWidth;
        // ボス部屋の内側の端(地形との境目)
        public float LeftBossRoomEdge => -(safeHalfWidth + terrainWidth);
        public float RightBossRoomEdge => safeHalfWidth + terrainWidth;

        private readonly Dictionary<int, int> surface = new Dictionary<int, int>();
        // アイテムを置ける場所(区間が作る)。左右で分ける
        private readonly List<Vector3> itemSpotsLeft = new List<Vector3>();
        private readonly List<Vector3> itemSpotsRight = new List<Vector3>();
        private Random rng;
        private int dir;
        private int height;

        private void Awake()
        {
            Generate();
            var player = FindAnyObjectByType<PlayerController>();
            if (player != null) player.transform.position = StandingPoint(0f, 0.8f);
            if (respawnPoint != null) respawnPoint.position = StandingPoint(0f, 0.8f);
        }

        [ContextMenu("生成")]
        public void Generate()
        {
            Seed = seed != 0 ? seed : Environment.TickCount & 0x7fffffff;
            rng = new Random(Seed);
            surface.Clear();
            itemSpotsLeft.Clear();
            itemSpotsRight.Clear();
            tilemap.ClearAllTiles();

            for (int x = -safeHalfWidth; x < safeHalfWidth; x++) surface[x] = baseHeight;
            BuildSide(1);
            BuildSide(-1);

            foreach (var pair in surface)
                for (int y = bottom; y <= pair.Value; y++) tilemap.SetTile(new Vector3Int(pair.Key, y, 0), groundTile);
            // 外へ出られないように壁を立てる
            for (int y = bottom; y <= baseHeight + wallHeight; y++)
            {
                tilemap.SetTile(new Vector3Int(-HalfWidth - 1, y, 0), groundTile);
                tilemap.SetTile(new Vector3Int(HalfWidth, y, 0), groundTile);
            }
            tilemap.CompressBounds();

            if (Application.isPlaying) PlaceItems();
        }

        // 中央から外へ向かって区間をつなぎ、最後にボス部屋を作る。side は 1 で右、-1 で左
        private void BuildSide(int side)
        {
            dir = side;
            height = baseHeight;
            int x = safeHalfWidth;
            int end = safeHalfWidth + terrainWidth;
            while (x < end)
            {
                int room = end - x;
                int used = room < 8 ? Walk(x, room) : BuildSegment(Pick(), x, room);
                x += Mathf.Max(1, used);
            }
            // ボス部屋は平らにする。高さは基準に向けて maxStep ずつ戻す
            int roomHeight = height + Mathf.Clamp(baseHeight - height, -maxStep, maxStep);
            for (int i = 0; i < bossRoomWidth; i++) SetSurface(end + i, roomHeight);
            height = roomHeight;
        }

        private int BuildSegment(StageSegment segment, int x, int room)
        {
            switch (segment)
            {
                case StageSegment.Hill: return Hill(x, room);
                case StageSegment.Valley: return Valley(x, room);
                case StageSegment.Tower: return Tower(x, room);
                case StageSegment.Cave: return Cave(x, room);
                case StageSegment.Pillars: return Pillars(x, room);
                case StageSegment.IslandPit: return IslandPit(x, room);
                default: return Walk(x, room);
            }
        }

        // ---------- 区間 ----------
        // どれも x から何マス使ったかを返す。height は区間の終わりの地面の高さに更新する

        // 起伏: 段差をつけて平らな地面を続ける。ときどき浮いた足場を置く
        private int Walk(int x, int room)
        {
            int length = Mathf.Min(Range(4, 10), room);
            height = ClampHeight(height + Range(-maxStep, maxStep));
            Flat(x, length, height);
            if (length >= 4 && rng.NextDouble() < 0.35) Platform(x + Range(0, length - 3), Range(3, 5), height + jumpReach);
            return length;
        }

        // 丘: 階段で登り、てっぺんを歩いて、階段で下りる
        private int Hill(int x, int room)
        {
            int steps = Range(1, 2);
            int stepWidth = Range(2, 3);
            int top = Range(3, 6);
            int length = steps * stepWidth * 2 + top;
            if (length > room) return Walk(x, room);
            int start = height;
            int i = x;
            for (int s = 1; s <= steps; s++, i += stepWidth) Flat(i, stepWidth, ClampHeight(start + s * maxStep));
            int peak = ClampHeight(start + steps * maxStep);
            Flat(i, top, peak);
            i += top;
            AddItemSpot(i - top / 2, peak);
            for (int s = steps - 1; s >= 0; s--, i += stepWidth) Flat(i, stepWidth, ClampHeight(start + s * maxStep));
            height = start;
            return length;
        }

        // 谷: 階段で下り、底を歩いて、階段で上がる。底には柱を1本立てることがある
        private int Valley(int x, int room)
        {
            int steps = 2;
            int stepWidth = Range(2, 3);
            int floor = Range(4, 8);
            int length = steps * stepWidth * 2 + floor;
            if (length > room || height - steps * maxStep < minHeight) return Walk(x, room);
            int start = height;
            int i = x;
            for (int s = 1; s <= steps; s++, i += stepWidth) Flat(i, stepWidth, start - s * maxStep);
            int bottomY = start - steps * maxStep;
            Flat(i, floor, bottomY);
            if (floor >= 6 && rng.NextDouble() < 0.5) SetSurface(i + floor / 2, bottomY + maxStep);
            i += floor;
            for (int s = steps - 1; s >= 0; s--, i += stepWidth) Flat(i, stepWidth, start - s * maxStep);
            height = start;
            return length;
        }

        // 足場の塔: 平らな地面の上に、左右交互に足場を積む。てっぺんにアイテム
        private int Tower(int x, int room)
        {
            int length = Range(9, 12);
            if (length > room) return Walk(x, room);
            Flat(x, length, height);
            int tiers = Range(2, 3);
            int y = height;
            for (int t = 0; t < tiers; t++)
            {
                y += jumpReach;
                int pLength = Range(3, 4);
                int px = t % 2 == 0 ? x + 1 : x + length - 1 - pLength;
                Platform(px, pLength, y);
                if (t == tiers - 1) AddItemSpot(px + pLength / 2, y);
            }
            return length;
        }

        // 洞窟: 低い天井のある通路。天井の上にも乗れる
        private int Cave(int x, int room)
        {
            int length = Range(8, 14);
            if (length > room) return Walk(x, room);
            Flat(x, length, height);
            // 天井の下は 4 マス空ける。入口と出口は 1 マス空ける
            for (int i = 1; i < length - 1; i++)
                for (int y = height + 5; y <= height + 6; y++) SetTile(x + i, y);
            // 天井に上がる足場
            Platform(x - 2, 2, height + jumpReach);
            AddItemSpot(x + length / 2, height + 6);
            return length;
        }

        // 柱: 平らな地面に、跳び越える柱を何本か立てる
        private int Pillars(int x, int room)
        {
            int length = Range(9, 13);
            if (length > room) return Walk(x, room);
            Flat(x, length, height);
            for (int i = 2; i < length - 1; i += Range(3, 4)) SetSurface(x + i, ClampHeight(height + maxStep));
            return length;
        }

        // 浮島の穴: 浅い穴の上に、足場を飛び石のように並べる。落ちても底から階段で上がれる
        private int IslandPit(int x, int room)
        {
            int length = Range(8, 12);
            int depth = 3;
            if (length > room || height - depth < minHeight) return Walk(x, room);
            int floorY = height - depth;
            Flat(x, length, floorY);
            // 両端の壁の内側に、1 段の足がかり
            SetSurface(x, floorY + maxStep);
            SetSurface(x + length - 1, floorY + maxStep);
            for (int i = 2; i < length - 2; i += 3) Platform(i + x, 2, height);
            // 次の区間は、穴の出口の足がかりの高さからつなぐ
            height = floorY + maxStep;
            return length;
        }

        // ---------- 部品 ----------

        private void Flat(int x, int length, int y)
        {
            for (int i = 0; i < length; i++) SetSurface(x + i, y);
        }

        private void Platform(int x, int length, int y)
        {
            for (int i = 0; i < length; i++) SetTile(x + i, y);
        }

        // 中央からの距離 offset の列の地面の高さ
        private void SetSurface(int offset, int y) => surface[Column(offset)] = y;

        private void SetTile(int offset, int y) => tilemap.SetTile(new Vector3Int(Column(offset), y, 0), groundTile);

        private void AddItemSpot(int offset, int groundY)
        {
            var spot = new Vector3(Column(offset) + 0.5f, groundY + 1.6f, 0f);
            (dir > 0 ? itemSpotsRight : itemSpotsLeft).Add(spot);
        }

        // 右側は offset そのまま、左側は鏡写しの列
        private int Column(int offset) => dir > 0 ? offset : -offset - 1;

        private int ClampHeight(int y) => Mathf.Clamp(y, minHeight, maxHeight);

        // min〜max(両端を含む)
        private int Range(int min, int max) => rng.Next(min, max + 1);

        private StageSegment Pick()
        {
            float total = 0f;
            foreach (var s in segments) total += s.weight;
            double pick = rng.NextDouble() * total;
            foreach (var s in segments)
            {
                pick -= s.weight;
                if (pick < 0) return s.segment;
            }
            return StageSegment.Walk;
        }

        private void PlaceItems()
        {
            if (itemPrefabs.Length == 0) return;
            foreach (var spots in new[] { itemSpotsLeft, itemSpotsRight })
            {
                // ごほうびの場所から、重ならないように選ぶ
                for (int i = 0; i < itemsPerSide && spots.Count > 0; i++)
                {
                    int k = rng.Next(spots.Count);
                    var prefab = itemPrefabs[rng.Next(itemPrefabs.Length)];
                    if (prefab != null) Instantiate(prefab, spots[k], Quaternion.identity, itemsParent);
                    spots.RemoveAt(k);
                }
            }
        }

        // x の位置の地面の上。height は地面からの高さ
        public Vector3 StandingPoint(float x, float heightAboveGround)
        {
            int column = Mathf.FloorToInt(x);
            int top = surface.TryGetValue(column, out int y) ? y : baseHeight;
            return new Vector3(column + 0.5f, top + 1 + heightAboveGround, 0f);
        }
    }
}
