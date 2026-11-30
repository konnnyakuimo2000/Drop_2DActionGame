using UnityEngine;

namespace Drop
{
    // サンプル: 触れるとジャンプ力を上昇させる。上がり幅にはレア度の倍率が掛かる
    public class JumpUpPickup : MonoBehaviour
    {
        [SerializeField] private StatType stat = StatType.JumpPower;
        [SerializeField] private ModifierKind kind = ModifierKind.Multiply;
        [SerializeField] private float value = 1.5f;
        [SerializeField] private float duration = 5f;

        private void OnTriggerEnter2D(Collider2D other)
        {
            if (!PlayerController.TryGetFromCollider(other, out var player)) return;

            float m = ItemRarityTable.MultiplierOf(this);
            float scaled = ItemRarityTable.Scale(kind, value, m);
            player.Stats.AddModifier(stat, kind, scaled, duration);
            ItemPickupNotifier.Notify(this, ItemPickupNotifier.Describe(stat, kind, scaled, duration),
                ItemPickupNotifier.Describe(stat, kind, scaled, duration, true));

            Destroy(gameObject);
        }
    }
}
