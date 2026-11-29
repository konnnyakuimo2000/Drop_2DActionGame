using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace Drop
{
    // 画面の右下に、拾ったアイテムの絵・名前・レア度・効果を少しの間だけ出す。新しいものほど下に出る
    // 画面は実行時に作る。時間はゲームが止まっていても進める
    public class ItemPickupToast : MonoBehaviour
    {
        private class Entry
        {
            public RectTransform Rect;
            public CanvasGroup Group;
            public float Age;
        }

        [SerializeField] private float showSeconds = 3f;
        [SerializeField] private float fadeSeconds = 0.5f;
        [SerializeField, Min(1)] private int maxEntries = 5;
        [SerializeField] private Vector2 entrySize = new Vector2(460f, 100f);
        // 画面の右下からの位置。下のボスの HP バーと重ならないように上げておく
        [SerializeField] private Vector2 margin = new Vector2(24f, 140f);
        [SerializeField] private float spacing = 8f;

        private readonly List<Entry> entries = new List<Entry>();
        private RectTransform root;
        private Font font;

        private void OnEnable() => ItemPickupNotifier.OnPicked += Show;

        private void OnDisable() => ItemPickupNotifier.OnPicked -= Show;

        private void Awake()
        {
            font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            var canvasGo = new GameObject("ItemPickupToast", typeof(Canvas), typeof(CanvasScaler));
            var canvas = canvasGo.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 5;
            var scaler = canvasGo.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            root = (RectTransform)canvasGo.transform;
        }

        private void OnDestroy()
        {
            if (root != null) Destroy(root.gameObject);
        }

        private void Update()
        {
            for (int i = entries.Count - 1; i >= 0; i--)
            {
                var e = entries[i];
                e.Age += Time.unscaledDeltaTime;
                float left = showSeconds + fadeSeconds - e.Age;
                e.Group.alpha = Mathf.Clamp01(left / fadeSeconds);
                if (left > 0f) continue;
                Destroy(e.Rect.gameObject);
                entries.RemoveAt(i);
                Layout();
            }
        }

        private void Show(ItemPickupInfo info)
        {
            var color = ItemRarityColors.Get(info.Rarity);

            var panel = CreateRect(root, "Toast");
            panel.anchorMin = panel.anchorMax = new Vector2(1f, 0f);
            panel.pivot = new Vector2(1f, 0f);
            panel.sizeDelta = entrySize;
            panel.gameObject.AddComponent<Image>().color = new Color(0.05f, 0.05f, 0.08f, 0.8f);
            var group = panel.gameObject.AddComponent<CanvasGroup>();
            group.blocksRaycasts = false;

            // 左端にレア度の色の帯
            var band = CreateRect(panel, "Band");
            band.anchorMin = Vector2.zero;
            band.anchorMax = new Vector2(0f, 1f);
            band.sizeDelta = new Vector2(8f, 0f);
            band.pivot = new Vector2(0f, 0.5f);
            band.gameObject.AddComponent<Image>().color = color;

            float iconSize = entrySize.y - 20f;
            var icon = CreateRect(panel, "Icon");
            icon.anchorMin = icon.anchorMax = new Vector2(0f, 0.5f);
            icon.pivot = new Vector2(0f, 0.5f);
            icon.anchoredPosition = new Vector2(18f, 0f);
            icon.sizeDelta = new Vector2(iconSize, iconSize);
            var iconImage = icon.gameObject.AddComponent<Image>();
            iconImage.sprite = info.Icon;
            iconImage.preserveAspect = true;
            iconImage.enabled = info.Icon != null;

            float textLeft = 18f + iconSize + 12f;
            var title = CreateText(panel, $"{info.Name}  <size=20>{ItemPickupNotifier.RarityName(info.Rarity)}</size>", 30, color);
            title.rectTransform.anchorMin = new Vector2(0f, 0.55f);
            title.rectTransform.anchorMax = Vector2.one;
            title.rectTransform.offsetMin = new Vector2(textLeft, 0f);
            title.rectTransform.offsetMax = new Vector2(-10f, -6f);

            var effect = CreateText(panel, info.Effect, 20, Color.white);
            effect.rectTransform.anchorMin = Vector2.zero;
            effect.rectTransform.anchorMax = new Vector2(1f, 0.55f);
            effect.rectTransform.offsetMin = new Vector2(textLeft, 6f);
            effect.rectTransform.offsetMax = new Vector2(-10f, 0f);

            entries.Add(new Entry { Rect = panel, Group = group });
            while (entries.Count > maxEntries)
            {
                Destroy(entries[0].Rect.gameObject);
                entries.RemoveAt(0);
            }
            Layout();
        }

        // 新しいものを一番下に、古いものほど上に積む
        private void Layout()
        {
            for (int i = 0; i < entries.Count; i++)
            {
                int fromBottom = entries.Count - 1 - i;
                entries[i].Rect.anchoredPosition = new Vector2(-margin.x, margin.y + fromBottom * (entrySize.y + spacing));
            }
        }

        private static RectTransform CreateRect(Transform parent, string name)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            return (RectTransform)go.transform;
        }

        private Text CreateText(Transform parent, string value, int size, Color color)
        {
            var text = CreateRect(parent, "Text").gameObject.AddComponent<Text>();
            text.font = font;
            text.fontSize = size;
            text.color = color;
            text.alignment = TextAnchor.MiddleLeft;
            text.horizontalOverflow = HorizontalWrapMode.Wrap;
            text.verticalOverflow = VerticalWrapMode.Overflow;
            text.text = value;
            return text;
        }
    }
}
