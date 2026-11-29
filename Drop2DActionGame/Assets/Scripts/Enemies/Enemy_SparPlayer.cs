using System;
using Unity.MLAgents;
using Unity.MLAgents.Actuators;
using Unity.MLAgents.Policies;
using Unity.MLAgents.Sensors;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Drop
{
    // 学習用のプレイヤー役。人間が操作して録画(模倣の教師データ)し、それを真似たうえで自己対戦で強くなる
    // 行動: 移動(左・なし・右) × ジャンプ × 落下蹴り(空中で1回、斜め下に突進)
    // 人間の操作: A/D か 矢印キーで移動、Space で地上ならジャンプ・空中なら落下蹴り
    [RequireComponent(typeof(Rigidbody2D), typeof(Stats), typeof(DecisionRequester))]
    public class Enemy_SparPlayer : Agent
    {
        private const int ObservationSize = 11;

        [SerializeField] private float moveSpeed = 7f;
        [SerializeField] private float jumpPower = 15f;
        [SerializeField] private float diveSpeed = 18f;
        [SerializeField] private float diveAngle = 35f;

        private Rigidbody2D rb;
        private Stats stats;
        private Collider2D col;
        private Hitbox kick;
        private Transform opponent;
        private Rigidbody2D opponentRb;
        private Action onReset;
        private Action<float, float> onFinish;
        private float fallY;
        private float prevHP = -1f;
        private bool diving;
        private bool airKickAvailable = true;
        private float diveTimer;
        private float facing = 1f;
        private readonly RaycastHit2D[] hits = new RaycastHit2D[1];

        // 相手・蹴りの当たり判定・エピソード開始時の初期化・終了処理(自分の報酬, 相手の報酬)・落下とみなす Y を渡す
        public void Setup(Transform opponentTransform, Hitbox kickHitbox, Action reset, Action<float, float> finish, float fallLimitY)
        {
            opponent = opponentTransform;
            opponentRb = opponentTransform.GetComponent<Rigidbody2D>();
            kick = kickHitbox;
            onReset = reset;
            onFinish = finish;
            fallY = fallLimitY;
        }

        public void Configure(int decisionPeriod)
        {
            var bp = GetComponent<BehaviorParameters>();
            bp.BehaviorName = "Player";
            bp.TeamId = 1;
            bp.BrainParameters.VectorObservationSize = ObservationSize;
            bp.BrainParameters.ActionSpec = ActionSpec.MakeDiscrete(3, 2, 2);
            var dr = GetComponent<DecisionRequester>();
            dr.DecisionPeriod = decisionPeriod;
            dr.TakeActionsBetweenDecisions = true;
        }

        public override void Initialize()
        {
            rb = GetComponent<Rigidbody2D>();
            stats = GetComponent<Stats>();
            col = GetComponent<Collider2D>();

            stats.AddModifier(StatType.MoveSpeed, ModifierKind.Add, moveSpeed - stats.MoveSpeed);
            stats.AddModifier(StatType.JumpPower, ModifierKind.Add, jumpPower - stats.JumpPower);
            kick.Active = false;
            kick.OnHit += _ => AddReward(1f);

            stats.OnHPChanged += (hp, _) =>
            {
                if (prevHP >= 0f && hp < prevHP)
                {
                    AddReward(-0.5f * (prevHP - hp));
                    if (hp <= 1f) onFinish(-1f, 1f);
                }
                prevHP = hp;
            };
        }

        public override void OnEpisodeBegin()
        {
            diving = false;
            airKickAvailable = true;
            kick.Active = false;
            onReset();
        }

        private bool Grounded => col.Cast(Vector2.down, new ContactFilter2D(), hits, 0.05f) > 0;

        private float GroundAt(float dx)
        {
            var b = col.bounds;
            bool ground = Enemy_Hazard.FindGround(new Vector2(b.center.x + dx, b.min.y + 0.1f), out float y) && y > b.min.y - 0.5f;
            return ground ? 1f : 0f;
        }

        public override void CollectObservations(VectorSensor sensor)
        {
            Vector2 d = opponent.position - transform.position;
            Vector2 ov = opponentRb.linearVelocity;
            float reach = col.bounds.extents.x + 0.4f;
            sensor.AddObservation(Mathf.Clamp(d.x / 10f, -2f, 2f));
            sensor.AddObservation(Mathf.Clamp(d.y / 5f, -2f, 2f));
            sensor.AddObservation(ov.x / 10f);
            sensor.AddObservation(ov.y / 15f);
            sensor.AddObservation(rb.linearVelocity.x / 10f);
            sensor.AddObservation(rb.linearVelocity.y / 15f);
            sensor.AddObservation(Grounded ? 1f : 0f);
            sensor.AddObservation(GroundAt(-reach));
            sensor.AddObservation(GroundAt(reach));
            sensor.AddObservation(diving ? 1f : 0f);
            sensor.AddObservation(airKickAvailable ? 1f : 0f);
        }

        public override void Heuristic(in ActionBuffers actionsOut)
        {
            var k = Keyboard.current;
            var a = actionsOut.DiscreteActions;
            if (k == null) return;
            bool left = k.aKey.isPressed || k.leftArrowKey.isPressed;
            bool right = k.dKey.isPressed || k.rightArrowKey.isPressed;
            a[0] = left == right ? 1 : left ? 0 : 2;
            bool space = k.spaceKey.isPressed;
            bool grounded = Grounded;
            a[1] = space && grounded ? 1 : 0;
            a[2] = space && !grounded ? 1 : 0;
        }

        public override void OnActionReceived(ActionBuffers actions)
        {
            AddReward(-0.0005f);
            if (transform.position.y < fallY) { onFinish(-2f, 0f); return; }
            if (stats.IsStunned) { EndDive(); return; }

            bool grounded = Grounded;
            if (grounded && !diving) airKickAvailable = true;

            if (diving)
            {
                diveTimer += Time.fixedDeltaTime;
                float a = diveAngle * Mathf.Deg2Rad;
                rb.linearVelocity = new Vector2(facing * Mathf.Cos(a), -Mathf.Sin(a)) * diveSpeed;
                if ((grounded && diveTimer > 0.1f) || diveTimer > 0.8f) EndDive();
                return;
            }

            int move = actions.DiscreteActions[0] - 1;
            if (move != 0) facing = move;
            float vy = rb.linearVelocity.y;
            if (actions.DiscreteActions[1] == 1 && grounded) vy = stats.JumpPower;
            rb.linearVelocity = new Vector2(move * stats.MoveSpeed, vy);

            if (actions.DiscreteActions[2] == 1 && !grounded && airKickAvailable)
            {
                diving = true;
                airKickAvailable = false;
                diveTimer = 0f;
                kick.Active = true;
            }
        }

        private void EndDive()
        {
            diving = false;
            kick.Active = false;
        }
    }
}
