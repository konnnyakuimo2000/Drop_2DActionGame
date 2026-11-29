using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace Drop
{
    // タイトルとポーズで共通の画面(設定・遊び方)と、結果の画面
    public static class MenuScreens
    {
        // 画面全体を暗くする板と、中央の枠。戻り値は枠
        public static RectTransform Window(RectTransform canvas, string name, string title, Vector2 size, out RectTransform root)
        {
            root = UiKit.Rect(canvas, name);
            UiKit.Stretch(root);
            var dim = UiKit.Picture(root, "Dim", Lighting.WhitePixel, new Color(0f, 0f, 0f, 0.6f), false);
            dim.raycastTarget = true;
            UiKit.Stretch(dim.rectTransform);
            var frame = UiKit.Panel(root, "Frame");
            UiKit.Place(frame.rectTransform, new Vector2(0.5f, 0.5f), Vector2.zero, size);
            var heading = UiKit.Label(frame.transform, title, 64, UiKit.Accent, TextAnchor.UpperCenter);
            UiKit.Place(heading.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -24f), new Vector2(size.x, 80f));
            var rule = UiKit.Picture(frame.transform, "Rule", Lighting.WhitePixel, new Color(0.9f, 0.75f, 0.4f, 0.45f), false);
            UiKit.Place(rule.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -118f), new Vector2(size.x - 80f, 2f), new Vector2(0.5f, 0.5f));
            return frame.rectTransform;
        }

        public static Selectable Settings(RectTransform canvas, Action onBack, out RectTransform root)
        {
            var frame = Window(canvas, "Settings", "設定", new Vector2(900f, 720f), out root);
            var column = UiKit.Column(frame, "Items", 18f);
            UiKit.Place(column, new Vector2(0.5f, 1f), new Vector2(0f, -150f), new Vector2(780f, 520f));
            var music = UiKit.Slider(column, "BGM の音量", GameSettings.MusicVolume, v => GameSettings.MusicVolume = v);
            var sfx = UiKit.Slider(column, "効果音の音量", GameSettings.SfxVolume, v => GameSettings.SfxVolume = v);
            var shake = UiKit.Toggle(column, "画面のゆれ", GameSettings.ScreenShake, v => GameSettings.ScreenShake = v);
            var full = UiKit.Toggle(column, "フルスクリーン", GameSettings.Fullscreen, v => GameSettings.Fullscreen = v);
            var back = UiKit.Button(column, "もどる", new Vector2(360f, 80f), onBack);
            UiKit.LinkVertical(music, sfx, shake, full, back);
            return music;
        }

        public static Selectable HowToPlay(RectTransform canvas, Action onBack, out RectTransform root)
        {
            var frame = Window(canvas, "HowToPlay", "遊び方", new Vector2(1280f, 860f), out root);
            var body = UiKit.Label(frame, HowToPlayText, 32, UiKit.TextColor, TextAnchor.UpperLeft);
            body.lineSpacing = 1.1f;
            UiKit.Place(body.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -136f), new Vector2(1120f, 560f));
            var back = UiKit.Button(frame, "もどる", new Vector2(360f, 80f), onBack);
            UiKit.Place((RectTransform)back.transform, new Vector2(0.5f, 0f), new Vector2(0f, 44f), new Vector2(360f, 80f));
            return back;
        }

        private const string HowToPlayText =
            "<color=#e8b84a>魔導の坑洞へ</color>\n" +
            "  だれもが魔法を使う世界で、杖を持たない探検家がひとり。\n" +
            "  頼れるのは鉄靴のドロップキックだけ。10 分生きのびるか、両端の主を蹴り倒せ。\n\n" +
            "<color=#e8b84a>操作</color>\n" +
            "  A / D ・ ← / →  移動      Space  ジャンプ\n" +
            "  空中で Space  ドロップキック(突進中は無敵。敵を蹴るともう一度跳べる)\n" +
            "  Esc  ポーズ      メニューは ← → ↑ ↓ と Enter、またはマウス\n\n" +
            "<color=#e8b84a>こつ</color>\n" +
            "  経験値のかけらを集めてレベルアップ。強化を 1 つ選ぶ\n" +
            "  靴やズボンなどの装備を拾って強くなる。光の色がレア度\n" +
            "  時間がたつほど、魔物も主も強くなる。どこで挑むかが勝負";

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
            var frame = Window(canvas, "Result", d.Title, new Vector2(1000f, 760f), out root);
            ((Text)frame.GetComponentInChildren<Text>()).color = d.TitleColor;

            if (!string.IsNullOrEmpty(d.Rank))
            {
                var rank = UiKit.Label(frame, d.Rank, 150, RankColor(d.Rank), TextAnchor.MiddleCenter);
                UiKit.Place(rank.rectTransform, new Vector2(1f, 1f), new Vector2(-140f, -280f), new Vector2(220f, 200f), new Vector2(0.5f, 0.5f));
                var rankLabel = UiKit.Label(frame, "ランク", 26, UiKit.SubText, TextAnchor.MiddleCenter);
                UiKit.Place(rankLabel.rectTransform, new Vector2(1f, 1f), new Vector2(-140f, -160f), new Vector2(220f, 40f), new Vector2(0.5f, 0.5f));
            }

            var rows = new List<(string, string, PixelIcons.Icon)>
            {
                ("タイム", $"{(int)d.Seconds / 60}:{(int)d.Seconds % 60:00}", PixelIcons.Icon.Hourglass),
                ("レベル", d.Level.ToString(), PixelIcons.Icon.Gem),
                ("倒した敵", d.Kills.ToString(), PixelIcons.Icon.Skull),
                ("倒した主", $"{d.Bosses} / {d.BossTotal}", PixelIcons.Icon.Crown),
                ("拾ったアイテム", d.Items.ToString(), PixelIcons.Icon.Bag),
            };
            for (int i = 0; i < rows.Count; i++)
            {
                float y = -160f - i * 74f;
                var icon = UiKit.Picture(frame, "Icon", PixelIcons.Get(rows[i].Item3), Color.white);
                UiKit.Place(icon.rectTransform, new Vector2(0f, 1f), new Vector2(90f, y), new Vector2(48f, 48f), new Vector2(0.5f, 0.5f));
                var label = UiKit.Label(frame, rows[i].Item1, 34, UiKit.SubText, TextAnchor.MiddleLeft);
                UiKit.Place(label.rectTransform, new Vector2(0f, 1f), new Vector2(140f, y), new Vector2(320f, 60f), new Vector2(0f, 0.5f));
                var value = UiKit.Label(frame, rows[i].Item2, 40, UiKit.TextColor, TextAnchor.MiddleRight);
                UiKit.Place(value.rectTransform, new Vector2(0f, 1f), new Vector2(640f, y), new Vector2(240f, 60f), new Vector2(1f, 0.5f));
            }
            var seed = UiKit.Label(frame, $"SEED {d.Seed}", 32, UiKit.SubText, TextAnchor.LowerCenter);
            UiKit.Place(seed.rectTransform, new Vector2(0.5f, 0f), new Vector2(0f, 26f), new Vector2(600f, 40f), new Vector2(0.5f, 0f));

            var retry = UiKit.Button(frame, "もう一度", new Vector2(340f, 84f), onRetry);
            UiKit.Place((RectTransform)retry.transform, new Vector2(0.5f, 0f), new Vector2(-190f, 86f), new Vector2(340f, 84f), new Vector2(0.5f, 0f));
            var title = UiKit.Button(frame, "タイトルへ", new Vector2(340f, 84f), onTitle);
            UiKit.Place((RectTransform)title.transform, new Vector2(0.5f, 0f), new Vector2(190f, 86f), new Vector2(340f, 84f), new Vector2(0.5f, 0f));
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
                case "S": return new Color(1f, 0.85f, 0.3f);
                case "A": return new Color(1f, 0.5f, 0.8f);
                case "B": return new Color(0.45f, 0.75f, 1f);
                case "C": return new Color(0.5f, 0.95f, 0.6f);
                default: return UiKit.SubText;
            }
        }
    }
}
