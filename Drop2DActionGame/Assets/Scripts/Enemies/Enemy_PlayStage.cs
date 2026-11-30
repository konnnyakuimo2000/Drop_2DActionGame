using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using UnityEngine.Tilemaps;

namespace Drop
{
    // 記録用のステージ: StageGenerator(洞窟)で広い地形を自動生成し、本物のプレイヤーと敵を置く。敵は全滅したら次の群れが出る
    // 地形は Awake で作る(StageGenerator の欄は private なのでコードから設定する)。シード値を 0 にすると毎回ちがう地形
    //  log: 操作と状況の記録(Enemy_PlayLogger → ML/Logs)。敵がプレイヤーの癖を学習するための元データ
    //  balanceLog: バランス調整用の記録(Enemy_BalanceLogger → ML/BalanceLogs)。経験値・アイテム・倒した数
    //  economy: アイテムを地形に置き、敵が経験値の玉とアイテムを落とすようにする(バランス調整用)
    //  noDeath: 体力が 2 以下になったら全回復して死なないようにする(GameManager は死ぬと復帰できないため)
    [DefaultExecutionOrder(-200)]
    public class Enemy_PlayStage : MonoBehaviour
    {
        [SerializeField] private GameObject playerPrefab;
        [SerializeField] private GameObject hudPrefab;
        [SerializeField] private GameObject[] enemies;
        [SerializeField] private int seed;
        // 左右の長さ(マス)。広すぎると敵に会うまでが長く、戦闘の記録が少なくなる
        [SerializeField, Min(20)] private int terrainWidth = 60;
        [SerializeField, Min(16)] private int bossRoomWidth = 16;
        [SerializeField] private int enemyCount = 8;
        [SerializeField] private float respawnDelay = 3f;
        [SerializeField] private bool log = true;
        [SerializeField] private bool balanceLog;
        [SerializeField] private bool economy;
        [SerializeField] private bool noDeath = true;
        [Header("economy 用")]
        [SerializeField] private ExperienceOrb orbPrefab;
        [SerializeField] private GameObject[] itemPrefabs;
        [SerializeField, Range(0f, 1f)] private float dropChance = 0.3f;
        [SerializeField, Min(0f)] private float experiencePerEnemy = 1f;

        private readonly List<GameObject> alive = new List<GameObject>();
        private StageGenerator stage;
        private Enemy_BalanceLogger balance;
        private float waveTimer;
        private int revivals;

        private static int Layer(string name) => Mathf.Max(0, LayerMask.NameToLayer(name));

        // 生成器の欄は private。版が変わって無くなった欄は無視する
        private static void Set(object target, string field, object value) =>
            target.GetType().GetField(field, BindingFlags.NonPublic | BindingFlags.Instance)?.SetValue(target, value);

        private void Awake()
        {
            if (hudPrefab != null) Instantiate(hudPrefab);
            // 洞窟は暗いので、プレイヤーと敵に小さな光をつけて見えるようにする
            var player = Instantiate(playerPrefab);
            Lighting.PointLight(player.transform, new Vector3(0f, 0.5f, 0f), new Color(1f, 0.95f, 0.85f), 1.2f, 10f, 1f);
            if (noDeath) KeepAlive(player.GetComponent<PlayerController>().Stats);

            BuildStage();
            if (economy) BuildDropper();
            if (log) gameObject.AddComponent<Enemy_PlayLogger>().Begin(stage.Seed, () => alive);
            if (balanceLog)
            {
                balance = gameObject.AddComponent<Enemy_BalanceLogger>();
                balance.Begin(stage.Seed, () => alive.Count);
            }
            SpawnWave();
        }

        private void Start() => balance?.LogPlacedItems();

        // 体力が 2 以下になったら全回復する。死亡の扱いにならない(死ぬと復帰できない作りのため)
        private void KeepAlive(Stats stats)
        {
            stats.OnHPChanged += (hp, max) =>
            {
                if (hp > 2f || hp >= max) return;
                revivals++;
                stats.Heal(max);
            };
        }

