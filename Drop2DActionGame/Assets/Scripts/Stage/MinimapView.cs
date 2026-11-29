using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace Drop
{
    // 画面の右上に、ステージ全体の地図を出す。歩いたまわりだけが見えるようになる(まだ行っていない所は暗いまま)
    // 岩はバイオームの色で塗り、プレイヤー・敵・印(MinimapMarker)・カメラの見えている範囲を重ねる
    // StageGenerator がないシーンでは何もしない。画面は実行時に作る
    public class MinimapView : MonoBehaviour
    {
        [SerializeField] private Vector2 size = new Vector2(500f, 130f);
        [SerializeField] private Vector2 margin = new Vector2(24f, 24f);
        // この半径(マス)のまわりが見えるようになる
        [SerializeField] private int revealRadius = 13;
        [SerializeField] private Color fogColor = new Color(0.04f, 0.035f, 0.06f, 0.95f);
        [SerializeField] private Color airColor = new Color(0.1f, 0.09f, 0.14f, 0.9f);
        [SerializeField] private Color playerColor = new Color(1f, 0.95f, 0.6f, 1f);
        [SerializeField] private Color enemyColor = new Color(1f, 0.35f, 0.35f, 1f);
        [SerializeField] private Color viewColor = new Color(1f, 1f, 1f, 0.12f);
        [SerializeField] private float enemyScanInterval = 0.25f;

        private readonly List<Stats> enemies = new List<Stats>();
        private readonly List<RectTransform> enemyDots = new List<RectTransform>();
        private readonly List<RectTransform> markerDots = new List<RectTransform>();
        private StageGenerator stage;
        private RectTransform canvasRoot;
        private RectTransform map;
        private RectTransform playerDot;
        private RectTransform view;
        private Texture2D texture;
        private Color32[] full;
        private Color32[] shown;
        private bool[] revealed;
        private RectInt bounds;
        private bool dirty;
        private float scanTimer;
        private float revealTimer;

        private void Start()
        {
            stage = FindAnyObjectByType<StageGenerator>();
            if (stage == null || !stage.IsGenerated)
            {
                enabled = false;
                return;
            }
            Build();
        }

        private void OnDestroy()
        {
            if (canvasRoot != null) Destroy(canvasRoot.gameObject);
            if (texture != null) Destroy(texture);
        }

        private void Build()
        {
            bounds = stage.CellBounds;
            texture = new Texture2D(bounds.width, bounds.height, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
            full = new Color32[bounds.width * bounds.height];
            shown = new Color32[full.Length];
            revealed = new bool[full.Length];
            for (int y = 0; y < bounds.height; y++)
                for (int x = 0; x < bounds.width; x++)
                {
                    int wx = bounds.xMin + x, wy = bounds.yMin + y;
                    int i = y * bounds.width + x;
                    full[i] = stage.IsSolid(wx, wy) ? RockColor(stage.BiomeAt(wx)) : (Color32)airColor;
                    shown[i] = fogColor;
                }
            texture.SetPixels32(shown);
            texture.Apply();

            canvasRoot = UiKit.CreateCanvas("Minimap", -1);
            // 枠の上の帯に見出し、その下に地図
            var frame = UiKit.Panel(canvasRoot, "Frame");
            UiKit.Place(frame.rectTransform, Vector2.one, -margin + new Vector2(12f, 12f), size + new Vector2(24f, 72f));
            var label = UiKit.Label(frame.transform, "坑洞の地図", 32, UiKit.SubText, TextAnchor.UpperLeft);
            UiKit.Place(label.rectTransform, new Vector2(0f, 1f), new Vector2(18f, -4f), new Vector2(300f, 40f), new Vector2(0f, 1f));

            map = UiKit.Rect(canvasRoot, "Map");
            UiKit.Place(map, Vector2.one, -margin - new Vector2(0f, 48f), size);
            var image = map.gameObject.AddComponent<RawImage>();
            image.texture = texture;
            image.raycastTarget = false;

            view = CreateDot(viewColor, Vector2.zero);
            playerDot = CreateDot(playerColor, new Vector2(8f, 8f));
        }

        private static Color32 RockColor(Biome biome)
        {
            switch (biome)
            {
                case Biome.Fungal: return new Color32(52, 112, 80, 255);
                case Biome.Ember: return new Color32(132, 70, 44, 255);
                case Biome.FungalLair: return new Color32(92, 60, 140, 255);
                case Biome.EmberLair: return new Color32(140, 44, 36, 255);
                default: return new Color32(96, 104, 128, 255);
            }
        }

        private void LateUpdate()
        {
            if (map == null) return;
            var player = PlayerController.Current;

            revealTimer -= Time.unscaledDeltaTime;
            if (player != null && revealTimer <= 0f)
            {
                revealTimer = 0.15f;
                Reveal(player.transform.position);
            }
            if (dirty)
            {
                dirty = false;
                texture.SetPixels32(shown);
                texture.Apply();
            }

            playerDot.gameObject.SetActive(player != null);
            if (player != null)
            {
                playerDot.anchoredPosition = ToMap(player.transform.position);
                // 点滅して見つけやすくする
                float s = 7f + Mathf.PingPong(Time.unscaledTime * 8f, 3f);
                playerDot.sizeDelta = new Vector2(s, s);
            }

            var cam = Camera.main;
            if (cam != null)
            {
                float h = cam.orthographicSize * 2f, w = h * cam.aspect;
                view.anchoredPosition = ToMap(cam.transform.position);
                view.sizeDelta = new Vector2(w / bounds.width * size.x, h / bounds.height * size.y);
            }

            var markers = MinimapMarker.All;
            while (markerDots.Count < markers.Count) markerDots.Add(CreateDot(Color.white, Vector2.one));
            for (int i = 0; i < markerDots.Count; i++)
            {
                bool show = i < markers.Count;
                markerDots[i].gameObject.SetActive(show);
                if (!show) continue;
                var m = markers[i];
                markerDots[i].anchoredPosition = ToMap(m.transform.position);
                markerDots[i].sizeDelta = m.Size * (1f + Mathf.PingPong(Time.unscaledTime * 2f, 0.3f));
                markerDots[i].GetComponent<Image>().color = m.Color;
            }

            scanTimer -= Time.unscaledDeltaTime;
            if (scanTimer <= 0f)
            {
                scanTimer = enemyScanInterval;
                enemies.Clear();
                foreach (var s in FindObjectsByType<Stats>())
                    if (s.Team == Team.Enemy && !s.IsDead && !s.TryGetComponent(out MinimapMarker _)) enemies.Add(s);
            }
            while (enemyDots.Count < enemies.Count) enemyDots.Add(CreateDot(enemyColor, new Vector2(5f, 5f)));
            for (int i = 0; i < enemyDots.Count; i++)
            {
                var e = i < enemies.Count ? enemies[i] : null;
                bool show = e != null && !e.IsDead;
                enemyDots[i].gameObject.SetActive(show);
                if (show) enemyDots[i].anchoredPosition = ToMap(e.transform.position);
            }
            foreach (var d in markerDots) d.SetAsLastSibling();
            playerDot.SetAsLastSibling();
        }

        // 位置のまわりを地図に描き出す
        private void Reveal(Vector3 world)
        {
            int cx = Mathf.FloorToInt(world.x) - bounds.xMin, cy = Mathf.FloorToInt(world.y) - bounds.yMin;
            int r = revealRadius, r2 = r * r;
            for (int dy = -r; dy <= r; dy++)
            {
                int y = cy + dy;
                if (y < 0 || y >= bounds.height) continue;
                for (int dx = -r; dx <= r; dx++)
                {
                    int x = cx + dx;
                    if (x < 0 || x >= bounds.width || dx * dx + dy * dy > r2) continue;
                    int i = y * bounds.width + x;
                    if (revealed[i]) continue;
                    revealed[i] = true;
                    shown[i] = full[i];
                    dirty = true;
                }
            }
        }

        // ワールド座標を地図の中の位置(左下が 0)にする
        private Vector2 ToMap(Vector3 world)
        {
            float u = (world.x - bounds.xMin) / bounds.width;
            float v = (world.y - bounds.yMin) / bounds.height;
            return new Vector2(Mathf.Clamp01(u) * size.x, Mathf.Clamp01(v) * size.y);
        }

        private RectTransform CreateDot(Color color, Vector2 dotSize)
        {
            var dot = UiKit.Picture(map, "Dot", Lighting.WhitePixel, color, false);
            var r = dot.rectTransform;
            r.anchorMin = r.anchorMax = Vector2.zero;
            r.pivot = new Vector2(0.5f, 0.5f);
            r.sizeDelta = dotSize;
            return r;
        }
    }
}
