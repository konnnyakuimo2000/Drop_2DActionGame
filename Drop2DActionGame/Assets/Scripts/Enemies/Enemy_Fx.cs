using UnityEngine;

namespace Drop
{
    // 敵の能力を見て分かるようにする演出の部品: 図形のスプライト(円・輪・とげ・ひし形)と、短く消える飾りを作る
    // 絵は実行時に作る(画像ファイルなし)。光の影響を受けない材質で描くので、暗い洞窟でも見える
    public static class Enemy_Fx
    {
        // Spike: 世界観に合うとげ(根元が暗く、先が明るいトゲの束) / Orb: ふんわり光る魔法の玉 / Panel: 角の丸い面(下が薄く、上が濃い) / Flame: ゆらめく炎の舌 / SlashR・SlashL: 右・左へ薙ぐ三日月 / Sigil: 魔法陣(輪と六芒星)/ Snow: 雪の結晶 / Crystal: 氷の結晶(右向きの細長い菱形)/ Fireball: 火の玉(Orb と同じ形)/ Lava: 赤熱した溶岩の溜まり(色つき。ひびが明るく光る)
        public enum Shape { Box, Circle, Ring, Spike, Diamond, Orb, Panel, Flame, SlashR, SlashL, Sigil, Snow, Crystal, Fireball, Lava }

        private static readonly Sprite[] cache = new Sprite[15];

