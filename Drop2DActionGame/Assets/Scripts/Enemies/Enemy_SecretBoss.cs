using System.Reflection;
using UnityEngine;

namespace Drop
{
    // 裏ボスの部屋と、その出現: 地下深くの、壊れない壁で囲まれた部屋。掘り進めて天井をぬけると入れる
    // プレイヤーが部屋に入って少しすると、プレイヤーの姿・ステータスをそのまま写した「もう一人の旅人」(Enemy_ShadowBoss)が現れる
    // 姿と、ステータス(最大 HP・攻撃・防御・速さ・ジャンプ力・蹴りの速さ・運・ドロップ率・吸い寄せ)は、現れた瞬間のプレイヤーのもの
    // 動きは、Enemy_ShadowLearner がプレイヤーを見て覚え続けている癖で決まる
    // StageGenerator が、地形を作ったあとに付ける(遊んでいるときだけ)
    public class Enemy_SecretBoss : MonoBehaviour
    {
        // 部屋の中(空いている所)のマス
        private RectInt room;
        // 現れるまでの秒数(部屋に入ってから)
        private const float WakeDelay = 1.5f;

        private Enemy_ShadowLearner learner;
        private Transform holder;
        private float inside;
        private float noticeTimer;
        private bool spawned;
        private Enemy_ShadowBoss boss;

        public bool Defeated { get; private set; }

        public void Setup(RectInt secretRoom)
        {
            room = secretRoom;
            learner = gameObject.AddComponent<Enemy_ShadowLearner>();
            // 出現のとき、見た目を整える入れ物(中は非アクティブ)
            holder = new GameObject("ShadowHolder").transform;
            holder.SetParent(transform, false);
            holder.gameObject.SetActive(false);

            // 部屋の灯りと、床の魔法陣(冷たい光)
            Vector2 center = new Vector2(room.xMin + room.width * 0.5f, room.yMin + room.height * 0.5f);
            Lighting.PointLight(transform, center, new Color(0.6f, 0.65f, 1f), 1.2f, room.width * 0.7f, 2f);
            Enemy_Fx.MagicCircle(new Vector2(center.x, room.yMin), Enemy_Fx.Shape.Sigil, room.width * 0.3f, 999999f, new Color(0.55f, 0.6f, 1f, 0.5f));
        }

        private void Update()
        {
            noticeTimer -= Time.deltaTime;
            var player = PlayerController.Current;
            if (spawned || player == null || player.Stats.IsDead) return;

            Vector2 p = player.transform.position;
            bool in_ = p.x >= room.xMin && p.x <= room.xMax + 1 && p.y >= room.yMin && p.y <= room.yMax + 1;
            inside = in_ ? inside + Time.deltaTime : 0f;
            if (inside >= WakeDelay) Spawn(player);
        }

        private void Spawn(PlayerController player)
        {
            spawned = true;
            noticeTimer = 4f;

            // プレイヤーを写し取る(姿・体・当たり判定・蹴りの当たり判定・ステータス)。入れ物の中なので、まだ Awake は呼ばれない
            var clone = Instantiate(player.gameObject, holder);
            clone.name = "Shadow Traveler";
            foreach (var mb in clone.GetComponents<MonoBehaviour>())
                if (!(mb is Stats)) DestroyImmediate(mb);
            for (int i = clone.transform.childCount - 1; i >= 0; i--)
            {
                var child = clone.transform.GetChild(i).gameObject;
                // 見た目(Visual・Eye)と蹴りの当たり判定(DropKickHitbox)だけを残す
                if (child.name != "Visual" && child.name != "Eye" && child.name != "DropKickHitbox") { DestroyImmediate(child); continue; }
                foreach (var mb in child.GetComponents<MonoBehaviour>())
                    if (!(mb is Hitbox)) DestroyImmediate(mb);
            }

            // 敵の陣営・層にする
            typeof(Stats).GetField("team", BindingFlags.NonPublic | BindingFlags.Instance).SetValue(clone.GetComponent<Stats>(), Team.Enemy);
            int enemyLayer = LayerMask.NameToLayer("Enemy"), attackLayer = LayerMask.NameToLayer("EnemyAttack");
            SetLayer(clone, enemyLayer, attackLayer);
            clone.tag = "Enemy";

            Vector2 pos = new Vector2(room.xMax - 6f, room.yMin + 1.6f);
            clone.transform.SetParent(null, false);
            clone.transform.position = pos;
            clone.transform.localScale = player.transform.localScale;

            var stats = clone.GetComponent<Stats>();
            CopyStats(player.Stats, stats);
            stats.Heal(stats.MaxHP);

            boss = clone.AddComponent<Enemy_ShadowBoss>();
            boss.Init(player, learner);
            var reward = clone.AddComponent<ExperienceReward>();
            reward.BaseAmount = 60f;
            stats.OnDied += () =>
            {
                Defeated = true;
                Enemy_Fx.Pop(clone.transform.position, Enemy_Fx.Shape.Orb, new Color(0.7f, 0.75f, 1f, 0.9f), 4f, 0.8f, 3f);
                Enemy_Fx.Pop(clone.transform.position, Enemy_Fx.Shape.Ring, Color.white, 1.5f, 0.7f, 6f);
                Destroy(clone);
            };
            Enemy_Fx.Pop(pos, Enemy_Fx.Shape.Ring, new Color(0.7f, 0.75f, 1f, 0.9f), 1.5f, 0.8f, 7f);
            Enemy_Fx.Pop(pos, Enemy_Fx.Shape.Orb, new Color(0.6f, 0.65f, 1f, 0.8f), 3f, 0.8f, 2f);
        }

        // 現れた瞬間の、プレイヤーの実効の値を、そのまま写す(基礎値との差を、補正として足す)
        private static void CopyStats(Stats from, Stats to)
        {
            void Match(StatType type, float want, float have)
            {
                if (Mathf.Abs(want - have) > 0.0001f) to.AddModifier(type, ModifierKind.Add, want - have);
            }
            Match(StatType.MaxHP, from.MaxHP, to.MaxHP);
            Match(StatType.Attack, from.Attack, to.Attack);
            Match(StatType.Defense, from.Defense, to.Defense);
            Match(StatType.MoveSpeed, from.MoveSpeed, to.MoveSpeed);
            Match(StatType.JumpPower, from.JumpPower, to.JumpPower);
            Match(StatType.DropKickSpeed, from.DropKickSpeed, to.DropKickSpeed);
            Match(StatType.Luck, from.Luck, to.Luck);
            Match(StatType.DropRate, from.DropRate, to.DropRate);
            Match(StatType.PickupRange, from.PickupRange, to.PickupRange);
        }

        private static void SetLayer(GameObject go, int layer, int hitboxLayer)
        {
            go.layer = go.GetComponent<Hitbox>() != null ? hitboxLayer : layer;
            foreach (Transform t in go.transform) SetLayer(t.gameObject, layer, hitboxLayer);
        }

        // 部屋に入って、目を覚ますまでの間に出す文字
        private void OnGUI()
        {
            if (noticeTimer <= 0f) return;
            var style = new GUIStyle(GUI.skin.label) { fontSize = 28, alignment = TextAnchor.MiddleCenter };
            style.normal.textColor = new Color(0.8f, 0.82f, 1f, Mathf.Clamp01(noticeTimer));
            GUI.Label(new Rect(0f, Screen.height * 0.28f, Screen.width, 50f), "…… もう一人の旅人が、目を覚ました", style);
        }
    }
}
