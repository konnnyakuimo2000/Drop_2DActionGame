using UnityEngine;

namespace Drop
{
    // とげ型: 中距離を保ち、地面からとげを出す。出る前に半透明の予告が見える
    // 見える範囲(sightRange)で、壁にさえぎられていないプレイヤーにだけ反応する。見失っても少しのあいだは覚えている
    // 攻撃パターン(ランダム): プレイヤーの移動先に1本 / 自分からプレイヤーへ波状に連続 / 足元を囲む3本
    [RequireComponent(typeof(Rigidbody2D), typeof(Stats))]
    public class Enemy_Spiker : MonoBehaviour
    {
        [SerializeField] private Vector2 cooldown = new Vector2(1.5f, 3f);
        [SerializeField] private Vector2 spikeSize = new Vector2(0.8f, 1.6f);
        // 見える距離と、見失ってから探し続ける時間
        [SerializeField] private float sightRange = 14f;
        [SerializeField] private float memoryTime = 1.5f;

        private Rigidbody2D rb;
        private Stats stats;
        private float timer, strafe, lostTimer;
        private bool warned;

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
            // 見えないあいだは、その場で待つ
            if (!Sees(player))
            {
                rb.linearVelocity = new Vector2(0f, rb.linearVelocity.y);
                return;
            }

            float dx = player.transform.position.x - transform.position.x;
            float dir = Mathf.Sign(dx);
            if (Random.value < 0.02f) strafe = Random.Range(-1, 2);
            float move = Mathf.Abs(dx) < 4f ? -dir : Mathf.Abs(dx) > 8f ? dir : strafe * 0.5f;
            rb.linearVelocity = new Vector2(move * stats.MoveSpeed, rb.linearVelocity.y);

            timer -= Time.fixedDeltaTime;
            // 撃つ直前に、頭の上に「!」を出す
            if (timer < 0.5f && !warned)
            {
                warned = true;
                Enemy_Fx.Exclaim(transform, new Color(0.85f, 0.3f, 1f), 0.5f);
            }
            if (timer > 0f) return;
            timer = Random.Range(cooldown.x, cooldown.y);
            warned = false;

            var playerRb = player.GetComponent<Rigidbody2D>();
            Vector2 p = player.transform.position;
            switch (Random.Range(0, 3))
            {
                case 0: Spike(p.x + playerRb.linearVelocity.x * 0.6f, p.y, 0.7f); break;
                case 1:
                    {
                        // 波: 自分に近い方から順に、予告も順番に点灯する(光が進む向きが、攻撃の進む向き)
                        for (int i = 1; i <= 6; i++)
                            Spike(transform.position.x + dir * i * 1.3f, transform.position.y, 0.5f + i * 0.12f, (i - 1) * 0.12f);
                    }
                    break;
                default:
                    Spike(p.x - 1.5f, p.y, 0.7f); Spike(p.x, p.y, 0.7f); Spike(p.x + 1.5f, p.y, 0.7f);
                    break;
            }
        }

        // 近くて、間に壁がない。見失っても memoryTime のあいだは見えていることにする
        private bool Sees(PlayerController player)
        {
            Vector2 from = transform.position, to = player.transform.position;
            bool visible = Vector2.Distance(from, to) < sightRange;
            if (visible)
                foreach (var hit in Physics2D.LinecastAll(from, to))
                    if (!hit.collider.isTrigger && hit.collider.GetComponentInParent<Stats>() == null) { visible = false; break; }
            lostTimer = visible ? memoryTime : lostTimer - Time.fixedDeltaTime;
            return lostTimer > 0f;
        }

        // x の地面から生える。from は地面を探し始める高さ
        private void Spike(float x, float fromY, float telegraph, float markDelay = 0f)
        {
            if (!Enemy_Hazard.FindGround(new Vector2(x, fromY + 1f), out float groundY)) return;
            var pink = new Color(1f, 0.35f, 0.8f);
            // 予告: 地面に範囲の枠が出て、中が下から満ちていく。満ちきった瞬間に、とげが突き上がる
            Enemy_Fx.Zone(new Vector2(x, groundY), spikeSize, telegraph, pink, markDelay);
            Enemy_Hazard.Spawn(new Vector2(x, groundY + spikeSize.y * 0.5f), spikeSize, pink,
                stats.Attack, Vector2.zero, 0.45f, telegraph, false, Enemy_Fx.Shape.Spike);
            // とげが出た瞬間の土ぼこり
            Enemy_Fx.Pop(new Vector2(x, groundY + 0.1f), Enemy_Fx.Shape.Circle, new Color(0.9f, 0.75f, 0.9f, 0.35f), 0.9f, 0.3f, 1.5f);
        }
    }
}