        public static Sprite Get(Shape shape)
        {
            int i = (int)shape;
            if (cache[i] != null) return cache[i];
            // 細い線の魔法陣と結晶は、細かく作る
            int n = (shape == Shape.Sigil || shape == Shape.Snow) ? 128 : 64;
            var tex = new Texture2D(n, n, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.DontSave };
            var pixels = new Color32[n * n];
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float u = (x + 0.5f) / n, v = (y + 0.5f) / n;
                    float d = Mathf.Sqrt((u - 0.5f) * (u - 0.5f) + (v - 0.5f) * (v - 0.5f));
                    float a, shade = 1f;
                    switch (shape)
                    {
                        case Shape.Circle: a = Mathf.Clamp01((0.5f - d) * n * 0.5f); break;
                        case Shape.Ring: a = Mathf.Clamp01((0.5f - d) * n * 0.5f) * Mathf.Clamp01((d - 0.36f) * n * 0.5f); break;
                        case Shape.Diamond: a = Mathf.Clamp01((0.5f - (Mathf.Abs(u - 0.5f) + Mathf.Abs(v - 0.5f))) * n * 0.5f); break;
                        case Shape.Orb:
                        case Shape.Fireball:
                            // 中心が濃く、外へなめらかに消える光の玉
                            a = Mathf.Pow(Mathf.Clamp01(1f - d * 2f), 1.6f);
                            break;
                        case Shape.Spike: a = Thorns(u, v, out shade); break;
                        case Shape.Sigil: a = Sigil(u, v); break;
                        case Shape.Snow: a = Snowflake(u, v); break;
                        case Shape.Crystal:
                            {
                                // 右を向いた細長い菱形。上半分を明るくして、面があるように見せる
                                float k = Mathf.Abs(u - 0.5f) / 0.5f + Mathf.Abs(v - 0.5f) / 0.17f;
                                a = Mathf.Clamp01((1f - k) * 6f);
                                shade = v > 0.5f ? 1f : 0.72f;
                                break;
                            }
                        case Shape.Flame:
                            {
                                // 下が太く、上へ細くなる炎の舌。先は少し曲がる。縁はやわらかい
                                // 太い根元からS字にくねって、鋭い先へ向かう。先ほど細く、根元ほど明るくない(下を少し暗く)
                                float center = 0.5f + 0.13f * Mathf.Sin(v * 4.2f + 0.4f) * v;
                                float half = 0.44f * Mathf.Pow(Mathf.Sin(Mathf.PI * Mathf.Pow(v, 0.55f)), 0.9f) * (1f - 0.35f * v);
                                a = Mathf.Clamp01((half - Mathf.Abs(u - center)) * n * 0.35f);
                                shade = 0.8f + 0.2f * v;
                                break;
                            }
                        case Shape.SlashR:
                        case Shape.SlashL:
                            {
                                // 炎の三日月: 外側の縁が炎のようにぎざぎざで、外は暗い赤、内側の縁ほど熱く(橙から白っぽい黄)光る
                                float sx = shape == Shape.SlashR ? 1f : -1f;
                                float cx = 0.5f - sx * 0.18f;
                                float px = (u - 0.5f) * sx, py = v - 0.5f;
                                float outer = Mathf.Sqrt(px * px + py * py);
                                float ang = Mathf.Atan2(py, px);
                                float rim = 0.5f - 0.055f * (0.5f + 0.5f * Mathf.Sin(ang * 12f + 1f)) - 0.04f * Mathf.PerlinNoise(ang * 4f + 8f, 2.3f);
                                float inner = Mathf.Sqrt((u - cx) * (u - cx) + (v - 0.5f) * (v - 0.5f));
                                bool front = px > -0.05f;
                                a = front ? Mathf.Clamp01((rim - outer) * n * 0.5f) * Mathf.Clamp01((inner - 0.4f) * n * 0.5f) : 0f;
                                float hot = Mathf.Clamp01(1f - (inner - 0.4f) * 7f);
                                float edge = Mathf.Clamp01((rim - outer) * 10f);
                                var c = Color.Lerp(new Color(0.7f, 0.08f, 0.03f), new Color(1f, 0.48f, 0.1f), edge);
                                c = Color.Lerp(c, new Color(1f, 0.95f, 0.7f), hot * hot);
                                pixels[y * n + x] = new Color32((byte)(c.r * 255f), (byte)(c.g * 255f), (byte)(c.b * 255f), (byte)(a * 255f));
                                continue;
                            }
                        case Shape.Panel:
                            {
                                // 角の丸い四角(縁はなめらか)。下は薄く、上へ行くほど濃く、いちばん上に明るい線
                                float r = 0.14f;
                                float qx = Mathf.Abs(u - 0.5f) - (0.5f - r), qy = Mathf.Abs(v - 0.5f) - (0.5f - r);
                                float dist = Mathf.Sqrt(Mathf.Max(qx, 0f) * Mathf.Max(qx, 0f) + Mathf.Max(qy, 0f) * Mathf.Max(qy, 0f)) - r;
                                a = Mathf.Clamp01(-dist * n * 0.5f) * (0.3f + 0.7f * v * v);
                                if (v > 0.9f) { a = Mathf.Min(1f, a + (v - 0.9f) * 6f * Mathf.Clamp01(-dist * n * 0.5f)); shade = 1f; }
                                break;
                            }
                        case Shape.Lava:
                            {
                                // 溶岩の溜まり: 横に広い、上がでこぼこの塊。割れ目(ボロノイの境目)が明るく光り、黒っぽい殻が割れて見える
                                float bump = 0.55f + 0.18f * Mathf.Sin(u * 17f) + 0.12f * Mathf.Sin(u * 41f + 1.3f);
                                float prof = Mathf.Pow(Mathf.Clamp01(1f - Mathf.Pow(Mathf.Abs(u - 0.5f) * 2f, 2.6f)), 0.5f) * bump;
                                a = Mathf.Clamp01((prof - v) * n * 0.4f);
                                float crack = Cracks(u * 6f, v * 3f);
                                // 目立つように、全体を明るく鮮やかにする(殻も赤橙、ひびは黄色く光る)
                                var crust = new Color(0.55f, 0.1f, 0.03f);
                                var orange = new Color(1f, 0.38f, 0.04f);
                                var yellow = new Color(1f, 0.92f, 0.45f);
                                var lava = Color.Lerp(crust, orange, Mathf.Pow(crack, 0.35f));
                                lava = Color.Lerp(lava, yellow, Mathf.Clamp01((crack - 0.45f) * 2.2f));
                                // 上のふちは、黄白色に光る(地面に残った溶岩の輪郭がはっきり見える)
                                lava = Color.Lerp(lava, yellow, Mathf.Clamp01((v - (prof - 0.1f)) * 9f));
                                pixels[y * n + x] = new Color32((byte)(lava.r * 255f), (byte)(lava.g * 255f), (byte)(lava.b * 255f), (byte)(a * 255f));
                                continue;
                            }
                        default: a = 1f; break;
                    }
                    byte g = (byte)(Mathf.Clamp01(shade) * 255f);
                    pixels[y * n + x] = new Color32(g, g, g, (byte)(a * 255f));
                }
            tex.SetPixels32(pixels);
            tex.Apply();
            var sprite = Sprite.Create(tex, new Rect(0, 0, n, n), new Vector2(0.5f, 0.5f), n);
            sprite.hideFlags = HideFlags.DontSave;
            cache[i] = sprite;
            return sprite;
        }

