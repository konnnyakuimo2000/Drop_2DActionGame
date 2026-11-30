using System;
using System.Collections.Generic;
using UnityEngine;

namespace Drop
{
    // 拾ったアイテムの表示用の情報
    public struct ItemPickupInfo
    {
        public string Name;
        public Sprite Icon;
        public ItemRarity Rarity;
        // 効果の説明。複数あるときは改行でつなぐ
        public string Effect;
        public string JapaneseEffect;
    }

    // アイテムを拾ったことを UI に知らせる。拾う側のスクリプトが、消える前に Notify を呼ぶ
    // 名前の表にないアイテムはプレハブ名をそのまま出す
    public static class ItemPickupNotifier
    {
        // プレハブ名(Pickup_ を除く)と表示名。絵は「ドロップキックにまつわる装備」に描き替えてあり、ファイル名は元のアイテムのまま
        private static readonly Dictionary<string, string> names = new Dictionary<string, string>
        {
            { "Onigiri", "Woolen Socks" }, { "Bandage", "Binding Tape" }, { "IronPlate", "Iron Kneeguard" },
            { "Dumbbell", "Leaden Anklet" }, { "Sneaker", "Acrobat's Shoes" }, { "Feather", "Plumed Anklet" },
            { "EnergyDrink", "Warrior's Headband" }, { "DrillToe", "Spiral Toecap" }, { "Pufferfish", "Reckless Shorts" },
            { "Magnet", "Lodestone Soles" }, { "Omamori", "Black Belt" }, { "OnsenManju", "Mending Wraps" },
            { "VampireFang", "Vampire Heel" }, { "ThunderBattery", "Thunder Spur" }, { "Kettle", "Orbiting Kickball" },
            { "GoldenChikuwa", "Golden Greaves" }, { "Konjac", "Meteor Trousers" }, { "JumpUp", "Spring-Heeled Boots" },
            { "HealthPotionPickup", "Healing Draught" }, { "Heal", "Healing Salve" }, { "SpeedUp", "Swiftness" },
        };

        private static readonly string[] statNames = { "Max HP", "Attack", "Defense", "Move Speed", "Jump Power", "Kick Speed", "Luck", "Drop Rate", "Pickup Range" };
        private static readonly string[] rarityNames = { "Common", "Uncommon", "Rare", "Epic", "Legendary" };

        public static event Action<ItemPickupInfo> OnPicked;

        // ドメインリロードが無効なので、Play のたびに購読を空にする
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() => OnPicked = null;

        public static void Notify(Component pickup, string effect, string japaneseEffect = null)
        {
            if (OnPicked == null) return;
            var go = pickup.gameObject;
            string key = go.name.Replace("(Clone)", "").Replace("Pickup_", "").Trim();
            var aura = go.GetComponent<ItemRarityAura>();
            // 子の最初の SpriteRenderer が本体の絵。オーラはその子なので後になる
            var sr = go.GetComponentInChildren<SpriteRenderer>();
            OnPicked(new ItemPickupInfo
            {
                Name = names.TryGetValue(key, out var n) ? n : key,
                Icon = sr != null ? sr.sprite : null,
                Rarity = aura != null ? aura.Rarity : ItemRarity.Common,
                Effect = effect,
                JapaneseEffect = japaneseEffect,
            });
        }

        public static string RarityName(ItemRarity rarity) => rarityNames[(int)rarity];

        public static string StatName(StatType stat)
        {
            int i = (int)stat;
            return i < statNames.Length ? statNames[i] : stat.ToString();
        }

        // 例: "Attack +0.5" "Move Speed x1.5 (10s)"
        public static string Describe(StatType stat, ModifierKind kind, float value, float duration, bool japanese = false)
        {
            string amount = kind == ModifierKind.Add ? $"+{value:0.##}" : $"x{value:0.##}";
            if (japanese)
            {
                var label = GameText.Japanese(StatName(stat));
                return duration > 0f ? $"{label} {amount}（{duration:0.#}秒）" : $"{label} {amount}";
            }
            return duration > 0f ? $"{StatName(stat)} {amount} ({duration:0.#}s)" : $"{StatName(stat)} {amount}";
        }

        public static string HealText(float amount, bool japanese = false) => japanese ? $"HPを{amount:0.##}回復" : $"Heals {amount:0.##}";

        public static string InvincibleText(float seconds, bool japanese = false) => japanese ? $"無敵 {seconds:0.#}秒" : $"Invulnerable {seconds:0.#}s";

        // ずっと効くアイテムを初めて拾ったとき / 重ねて拾ったとき
        public static string PassiveText(float level, bool japanese = false) => japanese ? $"パッシブ（Lv {level:0.##}）" : $"Passive (Lv {level:0.##})";

        public static string PassiveLevelUpText(float added, float level, bool japanese = false) => japanese ? $"強化 +{added:0.##}（Lv {level:0.##}）" : $"Level +{added:0.##} (Lv {level:0.##})";
    }
}
