using UnityEngine;

namespace Drop
{
    // オンライン学習する敵: 戦いながらプレイヤーの癖を覚える(距離と空中かどうか別に「近づく・離れる・止まる」「ジャンプする」の頻度)
    // 覚えた癖でプレイヤーの動きを予測して先回りする。先読みの探索は Enemy_Cheater と同じ
    // 古い記録は徐々に薄れるので、プレイヤーが戦法を変えると追従する。学習結果は保存しない(起動ごとにゼロから)
    public class Enemy_Online : Enemy_Cheater
    {
        // 距離 5 段階 × 空中か 2 通り
        private const int States = 5 * 2;
        private static readonly float[] DistEdges = { 1.5f, 3f, 5f, 8f };

        [SerializeField] private float sampleInterval = 0.05f;
        [SerializeField] private float memory = 0.98f;
        // 事前の記録から作った癖の表(Habits/player_habits.json)。無ければゼロから学ぶ
        [SerializeField] private TextAsset habits;
        // プレイログから学習したニューラルネット(Habits/player_model.json)。あれば、癖の表よりこちらを先に使う
        [SerializeField] private TextAsset playerModel;

        [System.Serializable] private class Prior { public float[] move; public float[] jump; }

        // move: 0 近づく / 1 離れる / 2 止まる、jump: 0 しない / 1 する
        private readonly float[,] move = new float[States, 3];
        private readonly float[,] jump = new float[States, 2];
        private Enemy_PlayerModel model;
        private readonly float[] features = new float[Enemy_PlayerModel.Inputs];
        private float playerSpeed = 7f;
        private float timer;
        private int prevState = -1;
        private bool prevRising;

        protected override void Awake()
        {
            base.Awake();
            for (int s = 0; s < States; s++)
            {
                for (int a = 0; a < 3; a++) move[s, a] = 1f;
                for (int a = 0; a < 2; a++) jump[s, a] = 1f;
            }
            LoadPrior();
            model = Enemy_PlayerModel.Load(playerModel);
        }

        // 事前の記録(プレイログ)の集計を、最初の癖として足す
        private void LoadPrior()
        {
            if (habits == null) return;
            var prior = JsonUtility.FromJson<Prior>(habits.text);
            if (prior?.move == null || prior.move.Length != States * 3 || prior.jump.Length != States * 2) return;
            for (int s = 0; s < States; s++)
            {
                for (int a = 0; a < 3; a++) move[s, a] += prior.move[s * 3 + a];
                for (int a = 0; a < 2; a++) jump[s, a] += prior.jump[s * 2 + a];
            }
        }

        private void Update()
        {
            var player = PlayerController.Current;
            if (player == null || playerRb == null || !Aware) return;

            timer -= Time.deltaTime;
            if (timer > 0f) return;
            timer = sampleInterval;

            if (model != null)
            {
                model.Features(player, rb, features);
                model.Predict(features);
            }

            Vector2 v = playerRb.linearVelocity;
            float dx = player.transform.position.x - transform.position.x;
            if (Mathf.Abs(v.x) > 1f) playerSpeed = Mathf.Max(Mathf.Abs(v.x), playerSpeed * 0.999f);

            // 直前の状況で、プレイヤーが実際に何をしたかを記録する
            bool rising = v.y > 3f;
            if (prevState >= 0)
            {
                int m = Mathf.Abs(v.x) < 1f ? 2 : Mathf.Sign(v.x) == -Mathf.Sign(dx) ? 0 : 1;
                for (int a = 0; a < 3; a++) move[prevState, a] *= memory;
                for (int a = 0; a < 2; a++) jump[prevState, a] *= memory;
                move[prevState, m] += 1f;
                jump[prevState, rising && !prevRising ? 1 : 0] += 1f;
            }
            prevRising = rising;
            prevState = StateOf(new Vector2(player.transform.position.x, player.transform.position.y), transform.position, v.y);
        }

        private static int StateOf(Vector2 player, Vector2 enemy, float playerVy)
        {
            float dist = Mathf.Abs(player.x - enemy.x);
            int d = 0;
            foreach (float edge in DistEdges) if (dist > edge) d++;
            return d * 2 + (Mathf.Abs(playerVy) > 1f ? 1 : 0);
        }

        // 覚えた癖から期待される横速度。記録が少ないうちは現在の速度のまま
        protected override float PredictPlayerVx(float currentVx, Vector2 player, Vector2 enemy)
        {
            int s = StateOf(player, enemy, 0f);
            float total = move[s, 0] + move[s, 1] + move[s, 2];
            float toward = -Mathf.Sign(player.x - enemy.x);
            float habit = ((move[s, 0] - move[s, 1]) / total) * toward * playerSpeed;
            float confidence = total / (total + 4f);
            float table = Mathf.Lerp(currentVx, habit, confidence);
            if (model == null) return table;
            // ネットワークの予測(近づく確率 - 離れる確率)を主にして、戦いながら覚えた癖の表を少し混ぜる
            float net = (model.Toward - model.Away) * toward * playerSpeed;
            return Mathf.Lerp(net, table, 0.35f);
        }

        // その状況でジャンプする確率が高ければ、最初にジャンプすると予測する
        protected override bool PredictPlayerJump(Vector2 player, Vector2 enemy)
        {
            int s = StateOf(player, enemy, 0f);
            float table = jump[s, 1] / (jump[s, 0] + jump[s, 1]);
            return (model != null ? Mathf.Max(model.Jump * 0.6f, table) : table) > 0.2f;
        }

        // 蹴りやすいと予測されているほど、空中のプレイヤーの斜め下を強く避ける
        protected override float DiveRisk => model != null ? 0.6f + 2.5f * model.Kick : 1f;
    }
}
