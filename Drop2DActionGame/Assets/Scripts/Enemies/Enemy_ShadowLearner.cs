using UnityEngine;
using UnityEngine.InputSystem;

namespace Drop
{
    // プレイヤーの動きを、遊んでいる間ずっと覚え続ける(オンライン模倣学習)。裏ボス(Enemy_ShadowBoss)の頭脳になる
    // 0.1 秒ごとに「状況(20 個の数値)→ そのときの操作(移動・ジャンプ・落下蹴り)」を 1 件ずつ記録する
    //  状況: 一番近い敵との相対位置・速度、自分の速度、接地、蹴り中、周りの地形(Enemy_PlayerModel と同じ作り)
    //  左右反転した記録も、同時に覚える(右向きの癖を、左向きにも使える)
    // 聞かれたら、似た状況の記録を k 近傍で探し、新しい記録ほど重く、その操作を多数決で返す
    // 記録は上限(capacity)件まで。いっぱいになったら古いものから上書きする(戦い方が変わると、追従する)
    public class Enemy_ShadowLearner : MonoBehaviour
    {
        public const int Dim = 20;
        private static readonly float[] GroundOffsets = { -8f, -6f, -4f, -2f, 2f, 4f, 6f, 8f };
        // 状況の各数値の重み(近い敵との位置・接地・蹴り中を重く見る)
        private static readonly float[] Weights =
        {
            2.0f, 2.0f, 1.0f, 1.0f, 1.0f, 1.0f, 1.5f, 1.5f,
            0.6f, 0.6f, 0.6f, 0.6f, 0.6f, 0.6f, 0.6f, 0.6f,
            0.5f, 0.5f, 0.3f, 0f,
        };

        [SerializeField, Min(200)] private int capacity = 8000;
        [SerializeField, Min(1)] private int neighbors = 9;
        // 記録が古くなるほど軽くなる(秒)
        [SerializeField, Min(10f)] private float forgetSeconds = 900f;
        [SerializeField, Min(0.02f)] private float sampleInterval = 0.1f;

        private float[] feat;
        private sbyte[] moves;
        private bool[] jumps, kicks;
        private float[] times;
        private int head;
        private readonly float[] current = new float[Dim];
        private readonly float[] mirrored = new float[Dim];
        private readonly Collider2D[] nearby = new Collider2D[32];
        private InputAction moveAction, jumpAction;
        private float timer;
        private bool prevDiving;

        // いま覚えている件数
        public int Count { get; private set; }

        private void Awake()
        {
            feat = new float[capacity * Dim];
            moves = new sbyte[capacity];
            jumps = new bool[capacity];
            kicks = new bool[capacity];
            times = new float[capacity];
            moveAction = InputSystem.actions.FindAction("Player/Move");
            jumpAction = InputSystem.actions.FindAction("Player/Jump");
        }

        // ---------- 状況の数値(self から見た other) ----------

        public static void Features(Rigidbody2D self, Collider2D selfCol, Stats selfStats, Rigidbody2D other, float[] x)
        {
            Vector2 p = self.position, v = self.linearVelocity;
            Vector2 e = other.position - p, ev = other.linearVelocity;
            var b = selfCol.bounds;
            var hit = new RaycastHit2D[1];
            bool grounded = selfCol.Cast(Vector2.down, new ContactFilter2D(), hit, 0.05f) > 0;
            bool diving = selfStats.KeepInvincible && !grounded;

            x[0] = Mathf.Clamp(e.x / 10f, -2f, 2f);
            x[1] = Mathf.Clamp(e.y / 5f, -2f, 2f);
            x[2] = Mathf.Clamp(ev.x / 10f, -2f, 2f);
            x[3] = Mathf.Clamp(ev.y / 15f, -2f, 2f);
            x[4] = Mathf.Clamp(v.x / 10f, -2f, 2f);
            x[5] = Mathf.Clamp(v.y / 15f, -2f, 2f);
            x[6] = grounded ? 1f : 0f;
            x[7] = diving ? 1f : 0f;
            for (int i = 0; i < GroundOffsets.Length; i++)
            {
                bool found = Enemy_Hazard.FindGround(new Vector2(p.x + GroundOffsets[i], p.y + 0.5f), out float y);
                float g = found ? y - b.min.y : -99f;
                x[8 + i] = g < -50f ? -1.5f : Mathf.Clamp(g / 6f, -1.5f, 1f);
            }
            int ground = LayerMask.GetMask("Ground");
            var l = Physics2D.Raycast(b.center, Vector2.left, 8f, ground);
            var r = Physics2D.Raycast(b.center, Vector2.right, 8f, ground);
            var u = Physics2D.Raycast(b.center, Vector2.up, 12f, ground);
            x[16] = (l.collider != null ? l.distance : 8f) / 8f;
            x[17] = (r.collider != null ? r.distance : 8f) / 8f;
            x[18] = (u.collider != null ? u.distance : 12f) / 12f;
            x[19] = 0f;
        }

