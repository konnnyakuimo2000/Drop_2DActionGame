using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

namespace Drop
{
    // 実行時に UI を組み立てるための部品と、画面全体で使う色。枠や棒の絵もコードで作る
    // 文字はドット書体(DotGothic16)。にじまないよう、大きさは 32 の倍数、画面の拡大率は 0.5 刻みにそろえる
    public static class UiKit
    {
        public static readonly Color PanelColor = new Color32(12, 10, 16, 215);
        public static readonly Color Ink = new Color32(0, 0, 0, 235);
        public static readonly Color Edge = new Color32(150, 136, 110, 150);
        public static readonly Color Accent = new Color32(232, 184, 74, 255);
        public static readonly Color TextColor = new Color32(232, 224, 204, 255);
        public static readonly Color SubText = new Color32(154, 146, 134, 255);
        public static readonly Color HpColor = new Color32(200, 58, 58, 255);
        public static readonly Color ExpColor = new Color32(74, 176, 216, 255);
        public static readonly Color GoodColor = new Color32(138, 208, 106, 255);
        public static readonly Color DangerColor = new Color32(224, 90, 74, 255);

        // 枠の 1 ドットを画面の何ピクセルで描くか(基準の 1920×1080 で)。地形の 1 ドットと同じ 2
        private const float PixelScale = 2f;

        private static Font font;
        private static Sprite panel;
        private static Sprite button;
        private static Sprite buttonLit;
        private static Sprite barBack;
        private static Sprite vignette;

        public static Font Font
        {
            get
            {
                if (font != null) return font;
                font = Resources.Load<Font>("DotGothic16");
                if (font == null) font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
                SharpenFont(font);
                Font.textureRebuilt -= SharpenFont;
                Font.textureRebuilt += SharpenFont;
                return font;
            }
        }

        // 文字の絵を補間せずに拡大する(ドットのまま)
        private static void SharpenFont(Font f)
        {
            if (f != null && f == font && f.material != null && f.material.mainTexture != null) f.material.mainTexture.filterMode = FilterMode.Point;
        }

        // ドット書体がにじまない大きさ(32 の倍数)にそろえる
        public static int FontSize(int requested) => Mathf.Max(32, Mathf.RoundToInt(requested / 32f) * 32);

        public static Sprite PanelSprite => panel != null ? panel : panel = FrameSprite(PanelColor, Edge, Ink, "UiPanel");
        public static Sprite ButtonSprite => button != null ? button : button = FrameSprite(new Color32(30, 26, 34, 230), new Color32(110, 100, 84, 200), Ink, "UiButton");
        public static Sprite ButtonLitSprite => buttonLit != null ? buttonLit : buttonLit = FrameSprite(new Color32(64, 48, 24, 240), Accent, Ink, "UiButtonLit");
        public static Sprite BarBackSprite => barBack != null ? barBack : barBack = FrameSprite(new Color32(6, 5, 8, 220), new Color32(60, 54, 46, 220), Ink, "UiBar");
        public static Sprite Vignette => vignette != null ? vignette : vignette = MakeVignette();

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

        // 基準の 1080p で 1。文字がにじまないよう 0.5 刻みにする
        public static float UiScale() => Mathf.Max(0.5f, Mathf.Floor(Screen.height / 1080f * 2f) / 2f);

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

        public static Text Label(Transform parent, string value, int size, Color color, TextAnchor anchor, bool outline = true)
        {
            var text = Rect(parent, "Label").gameObject.AddComponent<Text>();
            text.font = Font;
            text.fontSize = FontSize(size);
            text.color = color;
            text.alignment = anchor;
            text.text = value;
            text.raycastTarget = false;
            text.horizontalOverflow = HorizontalWrapMode.Overflow;
            text.verticalOverflow = VerticalWrapMode.Overflow;
            text.supportRichText = true;
            if (outline)
            {
                // 1 ドット分の縁取り
                var o = text.gameObject.AddComponent<Outline>();
                o.effectColor = new Color(0f, 0f, 0f, 0.9f);
                o.effectDistance = new Vector2(2f, -2f);
            }
            return text;
        }

        // 棒グラフ。戻り値は塗りの部分(anchorMax.x で量を表す)
        public static RectTransform Bar(Transform parent, string name, Vector2 anchor, Vector2 pos, Vector2 size, Color fill, out Image fillImage)
        {
            var back = Panel(parent, name, BarBackSprite);
            Place(back.rectTransform, anchor, pos, size);
            fillImage = Rect(back.transform, "Fill").gameObject.AddComponent<Image>();
            fillImage.sprite = Lighting.WhitePixel;
            fillImage.color = fill;
            fillImage.raycastTarget = false;
            var r = fillImage.rectTransform;
            r.anchorMin = Vector2.zero;
            r.anchorMax = Vector2.one;
            r.offsetMin = new Vector2(PixelScale * 2f, PixelScale * 2f);
            r.offsetMax = new Vector2(-PixelScale * 2f, -PixelScale * 2f);
            // 上半分を明るくして立体感を出す
            var shine = Rect(r, "Shine").gameObject.AddComponent<Image>();
            shine.sprite = Lighting.WhitePixel;
            shine.color = new Color(1f, 1f, 1f, 0.14f);
            shine.raycastTarget = false;
            shine.rectTransform.anchorMin = new Vector2(0f, 0.6f);
            shine.rectTransform.anchorMax = Vector2.one;
            shine.rectTransform.offsetMin = shine.rectTransform.offsetMax = Vector2.zero;
            return r;
        }

