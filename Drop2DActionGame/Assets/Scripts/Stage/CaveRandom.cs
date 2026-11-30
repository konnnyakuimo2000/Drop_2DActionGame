using System;

namespace Drop
{
    // 洞窟の見た目の模様に使う、座標から決まる乱数(ハッシュ)とノイズ
    //
    // 使い道: 岩の濃淡・地層の筋・粒・鉱石・地表の苔や草・垂れ苔・奥の壁・バイオームの境目のぼかし・飾りの向きなど、見た目の模様だけに使う
    //   同じ座標・用途・シード値なら必ず同じ値になる。描く順番やスレッドに左右されないので、区画を別々に描いても、壊れた所だけ描き直しても絵がずれない
    //   ステージのシード値を混ぜるので、シード値が違えば模様も変わり、同じシード値なら同じ見た目に戻せる
    // 使わないもの: 地形の形や敵の出現、ドロップなど、遊びに関わる乱数。地形の形は StageGenerator が System.Random と Mathf.PerlinNoise で、
    //   敵やドロップは UnityEngine.Random で決める(順番に引けばよく、座標から引き直す必要がないため)
    //
    // 作り方: MurmurHash3 の仕上げ処理 fmix32(作者の Austin Appleby がパブリックドメインとしている)を使い、
    //   シード値 → 模様違いの番号 → 用途 → x → y の順に、1 つ足すたびに混ぜ直す。どれか 1 つが 1 違うだけで結果はまったく別になり、用途どうしの模様も似ない
    //   暗号には使えない。Unity の機能を使わないので、別のスレッドからも呼べる
    public static class CaveRandom
    {
        // 用途。値が模様に効くので、並びは変えずに末尾へ足す
        public enum Use
        {
            RockEdge, RockEdgeFine, RockShade, RockShadeFine, Strata, Grain,
            OreRegion, OreBlob, OreChance, OreSparkle,
            CrustDepth, CrustSpeck, EmberGlow,
            Tuft, TuftHeight, TuftGlow, EmberSpark, Drip, DripLength,
            BackShade, BackShadeFine, BackCrack, BackSpeck,
            BiomeEdge, BiomeDither, DecorFlip, TileVariant, TileShade, TileShadeDither,
        }

        // バイオームの境目のゆらぎの幅(マス、±)
        public const float BiomeWobbleRange = 3.5f;

        private static readonly int UseCount = Enum.GetValues(typeof(Use)).Length;

        // MurmurHash3 の fmix32。入力が 1 ビット違えば、出力のおよそ半分のビットが変わる
        public static uint Mix(uint h)
        {
            unchecked
            {
                h ^= h >> 16;
                h *= 0x85ebca6bu;
                h ^= h >> 13;
                h *= 0xc2b2ae35u;
                h ^= h >> 16;
                return h;
            }
        }

        // 用途とシード値から作る鍵。sub を変えると、同じ用途でも別の模様になる(タイルの模様違いなど)
        // 1 ピクセルに何度も使うので、描く前に Keys でまとめて作っておく
        public static uint Key(Use use, int seed, int sub = 0)
        {
            unchecked
            {
                // Mix(0) は 0 なので、シード値が 0 でも混ざるように定数(黄金比 × 2^32)を重ねる
                uint h = Mix((uint)seed ^ 0x9e3779b9u);
                h = Mix(h + (uint)sub);
                return Mix(h + (uint)use);
            }
        }

        // すべての用途の鍵。keys[(int)use] で引く
        public static uint[] Keys(int seed, int sub = 0)
        {
            var keys = new uint[UseCount];
            for (int i = 0; i < keys.Length; i++) keys[i] = Key((Use)i, seed, sub);
            return keys;
        }

        public static uint Hash(int x, int y, uint key)
        {
            unchecked
            {
                return Mix(Mix(key + (uint)x) + (uint)y);
            }
        }

        // 0 以上 1 未満
        public static float Value(int x, int y, uint key) => ToUnit(Hash(x, y, key));

        public static float Value(int x, int y, Use use, int seed) => Value(x, y, Key(use, seed));

        // 値ノイズ: 整数の格子点に Value を置き、間をなめらかにつなぐ(0 以上 1 未満)
        public static float Noise(float x, float y, uint key)
        {
            unchecked
            {
                int x0 = Floor(x), y0 = Floor(y);
                float fx = Smooth(x - x0), fy = Smooth(y - y0);
                // 列ごとの途中の値は、上下の 2 点で使い回す
                uint c0 = Mix(key + (uint)x0), c1 = Mix(key + (uint)(x0 + 1));
                float a = ToUnit(Mix(c0 + (uint)y0)), b = ToUnit(Mix(c1 + (uint)y0));
                float c = ToUnit(Mix(c0 + (uint)(y0 + 1))), d = ToUnit(Mix(c1 + (uint)(y0 + 1)));
                return (a + (b - a) * fx) * (1f - fy) + (c + (d - c) * fx) * fy;
            }
        }

        public static float Noise(float x, float y, Use use, int seed) => Noise(x, y, Key(use, seed));

        // 横は periodX、縦は periodY ごとに繰り返す値ノイズ(タイルの端どうしがつながる)
        public static float PeriodicNoise(float x, float y, int periodX, int periodY, uint key)
        {
            int x0 = Floor(x), y0 = Floor(y);
            float fx = Smooth(x - x0), fy = Smooth(y - y0);
            int xa = Mod(x0, periodX), xb = Mod(x0 + 1, periodX), ya = Mod(y0, periodY), yb = Mod(y0 + 1, periodY);
            float a = Value(xa, ya, key), b = Value(xb, ya, key), c = Value(xa, yb, key), d = Value(xb, yb, key);
            return (a + (b - a) * fx) * (1f - fy) + (c + (d - c) * fx) * fy;
        }

        // バイオームの境目のゆらぎ(マス、±BiomeWobbleRange)。key は Use.BiomeEdge の鍵
        // StageGenerator(マス)と CavePixelRenderer(ピクセル)が同じ式を使い、マスと絵の境目をそろえる
        public static float BiomeWobble(float x, float y, uint key) =>
            (Noise(y * 0.15f, x * 0.05f, key) - 0.5f) * (BiomeWobbleRange * 2f);

        // Math.Floor より速い切り捨て(負の整数ちょうどでは 1 小さくなるが、補間の結果は同じ)
        public static int Floor(float v) => v >= 0f ? (int)v : (int)v - 1;

        // 上位 24 ビットを 0 以上 1 未満にする(float の仮数部に収まる)
        private static float ToUnit(uint h) => (h >> 8) * (1f / 16777216f);

        private static float Smooth(float t) => t * t * (3f - 2f * t);

        private static int Mod(int a, int b) => (a % b + b) % b;
    }
}
