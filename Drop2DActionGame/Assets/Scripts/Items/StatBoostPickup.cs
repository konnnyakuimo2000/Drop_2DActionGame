using System;
using UnityEngine;

namespace Drop
{
    // 触れると、ステータス補正・回復・無敵をまとめて適用して消える
    // 補正だけ、回復だけのアイテムもこれ1つで作れる
    // 補正・回復量・無敵時間にはレア度の倍率が掛かる。補正の秒数は変わらない
    public class StatBoostPickup : MonoBehaviour
    {
        [Serializable]
        private struct Boost
        {
            public StatType stat;
            public ModifierKind kind;
            public float value;
            [Tooltip("秒数。0 なら永続")]
            public float duration;
        }

        [SerializeField] private Boost[] boosts = Array.Empty<Boost>();
        [SerializeField, Min(0f)] private float heal;
        [SerializeField, Min(0f)] private float invincibleSeconds;

        private void OnTriggerEnter2D(Collider2D other)
        {
            if (!PlayerController.TryGetFromCollider(other, out var player)) return;
            var stats = player.Stats;
            float m = ItemRarityTable.MultiplierOf(this);
            var effects = new System.Collections.Generic.List<string>();
            var japanese = new System.Collections.Generic.List<string>();
            foreach (var b in boosts)
            {
                float value = ItemRarityTable.Scale(b.kind, b.value, m);
                stats.AddModifier(b.stat, b.kind, value, b.duration);
                effects.Add(ItemPickupNotifier.Describe(b.stat, b.kind, value, b.duration));
                japanese.Add(ItemPickupNotifier.Describe(b.stat, b.kind, value, b.duration, true));
            }
            // 最大 HP を上げた分も回復できるよう、補正の後に回復する
            if (heal > 0f)
            {
                stats.Heal(heal * m);
                effects.Add(ItemPickupNotifier.HealText(heal * m));
                japanese.Add(ItemPickupNotifier.HealText(heal * m, true));
            }
            if (invincibleSeconds > 0f)
            {
                if (!player.TryGetComponent(out PickupInvincibility protection))
                    protection = player.gameObject.AddComponent<PickupInvincibility>();
                float seconds = invincibleSeconds * m;
                if (protection.TryGrant(stats, seconds, out float wait))
                {
                    effects.Add(ItemPickupNotifier.InvincibleText(seconds));
                    japanese.Add(ItemPickupNotifier.InvincibleText(seconds, true));
                }
                else
                {
                    int remaining = Mathf.CeilToInt(wait);
                    effects.Add($"Invulnerability ready in {remaining}s");
                    japanese.Add($"無敵まで {remaining}秒");
                }
            }
            ItemPickupNotifier.Notify(this, string.Join("\n", effects), string.Join("\n", japanese));
            Destroy(gameObject);
        }
    }
}
