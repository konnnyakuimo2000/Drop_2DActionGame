using UnityEngine;

namespace Drop
{
    // チーター敵: できる操作は左右移動とジャンプだけだが、反応遅れなしでプレイヤーの未来位置を読み、
    // 毎回 1 秒先まで入力列を多数シミュレーションして最良のものを選ぶ(モデル予測制御)
    // 狙い: 接触して攻撃 / 上から落下蹴りを受ける位置を避ける / 足場の外に落ちない
    [RequireComponent(typeof(Rigidbody2D), typeof(Stats), typeof(Collider2D))]
    public class Enemy_Cheater : MonoBehaviour
    {
        [SerializeField] private int candidates = 200;
        [SerializeField] private float thinkInterval = 0.04f;
        // この距離に入ると追い始め、sightRange × 1.4 より離れると見失う
        [SerializeField] private float sightRange = 20f;

        private const int Segments = 5;
        private const int StepsPerSegment = 5;
        private const float Dt = 0.05f;

        protected Rigidbody2D rb;
        protected Stats stats;
        protected Collider2D col;
        protected Rigidbody2D playerRb;
        protected Collider2D playerCol;
        private readonly RaycastHit2D[] hits = new RaycastHit2D[1];
        // 入力コード: 0..5 = (移動 -1/0/1) × (ジャンプ なし/あり)
        private int[] best = new int[Segments];
        private readonly int[] trial = new int[Segments];
        private float thinkTimer, jumpCooldown;
        protected bool Aware { get; private set; }

        protected virtual void Awake()
        {
            rb = GetComponent<Rigidbody2D>();
            stats = GetComponent<Stats>();
            col = GetComponent<Collider2D>();
            stats.OnDied += () => Destroy(gameObject);
        }

        // 継承先で差し替える予測: シミュレーション中のプレイヤーの横速度 / 最初にジャンプするか
        protected virtual float PredictPlayerVx(float currentVx, Vector2 player, Vector2 enemy) => currentVx;
        protected virtual bool PredictPlayerJump(Vector2 player, Vector2 enemy) => false;
        // 空中のプレイヤーの斜め下(落下蹴りの範囲)を避ける強さの倍率。蹴りやすい相手なら大きくする
        protected virtual float DiveRisk => 1f;
        protected const float PlayerJumpSpeed = 15f;

        private bool Grounded => col.Cast(Vector2.down, new ContactFilter2D(), hits, 0.05f) > 0;

        private void FixedUpdate()
        {
            var player = PlayerController.Current;
            if (player == null || stats.IsStunned) return;
            if (playerRb == null)
            {
                playerRb = player.GetComponent<Rigidbody2D>();
                playerCol = player.GetComponent<Collider2D>();
            }

            float away = Vector2.Distance(player.transform.position, transform.position);
            Aware = away < sightRange || (Aware && away < sightRange * 1.4f);
            if (!Aware)
            {
                rb.linearVelocity = new Vector2(0f, rb.linearVelocity.y);
                return;
            }

            thinkTimer -= Time.fixedDeltaTime;
            if (thinkTimer <= 0f)
            {
                thinkTimer = thinkInterval;
                Plan();
            }

            // 落下蹴りが当たりそうなときは、先読みより回避を優先する
            if (Enemy_Hazard.DiveThreat(col.bounds.center, playerCol.bounds.center, playerRb.linearVelocity, out float escape))
            {
                rb.linearVelocity = new Vector2(escape * stats.MoveSpeed, rb.linearVelocity.y);
                return;
            }

            int code = best[0];
            rb.linearVelocity = new Vector2((code / 2 - 1) * stats.MoveSpeed, rb.linearVelocity.y);
            // 続けてジャンプしない(跳び続けて宙に浮いて見えるのを防ぐ)
            jumpCooldown -= Time.fixedDeltaTime;
            if (code % 2 == 1 && Grounded && jumpCooldown <= 0f)
            {
                rb.linearVelocity = new Vector2(rb.linearVelocity.x, stats.JumpPower);
                jumpCooldown = 0.8f;
            }
        }

