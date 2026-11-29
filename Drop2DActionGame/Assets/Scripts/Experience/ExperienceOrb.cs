using UnityEngine;

namespace Drop
{
    // 触れると経験値が入って消える。Item レイヤーに置くと磁石で引き寄せられる
    public class ExperienceOrb : MonoBehaviour
    {
        [SerializeField, Min(0f)] private float amount = 1f;

        // 落とすときに ItemDropper が敵ごとの量を入れる
        public float Amount
        {
            get => amount;
            set => amount = Mathf.Max(0f, value);
        }

        private void OnTriggerEnter2D(Collider2D other)
        {
            if (amount <= 0f || !PlayerController.TryGetFromCollider(other, out var player)) return;
            PlayerExperience.Of(player).Add(amount);
            // 同じフレームに2回呼ばれても二重に入れない
            amount = 0f;
            Destroy(gameObject);
        }
    }
}
