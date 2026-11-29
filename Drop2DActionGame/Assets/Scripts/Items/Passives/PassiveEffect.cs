using UnityEngine;

namespace Drop
{
    // プレイヤーに付いて効き続ける効果。PassivePickup の子に非アクティブで置いておく
    // 拾うたびに、そのアイテムのレア度の倍率(コモン 1 〜 レジェンダリー 3)だけ Level が上がる
    // 最初の1個もレア度の倍率から始まる。数で効く効果(雷の本数など)は Count を使う
    public abstract class PassiveEffect : MonoBehaviour
    {
        [SerializeField, Min(1)] private int maxLevel = 5;

        public float Level { get; private set; } = 1f;
        public int Count => Mathf.Max(1, Mathf.FloorToInt(Level));
        protected PlayerController Player { get; private set; }
        protected Stats Stats { get; private set; }

        // 有効にする前に PassivePickup が呼ぶ
        public void Attach(PlayerController player, float level)
        {
            Player = player;
            Stats = player.Stats;
            Level = Mathf.Min(level, maxLevel);
        }

        public void LevelUp(float amount)
        {
            if (Level >= maxLevel) return;
            Level = Mathf.Min(maxLevel, Level + amount);
            OnLevelUp();
        }

        protected virtual void OnLevelUp() { }
    }
}
