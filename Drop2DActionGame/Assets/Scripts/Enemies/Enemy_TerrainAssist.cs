using UnityEngine;

namespace Drop
{
    // 地形の補助: 敵に付けるだけで、歩いていて段差や壁に当たったとき、跳び越えられる高さなら自動で跳んで乗り越える
    // 敵本来の動きの後に動く(DefaultExecutionOrder)ので、敵のスクリプトは変えずに、左右へ進もうとしている速度だけを見て補う
    // 乗り越えられない高さの壁は何もしない(そのまま止まる / 引き返すのは敵のスクリプト任せ)
    [DefaultExecutionOrder(100)]
    [RequireComponent(typeof(Rigidbody2D), typeof(Stats), typeof(Collider2D))]
    public class Enemy_TerrainAssist : MonoBehaviour
    {
        // 乗り越える段差の最大の高さ(マス)
        [SerializeField] private float maxStep = 3.2f;
        [SerializeField] private float maxJumpSpeed = 17f;

        private Rigidbody2D rb;
        private Stats stats;
        private Collider2D col;
        private readonly RaycastHit2D[] hits = new RaycastHit2D[4];
        private float cooldown;

        private void Awake()
        {
            rb = GetComponent<Rigidbody2D>();
            stats = GetComponent<Stats>();
            col = GetComponent<Collider2D>();
        }

        private static bool IsTerrain(Collider2D c) => !c.isTrigger && c.GetComponentInParent<Stats>() == null;

        private bool Grounded()
        {
            int n = col.Cast(Vector2.down, new ContactFilter2D(), hits, 0.05f);
            for (int i = 0; i < n; i++) if (IsTerrain(hits[i].collider)) return true;
            return false;
        }

        private bool Blocked(float dir)
        {
            int n = col.Cast(new Vector2(dir, 0f), new ContactFilter2D(), hits, 0.1f);
            for (int i = 0; i < n; i++) if (IsTerrain(hits[i].collider)) return true;
            return false;
        }

        // x の位置にある地面の一番上(足元から 4 マス上から下へ探す)。見つからなければ -inf
        private static float SurfaceTop(float x, float fromY)
        {
            foreach (var hit in Physics2D.RaycastAll(new Vector2(x, fromY + 4f), Vector2.down, 8f))
                if (IsTerrain(hit.collider)) return hit.point.y;
            return float.NegativeInfinity;
        }

        private void FixedUpdate()
        {
            cooldown -= Time.fixedDeltaTime;
            if (cooldown > 0f || stats.IsStunned) return;
            float vx = rb.linearVelocity.x;
            if (Mathf.Abs(vx) < 0.5f) return;
            float dir = Mathf.Sign(vx);
            if (!Grounded() || !Blocked(dir)) return;

            var b = col.bounds;
            float top = SurfaceTop(b.center.x + dir * (b.extents.x + 0.4f), b.min.y);
            float step = top - b.min.y;
            if (step < 0.2f || step > maxStep) return;

            // 乗り越える先の頭の高さに、天井がない
            var from = new Vector2(b.center.x, top + b.size.y + 0.1f);
            foreach (var hit in Physics2D.RaycastAll(from, new Vector2(dir, 0f), b.extents.x + 1f))
                if (IsTerrain(hit.collider)) return;

            float g = Mathf.Abs(Physics2D.gravity.y) * rb.gravityScale;
            float vy = Mathf.Min(Mathf.Sqrt(2f * g * (step + 0.5f)), maxJumpSpeed);
            rb.linearVelocity = new Vector2(vx, vy);
            cooldown = 0.5f;
        }
    }
}
