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
            public float Height;
            public LocalizedLabel Title, Rarity, Effect;
            public RectTransform Band;
        }

        [SerializeField] private float showSeconds = 3.2f;
        [SerializeField] private float fadeSeconds = 0.5f;
        [SerializeField, Min(1)] private int maxEntries = 5;
        [SerializeField] private Vector2 entrySize = new Vector2(560f, 136f);
        // 画面の右下からの位置。下のボスの HP バーと重ならないように上げておく
        [SerializeField] private Vector2 margin = new Vector2(24f, 150f);
        [SerializeField] private float spacing = 10f;

        private readonly List<Entry> entries = new List<Entry>();
        private RectTransform root;
        private Canvas canvas;
        private Vector2 layoutSize;
        private float layoutScale;
        private bool layoutJapanese;
        public float RightInset => margin.x + entrySize.x;

        private void OnEnable() => ItemPickupNotifier.OnPicked += Show;

        private void OnDisable() => ItemPickupNotifier.OnPicked -= Show;

        private void Awake()
        {
            root = UiKit.CreateCanvas("ItemPickupToast", 5);
            canvas = root.GetComponent<Canvas>();
        }

        private void OnDestroy()
        {
            if (root != null) Destroy(root.gameObject);
        }

        public void SetVisible(bool visible) => root.gameObject.SetActive(visible);

        private void Update()
        {
            if (!root.gameObject.activeSelf) return;
            var size = root.rect.size;
            float scale = canvas.scaleFactor;
            if (layoutSize != size || layoutScale != scale || layoutJapanese != GameSettings.Japanese)
            {
                layoutSize = size;
                layoutScale = scale;
                layoutJapanese = GameSettings.Japanese;
                foreach (var entry in entries) SizeEntry(entry);
                Layout();
            }
            for (int i = entries.Count - 1; i >= 0; i--)
            {
                var e = entries[i];
                if (!e.Rect.gameObject.activeSelf) continue;
                e.Age += Time.unscaledDeltaTime;
                float left = showSeconds + fadeSeconds - e.Age;
                e.Group.alpha = Mathf.Clamp01(left / fadeSeconds);
                // 右からすべり込む
                float slide = Mathf.Clamp01(e.Age / 0.18f);
                var pos = e.Rect.anchoredPosition;
                pos.x = -margin.x * slide * (2f - slide);
                e.Rect.anchoredPosition = pos;
                if (left > 0f) continue;
                Destroy(e.Rect.gameObject);
                entries.RemoveAt(i);
                Layout();
            }
        }

        private void Show(ItemPickupInfo info)
        {
            var color = ItemRarityColors.Get(info.Rarity);

            var panel = UiKit.Panel(root, "Toast");
            var rect = UiKit.Place(panel.rectTransform, new Vector2(1f, 0f), new Vector2(0f, margin.y), entrySize, new Vector2(1f, 0f));
            var group = panel.gameObject.AddComponent<CanvasGroup>();
            group.blocksRaycasts = false;

            // 左端にレア度の色の帯
            var band = UiKit.Picture(panel.transform, "Band", Lighting.WhitePixel, color, false);
            UiKit.Place(band.rectTransform, new Vector2(0f, 0.5f), new Vector2(10f, 0f), new Vector2(10f, entrySize.y - 24f), new Vector2(0f, 0.5f));

            float iconSize = entrySize.y - 32f;
            var iconBack = UiKit.Panel(panel.transform, "IconBack", UiKit.BarBackSprite);
            UiKit.Place(iconBack.rectTransform, new Vector2(0f, 0.5f), new Vector2(30f, 0f), new Vector2(iconSize, iconSize), new Vector2(0f, 0.5f));
            var icon = UiKit.Picture(iconBack.transform, "Icon", info.Icon, Color.white);
            UiKit.Stretch(icon.rectTransform, 16f);
            icon.enabled = info.Icon != null;

            float textLeft = 30f + iconSize + 16f;
            var title = UiKit.Label(panel.transform, info.Name, UiKit.Body, color, TextAnchor.UpperLeft);
            var rarity = UiKit.Label(panel.transform, ItemPickupNotifier.RarityName(info.Rarity), UiKit.Small, color, TextAnchor.UpperLeft);
            var effect = UiKit.Label(panel.transform, info.Effect, UiKit.Small, UiKit.TextColor, TextAnchor.UpperLeft);
            effect.SetWords(info.Effect, info.JapaneseEffect);
            foreach (var label in new[] { title, rarity, effect })
            {
                label.horizontalOverflow = HorizontalWrapMode.Wrap;
                UiKit.Place(label.rectTransform, Vector2.up, new Vector2(textLeft, 0f), new Vector2(entrySize.x - textLeft - 16f, 0f));
            }
            var entry = new Entry { Rect = rect, Group = group, Band = band.rectTransform, Title = title, Rarity = rarity, Effect = effect };
            SizeEntry(entry);
            entries.Add(entry);
            while (entries.Count > maxEntries)
            {
                Destroy(entries[0].Rect.gameObject);
                entries.RemoveAt(0);
            }
            Layout();
        }

        private void SizeEntry(Entry entry)
        {
            float y = 12f;
            y = PlaceLine(entry.Title, y);
            y = PlaceLine(entry.Rarity, y);
            y = PlaceLine(entry.Effect, y);
            entry.Height = Mathf.Max(entrySize.y, y + 12f);
            entry.Rect.sizeDelta = new Vector2(entrySize.x, entry.Height);
            entry.Band.sizeDelta = new Vector2(10f, entry.Height - 24f);
        }

        private static float PlaceLine(LocalizedLabel label, float y)
        {
            label.RefreshLanguage();
            float height = Mathf.Ceil(label.preferredHeight) + 4f;
            var rect = label.rectTransform;
            rect.anchoredPosition = new Vector2(rect.anchoredPosition.x, -y);
            rect.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, height);
            return y + height;
        }

        // 中央の道案内に届く通知は、下に空きができてから表示する
        private void Layout()
        {
            float y = margin.y;
            for (int i = entries.Count - 1; i >= 0; i--)
            {
                bool fits = i == entries.Count - 1 || y + entries[i].Height <= root.rect.height * 0.5f - 28f;
                entries[i].Rect.gameObject.SetActive(fits);
                var pos = entries[i].Rect.anchoredPosition;
                pos.y = y;
                entries[i].Rect.anchoredPosition = pos;
                y += entries[i].Height + spacing;
            }
        }
    }
}