        private static float CellHash(int x, int y, int k) => Mathf.Abs(Mathf.Sin(x * 127.1f + y * 311.7f + k * 74.7f) * 43758.5453f) % 1f;

        // 割れ目の明るさ(0〜1): ボロノイ図の、いちばん近い点と 2 番目に近い点の距離の差が小さい所(境目)ほど明るい
        private static float Cracks(float x, float y)
        {
            int cx = Mathf.FloorToInt(x), cy = Mathf.FloorToInt(y);
            float f1 = 9f, f2 = 9f;
            for (int j = -1; j <= 1; j++)
                for (int i = -1; i <= 1; i++)
                {
                    float px = cx + i + CellHash(cx + i, cy + j, 0), py = cy + j + CellHash(cx + i, cy + j, 1);
                    float d = Mathf.Sqrt((x - px) * (x - px) + (y - py) * (y - py));
                    if (d < f1) { f2 = f1; f1 = d; } else if (d < f2) f2 = d;
                }
            return Mathf.Clamp01(1f - (f2 - f1) * 4.5f);
        }

        // 線分(ax,ay)-(bx,by)までの距離
        private static float SegDist(float px, float py, float ax, float ay, float bx, float by)
        {
            float vx = bx - ax, vy = by - ay;
            float t = Mathf.Clamp01(((px - ax) * vx + (py - ay) * vy) / (vx * vx + vy * vy));
            float dx = px - (ax + vx * t), dy = py - (ay + vy * t);
            return Mathf.Sqrt(dx * dx + dy * dy);
        }

        // 魔法陣: 二重の輪と、六芒星(三角形を 2 つ重ねたもの)、中心の点
        private static float Sigil(float u, float v)
        {
            float x = u - 0.5f, y = v - 0.5f, d = Mathf.Sqrt(x * x + y * y);
            float line = 0.011f;
            float a = 0f;
            a = Mathf.Max(a, Edge(Mathf.Abs(d - 0.485f), line));
            a = Mathf.Max(a, Edge(Mathf.Abs(d - 0.445f), line * 0.7f));
            a = Mathf.Max(a, Edge(Mathf.Abs(d - 0.30f), line * 0.8f));
            for (int tri = 0; tri < 2; tri++)
                for (int i = 0; i < 3; i++)
                {
                    float a0 = (tri * 60f + i * 120f + 90f) * Mathf.Deg2Rad, a1 = (tri * 60f + (i + 1) * 120f + 90f) * Mathf.Deg2Rad;
                    float r = 0.44f;
                    a = Mathf.Max(a, Edge(SegDist(x, y, Mathf.Cos(a0) * r, Mathf.Sin(a0) * r, Mathf.Cos(a1) * r, Mathf.Sin(a1) * r), line));
                }
            a = Mathf.Max(a, Edge(d - 0.03f, 0.004f) * 0f + Mathf.Clamp01((0.035f - d) * 40f));
            // 輪の外側の小さな印(8 か所)
            for (int i = 0; i < 8; i++)
            {
                float ang = i * 45f * Mathf.Deg2Rad;
                a = Mathf.Max(a, Mathf.Clamp01((0.018f - Mathf.Sqrt((x - Mathf.Cos(ang) * 0.385f) * (x - Mathf.Cos(ang) * 0.385f) + (y - Mathf.Sin(ang) * 0.385f) * (y - Mathf.Sin(ang) * 0.385f))) * 60f));
            }
            return a;
        }