        private void BuildStage()
        {
            var grid = new GameObject("Grid");
            grid.AddComponent<Grid>();
            var ground = new GameObject("Ground") { layer = Layer("Ground") };
            ground.transform.SetParent(grid.transform, false);
            var tilemap = ground.AddComponent<Tilemap>();
            // 描画は光を受ける素材にする(コードで作ると光を受けない素材になるため)
            var renderer = ground.AddComponent<TilemapRenderer>();
            var lit = Shader.Find("Universal Render Pipeline/2D/Sprite-Lit-Default");
            if (lit != null) renderer.sharedMaterial = new Material(lit);
            ground.AddComponent<CompositeCollider2D>();
            ground.GetComponent<Rigidbody2D>().bodyType = RigidbodyType2D.Static;
            ground.AddComponent<TilemapCollider2D>().compositeOperation = Collider2D.CompositeOperation.Merge;

            // 欄を設定してから有効にして、Awake で生成する(Awake はプレイヤーも真ん中へ移す)
            var go = new GameObject("StageGenerator");
            go.SetActive(false);
            stage = go.AddComponent<StageGenerator>();
            Set(stage, "tilemap", tilemap);
            // 画面なしのテスト起動(-nopixel)では、ドット描画の別スレッドを使わない
            if (System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-nopixel") >= 0) Set(stage, "pixelArt", false);
            Set(stage, "terrainWidth", terrainWidth);
            Set(stage, "bossRoomWidth", bossRoomWidth);
            Set(stage, "seed", seed != 0 ? seed : Random.Range(1, int.MaxValue));
            if (economy) Set(stage, "itemPrefabs", itemPrefabs);
            go.SetActive(true);
            // 洞窟ごとの明るさと色、漂う粒
            gameObject.AddComponent<WorldAtmosphere>();
        }

        // 敵を倒したとき、経験値の玉とアイテムを落とす仕組み(ItemDropper の欄は private なのでコードから設定する)
        private void BuildDropper()
        {
            var go = new GameObject("ItemDropper");
            var dropper = go.AddComponent<ItemDropper>();
            var entryType = typeof(ItemDropper).GetNestedType("Entry", BindingFlags.NonPublic);
            var entries = System.Array.CreateInstance(entryType, itemPrefabs.Length);
            for (int i = 0; i < itemPrefabs.Length; i++)
            {
                object entry = System.Activator.CreateInstance(entryType);
                entryType.GetField("prefab").SetValue(entry, itemPrefabs[i]);
                entryType.GetField("weight").SetValue(entry, 1f);
                entries.SetValue(entry, i);
            }
            Set(dropper, "items", entries);
            Set(dropper, "experienceOrb", orbPrefab);
            Set(dropper, "dropChance", dropChance);
            Set(dropper, "experiencePerEnemy", experiencePerEnemy);
        }

        private void SpawnWave()
        {
            for (int i = 0; i < enemyCount; i++)
            {
                // 中央の安全地帯をよけて、左右の地形のどこかに置く
                float x = Random.Range(16f, stage.RightBossRoomEdge - 3f) * (Random.value < 0.5f ? -1f : 1f);
                var enemy = Instantiate(enemies[Random.Range(0, enemies.Length)], stage.StandingPoint(x, 1f), Quaternion.identity);
                Lighting.PointLight(enemy.transform, Vector3.zero, new Color(1f, 0.6f, 0.5f), 0.8f, 4f);
                balance?.Watch(enemy);
                alive.Add(enemy);
            }
        }

        private void Update()
        {
            alive.RemoveAll(e => e == null);
            if (alive.Count > 0) { waveTimer = respawnDelay; return; }
            waveTimer -= Time.deltaTime;
            if (waveTimer <= 0f) SpawnWave();
        }

        private void OnGUI()
        {
            var style = new GUIStyle(GUI.skin.label) { fontSize = 16 };
            string rec = (log ? " 動き記録" : "") + (balanceLog ? " バランス記録" : "") + (economy ? " 経済ON" : "");
            GUI.Label(new Rect(10, 50, 900, 30), $"地形シード: {stage.Seed}   敵: {alive.Count}   回復発動: {revivals}{rec}", style);
        }
    }
}