        public static Button Button(Transform parent, string label, Vector2 size, Action onClick, int fontSize = 32)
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
            row.rectTransform.sizeDelta = new Vector2(760f, 76f);
            var title = Label(row.transform, label, 30, TextColor, TextAnchor.MiddleLeft);
            Place(title.rectTransform, new Vector2(0f, 0.5f), new Vector2(36f, 0f), new Vector2(260f, 60f));

            var back = Panel(row.transform, "Track", BarBackSprite);
            Place(back.rectTransform, new Vector2(1f, 0.5f), new Vector2(-150f, 0f), new Vector2(330f, 30f), new Vector2(1f, 0.5f));
            var fillArea = Rect(back.transform, "FillArea");
            Stretch(fillArea, 8f);
            var fill = Rect(fillArea, "Fill").gameObject.AddComponent<Image>();
            fill.sprite = Lighting.WhitePixel;
            fill.color = Accent;
            fill.rectTransform.sizeDelta = Vector2.zero;
            var handleArea = Rect(back.transform, "HandleArea");
            Stretch(handleArea, 8f);
            var handle = Rect(handleArea, "Handle").gameObject.AddComponent<Image>();
            handle.sprite = Lighting.WhitePixel;
            handle.color = TextColor;
            handle.rectTransform.sizeDelta = new Vector2(16f, 34f);

            var valueText = Label(row.transform, "", 30, Accent, TextAnchor.MiddleRight);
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
            row.rectTransform.sizeDelta = new Vector2(760f, 76f);
            var title = Label(row.transform, label, 30, TextColor, TextAnchor.MiddleLeft);
            Place(title.rectTransform, new Vector2(0f, 0.5f), new Vector2(36f, 0f), new Vector2(400f, 60f));
            var box = Panel(row.transform, "Box", BarBackSprite);
            Place(box.rectTransform, new Vector2(1f, 0.5f), new Vector2(-36f, 0f), new Vector2(48f, 48f), new Vector2(1f, 0.5f));
            var check = Rect(box.transform, "Check").gameObject.AddComponent<Image>();
            check.sprite = Lighting.WhitePixel;
            check.color = Accent;
            Stretch(check.rectTransform, 12f);
            var state = Label(row.transform, "", 30, Accent, TextAnchor.MiddleRight);
            Place(state.rectTransform, new Vector2(1f, 0.5f), new Vector2(-100f, 0f), new Vector2(120f, 60f), new Vector2(1f, 0.5f));

            var toggle = row.gameObject.AddComponent<Toggle>();
            toggle.targetGraphic = row;
            toggle.graphic = check;
            toggle.transition = Selectable.Transition.SpriteSwap;
            toggle.spriteState = new SpriteState { highlightedSprite = ButtonLitSprite, selectedSprite = ButtonLitSprite, pressedSprite = ButtonLitSprite };
            toggle.isOn = value;
            state.text = value ? "ON" : "OFF";
            toggle.onValueChanged.AddListener(v =>
            {
                state.text = v ? "ON" : "OFF";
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

        // ---------- 絵 ----------

        // 外側から 1 ドットの黒、1 ドットの縁(上と左は明るく)、中は fill。9 分割で伸ばす
        private static Sprite FrameSprite(Color32 fill, Color32 edge, Color32 ink, string name)
        {
            const int n = 12;
            var tex = new Texture2D(n, n, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp, name = name, hideFlags = HideFlags.DontSave };
            var dark = Color32.Lerp(edge, ink, 0.55f);
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    Color32 c = fill;
                    bool outer = x == 0 || y == 0 || x == n - 1 || y == n - 1;
                    bool inner = x == 1 || y == 1 || x == n - 2 || y == n - 2;
                    if (outer) c = ink;
                    else if (inner) c = (y == n - 2 || x == 1) ? edge : dark;
                    // 角を欠く
                    if ((x == 0 || x == n - 1) && (y == 0 || y == n - 1)) c = new Color32(0, 0, 0, 0);
                    tex.SetPixel(x, y, c);
                }
            tex.Apply();
            var s = Sprite.Create(tex, new Rect(0, 0, n, n), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, new Vector4(4, 4, 4, 4));
            s.hideFlags = HideFlags.DontSave;
            return s;
        }

        private static Sprite MakeVignette()
        {
            const int n = 128;
            var tex = new Texture2D(n, n, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.DontSave };
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float dx = (x + 0.5f) / n * 2f - 1f, dy = (y + 0.5f) / n * 2f - 1f;
                    float d = Mathf.Sqrt(dx * dx * 0.8f + dy * dy * 1.1f);
                    float a = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.55f, 1.35f, d));
                    tex.SetPixel(x, y, new Color(1f, 1f, 1f, a));
                }
            tex.Apply();
            var s = Sprite.Create(tex, new Rect(0, 0, n, n), new Vector2(0.5f, 0.5f), 100f);
            s.hideFlags = HideFlags.DontSave;
            return s;
        }
    }
}