        // 雪の結晶: 6 本の腕と、それぞれの枝
        private static float Snowflake(float u, float v)
        {
            float x = u - 0.5f, y = v - 0.5f;
            float a = 0f, line = 0.014f;
            for (int i = 0; i < 6; i++)
            {
                float ang = i * 60f * Mathf.Deg2Rad;
                float ca = Mathf.Cos(ang), sa = Mathf.Sin(ang);
                a = Mathf.Max(a, Edge(SegDist(x, y, 0f, 0f, ca * 0.47f, sa * 0.47f), line));
                foreach (float at in new[] { 0.22f, 0.34f })
                    foreach (float side in new[] { -1f, 1f })
                    {
                        float bx = ca * at, by = sa * at;
                        float ba = ang + side * 60f * Mathf.Deg2Rad;
                        float len = at > 0.3f ? 0.07f : 0.1f;
                        a = Mathf.Max(a, Edge(SegDist(x, y, bx, by, bx + Mathf.Cos(ba) * len, by + Mathf.Sin(ba) * len), line * 0.8f));
                    }
            }
            return a;
        }

        // 線からの距離 d を、なめらかな縁の濃さにする(half 以内が線)
        private static float Edge(float d, float half) => Mathf.Clamp01((half - d) * 64f * 0.6f + 0.5f) * (d < half + 0.02f ? 1f : 0f);

        // 3 本のトゲの束。真ん中が一番高い。根元は暗く先は明るい(色をかけると、先が光って見える)。左の縁は少し明るい
        private static float Thorns(float u, float v, out float shade)
        {
            float[] cx = { 0.2f, 0.5f, 0.8f };
            float[] height = { 0.68f, 1f, 0.78f };
            float[] half = { 0.17f, 0.2f, 0.17f };
            float best = 0f;
            shade = 0.3f;
            for (int i = 0; i < 3; i++)
            {
                if (v > height[i]) continue;
                float w = half[i] * (1f - v / height[i]);
                float edge = (w - Mathf.Abs(u - cx[i])) * 64f * 0.5f;
                float a = Mathf.Clamp01(edge);
                if (a <= best) continue;
                best = a;
                float tip = Mathf.Clamp01(v / height[i]);
                shade = 0.3f + 0.7f * tip * tip + (u < cx[i] ? 0.18f : 0f);
            }
            return best;
        }

        private static Material Mat => Enemy_Hazard.Material != null ? Enemy_Hazard.Material : Lighting.Unlit;

        private static Enemy_FxItem Make(string name, Shape shape, Color color, float size, float duration, float grow, bool pulse, int order)
        {
            var go = new GameObject(name);
            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = Get(shape);
            sr.sharedMaterial = Mat;
            sr.sortingOrder = order;
            sr.color = color;
            var item = go.AddComponent<Enemy_FxItem>();
            item.Init(sr, color, size, duration, grow, pulse);
            return item;
        }

        // その場に出て、広がり(grow > 0)か縮み(grow < 0)ながら消える
        public static void Pop(Vector2 position, Shape shape, Color color, float size, float duration, float grow = 1f)
        {
            var item = Make("Fx", shape, color, size, duration, grow, false, 20);
            item.transform.position = position;
        }

        // 向き(rotation)・流れる向き(drift)・回転(spin)を指定できる飾り
        public static void Burst(Vector2 position, Shape shape, Color color, float size, float duration, float grow, float rotation, Vector2 drift, float spin = 0f)
        {
            var item = Make("Fx", shape, color, size, duration, grow, false, 21);
            item.transform.position = position;
            item.transform.rotation = Quaternion.Euler(0f, 0f, rotation);
            item.Drift(drift);
            item.Spin(spin);
        }

