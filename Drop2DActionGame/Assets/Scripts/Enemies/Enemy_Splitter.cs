using UnityEngine;

namespace Drop
{
    // 分裂型: 大きな体で、倒すと一回り小さい 2 体に分裂する(最大 2 回)。体力は減っていく
    // 分裂後も大きめで、低く跳ねて散らばるだけなので、落下蹴りで踏みやすい
    [RequireComponent(typeof(Rigidbody2D), typeof(Stats), typeof(Collider2D))]
    public class Enemy_Splitter : MonoBehaviour
    {
        [SerializeField] private int generation;
        // この距離に入ると追い始める
        [SerializeField] private float sightRange = 16f;

        private Rigidbody2D rb;
        private Stats stats;

        private void Awake()
        {
            rb = GetComponent<Rigidbody2D>();
            stats = GetComponent<Stats>();
            stats.OnDied += Split;
        }

        private void Split()
        {
            if (generation < 2)
            {
                for (int i = -1; i <= 1; i += 2)
                {
                    var child = Instantiate(gameObject, transform.position + Vector3.right * i * 1f, Quaternion.identity);
                    child.transform.localScale = transform.localScale * 0.8f;
                    child.GetComponent<Enemy_Splitter>().generation = generation + 1;
                    var cs = child.GetComponent<Stats>();
                    cs.AddModifier(StatType.MaxHP, ModifierKind.Add, -(generation + 1f));
                    cs.Heal(100f);
                    child.GetComponent<Rigidbody2D>().linearVelocity = new Vector2(i * 3f, 5f);
                }
            }
            Destroy(gameObject);
        }

        private void FixedUpdate()
        {
            var player = PlayerController.Current;
            if (player == null || stats.IsStunned) return;
            float dx = player.transform.position.x - transform.position.x;
            float dir = Mathf.Abs(dx) < sightRange ? Mathf.Sign(dx) : 0f;
            rb.linearVelocity = new Vector2(dir * stats.MoveSpeed, rb.linearVelocity.y);
        }
    }
}
