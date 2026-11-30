using UnityEngine;

namespace Drop
{
    // 敵の弾・とげ用の使い捨て攻撃判定。Spawn で生成する(画像不要、白い四角を着色)
    // telegraph 秒の間は半透明で予告だけ、その後 lifetime 秒だけ当たり判定が有効になる
    public class Enemy_Hazard : MonoBehaviour
    {
        private static Sprite square;

        // 弾・とげの材質。空なら既定のまま(暗いステージでは、光の影響を受けない材質に差し替えて見やすくする)
        public static Material Material { get; set; }

        // ドメインのリロードが無効なので、Play のたびに既定に戻す(差し替えたシーンの設定を、ほかのシーンに持ち越さない)
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetMaterial() => Material = null;

        private float damage, lifetime, telegraph, age;
        private Vector2 velocity;
        private bool breakOnWall;
        // とげ(Spike の形)は、予告のあいだ地面の低い芽を点滅させ、出る瞬間に伸びる
        private bool rises;
        // 炎(Flame の形): 外・中・芯の 3 枚の炎を重ねて、ゆらめかせ、火の粉を出す
        private bool flame;
        private readonly System.Collections.Generic.List<Tongue> tongues = new System.Collections.Generic.List<Tongue>();
        private SpriteRenderer glowSr;
        private float emberTimer, ringTimer, wispTimer;
        // 溶岩の溜まり(Lava の形): 地面に残る赤熱した溶岩。ひび割れが脈打ち、泡がはじける
        private bool lava;

        private struct Tongue
        {
            public Transform T;
            public float X, Width, Height, Phase;
            public int Layer;
        }
        // 魔法の弾(Orb の形): 光の玉に、まわりのにじみ・芯・流れる光の粒・当たったときのはじけを付ける
        private bool magic;
        private Enemy_Fx.Shape kind;
        private Transform halo, runes;
        private float trailTimer, sparkleTimer;
        private Vector3 fullScale;
        private float bottomY;
        private Color color;
        private SpriteRenderer sr;
        private Collider2D col;

        public static Enemy_Hazard Spawn(Vector2 position, Vector2 size, Color color, float damage, Vector2 velocity,
            float lifetime, float telegraph = 0f, bool breakOnWall = false, Enemy_Fx.Shape shape = Enemy_Fx.Shape.Box)
        {
            if (square == null)
            {
                var tex = new Texture2D(1, 1);
                tex.SetPixel(0, 0, Color.white);
                tex.Apply();
                square = Sprite.Create(tex, new Rect(0, 0, 1, 1), new Vector2(0.5f, 0.5f), 1f);
            }

            var go = new GameObject("Hazard");
            go.transform.position = position;
            go.transform.localScale = size;
            var h = go.AddComponent<Enemy_Hazard>();
            h.sr = go.AddComponent<SpriteRenderer>();
            // 見た目の形(弾は円、とげは三角、氷はひし形など)。当たり判定は四角のまま
            h.sr.sprite = shape == Enemy_Fx.Shape.Box ? square : Enemy_Fx.Get(shape);
            if (Material != null) h.sr.sharedMaterial = Material;
            h.sr.sortingOrder = 5;
            h.col = go.AddComponent<BoxCollider2D>();
            h.col.isTrigger = true;
            go.AddComponent<Rigidbody2D>().bodyType = RigidbodyType2D.Kinematic;
            h.damage = damage;
            h.velocity = velocity;
            h.lifetime = lifetime;
            h.telegraph = telegraph;
            h.breakOnWall = breakOnWall;
            h.rises = shape == Enemy_Fx.Shape.Spike || shape == Enemy_Fx.Shape.Flame;
            h.flame = shape == Enemy_Fx.Shape.Flame;
            if (h.flame) h.BuildFlame(color, size);
            h.lava = shape == Enemy_Fx.Shape.Lava;
            if (h.lava) h.BuildLava(size);
            h.magic = shape == Enemy_Fx.Shape.Orb || shape == Enemy_Fx.Shape.Crystal || shape == Enemy_Fx.Shape.Fireball;
            h.kind = shape;
            if (h.magic) h.BuildBullet(color);
            // 氷の結晶は、進む向きに向ける
            if (shape == Enemy_Fx.Shape.Crystal && velocity != Vector2.zero)
                go.transform.rotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(velocity.y, velocity.x) * Mathf.Rad2Deg);
            h.fullScale = size;
            h.bottomY = position.y - size.y * 0.5f;
            h.color = color;
            h.Refresh();
            if (h.rises) h.AnimateSpike();
            return h;
        }

