using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace Drop
{
    // レベルが上がるとゲームを止め、ステータスアップを3つから1つ選ばせる
    // 上がり幅は選択肢が出るたびに min〜max から step 刻みでランダムに決める
    // ←/→(UI/Navigate)で選び、Enter(UI/Submit)で決定。画面は実行時に作る
    // 一度に複数レベル上がったときは、上がった回数だけ続けて選ぶ
    public class LevelUpMenu : MonoBehaviour
    {
        [Serializable]
        private struct Upgrade
        {
            // ステータスの名前。上がり幅は後ろに自動で付く
            public string label;
            public StatType stat;
            public ModifierKind kind;
            // Multiply は倍率(1.1 で +10%)
            public float min;
            public float max;
            [Min(0f)] public float step;
            // true なら上がった分だけ回復する(最大 HP 用)
            public bool healByValue;
        }

        [SerializeField, Min(1)] private int choiceCount = 3;
        [SerializeField] private Upgrade[] upgrades =
        {
            new Upgrade { label = "最大HP", stat = StatType.MaxHP, kind = ModifierKind.Add, min = 1f, max = 2f, step = 1f, healByValue = true },
            new Upgrade { label = "攻撃力", stat = StatType.Attack, kind = ModifierKind.Add, min = 0.3f, max = 0.8f, step = 0.1f },
            new Upgrade { label = "移動速度", stat = StatType.MoveSpeed, kind = ModifierKind.Multiply, min = 1.05f, max = 1.15f, step = 0.01f },
            new Upgrade { label = "ジャンプ力", stat = StatType.JumpPower, kind = ModifierKind.Multiply, min = 1.04f, max = 1.12f, step = 0.01f },
            new Upgrade { label = "キック速度", stat = StatType.DropKickSpeed, kind = ModifierKind.Multiply, min = 1.05f, max = 1.15f, step = 0.01f },
            new Upgrade { label = "運", stat = StatType.Luck, kind = ModifierKind.Add, min = 0.1f, max = 0.4f, step = 0.05f },
            new Upgrade { label = "ドロップ率", stat = StatType.DropRate, kind = ModifierKind.Add, min = 0.1f, max = 0.3f, step = 0.05f },
            new Upgrade { label = "吸い寄せ範囲", stat = StatType.PickupRange, kind = ModifierKind.Add, min = 0.5f, max = 1f, step = 0.25f },
        };
        [SerializeField] private Color selectedColor = new Color(1f, 0.85f, 0.3f, 1f);
        [SerializeField] private Color normalColor = new Color(0.15f, 0.15f, 0.2f, 0.95f);

        private readonly List<int> choices = new List<int>();
        // choices と同じ並びで、決まった上がり幅
        private readonly List<float> values = new List<float>();
        private readonly List<Image> boxes = new List<Image>();
        private readonly List<Text> texts = new List<Text>();
        private Stats stats;
        private PlayerExperience experience;
        private InputAction navigate;
        private InputAction submit;
        private GameObject panel;
        private Font font;
        private int pending;
        private int selected;
        private bool navigateHeld;
        private float savedTimeScale = 1f;

        public bool IsOpen => panel != null && panel.activeSelf;

        private void Awake()
        {
            navigate = InputSystem.actions.FindAction("UI/Navigate");
            submit = InputSystem.actions.FindAction("UI/Submit");
        }

        // Hud が Start で呼ぶ
        public void Bind(PlayerExperience exp, Stats playerStats, Font uiFont)
        {
            experience = exp;
            stats = playerStats;
            font = uiFont;
            experience.OnLevelUp += HandleLevelUp;
        }

        private void OnDestroy()
        {
            if (experience != null) experience.OnLevelUp -= HandleLevelUp;
            // 選択中にシーンが切り替わっても止まったままにしない
            if (IsOpen) Time.timeScale = savedTimeScale;
        }

        private void HandleLevelUp(int level)
        {
            if (stats.IsDead || upgrades.Length == 0) return;
            pending++;
            if (!IsOpen) Open();
        }

        private void Open()
        {
            if (panel == null) BuildPanel();
            PickChoices();
            selected = 0;
            // 開いた瞬間に押していた方向キーで選択が動かないようにする
            navigateHeld = true;
            panel.SetActive(true);
            Refresh();
            savedTimeScale = Time.timeScale;
            Time.timeScale = 0f;
        }

        private void Close()
        {
            panel.SetActive(false);
            Time.timeScale = savedTimeScale;
        }

        private void Update()
        {
            if (!IsOpen) return;

            float x = navigate != null ? navigate.ReadValue<Vector2>().x : 0f;
            if (Mathf.Abs(x) < 0.5f) navigateHeld = false;
            else if (!navigateHeld)
            {
                navigateHeld = true;
                selected = (selected + (x > 0f ? 1 : -1) + choices.Count) % choices.Count;
                Refresh();
            }

            if (submit != null && submit.WasPressedThisFrame()) Choose();
        }

        private void Choose()
        {
            var u = upgrades[choices[selected]];
            float value = values[selected];
            stats.AddModifier(u.stat, u.kind, value);
            if (u.healByValue) stats.Heal(u.kind == ModifierKind.Add ? value : 0f);

            pending--;
            if (pending > 0 && !stats.IsDead)
            {
                PickChoices();
                selected = 0;
                Refresh();
            }
            else
            {
                pending = 0;
                Close();
            }
        }

        // 重ならないように choiceCount 個を選ぶ
        private void PickChoices()
        {
            choices.Clear();
            for (int i = 0; i < upgrades.Length; i++) choices.Add(i);
            for (int i = choices.Count - 1; i > 0; i--)
            {
                int j = UnityEngine.Random.Range(0, i + 1);
                (choices[i], choices[j]) = (choices[j], choices[i]);
            }
            if (choices.Count > boxes.Count) choices.RemoveRange(boxes.Count, choices.Count - boxes.Count);
            values.Clear();
            foreach (int c in choices)
            {
                var u = upgrades[c];
                values.Add(RollValue(u.min, u.max, u.step, UnityEngine.Random.value));
            }
            for (int i = 0; i < texts.Count; i++)
            {
                boxes[i].gameObject.SetActive(i < choices.Count);
                if (i < choices.Count) texts[i].text = upgrades[choices[i]].label + "\n" + FormatValue(upgrades[choices[i]].kind, values[i]);
            }
        }

        // t は 0〜1 の乱数。シミュレーターからも同じ式で使う
        public static float RollValue(float min, float max, float step, float t)
        {
            if (max < min) (min, max) = (max, min);
            if (step <= 0f) return Mathf.Lerp(min, max, t);
            int steps = Mathf.FloorToInt((max - min) / step + 0.0001f);
            return min + step * Mathf.Min(steps, Mathf.FloorToInt(t * (steps + 1)));
        }

        // 加算は「+0.5」、乗算は「+10%」
        public static string FormatValue(ModifierKind kind, float value) =>
            kind == ModifierKind.Add ? $"+{value:0.##}" : $"+{(value - 1f) * 100f:0.#}%";

        private void Refresh()
        {
            for (int i = 0; i < boxes.Count; i++)
            {
                bool on = i == selected;
                boxes[i].color = on ? selectedColor : normalColor;
                texts[i].color = on ? Color.black : Color.white;
            }
        }

        private void BuildPanel()
        {
            panel = CreateRect("LevelUpPanel", transform, Vector2.zero, Vector2.one);
            panel.AddComponent<Image>().color = new Color(0f, 0f, 0f, 0.6f);
            // HUD の中で一番手前に出す
            panel.transform.SetAsLastSibling();

            var title = CreateText("Title", panel.transform, "LEVEL UP!", 72);
            title.rectTransform.anchorMin = new Vector2(0f, 0.68f);
            title.rectTransform.anchorMax = new Vector2(1f, 0.82f);

            var hint = CreateText("Hint", panel.transform, "←/→ で選んで Enter で決定", 32);
            hint.rectTransform.anchorMin = new Vector2(0f, 0.22f);
            hint.rectTransform.anchorMax = new Vector2(1f, 0.3f);

            int count = Mathf.Min(choiceCount, upgrades.Length);
            const float width = 0.22f, gap = 0.03f;
            float left = 0.5f - (count * width + (count - 1) * gap) / 2f;
            for (int i = 0; i < count; i++)
            {
                float x = left + i * (width + gap);
                var box = CreateRect("Choice" + i, panel.transform, new Vector2(x, 0.36f), new Vector2(x + width, 0.6f));
                boxes.Add(box.AddComponent<Image>());
                texts.Add(CreateText("Label", box.transform, "", 40));
            }
        }

        private static GameObject CreateRect(string objectName, Transform parent, Vector2 anchorMin, Vector2 anchorMax)
        {
            var go = new GameObject(objectName, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var rect = (RectTransform)go.transform;
            rect.anchorMin = anchorMin;
            rect.anchorMax = anchorMax;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
            return go;
        }

        private Text CreateText(string objectName, Transform parent, string value, int size)
        {
            var go = CreateRect(objectName, parent, Vector2.zero, Vector2.one);
            var text = go.AddComponent<Text>();
            text.font = font;
            text.fontSize = size;
            text.alignment = TextAnchor.MiddleCenter;
            text.color = Color.white;
            text.text = value;
            return text;
        }
    }
}