        private void Plan()
        {
            // 前回の最良案を 1 区間ずらして初期案にする
            for (int i = 0; i < Segments - 1; i++) best[i] = best[i + 1];
            best[Segments - 1] = Random.Range(0, 6);
            float bestCost = Cost(best);

            for (int n = 0; n < candidates; n++)
            {
                if (n % 2 == 0)
                {
                    // 半分は現在の最良案を少し変えたもの(局所的に改善)
                    System.Array.Copy(best, trial, Segments);
                    for (int k = Random.Range(1, 3); k > 0; k--) trial[Random.Range(0, Segments)] = Random.Range(0, 6);
                }
                else for (int i = 0; i < Segments; i++) trial[i] = Random.Range(0, 6);
                float c = Cost(trial);
                if (c < bestCost) { bestCost = c; System.Array.Copy(trial, best, Segments); }
            }
        }

        private float Cost(int[] seq)
        {
            float g = Physics2D.gravity.y * rb.gravityScale;
            float pg = Physics2D.gravity.y * playerRb.gravityScale;
            Vector2 e = col.bounds.center, p = playerCol.bounds.center;
            float vy = rb.linearVelocity.y, pvx = playerRb.linearVelocity.x, pvy = playerRb.linearVelocity.y;
            bool grounded = Grounded;
            if (pvy < 1f && PredictPlayerJump(p, e)) pvy = PlayerJumpSpeed;

            float eStand = Enemy_Hazard.FindGround(e, out float eg) ? eg + col.bounds.extents.y : float.NegativeInfinity;
            float pStand = Enemy_Hazard.FindGround(p, out float pgY) ? pgY + playerCol.bounds.extents.y : float.NegativeInfinity;

            float cost = 0f;
            for (int step = 0; step < Segments * StepsPerSegment; step++)
            {
                int code = seq[step / StepsPerSegment];
                if (step % StepsPerSegment == 0 && code % 2 == 1 && grounded) { vy = stats.JumpPower; grounded = false; cost += 1.5f; } // 跳ぶと少し不利にして、意味のない跳躍を減らす

                e.x += (code / 2 - 1) * stats.MoveSpeed * Dt;
                vy += g * Dt;
                e.y += vy * Dt;
                grounded = false;
                if (e.y <= eStand) { e.y = eStand; vy = 0f; grounded = true; }

                pvx = PredictPlayerVx(pvx, p, e);
                p.x += pvx * Dt;
                pvy += pg * Dt;
                p.y += pvy * Dt;
                if (p.y <= pStand) { p.y = pStand; pvy = 0f; }

                float dist = Vector2.Distance(e, p);
                // プレイヤーが空中(落下蹴りを撃てる)かどうか。空中なら距離を取り、地上・着地直後なら詰めて当てる
                bool air = p.y > pStand + 0.5f;
                bool kickRisk = p.y > e.y + 0.4f && Mathf.Abs(p.x - e.x) < 1.2f && pvy < -3f;
                if (kickRisk) cost += 20f;
                else if (air)
                {
                    // 落下蹴りの届く範囲(斜め下 35 度)に入らず、5 くらい離れて待つ
                    if (p.y > e.y + 0.5f && Mathf.Abs(p.x - e.x) < 1.43f * (p.y - e.y) + 1.8f) cost += 12f * DiveRisk;
                    cost += Mathf.Abs(dist - 5f) * 0.15f;
                }
                else
                {
                    if (dist < 0.9f) cost -= 8f;
                    cost += dist * 0.2f;
                }
            }

            // 足場の外に出る案は捨てる
            if (!Enemy_Hazard.FindGround(e, out _)) cost += 200f;
            return cost;
        }
    }
}