        // 足元の地面の Y を探す(Stats を持つものと trigger は無視)
        public static bool FindGround(Vector2 from, out float y)
        {
            foreach (var hit in Physics2D.RaycastAll(from, Vector2.down, 30f))
            {
                if (hit.collider.isTrigger || hit.collider.GetComponentInParent<Stats>() != null) continue;
                y = hit.point.y;
                return true;
            }
            y = 0f;
            return false;
        }

        // 見えているか: range 以内で、間に地形がない(needLine のとき)。見失っても memory 秒のあいだは見えているとする(lost は呼び出し側が持つ)
        public static bool Sees(Vector2 from, Vector2 to, float range, bool needLine, float memory, ref float lost)
        {
            bool visible = Vector2.Distance(from, to) < range;
            if (visible && needLine)
                foreach (var hit in Physics2D.LinecastAll(from, to))
                    if (!hit.collider.isTrigger && hit.collider.GetComponentInParent<Stats>() == null) { visible = false; break; }
            lost = visible ? memory : lost - Time.fixedDeltaTime;
            return lost > 0f;
        }

        // プレイヤーが落下蹴り中で、このまま敵に当たるか。当たるなら避ける向き(-1 / 1)を返す
        // 蹴りは斜め下へ一直線。着地点の近くで、蹴りの進路上に敵がいれば危険
        public static bool DiveThreat(Vector2 enemy, Vector2 player, Vector2 playerVelocity, out float escapeDir)
        {
            escapeDir = 0f;
            if (playerVelocity.y > -5f || Mathf.Abs(playerVelocity.x) < 8f) return false;
            float dy = Mathf.Max(0f, player.y - enemy.y);
            float land = player.x + playerVelocity.x * dy / -playerVelocity.y;
            bool ahead = (enemy.x - player.x) * Mathf.Sign(playerVelocity.x) > -1f;
            if (!ahead || Mathf.Abs(enemy.x - land) > 3f) return false;
            escapeDir = enemy.x >= land ? 1f : -1f;
            return true;
        }

        // 燃え盛る炎: 幅に応じた数の炎の舌を並べ、それぞれ 3 層(深い赤・金・白に近い芯)で重ねる。根元に赤い熱のにじみ
        private void BuildFlame(Color tint, Vector2 size)
        {
            var mat = Material != null ? Material : Lighting.Unlit;
            // 本体の絵は、根元の熱のにじみにする(横に広い赤い光)
            sr.sprite = Enemy_Fx.Get(Enemy_Fx.Shape.Orb);
            sr.sharedMaterial = mat;
            glowSr = sr;
            var gold = new Color(1f, 0.8f, 0.3f);
            var deep = Color.Lerp(tint, new Color(0.85f, 0.1f, 0.05f), 0.55f);
            var mid = Color.Lerp(tint, gold, 0.6f);
            var core = Color.Lerp(gold, new Color(1f, 0.97f, 0.85f), 0.75f);
            int count = Mathf.Clamp(Mathf.RoundToInt(size.x / 0.5f), 2, 9);
            for (int i = 0; i < count; i++)
            {
                float x = count == 1 ? 0f : Mathf.Lerp(-0.36f, 0.36f, i / (float)(count - 1));
                float width = Mathf.Min(1.1f, 1.7f / count + 0.18f);
                // 真ん中ほど高く、端ほど低い。ばらつきも付ける
                float height = Mathf.Lerp(1.05f, 0.62f, Mathf.Abs(x) / 0.36f) * Random.Range(0.85f, 1.1f);
                float phase = Random.Range(0f, 10f);
                AddTongue(x, width, height, phase, 0, deep, 1f, 5, mat);
                AddTongue(x, width, height, phase, 1, mid, 0.68f, 6, mat);
                AddTongue(x, width, height, phase, 2, core, 0.38f, 7, mat);
            }
        }

        private void AddTongue(float x, float width, float height, float phase, int layer, Color tint, float scale, int order, Material mat)
        {
            var g = new GameObject("Tongue");
            g.transform.SetParent(transform, false);
            var r = g.AddComponent<SpriteRenderer>();
            r.sprite = Enemy_Fx.Get(Enemy_Fx.Shape.Flame);
            r.sharedMaterial = mat;
            r.sortingOrder = order;
            r.color = tint;
            tongues.Add(new Tongue { T = g.transform, X = x, Width = width * scale, Height = height * scale, Phase = phase, Layer = layer });
        }

