using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

namespace Drop
{
    public enum SurvivalState { Playing, BossClear, TimeClear, GameOver }

    // 制限時間、左右の主の巣、クリアとゲームオーバーの判定。時間・敵・主の強さは難易度の設定(DifficultyConfig)から読む
    // 左右の主を両方倒すと討伐クリア、時間切れまで生き残ると生存クリア。クリア中は R でやり直す
    public class SurvivalDirector : MonoBehaviour
    {
        [SerializeField] private StageGenerator stage;
        [SerializeField] private EnemySpawner spawner;
        // 左右の主はチームのボス(Enemy_Boss)に、見た目と名前だけを当てる
        [SerializeField] private Enemy_Boss bossPrefab;
        [SerializeField] private BossLair.Variant leftBoss = new BossLair.Variant
        {
            name = "Mycola the Sporebound", title = "Archmage of the Fungal Hollow", visualScale = 0.5f, light = new Color(0.4f, 1f, 0.8f),
        };
        [SerializeField] private BossLair.Variant rightBoss = new BossLair.Variant
        {
            name = "Ignas the Emberborn", title = "Archmage of the Ember Pits", visualScale = 0.5f, light = new Color(1f, 0.45f, 0.25f),
        };
        // 主が倒れたときに必ず 1 個落とすアイテムの候補
        [SerializeField] private GameObject[] bossDrops = Array.Empty<GameObject>();
        // 巣に入ってから、この距離(マス)だけ奥へ進むと戦いが始まる(入口の封印に挟まれないように)
        [SerializeField, Min(0f)] private float awakenDepth = 2.5f;

        private readonly List<BossLair> lairs = new List<BossLair>();
        private int bossesDefeated;
        private float savedTimeScale = 1f;
        private float timeLimit = 600f;

        public static SurvivalDirector Instance { get; private set; }
        public SurvivalState State { get; private set; } = SurvivalState.Playing;
        public float Elapsed { get; private set; }
        public float ElapsedMinutes => Elapsed / 60f;
        public float TimeLimit => timeLimit;
        public float Remaining => Mathf.Max(0f, timeLimit - Elapsed);
        public int Kills => (spawner != null ? spawner.Kills : 0) + bossesDefeated;
        public int BossCount => lairs.Count;
        public int BossesDefeated => bossesDefeated;
        public IReadOnlyList<BossLair> Bosses => lairs;
        public StageGenerator Stage => stage;

        public event Action<SurvivalState> OnStateChanged;

        private void Awake()
        {
            Instance = this;
            timeLimit = Mathf.Max(10f, DifficultyConfig.Current.timeLimitSeconds);
            // 敵の弾やとげは、暗い洞窟でも見えるよう光の影響を受けない材質にする
            Enemy_Hazard.Material = Lighting.Unlit;
            // このゲームでは学習しないので、ML-Agents の学習用の接続(エディタでは学習側を待って止まる)を作らない
            // この設定は Play のたびに既定(作る)に戻るので、学習用のシーンには影響しない
            Unity.MLAgents.CommunicatorFactory.Enabled = false;
            var _ = Unity.MLAgents.Academy.Instance;
        }

        private void Start()
        {
            var dropper = FindAnyObjectByType<ItemDropper>();
            if (dropper != null) dropper.ApplyConfig(DifficultyConfig.Current);
            CreateLair(leftBoss, stage.MinX, stage.LeftBossRoomEdge - awakenDepth, stage.LeftBossRoomEdge);
            CreateLair(rightBoss, stage.RightBossRoomEdge + awakenDepth, stage.MaxX, stage.RightBossRoomEdge);
            var player = PlayerController.Current;
            if (player != null) player.Stats.OnDied += () => SetState(SurvivalState.GameOver);
        }

        private void CreateLair(BossLair.Variant look, float min, float max, float gate)
        {
            var go = new GameObject("Lair " + look.name);
            var lair = go.AddComponent<BossLair>();
            float centerX = gate < 0f ? (stage.MinX + gate) / 2f : (gate + stage.MaxX) / 2f;
            lair.Setup(bossPrefab, look, this, bossDrops, min, max, gate, stage.StandingPoint(centerX, 1.5f));
            lair.OnDefeated += HandleBossDefeated;
            lairs.Add(lair);
        }

        private void HandleBossDefeated(BossLair lair)
        {
            bossesDefeated++;
            if (bossesDefeated >= lairs.Count && State == SurvivalState.Playing) Clear(SurvivalState.BossClear);
        }

        private void Update()
        {
            if (State == SurvivalState.Playing)
            {
                Elapsed += Time.deltaTime;
                if (Elapsed >= timeLimit) Clear(SurvivalState.TimeClear);
                return;
            }
            // ゲームオーバーのやり直しは GameManager が受け持つ
            if (State != SurvivalState.GameOver && Keyboard.current != null && Keyboard.current.rKey.wasPressedThisFrame) Restart();
        }

        private void Clear(SurvivalState result)
        {
            var player = PlayerController.Current;
            if (player != null) player.Stats.KeepInvincible = true;
            savedTimeScale = Time.timeScale;
            Time.timeScale = 0f;
            SetState(result);
        }

        private void SetState(SurvivalState next)
        {
            if (State != SurvivalState.Playing) return;
            State = next;
            OnStateChanged?.Invoke(next);
        }

        private void Restart()
        {
            int index = SceneManager.GetActiveScene().buildIndex;
            if (index < 0)
            {
                Debug.LogWarning("このシーンは Build Settings に入っていないので、やり直せません");
                return;
            }
            Time.timeScale = 1f;
            SceneManager.LoadScene(index);
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
            if (State == SurvivalState.BossClear || State == SurvivalState.TimeClear) Time.timeScale = savedTimeScale > 0f ? savedTimeScale : 1f;
        }
    }
}
