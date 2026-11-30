using UnityEngine;

namespace Drop
{
    // 突進型: ゆっくり近づき、溜め(赤く光る)のあとに直線で猛ダッシュ。高い壁や深い崖の手前で止まり、息切れして無防備になる
    // 低い段差(Enemy_TerrainAssist)と浅い穴(3 マスまで)は突進のまま越える。プレイヤーとの間に地形があるときは溜めない
    // 溜め中に左右へ避ければ空振りする。息切れ中が攻撃のチャンス
    [RequireComponent(typeof(Rigidbody2D), typeof(Stats), typeof(Collider2D))]
    public class Enemy_Charger : MonoBehaviour
    {
        [SerializeField] private float chargeSpeed = 14f;
        [SerializeField] private float windup = 0.8f;
        [SerializeField] private float tired = 1.2f;
        [SerializeField] private float triggerRange = 7f;
        // この距離に入ると近づき始める
        [SerializeField] private float sightRange = 16f;

        private enum State { Walk, Windup, Charge, Tired }

        private Rigidbody2D rb;
        private Stats stats;
        private Collider2D col;
        private SpriteRenderer sr;
        private Color baseColor;
        private State state;
        private Enemy_PathChase chase;
        private float timer, dir, lastX, stuck;

        private void Awake()
        {
            rb = GetComponent<Rigidbody2D>();
            stats = GetComponent<Stats>();
            col = GetComponent<Collider2D>();
            chase = GetComponent<Enemy_PathChase>();
            sr = GetComponentInChildren<SpriteRenderer>();
            baseColor = sr.color;
            stats.OnDied += () => Destroy(gameObject);
        }

        // 進行方向の足元に地面があるか。maxDrop マスまでの段差の下りは、あるとみなす
        private bool GroundAhead(float maxDrop = 3.2f)
        {
            var b = col.bounds;
            return Enemy_Hazard.FindGround(new Vector2(b.center.x + dir * (b.extents.x + 0.5f), b.min.y + 3.5f), out float y) && y > b.min.y - maxDrop;
        }

        // プレイヤーとの間に地形がない
        private bool LineClear(PlayerController player)
        {
            foreach (var hit in Physics2D.LinecastAll(transform.position, player.transform.position))
                if (!hit.collider.isTrigger && hit.collider.GetComponentInParent<Stats>() == null) return false;
            return true;
        }

        private void SetState(State s, float time, Color color)
        {
            state = s;
            if (chase != null) chase.Paused = s != State.Walk; // 溜め・突進・息切れのあいだは経路を追わない
            timer = time;
            sr.color = color;
            // 能力が見て分かるように: 溜めは「!」と縮む赤い輪、突進は残像、息切れは星
            if (s == State.Windup)
            {
                Enemy_Fx.Exclaim(transform, new Color(1f, 0.2f, 0.15f), time);
                Enemy_Fx.Attach(transform, Vector3.zero, Enemy_Fx.Shape.Ring, new Color(1f, 0.25f, 0.2f, 0.9f), 3f, time, -0.6f, false);
            }
            else if (s == State.Tired) Enemy_Fx.Stars(transform, time);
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
                    rb.linearVelocity = new Vector2(dir * stats.MoveSpeed * (GroundAhead() && Mathf.Abs(dx) < sightRange ? 1f : 0f), vy);
                    if (Mathf.Abs(dx) < triggerRange && LineClear(player)) SetState(State.Windup, windup, new Color(1f, 0.1f, 0.1f));
                    break;
                case State.Windup:
                    rb.linearVelocity = new Vector2(0f, vy);
                    dir = Mathf.Sign(dx); // 溜めの最後まで向きを追う
                    if (timer <= 0f)
                    {
                        SetState(State.Charge, 1.2f, new Color(1f, 0.6f, 0.2f));
                        lastX = transform.position.x;
                        stuck = 0f;
                    }
                    break;
                case State.Charge:
                    rb.linearVelocity = new Vector2(dir * chargeSpeed, vy);
                    if (Time.frameCount % 2 == 0) Enemy_Fx.AfterImage(sr, new Color(1f, 0.55f, 0.25f, 0.55f));
                    // 壁に当たった: 進めていない時間が 0.25 秒続いた(跳び越えられる低い段差は補助が越えるので、その間に進む)
                    float moved = Mathf.Abs(transform.position.x - lastX);
                    lastX = transform.position.x;
                    stuck = moved < chargeSpeed * Time.fixedDeltaTime * 0.15f ? stuck + Time.fixedDeltaTime : 0f;
                    if (timer <= 0f || stuck > 0.25f || !GroundAhead()) SetState(State.Tired, tired, Color.gray);
                    break;
                default:
                    rb.linearVelocity = new Vector2(0f, vy);
                    if (timer <= 0f) SetState(State.Walk, 0f, baseColor);
                    break;
            }
        }
    }
}
