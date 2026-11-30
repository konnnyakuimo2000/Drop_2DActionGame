using UnityEngine;

namespace Drop
{
    // 分裂型: 大きな体で、倒すと一回り小さい 2 体に分裂する(最大 2 回)
    // 攻撃力は大きいスライムを基準にして、分裂するたびに childAttackScale 倍に減っていく
    // 分裂した小さいスライムは当たりにくいので、体力 childHP(既定 1)にして、一撃で倒せる。時間による強化は、大きいスライムだけが受ける
    // 分裂後も大きめで、低く跳ねて散らばるだけなので、落下蹴りで踏みやすい
    [RequireComponent(typeof(Rigidbody2D), typeof(Stats), typeof(Collider2D))]
    public class Enemy_Splitter : MonoBehaviour
    {
        [SerializeField] private int generation;
        // この距離に入ると追い始める
        [SerializeField] private float sightRange = 16f;
        // 分裂するたびに、攻撃力に掛ける倍率(1 回目は大きいスライムの攻撃力 × この値、2 回目はさらにその × この値)
        [SerializeField, Min(0f)] private float childAttackScale = 0.7f;
        // 分裂した小さいスライムの体力
        [SerializeField, Min(0.1f)] private float childHP = 1f;
        // 分裂するたびに、体を小さくする倍率
        [SerializeField, Min(0.1f)] private float childSize = 0.8f;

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
                    child.transform.localScale = transform.localScale * childSize;
                    child.GetComponent<Enemy_Splitter>().generation = generation + 1;
                    var cs = child.GetComponent<Stats>();
                    // 体力は一撃で倒せる値に、攻撃力は親の(時間で強化された)攻撃力を基準に、減衰させる
                    cs.AddModifier(StatType.MaxHP, ModifierKind.Add, childHP - cs.MaxHP);
                    cs.AddModifier(StatType.Attack, ModifierKind.Add, stats.Attack * childAttackScale - cs.Attack);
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
