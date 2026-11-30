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

        private void OnEnable() => ItemPickupNotifier.OnPicked += Show;

        private void OnDisable() => ItemPickupNotifier.OnPicked -= Show;

        private void Awake() => root = UiKit.CreateCanvas("ItemPickupToast", 5);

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
                // 右からすべり込む
                float slide = Mathf.Clamp01(e.Age / 0.18f);
                var pos = e.Rect.anchoredPosition;
                pos.x = -margin.x + (1f - slide * (2f - slide)) * 160f;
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
            var rect = UiKit.Place(panel.rectTransform, new Vector2(1f, 0f), new Vector2(-margin.x + 160f, margin.y), entrySize, new Vector2(1f, 0f));
            var group = panel.gameObject.AddComponent<CanvasGroup>();
            group.blocksRaycasts = false;

            // 左端にレア度の色の帯
            var band = UiKit.Picture(panel.transform, "Band", Lighting.WhitePixel, color, false);
            UiKit.Place(band.rectTransform, new Vector2(0f, 0.5f), new Vector2(10f, 0f), new Vector2(10f, entrySize.y - 24f), new Vector2(0f, 0.5f));

            float iconSize = entrySize.y - 32f;
            var iconBack = UiKit.Panel(panel.transform, "IconBack", UiKit.BarBackSprite);
            UiKit.Place(iconBack.rectTransform, new Vector2(0f, 0.5f), new Vector2(30f, 0f), new Vector2(iconSize, iconSize), new Vector2(0f, 0.5f));
            var icon = UiKit.Picture(iconBack.transform, "Icon", info.Icon, Color.white);
            UiKit.Stretch(icon.rectTransform, 8f);
            icon.enabled = info.Icon != null;

            float textLeft = 30f + iconSize + 16f;
            var title = UiKit.Label(panel.transform, info.Name, UiKit.Body, color, TextAnchor.UpperLeft);
            UiKit.Place(title.rectTransform, new Vector2(0f, 1f), new Vector2(textLeft, -10f), new Vector2(entrySize.x - textLeft - 14f, 44f), new Vector2(0f, 1f));
            var rarity = UiKit.Label(panel.transform, ItemPickupNotifier.RarityName(info.Rarity), UiKit.Small, color, TextAnchor.UpperLeft);
            UiKit.Place(rarity.rectTransform, new Vector2(0f, 1f), new Vector2(textLeft, -52f), new Vector2(entrySize.x - textLeft - 14f, 32f), new Vector2(0f, 1f));

            var effect = UiKit.Label(panel.transform, info.Effect, UiKit.Small, UiKit.TextColor, TextAnchor.UpperLeft);
            effect.horizontalOverflow = HorizontalWrapMode.Wrap;
            float effectWidth = entrySize.x - textLeft - 14f;
            UiKit.Place(effect.rectTransform, new Vector2(0f, 1f), new Vector2(textLeft, -84f), new Vector2(effectWidth, 80f), new Vector2(0f, 1f));
            float effectHeight = Mathf.Ceil(effect.preferredHeight);
            effect.rectTransform.sizeDelta = new Vector2(effectWidth, effectHeight + 4f);
            float height = Mathf.Max(entrySize.y, 84f + effectHeight + 16f);
            rect.sizeDelta = new Vector2(entrySize.x, height);
            band.rectTransform.sizeDelta = new Vector2(10f, height - 24f);

            entries.Add(new Entry { Rect = rect, Group = group, Height = height });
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
            float y = margin.y;
            for (int i = entries.Count - 1; i >= 0; i--)
            {
                var pos = entries[i].Rect.anchoredPosition;
                pos.y = y;
                entries[i].Rect.anchoredPosition = pos;
                y += entries[i].Height + spacing;
            }
        }
    }
}