        // 燃え盛る動き: 舌ごとに伸び縮み・ゆれがばらばら。炎の先から小さな炎がちぎれて昇り、火の粉と魔法の渦が舞う
        private void AnimateFlame()
        {
            bool live = age >= telegraph;
            float t = age;
            for (int i = 0; i < tongues.Count; i++)
            {
                var tg = tongues[i];
                tg.T.gameObject.SetActive(live);
                // ノイズで、不規則に伸び縮みする(芯ほど速く)
                float speed = 5f + tg.Layer * 3f;
                float lick = 0.75f + 0.5f * Mathf.PerlinNoise(t * speed + tg.Phase, tg.Phase);
                float fat = 0.85f + 0.3f * Mathf.PerlinNoise(t * speed * 0.8f + 30f, tg.Phase * 1.7f);
                float sway = 0.045f * Mathf.Sin(t * (6f + tg.Layer) + tg.Phase);
                float sy = tg.Height * lick, sx = tg.Width * fat;
                tg.T.localScale = new Vector3(sx, sy, 1f);
                tg.T.localPosition = new Vector3(tg.X + sway, -0.5f + sy * 0.5f, 0f);
            }
            if (!live) return;

            var b = sr.bounds;
            float top = b.max.y;
            // 先からちぎれて昇る小さな炎
            wispTimer -= Time.deltaTime;
            if (wispTimer <= 0f)
            {
                wispTimer = 0.07f;
                var p = new Vector2(Random.Range(b.min.x, b.max.x) * 0.6f + b.center.x * 0.4f, Mathf.Lerp(b.center.y, top, Random.Range(0.4f, 0.95f)));
                Enemy_Fx.Burst(p, Enemy_Fx.Shape.Flame, new Color(1f, Random.Range(0.45f, 0.8f), 0.15f, 0.9f), Random.Range(0.35f, 0.6f), 0.5f, -0.7f, Random.Range(-12f, 12f), new Vector2(Random.Range(-0.4f, 0.4f), Random.Range(2.2f, 3.6f)));
            }
            emberTimer -= Time.deltaTime;
            if (emberTimer > 0f) return;
            emberTimer = 0.06f;
            Enemy_Fx.Ember(new Vector2(Random.Range(b.min.x, b.max.x), Random.Range(b.center.y, top)), new Color(1f, 0.85f, 0.4f, 0.95f));
            // 金色の輪が、炎のまわりを昇っていく(魔法の渦)
            ringTimer -= 0.06f;
            if (ringTimer <= 0f)
            {
                ringTimer = 0.18f;
                Enemy_Fx.RisingRing(new Vector2(b.center.x, b.min.y + 0.1f), Mathf.Max(0.6f, b.size.x * 0.9f), new Color(1f, 0.8f, 0.35f, 0.55f));
            }
        }

        // 溶岩の溜まり: 溶岩の絵だけ。殻が割れて、ひびが赤熱して脈打つ(丸い光や泡は出さない)
        private void BuildLava(Vector2 size)
        {
            sr.sharedMaterial = Material != null ? Material : Lighting.Unlit;
            sr.sortingOrder = 3;
        }

        private void AnimateLava()
        {
            bool live = age >= telegraph;
            float since = age - telegraph;
            // 熱を帯びていき(0.3 秒)、最後の 0.6 秒で冷めて暗くなりながら消える
            float heat = Mathf.Clamp01(since / 0.3f) * Mathf.Clamp01((lifetime - since) / 0.6f);
            float pulse = 0.92f + 0.08f * Mathf.Sin(age * 4f);
            sr.enabled = live;
            sr.color = new Color(Mathf.Lerp(0.45f, 1f, heat) * pulse, Mathf.Lerp(0.3f, 1f, heat) * pulse, Mathf.Lerp(0.3f, 1f, heat) * pulse, Mathf.Clamp01(heat * 3f + 0.15f));
        }