        // きらめき: ひし形が、ゆっくり回りながら、少し流れて消える
        public static void Sparkle(Vector2 position, Color color, float size, Vector2 drift)
        {
            Burst(position, Shape.Diamond, color, size, 0.6f, -0.7f, Random.Range(0f, 90f), drift, Random.Range(-240f, 240f));
        }

        // 焦げて赤熱した地面(ダメージなし): delay 秒後に熱を帯び、duration かけて冷めていく
        public static void Scorch(Vector2 groundPoint, float width, float duration, float delay = 0f)
        {
            var item = Make("Scorch", Shape.Lava, new Color(1f, 1f, 1f, 0.9f), 1f, duration, 0f, false, 3).Hide(delay);
            item.Stretch(width, Mathf.Max(0.45f, width * 0.3f));
            item.transform.position = new Vector2(groundPoint.x, groundPoint.y + Mathf.Max(0.45f, width * 0.3f) * 0.45f);
        }

        // 魔法陣(地面に描いた輪を斜めから見たように、つぶれて回る)。delay 秒後に現れ、duration のあいだ出る
        public static void MagicCircle(Vector2 center, Shape shape, float radius, float duration, Color color, float delay = 0f)
        {
            var parent = new GameObject("MagicCircle");
            parent.transform.position = new Vector3(center.x, center.y + 0.04f, 0f);
            parent.transform.localScale = new Vector3(radius * 2f, radius * 2f * 0.28f, 1f);
            var sr = new GameObject("Sigil").AddComponent<SpriteRenderer>();
            sr.transform.SetParent(parent.transform, false);
            sr.sprite = Get(shape);
            sr.sharedMaterial = Mat;
            sr.sortingOrder = 4;
            sr.color = color;
            var item = sr.gameObject.AddComponent<Enemy_FxItem>();
            item.Init(sr, color, 0f, duration, 0f, false);
            item.Hide(delay);
            item.Spin(shape == Shape.Snow ? -25f : 35f);
            Object.Destroy(parent, duration + 0.1f);
        }

        // 立ちのぼる輪: 横に広い輪が、上へ昇りながら消える(魔法の渦)
        public static void RisingRing(Vector2 position, float width, Color color)
        {
            var item = Make("RisingRing", Shape.Ring, color, width, 0.55f, 0.3f, false, 21);
            item.Stretch(width, width * 0.3f);
            item.transform.position = position;
            item.Drift(new Vector2(0f, 2.6f));
        }

        // 火の粉: 金色のきらめきが、ゆらぎながら上へ昇って消える
        public static void Ember(Vector2 position, Color color, float size = 0.22f)
        {
            Sparkle(position, color, size * 1.5f, new Vector2(Random.Range(-0.5f, 0.5f), Random.Range(1.2f, 2.4f)));
        }

        // 敵について動く飾り。pulse なら点滅しながら、duration のあいだ出続ける
        public static Enemy_FxItem Attach(Transform owner, Vector3 localPosition, Shape shape, Color color, float size, float duration, float grow = 0f, bool pulse = false)
        {
            var item = Make("Fx", shape, color, size, duration, grow, pulse, OrderOf(owner) + 2);
            item.transform.SetParent(owner, false);
            item.transform.localPosition = localPosition;
            item.Compensate(owner);
            return item;
        }

