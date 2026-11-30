using System;
using System.Collections.Generic;
using UnityEngine;
using Random = UnityEngine.Random;

namespace Drop
{
    // 画面の左右のすぐ外から、経過時間に応じて敵を出す。出し方と強さは難易度の設定(DifficultyConfig)から読む
    // 敵はチームの敵のプレハブ(Prefabs/Enemies)をそのまま使い、出す前に見た目をドット絵に差し替える
    public class EnemySpawner : MonoBehaviour
    {
        // 設定の id と、プレハブ・見た目の対応
        [Serializable]
        public class EnemyType
        {
            public string id;
            public GameObject prefab;
            public Sprite skin;
            // 絵の大きさの倍率(32 ピクセルの絵なら 1)
            public float visualScale = 1f;
            public float spawnHeight;
        }

        [SerializeField] private StageGenerator stage;
        [SerializeField] private SurvivalDirector director;
        [SerializeField] private Transform enemiesParent;
        [SerializeField] private EnemyType[] types = Array.Empty<EnemyType>();
        // 画面の端からどれだけ外に出すか(マス)
        [SerializeField, Min(0f)] private float offscreenMargin = 2f;
        // ボスの巣の入口から中央側へ、出現させない幅(マス)
        [SerializeField] private float gateInset = 1f;
        // 敵がまとうかすかな光(暗い洞窟でも姿が分かるように)。左右で色を変える
        [SerializeField] private Color leftGlow = new Color(0.4f, 1f, 0.85f);
        [SerializeField] private Color rightGlow = new Color(1f, 0.55f, 0.25f);
        [SerializeField] private float glowIntensity = 0.5f;
        [SerializeField] private float glowRadius = 2.4f;

        private readonly List<(Stats stats, string id)> alive = new List<(Stats, string)>();
        private readonly Dictionary<string, EnemyType> byId = new Dictionary<string, EnemyType>();
        private EnemyDeathWatcher watcher;
        private GameObject holder;
        private float timer;

        public int Alive => alive.Count;
        // 倒した敵の数(主を除く。分裂した敵なども数える)
        public int Kills { get; private set; }
        // 今の段階(設定の phases の番号)。段階が上がると HUD が知らせる
        public int PhaseIndex { get; private set; }

        private void Awake()
        {
            foreach (var t in types)
                if (t != null && t.prefab != null && !string.IsNullOrEmpty(t.id)) byId[t.id] = t;
            watcher = new EnemyDeathWatcher(HandleEnemyDied);
            // ここに作った敵は Awake が呼ばれない。見た目を差し替えてから出す
            holder = new GameObject("SpawnHolder");
            holder.SetActive(false);
            holder.transform.SetParent(transform, false);
        }

        // 学習済みモデルで動く敵は、最初に出たときにモデルを読み込んで少し止まるので、始めに画面の外で一度動かしておく
        private void Start()
        {
            foreach (var t in types)
            {
                if (t == null || t.prefab == null || t.prefab.GetComponent<Unity.MLAgents.Agent>() == null) continue;
                var warm = Instantiate(t.prefab, new Vector3(0f, -1000f, 0f), Quaternion.identity);
                warm.name = "Warmup " + t.id;
                Destroy(warm, 0.5f);
            }
        }

        private void OnDisable() => watcher?.Clear();

        private void HandleEnemyDied(Stats enemy)
        {
            // 主は SurvivalDirector が数える
            if (enemy.GetComponent<Enemy_Boss>() != null) return;
            Kills++;
        }

        private void Update()
        {
            watcher.Tick(Time.deltaTime);
            if (director == null || director.State != SurvivalState.Playing) return;
            alive.RemoveAll(a => a.stats == null || a.stats.IsDead);
            var config = DifficultyConfig.Current;
            if (director.Elapsed < config.startDelaySeconds) return;

            var phase = config.PhaseAt(director.ElapsedMinutes, out int index);
            if (index >= 0) PhaseIndex = index;
            if (phase == null || phase.spawn == null || phase.spawn.Length == 0) return;
            timer += Time.deltaTime;
            if (timer < Mathf.Max(0.1f, phase.interval)) return;
            timer = 0f;

            for (int side = -1; side <= 1; side += 2)
            {
                if (!TryGetSpawnX(side, out float x)) continue;
                int count = Random.Range(phase.minCount, Mathf.Max(phase.minCount, phase.maxCount) + 1);
                // 複数出すときは、さらに外側へ並べる
                for (int i = 0; i < count && alive.Count < config.maxAlive; i++)
                {
                    var type = Pick(phase, config);
                    if (type == null) break;
                    // 光の色は、画面のどちら側かではなく、出す場所(中央より左か右か)で決める
                    float sx = x + side * i * 0.8f;
                    Spawn(type, stage.StandingPoint(sx, 0.6f), sx < 0f ? -1 : 1);
                }
            }
        }

        // 画面の左右の端から offscreenMargin だけ外。ボスの巣には出さない
        // 画面の外に出せる場所が残っていない側(巣の近く)は false
        private bool TryGetSpawnX(int side, out float x)
        {
            float min = stage.LeftBossRoomEdge + gateInset;
            float max = stage.RightBossRoomEdge - gateInset;
            var cam = Camera.main;
            if (cam == null)
            {
                x = side < 0 ? min : max;
                return true;
            }
            float halfWidth = cam.orthographicSize * cam.aspect;
            x = cam.transform.position.x + side * (halfWidth + offscreenMargin);
            return x >= min && x <= max;
        }

