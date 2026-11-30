using System.Collections;
using UnityEngine;

namespace Drop
{
    public enum BossStyle { Auto, Ice, Fire }

    // ボス: 体力に応じて 3 段階に変化し、技を組み合わせて繰り出す。どの技も予告(範囲の枠と、満ちていく面)がある
    // 型は 2 つ。Auto なら、左側(x < 0)の巣は氷、右側は炎になる
    //  氷(遠距離型): 距離を取りながら、魔法の弾・氷柱・氷の床で攻める。近づかれると衝撃波で押し返して離れる
    //    技: 狙い撃ち / 氷柱の雨 / 地走りの氷柱 / 凍結域(第2段階〜)/ 吹雪(第3段階)/ 衝撃波(近づかれたとき)
    //  炎(近距離型): 詰め寄って、爪と炎で畳みかける。離れても炎の柱で追撃する
    //    技: 爪の連撃 / 炎の突進 / 叩きつけ / 噴火(第2段階〜)/ 火炎輪(張り付かれたとき、第2段階〜)。第3段階は激昂して速くなる
    // 体力 100〜66% / 66〜33% / 33% 以下の 3 段階。段階が変わる瞬間は無敵で咆哮する。同じ技は連続で出さない
    [RequireComponent(typeof(Rigidbody2D), typeof(Stats), typeof(Collider2D))]
    public class Enemy_Boss : MonoBehaviour
    {
        [SerializeField] private float bossHP = 30f;
        [SerializeField] private float bodyScale = 2.4f;
        [SerializeField] private BossStyle style = BossStyle.Auto;
        // 氷の型が保つ距離(最小, 最大)
        [SerializeField] private Vector2 keepRange = new Vector2(6f, 10f);
        // 攻撃の範囲(幅・間隔・散らばり)にかける倍率。1 より小さいと、避けやすい
        [SerializeField, Range(0.4f, 1.2f)] private float attackRange = 0.85f;

        private static readonly Color IceColor = new Color(0.55f, 0.85f, 1f);
        private static readonly Color FireColor = new Color(1f, 0.4f, 0.12f);

        private Rigidbody2D rb;
        private Stats stats;
        private Collider2D col;
        private SpriteRenderer sr;
        private Color baseColor;
        private readonly RaycastHit2D[] hits = new RaycastHit2D[1];
        private readonly WaitForFixedUpdate tick = new WaitForFixedUpdate();
        private int phase = 1;
        private int lastMove = -1;
        private float novaCooldown, ringCooldown;
        private bool ice;

        public BossStyle Style
        {
            get => style;
            set => style = value;
        }

        // いまの段階(1〜3)
        public int Phase => phase;

        private bool Grounded => col.Cast(Vector2.down, new ContactFilter2D(), hits, 0.05f) > 0;
        private Vector2 PlayerPos => PlayerController.Current != null ? (Vector2)PlayerController.Current.transform.position : (Vector2)transform.position;
        private Vector2 PlayerVel => PlayerController.Current != null ? PlayerController.Current.GetComponent<Rigidbody2D>().linearVelocity : Vector2.zero;
        private float DirToPlayer => Mathf.Sign(PlayerPos.x - transform.position.x);
        private float DistToPlayer => Mathf.Abs(PlayerPos.x - transform.position.x);
        private float Ratio => stats.HP / stats.MaxHP;
        private float Rage => !ice && phase == 3 ? 1.4f : 1f;
        private Color Theme => ice ? IceColor : FireColor;
        private float R => attackRange;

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

        private void Start()
        {
            ice = style == BossStyle.Ice || (style == BossStyle.Auto && transform.position.x < 0f);
            StartCoroutine(Brain());
        }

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
            GUI.color = Color.white;
        }

        // 調整用(サンドボックス): 体力を割合で指定する。段階は、次の行動の前に切り替わる
        public void SetHealthRatio(float ratio)
        {
            float target = Mathf.Clamp01(ratio) * stats.MaxHP;
            if (stats.HP > target) stats.TakeDirectDamage(Mathf.Max(0f, stats.HP - Mathf.Max(target, 0.5f)));
            else stats.Heal(target - stats.HP);
        }

        // ---- 行動の流れ ----

