using UnityEngine;

namespace Drop
{
    // 敵の能力を見て分かるようにする演出の部品: 図形のスプライト(円・輪・とげ・ひし形)と、短く消える飾りを作る
    // 絵は実行時に作る(画像ファイルなし)。光の影響を受けない材質で描くので、暗い洞窟でも見える
    public static class Enemy_Fx
    {
        public enum Shape { Box, Circle, Ring, Spike, Diamond }

        private static readonly Sprite[] cache = new Sprite[5];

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
                    float a;
                    switch (shape)
                    {
                        case Shape.Circle: a = Mathf.Clamp01((0.5f - d) * n * 0.5f); break;
                        case Shape.Ring: a = Mathf.Clamp01((0.5f - d) * n * 0.5f) * Mathf.Clamp01((d - 0.36f) * n * 0.5f); break;
                        case Shape.Spike: a = Mathf.Clamp01((0.5f * (1f - v) - Mathf.Abs(u - 0.5f)) * n * 0.5f); break;
                        case Shape.Diamond: a = Mathf.Clamp01((0.5f - (Mathf.Abs(u - 0.5f) + Mathf.Abs(v - 0.5f))) * n * 0.5f); break;
                        default: a = 1f; break;
                    }
                    pixels[y * n + x] = new Color32(255, 255, 255, (byte)(a * 255f));
                }
            tex.SetPixels32(pixels);
            tex.Apply();
            var sprite = Sprite.Create(tex, new Rect(0, 0, n, n), new Vector2(0.5f, 0.5f), n);
            sprite.hideFlags = HideFlags.DontSave;
            cache[i] = sprite;
            return sprite;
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
