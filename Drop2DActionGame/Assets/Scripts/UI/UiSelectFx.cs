using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Drop
{
    // 選ばれた部品の左に短剣の印を出し、移動の音を鳴らす。マウスを乗せると選択を移す
    public class UiSelectFx : MonoBehaviour, ISelectHandler, IDeselectHandler, IPointerEnterHandler
    {
        private Text label;
        private Image marker;
        private Color normalColor;
        private bool selected;

        public void Bind(Text text)
        {
            label = text;
            normalColor = text.color;
            marker = UiKit.Picture(transform, "Marker", PixelIcons.Get(PixelIcons.Icon.Dagger), Color.white);
            UiKit.Place(marker.rectTransform, new Vector2(0f, 0.5f), new Vector2(-8f, 0f), new Vector2(36f, 36f), new Vector2(1f, 0.5f));
            marker.enabled = false;
        }

        private void Update()
        {
            // 選んでいる間、短剣を小さく前後に動かす
            if (!selected || marker == null) return;
            float x = -8f - Mathf.Abs(Mathf.Sin(Time.unscaledTime * 5f)) * 6f;
            marker.rectTransform.anchoredPosition = new Vector2(x, 0f);
        }

        public void OnSelect(BaseEventData eventData)
        {
            selected = true;
            if (marker != null) marker.enabled = true;
            if (label != null) label.color = UiKit.Accent;
            GameAudio.Play(Sfx.UiMove, 0.7f);
        }

        public void OnDeselect(BaseEventData eventData)
        {
            selected = false;
            if (marker != null) marker.enabled = false;
            if (label != null) label.color = normalColor;
        }

        public void OnPointerEnter(PointerEventData eventData)
        {
            if (EventSystem.current != null && EventSystem.current.currentSelectedGameObject != gameObject)
                EventSystem.current.SetSelectedGameObject(gameObject);
        }
    }
}
