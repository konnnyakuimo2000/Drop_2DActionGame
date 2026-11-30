using Drop;
using UnityEngine;

// 回復のポーション: 触れると HP を回復して消える。回復量にはレア度の倍率が掛かる
public class HealthPotionPickup : MonoBehaviour
{
    [SerializeField, Min(0f)] private float healAmount = 3f;

    private void OnTriggerEnter2D(Collider2D other)
    {
        if (!PlayerController.TryGetFromCollider(other, out var player)) return;
        float amount = healAmount * ItemRarityTable.MultiplierOf(this);
        player.Stats.Heal(amount);
        ItemPickupNotifier.Notify(this, ItemPickupNotifier.HealText(amount),
            ItemPickupNotifier.HealText(amount, true));
        Destroy(gameObject);
    }
}
