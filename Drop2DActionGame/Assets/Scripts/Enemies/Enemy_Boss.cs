using System.Collections;
using UnityEngine;

namespace Drop
{
    // ボス: 体力に応じて 3 段階に変化し、技を組み合わせて繰り出す。どの技も予告(溜め・薄い表示)がある
    //  第1段階(体力 100〜66%): 突進 / 扇撃ち / 飛びつき叩きつけ(着地で衝撃波)
    //  第2段階(66〜33%):       + 落雷(プレイヤーの足元に柱)
    //  第3段階(33% 以下):      + 全方位弾 / 瞬間移動して頭上から落下。技の間隔が短くなる
    // 段階が変わる瞬間は無敵で咆哮(全方位弾)。同じ技は連続で出さない
    [RequireComponent(typeof(Rigidbody2D), typeof(Stats), typeof(Collider2D))]
    public class Enemy_Boss : MonoBehaviour
    {
        [SerializeField] private float bossHP = 30f;
        [SerializeField] private float bodyScale = 2f;

        private Rigidbody2D rb;
        private Stats stats;
        private Collider2D col;
        private SpriteRenderer sr;
        private Color baseColor;
        private readonly RaycastHit2D[] hits = new RaycastHit2D[1];
        private readonly WaitForFixedUpdate tick = new WaitForFixedUpdate();
        private int phase = 1;
        private int lastMove = -1;

        private bool Grounded => col.Cast(Vector2.down, new ContactFilter2D(), hits, 0.05f) > 0;
        private Vector2 PlayerPos => PlayerController.Current != null ? (Vector2)PlayerController.Current.transform.position : (Vector2)transform.position;
        private float DirToPlayer => Mathf.Sign(PlayerPos.x - transform.position.x);
        private float Ratio => stats.HP / stats.MaxHP;

        private void Awake()
        {
            rb = GetComponent<Rigidbody2D>();
            stats = GetComponent<Stats>();
            col = GetComponent<Collider2D>();
            sr = GetComponentInChildren<SpriteRenderer>();
            baseColor = sr.color;
            transform.localScale *= bodyScale;
            rb.mass = 30f; // 攻撃で吹き飛びにくくする
            stats.AddModifier(StatType.MaxHP, ModifierKind.Add, bossHP - stats.MaxHP);
            stats.Heal(bossHP);
            stats.OnDied += () => Destroy(gameObject);
        }

        private void Start() => StartCoroutine(Brain());

        // 体力バーを自分で描くか。ほかの UI でボスの体力を出すときは false にする
        public bool ShowHealthBar { get; set; } = true;

        // 体力バー(画面上部)
        private void OnGUI()
        {
            if (!ShowHealthBar) return;
            float w = 400f, x = (Screen.width - w) / 2f;
            GUI.color = Color.black;
            GUI.DrawTexture(new Rect(x - 2, 18, w + 4, 16), Texture2D.whiteTexture);
            GUI.color = phase == 3 ? Color.red : phase == 2 ? new Color(1f, 0.6f, 0f) : Color.green;
            GUI.DrawTexture(new Rect(x, 20, w * Mathf.Clamp01(Ratio), 12), Texture2D.whiteTexture);
        }

        // ---- 行動の流れ ----

        private IEnumerator Brain()
        {
            yield return Wait(1f);
            while (true)
            {
                yield return CheckPhase();
                int move = PickMove();
                switch (move)
                {
                    case 0: yield return Charge(); break;
                    case 1: yield return Fan(phase == 1 ? 5 : 7); break;
                    case 2: yield return Slam(); break;
                    case 3: yield return Lightning(phase == 2 ? 4 : 6); break;
                    case 5: yield return Ring(); break;
                    default: yield return TeleportDrop(); break;
                }
                lastMove = move;
                yield return Walk(phase == 3 ? 0.4f : 1.0f);
            }
        }

