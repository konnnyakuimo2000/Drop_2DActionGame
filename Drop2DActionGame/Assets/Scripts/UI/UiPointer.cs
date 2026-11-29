using System;
using UnityEngine;
using UnityEngine.EventSystems;

namespace Drop
{
    // マウスを乗せた・押したを受け取って、登録した処理を呼ぶ(EventSystem の選択を使わない部品用)
    public class UiPointer : MonoBehaviour, IPointerEnterHandler, IPointerClickHandler
    {
        public Action Enter;
        public Action Click;

        public void OnPointerEnter(PointerEventData eventData) => Enter?.Invoke();

        public void OnPointerClick(PointerEventData eventData) => Click?.Invoke();
    }
}
