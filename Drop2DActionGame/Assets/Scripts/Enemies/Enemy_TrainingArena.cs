using System.Reflection;
using Unity.MLAgents;
using Unity.MLAgents.Demonstrations;
using Unity.MLAgents.Policies;
using ModelAsset = Unity.InferenceEngine.ModelAsset;
using UnityEngine;

namespace Drop
{
    // 学習用の闘技場。足場・プレイヤー役・学習する敵(Enemy_MLAgent)をコードで生成し、エピソードごとに配置し直す
    // selfPlay オフ: プレイヤー役はスクリプト(Enemy_TrainingTarget) / オン: プレイヤー役も学習する Enemy_SparPlayer(自己対戦)
    // humanPlays オン: プレイヤー役を人間が操作して録画する。敵は enemyModel(学習済み ONNX)で動く
    // シーンに空の GameObject として複数置けば並列で学習が速くなる(間隔は 40 以上あける)
    public class Enemy_TrainingArena : MonoBehaviour
    {
        [SerializeField] private float halfWidth = 15f;
        [SerializeField] private int maxStepsPerEpisode = 1500;
        [SerializeField] private bool selfPlay;
        [SerializeField] private bool humanPlays;
        [SerializeField] private ModelAsset enemyModel;
        [SerializeField] private string demoDirectory = "Assets/Demos";

        private static Sprite square;
        private Enemy_MLAgent agent;
        private Stats agentStats;
        private Rigidbody2D agentRb;
        private Enemy_SparPlayer player;
        private Enemy_TrainingTarget scripted;
        private Stats targetStats;
        private Rigidbody2D targetRb;
        private Hitbox targetKick;
        private GameObject targetObject, agentObject;
        private PhysicsMaterial2D noFriction;
        private int lastResetFrame = -1;

        private static int Layer(string name) => Mathf.Max(0, LayerMask.NameToLayer(name));

        private void Awake()
        {
            noFriction = new PhysicsMaterial2D { friction = 0f, bounciness = 0f };
            BuildGround();
            BuildTarget();
            BuildAgent();
            LinkAndActivate();
        }

        private void FixedUpdate()
        {
            if (targetObject.transform.position.y < transform.position.y - 6f && scripted != null) PlaceTarget(targetObject.transform.position.x);
        }

        private static GameObject Visual(Transform parent, Vector2 size, Color color)
        {
            if (square == null)
            {
                var tex = new Texture2D(1, 1);
                tex.SetPixel(0, 0, Color.white);
                tex.Apply();
                square = Sprite.Create(tex, new Rect(0, 0, 1, 1), new Vector2(0.5f, 0.5f), 1f);
            }
            var go = new GameObject("Visual");
            go.transform.SetParent(parent, false);
            go.transform.localScale = size;
            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = square;
            sr.color = color;
            return go;
        }

        private void BuildGround()
        {
            var go = new GameObject("Ground") { layer = Layer("Ground") };
            go.transform.SetParent(transform, false);
            go.transform.localPosition = new Vector3(0f, -0.5f, 0f);
            go.AddComponent<BoxCollider2D>().size = new Vector2(halfWidth * 2f, 1f);
            Visual(go.transform, new Vector2(halfWidth * 2f, 1f), new Color(0.35f, 0.35f, 0.4f));
        }

        // 子に当たり判定用のトリガーと Hitbox を付ける
        private static Hitbox AddHitbox(GameObject owner, Vector2 size, string layerName)
        {
            var child = new GameObject("Hitbox") { layer = Layer(layerName) };
            child.transform.SetParent(owner.transform, false);
            var box = child.AddComponent<BoxCollider2D>();
            box.isTrigger = true;
            box.size = size;
            return child.AddComponent<Hitbox>();
        }

        // プレイヤー役の体(頭脳は LinkAndActivate で付ける)。生成直後は非アクティブ
        private void BuildTarget()
        {
            targetObject = new GameObject("SparPlayer") { layer = Layer("Player") };
            targetObject.SetActive(false);
            targetObject.transform.SetParent(transform, false);
            targetRb = targetObject.AddComponent<Rigidbody2D>();
            targetRb.gravityScale = 3.5f;
            targetRb.freezeRotation = true;
            var box = targetObject.AddComponent<BoxCollider2D>();
            box.size = new Vector2(0.8f, 1.4f);
            box.sharedMaterial = noFriction;
            Visual(targetObject.transform, new Vector2(0.8f, 1.4f), new Color(0.3f, 0.7f, 1f));

            targetStats = targetObject.AddComponent<Stats>();
            // Stats の陣営は private のため、学習用の相手だけリフレクションで Player 陣営にする
            typeof(Stats).GetField("team", BindingFlags.NonPublic | BindingFlags.Instance).SetValue(targetStats, Team.Player);
            if (!selfPlay) targetStats.AddModifier(StatType.MaxHP, ModifierKind.Add, 1000f);
            targetKick = AddHitbox(targetObject, new Vector2(1.2f, 1.2f), "PlayerAttack");
        }