        private IEnumerator Brain()
        {
            yield return Hold(1f);
            while (true)
            {
                yield return CheckPhase();
                novaCooldown -= 1f;
                ringCooldown -= 1f;
                int move = ice ? PickIce() : PickFire();
                yield return ice ? RunIce(move) : RunFire(move);
                lastMove = move;
                yield return ice ? Kite(phase == 3 ? 0.6f : 1.2f) : Chase(phase == 3 ? 0.4f : 0.9f, 2.5f);
            }
        }

        private int PickIce()
        {
            if (DistToPlayer < 3.5f && novaCooldown <= 0f) return 5;
            int[] pool = phase == 1 ? new[] { 0, 1, 2 } : phase == 2 ? new[] { 0, 1, 2, 3, 3 } : new[] { 0, 1, 2, 3, 4, 4 };
            return Pick(pool);
        }

        private int PickFire()
        {
            if (phase >= 2 && DistToPlayer < 2.5f && ringCooldown <= 0f) return 4;
            bool far = DistToPlayer > 6f;
            int[] pool = phase == 1 ? (far ? new[] { 1, 2 } : new[] { 0, 0, 1, 2 }) : far ? new[] { 1, 2, 3, 3 } : new[] { 0, 0, 1, 2, 3 };
            return Pick(pool);
        }

        private int Pick(int[] pool)
        {
            int m, guard = 0;
            do m = pool[Random.Range(0, pool.Length)];
            while (m == lastMove && ++guard < 8);
            return m;
        }

        private IEnumerator RunIce(int move)
        {
            switch (move)
            {
                case 0: return Shots(phase == 3 ? 6 : 4);
                case 1: return IcicleRain(phase == 1 ? 4 : 6);
                case 2: return SpikeLine();
                case 3: return FrostZone();
                case 4: return Blizzard();
                default: return Nova();
            }
        }

        private IEnumerator RunFire(int move)
        {
            switch (move)
            {
                case 0: return Claws(phase == 1 ? 3 : 4);
                case 1: return FlameDash();
                case 2: return Slam();
                case 3: return Eruption();
                default: return FlameRing();
            }
        }

        private IEnumerator CheckPhase()
        {
            int next = Ratio <= 0.33f ? 3 : Ratio <= 0.66f ? 2 : 1;
            if (next == phase) yield break;
            bool up = next > phase;
            phase = next;
            if (!up) yield break;
            // 段階が上がる: 無敵で咆哮し、光の輪が広がる
            stats.SetInvincible(1.5f);
            sr.color = Color.white;
            Roar();
            yield return Hold(0.8f);
            if (ice) Waves(11f, 0f);
            else { Eruptions(PlayerPos.x, 3); Ring(4.5f, 0.3f); }
            yield return Hold(0.7f);
            sr.color = baseColor;
        }

