using System;
using System.IO;
using UnityEngine;

namespace Drop
{
    // 学習する敵(表形式 Q 学習)。戦うたびに「どの状況でどの動きが得か」を覚え、Q テーブルを保存する(次回起動時も引き継ぐ)
    // 初期状態でも「近づく・蹴られそうなら離れる」の下地(事前知識)があり、学習は探索を減らしながら進む
    // 報酬: 攻撃命中 +1 / 被弾 -1 / 真上から蹴られそうな位置 -0.3 / 近づくと少し加点。保存先は persistentDataPath/enemy_q.json
    [RequireComponent(typeof(Rigidbody2D), typeof(Stats), typeof(Collider2D))]
    public class Enemy_QLearner : MonoBehaviour
    {
        [SerializeField] private bool learn = true;
        [SerializeField] private float epsilon = 0.25f;
        [SerializeField] private float alpha = 0.3f;
        [SerializeField] private float gamma = 0.9f;
        [SerializeField] private float decisionInterval = 0.1f;
        // この距離に入ると追い始め、sightRange × 1.4 より離れると見失う
        [SerializeField] private float sightRange = 20f;

        [Serializable] private class Table { public float[] q; public int fights; }

        // 行動: 0 近づく / 1 離れる / 2 ジャンプで近づく / 3 止まる / 4 ジャンプで離れる
        private const int Actions = 5;
        // 状態: 横距離 5 × 高低差 3 × プレイヤー縦速度(落下中・静止・上昇中)3 × 自分が接地 2 × プレイヤーが近づく向きか 2
        private const int States = 5 * 3 * 3 * 2 * 2;
        private static readonly float[] DistEdges = { 1.5f, 3f, 5f, 8f };
        private static float[] q;
        private static int fights;
        private static string SavePath => Path.Combine(Application.persistentDataPath, "enemy_q.json");

        private Rigidbody2D rb;
        private Stats stats;
        private Collider2D col;
        private Rigidbody2D playerRb;
        private readonly RaycastHit2D[] hits = new RaycastHit2D[1];
        private float timer;
        private bool aware;
        private int prevState = -1, prevAction;
        private float prevDist, reward, jumpCooldown;

        private void Awake()
        {
            rb = GetComponent<Rigidbody2D>();
            stats = GetComponent<Stats>();
            col = GetComponent<Collider2D>();
            LoadTable();
            var hitbox = GetComponentInChildren<Hitbox>();
            if (hitbox != null) hitbox.OnHit += _ => reward += 1f;
            float prevHP = stats.HP;
            stats.OnHPChanged += (hp, _) =>
            {
                if (hp < prevHP) reward -= 1f;
                prevHP = hp;
            };
            stats.OnDied += () =>
            {
                fights++;
                if (learn && prevState >= 0) Learn(prevState, prevAction, reward - 1f, -1);
                SaveTable();
                Destroy(gameObject);
            };
        }

        private void OnApplicationQuit() { if (learn) SaveTable(); }

        private bool Grounded => col.Cast(Vector2.down, new ContactFilter2D(), hits, 0.05f) > 0;

        private static void LoadTable()
        {
            if (q != null) return;
            q = new float[States * Actions];
            if (File.Exists(SavePath))
            {
                var t = JsonUtility.FromJson<Table>(File.ReadAllText(SavePath));
                if (t?.q != null && t.q.Length == q.Length) { q = t.q; fights = t.fights; return; }
            }
            // 事前知識: 遠ければ近づく、近いと離れすぎない、真上から降ってくるなら離れる
            for (int s = 0; s < States; s++)
            {
                int xb = s / 72, yb = s / 24 % 3, vb = s / 8 % 3;
                q[s * Actions + 0] = xb >= 1 ? 0.3f : 0f;
                if (yb == 2 && vb == 0 && xb == 0) q[s * Actions + 1] = 0.5f;
            }
        }

