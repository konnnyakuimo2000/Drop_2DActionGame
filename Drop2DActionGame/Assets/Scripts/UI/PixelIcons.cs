using System.Collections.Generic;
using UnityEngine;

namespace Drop
{
    // UI 用の小さなドット絵のアイコン。文字で描いた絵から、実行時にスプライトを作る
    public static class PixelIcons
    {
        public enum Icon { Heart, Gem, Skull, Hourglass, Crown, Sword, Shield, Boot, Wing, Bolt, Clover, Bag, Magnet, Arrow }

        private static readonly Dictionary<Icon, Sprite> cache = new Dictionary<Icon, Sprite>();

        private static readonly Dictionary<char, Color32> palette = new Dictionary<char, Color32>
        {
            { 'o', new Color32(18, 14, 26, 255) }, { 'r', new Color32(232, 72, 76, 255) }, { 'R', new Color32(255, 160, 160, 255) },
            { 'y', new Color32(255, 207, 90, 255) }, { 'Y', new Color32(255, 240, 176, 255) }, { 'b', new Color32(58, 160, 232, 255) },
            { 'B', new Color32(168, 228, 255, 255) }, { 'g', new Color32(63, 174, 90, 255) }, { 'G', new Color32(168, 240, 168, 255) },
            { 'k', new Color32(154, 150, 168, 255) }, { 'K', new Color32(232, 228, 240, 255) }, { 'n', new Color32(138, 90, 50, 255) },
            { 'N', new Color32(200, 154, 106, 255) }, { 'W', new Color32(238, 244, 255, 255) }, { 'p', new Color32(176, 106, 216, 255) },
        };

        private static readonly Dictionary<Icon, string[]> art = new Dictionary<Icon, string[]>
        {
            { Icon.Heart, new[] { ".oo...oo.", "oRro.orro", "oRrrorrro", "orrrrrrro", ".orrrrro.", "..orrro..", "...oro...", "....o....", "........." } },
            { Icon.Gem, new[] { "...ooo...", "..oBBbo..", ".oBBbbbo.", "obBbbbbbo", ".obbbbbo.", "..obbbo..", "...obo...", "....o....", "........." } },
            { Icon.Skull, new[] { "..ooooo..", ".oKKKKKo.", "oKKKKKKKo", "oKooKooKo", "oKooKooKo", ".oKKoKKo.", "..oKKKo..", "..oKoKo..", "..ooooo.." } },
            { Icon.Hourglass, new[] { "ooooooooo", "onnnnnnno", ".oYYYYYo.", "..oYYYo..", "...oYo...", "..o.Y.o..", ".o.YYY.o.", "onnnnnnno", "ooooooooo" } },
            { Icon.Crown, new[] { ".........", "o...o...o", "oyo.oyo.o", "oyyoyyyyo", "oyYyYyYyo", "oyyyyyyyo", "ooooooooo", ".........", "........." } },
            { Icon.Sword, new[] { ".......oo", "......oKo", ".....oKo.", ".o..oKo..", "..ooKo...", "...oKo...", "..onoo...", ".ono.o...", ".oo......" } },
            { Icon.Shield, new[] { "ooooooooo", "oKKKbKKKo", "oKbbbbbKo", "oKbbbbbKo", ".oKbbbKo.", ".oKbbbKo.", "..oKbKo..", "...oKo...", "....o...." } },
            { Icon.Boot, new[] { "..oooo...", "..onno...", "..onno...", "..onno...", "..onnoooo", ".onnnnnno", ".oNNNNNNo", ".oooooooo", "........." } },
            { Icon.Wing, new[] { ".......oo", ".....ooWo", "...ooWWWo", ".ooWWWWo.", "oWWWWWo..", ".ooWWWo..", "...ooWo..", ".....oo..", "........." } },
            { Icon.Bolt, new[] { "....oooo.", "...oyyyo.", "..oyyyo..", ".oyyyyooo", ".oooyyyyo", "...oyyyo.", "..oyyo...", ".oyo.....", ".oo......" } },
            { Icon.Clover, new[] { ".oo...oo.", "oGgo.oGgo", "oggo.oggo", ".oogggoo.", ".oogggoo.", "oggo.oggo", "oGgo.oGgo", ".oo.n.oo.", "....n...." } },
            { Icon.Bag, new[] { "...ooo...", "..onyno..", "...ono...", ".oonnnoo.", "onnNNNnno", "onNyyyNno", "onNyyyNno", ".onnnnno.", "..ooooo.." } },
            { Icon.Magnet, new[] { "ooo...ooo", "oKo...oKo", "oro...obo", "oro...obo", "orro.obbo", ".orrobbo.", "..orrbo..", "...ooo...", "........." } },
            { Icon.Arrow, new[] { "o........", "oyo......", "oyyo.....", "oyyyo....", "oyyyyo...", "oyyyo....", "oyyo.....", "oyo......", "o........" } },
        };

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() => cache.Clear();

        public static Sprite Get(Icon icon)
        {
            if (cache.TryGetValue(icon, out var sprite) && sprite != null) return sprite;
            var rows = art[icon];
            int h = rows.Length, w = rows[0].Length;
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.DontSave };
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    char c = x < rows[y].Length ? rows[y][x] : '.';
                    tex.SetPixel(x, h - 1 - y, palette.TryGetValue(c, out var col) ? col : new Color32(0, 0, 0, 0));
                }
            tex.Apply();
            sprite = Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f), 100f);
            sprite.hideFlags = HideFlags.DontSave;
            cache[icon] = sprite;
            return sprite;
        }

        public static Icon ForStat(StatType stat)
        {
            switch (stat)
            {
                case StatType.MaxHP: return Icon.Heart;
                case StatType.Attack: return Icon.Sword;
                case StatType.Defense: return Icon.Shield;
                case StatType.MoveSpeed: return Icon.Boot;
                case StatType.JumpPower: return Icon.Wing;
                case StatType.DropKickSpeed: return Icon.Bolt;
                case StatType.Luck: return Icon.Clover;
                case StatType.DropRate: return Icon.Bag;
                case StatType.PickupRange: return Icon.Magnet;
                default: return Icon.Gem;
            }
        }
    }
}
