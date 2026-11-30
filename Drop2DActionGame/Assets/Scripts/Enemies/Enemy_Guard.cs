using UnityEngine;

namespace Drop
{
    // ガード型: プレイヤーが近づいて攻撃(落下・突進)してくるとガード(青、無敵)し、解除後に反撃の突進をする
    // 反撃後は隙(橙)ができ、そこが攻撃のチャンス
    [RequireComponent(typeof(Rigidbody2D), typeof(Stats))]
    public class Enemy_Guard : MonoBehaviour
    {
        private enum State { Approach, Guard, Counter, Recover }

        // 見える距離(壁にさえぎられると見えない。見失っても少しのあいだは覚えている)
        [SerializeField] private float sightRange = 14f;
        private float lostTimer;
        [SerializeField] private float guardRange = 3.5f;
        [SerializeField] private float guardTime = 0.9f;
        [SerializeField] private float counterTime = 0.4f;
        [SerializeField] private float recoverTime = 1f;

        private Rigidbody2D rb;
        private Stats stats;
        private SpriteRenderer[] renderers;
        private Color[] baseColors;
        private State state;
        private float stateTime, guardCooldown;

        private void Awake()
        {
            rb = GetComponent<Rigidbody2D>();
            stats = GetComponent<Stats>();
            renderers = GetComponentsInChildren<SpriteRenderer>();
            baseColors = System.Array.ConvertAll(renderers, r => r.color);
            stats.OnDied += () => Destroy(gameObject);
        }

        private void Enter(State next)
        {
            state = next;
            stateTime = 0f;
            stats.KeepInvincible = next == State.Guard;
            Color tint = next == State.Guard ? new Color(0.7f, 0.85f, 1f) : next == State.Recover ? new Color(1f, 0.75f, 0.5f) : Color.clear;
            // 能力が見て分かるように: ガード中は青い盾、反撃の前は「!」と残像、隙のあいだは星
            if (next == State.Guard)
            {
                Enemy_Fx.Attach(transform, Vector3.zero, Enemy_Fx.Shape.Circle, new Color(0.35f, 0.65f, 1f, 0.3f), 2.2f, guardTime, 0f, true);
                Enemy_Fx.Attach(transform, Vector3.zero, Enemy_Fx.Shape.Ring, new Color(0.6f, 0.85f, 1f, 0.9f), 2.2f, guardTime, 0f, false);
            }
            else if (next == State.Counter) Enemy_Fx.Exclaim(transform, new Color(1f, 0.3f, 0.2f), counterTime);
            else if (next == State.Recover) Enemy_Fx.Stars(transform, recoverTime);
            for (int i = 0; i < renderers.Length; i++) renderers[i].color = tint == Color.clear ? baseColors[i] : tint;
        }

        private void FixedUpdate()
        {
            var player = PlayerController.Current;
            if (player == null || stats.IsStunned) return;
            if (!Enemy_Hazard.Sees(transform.position, player.transform.position, sightRange, true, 1.5f, ref lostTimer))
            {
                rb.linearVelocity = new Vector2(0f, rb.linearVelocity.y);
                return;
            }

            float dx = player.transform.position.x - transform.position.x;
            float dir = Mathf.Sign(dx);
            stateTime += Time.fixedDeltaTime;
            guardCooldown -= Time.fixedDeltaTime;
            float speed = stats.MoveSpeed;

            switch (state)
            {
                case State.Approach:
                    rb.linearVelocity = new Vector2(dir * speed, rb.linearVelocity.y);
                    // 近くで激しく動く(落下・突進)か、ときどき読みでガード
                    var pv = player.GetComponent<Rigidbody2D>().linearVelocity;
                    bool threat = pv.y < -4f || Mathf.Abs(pv.x) > 5f;
                    if (Mathf.Abs(dx) < guardRange && guardCooldown <= 0f && (threat || Random.value < 0.01f)) Enter(State.Guard);
                    break;
                case State.Guard:
                    rb.linearVelocity = new Vector2(0f, rb.linearVelocity.y);
                    if (stateTime >= guardTime) { guardCooldown = 1.5f; Enter(State.Counter); }
                    break;
                case State.Counter:
                    rb.linearVelocity = new Vector2(dir * speed * 3f, rb.linearVelocity.y);
                    if (renderers.Length > 0 && Time.frameCount % 3 == 0) Enemy_Fx.AfterImage(renderers[0], new Color(1f, 0.5f, 0.3f, 0.5f));
                    if (stateTime >= counterTime) Enter(State.Recover);
                    break;
                case State.Recover:
                    rb.linearVelocity = new Vector2(0f, rb.linearVelocity.y);
                    if (stateTime >= recoverTime) Enter(State.Approach);
                    break;
            }
        }
    }
}
