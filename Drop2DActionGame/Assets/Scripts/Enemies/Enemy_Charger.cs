using UnityEngine;

namespace Drop
{
    // 突進型: ゆっくり近づき、溜め(赤く光る)のあとに直線で猛ダッシュ。壁や崖の手前で止まり、息切れして無防備になる
    // 溜め中に左右へ避ければ空振りする。息切れ中が攻撃のチャンス
    [RequireComponent(typeof(Rigidbody2D), typeof(Stats), typeof(Collider2D))]
    public class Enemy_Charger : MonoBehaviour
    {
        [SerializeField] private float chargeSpeed = 14f;
        [SerializeField] private float windup = 0.8f;
        [SerializeField] private float tired = 1.2f;
        [SerializeField] private float triggerRange = 7f;

        private enum State { Walk, Windup, Charge, Tired }

        private Rigidbody2D rb;
        private Stats stats;
        private Collider2D col;
        private SpriteRenderer sr;
        private Color baseColor;
        private State state;
        private float timer, dir;

        private void Awake()
        {
            rb = GetComponent<Rigidbody2D>();
            stats = GetComponent<Stats>();
            col = GetComponent<Collider2D>();
            sr = GetComponentInChildren<SpriteRenderer>();
            baseColor = sr.color;
            stats.OnDied += () => Destroy(gameObject);
        }

        // 進行方向の足元に地面があるか
        private bool GroundAhead()
        {
            var b = col.bounds;
            return Enemy_Hazard.FindGround(new Vector2(b.center.x + dir * (b.extents.x + 0.5f), b.min.y + 0.1f), out float y) && y > b.min.y - 0.6f;
        }

        private void SetState(State s, float time, Color color)
        {
            state = s;
            timer = time;
            sr.color = color;
        }

        private void FixedUpdate()
        {
            var player = PlayerController.Current;
            if (player == null || stats.IsStunned) return;
            timer -= Time.fixedDeltaTime;
            float dx = player.transform.position.x - transform.position.x;
            float vy = rb.linearVelocity.y;

            switch (state)
            {
                case State.Walk:
                    dir = Mathf.Sign(dx);
                    rb.linearVelocity = new Vector2(dir * stats.MoveSpeed * (GroundAhead() ? 1f : 0f), vy);
                    if (Mathf.Abs(dx) < triggerRange) SetState(State.Windup, windup, new Color(1f, 0.1f, 0.1f));
                    break;
                case State.Windup:
                    rb.linearVelocity = new Vector2(0f, vy);
                    dir = Mathf.Sign(dx); // 溜めの最後まで向きを追う
                    if (timer <= 0f) SetState(State.Charge, 1.2f, new Color(1f, 0.6f, 0.2f));
                    break;
                case State.Charge:
                    rb.linearVelocity = new Vector2(dir * chargeSpeed, vy);
                    bool hitWall = timer < 1.0f && Mathf.Abs(rb.linearVelocity.x) < 1f;
                    if (timer <= 0f || hitWall || !GroundAhead()) SetState(State.Tired, tired, Color.gray);
                    break;
                default:
                    rb.linearVelocity = new Vector2(0f, vy);
                    if (timer <= 0f) SetState(State.Walk, 0f, baseColor);
                    break;
            }
        }
    }
}
