using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace Drop
{
    // タイトルとポーズで共通の画面(設定・遊び方)と、結果の画面。
    public static class MenuScreens
    {
        // 画面全体を暗くする板と、中央の枠。見出しは見出しの書体で、下に飾り線。戻り値は枠
        public static RectTransform Window(RectTransform canvas, string name, string title, Vector2 size, out RectTransform root)
        {
            root = UiKit.Rect(canvas, name);
            UiKit.Stretch(root);
            var dim = UiKit.Picture(root, "Dim", Lighting.WhitePixel, new Color(0.02f, 0f, 0.03f, 0.7f), false);
            dim.raycastTarget = true;
            UiKit.Stretch(dim.rectTransform);
            var frame = UiKit.Panel(root, "Frame");
            UiKit.Place(frame.rectTransform, new Vector2(0.5f, 0.5f), Vector2.zero, size);
            var heading = UiKit.Heading(frame.transform, title, UiKit.HeadingSize, UiKit.Accent, TextAnchor.MiddleCenter);
            heading.name = "Heading";
            UiKit.Place(heading.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -62f), new Vector2(size.x, 80f), new Vector2(0.5f, 0.5f));
            var rule = UiKit.Ornament(frame.transform, "Rule", size.x - 120f);
            UiKit.Place(rule, new Vector2(0.5f, 1f), new Vector2(0f, -116f), rule.sizeDelta, new Vector2(0.5f, 0.5f));
            return frame.rectTransform;
        }

        public static Selectable Settings(RectTransform canvas, Action onBack, out RectTransform root)
        {
            var frame = Window(canvas, "Settings", "Settings", new Vector2(900f, 820f), out root);
            var column = UiKit.Column(frame, "Items", 18f);
            UiKit.Place(column, new Vector2(0.5f, 1f), new Vector2(0f, -156f), new Vector2(780f, 600f));
            var language = UiKit.Button(column, "Language: English", new Vector2(760f, 78f),
                () => GameSettings.Japanese = !GameSettings.Japanese);
            var music = UiKit.Slider(column, "Music", GameSettings.MusicVolume, v => GameSettings.MusicVolume = v);
            var sfx = UiKit.Slider(column, "Sounds", GameSettings.SfxVolume, v => GameSettings.SfxVolume = v);
            var shake = UiKit.Toggle(column, "Screen Shake", GameSettings.ScreenShake, v => GameSettings.ScreenShake = v);
            var full = UiKit.Toggle(column, "Fullscreen", GameSettings.Fullscreen, v => GameSettings.Fullscreen = v);
            var back = UiKit.Button(column, "Back", new Vector2(360f, 80f), onBack);
            UiKit.LinkVertical(language, music, sfx, shake, full, back);
            return language;
        }

        public static Selectable HowToPlay(RectTransform canvas, Action onBack, out RectTransform root)
        {
            var frame = Window(canvas, "HowToPlay", "The Wanderer's Creed", new Vector2(1400f, 900f), out root);
            var body = UiKit.Label(frame, HowToPlayText, UiKit.Body, UiKit.TextColor, TextAnchor.UpperLeft);
            body.SetWords(HowToPlayText,
                "<color=" + Gold + ">魔法の洞窟へ</color>\n" +
                "誰もが魔法を使う世界で、ひとりの旅人が杖を持たずに洞窟へ潜る。頼れるのは鉄靴のドロップキック。砂時計が尽きるまで生き延びるか、洞窟の両端を支配する二人の大魔導士を倒そう。\n\n" +
                "<color=" + Gold + ">操作</color>\nA / D　移動　　　Space　ジャンプ　　　Shift　ジャンプ台　　　Esc　一時停止\n" +
                "空中でSpaceを押すとドロップキック。急降下中は無敵になり、敵を蹴ると再び跳べる。地面を蹴れば岩を砕ける。\n" +
                "Shiftで、向いている方向の足元にジャンプ台を置ける。踏むと高く跳ね上がる。しばらく待たないと次は置けず、置ける数にも限りがある。\n\n" +
                "<color=" + Gold + ">探索の心得</color>\n魂のかけらを集め、レベルが上がったら強化をひとつ選ぼう。靴や帯、お守りの光はレア度を示す。時間がたつほど洞窟は危険になる。");
            body.horizontalOverflow = HorizontalWrapMode.Wrap;
            body.verticalOverflow = VerticalWrapMode.Truncate;
            body.resizeTextForBestFit = true;
            body.resizeTextMinSize = UiKit.Small;
            body.resizeTextMaxSize = UiKit.Body;
            UiKit.Place(body.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -150f), new Vector2(1260f, 600f));
            var back = UiKit.Button(frame, "Back", new Vector2(360f, 80f), onBack);
            UiKit.Place((RectTransform)back.transform, new Vector2(0.5f, 0f), new Vector2(0f, 40f), new Vector2(360f, 80f));
            return back;
        }

        private const string Gold = "#d6ac5c";

        private const string HowToPlayText =
            "<color=" + Gold + ">Into the Sorcerous Depths</color>\n" +
            "In a world where all wield magic, one wanderer descends without a wand. " +
            "Your only weapon is an iron-shod drop kick. Outlast the hourglass, " +
            "or kick down the two Archmages who rule the ends of the cavern.\n\n" +
            "<color=" + Gold + ">Controls</color>\n" +
            "A / D  Move        Space  Jump        Shift  Jump Pad        Esc  Pause\n" +
            "Space in midair  Drop Kick. You cannot be harmed while diving, " +
            "and striking a foe lets you leap again. Kick the ground to break the rock.\n" +
            "Shift  Place a jump pad on the ground ahead of you. Step on it to spring high. " +
            "It needs a moment to recharge, and only a few can stand at once.\n\n" +
            "<color=" + Gold + ">Counsel</color>\n" +
            "Gather soul shards to rise in level, and choose one boon each time. " +
            "Claim boots, belts and charms. Their glow reveals their rarity. " +
            "The longer you linger, the darker the depths become.";

        public struct ResultData
        {
            public string Title;
            public Color TitleColor;
            public string Rank;
            public float Seconds;
            public int Level;
            public int Kills;
            public int Bosses;
            public int BossTotal;
            public int Items;
            public int Seed;
        }

        public static Selectable Result(RectTransform canvas, ResultData d, Action onRetry, Action onTitle, out RectTransform root)
        {
            var frame = Window(canvas, "Result", d.Title, new Vector2(1040f, 780f), out root);
            var heading = frame.Find("Heading");
            if (heading != null && heading.TryGetComponent(out Text headingText)) headingText.color = d.TitleColor;

            if (!string.IsNullOrEmpty(d.Rank))
            {
                var rankLabel = UiKit.Label(frame, "Rank", UiKit.Body, UiKit.SubText, TextAnchor.MiddleCenter);
                UiKit.Place(rankLabel.rectTransform, new Vector2(1f, 1f), new Vector2(-150f, -172f), new Vector2(220f, 48f), new Vector2(0.5f, 0.5f));
                var rank = UiKit.Heading(frame, d.Rank, 168, RankColor(d.Rank), TextAnchor.MiddleCenter);
                UiKit.Place(rank.rectTransform, new Vector2(1f, 1f), new Vector2(-150f, -300f), new Vector2(220f, 200f), new Vector2(0.5f, 0.5f));
            }

            var rows = new List<(string, string, PixelIcons.Icon)>
            {
                ("Time", $"{(int)d.Seconds / 60}:{(int)d.Seconds % 60:00}", PixelIcons.Icon.Hourglass),
                ("Level", d.Level.ToString(), PixelIcons.Icon.Gem),
                ("Foes Slain", d.Kills.ToString(), PixelIcons.Icon.Skull),
                ("Archmages Slain", $"{d.Bosses} / {d.BossTotal}", PixelIcons.Icon.Crown),
                ("Relics Claimed", d.Items.ToString(), PixelIcons.Icon.Bag),
            };
            for (int i = 0; i < rows.Count; i++)
            {
                float y = -172f - i * 74f;
                var icon = UiKit.Picture(frame, "Icon", PixelIcons.Get(rows[i].Item3), Color.white);
                UiKit.Place(icon.rectTransform, new Vector2(0f, 1f), new Vector2(90f, y), new Vector2(45f, 45f), new Vector2(0.5f, 0.5f));
                var label = UiKit.Label(frame, rows[i].Item1, UiKit.Body, UiKit.SubText, TextAnchor.MiddleLeft);
                UiKit.Place(label.rectTransform, new Vector2(0f, 1f), new Vector2(140f, y), new Vector2(360f, 60f), new Vector2(0f, 0.5f));
                var value = UiKit.Number(frame, rows[i].Item2, UiKit.TextColor, TextAnchor.MiddleRight);
                UiKit.Place(value.rectTransform, new Vector2(0f, 1f), new Vector2(680f, y), new Vector2(240f, 60f), new Vector2(1f, 0.5f));
            }
            var seed = UiKit.Label(frame, $"Seed {d.Seed}", UiKit.Small, UiKit.SubText, TextAnchor.LowerCenter);
            seed.SetWords($"Seed {d.Seed}", $"シード {d.Seed}");
            UiKit.Place(seed.rectTransform, new Vector2(0.5f, 0f), new Vector2(0f, 26f), new Vector2(600f, 40f), new Vector2(0.5f, 0f));

            var retry = UiKit.Button(frame, "Rise Again", new Vector2(360f, 84f), onRetry);
            UiKit.Place((RectTransform)retry.transform, new Vector2(0.5f, 0f), new Vector2(-200f, 86f), new Vector2(360f, 84f), new Vector2(0.5f, 0f));
            var title = UiKit.Button(frame, "Return to Title", new Vector2(360f, 84f), onTitle);
            UiKit.Place((RectTransform)title.transform, new Vector2(0.5f, 0f), new Vector2(200f, 86f), new Vector2(360f, 84f), new Vector2(0.5f, 0f));
            var nav1 = new Navigation { mode = Navigation.Mode.Explicit, selectOnRight = title, selectOnLeft = title };
            var nav2 = new Navigation { mode = Navigation.Mode.Explicit, selectOnLeft = retry, selectOnRight = retry };
            retry.navigation = nav1;
            title.navigation = nav2;
            return retry;
        }

        private static Color RankColor(string rank)
        {
            switch (rank)
            {
                case "S": return new Color(1f, 0.82f, 0.36f);
                case "A": return new Color(0.92f, 0.36f, 0.42f);
                case "B": return new Color(0.62f, 0.56f, 0.92f);
                case "C": return new Color(0.56f, 0.82f, 0.6f);
                default: return UiKit.SubText;
            }
        }
    }
}