        private void BuildAgent()
        {
            agentObject = new GameObject("MLEnemy") { layer = Layer("Enemy") };
            agentObject.SetActive(false);
            agentObject.transform.SetParent(transform, false);
            agentRb = agentObject.AddComponent<Rigidbody2D>();
            agentRb.gravityScale = 3f;
            agentRb.freezeRotation = true;
            var box = agentObject.AddComponent<BoxCollider2D>();
            box.size = new Vector2(0.9f, 0.9f);
            box.sharedMaterial = noFriction;
            Visual(agentObject.transform, new Vector2(1f, 1f), new Color(1f, 0.3f, 0.3f));

            agentStats = agentObject.AddComponent<Stats>();
            AddHitbox(agentObject, new Vector2(0.85f, 0.85f), "EnemyAttack");
            agent = agentObject.AddComponent<Enemy_MLAgent>();
            agent.Configure();
            agent.MaxStep = maxStepsPerEpisode;
            var bp = agentObject.GetComponent<BehaviorParameters>();
            bp.TeamId = 0;
            if (humanPlays)
            {
                bp.Model = enemyModel;
                bp.BehaviorType = BehaviorType.InferenceOnly;
            }
        }

        // 頭脳を付けて互いを登録し、両方をアクティブにする
        private void LinkAndActivate()
        {
            float fallY = transform.position.y - 6f;
            if (selfPlay)
            {
                player = targetObject.AddComponent<Enemy_SparPlayer>();
                player.Configure(humanPlays ? 1 : 5);
                player.MaxStep = maxStepsPerEpisode;
                player.Setup(agentObject.transform, targetKick, ResetEpisode, (mine, other) => Finish(player, agent, mine, other), fallY);
                var bp = targetObject.GetComponent<BehaviorParameters>();
                if (humanPlays)
                {
                    bp.BehaviorType = BehaviorType.HeuristicOnly;
                    var rec = targetObject.AddComponent<DemonstrationRecorder>();
                    rec.DemonstrationName = "Player";
                    rec.DemonstrationDirectory = demoDirectory;
                    rec.Record = true;
                }
            }
            else
            {
                scripted = targetObject.AddComponent<Enemy_TrainingTarget>();
                scripted.Setup(agentObject.transform, targetKick, transform.position.x, halfWidth);
            }
            agent.SetupTraining(targetObject.transform, ResetEpisode, (mine, other) => Finish(agent, player, mine, other), fallY);

            targetObject.SetActive(true);
            agentObject.SetActive(true);
        }

        // 片方の終了: 先に相手へ報酬を渡して終わらせ、自分も終わる(エピソード開始後の報酬にならないよう順序に注意)
        private static void Finish(Agent self, Agent other, float selfReward, float otherReward)
        {
            self.AddReward(selfReward);
            if (other != null)
            {
                other.AddReward(otherReward);
                other.EndEpisode();
            }
            self.EndEpisode();
        }

        private void PlaceTarget(float x)
        {
            targetObject.transform.position = new Vector3(Mathf.Clamp(x, transform.position.x - halfWidth + 2f, transform.position.x + halfWidth - 2f), transform.position.y + 0.8f, 0f);
            targetRb.linearVelocity = Vector2.zero;
        }

        // エピソード開始: 敵と相手をランダムな位置に置き、体力を戻す。同じフレームに2回呼ばれても1回だけ実行する
        private void ResetEpisode()
        {
            if (lastResetFrame == Time.frameCount) return;
            lastResetFrame = Time.frameCount;

            float ax = transform.position.x + Random.Range(-halfWidth + 3f, halfWidth - 3f);
            agentObject.transform.position = new Vector3(ax, transform.position.y + 0.5f, 0f);
            agentRb.linearVelocity = Vector2.zero;
            agentStats.Heal(100f);

            float side = Random.value < 0.5f ? -1f : 1f;
            PlaceTarget(ax + side * Random.Range(3f, 8f));
            targetStats.Heal(2000f);
            if (scripted != null) scripted.ResetState();
        }
    }
}
