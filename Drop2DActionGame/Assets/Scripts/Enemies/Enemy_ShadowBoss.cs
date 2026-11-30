using UnityEngine;

namespace Drop
{
    // 裏ボスの本体: プレイヤーの姿・ステータスをそのまま写した「もう一人の旅人」を動かす
    // 動きはプレイヤーと同じ(左右移動の加速、ジャンプ、離すと低く跳ぶ、空中で 1 回の落下蹴りと、命中での跳ね返り)
    // 何をするかは、Enemy_ShadowLearner が覚えたプレイヤーの癖から決める(戦っている間も、覚え続ける)
    // 覚えた件数が少ないうちは、近づいて、頭上から蹴る単純な動きで代わりをする
    [RequireComponent(typeof(Rigidbody2D), typeof(Stats))]
    public class Enemy_ShadowBoss : MonoBehaviour
    {
        [SerializeField, Min(0.02f)] private float thinkInterval = 0.08f;
        // 蹴りを出す確率の、しきい値(蹴りは記録が少ないので、低め)
        [SerializeField, Range(0f, 1f)] private float kickThreshold = 0.22f;
        [SerializeField, Range(0f, 1f)] private float jumpThreshold = 0.5f;
        // この件数を覚えるまでは、単純な動き
        [SerializeField, Min(0)] private int minMemory = 150;

        private Rigidbody2D rb;
        private Stats stats;
        private Collider2D col;
        private Hitbox kick;
        private Enemy_ShadowLearner learner;
        private PlayerController target;
        private Rigidbody2D targetRb;
        private readonly float[] features = new float[Enemy_ShadowLearner.Dim];
        private readonly RaycastHit2D[] hits = new RaycastHit2D[1];
        private float baseScaleX, defaultGravity, speed, jumpPower, diveSpeed;
        private float thinkTimer, coyote, jumpLock, diveTimer, facing = 1f;
        private int move;
        private bool jumpWanted, kickWanted, prevJump, rising, diving, airKick = true;

        // 体力バーの名前
        public string DisplayName { get; set; } = "もう一人の旅人";
        public Stats Stats => stats;

        public void Init(PlayerController player, Enemy_ShadowLearner memory)
        {
            target = player;
            targetRb = player.GetComponent<Rigidbody2D>();
            learner = memory;
        }

        private void Awake()
        {
            rb = GetComponent<Rigidbody2D>();
            stats = GetComponent<Stats>();
            col = GetComponent<Collider2D>();
            kick = GetComponentInChildren<Hitbox>(true);
            baseScaleX = Mathf.Abs(transform.localScale.x);
            facing = transform.localScale.x < 0f ? -1f : 1f;
            defaultGravity = rb.gravityScale;
        }

        private void Start()
        {
            // ステータスは、写し終わったあとの値を使う
            speed = stats.MoveSpeed;
            jumpPower = stats.JumpPower;
            diveSpeed = stats.DropKickSpeed;
            if (kick != null)
            {
                kick.Active = false;
                kick.OnHit += _ => OnKickHit();
            }
        }

        private bool Grounded => jumpLock <= 0f && col.Cast(Vector2.down, new ContactFilter2D(), hits, 0.05f) > 0;

        private void FixedUpdate()
        {
            if (target == null || target.Stats.IsDead || stats.IsDead) return;
            float dt = Time.fixedDeltaTime;
            jumpLock -= dt;

            if (stats.IsStunned) { EndDive(); return; }

            thinkTimer -= dt;
            if (thinkTimer <= 0f)
            {
                thinkTimer = thinkInterval;
                Think();
            }

            bool grounded = Grounded;
            if (grounded)
            {
                coyote = 0.08f;
                if (!diving) airKick = true;
                rising = false;
            }
            else coyote -= dt;

            if (diving)
            {
                diveTimer += dt;
                float a = 35f * Mathf.Deg2Rad;
                rb.linearVelocity = new Vector2(facing * Mathf.Cos(a), -Mathf.Sin(a)) * diveSpeed;
                if ((grounded && diveTimer > 0.1f) || diveTimer > 0.8f) EndDive();
                return;
            }

            var v = rb.linearVelocity;
            v.x = Mathf.MoveTowards(v.x, move * speed, (grounded ? 90f : 50f) * dt);
            if (move != 0) SetFacing(move);

            if (jumpWanted && !prevJump && (grounded || coyote > 0f))
            {
                v.y = jumpPower;
                coyote = 0f;
                jumpLock = 0.1f;
                rising = true;
            }
            else if (rising && (v.y <= 0f || !jumpWanted))
            {
                if (v.y > 0f) v.y *= 0.5f;
                rising = false;
            }
            prevJump = jumpWanted;
            rb.linearVelocity = v;

            if (kickWanted && !grounded && airKick)
            {
                StartDive();
                kickWanted = false;
            }
        }

        // 次の操作を決める
        private void Think()
        {
            if (learner != null && learner.Count >= minMemory)
            {
                Enemy_ShadowLearner.Features(rb, col, stats, targetRb, features);
                learner.Recall(features, out move, out float jump, out float kickP);
                jumpWanted = jump >= jumpThreshold;
                kickWanted = kickP >= kickThreshold;
                return;
            }
            // まだ覚えていない: 近づき、相手が上にいればジャンプし、相手の上から蹴る
            Vector2 d = targetRb.position - rb.position;
            move = Mathf.Abs(d.x) > 1.2f ? (int)Mathf.Sign(d.x) : 0;
            jumpWanted = d.y > 1f && Grounded;
            kickWanted = !Grounded && d.y < -1f && Mathf.Abs(d.x) < 4f;
        }

        private void StartDive()
        {
            diving = true;
            airKick = false;
            rising = false;
            diveTimer = 0f;
            if (kick != null) kick.Active = true;
            rb.gravityScale = 0f;
            stats.KeepInvincible = true;
        }

        private void EndDive()
        {
            if (!diving) return;
            diving = false;
            if (kick != null) kick.Active = false;
            rb.gravityScale = defaultGravity;
            stats.KeepInvincible = false;
        }

        // 蹴りが当たった: 跳ね返って、もう一度蹴れる
        private void OnKickHit()
        {
            if (!diving) return;
            EndDive();
            rb.linearVelocity = new Vector2(-facing * 4f, 11f);
            jumpLock = 0.1f;
            airKick = true;
            stats.SetInvincible(0.3f);
        }

        private void SetFacing(int dir)
        {
            if (Mathf.Approximately(facing, dir)) return;
            facing = dir;
            var s = transform.localScale;
            s.x = baseScaleX * dir;
            transform.localScale = s;
        }

        // 体力バー(画面の上のほう、ほかのボスの下)
        private void OnGUI()
        {
            if (stats == null || stats.IsDead) return;
            float w = 400f, x = (Screen.width - w) / 2f, y = 78f;
            var style = new GUIStyle(GUI.skin.label) { fontSize = 16, alignment = TextAnchor.MiddleCenter };
            GUI.color = Color.white;
            GUI.Label(new Rect(x, y - 24f, w, 24f), DisplayName, style);
            GUI.color = Color.black;
            GUI.DrawTexture(new Rect(x - 2f, y - 2f, w + 4f, 16f), Texture2D.whiteTexture);
            GUI.color = new Color(0.65f, 0.55f, 1f);
            GUI.DrawTexture(new Rect(x, y, w * Mathf.Clamp01(stats.HP / Mathf.Max(0.01f, stats.MaxHP)), 12f), Texture2D.whiteTexture);
            GUI.color = Color.white;
        }
    }
}
