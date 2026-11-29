using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Drop
{
    // 選ばれた部品の左に「▶」を出し、移動の音を鳴らす。マウスを乗せると選択を移す
    public class UiSelectFx : MonoBehaviour, ISelectHandler, IDeselectHandler, IPointerEnterHandler
    {
        private Text label;
        private Text arrow;
        private Color normalColor;

        public void Bind(Text text)
        {
            label = text;
            normalColor = text.color;
            arrow = UiKit.Label(transform, "▶", 26, UiKit.Accent, TextAnchor.MiddleLeft);
            UiKit.Place(arrow.rectTransform, new Vector2(0f, 0.5f), new Vector2(-6f, 0f), new Vector2(40f, 40f), new Vector2(1f, 0.5f));
            arrow.enabled = false;
        }

        public void OnSelect(BaseEventData eventData)
        {
            if (arrow != null) arrow.enabled = true;
            if (label != null) label.color = UiKit.Accent;
            GameAudio.Play(Sfx.UiMove, 0.7f);
        }

        public void OnDeselect(BaseEventData eventData)
        {
            if (arrow != null) arrow.enabled = false;
            if (label != null) label.color = normalColor;
        }

        public void OnPointerEnter(PointerEventData eventData)
        {
            if (EventSystem.current != null && EventSystem.current.currentSelectedGameObject != gameObject)
                EventSystem.current.SetSelectedGameObject(gameObject);
        }
    }
}
