using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace Drop
{
    // 画面の右上に、ステージの地図を出す。歩いたまわりだけが見えるようになる(まだ行っていない所は暗いまま)
    // 岩はバイオームの色で塗り、プレイヤー・敵・印(MinimapMarker)・カメラの見えている範囲を重ねる
    // 地図の大きさはステージの大きさ(StageGenerator.CellBounds)から決める。1 マスは整数のドットで描き、縦横の比はステージと同じ
    // ステージ全体が maxSize に入らなければ、カメラのまわりだけを出してスクロールする。地図の外の印は縁に寄せて、向きだけ示す
    // StageGenerator がないシーンでは何もしない。画面は実行時に作る
    public class MinimapView : MonoBehaviour
    {
        // 枠の内側の余白と、上の見出しの帯の高さ
        private const float FramePad = 12f;
        private const float LabelBand = 60f;

        // 地図が画面で使える一番大きな大きさ(基準の 1080p での大きさ)
        [SerializeField] private Vector2 maxSize = new Vector2(520f, 176f);
        // 1 マスを何ドットで描くか。ステージが小さければ maxCellSize まで大きくし、入らなければ minCellSize でスクロールする
        // 偶数にすると、画面の拡大率(0.5 刻み)によらず、どのマスも同じ大きさで描かれる
        [SerializeField, Min(1)] private int minCellSize = 2;
        [SerializeField, Min(1)] private int maxCellSize = 4;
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
        private Text regionName;
        private Image regionIcon;
        private Biome? shownBiome;
        private RawImage image;
        private RectTransform playerDot;
        private RectTransform view;
        private Texture2D texture;
        private Color32[] full;
        private Color32[] shown;
        private bool[] revealed;
        private RectInt bounds;
        // 地図に出しているマスの範囲(bounds の左下からの位置と大きさ)
        private RectInt window;
        private int cellSize;
        private Vector2 mapSize;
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
            if (stage != null) stage.TerrainChanged -= HandleTerrainChanged;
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
            stage.TerrainChanged += HandleTerrainChanged;

            // 全体が入る一番大きな整数の大きさにする。小さすぎるときは、その大きさで入る範囲だけを出す
            int fit = Mathf.FloorToInt(Mathf.Min(maxSize.x / bounds.width, maxSize.y / bounds.height));
            cellSize = Mathf.Clamp(fit, minCellSize, Mathf.Max(minCellSize, maxCellSize));
            window = new RectInt(0, 0,
                Mathf.Clamp(Mathf.FloorToInt(maxSize.x / cellSize), 1, bounds.width),
                Mathf.Clamp(Mathf.FloorToInt(maxSize.y / cellSize), 1, bounds.height));
            mapSize = new Vector2(window.width, window.height) * cellSize;

            canvasRoot = UiKit.CreateCanvas("Minimap", -1);
            // 枠の上の帯に見出し、その下に地図。枠は地図の大きさに合わせる
            var frame = UiKit.Panel(canvasRoot, "Frame");
            UiKit.Place(frame.rectTransform, Vector2.one, -margin + new Vector2(FramePad, FramePad), mapSize + new Vector2(FramePad * 2f, FramePad + LabelBand));
            var topLeft = new Vector2(0f, 1f);
            regionIcon = UiKit.Picture(frame.transform, "RegionSeal", PixelIcons.Get(PixelIcons.Icon.Gem), Color.white);
            UiKit.Place(regionIcon.rectTransform, topLeft, new Vector2(18f, -16f), new Vector2(28f, 28f));
            regionName = UiKit.Label(frame.transform, "The Depths", UiKit.Body, UiKit.TextColor, TextAnchor.MiddleLeft);
            UiKit.Place(regionName.rectTransform, topLeft, new Vector2(58f, -4f), new Vector2(Mathf.Max(1f, mapSize.x - 52f), 52f));
            regionName.resizeTextForBestFit = true;
            regionName.resizeTextMinSize = 16;
            regionName.resizeTextMaxSize = UiKit.Body;
            regionName.horizontalOverflow = HorizontalWrapMode.Wrap;

            map = UiKit.Rect(canvasRoot, "Map");
            UiKit.Place(map, Vector2.one, -margin - new Vector2(0f, LabelBand - FramePad), mapSize);
            image = map.gameObject.AddComponent<RawImage>();
            image.texture = texture;
            image.raycastTarget = false;
            // 地図からはみ出した点や枠は切る
            map.gameObject.AddComponent<RectMask2D>();

            view = CreateDot(viewColor, Vector2.zero);
            playerDot = CreateDot(playerColor, new Vector2(8f, 8f));
            var focus = Camera.main != null ? Camera.main.transform.position : Vector3.zero;
            UpdateWindow(focus);
        }

        private void ShowRegion(Biome biome)
        {
            if (shownBiome == biome) return;
            shownBiome = biome;
            regionName.text = biome switch
            {
                Biome.Fungal => "Fungal Hollow",
                Biome.Ember => "Ember Pits",
                Biome.FungalLair => "Mycola's Lair",
                Biome.EmberLair => "Ignas's Lair",
                _ => "Lantern Shrine"
            };
            bool lair = biome == Biome.FungalLair || biome == Biome.EmberLair;
            regionIcon.sprite = PixelIcons.Get(lair ? PixelIcons.Icon.Crown : PixelIcons.Icon.Gem);
            regionIcon.color = CaveTileSet.DefaultPalette(biome).crustLight;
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
            var cam = Camera.main;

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

            // スクロールするときは、カメラ(なければプレイヤー)を真ん中にする
            if (cam != null) UpdateWindow(cam.transform.position);
            else if (player != null) UpdateWindow(player.transform.position);

            playerDot.gameObject.SetActive(player != null);
            if (player != null)
            {
                ShowRegion(stage.BiomeAt(player.transform.position.x));
                // 点滅して見つけやすくする
                float s = 7f + Mathf.PingPong(Time.unscaledTime * 8f, 3f);
                playerDot.sizeDelta = new Vector2(s, s);
                playerDot.anchoredPosition = ClampToMap(ToMap(player.transform.position), playerDot.sizeDelta);
            }

            if (cam != null)
            {
                float h = cam.orthographicSize * 2f, w = h * cam.aspect;
                view.anchoredPosition = ToMap(cam.transform.position);
                view.sizeDelta = new Vector2(w, h) * cellSize;
            }

            var markers = MinimapMarker.All;
            while (markerDots.Count < markers.Count) markerDots.Add(CreateDot(Color.white, Vector2.one));
            for (int i = 0; i < markerDots.Count; i++)
            {
                bool show = i < markers.Count;
                markerDots[i].gameObject.SetActive(show);
                if (!show) continue;
                var m = markers[i];
                markerDots[i].sizeDelta = m.Size * (1f + Mathf.PingPong(Time.unscaledTime * 2f, 0.3f));
                // 地図の外の印(遠くのボスの巣など)は、縁に寄せて向きを示す
                markerDots[i].anchoredPosition = ClampToMap(ToMap(m.transform.position), markerDots[i].sizeDelta);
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
                // 地図の外の敵は出さない
                Vector2 p = show ? ToMap(e.transform.position) : Vector2.zero;
                show &= InMap(p);
                enemyDots[i].gameObject.SetActive(show);
                if (show) enemyDots[i].anchoredPosition = p;
            }
            foreach (var d in markerDots) d.SetAsLastSibling();
            playerDot.SetAsLastSibling();
        }

        // 地図に出す範囲を、focus が真ん中に来るように 1 マス単位で動かす(ステージの外は出さない)
        private void UpdateWindow(Vector3 focus)
        {
            int x = Mathf.RoundToInt(focus.x - bounds.xMin - window.width / 2f);
            int y = Mathf.RoundToInt(focus.y - bounds.yMin - window.height / 2f);
            window.x = Mathf.Clamp(x, 0, bounds.width - window.width);
            window.y = Mathf.Clamp(y, 0, bounds.height - window.height);
            image.uvRect = new Rect((float)window.x / bounds.width, (float)window.y / bounds.height,
                (float)window.width / bounds.width, (float)window.height / bounds.height);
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

        // ワールド座標を、地図の中の位置(地図の左下が 0。単位は画面のドット)にする
        private Vector2 ToMap(Vector3 world) =>
            new Vector2(world.x - bounds.xMin - window.x, world.y - bounds.yMin - window.y) * cellSize;

        private bool InMap(Vector2 p) => p.x >= 0f && p.y >= 0f && p.x <= mapSize.x && p.y <= mapSize.y;

        // 地図の外の点を、縁の内側に寄せる
        private Vector2 ClampToMap(Vector2 p, Vector2 dotSize) =>
            new Vector2(Mathf.Clamp(p.x, dotSize.x / 2f, mapSize.x - dotSize.x / 2f), Mathf.Clamp(p.y, dotSize.y / 2f, mapSize.y - dotSize.y / 2f));

        private RectTransform CreateDot(Color color, Vector2 dotSize)
        {
            var dot = UiKit.Picture(map, "Dot", Lighting.WhitePixel, color, false);
            var r = dot.rectTransform;
            r.anchorMin = r.anchorMax = Vector2.zero;
            r.pivot = new Vector2(0.5f, 0.5f);
            r.sizeDelta = dotSize;
            return r;
        }

        // 地形が壊れたら、その範囲の地図を描き直す(見たことのある場所だけ表示を変える)
        private void HandleTerrainChanged(RectInt rect)
        {
            if (full == null) return;
            for (int y = rect.yMin; y < rect.yMax; y++)
                for (int x = rect.xMin; x < rect.xMax; x++)
                {
                    int ix = x - bounds.xMin, iy = y - bounds.yMin;
                    if (ix < 0 || iy < 0 || ix >= bounds.width || iy >= bounds.height) continue;
                    int i = iy * bounds.width + ix;
                    full[i] = stage.IsSolid(x, y) ? RockColor(stage.BiomeAt(x)) : (Color32)airColor;
                    if (revealed[i]) shown[i] = full[i];
                }
            dirty = true;
        }
    }
}