        // 弾の見た目を、属性ごとに組み立てる(紫=魔法 / 結晶=氷 / 火の玉=炎)
        private void BuildBullet(Color tint)
        {
            var mat = Material != null ? Material : Lighting.Unlit;
            sr.sharedMaterial = mat;
            switch (kind)
            {
                case Enemy_Fx.Shape.Crystal:
                    halo = AddGlow("Halo", new Color(0.6f, 0.85f, 1f), 2.6f, 0.3f, 4, mat);
                    AddGlow("Core", Color.white, 0.5f, 0.9f, 6, mat);
                    break;
                case Enemy_Fx.Shape.Fireball:
                    halo = AddGlow("Halo", new Color(1f, 0.35f, 0.1f), 3.2f, 0.4f, 4, mat);
                    AddGlow("Body", new Color(1f, 0.75f, 0.25f), 1.4f, 0.95f, 5, mat);
                    AddGlow("Core", new Color(1f, 0.97f, 0.85f), 0.6f, 1f, 6, mat);
                    break;
                default:
                    // 魔法の玉: にじみ、白い芯、まわりをまわる魔法の輪
                    halo = AddGlow("Halo", tint, 3.2f, 0.35f, 4, mat);
                    AddGlow("Core", Color.white, 0.55f, 0.95f, 6, mat);
                    runes = AddRing("Runes", tint, 2.1f, 7, mat);
                    break;
            }
        }

        private Transform AddRing(string name, Color tint, float scale, int order, Material mat)
        {
            var g = new GameObject(name);
            g.transform.SetParent(transform, false);
            g.transform.localScale = Vector3.one * scale;
            var r = g.AddComponent<SpriteRenderer>();
            r.sprite = Enemy_Fx.Get(Enemy_Fx.Shape.Sigil);
            r.sharedMaterial = mat;
            r.sortingOrder = order;
            r.color = new Color(tint.r, tint.g, tint.b, 0.85f);
            return g.transform;
        }

        private Transform AddGlow(string name, Color tint, float scale, float alpha, int order, Material mat)
        {
            var g = new GameObject(name);
            g.transform.SetParent(transform, false);
            g.transform.localScale = Vector3.one * scale;
            var r = g.AddComponent<SpriteRenderer>();
            r.sprite = Enemy_Fx.Get(Enemy_Fx.Shape.Orb);
            r.sharedMaterial = mat;
            r.sortingOrder = order;
            r.color = new Color(tint.r, tint.g, tint.b, alpha);
            return g.transform;
        }

        // 消えるとき: 当たったり壁に当たったときは、属性に合わせてはじける
        private void Kill(bool burst)
        {
            if (magic && burst)
            {
                Vector2 p = transform.position;
                switch (kind)
                {
                    case Enemy_Fx.Shape.Crystal:
                        // 氷: 結晶がくだけて、かけらが飛び散る
                        Enemy_Fx.Pop(p, Enemy_Fx.Shape.Snow, new Color(0.8f, 0.95f, 1f, 0.9f), 0.7f, 0.3f, 1.5f);
                        for (int i = 0; i < 6; i++)
                        {
                            float ang = Random.Range(0f, 360f);
                            Vector2 dir = new Vector2(Mathf.Cos(ang * Mathf.Deg2Rad), Mathf.Sin(ang * Mathf.Deg2Rad));
                            Enemy_Fx.Burst(p, Enemy_Fx.Shape.Crystal, new Color(0.75f, 0.92f, 1f, 0.95f), 0.3f, 0.4f, -0.5f, ang, dir * 4f, Random.Range(-360f, 360f));
                        }
                        break;
                    case Enemy_Fx.Shape.Fireball:
                        // 炎: 金色の輪と光が広がり、きらめきが舞い上がる
                        Enemy_Fx.Pop(p, Enemy_Fx.Shape.Orb, new Color(1f, 0.6f, 0.2f, 0.9f), 1.8f, 0.3f, 1.4f);
                        Enemy_Fx.Pop(p, Enemy_Fx.Shape.Ring, new Color(1f, 0.85f, 0.4f, 0.9f), 0.7f, 0.3f, 3.5f);
                        for (int i = 0; i < 7; i++) Enemy_Fx.Sparkle(p, new Color(1f, 0.85f, 0.4f), 0.28f, new Vector2(Random.Range(-2f, 2f), Random.Range(1f, 3.5f)));
                        break;
                    default:
                        Enemy_Fx.Pop(p, Enemy_Fx.Shape.Orb, new Color(color.r, color.g, color.b, 0.9f), 1.6f, 0.25f, 1.2f);
                        Enemy_Fx.Pop(p, Enemy_Fx.Shape.Sigil, new Color(color.r, color.g, color.b, 0.9f), 1.0f, 0.3f, 1.8f);
                        break;
                }
            }
            Destroy(gameObject);
        }

        private void Refresh()
        {
            bool live = age >= telegraph;
            col.enabled = live;
            sr.color = live ? color : new Color(color.r, color.g, color.b, 0.3f);
        }

