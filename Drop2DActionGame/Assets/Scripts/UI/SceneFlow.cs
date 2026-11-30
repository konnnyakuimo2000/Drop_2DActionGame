using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace Drop
{
    // シーンの切り替え。黒く暗転してから読み込み、明るく戻す。暗転用の画面はシーンをまたいで残る
    public class SceneFlow : MonoBehaviour
    {
        private const float FadeSeconds = 0.45f;

        private static SceneFlow instance;
        private Image curtain;
        private bool busy;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() => instance = null;

        private static SceneFlow Instance
        {
            get
            {
                if (instance != null) return instance;
                var canvas = UiKit.CreateCanvas("SceneFlow", 1000);
                DontDestroyOnLoad(canvas.gameObject);
                instance = canvas.gameObject.AddComponent<SceneFlow>();
                instance.curtain = UiKit.Picture(canvas, "Curtain", Lighting.WhitePixel, new Color(0f, 0f, 0f, 0f), false);
                UiKit.Stretch(instance.curtain.rectTransform);
                instance.curtain.raycastTarget = true;
                instance.curtain.enabled = false;
                return instance;
            }
        }

        public static bool IsBusy => instance != null && instance.busy;

        public static void Load(string sceneName)
        {
            if (Instance.busy) return;
            Instance.StartCoroutine(Instance.Run(sceneName));
        }

        public static void Reload() => Load(SceneManager.GetActiveScene().name);

        // シーンの最初に呼ぶと、黒から明るくなる
        public static void FadeIn()
        {
            Instance.StartCoroutine(Instance.Fade(1f, 0f));
        }

        private IEnumerator Run(string sceneName)
        {
            busy = true;
            yield return Fade(0f, 1f);
            Time.timeScale = 1f;
            GameAudio.SetMusicDuck(1f);
            var op = SceneManager.LoadSceneAsync(sceneName);
            while (op != null && !op.isDone) yield return null;
            yield return null;
            yield return Fade(1f, 0f);
            busy = false;
        }

        private IEnumerator Fade(float from, float to)
        {
            curtain.enabled = true;
            for (float t = 0f; t < FadeSeconds; t += Time.unscaledDeltaTime)
            {
                curtain.color = new Color(0f, 0f, 0f, Mathf.Lerp(from, to, t / FadeSeconds));
                yield return null;
            }
            curtain.color = new Color(0f, 0f, 0f, to);
            curtain.enabled = to > 0f;
        }
    }
}
