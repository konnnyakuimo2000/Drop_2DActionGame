using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace Drop
{
    // レベルが上がるとゲームを止め、ステータスアップを3枚のカードから1枚選ばせる
    // 上がり幅は選択肢が出るたびに min〜max から step 刻みでランダムに決める
    // ←/→(UI/Navigate)で選んで Enter(UI/Submit)、またはマウスでカードを押して決める。画面は実行時に作る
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

        private class Card
        {
            public RectTransform Rect;
            public Image Frame;
            public Image Icon;
            public Text Name;
            public Text Value;
            public LocalizedLabel Current;
        }

        [SerializeField, Min(1)] private int choiceCount = 3;
        [SerializeField] private Upgrade[] upgrades =
        {
            new Upgrade { label = "Max HP", stat = StatType.MaxHP, kind = ModifierKind.Add, min = 1f, max = 2f, step = 1f, healByValue = true },
            new Upgrade { label = "Attack", stat = StatType.Attack, kind = ModifierKind.Add, min = 0.3f, max = 0.8f, step = 0.1f },
            new Upgrade { label = "Move Speed", stat = StatType.MoveSpeed, kind = ModifierKind.Multiply, min = 1.03f, max = 1.08f, step = 0.01f },
            new Upgrade { label = "Jump Power", stat = StatType.JumpPower, kind = ModifierKind.Multiply, min = 1.02f, max = 1.06f, step = 0.01f },
            new Upgrade { label = "Kick Speed", stat = StatType.DropKickSpeed, kind = ModifierKind.Multiply, min = 1.05f, max = 1.15f, step = 0.01f },
            new Upgrade { label = "Luck", stat = StatType.Luck, kind = ModifierKind.Add, min = 0.1f, max = 0.4f, step = 0.05f },
            new Upgrade { label = "Drop Rate", stat = StatType.DropRate, kind = ModifierKind.Add, min = 0.1f, max = 0.3f, step = 0.05f },
            new Upgrade { label = "Pickup Range", stat = StatType.PickupRange, kind = ModifierKind.Add, min = 0.5f, max = 1f, step = 0.25f },
        };
        // 開いた直後の入力を受け付けない時間(押しっぱなしの誤選択を防ぐ)
        [SerializeField] private float inputDelay = 0.35f;

        private readonly List<int> choices = new List<int>();
        // choices と同じ並びで、決まった上がり幅
        private readonly List<float> values = new List<float>();
        private readonly List<Card> cards = new List<Card>();
        private Stats stats;
        private PlayerExperience experience;
        private InputAction navigate;
        private InputAction submit;
        private RectTransform canvas;
        private GameObject panel;
        private LocalizedLabel title;
        private LocalizedLabel subtitle;
        private int pending;
        private int selected;
        private bool navigateHeld;
        private float savedTimeScale = 1f;
        private float openedAt;

        public bool IsOpen => panel != null && panel.activeSelf;

        private void Awake()
        {
            navigate = InputSystem.actions.FindAction("UI/Navigate");
            submit = InputSystem.actions.FindAction("UI/Submit");
        }

        // HUD が Start で呼ぶ。font は互換のために残している(UiKit の文字を使う)
        public void Bind(PlayerExperience exp, Stats playerStats, Font uiFont)
        {
            experience = exp;
            stats = playerStats;
            experience.OnLevelUp += HandleLevelUp;
        }

        private void OnDestroy()
        {
            if (experience != null) experience.OnLevelUp -= HandleLevelUp;
            // 選択中にシーンが切り替わっても止まったままにしない
            if (IsOpen) Time.timeScale = savedTimeScale;
            if (canvas != null) Destroy(canvas.gameObject);
        }

        private void HandleLevelUp(int level)
        {
            if (stats.IsDead || upgrades.Length == 0) return;
            pending++;
            if (!IsOpen) Open();
            else RefreshTitle();
        }

        private void Open()
        {
            if (panel == null) BuildPanel();
            PickChoices();
            selected = 1 % Mathf.Max(1, choices.Count);
            navigateHeld = true;
            panel.SetActive(true);
            openedAt = Time.unscaledTime;
            RefreshTitle();
            Refresh();
            savedTimeScale = Time.timeScale;
            Time.timeScale = 0f;
        }

        private void Close()
        {
            panel.SetActive(false);
            Time.timeScale = savedTimeScale > 0f ? savedTimeScale : 1f;
        }

        private void Update()
        {
            if (!IsOpen) return;
            AnimateCards();
            if (Time.unscaledTime - openedAt < inputDelay) return;

            float x = navigate != null ? navigate.ReadValue<Vector2>().x : 0f;
            if (Mathf.Abs(x) < 0.5f) navigateHeld = false;
            else if (!navigateHeld)
            {
                navigateHeld = true;
                Select((selected + (x > 0f ? 1 : -1) + choices.Count) % choices.Count);
            }

            if (submit != null && submit.WasPressedThisFrame()) Choose(selected);
        }

        private void Select(int index)
        {
            if (index == selected) return;
            selected = index;
            GameAudio.Play(Sfx.UiMove);
            Refresh();
        }

        private void Choose(int index)
        {
            if (!IsOpen || Time.unscaledTime - openedAt < inputDelay || index < 0 || index >= choices.Count) return;
            var u = upgrades[choices[index]];
            float value = values[index];
            stats.AddModifier(u.stat, u.kind, value);
            if (u.healByValue) stats.Heal(u.kind == ModifierKind.Add ? value : 0f);
            GameAudio.Play(Sfx.UiConfirm);

            pending--;
            if (pending > 0 && !stats.IsDead)
            {
                PickChoices();
                selected = 1 % Mathf.Max(1, choices.Count);
                openedAt = Time.unscaledTime;
                RefreshTitle();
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
            if (choices.Count > cards.Count) choices.RemoveRange(cards.Count, choices.Count - cards.Count);
            values.Clear();
            foreach (int c in choices)
            {
                var u = upgrades[c];
                values.Add(RollValue(u.min, u.max, u.step, UnityEngine.Random.value));
            }
            for (int i = 0; i < cards.Count; i++)
            {
                var card = cards[i];
                card.Rect.gameObject.SetActive(i < choices.Count);
                if (i >= choices.Count) continue;
                var u = upgrades[choices[i]];
                card.Icon.sprite = PixelIcons.Get(PixelIcons.ForStat(u.stat));
                card.Name.text = u.label;
                card.Value.text = FormatValue(u.kind, values[i]);
                float current = CurrentValue(u.stat);
                card.Current.SetWords($"Now {current:0.##}", $"現在 {current:0.##}");
            }
        }

        private void RefreshTitle()
        {
            if (title == null) return;
            title.SetWords($"Level {experience.Level}", $"レベル {experience.Level}");
            subtitle.SetWords(pending > 1 ? $"Choose a boon  ({pending - 1} more to come)" : "Choose a boon",
                pending > 1 ? $"強化をひとつ選択（この後さらに{pending - 1}回）" : "強化をひとつ選択");
        }

        private void Refresh()
        {
            for (int i = 0; i < cards.Count; i++)
            {
                bool on = i == selected;
                cards[i].Frame.sprite = on ? UiKit.ButtonLitSprite : UiKit.PanelSprite;
                cards[i].Name.color = on ? UiKit.Accent : UiKit.TextColor;
            }
        }

        private void AnimateCards()
        {
            for (int i = 0; i < cards.Count; i++)
            {
                bool on = i == selected;
                float target = on ? 1.06f : 0.96f;
                var r = cards[i].Rect;
                float s = Mathf.Lerp(r.localScale.x, target, Time.unscaledDeltaTime * 14f);
                r.localScale = new Vector3(s, s, 1f);
                float bob = on ? Mathf.Sin(Time.unscaledTime * 4f) * 6f : 0f;
                cards[i].Icon.rectTransform.anchoredPosition = new Vector2(0f, -150f + bob);
            }
        }

        private float CurrentValue(StatType stat)
        {
            switch (stat)
            {
                case StatType.MaxHP: return stats.MaxHP;
                case StatType.Attack: return stats.Attack;
                case StatType.Defense: return stats.Defense;
                case StatType.MoveSpeed: return stats.MoveSpeed;
                case StatType.JumpPower: return stats.JumpPower;
                case StatType.DropKickSpeed: return stats.DropKickSpeed;
                case StatType.Luck: return stats.Luck;
                case StatType.DropRate: return stats.DropRate;
                case StatType.PickupRange: return stats.PickupRange;
                default: return 0f;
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

        private void BuildPanel()
        {
            canvas = UiKit.CreateCanvas("LevelUpMenu", 50);
            panel = UiKit.Rect(canvas, "LevelUpPanel").gameObject;
            UiKit.Stretch((RectTransform)panel.transform);
            var dim = UiKit.Picture(panel.transform, "Dim", Lighting.WhitePixel, new Color(0.02f, 0f, 0.03f, 0.72f), false);
            UiKit.Stretch(dim.rectTransform);

            var center = new Vector2(0.5f, 0.5f);
            title = UiKit.Heading(panel.transform, "Level", UiKit.TitleSize + 21, UiKit.Accent, TextAnchor.MiddleCenter);
            UiKit.Place(title.rectTransform, center, new Vector2(0f, 384f), new Vector2(1400f, 120f));
            var rule = UiKit.Ornament(panel.transform, "Rule", 900f);
            UiKit.Place(rule, center, new Vector2(0f, 314f), rule.sizeDelta);
            subtitle = UiKit.Label(panel.transform, "", UiKit.Body, UiKit.TextColor, TextAnchor.MiddleCenter);
            UiKit.Place(subtitle.rectTransform, center, new Vector2(0f, 260f), new Vector2(1400f, 50f));
            var hint = UiKit.Label(panel.transform, "A / D  Choose      Enter  Confirm      or use the mouse", UiKit.Small, UiKit.SubText, TextAnchor.MiddleCenter);
            UiKit.Place(hint.rectTransform, center, new Vector2(0f, -412f), new Vector2(1400f, 40f));

            int count = Mathf.Min(choiceCount, upgrades.Length);
            const float width = 400f, gap = 60f;
            float left = -(count * width + (count - 1) * gap) / 2f + width / 2f;
            for (int i = 0; i < count; i++)
            {
                var frame = UiKit.Panel(panel.transform, "Card" + i);
                UiKit.Place(frame.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(left + i * (width + gap), -70f), new Vector2(width, 520f), new Vector2(0.5f, 0.5f));
                frame.raycastTarget = true;
                var icon = UiKit.Picture(frame.transform, "Icon", null, Color.white);
                UiKit.Place(icon.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -150f), new Vector2(144f, 144f), new Vector2(0.5f, 0.5f));
                var name = UiKit.Label(frame.transform, "", UiKit.Body, UiKit.TextColor, TextAnchor.MiddleCenter);
                UiKit.Place(name.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -290f), new Vector2(width, 60f), new Vector2(0.5f, 0.5f));
                var value = UiKit.Heading(frame.transform, "", UiKit.HeadingSize, UiKit.GoodColor, TextAnchor.MiddleCenter);
                UiKit.Place(value.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -370f), new Vector2(width, 80f), new Vector2(0.5f, 0.5f));
                var current = UiKit.Number(frame.transform, "", UiKit.SubText, TextAnchor.MiddleCenter);
                UiKit.Place(current.rectTransform, new Vector2(0.5f, 0f), new Vector2(0f, 50f), new Vector2(width, 40f), new Vector2(0.5f, 0.5f));
                int index = i;
                var pointer = frame.gameObject.AddComponent<UiPointer>();
                pointer.Enter = () => Select(index);
                pointer.Click = () => Choose(index);
                cards.Add(new Card { Rect = frame.rectTransform, Frame = frame, Icon = icon, Name = name, Value = value, Current = current });
            }
        }
    }
}
