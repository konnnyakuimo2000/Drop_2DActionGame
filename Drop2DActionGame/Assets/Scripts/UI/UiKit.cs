using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

namespace Drop
{
    // 実行時に UI を組み立てるための部品と、画面全体で使う色
    // 見た目はゴシック調: 黒紫のパネル、くすんだ金の二重の縁と角の鋲、血の赤、骨色の文字。
    // 枠と画面の縁の暗がりの絵は Art/UI/Resources/UI にある(枠は 16×16 を 9 分割で伸ばす。縁は 5 ドット、100 ピクセルで 1 単位)
    // 書体は 2 つ。見出しは Jacquard 12(1 em が 21 ドット)、本文は Jacquarda Bastarda 9(13 ドット)
    // にじまないよう、文字の大きさはそれぞれ 21 と 13 の倍数、画面の拡大率は 0.25 刻みにそろえる
    public static class UiKit
    {
        public static readonly Color Edge = new Color32(156, 124, 72, 255);
        public static readonly Color Accent = new Color32(237, 202, 139, 255);
        public static readonly Color TextColor = new Color32(242, 234, 213, 255);
        public static readonly Color SubText = new Color32(191, 196, 182, 255);
        public static readonly Color Blood = new Color32(168, 32, 44, 255);
        public static readonly Color HpColor = new Color32(201, 68, 74, 255);
        public static readonly Color ExpColor = new Color32(83, 186, 180, 255);
        public static readonly Color GoodColor = new Color32(132, 196, 118, 255);
        public static readonly Color DangerColor = new Color32(222, 64, 58, 255);

        // 本文の書体の大きさ(13 の倍数)
        public const int Small = 26;
        public const int Body = 39;
        public const int Large = 52;
        // 見出しの書体の大きさ(21 の倍数)
        public const int HeadingSize = 63;
        public const int TitleSize = 84;
        public const int HugeSize = 189;

        // 枠の 1 ドットを画面の何ピクセルで描くか(基準の 1920×1080 で)。地形の 1 ドットと同じ 2
        private const float PixelScale = 2f;
        private const int BodyGrid = 13;
        private const int DisplayGrid = 21;

        private static Font bodyFont;
        private static Font displayFont;
        private static Font creditsFont;
        private static Sprite panel;
        private static Sprite button;
        private static Sprite buttonLit;
        private static Sprite barBack;
        private static Sprite vignette;

        public static Font BodyFont => bodyFont != null ? bodyFont : bodyFont = LoadFont("JacquardaBastarda9-Regular");
        public static Font DisplayFont => displayFont != null ? displayFont : displayFont = LoadFont("Jacquard12-Regular");
        public static Font CreditsFont => creditsFont != null ? creditsFont : creditsFont = LoadFont("CreditsNames");
        // 以前の呼び出し用(本文の書体)
        public static Font Font => BodyFont;

        private static Font LoadFont(string name)
        {
            var f = Resources.Load<Font>(name);
            if (f == null) f = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            Font.textureRebuilt -= SharpenFont;
            Font.textureRebuilt += SharpenFont;
            SetPointFilter(f);
            return f;
        }

        // 文字の絵を補間せずに拡大する(ドットのまま)
        private static void SharpenFont(Font f)
        {
            if (f == null || (f != bodyFont && f != displayFont && f != creditsFont)) return;
            SetPointFilter(f);
        }

        private static void SetPointFilter(Font f)
        {
            if (f.material != null && f.material.mainTexture != null) f.material.mainTexture.filterMode = FilterMode.Point;
        }

        // 本文の書体がにじまない大きさ(13 の倍数)にそろえる
        public static int FontSize(int requested) => Mathf.Max(Small, Mathf.RoundToInt(requested / (float)BodyGrid) * BodyGrid);

        // 見出しの書体がにじまない大きさ(21 の倍数)にそろえる
        public static int DisplaySize(int requested) => Mathf.Max(42, Mathf.RoundToInt(requested / (float)DisplayGrid) * DisplayGrid);

