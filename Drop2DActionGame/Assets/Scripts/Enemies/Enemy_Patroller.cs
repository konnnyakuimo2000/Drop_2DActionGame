using UnityEngine;

namespace Drop
{
    // 巡回する敵: 進行方向の足場が途切れる(穴)か壁に当たると反対向きに歩く
    [RequireComponent(typeof(Rigidbody2D), typeof(Stats), typeof(Collider2D))]
    public class Enemy_Patroller : MonoBehaviour
    {
        private Rigidbody2D rb;
        private Stats stats;
        private Collider2D col;
        private readonly RaycastHit2D[] hits = new RaycastHit2D[4];
        private float dir = -1f;
        private float turnCooldown;

        private void Awake()
        {
            rb = GetComponent<Rigidbody2D>();
            stats = GetComponent<Stats>();
            col = GetComponent<Collider2D>();
            stats.OnDied += () => Destroy(gameObject);
        }

        private void FixedUpdate()
        {
            if (stats.IsStunned) return;

            turnCooldown -= Time.fixedDeltaTime;
            if (turnCooldown <= 0f && (HitWall() || HitLedge()))
            {
                dir = -dir;
                turnCooldown = 0.3f;
            }
            rb.linearVelocity = new Vector2(dir * stats.MoveSpeed, rb.linearVelocity.y);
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
