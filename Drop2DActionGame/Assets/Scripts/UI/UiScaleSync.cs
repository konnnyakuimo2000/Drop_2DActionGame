using UnityEngine;
using UnityEngine.UI;

namespace Drop
{
    // 画面の大きさが変わったら、UI の拡大率(0.5 刻み)を合わせ直す
    [RequireComponent(typeof(CanvasScaler))]
    public class UiScaleSync : MonoBehaviour
    {
        private CanvasScaler scaler;
        private int lastHeight;

        private void Awake() => scaler = GetComponent<CanvasScaler>();

        private void Update()
        {
            if (Screen.height == lastHeight) return;
            lastHeight = Screen.height;
            scaler.scaleFactor = UiKit.UiScale();
        }
    }
}
