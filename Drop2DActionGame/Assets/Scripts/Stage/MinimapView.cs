using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Tilemaps;
using UnityEngine.UI;

namespace Drop
{
    // 画面の右上に、ステージ全体の地形と、プレイヤー・敵・印(MinimapMarker)・カメラの見えている範囲を出す
    // 地形は開始時に StageGenerator の Tilemap から1マス1ピクセルの絵にする。StageGenerator がないシーンでは何もしない
    // 画面は実行時に作る
    public class MinimapView : MonoBehaviour
    {
        [SerializeField] private Vector2 size = new Vector2(460f, 92f);
        [SerializeField] private Vector2 margin = new Vector2(24f, 24f);
        [SerializeField] private Color groundColor = new Color(0.55f, 0.45f, 0.35f, 1f);
        [SerializeField] private Color skyColor = new Color(0.1f, 0.12f, 0.18f, 0.75f);
        [SerializeField] private Color playerColor = new Color(0.4f, 0.8f, 1f, 1f);
        [SerializeField] private Color enemyColor = new Color(1f, 0.35f, 0.35f, 1f);
        [SerializeField] private Color viewColor = new Color(1f, 1f, 1f, 0.15f);
        // 敵を探し直す間隔(秒)
        [SerializeField] private float enemyScanInterval = 0.25f;

        private readonly List<Stats> enemies = new List<Stats>();
        private readonly List<RectTransform> enemyDots = new List<RectTransform>();
        private readonly List<RectTransform> markerDots = new List<RectTransform>();
        private RectTransform canvasRoot;
        private RectTransform map;
        private RectTransform playerDot;
        private RectTransform view;
        private Texture2D texture;
        private BoundsInt bounds;
        private float scanTimer;

        private void Start()
        {
            var stage = FindAnyObjectByType<StageGenerator>();
            if (stage == null || stage.Tilemap == null)
            {
                enabled = false;
                return;
            }
            Build(stage.Tilemap);
        }

        private void OnDestroy()
        {
            if (canvasRoot != null) Destroy(canvasRoot.gameObject);
            if (texture != null) Destroy(texture);
        }

        private void Build(Tilemap tilemap)
        {
            tilemap.CompressBounds();
            bounds = tilemap.cellBounds;
            texture = new Texture2D(bounds.size.x, bounds.size.y, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point };
            var pixels = new Color32[bounds.size.x * bounds.size.y];
            for (int y = 0; y < bounds.size.y; y++)
                for (int x = 0; x < bounds.size.x; x++)
                    pixels[y * bounds.size.x + x] = tilemap.HasTile(new Vector3Int(bounds.xMin + x, bounds.yMin + y, 0)) ? groundColor : skyColor;
            texture.SetPixels32(pixels);
            texture.Apply();

            var canvasGo = new GameObject("Minimap", typeof(Canvas), typeof(CanvasScaler));
            var canvas = canvasGo.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = -1;
            var scaler = canvasGo.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            canvasRoot = (RectTransform)canvasGo.transform;

            // 枠
            var frame = CreateRect(canvasRoot, "Frame", new Color(0f, 0f, 0f, 0.6f));
            frame.anchorMin = frame.anchorMax = Vector2.one;
            frame.pivot = Vector2.one;
            frame.anchoredPosition = -margin + new Vector2(4f, 4f);
            frame.sizeDelta = size + new Vector2(8f, 8f);

            map = (RectTransform)new GameObject("Map", typeof(RectTransform)).transform;
            map.SetParent(canvasRoot, false);
            map.anchorMin = map.anchorMax = Vector2.one;
            map.pivot = Vector2.one;
            map.anchoredPosition = -margin;
            map.sizeDelta = size;
            map.gameObject.AddComponent<RawImage>().texture = texture;

            view = CreateDot(viewColor, Vector2.zero);
            playerDot = CreateDot(playerColor, new Vector2(8f, 8f));
        }

        private void LateUpdate()
        {
            if (map == null) return;

            var player = PlayerController.Current;
            playerDot.gameObject.SetActive(player != null);
            if (player != null) playerDot.anchoredPosition = ToMap(player.transform.position);

            var cam = Camera.main;
            if (cam != null)
            {
                float h = cam.orthographicSize * 2f, w = h * cam.aspect;
                view.anchoredPosition = ToMap(cam.transform.position);
                view.sizeDelta = new Vector2(w / bounds.size.x * size.x, h / bounds.size.y * size.y);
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
                markerDots[i].sizeDelta = m.Size;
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
            // 印とプレイヤーの点を、敵の点より手前にする
            foreach (var d in markerDots) d.SetAsLastSibling();
            playerDot.SetAsLastSibling();
        }

        // ワールド座標をミニマップの中の位置(左下が 0)にする
        private Vector2 ToMap(Vector3 world)
        {
            float u = (world.x - bounds.xMin) / bounds.size.x;
            float v = (world.y - bounds.yMin) / bounds.size.y;
            return new Vector2(Mathf.Clamp01(u) * size.x, Mathf.Clamp01(v) * size.y);
        }

        private RectTransform CreateDot(Color color, Vector2 dotSize)
        {
            var dot = CreateRect(map, "Dot", color);
            dot.anchorMin = dot.anchorMax = Vector2.zero;
            dot.pivot = new Vector2(0.5f, 0.5f);
            dot.sizeDelta = dotSize;
            return dot;
        }

        private static RectTransform CreateRect(Transform parent, string name, Color color)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            go.AddComponent<Image>().color = color;
            return (RectTransform)go.transform;
        }
    }
}
