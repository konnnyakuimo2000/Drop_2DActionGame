using System;
using Unity.MLAgents;
using Unity.MLAgents.Actuators;
using Unity.MLAgents.Policies;
using Unity.MLAgents.Sensors;
using UnityEngine;

namespace Drop
{
    // 強化学習(ML-Agents)で動く敵。できる操作は左右移動とジャンプだけ
    // 学習: Enemy_TrainingArena が相手と足場を用意して学習する / 本番: Model に ONNX を設定すると PlayerController.Current を追う
    // 報酬: 攻撃命中 +1 / 被弾 -0.5 / 瀕死・落下で終了 / 近づくと少し加点
    [RequireComponent(typeof(Rigidbody2D), typeof(Stats), typeof(DecisionRequester))]
    public class Enemy_MLAgent : Agent
    {
        // 観測 10 個 / 行動 = 移動(左・なし・右) × ジャンプ(なし・あり)
        private const int ObservationSize = 10;

        [SerializeField] private float moveSpeed = 5f;
        [SerializeField] private float jumpPower = 12f;

        private Rigidbody2D rb;
        private Stats stats;
        private Collider2D col;
        private readonly RaycastHit2D[] hits = new RaycastHit2D[1];
        private Transform target;
        private Rigidbody2D targetRb;
        private Action onReset;
        private Action<float, float> onFinish;
        private float fallY;
        private float prevDist;
        private float prevHP = -1f;

        public bool Training { get; private set; }

        // 学習用: 相手・エピソード開始時の初期化処理・終了処理(自分の報酬, 相手の報酬)・落下とみなす Y を渡す
        public void SetupTraining(Transform opponent, Action reset, Action<float, float> finish, float fallLimitY)
        {
            Training = true;
            target = opponent;
            targetRb = opponent.GetComponent<Rigidbody2D>();
            onReset = reset;
            onFinish = finish;
            fallY = fallLimitY;
        }

        // Behavior Parameters / Decision Requester を本クラス向けに設定する
        public void Configure()
        {
            var bp = GetComponent<BehaviorParameters>();
            bp.BehaviorName = "Enemy";
            bp.BrainParameters.VectorObservationSize = ObservationSize;
            bp.BrainParameters.ActionSpec = ActionSpec.MakeDiscrete(3, 2);
            var dr = GetComponent<DecisionRequester>();
            dr.DecisionPeriod = 5;
            dr.TakeActionsBetweenDecisions = true;
        }

        private void Reset() => Configure();

        public override void Initialize()
        {
            rb = GetComponent<Rigidbody2D>();
            stats = GetComponent<Stats>();
            col = GetComponent<Collider2D>();

            stats.AddModifier(StatType.MoveSpeed, ModifierKind.Add, moveSpeed - stats.MoveSpeed);
            stats.AddModifier(StatType.JumpPower, ModifierKind.Add, jumpPower - stats.JumpPower);

            var hitbox = GetComponentInChildren<Hitbox>();
            if (hitbox != null) hitbox.OnHit += _ => AddReward(1f);

            stats.OnHPChanged += (hp, _) =>
            {
                if (prevHP >= 0f && hp < prevHP)
                {
                    AddReward(-0.5f * (prevHP - hp));
                    if (Training && hp <= 1f) onFinish(-1f, 1f);
                }
                prevHP = hp;
            };
            stats.OnDied += () =>
            {
                if (Training) onFinish(-1f, 1f);
                else Destroy(gameObject);
            };
        }

        public override void OnEpisodeBegin()
        {
            if (!Training) return;
            onReset?.Invoke();
            prevDist = Distance();
        }

        private bool Grounded => col.Cast(Vector2.down, new ContactFilter2D(), hits, 0.05f) > 0;

        // 学習中は指定の相手、本番ではプレイヤー
        private bool HasTarget()
        {
            if (target == null && !Training && PlayerController.Current != null)
            {
                target = PlayerController.Current.transform;
                targetRb = target.GetComponent<Rigidbody2D>();
            }
            return target != null;
        }

        private float Distance() => HasTarget() ? Vector2.Distance(transform.position, target.position) : 0f;

        private float GroundAt(float dx)
        {
            var b = col.bounds;
            bool ground = Enemy_Hazard.FindGround(new Vector2(b.center.x + dx, b.min.y + 0.1f), out float y) && y > b.min.y - 0.5f;
            return ground ? 1f : 0f;
        }

        public override void CollectObservations(VectorSensor sensor)
        {
            Vector2 d = Vector2.zero, tv = Vector2.zero;
            if (HasTarget())
            {
                d = target.position - transform.position;
                tv = targetRb.linearVelocity;
            }
            float reach = col.bounds.extents.x + 0.4f;
            sensor.AddObservation(Mathf.Clamp(d.x / 10f, -2f, 2f));
            sensor.AddObservation(Mathf.Clamp(d.y / 5f, -2f, 2f));
            sensor.AddObservation(tv.x / 10f);
            sensor.AddObservation(tv.y / 15f);
            sensor.AddObservation(rb.linearVelocity.x / 10f);
            sensor.AddObservation(rb.linearVelocity.y / 15f);
            sensor.AddObservation(Grounded ? 1f : 0f);
            sensor.AddObservation(GroundAt(-reach));
            sensor.AddObservation(GroundAt(reach));
            sensor.AddObservation(stats.IsStunned ? 1f : 0f);
        }

        public override void OnActionReceived(ActionBuffers actions)
        {
            AddReward(-0.001f);
            if (HasTarget())
            {
                float dist = Distance();
                AddReward(Mathf.Clamp(prevDist - dist, -0.5f, 0.5f) * 0.02f);
                prevDist = dist;
            }
            if (Training && transform.position.y < fallY) { onFinish(-2f, 0f); return; }
            if (stats.IsStunned) return;

            float vy = rb.linearVelocity.y;
            if (actions.DiscreteActions[1] == 1 && Grounded) vy = stats.JumpPower;
            rb.linearVelocity = new Vector2((actions.DiscreteActions[0] - 1) * stats.MoveSpeed, vy);
        }
    }
}