        private static void SaveTable() => File.WriteAllText(SavePath, JsonUtility.ToJson(new Table { q = q, fights = fights }));

        private void FixedUpdate()
        {
            var player = PlayerController.Current;
            if (player == null || stats.IsStunned) return;
            if (playerRb == null) playerRb = player.GetComponent<Rigidbody2D>();

            float away = Vector2.Distance(player.transform.position, transform.position);
            aware = away < sightRange || (aware && away < sightRange * 1.4f);
            if (!aware)
            {
                rb.linearVelocity = new Vector2(0f, rb.linearVelocity.y);
                return;
            }

            // 落下蹴りが当たりそうなときは、学習結果より回避を優先する
            if (Enemy_Hazard.DiveThreat(transform.position, player.transform.position, playerRb.linearVelocity, out float escape))
            {
                rb.linearVelocity = new Vector2(escape * stats.MoveSpeed, rb.linearVelocity.y);
                return;
            }

            timer -= Time.fixedDeltaTime;
            if (timer > 0f) { Apply(prevAction, player); return; }
            timer = decisionInterval;

            int state = State(player, out float dist, out bool kickRisk);
            if (learn && prevState >= 0)
                Learn(prevState, prevAction, reward + (prevDist - dist) * 0.1f - 0.01f - (kickRisk ? 0.3f : 0f), state);
            reward = 0f;

            // 戦った回数が増えるほど探索を減らす
            float eps = Mathf.Max(0.03f, epsilon * Mathf.Pow(0.97f, fights));
            int action = learn && UnityEngine.Random.value < eps ? UnityEngine.Random.Range(0, Actions) : Best(state);
            prevState = state;
            prevAction = action;
            prevDist = dist;
            Apply(action, player);
        }

        private int State(PlayerController player, out float dist, out bool kickRisk)
        {
            Vector2 d = player.transform.position - transform.position;
            dist = Mathf.Abs(d.x);
            int xb = 0;
            foreach (float e in DistEdges) if (dist > e) xb++;
            int yb = d.y < -1f ? 0 : d.y > 1f ? 2 : 1;
            Vector2 pv = playerRb.linearVelocity;
            int vb = pv.y < -3f ? 0 : pv.y > 3f ? 2 : 1;
            int closing = Mathf.Abs(pv.x) > 0.5f && Mathf.Sign(pv.x) == Mathf.Sign(d.x) ? 1 : 0;
            kickRisk = d.y > 0.4f && dist < 1.5f && pv.y < -3f;
            return (((xb * 3 + yb) * 3 + vb) * 2 + (Grounded ? 1 : 0)) * 2 + closing;
        }

        private static int Best(int state)
        {
            int start = UnityEngine.Random.Range(0, Actions), best = start;
            for (int i = 1; i < Actions; i++)
            {
                int a = (start + i) % Actions;
                if (q[state * Actions + a] > q[state * Actions + best]) best = a;
            }
            return best;
        }

        // next が負なら終端
        private void Learn(int s, int a, float r, int next)
        {
            float future = next >= 0 ? q[next * Actions + Best(next)] : 0f;
            ref float v = ref q[s * Actions + a];
            v += alpha * (r + gamma * future - v);
        }

        private void Apply(int action, PlayerController player)
        {
            float speed = stats.MoveSpeed;
            float toward = Mathf.Sign(player.transform.position.x - transform.position.x);
            float vx = action == 0 || action == 2 ? toward * speed : action == 1 || action == 4 ? -toward * speed : 0f;
            float vy = rb.linearVelocity.y;
            jumpCooldown -= Time.fixedDeltaTime;
            // 続けてジャンプしない(跳び続けて宙に浮いて見えるのを防ぐ)
            if ((action == 2 || action == 4) && Grounded && jumpCooldown <= 0f)
            {
                vy = stats.JumpPower;
                jumpCooldown = 0.8f;
            }
            rb.linearVelocity = new Vector2(vx, vy);
        }
    }
}
