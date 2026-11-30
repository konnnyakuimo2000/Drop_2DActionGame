using UnityEngine;
using UnityEngine.UI;

namespace Drop
{
    // 画面の大きさが変わったら、UI の拡大率を合わせ直す
    [RequireComponent(typeof(CanvasScaler))]
    public class UiScaleSync : MonoBehaviour
    {
        private CanvasScaler scaler;
        private Vector2Int lastSize;

        private void Awake() => scaler = GetComponent<CanvasScaler>();

        private void Update()
        {
            var size = new Vector2Int(Screen.width, Screen.height);
            if (size == lastSize) return;
            lastSize = size;
            scaler.scaleFactor = UiKit.UiScale();
        }
    }
}
