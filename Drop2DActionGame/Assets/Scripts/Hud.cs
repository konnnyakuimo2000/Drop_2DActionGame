using UnityEngine;
using UnityEngine.UI;

namespace Drop
{
    // プレイヤーの HP を fill の横幅(anchorMax.x)で表示し、死亡したら gameOverPanel を表示する
    // 経験値バーは HP バーを複製して、その下に作る。レベルアップの選択画面は LevelUpMenu
    // 右上のミニマップ(MinimapView)と、右下の拾ったアイテムの表示(ItemPickupToast)も、なければ付ける
    public class Hud : MonoBehaviour
    {
        [SerializeField] private RectTransform fill;
        [SerializeField] private Text label;
        [SerializeField] private GameObject gameOverPanel;
        [SerializeField] private Color expColor = new Color(0.25f, 0.8f, 0.9f, 1f);
        [SerializeField] private float expBarGap = 12f;

        private RectTransform expFill;
        private Text expLabel;
        private PlayerExperience experience;

        private void Start()
        {
            var player = PlayerController.Current;
            var stats = player.Stats;
            stats.OnHPChanged += Refresh;
            stats.OnDied += () => gameOverPanel.SetActive(true);
            Refresh(stats.HP, stats.MaxHP);

            experience = PlayerExperience.Of(player);
            BuildExpBar();
            experience.OnExpChanged += RefreshExp;
            experience.OnLevelUp += _ => RefreshExp(experience.Exp, experience.Required);
            RefreshExp(experience.Exp, experience.Required);

            if (!TryGetComponent(out LevelUpMenu menu)) menu = gameObject.AddComponent<LevelUpMenu>();
            menu.Bind(experience, stats, label.font);
            // ゲームオーバーの表示を選択画面より手前に保つ
            gameOverPanel.transform.SetAsLastSibling();

            if (!TryGetComponent(out MinimapView _)) gameObject.AddComponent<MinimapView>();
            if (!TryGetComponent(out ItemPickupToast _)) gameObject.AddComponent<ItemPickupToast>();
        }

        private void Refresh(float hp, float max)
        {
            fill.anchorMax = new Vector2(hp / max, fill.anchorMax.y);
            label.text = $"HP {Mathf.CeilToInt(hp)} / {Mathf.CeilToInt(max)}";
        }

        private void BuildExpBar()
        {
            var hpBar = (RectTransform)fill.parent;
            var bar = (RectTransform)Instantiate(hpBar, hpBar.parent, false).transform;
            bar.name = "ExpBar";
            bar.anchoredPosition = hpBar.anchoredPosition - new Vector2(0f, hpBar.sizeDelta.y + expBarGap);
            // 複製したバーの中で、元の fill と label にあたるものを探す
            expFill = (RectTransform)bar.GetChild(fill.GetSiblingIndex());
            expLabel = bar.GetChild(label.transform.GetSiblingIndex()).GetComponent<Text>();
            expFill.GetComponent<Image>().color = expColor;
        }

        private void RefreshExp(float exp, float required)
        {
            expFill.anchorMax = new Vector2(Mathf.Clamp01(exp / required), expFill.anchorMax.y);
            expLabel.text = $"Lv {experience.Level}  EXP {Mathf.FloorToInt(exp)} / {Mathf.CeilToInt(required)}";
        }
    }
}