        // 段階に応じた技から、前回と違うものを選ぶ
        private int PickMove()
        {
            int[] pool = phase == 1 ? new[] { 0, 1, 2 }
                : phase == 2 ? new[] { 0, 1, 2, 3, 3 }
                : new[] { 0, 1, 2, 3, 5, 6, 6 };
            int m;
            do m = pool[Random.Range(0, pool.Length)];
            while (m == lastMove);
            return m;
        }

        private IEnumerator CheckPhase()
        {
            int next = Ratio <= 0.33f ? 3 : Ratio <= 0.66f ? 2 : 1;
            if (next <= phase) yield break;
            phase = next;
            stats.SetInvincible(1.5f);
            sr.color = Color.white;
            yield return Hold(0.8f);
            yield return Ring();
            yield return Hold(0.7f);
            sr.color = baseColor;
        }

        // ---- 基本動作 ----

        private IEnumerator Hold(float time)
        {
            while (time > 0f)
            {
                rb.linearVelocity = new Vector2(0f, rb.linearVelocity.y);
                time -= Time.fixedDeltaTime;
                yield return tick;
            }
        }

        private IEnumerator Wait(float time) => Hold(time);

        // プレイヤーに近づく
        private IEnumerator Walk(float time)
        {
            while (time > 0f)
            {
                rb.linearVelocity = new Vector2(DirToPlayer * stats.MoveSpeed, rb.linearVelocity.y);
                time -= Time.fixedDeltaTime;
                yield return tick;
            }
        }

        private IEnumerator Telegraph(Color color, float time)
        {
            sr.color = color;
            yield return Hold(time);
            sr.color = baseColor;
        }

        private void Bullet(Vector2 dir, float speed, float size = 0.4f)
        {
            Enemy_Hazard.Spawn(transform.position, new Vector2(size, size), new Color(1f, 0.4f, 0.1f),
                stats.Attack, dir.normalized * speed, 4f, 0f, true, Enemy_Fx.Shape.Orb);
        }

        // ---- 技 ----

        // 突進: 溜めてから直線ダッシュ。壁・崖で止まって息切れ
        private IEnumerator Charge()
        {
            yield return Telegraph(new Color(1f, 0.1f, 0.1f), phase == 3 ? 0.5f : 0.8f);
            float dir = DirToPlayer, time = 1.2f;
            sr.color = new Color(1f, 0.6f, 0.2f);
            while (time > 0f)
            {
                var b = col.bounds;
                bool ground = Enemy_Hazard.FindGround(new Vector2(b.center.x + dir * (b.extents.x + 0.5f), b.min.y + 0.1f), out float y) && y > b.min.y - 0.6f;
                if (!ground || (time < 1f && Mathf.Abs(rb.linearVelocity.x) < 1f)) break;
                rb.linearVelocity = new Vector2(dir * 15f, rb.linearVelocity.y);
                time -= Time.fixedDeltaTime;
                yield return tick;
            }
            sr.color = Color.gray;
            yield return Hold(phase == 3 ? 0.7f : 1.2f); // 息切れ。ここが攻撃のチャンス
            sr.color = baseColor;
        }

        // 扇撃ち: プレイヤー方向へ n 発をばらまく
        private IEnumerator Fan(int n)
        {
            yield return Telegraph(new Color(1f, 0.8f, 0.2f), 0.5f);
            for (int round = 0; round < (phase == 3 ? 3 : 2); round++)
            {
                Vector2 aim = PlayerPos - (Vector2)transform.position;
                for (int i = 0; i < n; i++)
                {
                    float angle = (i - (n - 1) / 2f) * 12f;
                    Bullet(Quaternion.Euler(0f, 0f, angle) * aim, 8f);
                }
                yield return Hold(0.5f);
            }
        }