        // 出せる種類から、weight の比で選ぶ。同時にいる数の上限に達した種類は除く
        private EnemyType Pick(DifficultyConfig.SpawnPhase phase, DifficultyConfig config)
        {
            float total = 0f;
            foreach (var w in phase.spawn)
                if (Allowed(w, config)) total += w.weight;
            if (total <= 0f) return null;
            float pick = Random.value * total;
            foreach (var w in phase.spawn)
            {
                if (!Allowed(w, config)) continue;
                pick -= w.weight;
                if (pick < 0f) return byId[w.id];
            }
            return null;
        }

        private bool Allowed(DifficultyConfig.SpawnWeight w, DifficultyConfig config)
        {
            if (w == null || w.weight <= 0f || string.IsNullOrEmpty(w.id) || !byId.ContainsKey(w.id)) return false;
            var tuning = config.Enemy(w.id);
            if (tuning == null || tuning.maxAlive <= 0) return true;
            int count = 0;
            foreach (var a in alive)
                if (a.id == w.id) count++;
            return count < tuning.maxAlive;
        }

        // 1 体出す。見た目の差し替え → 出現(ここで Awake) → 経過時間で強化 の順
        public GameObject Spawn(EnemyType type, Vector3 position, int side)
        {
            var enemy = Instantiate(type.prefab, position + Vector3.up * type.spawnHeight, Quaternion.identity, holder.transform);
            enemy.name = type.prefab.name;
            enemy.tag = "Enemy";
            ApplySkin(enemy, type.skin, type.visualScale);
            var tuning = DifficultyConfig.Current.Enemy(type.id);
            enemy.transform.localScale *= Mathf.Max(0.1f, DifficultyConfig.Current.scaling.sizeScale * (tuning != null ? tuning.size : 1f));
            if (!enemy.TryGetComponent(out ExperienceReward reward)) reward = enemy.AddComponent<ExperienceReward>();
            reward.BaseAmount = tuning != null ? tuning.exp : 1f;
            if (!enemy.TryGetComponent(out EnemyWobble _)) enemy.AddComponent<EnemyWobble>();
            if (glowIntensity > 0f) Lighting.PointLight(enemy.transform, new Vector3(0f, 0.1f, 0f), side < 0 ? leftGlow : rightGlow, glowIntensity, glowRadius, 0.3f);
            enemy.transform.SetParent(enemiesParent, true);
            ApplyScaling(enemy, tuning, director != null ? director.ElapsedMinutes : 0f);
            if (enemy.TryGetComponent(out Stats stats)) alive.Add((stats, type.id));
            return enemy;
        }

        // 種類ごとの倍率と、経過時間 t(分)による強化を当て、HP を満タンにする
        public static void ApplyScaling(GameObject enemy, DifficultyConfig.EnemyTuning tuning, float minutes)
        {
            if (!enemy.TryGetComponent(out Stats stats)) return;
            var s = DifficultyConfig.Current.scaling;
            float t = Mathf.Max(0f, minutes);
            float hp = tuning != null ? tuning.hp : 1f;
            float attack = tuning != null ? tuning.attack : 1f;
            float speed = tuning != null ? tuning.speed : 1f;
            stats.AddModifier(StatType.MaxHP, ModifierKind.Multiply, hp * s.hpMultiplier * (1f + s.hpPerMinute * t + s.hpPerMinuteSq * t * t));
            stats.AddModifier(StatType.Attack, ModifierKind.Add, s.attackPerMinute * t + s.attackPerMinuteSq * t * t);
            float attackScale = attack * s.attackMultiplier;
            if (!Mathf.Approximately(attackScale, 1f)) stats.AddModifier(StatType.Attack, ModifierKind.Multiply, attackScale);
            stats.AddModifier(StatType.Defense, ModifierKind.Add, s.defensePerMinute * t + s.defensePerMinuteSq * t * t);
            stats.AddModifier(StatType.MoveSpeed, ModifierKind.Multiply, speed * Mathf.Min(1f + s.speedPerMinute * t, Mathf.Max(1f, s.maxSpeedMultiplier)));
            stats.Heal(stats.MaxHP);
            if (enemy.TryGetComponent(out ExperienceReward reward)) reward.Multiplier = 1f + s.expPerMinute * t;
        }

        // 敵の見た目(子の Visual の絵)をドット絵に差し替える。敵は Awake で元の色を覚えるので、Awake の前に呼ぶ
        public static void ApplySkin(GameObject enemy, Sprite sprite, float visualScale)
        {
            if (sprite == null) return;
            var visual = enemy.transform.Find("Visual");
            var sr = visual != null ? visual.GetComponent<SpriteRenderer>() : enemy.GetComponentInChildren<SpriteRenderer>();
            if (sr == null) return;
            sr.sprite = sprite;
            sr.color = Color.white;
            sr.drawMode = SpriteDrawMode.Simple;
            if (visualScale > 0f) sr.transform.localScale = Vector3.one * visualScale;
        }
    }
}