        public static Sprite PanelSprite => panel != null ? panel : panel = LoadSprite("Frames/Panel");
        public static Sprite ButtonSprite => button != null ? button : button = LoadSprite("Frames/Button");
        public static Sprite ButtonLitSprite => buttonLit != null ? buttonLit : buttonLit = LoadSprite("Frames/ButtonLit");
        public static Sprite BarBackSprite => barBack != null ? barBack : barBack = LoadSprite("Frames/BarBack");
        // 画面の縁の暗がり(白。色は Image の color で付ける)
        public static Sprite Vignette => vignette != null ? vignette : vignette = LoadSprite("Vignette");

        private static Sprite LoadSprite(string name)
        {
            var sprite = Resources.Load<Sprite>("UI/" + name);
            if (sprite == null) Debug.LogWarning($"UI の絵がありません: Resources/UI/{name}.png");
            return sprite;
        }

        // ---------- 画面 ----------

        public static RectTransform CreateCanvas(string name, int order, Transform parent = null)
        {
            var go = new GameObject(name, typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            if (parent != null) go.transform.SetParent(parent, false);
            var canvas = go.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = order;
            canvas.pixelPerfect = true;
            var scaler = go.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ConstantPixelSize;
            scaler.scaleFactor = UiScale();
            go.AddComponent<UiScaleSync>();
            return (RectTransform)go.transform;
        }

        // 基準の 1080p で 1。小さいウィンドウにも合わせて 0.25 刻みにする
        public static float UiScale()
        {
            float fit = Mathf.Min(Screen.width / 1600f, Screen.height / 980f);
            return fit < 0.5f ? Mathf.Max(0.01f, fit) : Mathf.Floor(fit * 4f) / 4f;
        }

        // キーボード・ゲームパッド・マウスで UI を操作するためのしくみ。なければ作る
        public static void EnsureEventSystem()
        {
            if (EventSystem.current != null) return;
            var go = new GameObject("EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));
            go.GetComponent<InputSystemUIInputModule>().AssignDefaultActions();
        }

        public static void Select(Selectable selectable)
        {
            if (selectable == null || EventSystem.current == null) return;
            EventSystem.current.SetSelectedGameObject(null);
            EventSystem.current.SetSelectedGameObject(selectable.gameObject);
        }

        // ---------- 配置 ----------

        public static RectTransform Rect(Transform parent, string name)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            return (RectTransform)go.transform;
        }

        // anchor と pivot を同じ点にして、そこから pos だけずらした位置に size の大きさで置く
        public static RectTransform Place(RectTransform r, Vector2 anchor, Vector2 pos, Vector2 size, Vector2? pivot = null)
        {
            r.anchorMin = r.anchorMax = anchor;
            r.pivot = pivot ?? anchor;
            r.anchoredPosition = pos;
            r.sizeDelta = size;
            return r;
        }

        public static RectTransform Stretch(RectTransform r, float inset = 0f)
        {
            r.anchorMin = Vector2.zero;
            r.anchorMax = Vector2.one;
            r.offsetMin = new Vector2(inset, inset);
            r.offsetMax = new Vector2(-inset, -inset);
            return r;
        }

        // ---------- 部品 ----------

        public static Image Panel(Transform parent, string name, Sprite sprite = null)
        {
            var image = Rect(parent, name).gameObject.AddComponent<Image>();
            image.sprite = sprite != null ? sprite : PanelSprite;
            image.type = Image.Type.Sliced;
            image.pixelsPerUnitMultiplier = 1f / PixelScale;
            return image;
        }

        public static Image Picture(Transform parent, string name, Sprite sprite, Color color, bool preserveAspect = true)
        {
            var image = Rect(parent, name).gameObject.AddComponent<Image>();
            image.sprite = sprite;
            image.color = color;
            image.preserveAspect = preserveAspect;
            image.raycastTarget = false;
            return image;
        }

        // 本文の書体の文字。display を true にすると見出しの書体(大きさは 21 の倍数)
        public static LocalizedLabel Label(Transform parent, string value, int size, Color color, TextAnchor anchor, bool outline = true, bool display = false, bool bloodShadow = true)
        {
            var text = Rect(parent, "Label").gameObject.AddComponent<LocalizedLabel>();
            text.SetTypeface(display ? DisplayFont : BodyFont);
            text.fontSize = display ? DisplaySize(size) : FontSize(size);
            text.color = color;
            text.alignment = anchor;
            text.text = value;
            text.raycastTarget = false;
            text.horizontalOverflow = HorizontalWrapMode.Overflow;
            text.verticalOverflow = VerticalWrapMode.Overflow;
            text.supportRichText = true;
            if (outline)
            {
                // 1 ドット分の黒い縁取り。見出しには、さらに暗い青緑の影を落とす
                var o = text.gameObject.AddComponent<Outline>();
                o.effectColor = new Color(0f, 0f, 0f, 0.92f);
                o.effectDistance = new Vector2(2f, -2f);
                if (display && bloodShadow)
                {
                    var s = text.gameObject.AddComponent<Shadow>();
                    s.effectColor = new Color32(25, 46, 50, 240);
                    s.effectDistance = new Vector2(4f, -4f);
                }
            }
            return text;
        }

        // 見出しの書体の文字
        public static LocalizedLabel Heading(Transform parent, string value, int size, Color color, TextAnchor anchor) => Label(parent, value, size, color, anchor, true, true);

        // 数字の多い文字(HP、レベル、数、距離)。本文の書体は数字が小文字の高さで読みにくいので、見出しの書体の小さい大きさで書く
        public const int NumberSize = 42;

        // 小さい文字には暗い青緑の影を落とさない(にじんで見えるため)
        public static LocalizedLabel Number(Transform parent, string value, Color color, TextAnchor anchor) => Label(parent, value, NumberSize, color, anchor, true, true, false);

        // 横の飾り線: 左右の金の線と、真ん中の菱形
        public static RectTransform Ornament(Transform parent, string name, float width)
        {
            var root = Rect(parent, name);
            root.sizeDelta = new Vector2(width, 24f);
            float half = width / 2f - 22f;
            foreach (int side in new[] { -1, 1 })
            {
                var line = Picture(root, side < 0 ? "Left" : "Right", Lighting.WhitePixel, new Color(Edge.r, Edge.g, Edge.b, 0.8f), false);
                Place(line.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(side * (22f + half / 2f), 0f), new Vector2(half, 2f), new Vector2(0.5f, 0.5f));
                var dim = Picture(root, side < 0 ? "LeftDim" : "RightDim", Lighting.WhitePixel, new Color(Edge.r, Edge.g, Edge.b, 0.3f), false);
                Place(dim.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(side * (22f + half * 0.35f), -6f), new Vector2(half * 0.7f, 2f), new Vector2(0.5f, 0.5f));
            }
            var gem = Picture(root, "Diamond", PixelIcons.Get(PixelIcons.Icon.Diamond), Color.white);
            Place(gem.rectTransform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(27f, 27f), new Vector2(0.5f, 0.5f));
            return root;
        }

        // 棒グラフ。戻り値は塗りの部分(anchorMax.x で量を表す)
        public static RectTransform Bar(Transform parent, string name, Vector2 anchor, Vector2 pos, Vector2 size, Color fill, out Image fillImage)
        {
            var back = Panel(parent, name, BarBackSprite);
            Place(back.rectTransform, anchor, pos, size);
            var track = Rect(back.transform, "Track");
            Stretch(track, PixelScale * 3f);
            fillImage = Rect(track, "Fill").gameObject.AddComponent<Image>();
            fillImage.sprite = Lighting.WhitePixel;
            fillImage.color = fill;
            fillImage.raycastTarget = false;
            var r = fillImage.rectTransform;
            r.anchorMin = Vector2.zero;
            r.anchorMax = Vector2.one;
            r.offsetMin = r.offsetMax = Vector2.zero;
            // 上を明るく、下を暗くして立体感を出す
            var shine = Rect(r, "Shine").gameObject.AddComponent<Image>();
            shine.sprite = Lighting.WhitePixel;
            shine.color = new Color(1f, 1f, 1f, 0.16f);
            shine.raycastTarget = false;
            shine.rectTransform.anchorMin = new Vector2(0f, 0.62f);
            shine.rectTransform.anchorMax = Vector2.one;
            shine.rectTransform.offsetMin = shine.rectTransform.offsetMax = Vector2.zero;
            var shade = Rect(r, "Shade").gameObject.AddComponent<Image>();
            shade.sprite = Lighting.WhitePixel;
            shade.color = new Color(0f, 0f, 0f, 0.25f);
            shade.raycastTarget = false;
            shade.rectTransform.anchorMin = Vector2.zero;
            shade.rectTransform.anchorMax = new Vector2(1f, 0.25f);
            shade.rectTransform.offsetMin = shade.rectTransform.offsetMax = Vector2.zero;
            return r;
        }

        public static RectTransform TitleLogo(Transform parent)
        {
            var mark = Rect(parent, "TitleLogo");
            mark.sizeDelta = new Vector2(620f, 420f);
            var top = new Vector2(0.5f, 1f);
            var compass = Picture(mark, "DescentCompass", Resources.Load<Sprite>("UI/SurveyCompass"), Color.white);
            Place(compass.rectTransform, top, Vector2.zero, new Vector2(162f, 162f));
            var logo = Heading(mark, "Drop", 189, TextColor, TextAnchor.MiddleCenter);
            Place(logo.rectTransform, top, new Vector2(0f, -132f), new Vector2(620f, 210f));
            var sub = Heading(mark, "The Wandless Descent", 42, Accent, TextAnchor.MiddleCenter);
            Place(sub.rectTransform, top, new Vector2(0f, -337f), new Vector2(620f, 60f));
            var rule = Ornament(mark, "Rule", 366f);
            Place(rule, top, new Vector2(0f, -402f), rule.sizeDelta);
            return mark;
        }

        public static Button Button(Transform parent, string label, Vector2 size, Action onClick, int fontSize = Body)
        {
            var image = Panel(parent, "Button:" + label, ButtonSprite);
            image.rectTransform.sizeDelta = size;
            var button = image.gameObject.AddComponent<Button>();
            button.targetGraphic = image;
            button.transition = Selectable.Transition.SpriteSwap;
            button.spriteState = new SpriteState { highlightedSprite = ButtonLitSprite, selectedSprite = ButtonLitSprite, pressedSprite = ButtonLitSprite };
            var text = Label(image.transform, label, fontSize, TextColor, TextAnchor.MiddleCenter);
            Stretch(text.rectTransform);
            var fx = image.gameObject.AddComponent<UiSelectFx>();
            fx.Bind(text);
            button.onClick.AddListener(() =>
            {
                GameAudio.Play(Sfx.UiConfirm);
                onClick?.Invoke();
            });
            return button;
        }

        public static Slider Slider(Transform parent, string label, float value, Action<float> onChanged)
        {
            var row = Panel(parent, "Slider:" + label, ButtonSprite);
            row.rectTransform.sizeDelta = new Vector2(760f, 78f);
            var title = Label(row.transform, label, Body, TextColor, TextAnchor.MiddleLeft);
            Place(title.rectTransform, new Vector2(0f, 0.5f), new Vector2(40f, 0f), new Vector2(280f, 60f));

            var back = Panel(row.transform, "Track", BarBackSprite);
            Place(back.rectTransform, new Vector2(1f, 0.5f), new Vector2(-150f, 0f), new Vector2(320f, 30f), new Vector2(1f, 0.5f));
            var fillArea = Rect(back.transform, "FillArea");
            Stretch(fillArea, 8f);
            var fill = Rect(fillArea, "Fill").gameObject.AddComponent<Image>();
            fill.sprite = Lighting.WhitePixel;
            fill.color = ExpColor;
            fill.rectTransform.sizeDelta = Vector2.zero;
            var handleArea = Rect(back.transform, "HandleArea");
            Stretch(handleArea, 8f);
            var handle = Rect(handleArea, "Handle").gameObject.AddComponent<Image>();
            handle.sprite = Lighting.WhitePixel;
            handle.color = Accent;
            handle.rectTransform.sizeDelta = new Vector2(14f, 34f);

            var valueText = Label(row.transform, "", Body, Accent, TextAnchor.MiddleRight);
            Place(valueText.rectTransform, new Vector2(1f, 0.5f), new Vector2(-30f, 0f), new Vector2(110f, 60f), new Vector2(1f, 0.5f));

            var slider = row.gameObject.AddComponent<Slider>();
            slider.targetGraphic = row;
            slider.transition = Selectable.Transition.SpriteSwap;
            slider.spriteState = new SpriteState { highlightedSprite = ButtonLitSprite, selectedSprite = ButtonLitSprite, pressedSprite = ButtonLitSprite };
            slider.fillRect = fill.rectTransform;
            slider.handleRect = handle.rectTransform;
            slider.direction = UnityEngine.UI.Slider.Direction.LeftToRight;
            slider.minValue = 0f;
            slider.maxValue = 1f;
            slider.value = value;
            valueText.text = Mathf.RoundToInt(value * 100f) + "%";
            slider.onValueChanged.AddListener(v =>
            {
                valueText.text = Mathf.RoundToInt(v * 100f) + "%";
                onChanged?.Invoke(v);
                GameAudio.Play(Sfx.UiMove, 0.6f, 0.8f + v * 0.5f, 0.06f);
            });
            row.gameObject.AddComponent<UiSelectFx>().Bind(title);
            return slider;
        }

        public static Toggle Toggle(Transform parent, string label, bool value, Action<bool> onChanged)
        {
            var row = Panel(parent, "Toggle:" + label, ButtonSprite);
            row.rectTransform.sizeDelta = new Vector2(760f, 78f);
            var title = Label(row.transform, label, Body, TextColor, TextAnchor.MiddleLeft);
            Place(title.rectTransform, new Vector2(0f, 0.5f), new Vector2(40f, 0f), new Vector2(420f, 60f));
            var box = Panel(row.transform, "Box", BarBackSprite);
            Place(box.rectTransform, new Vector2(1f, 0.5f), new Vector2(-36f, 0f), new Vector2(48f, 48f), new Vector2(1f, 0.5f));
            var check = Rect(box.transform, "Check").gameObject.AddComponent<Image>();
            check.sprite = Lighting.WhitePixel;
            check.color = ExpColor;
            Stretch(check.rectTransform, 12f);
            var state = Label(row.transform, "", Body, Accent, TextAnchor.MiddleRight);
            Place(state.rectTransform, new Vector2(1f, 0.5f), new Vector2(-100f, 0f), new Vector2(120f, 60f), new Vector2(1f, 0.5f));

            var toggle = row.gameObject.AddComponent<Toggle>();
            toggle.targetGraphic = row;
            toggle.graphic = check;
            toggle.transition = Selectable.Transition.SpriteSwap;
            toggle.spriteState = new SpriteState { highlightedSprite = ButtonLitSprite, selectedSprite = ButtonLitSprite, pressedSprite = ButtonLitSprite };
            toggle.isOn = value;
            state.text = value ? "On" : "Off";
            toggle.onValueChanged.AddListener(v =>
            {
                state.text = v ? "On" : "Off";
                GameAudio.Play(Sfx.UiConfirm);
                onChanged?.Invoke(v);
            });
            row.gameObject.AddComponent<UiSelectFx>().Bind(title);
            return toggle;
        }

        // 縦に並べる箱。中の部品は上から順に置かれる
        public static RectTransform Column(Transform parent, string name, float spacing)
        {
            var r = Rect(parent, name);
            var layout = r.gameObject.AddComponent<VerticalLayoutGroup>();
            layout.spacing = spacing;
            layout.childAlignment = TextAnchor.UpperCenter;
            layout.childControlWidth = false;
            layout.childControlHeight = false;
            layout.childForceExpandWidth = false;
            layout.childForceExpandHeight = false;
            return r;
        }

        // 上下の選択でつながるように、並んだ部品の移動先を決める
        public static void LinkVertical(params Selectable[] items)
        {
            for (int i = 0; i < items.Length; i++)
            {
                var nav = new Navigation { mode = Navigation.Mode.Explicit };
                nav.selectOnUp = items[(i - 1 + items.Length) % items.Length];
                nav.selectOnDown = items[(i + 1) % items.Length];
                // スライダーは左右で値を変える
                items[i].navigation = nav;
            }
        }
    }
}
