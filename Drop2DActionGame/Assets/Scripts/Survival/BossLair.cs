using System;
using UnityEngine;
using Random = UnityEngine.Random;

namespace Drop
{
    // 左右の主の巣。プレイヤーが入ると入口を魔法の封印でふさぎ、主(Enemy_Boss)を呼び出す
    // 主は戦いが始まったときの経過時間で強くなる(難易度の設定の boss)。倒すと封印が解け、レア度の高いアイテムを必ず落とす
    public class BossLair : MonoBehaviour
    {
        public enum LairState { Dormant, Fighting, Defeated }

        // 主の見た目と名前
        [Serializable]
        public struct Variant
        {
            public string name;
            public string title;
            public Sprite sprite;
            // 絵の大きさの倍率(主は体を 2 倍にするので、64 ピクセルの絵なら 0.5)
            public float visualScale;
            // まとう光の色(ミニマップの印や封印の色にも使う)
            public Color light;
        }

        private Enemy_Boss prefab;
        private Variant variant;
        private SurvivalDirector director;
        private GameObject[] drops;
        private float minX, maxX, gateX;
        private Vector3 home;
        private Enemy_Boss boss;
        private Stats bossStats;
        private GameObject seal;

        public string DisplayName => variant.name;
        public string Title => variant.title;
        public Color LightColor => variant.light;
        public LairState State { get; private set; }
        public bool InBattle => State == LairState.Fighting;
        public bool Defeated => State == LairState.Defeated;
        // 戦いが始まるまでは null
        public Stats Stats => bossStats;
        // 主がいれば主の位置、いなければ巣の真ん中
        public Vector3 Position => boss != null ? boss.transform.position : home;
        public float MinX => minX;
        public float MaxX => maxX;

        public event Action<BossLair> OnAwakened;
        public event Action<BossLair> OnDefeated;

        // gateX は巣の入口(地形との境目)。主は巣の真ん中に現れる
        public void Setup(Enemy_Boss bossPrefab, Variant look, SurvivalDirector owner, GameObject[] bossDrops, float lairMinX, float lairMaxX, float gate, Vector3 center)
        {
            prefab = bossPrefab;
            variant = look;
            director = owner;
            drops = bossDrops;
            minX = lairMinX;
            maxX = lairMaxX;
            gateX = gate;
            home = center;
            transform.position = center;
            // 戦う前からミニマップに巣の場所を出す
            var marker = gameObject.AddComponent<MinimapMarker>();
            marker.Color = variant.light;
            marker.Size = new Vector2(12f, 12f);
        }

        private void Update()
        {
            if (State != LairState.Dormant || director == null || director.State != SurvivalState.Playing) return;
            var player = PlayerController.Current;
            if (player == null || player.Stats.IsDead) return;
            float x = player.transform.position.x;
            if (x >= minX && x <= maxX) Awaken();
        }

        private void Awaken()
        {
            if (prefab == null) return;
            State = LairState.Fighting;
            Seal(true);

            // Awake の前に見た目を差し替えたいので、非アクティブの親の下に作ってから出す
            var holder = new GameObject("BossHolder");
            holder.SetActive(false);
            boss = Instantiate(prefab, home, Quaternion.identity, holder.transform);
            boss.name = "Boss " + variant.name;
            boss.ShowHealthBar = false;
            boss.gameObject.tag = "Enemy";
            EnemySpawner.ApplySkin(boss.gameObject, variant.sprite, variant.visualScale);
            var config = DifficultyConfig.Current.boss;
            var reward = boss.gameObject.AddComponent<ExperienceReward>();
            reward.BaseAmount = config.exp;
            boss.gameObject.AddComponent<EnemyWobble>();
            Lighting.PointLight(boss.transform, new Vector3(0f, 0.2f, 0f), variant.light, 1.1f, 4.5f, 0.6f);
            boss.transform.SetParent(transform.parent, true);
            Destroy(holder);

            // 主の Awake で HP は bossHP になっている。そこから設定の強さへ合わせる
            bossStats = boss.GetComponent<Stats>();
            float t = Mathf.Max(0f, director.ElapsedMinutes);
            float hp = config.hp * (1f + config.hpPerMinute * t);
            float attack = config.attack + config.attackPerMinute * t;
            bossStats.AddModifier(StatType.MaxHP, ModifierKind.Add, hp - bossStats.MaxHP);
            bossStats.AddModifier(StatType.Attack, ModifierKind.Add, attack - bossStats.Attack);
            bossStats.AddModifier(StatType.Defense, ModifierKind.Add, config.defense - bossStats.Defense);
            bossStats.Heal(bossStats.MaxHP);
            bossStats.OnDied += HandleDied;

            Fx.Burst(home, variant.light, 40, 7f, 0.16f, 0.9f);
            CameraShake.Shake(0.4f);
            OnAwakened?.Invoke(this);
        }

