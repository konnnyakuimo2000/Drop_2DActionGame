using UnityEngine;

namespace Drop
{
    // プレイヤーの次の動きを予測する小さなニューラルネット(20 入力 → 64 → 32 → 5 出力)
    // 学習は ML/train_player_model.py(プレイログから)。重みは Habits/player_model.json
    // 出力: 敵に近づく / 離れる / 止まる の確率、すぐジャンプする確率、すぐ落下蹴りをする確率
    // 入力の作り方(Features)は、Python の features() と同じ値になるようにそろえてある
    public class Enemy_PlayerModel
    {
        [System.Serializable]
        private class Weights
        {
            public int inputs;
            public float[] w1, b1, w2, b2, w3, b3;
        }

        public const int Inputs = 20;
        private static readonly float[] GroundOffsets = { -8f, -6f, -4f, -2f, 2f, 4f, 6f, 8f };

        private readonly Weights w;
        private readonly float[] h1 = new float[64];
        private readonly float[] h2 = new float[32];
        private readonly float[] raw = new float[5];
        private readonly Collider2D[] nearby = new Collider2D[24];

        // 近づく・離れる・止まる / ジャンプ / 蹴り の確率(Predict が更新する)
        public float Toward { get; private set; } = 1f / 3f;
        public float Away { get; private set; } = 1f / 3f;
        public float Still { get; private set; } = 1f / 3f;
        public float Jump { get; private set; }
        public float Kick { get; private set; }

        public static Enemy_PlayerModel Load(TextAsset asset)
        {
            if (asset == null) return null;
            var w = JsonUtility.FromJson<Weights>(asset.text);
            bool ok = w != null && w.inputs == Inputs && w.w1 != null && w.w1.Length == 64 * Inputs && w.w2.Length == 32 * 64 && w.w3.Length == 5 * 32;
            return ok ? new Enemy_PlayerModel(w) : null;
        }

        private Enemy_PlayerModel(Weights weights) => w = weights;

        private static float Clamp(float v, float lo, float hi) => Mathf.Clamp(v, lo, hi);

        // プレイヤーと、一番近い敵(この敵自身)の状況から入力を作る
        public void Features(PlayerController player, Rigidbody2D enemyRb, float[] x)
        {
            var prb = player.GetComponent<Rigidbody2D>();
            var pcol = player.GetComponent<Collider2D>();
            Vector2 p = prb.position, v = prb.linearVelocity;
            Vector2 e = enemyRb.position - p, ev = enemyRb.linearVelocity;
            var b = pcol.bounds;
            var hit = new RaycastHit2D[1];
            bool grounded = pcol.Cast(Vector2.down, new ContactFilter2D(), hit, 0.05f) > 0;
            bool diving = player.Stats.KeepInvincible && !grounded;

            x[0] = Clamp(e.x / 10f, -2f, 2f);
            x[1] = Clamp(e.y / 5f, -2f, 2f);
            x[2] = Clamp(ev.x / 10f, -2f, 2f);
            x[3] = Clamp(ev.y / 15f, -2f, 2f);
            x[4] = Clamp(v.x / 10f, -2f, 2f);
            x[5] = Clamp(v.y / 15f, -2f, 2f);
            x[6] = grounded ? 1f : 0f;
            x[7] = diving ? 1f : 0f;
            for (int i = 0; i < GroundOffsets.Length; i++)
            {
                bool found = Enemy_Hazard.FindGround(new Vector2(p.x + GroundOffsets[i], p.y + 0.5f), out float y);
                float g = found ? y - b.min.y : -99f;
                x[8 + i] = g < -50f ? -1.5f : Clamp(g / 6f, -1.5f, 1f);
            }
            int ground = LayerMask.GetMask("Ground");
            var l = Physics2D.Raycast(b.center, Vector2.left, 8f, ground);
            var r = Physics2D.Raycast(b.center, Vector2.right, 8f, ground);
            var u = Physics2D.Raycast(b.center, Vector2.up, 12f, ground);
            x[16] = (l.collider != null ? l.distance : 8f) / 8f;
            x[17] = (r.collider != null ? r.distance : 8f) / 8f;
            x[18] = (u.collider != null ? u.distance : 12f) / 12f;
            x[19] = Mathf.Min(CountEnemiesNear(p), 8) / 8f;
        }

        private int CountEnemiesNear(Vector2 p)
        {
            int n = Physics2D.OverlapCircle(p, 10f, new ContactFilter2D().NoFilter(), nearby);
            int count = 0;
            for (int i = 0; i < n; i++)
                if (nearby[i].attachedRigidbody != null && nearby[i].attachedRigidbody.TryGetComponent(out Stats s) && s.Team == Team.Enemy) count++;
            return count;
        }

        public void Predict(float[] x)
        {
            Layer(x, w.w1, w.b1, h1, true);
            Layer(h1, w.w2, w.b2, h2, true);
            Layer(h2, w.w3, w.b3, raw, false);

            float m = Mathf.Max(raw[0], Mathf.Max(raw[1], raw[2]));
            float a = Mathf.Exp(raw[0] - m), b = Mathf.Exp(raw[1] - m), c = Mathf.Exp(raw[2] - m);
            float sum = a + b + c;
            Toward = a / sum;
            Away = b / sum;
            Still = c / sum;
            Jump = Sigmoid(raw[3]);
            Kick = Sigmoid(raw[4]);
        }

        private static float Sigmoid(float v) => 1f / (1f + Mathf.Exp(-v));

        private static void Layer(float[] input, float[] weights, float[] bias, float[] output, bool relu)
        {
            int n = input.Length;
            for (int o = 0; o < output.Length; o++)
            {
                float s = bias[o];
                int row = o * n;
                for (int i = 0; i < n; i++) s += weights[row + i] * input[i];
                output[o] = relu && s < 0f ? 0f : s;
            }
        }
    }
}