        // 飛びつき叩きつけ: 跳んでプレイヤーの位置に着地し、左右に衝撃波(段階が進むと数が増える)
        private IEnumerator Slam()
        {
            yield return Telegraph(new Color(0.9f, 0.9f, 0.3f), 0.5f);
            float dx = PlayerPos.x - transform.position.x;
            rb.linearVelocity = new Vector2(Mathf.Clamp(dx * 0.9f, -12f, 12f), stats.JumpPower * 1.6f);
            yield return new WaitForSeconds(0.2f);
            float timeout = 2f;
            while (!Grounded && timeout > 0f)
            {
                timeout -= Time.fixedDeltaTime;
                yield return tick;
            }
            rb.linearVelocity = Vector2.zero;
            Vector2 foot = new Vector2(transform.position.x, col.bounds.min.y);
            int waves = phase == 1 ? 1 : 2;
            for (int w = 0; w < waves; w++)
            {
                foreach (float s in new[] { -1f, 1f })
                    Enemy_Hazard.Spawn(foot + new Vector2(s * (1f + w * 2.5f), 0.4f), new Vector2(0.8f, 0.8f), new Color(0.9f, 0.7f, 0.2f),
                        stats.Attack, new Vector2(s * 9f, 0f), 1.2f, w * 0.35f);
            }
            yield return Hold(0.8f);
        }

        // 落雷: プレイヤーの足元(と先読み位置)に、予告のあと縦の柱が立つ
        private IEnumerator Lightning(int count)
        {
            yield return Telegraph(new Color(0.5f, 0.7f, 1f), 0.4f);
            for (int i = 0; i < count; i++)
            {
                float x = PlayerPos.x + (i == 0 ? 0f : Random.Range(-5f, 5f));
                float gy = Enemy_Hazard.FindGround(new Vector2(x, PlayerPos.y + 3f), out float y) ? y : PlayerPos.y;
                Enemy_Hazard.Spawn(new Vector2(x, gy + 5f), new Vector2(1.3f, 10f), new Color(0.6f, 0.8f, 1f),
                    stats.Attack, Vector2.zero, 0.3f, 0.9f);
                yield return Hold(0.3f);
            }
            yield return Hold(1.0f);
        }

        // 全方位弾
        private IEnumerator Ring()
        {
            int n = phase == 3 ? 16 : 10;
            float offset = Random.Range(0f, 360f);
            for (int i = 0; i < n; i++) Bullet(Quaternion.Euler(0f, 0f, offset + i * 360f / n) * Vector2.right, 6f);
            yield return null;
        }

        // 瞬間移動: 消えて、プレイヤーの頭上に印を出し、その真上から落ちる
        private IEnumerator TeleportDrop()
        {
            yield return Telegraph(new Color(0.8f, 0.2f, 1f), 0.3f);
            sr.color = new Color(baseColor.r, baseColor.g, baseColor.b, 0.1f);
            rb.simulated = false;
            Vector2 p = PlayerPos;
            float gy = Enemy_Hazard.FindGround(p + Vector2.up * 2f, out float y) ? y + col.bounds.extents.y : p.y;
            Enemy_Hazard.Spawn(new Vector2(p.x, gy + 4f), new Vector2(2f, 8f), new Color(0.8f, 0.2f, 1f), stats.Attack, Vector2.zero, 0.2f, 1.0f);
            yield return new WaitForSeconds(1.0f);
            transform.position = new Vector3(p.x, gy + 7f, 0f);
            rb.simulated = true;
            sr.color = baseColor;
            rb.linearVelocity = new Vector2(0f, -10f);
            yield return new WaitForSeconds(0.3f);
            float timeout = 2f;
            while (!Grounded && timeout > 0f)
            {
                timeout -= Time.fixedDeltaTime;
                yield return tick;
            }
            Vector2 foot = new Vector2(transform.position.x, col.bounds.min.y);
            foreach (float s in new[] { -1f, 1f })
                Enemy_Hazard.Spawn(foot + new Vector2(s, 0.4f), new Vector2(0.8f, 0.8f), new Color(0.8f, 0.2f, 1f), stats.Attack, new Vector2(s * 10f, 0f), 1.2f);
            yield return Hold(0.6f);
        }
    }
}
