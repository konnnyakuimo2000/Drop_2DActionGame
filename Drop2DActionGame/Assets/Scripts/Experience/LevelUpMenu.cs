using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace Drop
{
    // レベルが上がるとゲームを止め、ステータスアップを3つから1つ選ばせる
    // ←/→(UI/Navigate)で選び、Enter(UI/Submit)で決定。画面は実行時に作る
    // 一度に複数レベル上がったときは、上がった回数だけ続けて選ぶ
    public class LevelUpMenu : MonoBehaviour
    {
        [Serializable]
        private struct Upgrade
        {
            public string label;
            public StatType stat;
            public ModifierKind kind;
            public float value;
            // 最大 HP を上げたときに一緒に回復する量など
            public float heal;
        }

        [SerializeField, Min(1)] private int choiceCount = 3;
        [SerializeField] private Upgrade[] upgrades =
        {
            new Upgrade { label = "最大HP +1", stat = StatType.MaxHP, kind = ModifierKind.Add, value = 1f, heal = 1f },
            new Upgrade { label = "攻撃力 +0.5", stat = StatType.Attack, kind = ModifierKind.Add, value = 0.5f },
            new Upgrade { label = "移動速度 +10%", stat = StatType.MoveSpeed, kind = ModifierKind.Multiply, value = 1.1f },
            new Upgrade { label = "ジャンプ力 +8%", stat = StatType.JumpPower, kind = ModifierKind.Multiply, value = 1.08f },
            new Upgrade { label = "キック速度 +10%", stat = StatType.DropKickSpeed, kind = ModifierKind.Multiply, value = 1.1f },
            new Upgrade { label = "運 +0.25", stat = StatType.Luck, kind = ModifierKind.Add, value = 0.25f },
            new Upgrade { label = "ドロップ率 +20%", stat = StatType.DropRate, kind = ModifierKind.Add, value = 0.2f },
        };
        [SerializeField] private Color selectedColor = new Color(1f, 0.85f, 0.3f, 1f);
        [SerializeField] private Color normalColor = new Color(0.15f, 0.15f, 0.2f, 0.95f);

        private readonly List<int> choices = new List<int>();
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
            stats.AddModifier(u.stat, u.kind, u.value);
            if (u.heal > 0f) stats.Heal(u.heal);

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
            for (int i = 0; i < texts.Count; i++)
            {
                boxes[i].gameObject.SetActive(i < choices.Count);
                if (i < choices.Count) texts[i].text = upgrades[choices[i]].label;
            }
        }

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
