using UnityEngine;

namespace Drop
{
    // 煽り敵: プレイヤーの近くで挑発行動をランダムに繰り返す
    // 挑発: 左右にシャカシャカ / その場でぴょんぴょん / 近づいて逃げる(おいでおいで) / 頭上を飛び越える
    // 回避: 落下蹴りは横に避け、突進してきたら飛び越える(追うだけでは当てにくい)
    [RequireComponent(typeof(Rigidbody2D), typeof(Stats), typeof(Collider2D))]
    public class Enemy_Taunter : MonoBehaviour
    {
        // 見える距離(壁にさえぎられると見えない。見失っても少しのあいだは覚えている)
        [SerializeField] private float sightRange = 14f;
        private float lostTimer;

        private enum Taunt { Shuffle, Bounce, Beckon, Leapfrog }

        private Rigidbody2D rb;
        private Stats stats;
        private Collider2D col;
        private Rigidbody2D playerRb;
        private readonly RaycastHit2D[] hits = new RaycastHit2D[1];
        private Taunt taunt;
        private float tauntTime, tauntDuration, dodgeCooldown;

        private void Awake()
        {
            rb = GetComponent<Rigidbody2D>();
            stats = GetComponent<Stats>();
            col = GetComponent<Collider2D>();
            stats.OnDied += () => Destroy(gameObject);
        }

        private bool Grounded => col.Cast(Vector2.down, new ContactFilter2D(), hits, 0.05f) > 0;

        private void FixedUpdate()
        {
            var player = PlayerController.Current;
            if (player == null || stats.IsStunned) return;
            if (!Enemy_Hazard.Sees(transform.position, player.transform.position, sightRange, true, 1.5f, ref lostTimer))
            {
                rb.linearVelocity = new Vector2(0f, rb.linearVelocity.y);
                return;
            }
            if (playerRb == null) playerRb = player.GetComponent<Rigidbody2D>();

            float dx = player.transform.position.x - transform.position.x;
            float dir = Mathf.Sign(dx);
            float dist = Mathf.Abs(dx);
            float speed = stats.MoveSpeed;
            var pv = playerRb.linearVelocity;
            dodgeCooldown -= Time.fixedDeltaTime;

            // 回避は挑発より優先
            if (dodgeCooldown <= 0f && dist < 2.5f)
            {
                if (pv.y < -5f)
                {
                    dodgeCooldown = 0.6f;
                    rb.linearVelocity = new Vector2(-dir * speed * 2.5f, rb.linearVelocity.y);
                    return;
                }
                if (Mathf.Abs(pv.x) > 4f && Mathf.Sign(pv.x) == -dir && Grounded)
                {
                    dodgeCooldown = 0.8f;
                    rb.linearVelocity = new Vector2(dir * speed * 1.5f, stats.JumpPower);
                    return;
                }
            }
            if (dodgeCooldown > 0.4f) return;

            tauntTime += Time.fixedDeltaTime;
            if (tauntTime >= tauntDuration)
            {
                taunt = (Taunt)Random.Range(0, 4);
                tauntTime = 0f;
                tauntDuration = Random.Range(1f, 2.2f);
            }

            float vx = 0f;
            switch (taunt)
            {
                case Taunt.Shuffle:
                    vx = (Mathf.FloorToInt(tauntTime / 0.12f) % 2 == 0 ? 1f : -1f) * speed * 0.6f;
                    break;
                case Taunt.Bounce:
                    if (Grounded) rb.linearVelocity = new Vector2(rb.linearVelocity.x, stats.JumpPower * 0.55f);
                    break;
                case Taunt.Beckon:
                    vx = (dist > 4f ? dir : dist < 3f ? -dir : 0f) * speed;
                    break;
                case Taunt.Leapfrog:
                    vx = dir * speed * 1.2f;
                    if (dist < 2.5f && Grounded) rb.linearVelocity = new Vector2(rb.linearVelocity.x, stats.JumpPower);
                    break;
            }
            rb.linearVelocity = new Vector2(vx, rb.linearVelocity.y);
        }
    }
}
