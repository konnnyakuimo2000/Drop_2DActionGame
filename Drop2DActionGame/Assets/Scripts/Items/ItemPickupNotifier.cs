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
    }

    // アイテムを拾ったことを UI に知らせる。拾う側のスクリプトが、消える前に Notify を呼ぶ
    public static class ItemPickupNotifier
    {
        // プレハブ名(Pickup_ を除く)と表示名
        private static readonly Dictionary<string, string> names = new Dictionary<string, string>
        {
            { "Onigiri", "おにぎり" }, { "IronPlate", "鉄のプレート" }, { "Dumbbell", "ダンベル" },
            { "Sneaker", "スニーカー" }, { "Feather", "羽根" }, { "Bandage", "包帯" },
            { "EnergyDrink", "エナジードリンク" }, { "DrillToe", "ドリルのつま先" }, { "Pufferfish", "ハリセンボン" },
            { "Magnet", "磁石" }, { "Omamori", "お守り" }, { "OnsenManju", "温泉まんじゅう" },
            { "VampireFang", "吸血鬼の牙" }, { "ThunderBattery", "雷の電池" }, { "Kettle", "やかん" },
            { "GoldenChikuwa", "金のちくわ" }, { "Konjac", "こんにゃく" }, { "JumpUp", "ジャンプブーツ" },
            { "Heal", "回復薬" }, { "SpeedUp", "スピードアップ" },
        };

        private static readonly string[] statNames = { "最大HP", "攻撃力", "防御力", "移動速度", "ジャンプ力", "キック速度", "運", "ドロップ率", "吸い寄せ範囲" };
        private static readonly string[] rarityNames = { "コモン", "アンコモン", "レア", "エピック", "レジェンダリー" };

        public static event Action<ItemPickupInfo> OnPicked;

        // ドメインリロードが無効なので、Play のたびに購読を空にする
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() => OnPicked = null;

        public static void Notify(Component pickup, string effect)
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
            });
        }

        public static string RarityName(ItemRarity rarity) => rarityNames[(int)rarity];

        // 例: 「攻撃力 +0.5」「移動速度 ×1.5(10秒)」
        public static string Describe(StatType stat, ModifierKind kind, float value, float duration)
        {
            int i = (int)stat;
            string name = i < statNames.Length ? statNames[i] : stat.ToString();
            string amount = kind == ModifierKind.Add ? $"+{value:0.##}" : $"×{value:0.##}";
            return duration > 0f ? $"{name} {amount}({duration:0.#}秒)" : $"{name} {amount}";
        }
    }
}
