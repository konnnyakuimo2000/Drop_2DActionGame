using System;
using UnityEngine;
using UnityEngine.Tilemaps;
using Object = UnityEngine.Object;
using Use = Drop.CaveRandom.Use;

namespace Drop
{
    // 洞窟の場所ごとの見た目
    public enum Biome { Shrine, Fungal, Ember, FungalLair, EmberLair }

    // 岩の色。deep が一番暗く、crust は地表(上が空いている面)の色
    [Serializable]
    public struct BiomePalette
    {
        public Color32 deep;
        public Color32 mid;
        public Color32 light;
        public Color32 crust;
        public Color32 crustLight;
        public Color32 accent;
    }

    // 地形のタイルを実行時に作る。4方向のどこが空いているか(16通り)× 模様 3 種 × 明るさ 3 段と、奥の壁 4 種 × 明るさ 3 段
    // 明るさの段は、場所ごとのむらを出して同じ模様の繰り返しを目立たなくするため
    // 1マスは 32×32 ピクセル(32 ピクセルで 1 マス)。継ぎ目が出ないように、まわりに 1 ピクセルの余白を足して並べる
    // 模様は CaveRandom の周期ノイズで描く。周期を 32 ピクセルの約数にして、となりのタイルと模様がつながるようにする
    public class CaveTileSet
    {
        public const int Size = 32;
        private const int Cell = Size + 2;
        private const int Variants = 3;
        private const int BackVariants = 4;
        public const int Shades = 3;
        private static readonly float[] shadeLevels = { 0.8f, 0.93f, 1.06f };

        // 空いている方向のビット
        public const int OpenUp = 1, OpenDown = 2, OpenLeft = 4, OpenRight = 8;

        private readonly Tile[] ground = new Tile[16 * Variants * Shades];
        private readonly Tile[] back = new Tile[BackVariants * Shades];
        private readonly Texture2D groundAtlas;
        private readonly Texture2D backAtlas;

        public BiomePalette Palette { get; }
        // 絵が消えていない(Play をまたいでも使える)
        public bool IsValid => groundAtlas != null && backAtlas != null && ground[0] != null;

        public static BiomePalette DefaultPalette(Biome biome)
        {
            switch (biome)
            {
                case Biome.Fungal:
                    return Make("1f3a31", "35624f", "5c9278", "4fbf6a", "a8f0a0", "6fe2ff");
                case Biome.Ember:
                    return Make("3a2420", "66392e", "985a48", "b0582e", "ffa04a", "ffc24a");
                case Biome.FungalLair:
                    return Make("2a2040", "48385f", "725c99", "8a5ac8", "d8a8ff", "c47ae8");
                case Biome.EmberLair:
                    // 熾火の巣: 赤を使わず、黒い石と金色にする(溶岩が見えやすくなるように)
                    return Make("1b1c26", "2d2f40", "4a4d66", "5b5f7e", "a9aed0", "ffd86a");
                default:
                    return Make("2e3448", "535b78", "8a94b4", "9aa4bc", "d8e0f0", "ffcf5a");
            }
        }

        private static BiomePalette Make(string deep, string mid, string light, string crust, string crustLight, string accent) =>
            new BiomePalette { deep = Hex(deep), mid = Hex(mid), light = Hex(light), crust = Hex(crust), crustLight = Hex(crustLight), accent = Hex(accent) };

        private static Color32 Hex(string h) => ColorUtility.TryParseHtmlString("#" + h, out var c) ? (Color32)c : new Color32(255, 0, 255, 255);

