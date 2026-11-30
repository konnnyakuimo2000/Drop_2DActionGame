using UnityEngine;
using UnityEngine.Rendering;

namespace Drop
{
    // 画面のゆれ。描画の直前だけカメラをずらし、描画が終わったら戻す(カメラの追従には影響しない)
    // Shake の量は 0〜1。重なると大きくなり、時間で消える。設定で切れる
    [RequireComponent(typeof(Camera))]
    public class CameraShake : MonoBehaviour
    {
        [SerializeField] private float maxOffset = 0.45f;
        [SerializeField] private float frequency = 28f;
        [SerializeField] private float recovery = 1.6f;

        private static CameraShake current;
        private Camera cam;
        private float trauma;
        private Vector3 applied;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() => current = null;

        public static void Shake(float amount)
        {
            if (!Application.isPlaying || !GameSettings.ScreenShake) return;
            if (current == null)
            {
                var main = Camera.main;
                if (main == null) return;
                if (!main.TryGetComponent(out current)) current = main.gameObject.AddComponent<CameraShake>();
            }
            current.trauma = Mathf.Min(1f, current.trauma + amount);
        }

        private void Awake() => cam = GetComponent<Camera>();

        private void OnEnable()
        {
            current = this;
            RenderPipelineManager.beginCameraRendering += Begin;
            RenderPipelineManager.endCameraRendering += End;
        }

        private void OnDisable()
        {
            RenderPipelineManager.beginCameraRendering -= Begin;
            RenderPipelineManager.endCameraRendering -= End;
            if (current == this) current = null;
        }

        private void Update() => trauma = Mathf.Max(0f, trauma - recovery * Time.unscaledDeltaTime);

        private void Begin(ScriptableRenderContext context, Camera rendering)
        {
            if (rendering != cam || trauma <= 0f) return;
            float s = trauma * trauma * maxOffset;
            float t = Time.unscaledTime * frequency;
            applied = new Vector3((Mathf.PerlinNoise(t, 0.3f) - 0.5f) * 2f * s, (Mathf.PerlinNoise(0.7f, t) - 0.5f) * 2f * s, 0f);
            transform.position += applied;
        }

        private void End(ScriptableRenderContext context, Camera rendering)
        {
            if (rendering != cam || applied == Vector3.zero) return;
            transform.position -= applied;
            applied = Vector3.zero;
        }
    }
}
