using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace Drop
{
    // タイトル画面(ゴシック調、文は英語)。後ろでは生成した洞窟の祠のあたりを、カメラがゆっくり横に流れる
    // はじめる・遊び方・設定・おわる。Esc で開いている画面を閉じる。題字は見出しの書体で描く
    public class TitleScreen : MonoBehaviour
    {
        // 「はじめる」で開くシーン。Build Settings に登録しておく
        [SerializeField] private string gameScene = "Main";
        [SerializeField] private StageGenerator stage;
        [SerializeField] private float panRange = 40f;
        [SerializeField] private float panPeriod = 80f;
        [SerializeField] private string version = "v0.9 prototype";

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
            var shade = UiKit.Picture(canvas, "Shade", UiKit.Vignette, new Color(0.02f, 0f, 0.03f, 0.9f), false);
            UiKit.Stretch(shade.rectTransform);

            // 題字。ゆっくり上下に漂わせる
            logoRect = UiKit.Rect(canvas, "Logo");
            UiKit.Place(logoRect, new Vector2(0.5f, 1f), new Vector2(0f, -230f), new Vector2(1200f, 240f), new Vector2(0.5f, 0.5f));
            var logo = UiKit.Heading(logoRect, "Drop", 252, UiKit.Accent, TextAnchor.MiddleCenter);
            UiKit.Stretch(logo.rectTransform);
            var rule = UiKit.Ornament(canvas, "Rule", 820f);
            UiKit.Place(rule, new Vector2(0.5f, 1f), new Vector2(0f, -378f), rule.sizeDelta, new Vector2(0.5f, 0.5f));
            var sub = UiKit.Heading(canvas, "The Wandless Descent", UiKit.HeadingSize, UiKit.TextColor, TextAnchor.MiddleCenter);
            UiKit.Place(sub.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -440f), new Vector2(1400f, 80f), new Vector2(0.5f, 0.5f));
            var tag = UiKit.Label(canvas, "In a realm ruled by sorcery, one wanderer goes down with nothing but a drop kick.", UiKit.Body, UiKit.SubText, TextAnchor.MiddleCenter);
            UiKit.Place(tag.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -510f), new Vector2(1600f, 50f), new Vector2(0.5f, 0.5f));

            menu = UiKit.Column(canvas, "Menu", 14f);
            UiKit.Place(menu, new Vector2(0.5f, 0f), new Vector2(0f, 450f), new Vector2(500f, 380f), new Vector2(0.5f, 1f));
            var start = UiKit.Button(menu, "Begin the Descent", new Vector2(480f, 78f), StartGame);
            var how = UiKit.Button(menu, "How to Play", new Vector2(480f, 78f), () => OpenSub(false));
            var settings = UiKit.Button(menu, "Settings", new Vector2(480f, 78f), () => OpenSub(true));
            var quit = UiKit.Button(menu, "Quit", new Vector2(480f, 78f), Quit);
            UiKit.LinkVertical(start, how, settings, quit);
            first = start;

            var footer = UiKit.Label(canvas, $"{version}      W / S  Choose      Enter  Confirm      or use the mouse", UiKit.Small, UiKit.SubText, TextAnchor.LowerCenter);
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
                logoRect.anchoredPosition = new Vector2(0f, -230f + Mathf.Sin(Time.unscaledTime * 1.6f) * 6f);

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
