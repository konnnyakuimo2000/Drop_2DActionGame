using UnityEngine;

namespace Drop
{
    // 予測しにくい敵: 行動を重み付きランダムで選び、プレイヤーの癖(ジャンプ頻度・移動方向)と命中実績で重みを調整する
    [RequireComponent(typeof(Rigidbody2D), typeof(Stats), typeof(Collider2D))]
    public class Enemy_Adaptive : MonoBehaviour
    {
        private enum Act { Chase, Feint, Hop, Wait, Dash }

        private Rigidbody2D rb;
        private Stats stats;
        private Collider2D col;
        private Rigidbody2D playerRb;
        private readonly RaycastHit2D[] hits = new RaycastHit2D[1];
        // 命中した行動ほど選ばれやすくなる学習重み
        private readonly float[] learned = { 1f, 1f, 1f, 1f, 1f };
        private Act act;
        private float actTime, actDuration;
        private bool hopped;
        private float jumpCount;
        private bool playerWasRising;

        private void Awake()
        {
            rb = GetComponent<Rigidbody2D>();
            stats = GetComponent<Stats>();
            col = GetComponent<Collider2D>();
            stats.OnDied += () => Destroy(gameObject);
            var hitbox = GetComponentInChildren<Hitbox>();
            if (hitbox != null) hitbox.OnHit += _ => learned[(int)act] = Mathf.Min(learned[(int)act] + 0.5f, 4f);
        }

        private bool Grounded => col.Cast(Vector2.down, new ContactFilter2D(), hits, 0.05f) > 0;

        private void FixedUpdate()
        {
            var player = PlayerController.Current;
            if (player == null || stats.IsStunned) return;
            if (playerRb == null) playerRb = player.GetComponent<Rigidbody2D>();

            // ジャンプ回数は約5秒で薄れていく
            jumpCount *= Mathf.Exp(-Time.fixedDeltaTime / 5f);
            bool rising = playerRb.linearVelocity.y > 3f;
            if (rising && !playerWasRising) jumpCount += 1f;
            playerWasRising = rising;

            actTime += Time.fixedDeltaTime;
            if (actTime >= actDuration) Choose();

            // 少し先読みして狙う
            float aim = player.transform.position.x + playerRb.linearVelocity.x * 0.3f;
            float dir = Mathf.Sign(aim - transform.position.x);
            float speed = stats.MoveSpeed;
            float vx = 0f;
            switch (act)
            {
                case Act.Chase: vx = dir * speed; break;
                case Act.Feint: vx = (actTime < actDuration * 0.5f ? -0.8f : 1.2f) * dir * speed; break;
                case Act.Hop:
                    vx = dir * speed * 1.3f;
                    if (!hopped && Grounded) { hopped = true; rb.linearVelocity = new Vector2(rb.linearVelocity.x, stats.JumpPower); }
                    break;
                case Act.Dash: vx = dir * speed * 2.2f; break;
            }
            rb.linearVelocity = new Vector2(vx, rb.linearVelocity.y);
        }

        private void Choose()
        {
            float dist = Mathf.Abs(PlayerController.Current.transform.position.x - transform.position.x);
            float jumpRate = jumpCount / 5f;
            float[] score =
            {
                dist > 3f ? 2f : 1f,
                dist < 3f ? 1f : 0.2f,
                dist < 4f ? 1f / (1f + jumpRate) : 0.3f,
                0.5f + jumpRate * 2f,
                dist > 2f && dist < 6f ? 1.5f : 0.2f,
            };
            float total = 0f;
            for (int i = 0; i < score.Length; i++) { score[i] *= learned[i]; total += score[i]; }

            float pick = Random.value * total;
            int chosen = 0;
            for (; chosen < score.Length - 1; chosen++)
            {
                pick -= score[chosen];
                if (pick <= 0f) break;
            }
            act = (Act)chosen;
            actTime = 0f;
            actDuration = Random.Range(0.35f, 0.9f);
            hopped = false;

            // 学習重みは徐々に 1 へ戻す
            for (int i = 0; i < learned.Length; i++) learned[i] = Mathf.Lerp(learned[i], 1f, 0.05f);
        }
    }
}
