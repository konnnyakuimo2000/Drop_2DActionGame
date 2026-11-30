using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace Drop
{
    // 戦いの手ごたえ: ダメージの数字、火花、敵が倒れたときの破片、効果音、画面のゆれ
    // シーン内の Stats を定期的に探して OnHPChanged と OnDied を購読する
    public class CombatFeedback : MonoBehaviour
    {
        private class Watched
        {
            public float LastHP;
            public Action<float, float> OnChanged;
            public Action OnDied;
        }

        private class Popup
        {
            public Text Text;
            public Vector3 World;
            public float Age;
            public float Life;
        }

        [SerializeField] private float scanInterval = 0.25f;
        [SerializeField] private Color enemyDamageColor = new Color(1f, 0.95f, 0.7f);
        [SerializeField] private Color playerDamageColor = new Color(1f, 0.35f, 0.35f);
        [SerializeField] private Color healColor = new Color(0.5f, 1f, 0.55f);

        private readonly Dictionary<Stats, Watched> watched = new Dictionary<Stats, Watched>();
        private readonly List<Stats> removed = new List<Stats>();
        private readonly List<Popup> popups = new List<Popup>();
        private readonly Stack<Text> pool = new Stack<Text>();
        private RectTransform canvas;
        private float scanTimer;

        // プレイヤーがダメージを受けたとき(HUD の赤い点滅に使う)
        public static event Action<float> OnPlayerDamaged;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() => OnPlayerDamaged = null;

        private void Start()
        {
            canvas = UiKit.CreateCanvas("DamageNumbers", 4);
        }

        private void OnDestroy()
        {
            foreach (var pair in watched)
                if (pair.Key != null)
                {
                    pair.Key.OnHPChanged -= pair.Value.OnChanged;
                    pair.Key.OnDied -= pair.Value.OnDied;
                }
            watched.Clear();
            if (canvas != null) Destroy(canvas.gameObject);
        }

        private void Update()
        {
            scanTimer -= Time.unscaledDeltaTime;
            if (scanTimer <= 0f)
            {
                scanTimer = scanInterval;
                Scan();
            }
        }

        private void LateUpdate()
        {
            var cam = Camera.main;
            for (int i = popups.Count - 1; i >= 0; i--)
            {
                var p = popups[i];
                p.Age += Time.unscaledDeltaTime;
                float k = p.Age / p.Life;
                if (k >= 1f || cam == null)
                {
                    p.Text.gameObject.SetActive(false);
                    pool.Push(p.Text);
                    popups.RemoveAt(i);
                    continue;
                }
                // ぽんと跳ねてから、上へ流れて消える
                var world = p.World + Vector3.up * (0.6f * k + 0.35f * Mathf.Sin(Mathf.Min(1f, k * 3f) * Mathf.PI));
                var screen = cam.WorldToScreenPoint(world);
                RectTransformUtility.ScreenPointToLocalPointInRectangle(canvas, screen, null, out var local);
                p.Text.rectTransform.anchoredPosition = local;
                var c = p.Text.color;
                c.a = k < 0.7f ? 1f : 1f - (k - 0.7f) / 0.3f;
                p.Text.color = c;
                float scale = k < 0.12f ? Mathf.Lerp(1.6f, 1f, k / 0.12f) : 1f;
                p.Text.rectTransform.localScale = Vector3.one * scale;
            }
        }

        private void Scan()
        {
            foreach (var s in FindObjectsByType<Stats>())
            {
                if (s.IsDead || watched.ContainsKey(s)) continue;
                var stats = s;
                var w = new Watched { LastHP = stats.HP };
                w.OnChanged = (hp, max) => HandleChanged(stats, w, hp);
                w.OnDied = () => HandleDied(stats);
                stats.OnHPChanged += w.OnChanged;
                stats.OnDied += w.OnDied;
                watched.Add(stats, w);
            }
            removed.Clear();
            foreach (var key in watched.Keys)
                if (key == null) removed.Add(key);
            foreach (var key in removed) watched.Remove(key);
        }

        private void HandleChanged(Stats stats, Watched w, float hp)
        {
            float delta = w.LastHP - hp;
            w.LastHP = hp;
            if (stats == null) return;
            bool isPlayer = stats.Team == Team.Player;
            var pos = stats.transform.position + Vector3.up * 0.6f;
            if (delta > 0.01f)
            {
                Spawn(pos, Format(delta), isPlayer ? playerDamageColor : enemyDamageColor, isPlayer ? 46 : 38);
                Fx.Burst(stats.transform.position, isPlayer ? new Color(1f, 0.4f, 0.4f) : new Color(1f, 0.85f, 0.5f), 7, 5f, 0.1f, 0.3f);
                if (isPlayer)
                {
                    GameAudio.Play(Sfx.PlayerHurt);
                    CameraShake.Shake(0.45f);
                    OnPlayerDamaged?.Invoke(delta);
                }
                else
                {
                    GameAudio.Play(Sfx.Hit, 0.8f, UnityEngine.Random.Range(0.9f, 1.15f));
                    CameraShake.Shake(0.12f);
                    StartCoroutine(Tint(stats, new Color(1f, 0.45f, 0.45f)));
                }
            }
            else if (delta < -0.01f && isPlayer)
            {
                Spawn(pos, "+" + Format(-delta), healColor, 34);
            }
        }

        private void HandleDied(Stats stats)
        {
            if (stats == null || stats.Team == Team.Player) return;
            bool big = stats.MaxHP >= 50f;
            var color = new Color(1f, 0.7f, 0.4f);
            var sr = stats.GetComponentInChildren<SpriteRenderer>();
            if (sr != null && sr.sprite != null) color = DebrisColor(sr.sprite.name);
            Fx.Burst(stats.transform.position, color, big ? 60 : 16, big ? 9f : 6f, big ? 0.2f : 0.13f, big ? 1.2f : 0.7f, 0.8f);
            Fx.Glow(stats.transform.position, new Color(1f, 0.9f, 0.6f), big ? 30 : 5, big ? 1.5f : 0.4f);
            GameAudio.Play(Sfx.EnemyDie, big ? 1f : 0.7f, UnityEngine.Random.Range(0.9f, 1.1f));
            CameraShake.Shake(big ? 0.9f : 0.15f);
        }

        // 当たった敵を一瞬だけ赤くする
        private static IEnumerator Tint(Stats stats, Color color)
        {
            var renderers = stats.GetComponentsInChildren<SpriteRenderer>();
            var original = new Color[renderers.Length];
            for (int i = 0; i < renderers.Length; i++)
            {
                original[i] = renderers[i].color;
                renderers[i].color = color;
            }
            yield return new WaitForSeconds(0.1f);
            for (int i = 0; i < renderers.Length; i++)
                if (renderers[i] != null) renderers[i].color = original[i] == color ? Color.white : original[i];
        }

        private void Spawn(Vector3 world, string value, Color color, int size)
        {
            if (canvas == null) return;
            var text = pool.Count > 0 ? pool.Pop() : UiKit.Label(canvas, "", size, color, TextAnchor.MiddleCenter);
            text.gameObject.SetActive(true);
            text.text = value;
            text.fontSize = UiKit.FontSize(size);
            text.color = color;
            text.rectTransform.sizeDelta = new Vector2(200f, 60f);
            popups.Add(new Popup { Text = text, World = world + (Vector3)(UnityEngine.Random.insideUnitCircle * 0.2f), Life = 0.9f });
        }

        private static string Format(float v) => v >= 10f ? Mathf.RoundToInt(v).ToString() : v.ToString("0.#");

        // 破片の色。敵の絵の名前から決める
        private static Color DebrisColor(string sprite)
        {
            if (sprite.Contains("Ember")) return new Color(1f, 0.5f, 0.25f);
            if (sprite.Contains("Moss")) return new Color(0.45f, 0.75f, 0.5f);
            if (sprite.Contains("Slime")) return new Color(0.4f, 0.9f, 0.4f);
            if (sprite.Contains("Bat")) return new Color(0.55f, 0.4f, 0.8f);
            if (sprite.Contains("Bunny")) return new Color(0.75f, 0.55f, 0.95f);
            if (sprite.Contains("Golem")) return new Color(0.7f, 0.68f, 0.62f);
            if (sprite.Contains("Spore")) return new Color(0.35f, 0.85f, 0.7f);
            return new Color(1f, 0.45f, 0.35f);
        }
    }
}