        public CaveTileSet(BiomePalette palette, int seed)
        {
            Palette = palette;
            groundAtlas = NewAtlas(12, 12, "CaveGround");
            for (int v = 0; v < Variants; v++)
            {
                // 模様違いごとに別の鍵を使う。同じ模様違いなら、空いている方向が違っても中の模様は同じ
                var keys = CaveRandom.Keys(seed, v);
                for (int mask = 0; mask < 16; mask++)
                {
                    var pixels = GroundPixels(mask, v, keys);
                    for (int s = 0; s < Shades; s++)
                    {
                        int index = (mask * Variants + v) * Shades + s;
                        ground[index] = MakeTile(groundAtlas, index % 12, index / 12, Scale(pixels, shadeLevels[s]), Tile.ColliderType.Grid);
                    }
                }
            }
            groundAtlas.Apply(false, true);

            backAtlas = NewAtlas(BackVariants, Shades, "CaveBack");
            for (int v = 0; v < BackVariants; v++)
            {
                var pixels = BackPixels(CaveRandom.Keys(seed, v));
                for (int s = 0; s < Shades; s++)
                    back[v * Shades + s] = MakeTile(backAtlas, v, s, Scale(pixels, shadeLevels[s] * 0.95f), Tile.ColliderType.None);
            }
            backAtlas.Apply(false, true);
        }

        // mask は空いている方向のビット。variant 2 は鉱石の混じった模様。shade は明るさの段(0 が暗い)
        public TileBase Ground(int mask, int variant, int shade) =>
            ground[((mask & 15) * Variants + Mathf.Abs(variant) % Variants) * Shades + Mathf.Clamp(shade, 0, Shades - 1)];

        public TileBase Background(int variant, int shade) =>
            back[(Mathf.Abs(variant) % BackVariants) * Shades + Mathf.Clamp(shade, 0, Shades - 1)];

        private static Color32[] Scale(Color32[] pixels, float k)
        {
            var result = new Color32[pixels.Length];
            for (int i = 0; i < pixels.Length; i++)
            {
                var p = pixels[i];
                result[i] = new Color32((byte)Mathf.Min(255f, p.r * k), (byte)Mathf.Min(255f, p.g * k), (byte)Mathf.Min(255f, p.b * k), p.a);
            }
            return result;
        }

        public void Destroy()
        {
            foreach (var t in ground) Release(t);
            foreach (var t in back) Release(t);
            Release(groundAtlas);
            Release(backAtlas);
        }

        private static void Release(Object o)
        {
            if (o == null) return;
            if (Application.isPlaying) Object.Destroy(o);
            else Object.DestroyImmediate(o);
        }

        private static Texture2D NewAtlas(int cols, int rows, string name) =>
            new Texture2D(cols * Cell, rows * Cell, TextureFormat.RGBA32, false)
            {
                name = name,
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp,
                hideFlags = HideFlags.DontSave,
            };

        // タイルを atlas の (col, row) に書き、まわりの余白には端のピクセルを伸ばす
        private static Tile MakeTile(Texture2D atlas, int col, int row, Color32[] pixels, Tile.ColliderType collider)
        {
            int ox = col * Cell, oy = row * Cell;
            var block = new Color32[Cell * Cell];
            for (int y = 0; y < Cell; y++)
                for (int x = 0; x < Cell; x++)
                {
                    int sx = Mathf.Clamp(x - 1, 0, Size - 1), sy = Mathf.Clamp(y - 1, 0, Size - 1);
                    block[y * Cell + x] = pixels[sy * Size + sx];
                }
            atlas.SetPixels32(ox, oy, Cell, Cell, block);
            var sprite = Sprite.Create(atlas, new Rect(ox + 1, oy + 1, Size, Size), new Vector2(0.5f, 0.5f), Size, 0, SpriteMeshType.FullRect);
            sprite.hideFlags = HideFlags.DontSave;
            var tile = ScriptableObject.CreateInstance<Tile>();
            tile.hideFlags = HideFlags.DontSave;
            tile.sprite = sprite;
            tile.colliderType = collider;
            return tile;
        }