        // 攻撃の範囲の予告(ほかのゲームでよくある形): 角の金具で範囲を示し、中が下から満ちていく。満ちきったら攻撃が出る
        // bottomCenter は範囲の下の真ん中、size は範囲の大きさ。delay 秒後から点灯して満ち始める
        public static void Zone(Vector2 bottomCenter, Vector2 size, float duration, Color color, float delay = 0f)
        {
            var bright = new Color(Mathf.Lerp(color.r, 1f, 0.35f), Mathf.Lerp(color.g, 1f, 0.35f), Mathf.Lerp(color.b, 1f, 0.35f), 0.95f);
            float x0 = bottomCenter.x - size.x * 0.5f, x1 = bottomCenter.x + size.x * 0.5f, y0 = bottomCenter.y, y1 = bottomCenter.y + size.y;

            // 地面のぼんやりした光(地面に注意を向ける)
            var glow = Make("ZoneGlow", Shape.Orb, new Color(color.r, color.g, color.b, 0.7f), 1f, duration, 0f, true, 5).Hide(delay);
            glow.Stretch(size.x * 2.2f, 0.5f);
            glow.transform.position = new Vector2(bottomCenter.x, y0 + 0.05f);

            // 中の面: 下から満ちていく。縁はなめらかで、満ちた先端に明るい線が出る
            var fill = Make("ZoneFill", Shape.Panel, new Color(color.r, color.g, color.b, 0.75f), 1f, duration, 0f, false, 5).Hide(delay);
            fill.transform.position = bottomCenter;
            fill.RiseFill(y0, size.x * 0.92f, size.y);

            // 四隅の金具(L 字)。点滅して、範囲の広さを示す
            float lx = Mathf.Min(0.3f, size.x * 0.4f), ly = Mathf.Min(0.4f, size.y * 0.3f), th = 0.06f;
            void Corner(float cx, float cy, int sx, int sy)
            {
                var h = Make("ZoneCorner", Shape.Box, bright, 0.2f, duration, 0f, true, 7).Hide(delay);
                h.Stretch(lx, th);
                h.transform.position = new Vector2(cx + sx * lx * 0.5f, cy);
                var v = Make("ZoneCorner", Shape.Box, bright, 0.2f, duration, 0f, true, 7).Hide(delay);
                v.Stretch(th, ly);
                v.transform.position = new Vector2(cx, cy + sy * ly * 0.5f);
            }
            Corner(x0, y0, 1, 1);
            Corner(x1, y0, -1, 1);
            Corner(x0, y1, 1, -1);
            Corner(x1, y1, -1, -1);
        }

        // 頭の上に「!」を出す(攻撃の予告)
        public static void Exclaim(Transform owner, Color color, float duration)
        {
            float top = HeadHeight(owner);
            Attach(owner, new Vector3(0f, top + 0.3f, 0f), Shape.Box, color, 0.16f, duration, 0f, true).Stretch(0.16f, 0.5f);
            Attach(owner, new Vector3(0f, top - 0.1f, 0f), Shape.Circle, color, 0.2f, duration, 0f, true);
        }

        // 頭の上をまわる星(動けない・隙があるしるし)
        public static void Stars(Transform owner, float duration)
        {
            float top = HeadHeight(owner);
            for (int i = 0; i < 3; i++)
            {
                var item = Attach(owner, new Vector3(0f, top, 0f), Shape.Diamond, new Color(1f, 0.9f, 0.3f), 0.22f, duration, 0f, false);
                item.Orbit(0.45f, 5f, i * Mathf.PI * 2f / 3f, top);
            }
        }

        // 動きの跡の残像(突進中などに、少しずつ出す)
        public static void AfterImage(SpriteRenderer source, Color color)
        {
            if (source == null || source.sprite == null) return;
            var go = new GameObject("AfterImage");
            go.transform.SetPositionAndRotation(source.transform.position, source.transform.rotation);
            go.transform.localScale = source.transform.lossyScale;
            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = source.sprite;
            sr.flipX = source.flipX;
            sr.sharedMaterial = Mat;
            sr.sortingOrder = source.sortingOrder - 1;
            sr.color = color;
            go.AddComponent<Enemy_FxItem>().Init(sr, color, 0f, 0.25f, 0f, false);
        }

        private static int OrderOf(Transform owner)
        {
            var sr = owner.GetComponentInChildren<SpriteRenderer>();
            return sr != null ? sr.sortingOrder : 10;
        }

