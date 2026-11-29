using UnityEngine;

namespace Drop
{
    // とげ型: 中距離を保ち、地面からとげを出す。出る前に半透明の予告が見える
    // 攻撃パターン(ランダム): プレイヤーの移動先に1本 / 自分からプレイヤーへ波状に連続 / 足元を囲む3本
    [RequireComponent(typeof(Rigidbody2D), typeof(Stats))]
    public class Enemy_Spiker : MonoBehaviour
    {
        [SerializeField] private Vector2 cooldown = new Vector2(1.5f, 3f);
        [SerializeField] private Vector2 spikeSize = new Vector2(0.8f, 1.6f);

        private Rigidbody2D rb;
        private Stats stats;
        private float timer, strafe;

        private void Awake()
        {
            rb = GetComponent<Rigidbody2D>();
            stats = GetComponent<Stats>();
            stats.OnDied += () => Destroy(gameObject);
            timer = Random.Range(cooldown.x, cooldown.y);
        }

        private void FixedUpdate()
        {
            var player = PlayerController.Current;
            if (player == null || stats.IsStunned) return;

            float dx = player.transform.position.x - transform.position.x;
            float dir = Mathf.Sign(dx);
            if (Random.value < 0.02f) strafe = Random.Range(-1, 2);
            float move = Mathf.Abs(dx) < 4f ? -dir : Mathf.Abs(dx) > 8f ? dir : strafe * 0.5f;
            rb.linearVelocity = new Vector2(move * stats.MoveSpeed, rb.linearVelocity.y);

            timer -= Time.fixedDeltaTime;
            if (timer > 0f) return;
            timer = Random.Range(cooldown.x, cooldown.y);

            var playerRb = player.GetComponent<Rigidbody2D>();
            Vector2 p = player.transform.position;
            switch (Random.Range(0, 3))
            {
                case 0: Spike(p.x + playerRb.linearVelocity.x * 0.6f, p.y, 0.7f); break;
                case 1:
                    for (int i = 1; i <= 6; i++) Spike(transform.position.x + dir * i * 1.3f, transform.position.y, 0.5f + i * 0.12f);
                    break;
                default:
                    Spike(p.x - 1.5f, p.y, 0.7f); Spike(p.x, p.y, 0.7f); Spike(p.x + 1.5f, p.y, 0.7f);
                    break;
            }
        }

        // x の地面から生える。from は地面を探し始める高さ
        private void Spike(float x, float fromY, float telegraph)
        {
            if (!Enemy_Hazard.FindGround(new Vector2(x, fromY + 1f), out float groundY)) return;
            Enemy_Hazard.Spawn(new Vector2(x, groundY + spikeSize.y * 0.5f), spikeSize, new Color(0.8f, 0.2f, 0.9f),
                stats.Attack, Vector2.zero, 0.45f, telegraph);
        }
    }
}
