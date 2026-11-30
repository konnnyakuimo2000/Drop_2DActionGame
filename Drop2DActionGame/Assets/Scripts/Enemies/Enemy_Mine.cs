using UnityEngine;

namespace Drop
{
    // 地雷型: うろうろ歩きながら足元に地雷を置いていく。地雷は予告(薄い表示)のあと一瞬だけ爆発する
    // プレイヤーは爆発範囲と置かれた位置を読んで立ち回る
    [RequireComponent(typeof(Rigidbody2D), typeof(Stats), typeof(Collider2D))]
    public class Enemy_Mine : MonoBehaviour
    {
        // 見える距離(壁にさえぎられると見えない。見失っても少しのあいだは覚えている)
        [SerializeField] private float sightRange = 14f;
        private float lostTimer;
        [SerializeField] private float layInterval = 1.4f;
        [SerializeField] private float fuse = 1.5f;
        [SerializeField] private float blastSize = 3f;

        private Rigidbody2D rb;
        private Stats stats;
        private Collider2D col;
        private float layTimer, turnTimer, dir = 1f;

        private void Awake()
        {
            rb = GetComponent<Rigidbody2D>();
            stats = GetComponent<Stats>();
            col = GetComponent<Collider2D>();
            stats.OnDied += () => Destroy(gameObject);
            layTimer = layInterval;
        }

        private void FixedUpdate()
        {
            var player = PlayerController.Current;
            if (player == null || stats.IsStunned) return;
            if (!Enemy_Hazard.Sees(transform.position, player.transform.position, sightRange, true, 1.5f, ref lostTimer))
            {
                rb.linearVelocity = new Vector2(0f, rb.linearVelocity.y);
                return;
            }

            // 基本はプレイヤーの周りを行ったり来たり。ときどき向きを変える
            turnTimer -= Time.fixedDeltaTime;
            if (turnTimer <= 0f)
            {
                turnTimer = Random.Range(0.8f, 2f);
                dir = Random.value < 0.6f ? Mathf.Sign(player.transform.position.x - transform.position.x) : -dir;
            }
            var b = col.bounds;
            bool ground = Enemy_Hazard.FindGround(new Vector2(b.center.x + dir * (b.extents.x + 0.4f), b.min.y + 0.1f), out float y) && y > b.min.y - 0.6f;
            if (!ground) dir = -dir;
            rb.linearVelocity = new Vector2(dir * stats.MoveSpeed, rb.linearVelocity.y);

            layTimer -= Time.fixedDeltaTime;
            if (layTimer > 0f) return;
            layTimer = layInterval;
            Enemy_Hazard.Spawn(new Vector2(b.center.x, b.min.y + blastSize / 2f), new Vector2(blastSize, blastSize),
                new Color(1f, 0.4f, 0f), stats.Attack, Vector2.zero, 0.3f, fuse);
        }
    }
}
