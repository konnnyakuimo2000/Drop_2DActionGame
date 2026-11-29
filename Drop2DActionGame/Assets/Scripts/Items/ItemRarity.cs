using UnityEngine;

namespace Drop
{
    // プレハブには番号で保存されるので、値を足すときは必ず末尾に追加する
    public enum ItemRarity { Common, Uncommon, Rare, Epic, Legendary }

    // レア度ごとのテーマ色。UI でも同じ色を使う
    public static class ItemRarityColors
    {
        public static Color Get(ItemRarity rarity)
        {
            switch (rarity)
            {
                case ItemRarity.Uncommon: return new Color(0.30f, 0.80f, 0.35f);
                case ItemRarity.Rare: return new Color(0.25f, 0.55f, 1.00f);
                case ItemRarity.Epic: return new Color(0.84f, 0.24f, 0.64f);
                case ItemRarity.Legendary: return new Color(1.00f, 0.76f, 0.04f);
                default: return new Color(0.78f, 0.78f, 0.80f);
            }
        }
    }

    // レア度の抽選と、レア度による効果の倍率
    public static class ItemRarityTable
    {
        // 運が 0 のときの出やすさ(コモン〜レジェンダリー)
        private static readonly float[] baseWeights = { 60f, 25f, 10f, 4f, 1f };
        private static readonly float[] multipliers = { 1f, 1.25f, 1.5f, 2f, 3f };

        // 運が 1 上がるごとに、1段上のレア度ほど出やすくなる(重み × (1 + 運)^段)
        public static ItemRarity Roll(float luck)
        {
            float growth = 1f + Mathf.Max(0f, luck);
            float total = 0f;
            for (int i = 0; i < baseWeights.Length; i++) total += Weight(i, growth);
            float pick = Random.value * total;
            for (int i = 0; i < baseWeights.Length; i++)
            {
                pick -= Weight(i, growth);
                if (pick < 0f) return (ItemRarity)i;
            }
            return ItemRarity.Common;
        }

        // 出現中のプレイヤーの運で抽選する。プレイヤーがいなければ運 0
        public static ItemRarity RollForPlayer()
        {
            var player = PlayerController.Current;
            return Roll(player != null ? player.Stats.Luck : 0f);
        }

        // 運が luck のとき、そのレア度が出る確率(0〜1)
        public static float Chance(ItemRarity rarity, float luck)
        {
            float growth = 1f + Mathf.Max(0f, luck);
            float total = 0f;
            for (int i = 0; i < baseWeights.Length; i++) total += Weight(i, growth);
            return Weight((int)rarity, growth) / total;
        }

        public static float Multiplier(ItemRarity rarity) => multipliers[(int)rarity];

        // ItemRarityAura が付いていなければコモン扱い
        public static float MultiplierOf(Component item) =>
            item.TryGetComponent(out ItemRarityAura aura) ? Multiplier(aura.Rarity) : 1f;

        // 乗算の補正は、増える分(1.5 倍なら +0.5)に倍率を掛ける
        public static float Scale(ModifierKind kind, float value, float multiplier) =>
            kind == ModifierKind.Add ? value * multiplier : Mathf.Max(0f, 1f + (value - 1f) * multiplier);

        private static float Weight(int index, float growth) => baseWeights[index] * Mathf.Pow(growth, index);
    }
}
