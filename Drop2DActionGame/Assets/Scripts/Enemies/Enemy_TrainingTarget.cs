using UnityEngine;

namespace Drop
{
    // 学習用の訓練相手(プレイヤー役)。歩く・追う・逃げる・ジャンプ・落下蹴りをランダムに混ぜて行う
    [RequireComponent(typeof(Rigidbody2D), typeof(Stats), typeof(Collider2D))]
    public class Enemy_TrainingTarget : MonoBehaviour
    {
        [SerializeField] private float speed = 7f;
        [SerializeField] private float jumpPower = 15f;
        [SerializeField] private float diveSpeed = 18f;
        [SerializeField] private float diveAngle = 35f;

        private Rigidbody2D rb;
        private Collider2D col;
        private Stats stats;
        private Hitbox kick;
        private Transform opponent;
        private float centerX, halfWidth;
        private readonly RaycastHit2D[] hits = new RaycastHit2D[1];
        private float thinkTimer, diveTimer, diveDir;
        private int mode;
        private float walkDir = 1f;
        private bool diving;

        public void Setup(Transform opponentTransform, Hitbox kickHitbox, float arenaCenterX, float arenaHalfWidth)
        {
            opponent = opponentTransform;
            kick = kickHitbox;
            kick.Active = false;
            centerX = arenaCenterX;
            halfWidth = arenaHalfWidth;
        }

        public void ResetState()
        {
            diving = false;
            if (kick != null) kick.Active = false;
            thinkTimer = 0f;
        }

        private void Awake()
        {
            rb = GetComponent<Rigidbody2D>();
            col = GetComponent<Collider2D>();
            stats = GetComponent<Stats>();
        }

        private bool Grounded => col.Cast(Vector2.down, new ContactFilter2D(), hits, 0.05f) > 0;

        private void FixedUpdate()
        {
            if (opponent == null || stats.IsStunned) return;

            float dx = opponent.position.x - transform.position.x;
            bool grounded = Grounded;

            if (diving)
            {
                diveTimer += Time.fixedDeltaTime;
                float a = diveAngle * Mathf.Deg2Rad;
                rb.linearVelocity = new Vector2(diveDir * Mathf.Cos(a), -Mathf.Sin(a)) * diveSpeed;
                if ((grounded && diveTimer > 0.1f) || diveTimer > 0.8f) { diving = false; kick.Active = false; }
                return;
            }

            thinkTimer -= Time.fixedDeltaTime;
            if (thinkTimer <= 0f)
            {
                thinkTimer = Random.Range(0.4f, 2f);
                mode = Random.Range(0, 4);
                walkDir = Random.value < 0.5f ? -1f : 1f;
            }

            float move = mode == 0 ? walkDir : mode == 1 ? Mathf.Sign(dx) : mode == 2 ? -Mathf.Sign(dx) : 0f;
            // 足場の端では中央へ戻る
            float fromCenter = transform.position.x - centerX;
            if (Mathf.Abs(fromCenter) > halfWidth - 2f) move = -Mathf.Sign(fromCenter);

            rb.linearVelocity = new Vector2(move * speed, rb.linearVelocity.y);
            if (grounded && Random.value < 0.02f) rb.linearVelocity = new Vector2(rb.linearVelocity.x, jumpPower);

            // 空中で相手が近く下にいれば落下蹴り
            bool above = opponent.position.y < transform.position.y - 0.5f;
            if (!grounded && above && Mathf.Abs(dx) < 5f && rb.linearVelocity.y < 2f && Random.value < 0.08f)
            {
                diving = true;
                diveTimer = 0f;
                diveDir = Mathf.Sign(dx);
                kick.Active = true;
            }
        }
    }
}