        private void Roar()
        {
            Vector2 c = col.bounds.center;
            Enemy_Fx.Pop(c, Enemy_Fx.Shape.Orb, new Color(Theme.r, Theme.g, Theme.b, 0.8f), 3f, 0.8f, 3f);
            Enemy_Fx.Pop(c, Enemy_Fx.Shape.Ring, Color.white, 1.5f, 0.7f, 5f);
            Enemy_Fx.Pop(c, Enemy_Fx.Shape.Ring, new Color(Theme.r, Theme.g, Theme.b, 0.9f), 1.2f, 0.9f, 7f);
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

        // 技の前の溜め: 体の色を変え、まわりに集まる光の輪を出す
        private IEnumerator Telegraph(Color color, float time)
        {
            sr.color = color;
            Enemy_Fx.Attach(transform, Vector3.zero, Enemy_Fx.Shape.Ring, new Color(Theme.r, Theme.g, Theme.b, 0.9f), 3.2f, time, -0.7f, false);
            yield return Hold(time);
            sr.color = baseColor;
        }

        private bool GroundAhead(float dir)
        {
            var b = col.bounds;
            return Enemy_Hazard.FindGround(new Vector2(b.center.x + dir * (b.extents.x + 0.5f), b.min.y + 0.1f), out float y) && y > b.min.y - 0.6f;
        }

        private float GroundY(float x) => Enemy_Hazard.FindGround(new Vector2(x, PlayerPos.y + 3f), out float y) ? y : PlayerPos.y - 0.7f;

        // 距離を保つ(氷): 近ければ離れ、遠ければ近づく。足場の端では止まる
        private IEnumerator Kite(float time)
        {
            while (time > 0f)
            {
                float d = DistToPlayer, dir = d < keepRange.x ? -DirToPlayer : d > keepRange.y ? DirToPlayer : 0f;
                float speed = d < keepRange.x ? stats.MoveSpeed * 1.3f : stats.MoveSpeed;
                if (dir != 0f && !GroundAhead(dir)) dir = 0f;
                rb.linearVelocity = new Vector2(dir * speed, rb.linearVelocity.y);
                time -= Time.fixedDeltaTime;
                yield return tick;
            }
        }

        // 近づく(炎): 指定の距離以内になるか、時間切れまで。足場の端では止まる
        private IEnumerator Chase(float time, float stopDist)
        {
            while (time > 0f && DistToPlayer > stopDist)
            {
                float dir = DirToPlayer;
                rb.linearVelocity = new Vector2(GroundAhead(dir) ? dir * stats.MoveSpeed * Rage : 0f, rb.linearVelocity.y);
                time -= Time.fixedDeltaTime;
                yield return tick;
            }
        }

        // ---- 攻撃の部品 ----

        // 弾の見た目は属性で決まる(氷は結晶、炎は火の玉)
        private Enemy_Fx.Shape BulletShape => ice ? Enemy_Fx.Shape.Crystal : Enemy_Fx.Shape.Fireball;

        // 魔法の弾
        private void Bullet(Vector2 dir, float speed, Color color, float size = 0.5f)
        {
            Enemy_Hazard.Spawn(col.bounds.center, ice ? new Vector2(size * 1.6f, size) : new Vector2(size, size), color, stats.Attack, dir.normalized * speed, 4f, 0f, true, BulletShape);
            Enemy_Fx.Pop(col.bounds.center, Enemy_Fx.Shape.Orb, new Color(color.r, color.g, color.b, 0.9f), 1.2f, 0.15f, 1.5f);
        }

        // 地面から突き上がるとげ(氷柱)。予告の枠が満ちたら伸びる
        private void Thorn(float x, Vector2 size, Color color, float telegraph, float delay = 0f)
        {
            float gy = GroundY(x);
            Enemy_Fx.Zone(new Vector2(x, gy), size, telegraph, color, delay);
            Enemy_Hazard.Spawn(new Vector2(x, gy + size.y * 0.5f), size, color, stats.Attack, Vector2.zero, 0.4f, telegraph, false, Enemy_Fx.Shape.Spike);
        }

        // 地面から立ち上がる光の柱(炎・雷)。予告の枠が満ちたら立ち上がる
        private void Pillar(float x, Vector2 size, Color color, float telegraph, float lifetime = 0.35f)
        {
            float gy = GroundY(x);
            Enemy_Fx.Zone(new Vector2(x, gy), size, telegraph, color, 0f);
            Enemy_Fx.MagicCircle(new Vector2(x, gy), Enemy_Fx.Shape.Sigil, size.x * 0.95f, telegraph + lifetime, new Color(1f, 0.7f, 0.3f, 0.8f));
            Enemy_Hazard.Spawn(new Vector2(x, gy + size.y * 0.5f), size, color, stats.Attack, Vector2.zero, lifetime, telegraph, false, Enemy_Fx.Shape.Flame);
            // 柱が消えたあとも、地面が赤熱して残る
            Enemy_Fx.Scorch(new Vector2(x, gy), size.x * 2.4f, 2.2f, telegraph);
        }

        // 左右へ地を走る衝撃波(光の玉)
        private void Waves(float speed, float delay)
        {
            Vector2 foot = new Vector2(transform.position.x, col.bounds.min.y);
            foreach (float s in new[] { -1f, 1f })
                Enemy_Hazard.Spawn(foot + new Vector2(s, 0.5f), new Vector2(0.9f, 0.9f), Theme, stats.Attack, new Vector2(s * speed, 0f), 1.4f, delay, false, BulletShape);
            Enemy_Fx.Pop(foot, Enemy_Fx.Shape.Ring, new Color(Theme.r, Theme.g, Theme.b, 0.9f), 1f, 0.35f, 4f);
        }

        // 自分を中心にした炎の輪(予告の枠と、満ちる面)
        private void Ring(float size, float telegraph)
        {
            Vector2 b = new Vector2(transform.position.x, col.bounds.min.y);
            size *= R;
            Vector2 area = new Vector2(size * 2f, size * 0.8f);
            Enemy_Fx.Zone(b, area, telegraph, FireColor);
            Enemy_Fx.MagicCircle(b, Enemy_Fx.Shape.Sigil, size, telegraph + 0.45f, new Color(1f, 0.7f, 0.3f, 0.85f));
            // 輪: 左右に並んだ炎が、一斉に燃え上がる
            int n = Mathf.CeilToInt(area.x / 1.3f);
            for (int i = 0; i < n; i++)
            {
                float fx = b.x - area.x * 0.5f + (i + 0.5f) * area.x / n;
                Enemy_Hazard.Spawn(new Vector2(fx, b.y + area.y * 0.5f), new Vector2(area.x / n * 1.3f, area.y), FireColor, stats.Attack, Vector2.zero, 0.45f, telegraph, false, Enemy_Fx.Shape.Flame);
            }
        }

        private void Eruptions(float centerX, int n)
        {
            for (int i = -n; i <= n; i++) Pillar(centerX + i * 2f * R, new Vector2(1.5f * R, 5f), FireColor, 0.6f + Mathf.Abs(i) * 0.1f);
        }

        // ================= 氷の技 =================

        // 狙い撃ち: プレイヤーの移動を先読みした魔法の弾を、間隔をあけて連続で撃つ(拡散はしない)
        private IEnumerator Shots(int n)
        {
            yield return Telegraph(new Color(0.8f, 0.95f, 1f), 0.4f);
            for (int i = 0; i < n; i++)
            {
                float speed = 12f;
                Vector2 target = PlayerPos + PlayerVel * (Vector2.Distance(PlayerPos, col.bounds.center) / speed);
                Bullet(target - (Vector2)col.bounds.center, speed, IceColor, 0.55f);
                yield return Hold(phase == 3 ? 0.25f : 0.4f);
            }
        }

        // 氷柱の雨: 落ちる場所に予告の枠が出て、頭上の氷柱が落ちてくる
        private IEnumerator IcicleRain(int count)
        {
            yield return Telegraph(IceColor, 0.4f);
            for (int i = 0; i < count; i++)
            {
                float x = PlayerPos.x + PlayerVel.x * 0.5f + (i == 0 ? 0f : Random.Range(-6f, 6f) * R);
                float gy = GroundY(x);
                Enemy_Fx.Zone(new Vector2(x, gy), new Vector2(0.9f, 0.5f), 0.9f, IceColor);
                Enemy_Hazard.Spawn(new Vector2(x, gy + 9f), new Vector2(0.55f, 1.6f), IceColor, stats.Attack, new Vector2(0f, -17f), 1.5f, 0.9f, true, Enemy_Fx.Shape.Diamond);
                yield return Hold(0.25f);
            }
            yield return Hold(0.6f);
        }

        // 地走りの氷柱: 自分の足元からプレイヤーへ向かって、予告も攻撃も順に進む
        private IEnumerator SpikeLine()
        {
            yield return Telegraph(new Color(0.7f, 0.9f, 1f), 0.4f);
            float dir = DirToPlayer, x = transform.position.x;
            int n = phase == 1 ? 6 : 9;
            for (int i = 1; i <= n; i++)
                Thorn(x + dir * i * 2.2f * R, new Vector2(1f * R, 2.5f), IceColor, 0.6f + i * 0.12f, i * 0.12f);
            yield return Hold(0.6f + n * 0.12f + 0.8f);
        }

        // 凍結域: プレイヤーの前後に、しばらく残る氷のとげ(触れるとダメージ)を置いて動きを制限する
        private IEnumerator FrostZone()
        {
            yield return Telegraph(new Color(0.6f, 0.8f, 1f), 0.5f);
            Vector2 p = PlayerPos;
            float dir = DirToPlayer;
            foreach (float off in new[] { -dir * 3.5f * R, dir * 3.5f * R })
            {
                float x = p.x + off, gy = GroundY(x);
                Vector2 size = new Vector2(1.3f * R, 3.2f);
                Enemy_Fx.Zone(new Vector2(x, gy), size, 0.8f, IceColor);
                Enemy_Fx.MagicCircle(new Vector2(x, gy), Enemy_Fx.Shape.Snow, 1.4f, 3.8f, new Color(0.7f, 0.92f, 1f, 0.8f));
                Enemy_Hazard.Spawn(new Vector2(x, gy + size.y * 0.5f), size, IceColor, stats.Attack, Vector2.zero, 3f, 0.8f, false, Enemy_Fx.Shape.Spike);
            }
            yield return Hold(0.8f);
        }

        // 吹雪: しばらくの間、プレイヤーの周りに氷柱を降らせ続ける
        private IEnumerator Blizzard()
        {
            yield return Telegraph(Color.white, 0.6f);
            for (int i = 0; i < 18; i++)
            {
                float x = PlayerPos.x + PlayerVel.x * 0.4f + Random.Range(-7f, 7f) * R;
                float gy = GroundY(x);
                Enemy_Fx.Zone(new Vector2(x, gy), new Vector2(0.8f, 0.4f), 0.6f, IceColor);
                Enemy_Hazard.Spawn(new Vector2(x, gy + 9f), new Vector2(0.5f, 1.4f), IceColor, stats.Attack, new Vector2(0f, -17f), 1.5f, 0.6f, true, Enemy_Fx.Shape.Diamond);
                yield return Hold(0.18f);
            }
            yield return Hold(0.8f);
        }

        // 衝撃波: 近づかれたときに押し返し、反対側へ跳んで離れる
        private IEnumerator Nova()
        {
            novaCooldown = 4f;
            Enemy_Fx.MagicCircle(new Vector2(transform.position.x, col.bounds.min.y), Enemy_Fx.Shape.Snow, 2.8f, 0.8f, new Color(0.75f, 0.95f, 1f, 0.85f));
            yield return Telegraph(Color.white, 0.3f);
            Waves(12f, 0f);
            if (GroundAhead(-DirToPlayer)) rb.linearVelocity = new Vector2(-DirToPlayer * stats.MoveSpeed * 2.5f, stats.JumpPower * 0.8f);
            yield return new WaitForSeconds(0.5f);
        }

        // ================= 炎の技 =================

        // 爪の連撃: 溜めて、踏み込みながら正面を薙ぐ。毎回プレイヤーの方を向き直す
        private IEnumerator Claws(int n)
        {
            yield return Telegraph(new Color(1f, 0.8f, 0.2f), 0.35f / Rage);
            for (int i = 0; i < n; i++)
            {
                float dir = DirToPlayer;
                float reach = col.bounds.extents.x + 1.1f;
                if (GroundAhead(dir)) rb.linearVelocity = new Vector2(dir * 10f, rb.linearVelocity.y);
                Vector2 center = new Vector2(transform.position.x + dir * reach, col.bounds.center.y);
                Vector2 size = new Vector2(2.4f * R, col.bounds.size.y);
                Enemy_Fx.Zone(new Vector2(center.x, center.y - size.y * 0.5f), size, 0.12f, FireColor);
                var slash = dir > 0f ? Enemy_Fx.Shape.SlashR : Enemy_Fx.Shape.SlashL;
                Enemy_Hazard.Spawn(center, size * new Vector2(1f, 1.1f), Color.white, stats.Attack, Vector2.zero, 0.18f, 0.12f, false, slash);
                // 当たり判定が出る瞬間(予告の枠が満ちたとき)に、大きな炎の三日月が広がりながら消え、弧に沿って炎の舌と火の粉が散る
                yield return Hold(0.12f);
                Enemy_Fx.Burst(center, slash, Color.white, size.x * 1.15f, 0.3f, 0.35f, 0f, new Vector2(dir * 1.5f, 0f));
                for (int k = 0; k < 6; k++)
                {
                    float t = k / 5f;
                    Vector2 p = center + new Vector2(dir * Mathf.Lerp(-0.2f, 1.1f, Mathf.Sin(t * Mathf.PI * 0.5f)), Mathf.Lerp(-size.y * 0.4f, size.y * 0.4f, t));
                    Enemy_Fx.Burst(p, Enemy_Fx.Shape.Flame, new Color(1f, Random.Range(0.4f, 0.75f), 0.12f, 0.9f), Random.Range(0.5f, 0.8f), 0.35f, -0.6f, -dir * Random.Range(40f, 70f), new Vector2(dir * Random.Range(1f, 3f), Random.Range(0.5f, 2f)));
                    Enemy_Fx.Sparkle(p, new Color(1f, 0.85f, 0.4f), 0.22f, new Vector2(dir * Random.Range(1f, 3f), Random.Range(0.5f, 2.5f)));
                }
                yield return Hold(Mathf.Max(0.05f, 0.3f / Rage - 0.12f));
            }
            yield return Hold(0.5f);
        }

        // 炎の突進: 溜めたあと一直線に走り、通った跡にしばらく炎が残る
        private IEnumerator FlameDash()
        {
            // 走る道すじを、地面の帯で順に予告する
            float dir = DirToPlayer;
            float startX = transform.position.x;
            for (int i = 1; i <= 6; i++)
                Enemy_Fx.Zone(new Vector2(startX + dir * i * 2.2f, col.bounds.min.y), new Vector2(1.6f * R, 0.4f), 0.6f / Rage, FireColor, i * 0.06f);
            yield return Telegraph(new Color(1f, 0.1f, 0.1f), 0.6f / Rage);
            float time = 1f, trail = 0f;
            sr.color = FireColor;
            while (time > 0f && GroundAhead(dir))
            {
                rb.linearVelocity = new Vector2(dir * 16f * Rage, rb.linearVelocity.y);
                trail -= Time.fixedDeltaTime;
                if (trail <= 0f)
                {
                    trail = 0.1f;
                    Enemy_Hazard.Spawn(new Vector2(transform.position.x, col.bounds.min.y + 0.4f), new Vector2(2.6f * R, 0.9f), Color.white, stats.Attack, Vector2.zero, 2.6f, 0f, false, Enemy_Fx.Shape.Lava);
                }
                if (Time.frameCount % 2 == 0) Enemy_Fx.AfterImage(sr, new Color(1f, 0.5f, 0.2f, 0.5f));
                time -= Time.fixedDeltaTime;
                if (time < 0.8f && Mathf.Abs(rb.linearVelocity.x) < 1f) break; // 壁
                yield return tick;
            }
            sr.color = Color.gray;
            Enemy_Fx.Stars(transform, phase == 3 ? 0.6f : 1.0f);
            yield return Hold(phase == 3 ? 0.6f : 1.0f); // 息切れ。ここが攻撃のチャンス
            sr.color = baseColor;
        }

        // 叩きつけ: 着地する場所を予告して跳び、そこへ着地する。両側に炎が残る
        private IEnumerator Slam()
        {
            float dx = PlayerPos.x - transform.position.x;
            float landX = transform.position.x + Mathf.Clamp(dx * 0.9f, -13f, 13f) * 0.9f;
            Enemy_Fx.Zone(new Vector2(landX, GroundY(landX)), new Vector2(3f * R, 0.6f), 0.4f / Rage + 0.2f, FireColor);
            Enemy_Fx.MagicCircle(new Vector2(landX, GroundY(landX)), Enemy_Fx.Shape.Sigil, 2.2f, 1.2f, new Color(1f, 0.7f, 0.3f, 0.85f));
            yield return Telegraph(new Color(0.9f, 0.9f, 0.3f), 0.4f / Rage);
            dx = PlayerPos.x - transform.position.x;
            rb.linearVelocity = new Vector2(Mathf.Clamp(dx * 0.9f, -13f, 13f), stats.JumpPower * 1.6f);
            yield return new WaitForSeconds(0.2f);
            float timeout = 2f;
            while (!Grounded && timeout > 0f)
            {
                timeout -= Time.fixedDeltaTime;
                yield return tick;
            }
            rb.linearVelocity = Vector2.zero;
            Vector2 foot = new Vector2(transform.position.x, col.bounds.min.y);
            Enemy_Fx.Pop(foot, Enemy_Fx.Shape.Ring, new Color(1f, 0.8f, 0.4f, 0.9f), 1.5f, 0.4f, 5f);
            foreach (float s in new[] { -1f, 1f })
                for (int w = 0; w < 3; w++)
                    Enemy_Hazard.Spawn(foot + new Vector2(s * (1.8f + w * 2.8f) * R, 0.4f), new Vector2(3.2f * R, 1f), Color.white, stats.Attack, Vector2.zero, 3.2f, w * 0.15f, false, Enemy_Fx.Shape.Lava);
            yield return Hold(0.7f);
        }

        // 噴火: プレイヤーの足元に炎の柱(周りにも順に)。動き続けないと当たる
        private IEnumerator Eruption()
        {
            yield return Telegraph(new Color(1f, 0.5f, 0.2f), 0.3f);
            int rounds = phase == 3 ? 4 : 3;
            for (int r = 0; r < rounds; r++)
            {
                Eruptions(PlayerPos.x + PlayerVel.x * 0.6f, r == rounds - 1 ? 2 : 1);
                yield return Hold(0.75f);
            }
            yield return Hold(0.4f);
        }

        // 火炎輪: 張り付かれたとき、自分の周りを焼き払う
        private IEnumerator FlameRing()
        {
            ringCooldown = 3f;
            yield return Telegraph(Color.white, 0.25f);
            Ring(5f, 0.45f);
            yield return Hold(0.9f);
        }
    }
}
