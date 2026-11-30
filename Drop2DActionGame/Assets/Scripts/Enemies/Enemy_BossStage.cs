using UnityEngine;
using UnityEngine.InputSystem;

namespace Drop
{
    // ボス戦の調整用サンドボックス: 平らな部屋に、ボスだけを出す。ボスの切り替え・出し直し・段階の指定・無敵と回復ができる
    //  1: 氷のボス / 2: 炎のボス(出し直し)  F: 今のボスを出し直す
    //  Z / X / C: ボスの体力を 100% / 60% / 30% にして、第 1 / 2 / 3 段階へ  B: ボスの体力を全回復
    //  G: プレイヤーの無敵の切り替え  H: プレイヤーの体力を回復
    public class Enemy_BossStage : MonoBehaviour
    {
        [SerializeField] private GameObject playerPrefab;
        [SerializeField] private GameObject hudPrefab;
        [SerializeField] private GameObject bossPrefab;
        // 本番(BossLair)と同じ見た目。氷=菌糸の洞の主、炎=熾火の坑道の主
        [SerializeField] private Sprite iceSkin;
        [SerializeField] private Sprite fireSkin;
        [SerializeField] private float skinScale = 0.5f;
        [SerializeField] private float roomWidth = 44f;

        private static Sprite square;
        private PlayerController player;
        private Enemy_Boss boss;
        private Transform holder;
        private BossStyle current = BossStyle.Ice;
        private bool god;

        private void Awake()
        {
            if (hudPrefab != null) Instantiate(hudPrefab);
            var go = Instantiate(playerPrefab);
            player = go.GetComponent<PlayerController>();
            BuildRoom();
            // 出してから見た目を差し替えられるよう、非アクティブな入れ物を用意する
            holder = new GameObject("BossHolder").transform;
            holder.gameObject.SetActive(false);
            // 死なないようにする(死ぬと復帰できない作りのため)
            player.Stats.OnHPChanged += (hp, max) =>
            {
                if (hp > 2f || hp >= max) return;
                player.Stats.Heal(max);
            };
        }

        private void Start()
        {
            player.Respawn(new Vector3(transform.position.x - roomWidth / 2f + 6f, 2f, 0f));
            SpawnBoss(current);
        }

        private static Sprite Square()
        {
            if (square == null)
            {
                var tex = new Texture2D(1, 1);
                tex.SetPixel(0, 0, Color.white);
                tex.Apply();
                square = Sprite.Create(tex, new Rect(0, 0, 1, 1), new Vector2(0.5f, 0.5f), 1f);
            }
            return square;
        }

        private void Block(string name, Vector2 center, Vector2 size, Color color)
        {
            var go = new GameObject(name) { layer = Mathf.Max(0, LayerMask.NameToLayer("Ground")) };
            go.transform.SetParent(transform, false);
            go.transform.position = center;
            go.transform.localScale = size;
            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = Square();
            sr.color = color;
            go.AddComponent<BoxCollider2D>().size = Vector2.one;
        }

        private void BuildRoom()
        {
            Vector2 c = transform.position;
            var wall = new Color(0.22f, 0.22f, 0.28f);
            Block("Floor", c + new Vector2(0f, -0.5f), new Vector2(roomWidth + 2f, 1f), new Color(0.32f, 0.32f, 0.38f));
            Block("WallL", c + new Vector2(-roomWidth / 2f - 0.5f, 9f), new Vector2(1f, 20f), wall);
            Block("WallR", c + new Vector2(roomWidth / 2f + 0.5f, 9f), new Vector2(1f, 20f), wall);
            Block("Ceiling", c + new Vector2(0f, 19.5f), new Vector2(roomWidth + 2f, 1f), wall);
            Block("PlatformL", c + new Vector2(-12f, 4f), new Vector2(7f, 0.5f), new Color(0.42f, 0.42f, 0.48f));
            Block("PlatformR", c + new Vector2(12f, 4f), new Vector2(7f, 0.5f), new Color(0.42f, 0.42f, 0.48f));
        }

        private void SpawnBoss(BossStyle style)
        {
            current = style;
            if (boss != null) Destroy(boss.gameObject);
            foreach (var h in FindObjectsByType<Enemy_Hazard>(FindObjectsSortMode.None)) Destroy(h.gameObject);

            var pos = new Vector3(transform.position.x + roomWidth / 2f - 10f, 1.5f, 0f);
            var obj = Instantiate(bossPrefab, pos, Quaternion.identity, holder);
            obj.name = style == BossStyle.Ice ? "Boss Ice" : "Boss Fire";
            boss = obj.GetComponent<Enemy_Boss>();
            boss.Style = style;
            EnemySpawner.ApplySkin(obj, style == BossStyle.Ice ? iceSkin : fireSkin, skinScale);
            // 入れ物から出すと有効になり、Awake が呼ばれる(見た目の差し替えのあと)
            obj.transform.SetParent(null, true);
        }

        private void Update()
        {
            var k = Keyboard.current;
            if (k == null) return;
            if (k.digit1Key.wasPressedThisFrame) SpawnBoss(BossStyle.Ice);
            if (k.digit2Key.wasPressedThisFrame) SpawnBoss(BossStyle.Fire);
            if (k.fKey.wasPressedThisFrame) SpawnBoss(current);
            if (boss != null)
            {
                if (k.zKey.wasPressedThisFrame) boss.SetHealthRatio(1f);
                if (k.xKey.wasPressedThisFrame) boss.SetHealthRatio(0.6f);
                if (k.cKey.wasPressedThisFrame) boss.SetHealthRatio(0.3f);
                if (k.bKey.wasPressedThisFrame) boss.SetHealthRatio(1f);
            }
            if (k.gKey.wasPressedThisFrame) god = !god;
            if (k.hKey.wasPressedThisFrame) player.Stats.Heal(100f);
            player.Stats.KeepInvincible = god;
        }

        private void OnGUI()
        {
            var style = new GUIStyle(GUI.skin.label) { fontSize = 16 };
            string name = current == BossStyle.Ice ? "氷(遠距離型)" : "炎(近距離型)";
            string phase = boss != null ? $"第{boss.Phase}段階" : "-";
            GUI.Label(new Rect(10, 50, 900, 30), $"ボス: {name}  {phase}" + (god ? "  [無敵]" : ""), style);
            GUI.Label(new Rect(10, 75, 900, 30), "1: 氷  2: 炎  F: 出し直し  Z/X/C: 第1/2/3段階  B: ボス全回復  G: 無敵  H: 回復", style);
        }
    }
}