        private void HandleDied()
        {
            if (State != LairState.Fighting) return;
            State = LairState.Defeated;
            Seal(false);
            DropReward(boss != null ? boss.transform.position : home);
            OnDefeated?.Invoke(this);
        }

        // 必ず 1 個落とす。レア度は運で抽選し、設定の最低のレア度より低ければ引き上げる
        private void DropReward(Vector3 position)
        {
            if (drops == null || drops.Length == 0) return;
            var prefabToDrop = drops[Random.Range(0, drops.Length)];
            if (prefabToDrop == null) return;
            var item = Instantiate(prefabToDrop, position, Quaternion.identity);
            if (item.TryGetComponent(out ItemRarityAura aura))
            {
                var min = (ItemRarity)Mathf.Clamp(DifficultyConfig.Current.boss.minDropRarity, 0, (int)ItemRarity.Legendary);
                var rolled = ItemRarityTable.RollForPlayer();
                aura.FixRarity(rolled < min ? min : rolled);
            }
            DropScatter.Launch(item, new Vector2(5f, 8f), 0.8f);
        }

        // 入口をふさぐ光る封印。プレイヤーも敵も通れない(地形ではないので、蹴りでは壊れない)
        private void Seal(bool on)
        {
            if (!on)
            {
                if (seal != null)
                {
                    Fx.Burst(seal.transform.position, variant.light, 24, 5f, 0.14f, 0.7f);
                    Destroy(seal);
                }
                seal = null;
                return;
            }
            if (seal != null) return;
            // 床から天井まで(天井が見つからなければ 26 マス)
            var floor = director.Stage.StandingPoint(gateX, 0f);
            float height = 26f;
            var ceiling = Physics2D.Raycast(new Vector2(gateX, floor.y + 0.5f), Vector2.up, 40f, LayerMask.GetMask("Ground"));
            if (ceiling.collider != null) height = ceiling.distance + 0.5f;
            seal = new GameObject("LairSeal");
            seal.transform.position = new Vector3(gateX, floor.y + height / 2f, 0f);
            int ground = LayerMask.NameToLayer("Ground");
            if (ground >= 0) seal.layer = ground;
            var col = seal.AddComponent<BoxCollider2D>();
            col.size = new Vector2(0.6f, height);
            // 光る柱の絵は子に置く(当たり判定は拡大しない)
            var glow = new GameObject("Glow");
            glow.transform.SetParent(seal.transform, false);
            glow.transform.localScale = new Vector3(0.35f, height, 1f);
            var sr = glow.AddComponent<SpriteRenderer>();
            sr.sprite = Lighting.WhitePixel;
            sr.sharedMaterial = Lighting.Unlit;
            sr.color = new Color(variant.light.r, variant.light.g, variant.light.b, 0.55f);
            sr.sortingOrder = 6;
            glow.AddComponent<SealFlicker>();
            Lighting.PointLight(seal.transform, Vector3.zero, variant.light, 0.9f, 4f, 0.5f);
            Fx.Burst(seal.transform.position, variant.light, 30, 6f, 0.14f, 0.8f);
        }

        private void OnDestroy()
        {
            if (seal != null) Destroy(seal);
        }
    }
}