        // 左右を入れ替えた状況
        private static void Mirror(float[] x, float[] to)
        {
            to[0] = -x[0]; to[1] = x[1]; to[2] = -x[2]; to[3] = x[3]; to[4] = -x[4]; to[5] = x[5];
            to[6] = x[6]; to[7] = x[7];
            for (int i = 0; i < 8; i++) to[8 + i] = x[15 - i];
            to[16] = x[17]; to[17] = x[16]; to[18] = x[18]; to[19] = x[19];
        }

        // ---------- 覚える ----------

        private void Store(float[] x, int move, bool jump, bool kick)
        {
            System.Array.Copy(x, 0, feat, head * Dim, Dim);
            moves[head] = (sbyte)move;
            jumps[head] = jump;
            kicks[head] = kick;
            times[head] = Time.time;
            head = (head + 1) % capacity;
            Count = Mathf.Min(Count + 1, capacity);
        }

        private void Update()
        {
            timer -= Time.deltaTime;
            if (timer > 0f) return;
            timer = sampleInterval;

            var player = PlayerController.Current;
            if (player == null || player.Stats.IsDead || player.Stats.IsStunned || moveAction == null) return;
            var other = Nearest(player.transform.position);
            if (other == null) return;

            var prb = player.GetComponent<Rigidbody2D>();
            var pcol = player.GetComponent<Collider2D>();
            Features(prb, pcol, player.Stats, other, current);
            bool diving = current[7] > 0.5f;
            bool kick = diving && !prevDiving;
            prevDiving = diving;
            float mx = moveAction.ReadValue<Vector2>().x;
            int move = mx > 0.3f ? 1 : mx < -0.3f ? -1 : 0;
            bool jump = jumpAction != null && jumpAction.IsPressed();

            Store(current, move, jump, kick);
            Mirror(current, mirrored);
            Store(mirrored, -move, jump, kick);
        }

        // 一番近い、生きている敵(裏ボス自身も含む)
        private Rigidbody2D Nearest(Vector2 from)
        {
            int n = Physics2D.OverlapCircle(from, 14f, new ContactFilter2D().NoFilter(), nearby);
            Rigidbody2D best = null;
            float bestDist = float.MaxValue;
            for (int i = 0; i < n; i++)
            {
                var rb = nearby[i].attachedRigidbody;
                if (rb == null || !rb.TryGetComponent(out Stats s) || s.Team != Team.Enemy || s.IsDead) continue;
                float d = ((Vector2)rb.position - from).sqrMagnitude;
                if (d < bestDist) { bestDist = d; best = rb; }
            }
            return best;
        }

        // ---------- 思い出す ----------

        // 似た状況の記録から、操作を決める。move は -1 / 0 / 1、jump と kick は、起きる確率(0〜1)
        public void Recall(float[] x, out int move, out float jump, out float kick)
        {
            int k = Mathf.Min(neighbors, Count);
            var bestD = new float[k];
            var bestI = new int[k];
            for (int i = 0; i < k; i++) { bestD[i] = float.MaxValue; bestI[i] = -1; }

            for (int i = 0; i < Count; i++)
            {
                int o = i * Dim;
                float d = 0f;
                for (int j = 0; j < Dim; j++)
                {
                    float diff = feat[o + j] - x[j];
                    d += Weights[j] * diff * diff;
                    if (d >= bestD[k - 1]) break;
                }
                if (d >= bestD[k - 1]) continue;
                // 近い順に、挿入する
                int pos = k - 1;
                while (pos > 0 && bestD[pos - 1] > d) { bestD[pos] = bestD[pos - 1]; bestI[pos] = bestI[pos - 1]; pos--; }
                bestD[pos] = d;
                bestI[pos] = i;
            }

            float wl = 0f, wn = 0f, wr = 0f, wj = 0f, wk = 0f, total = 0f;
            for (int i = 0; i < k; i++)
            {
                int idx = bestI[i];
                if (idx < 0) continue;
                float w = Mathf.Exp(-(Time.time - times[idx]) / forgetSeconds) / (bestD[i] + 0.05f);
                if (moves[idx] < 0) wl += w; else if (moves[idx] > 0) wr += w; else wn += w;
                if (jumps[idx]) wj += w;
                if (kicks[idx]) wk += w;
                total += w;
            }
            if (total <= 0f) { move = 0; jump = 0f; kick = 0f; return; }
            move = wr > wl && wr > wn ? 1 : wl > wr && wl > wn ? -1 : 0;
            jump = wj / total;
            kick = wk / total;
        }
    }
}
