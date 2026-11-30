using UnityEngine;

namespace Drop
{
    // 射撃型: 距離を保ち、近づかれるとジャンプで離脱。弾はプレイヤーの移動を先読みして撃つ
    // 攻撃パターン(ランダム): 単発 / 3連射
    [RequireComponent(typeof(Rigidbody2D), typeof(Stats), typeof(Collider2D))]
    public class Enemy_Shooter : MonoBehaviour
    {
        // 見える距離(壁にさえぎられると見えない。見失っても少しのあいだは覚えている)
        [SerializeField] private float sightRange = 16f;
        private float lostTimer;
        [SerializeField] private float bulletSpeed = 9f;
        [SerializeField] private Vector2 cooldown = new Vector2(1.2f, 2.5f);
        [SerializeField] private Vector2 preferredRange = new Vector2(5f, 9f);

        private Rigidbody2D rb;
        private Stats stats;
        private Collider2D col;
        private Rigidbody2D playerRb;
        private readonly RaycastHit2D[] hits = new RaycastHit2D[1];
        private float shootTimer, escapeTimer, burstTimer, strafe;
        private int burstLeft;
        private bool charging;

        private void Awake()
        {
            rb = GetComponent<Rigidbody2D>();
            stats = GetComponent<Stats>();
            col = GetComponent<Collider2D>();
            stats.OnDied += () => Destroy(gameObject);
            shootTimer = Random.Range(cooldown.x, cooldown.y);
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

            // 距離調整。適正距離ではランダムに左右へ揺れる
            if (Random.value < 0.02f) strafe = Random.Range(-1, 2);
            float move = dist < preferredRange.x ? -dir : dist > preferredRange.y ? dir : strafe;
            rb.linearVelocity = new Vector2(move * stats.MoveSpeed, rb.linearVelocity.y);

            escapeTimer -= Time.fixedDeltaTime;
            if (dist < 2.5f && Grounded && escapeTimer <= 0f)
            {
                escapeTimer = 2f;
                rb.linearVelocity = new Vector2(-dir * stats.MoveSpeed * 2f, stats.JumpPower);
            }

            burstTimer -= Time.fixedDeltaTime;
            if (burstLeft > 0 && burstTimer <= 0f)
            {
                Fire(Aim(player), 0f);
                burstLeft--;
                burstTimer = 0.12f;
                return;
            }

            shootTimer -= Time.fixedDeltaTime;
            // 撃つ直前に、集まる光を出す
            if (shootTimer < 0.4f && shootTimer > 0f && !charging && burstLeft == 0)
            {
                charging = true;
                Enemy_Fx.Attach(transform, Vector3.zero, Enemy_Fx.Shape.Ring, new Color(1f, 0.6f, 0.15f, 0.9f), 2f, 0.4f, -0.7f, false);
            }
            if (shootTimer > 0f || burstLeft > 0) return;
            charging = false;
            shootTimer = Random.Range(cooldown.x, cooldown.y);
            if (Random.value < 0.5f) Fire(Aim(player), 0f);
            else { burstLeft = 3; burstTimer = 0f; }
        }

        // 到達時間ぶん先の位置を狙う
        private Vector2 Aim(PlayerController player)
        {
            Vector2 target = player.transform.position;
            float t = Vector2.Distance(target, transform.position) / bulletSpeed;
            target += playerRb.linearVelocity * t;
            return (target - (Vector2)transform.position).normalized;
        }

        private void Fire(Vector2 dir, float angle)
        {
            dir = Quaternion.Euler(0f, 0f, angle) * dir;
            Enemy_Hazard.Spawn(transform.position, new Vector2(0.45f, 0.45f), new Color(0.75f, 0.45f, 1f),
                stats.Attack, dir * bulletSpeed, 4f, 0f, true, Enemy_Fx.Shape.Orb);
            Enemy_Fx.Pop(transform.position, Enemy_Fx.Shape.Circle, new Color(1f, 0.85f, 0.4f, 0.9f), 0.6f, 0.12f, 1.2f);
        }
    }
}