        // 親の位置から見た、頭の高さ(親の拡大率を除いた値)
        private static float HeadHeight(Transform owner)
        {
            var sr = owner.GetComponentInChildren<SpriteRenderer>();
            float scale = Mathf.Max(owner.lossyScale.y, 0.01f);
            return sr != null ? (sr.bounds.max.y - owner.position.y) / scale : 0.8f;
        }
    }

    // 短く消える飾り 1 つ分。大きさの変化・点滅・まわる動きを持つ
    public class Enemy_FxItem : MonoBehaviour
    {
        private SpriteRenderer sr;
        private Color color;
        private float size, duration, grow, t, divide = 1f, orbitRadius, orbitSpeed, orbitPhase, orbitCenterY;
        private bool pulse, animateScale;
        private float delay, riseBottom, riseHeight, riseWidth;
        private Vector2 drift;
        private float spin;
        private Vector2 stretch = Vector2.one;

        public void Init(SpriteRenderer renderer, Color tint, float baseSize, float lifetime, float growth, bool blink)
        {
            sr = renderer;
            color = tint;
            size = baseSize;
            duration = Mathf.Max(lifetime, 0.01f);
            grow = growth;
            pulse = blink;
            animateScale = baseSize > 0f;
            if (animateScale) transform.localScale = Vector3.one * baseSize;
        }

        // 親が拡大されていても、見た目の大きさが変わらないようにする
        public void Compensate(Transform owner)
        {
            divide = Mathf.Max(owner.lossyScale.x, 0.01f);
            if (animateScale) transform.localScale = Vector3.one * size / divide;
        }

        // 下から上へ満ちていく帯(攻撃までの時間を見せる): bottomY から height まで、duration かけて伸びる
        public Enemy_FxItem RiseFill(float bottomY, float width, float height)
        {
            riseBottom = bottomY;
            riseWidth = width;
            riseHeight = height;
            return this;
        }

        // 毎秒 degrees 度ずつ回す
        public Enemy_FxItem Spin(float degrees)
        {
            spin = degrees;
            return this;
        }

        // 毎秒 velocity ずつ動かす(火の粉など)
        public Enemy_FxItem Drift(Vector2 velocity)
        {
            drift = velocity;
            return this;
        }

        // 作られてから delay 秒のあいだは見せない(順番に点灯させるため)
        public Enemy_FxItem Hide(float seconds)
        {
            delay = seconds;
            if (sr != null && seconds > 0f) sr.enabled = false;
            return this;
        }

        public void Stretch(float width, float height) => stretch = new Vector2(width / size, height / size);

        public void Orbit(float radius, float speed, float phase, float centerY)
        {
            orbitRadius = radius;
            orbitSpeed = speed;
            orbitPhase = phase;
            orbitCenterY = centerY;
        }

        private void Update()
        {
            t += Time.deltaTime;
            float k = t / duration;
            if (k >= 1f) { Destroy(gameObject); return; }
            if (t < delay) return;
            sr.enabled = true;
            if (drift != Vector2.zero) transform.position += (Vector3)(drift * Time.deltaTime);
            if (spin != 0f) transform.Rotate(0f, 0f, spin * Time.deltaTime);
            if (riseHeight > 0f)
            {
                float span = Mathf.Max(duration - delay, 0.01f);
                float h = Mathf.Max(0.001f, riseHeight * Mathf.Clamp01((t - delay) / span));
                transform.localScale = new Vector3(riseWidth, h, 1f);
                transform.position = new Vector3(transform.position.x, riseBottom + h * 0.5f, transform.position.z);
                sr.color = color;
                return;
            }
            float fade = pulse ? 0.65f + 0.35f * Mathf.Sin(t * 16f) : 1f - k;
            sr.color = new Color(color.r, color.g, color.b, color.a * fade);
            if (animateScale)
            {
                float s = size * Mathf.Max(0.05f, 1f + grow * k) / divide;
                transform.localScale = new Vector3(s * stretch.x, s * stretch.y, 1f);
            }
            if (orbitRadius > 0f)
            {
                float a = orbitPhase + t * orbitSpeed;
                transform.localPosition = new Vector3(Mathf.Cos(a) * orbitRadius / divide, orbitCenterY + Mathf.Sin(a) * 0.15f, 0f);
            }
        }
    }
}