        private void Update()
        {
            bool wasLive = age >= telegraph;
            age += Time.deltaTime;
            if (age >= telegraph + lifetime) { Kill(false); return; }
            if (!wasLive && age >= telegraph) Refresh();
            if (age >= telegraph) transform.position += (Vector3)(velocity * Time.deltaTime);
            if (rises) AnimateSpike();
            if (flame) AnimateFlame();
            if (lava) AnimateLava();
            if (magic && age >= telegraph) AnimateOrb();
        }

        // 弾の動き: にじみが脈打ち、輪がまわり、属性ごとの跡を後ろに残す
        private void AnimateOrb()
        {
            if (halo != null) halo.localScale = Vector3.one * ((kind == Enemy_Fx.Shape.Fireball ? 3.2f : 3f) + 0.5f * Mathf.Sin(age * 20f));
            if (runes != null) runes.Rotate(0f, 0f, -140f * Time.deltaTime);

            Vector2 v = velocity;
            Vector2 back = v.sqrMagnitude > 0.01f ? -v.normalized : Vector2.zero;
            float backAngle = Mathf.Atan2(back.y, back.x) * Mathf.Rad2Deg - 90f;

            trailTimer -= Time.deltaTime;
            if (trailTimer <= 0f)
            {
                trailTimer = 0.04f;
                Vector2 pos = (Vector2)transform.position + Random.insideUnitCircle * 0.1f;
                switch (kind)
                {
                    case Enemy_Fx.Shape.Crystal:
                        // 冷気のもや
                        Enemy_Fx.Pop(pos, Enemy_Fx.Shape.Orb, new Color(0.75f, 0.92f, 1f, 0.35f), 0.8f, 0.5f, 0.8f);
                        break;
                    case Enemy_Fx.Shape.Fireball:
                        // 後ろへなびく炎の舌
                        Enemy_Fx.Burst(pos, Enemy_Fx.Shape.Flame, new Color(1f, 0.5f, 0.15f, 0.85f), 0.8f, 0.3f, -0.7f, backAngle, back * 1.2f);
                        break;
                    default:
                        Enemy_Fx.Pop(pos, Enemy_Fx.Shape.Orb, new Color(color.r, color.g, color.b, 0.7f), 0.5f, 0.35f, -0.8f);
                        break;
                }
            }

            sparkleTimer -= Time.deltaTime;
            if (sparkleTimer <= 0f)
            {
                sparkleTimer = 0.1f;
                Vector2 pos = (Vector2)transform.position + Random.insideUnitCircle * 0.25f;
                Color c = kind == Enemy_Fx.Shape.Crystal ? new Color(0.9f, 0.98f, 1f) : kind == Enemy_Fx.Shape.Fireball ? new Color(1f, 0.85f, 0.4f) : new Color(1f, 0.9f, 1f);
                Enemy_Fx.Sparkle(pos, c, 0.2f, back * 0.6f + new Vector2(0f, kind == Enemy_Fx.Shape.Crystal ? -0.8f : 0.8f));
            }
        }

        // 予告のあいだ: 低い芽が点滅(高さ 25〜35%)。出る瞬間: 0.08 秒で最後まで伸びる(当たり判定も伸びる)
        private void AnimateSpike()
        {
            // 予告のあいだは、とげを見せない(範囲の枠と満ちていく帯が予告)。出る瞬間に 0.08 秒で伸びる(当たり判定も伸びる)
            float height = age < telegraph ? 0.05f : 0.2f + 0.8f * Mathf.Clamp01((age - telegraph) / 0.08f);
            sr.color = age < telegraph ? new Color(color.r, color.g, color.b, 0f) : (flame ? new Color(color.r, color.g * 0.6f, color.b, 0.5f) : color);
            transform.localScale = new Vector3(fullScale.x, fullScale.y * height, 1f);
            var p = transform.position;
            p.y = bottomY + fullScale.y * height * 0.5f;
            transform.position = p;
        }

        private void OnTriggerStay2D(Collider2D other)
        {
            if (other.isTrigger) return;
            if (PlayerController.TryGetFromCollider(other, out var player))
            {
                float dir = Mathf.Sign(player.transform.position.x - transform.position.x);
                player.Stats.TakeDamage(damage, new Vector2(dir * 6f, 8f), Team.Enemy);
                if (breakOnWall) Kill(true);
            }
            else if (breakOnWall && other.GetComponentInParent<Stats>() == null) Kill(true);
        }
    }
}
