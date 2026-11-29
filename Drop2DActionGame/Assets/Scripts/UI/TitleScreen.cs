using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace Drop
{
    // タイトル画面。後ろでは生成した洞窟の祠のあたりを、カメラがゆっくり横に流れる
    // はじめる・遊び方・設定・おわる。Esc で開いている画面を閉じる
    public class TitleScreen : MonoBehaviour
    {
        [SerializeField] private Sprite logo;
        // 「はじめる」で開くシーン。Build Settings に登録しておく
        [SerializeField] private string gameScene = "Main";
        [SerializeField] private StageGenerator stage;
        [SerializeField] private float panRange = 40f;
        [SerializeField] private float panPeriod = 80f;
        [SerializeField] private string version = "ver 0.9(仮)";

        private RectTransform canvas;
        private RectTransform menu;
        private RectTransform logoRect;
        private RectTransform subRoot;
        private Selectable first;
        private Selectable lastSelected;
        private InputAction cancel;
        private float startY;
        private float openedAt;

        private void Start()
        {
            UiKit.EnsureEventSystem();
            cancel = InputSystem.actions.FindAction("UI/Cancel");
            if (stage == null) stage = FindAnyObjectByType<StageGenerator>();
            startY = stage != null && stage.IsGenerated ? stage.StandingPoint(0f, 0f).y + 3f : 3f;
            openedAt = Time.unscaledTime;
            Build();
            GameAudio.PlayMusic(MusicTrack.Title);
            Time.timeScale = 1f;
        }

        private void Build()
        {
            canvas = UiKit.CreateCanvas("TitleScreen", 10);
            var shade = UiKit.Picture(canvas, "Shade", UiKit.Vignette, new Color(0f, 0f, 0f, 0.85f), false);
            UiKit.Stretch(shade.rectTransform);

            var logoImage = UiKit.Picture(canvas, "Logo", logo, Color.white);
            logoRect = UiKit.Place(logoImage.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -250f), new Vector2(880f, 380f), new Vector2(0.5f, 0.5f));
            var sub = UiKit.Label(canvas, "蹴りで征く魔導坑洞", 64, UiKit.TextColor, TextAnchor.MiddleCenter);
            UiKit.Place(sub.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -470f), new Vector2(1200f, 70f), new Vector2(0.5f, 0.5f));
            var tag = UiKit.Label(canvas, "魔法がすべての世界で、ただひとり。鉄靴のドロップキックで主を討て", 32, UiKit.SubText, TextAnchor.MiddleCenter);
            UiKit.Place(tag.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -530f), new Vector2(1200f, 50f), new Vector2(0.5f, 0.5f));

            menu = UiKit.Column(canvas, "Menu", 14f);
            UiKit.Place(menu, new Vector2(0.5f, 0f), new Vector2(0f, 440f), new Vector2(460f, 360f), new Vector2(0.5f, 1f));
            var start = UiKit.Button(menu, "はじめる", new Vector2(440f, 76f), StartGame);
            var how = UiKit.Button(menu, "遊び方", new Vector2(440f, 76f), () => OpenSub(false));
            var settings = UiKit.Button(menu, "設定", new Vector2(440f, 76f), () => OpenSub(true));
            var quit = UiKit.Button(menu, "おわる", new Vector2(440f, 76f), Quit);
            UiKit.LinkVertical(start, how, settings, quit);
            first = start;

            var footer = UiKit.Label(canvas, $"{version}    ↑↓ で選んで Enter    マウスでも選べる", 32, UiKit.SubText, TextAnchor.LowerCenter);
            UiKit.Place(footer.rectTransform, new Vector2(0.5f, 0f), new Vector2(0f, 24f), new Vector2(1400f, 40f), new Vector2(0.5f, 0f));
            UiKit.Select(first);
        }

        private void Update()
        {
            var cam = Camera.main;
            if (cam != null)
            {
                float t = (Time.unscaledTime - openedAt) * Mathf.PI * 2f / panPeriod;
                float x = Mathf.Sin(t) * panRange;
                float y = stage != null && stage.IsGenerated ? stage.StandingPoint(x, 0f).y + 3f : startY;
                var p = cam.transform.position;
                cam.transform.position = new Vector3(x, Mathf.Lerp(p.y, y, Time.unscaledDeltaTime * 0.8f), p.z);
            }
            if (logoRect != null)
                logoRect.anchoredPosition = new Vector2(0f, -250f + Mathf.Sin(Time.unscaledTime * 1.6f) * 8f);

            if (cancel != null && cancel.WasPressedThisFrame() && subRoot != null) CloseSub();
        }

        private void StartGame()
        {
            GameAudio.PlayMusic(MusicTrack.None);
            SceneFlow.Load(gameScene);
        }

        private void OpenSub(bool settings)
        {
            if (subRoot != null) return;
            lastSelected = UnityEngine.EventSystems.EventSystem.current != null && UnityEngine.EventSystems.EventSystem.current.currentSelectedGameObject != null
                ? UnityEngine.EventSystems.EventSystem.current.currentSelectedGameObject.GetComponent<Selectable>() : first;
            menu.gameObject.SetActive(false);
            var sel = settings ? MenuScreens.Settings(canvas, CloseSub, out subRoot) : MenuScreens.HowToPlay(canvas, CloseSub, out subRoot);
            UiKit.Select(sel);
        }

        private void CloseSub()
        {
            if (subRoot == null) return;
            Destroy(subRoot.gameObject);
            subRoot = null;
            menu.gameObject.SetActive(true);
            GameAudio.Play(Sfx.UiBack);
            UiKit.Select(lastSelected != null ? lastSelected : first);
        }

        private void Quit()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }
    }
}
