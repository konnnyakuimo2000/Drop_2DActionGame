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

        [SerializeField] private GameObject targetPrefab;
        [SerializeField] private EnemySpawner.EnemyType[] enemies;
        private Rigidbody2D targetBody;

        private RectTransform canvas;
        private RectTransform titlePage;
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
            titlePage = UiKit.Rect(canvas, "TitlePage");
            UiKit.Stretch(titlePage);
            var shade = UiKit.Picture(titlePage, "SurveyShade", Resources.Load<Sprite>("UI/SurveyShade"), Color.white, false);
            UiKit.Stretch(shade.rectTransform);

            // 洞窟の眺めを右に残す
            var front = UiKit.Rect(titlePage, "Frontispiece");
            UiKit.Place(front, new Vector2(0.24f, 0.5f), Vector2.zero, new Vector2(620f, 860f), Vector2.one * 0.5f);
            var top = new Vector2(0.5f, 1f);
            var compass = UiKit.Picture(front, "DescentCompass", Resources.Load<Sprite>("UI/SurveyCompass"), Color.white);
            UiKit.Place(compass.rectTransform, top, Vector2.zero, new Vector2(162f, 162f));
            var logo = UiKit.Heading(front, "Drop", 189, UiKit.TextColor, TextAnchor.MiddleCenter);
            UiKit.Place(logo.rectTransform, top, new Vector2(0f, -132f), new Vector2(620f, 210f));
            var sub = UiKit.Heading(front, "The Wandless Descent", 42, UiKit.Accent, TextAnchor.MiddleCenter);
            UiKit.Place(sub.rectTransform, top, new Vector2(0f, -337f), new Vector2(620f, 60f));
            var rule = UiKit.Ornament(front, "Rule", 366f);
            UiKit.Place(rule, top, new Vector2(0f, -402f), rule.sizeDelta);

            var menu = UiKit.Column(front, "Menu", 12f);
            UiKit.Place(menu, top, new Vector2(0f, -464f), new Vector2(440f, 364f));
            var start = UiKit.Button(menu, "Begin the Descent", new Vector2(432f, 82f), StartGame);
            var how = UiKit.Button(menu, "How to Play", new Vector2(384f, 64f), () => OpenSub(false));
            var settings = UiKit.Button(menu, "Settings", new Vector2(384f, 64f), () => OpenSub(true));
            var quit = UiKit.Button(menu, "Quit", new Vector2(384f, 64f), Quit);
            UiKit.LinkVertical(start, how, settings, quit);
            first = start;

            var footer = UiKit.Label(front, "W / S   Choose     Enter   Confirm", UiKit.Small, UiKit.SubText, TextAnchor.MiddleCenter);
            UiKit.Place(footer.rectTransform, top, new Vector2(0f, -813f), new Vector2(580f, 40f));
            var build = UiKit.Label(titlePage, version, UiKit.Small, UiKit.SubText, TextAnchor.MiddleRight);
            UiKit.Place(build.rectTransform, Vector2.right, new Vector2(-32f, 16f), new Vector2(360f, 44f));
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
                if (stage != null && stage.IsGenerated)
                {
                    var targetPosition = stage.StandingPoint(x + 4f, 0.75f);
                    if (targetBody == null) PopulateCave(targetPosition);
                    if (targetBody != null) targetBody.position = targetPosition;
                }
                var p = cam.transform.position;
                cam.transform.position = new Vector3(x, Mathf.Lerp(p.y, y, Time.unscaledDeltaTime * 0.8f), p.z);
            }
            if (cancel != null && cancel.WasPressedThisFrame() && subRoot != null) CloseSub();
        }

        private void PopulateCave(Vector3 targetPosition)
        {
            if (targetPrefab == null || enemies == null || enemies.Length == 0) return;
            var target = Instantiate(targetPrefab, targetPosition, Quaternion.identity, transform);
            target.GetComponent<PlayerController>().enabled = false;
            foreach (var renderer in target.GetComponentsInChildren<Renderer>()) renderer.enabled = false;
            foreach (var collider in target.GetComponentsInChildren<Collider2D>()) collider.enabled = false;
            targetBody = target.GetComponent<Rigidbody2D>();
            targetBody.bodyType = RigidbodyType2D.Kinematic;
            target.GetComponent<Stats>().SetInvincible(float.PositiveInfinity);

            var spawner = gameObject.AddComponent<EnemySpawner>();
            int radius = Mathf.CeilToInt(Mathf.Abs(panRange) / 5f) + 1;
            for (int i = -radius; i <= radius; i++)
            {
                var type = enemies[(i + radius) % enemies.Length];
                float x = i * 5f;
                spawner.Spawn(type, stage.StandingPoint(x, 0.6f), x < 0f ? -1 : 1);
            }
            spawner.enabled = false;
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
            titlePage.gameObject.SetActive(false);
            var sel = settings ? MenuScreens.Settings(canvas, CloseSub, out subRoot) : MenuScreens.HowToPlay(canvas, CloseSub, out subRoot);
            UiKit.Select(sel);
        }

        private void CloseSub()
        {
            if (subRoot == null) return;
            Destroy(subRoot.gameObject);
            subRoot = null;
            titlePage.gameObject.SetActive(true);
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
