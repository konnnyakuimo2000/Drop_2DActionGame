using UnityEngine;

namespace Drop
{
    // 敵の能力を見て分かるようにする演出の部品: 図形のスプライト(円・輪・とげ・ひし形)と、短く消える飾りを作る
    // 絵は実行時に作る(画像ファイルなし)。光の影響を受けない材質で描くので、暗い洞窟でも見える
    public static class Enemy_Fx
    {
        // Spike: 世界観に合うとげ(根元が暗く、先が明るいトゲの束) / Orb: ふんわり光る魔法の玉 / Panel: 角の丸い面(下が薄く、上が濃い)
        public enum Shape { Box, Circle, Ring, Spike, Diamond, Orb, Panel }

        private static readonly Sprite[] cache = new Sprite[7];

        public static Sprite Get(Shape shape)
        {
            int i = (int)shape;
            if (cache[i] != null) return cache[i];
            const int n = 64;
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
                            // 中心が濃く、外へなめらかに消える光の玉
                            a = Mathf.Pow(Mathf.Clamp01(1f - d * 2f), 1.6f);
                            break;
                        case Shape.Spike: a = Thorns(u, v, out shade); break;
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
