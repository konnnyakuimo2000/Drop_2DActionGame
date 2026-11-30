using System.Collections.Generic;
using UnityEngine;

namespace Drop
{
    // UI 用の小さなドット絵のアイコン。絵は Art/UI/Resources/UI/Icons/<Icon の名前>.png(ステータスは24×24、その他は9×9。補間なし)
    // アイコンを足すときは、PNG を同じフォルダに置き、Icon の末尾に同じ名前を足す
    public static class PixelIcons
    {
        public enum Icon { Heart, Gem, Skull, Hourglass, Crown, Sword, Shield, Boot, Wing, Bolt, Clover, Bag, Magnet, Arrow, Dagger, Diamond }

        private const string Folder = "UI/Icons/";

        private static readonly Dictionary<Icon, Sprite> cache = new Dictionary<Icon, Sprite>();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() => cache.Clear();

        public static Sprite Get(Icon icon)
        {
            if (cache.TryGetValue(icon, out var sprite) && sprite != null) return sprite;
            sprite = Resources.Load<Sprite>(Folder + icon);
            if (sprite == null) Debug.LogWarning($"アイコンの絵がありません: Resources/{Folder}{icon}.png");
            cache[icon] = sprite;
            return sprite;
        }

        public static Icon ForStat(StatType stat)
        {
            switch (stat)
            {
                case StatType.MaxHP: return Icon.Heart;
                case StatType.Attack: return Icon.Sword;
                case StatType.Defense: return Icon.Shield;
                case StatType.MoveSpeed: return Icon.Boot;
                case StatType.JumpPower: return Icon.Wing;
                case StatType.DropKickSpeed: return Icon.Bolt;
                case StatType.Luck: return Icon.Clover;
                case StatType.DropRate: return Icon.Bag;
                case StatType.PickupRange: return Icon.Magnet;
                default: return Icon.Gem;
            }
        }
    }
}