        private Color32[] GroundPixels(int mask, int variant, uint[] k)
        {
            var p = Palette;
            var pixels = new Color32[Size * Size];
            bool up = (mask & OpenUp) != 0, down = (mask & OpenDown) != 0, left = (mask & OpenLeft) != 0, right = (mask & OpenRight) != 0;
            for (int y = 0; y < Size; y++)
            {
                for (int x = 0; x < Size; x++)
                {
                    float n = 0.6f * CaveRandom.PeriodicNoise(x / 8f, y / 8f, 4, 4, k[(int)Use.RockShade])
                        + 0.4f * CaveRandom.PeriodicNoise(x / 4f, y / 4f, 8, 8, k[(int)Use.RockShadeFine]);
                    Color c = Color.Lerp(p.deep, p.mid, Mathf.SmoothStep(0f, 1f, n));
                    // 地層の筋(横に長く、縦に細い)
                    if (CaveRandom.PeriodicNoise(x / 16f, y / 4f, 2, 8, k[(int)Use.Strata]) > 0.78f) c = Color.Lerp(c, p.light, 0.25f);
                    if (CaveRandom.Value(x, y, k[(int)Use.Grain]) < 0.03f) c = Color.Lerp(c, p.light, 0.65f);
                    // 鉱石の小さな粒(2×2 の粒が、ところどころに光る)
                    if (variant == 2 && CaveRandom.Value(x / 2, y / 2, k[(int)Use.OreChance]) < 0.06f)
                        c = CaveRandom.Value(x, y, k[(int)Use.OreSparkle]) < 0.4f ? Color.Lerp(p.accent, Color.white, 0.5f) : (Color)p.accent;

                    // 地表: 上が空いている面に、模様のある外皮をのせる(厚さは列ごと)
                    int crust = 3 + Mathf.FloorToInt(CaveRandom.PeriodicNoise(x / 8f, 0f, 4, 1, k[(int)Use.CrustDepth]) * 3f);
                    if (up)
                    {
                        if (y == Size - 1) c = p.crustLight;
                        else if (y >= Size - crust) c = CaveRandom.Value(x, y, k[(int)Use.CrustSpeck]) < 0.15f ? p.crustLight : p.crust;
                        else if (y == Size - crust - 1) c = Color.Lerp(c, p.deep, 0.6f);
                    }
                    if (down && y <= 1) c = Color.Lerp(c, Color.black, y == 0 ? 0.45f : 0.25f);
                    if (left && x <= 1) c = Color.Lerp(c, p.light, x == 0 ? 0.35f : 0.15f);
                    if (right && x >= Size - 2) c = Color.Lerp(c, p.light, x == Size - 1 ? 0.35f : 0.15f);
                    c.a = 1f;
                    pixels[y * Size + x] = c;
                }
            }
            // 2方向が空いている角は丸める(透けた部分は奥の壁が見える)
            if (up && left) Cut(pixels, 0, Size - 1, 1, -1);
            if (up && right) Cut(pixels, Size - 1, Size - 1, -1, -1);
            if (down && left) Cut(pixels, 0, 0, 1, 1);
            if (down && right) Cut(pixels, Size - 1, 0, -1, 1);
            return pixels;
        }

        private static void Cut(Color32[] pixels, int x, int y, int dx, int dy)
        {
            var clear = new Color32(0, 0, 0, 0);
            pixels[y * Size + x] = clear;
            pixels[y * Size + x + dx] = clear;
            pixels[(y + dy) * Size + x] = clear;
        }

        private Color32[] BackPixels(uint[] k)
        {
            var p = Palette;
            Color deep = Color.Lerp(p.deep, Color.black, 0.3f), mid = Color.Lerp(p.mid, Color.black, 0.42f);
            var pixels = new Color32[Size * Size];
            for (int y = 0; y < Size; y++)
                for (int x = 0; x < Size; x++)
                {
                    float n = 0.65f * CaveRandom.PeriodicNoise(x / 8f, y / 8f, 4, 4, k[(int)Use.BackShade])
                        + 0.35f * CaveRandom.PeriodicNoise(x / 4f, y / 4f, 8, 8, k[(int)Use.BackShadeFine]);
                    Color c = Color.Lerp(deep, mid, n);
                    // 縦の筋で奥行きを出す
                    if (CaveRandom.PeriodicNoise(x / 2f, y / 16f, 16, 2, k[(int)Use.BackCrack]) > 0.8f) c = Color.Lerp(c, Color.black, 0.3f);
                    c.a = 1f;
                    pixels[y * Size + x] = c;
                }
            return pixels;
        }
    }
}
