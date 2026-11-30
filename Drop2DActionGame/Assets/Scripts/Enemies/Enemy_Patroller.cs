using UnityEngine;

namespace Drop
{
    // 巡回する敵: 進行方向の足場が途切れる(穴)か高い壁に当たると反対向きに歩く。低い段差は跳び越える
    [RequireComponent(typeof(Rigidbody2D), typeof(Stats), typeof(Collider2D))]
    public class Enemy_Patroller : MonoBehaviour
    {
        private Rigidbody2D rb;
        private Stats stats;
        private Collider2D col;
        private readonly RaycastHit2D[] hits = new RaycastHit2D[4];
        private float dir = -1f;
        private float turnCooldown, jumpCooldown;

        private void Awake()
        {
            rb = GetComponent<Rigidbody2D>();
            stats = GetComponent<Stats>();
            col = GetComponent<Collider2D>();
            stats.OnDied += () => Destroy(gameObject);
            // 2 マスの段差を跳び越えられる高さにする
            stats.AddModifier(StatType.JumpPower, ModifierKind.Add, 4f);
        }

        private void FixedUpdate()
        {
            if (stats.IsStunned) return;

            turnCooldown -= Time.fixedDeltaTime;
            jumpCooldown -= Time.fixedDeltaTime;
            float vy = rb.linearVelocity.y;
            if (turnCooldown <= 0f && HitWall())
            {
                // 壁の上が空いていれば跳び越える。空いていなければ引き返す
                if (OpenAbove() && Grounded() && jumpCooldown <= 0f)
                {
                    vy = stats.JumpPower;
                    jumpCooldown = 0.6f;
                }
                else
                {
                    dir = -dir;
                    turnCooldown = 0.3f;
                }
            }
            else if (turnCooldown <= 0f && HitLedge())
            {
                dir = -dir;
                turnCooldown = 0.3f;
            }
            rb.linearVelocity = new Vector2(dir * stats.MoveSpeed, vy);
        }

        private bool Grounded() => col.Cast(Vector2.down, new ContactFilter2D(), hits, 0.05f) > 0;

        // 進行方向の、頭より上(2.5 マスの高さ)に遮るものがない
        private bool OpenAbove()
        {
            var b = col.bounds;
            var from = new Vector2(b.center.x, b.min.y + 2.5f);
            foreach (var hit in Physics2D.RaycastAll(from, new Vector2(dir, 0f), b.extents.x + 1f))
                if (!hit.collider.isTrigger && hit.collider.GetComponentInParent<Stats>() == null) return false;
            return true;
        }

        // 進行方向に Stats を持たない障害物がある
        private bool HitWall()
        {
            int n = col.Cast(new Vector2(dir, 0f), new ContactFilter2D(), hits, 0.1f);
            for (int i = 0; i < n; i++)
                if (hits[i].collider.GetComponentInParent<Stats>() == null) return true;
            return false;
        }

        // 進行方向の足元が少し先で途切れている
        private bool HitLedge()
        {
            var b = col.bounds;
            var from = new Vector2(b.center.x + dir * (b.extents.x + 0.1f), b.min.y + 0.1f);
            return !Enemy_Hazard.FindGround(from, out float y) || y < b.min.y - 0.5f;
        }
    }
}
