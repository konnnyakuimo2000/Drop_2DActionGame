using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace Drop
{
    // サバイバルのゲーム画面の UI(ゴシック調)。HP と経験値、残りの時間、倒した数、主の方向・HP・登場の見出し、
    // 注意の見出し、画面のふちの暗がり、ポーズ(Esc)、結果の画面をまとめて作る
    // ミニマップ・拾ったアイテムの表示・ダメージの数字・レベルアップの選択画面も、なければ付ける
    public class GameHud : MonoBehaviour
    {
        private class BossBar
        {
            public GameObject Root;
            public RectTransform Fill;
            public Text Name;
        }

        [SerializeField] private SurvivalDirector director;
        [SerializeField] private EnemySpawner spawner;
        [SerializeField] private string titleScene = "SandBox_konjac_title";
        [SerializeField] private float lowTimeSeconds = 60f;

        private static readonly Color BannerRed = new Color(0.92f, 0.36f, 0.36f);

        private readonly List<BossBar> bossBars = new List<BossBar>();
        private readonly HashSet<BossLair> introduced = new HashSet<BossLair>();
        private RectTransform hud;
        private RectTransform menus;
        private Image hpFill;
        private Image recentDamage;
        private float damageHold;
        private Text hpText;
        private RectTransform expFill;
        private Text levelText;
        private Text timerText;
        private LocalizedLabel killsText;
        private ItemPickupToast pickupToast;
        private LocalizedLabel leftArrow;
        private LocalizedLabel rightArrow;
        private Image leftArrowIcon;
        private Image rightArrowIcon;
        private CanvasGroup banner;
        private Text bannerTitle;
        private Text bannerSub;
        private float bannerTime = 99f;
        private Image vignette;
        private Image hurtFlash;
        private float hurtTimer;

        private PlayerController player;
        private Stats stats;
        private PlayerExperience experience;
        private LevelUpMenu levelUp;
        private InputAction cancel;
        private bool paused;
        private float savedTimeScale = 1f;
        private RectTransform pauseRoot;
        private RectTransform subRoot;
        private Selectable pauseFirst;
        private bool resultShown;
        private int itemsPicked;
        private float lastExp;
        private int lastLevel = 1;
        private float orbTime;
        private int orbStreak;
        private bool warnedMinute;
        private int lastPhase;

        private void Start()
        {
            player = PlayerController.Current;
            if (player == null || director == null)
            {
                enabled = false;
                return;
            }
            stats = player.Stats;
            experience = PlayerExperience.Of(player);
            UiKit.EnsureEventSystem();

            hud = UiKit.CreateCanvas("GameHud", 0);
            menus = UiKit.CreateCanvas("GameMenus", 60);
            BuildVignette();
            BuildStatus();
            BuildTimer();
            BuildArrows();
            BuildBossBars();
            BuildBanner();
            BuildGear();

            if (!TryGetComponent(out MinimapView _)) gameObject.AddComponent<MinimapView>();
            if (!TryGetComponent(out pickupToast)) pickupToast = gameObject.AddComponent<ItemPickupToast>();
            if (!TryGetComponent(out CombatFeedback _)) gameObject.AddComponent<CombatFeedback>();
            if (!TryGetComponent(out levelUp)) levelUp = gameObject.AddComponent<LevelUpMenu>();
            levelUp.Bind(experience, stats, UiKit.BodyFont);

            stats.OnHPChanged += RefreshHp;
            stats.OnDied += HandlePlayerDied;
            experience.OnExpChanged += HandleExp;
            experience.OnLevelUp += HandleLevelUp;
            director.OnStateChanged += HandleState;
            ItemPickupNotifier.OnPicked += HandleItem;
            CombatFeedback.OnPlayerDamaged += HandleDamaged;

            cancel = InputSystem.actions.FindAction("UI/Cancel");
            lastExp = experience.Exp;
            lastLevel = experience.Level;
            RefreshHp(stats.HP, stats.MaxHP);
            RefreshExp();
            GameAudio.PlayMusic(MusicTrack.Cave);
        }

        private void OnDestroy()
        {
            if (stats != null)
            {
                stats.OnHPChanged -= RefreshHp;
                stats.OnDied -= HandlePlayerDied;
            }
            if (experience != null)
            {
                experience.OnExpChanged -= HandleExp;
                experience.OnLevelUp -= HandleLevelUp;
            }
            if (director != null) director.OnStateChanged -= HandleState;
            ItemPickupNotifier.OnPicked -= HandleItem;
            CombatFeedback.OnPlayerDamaged -= HandleDamaged;
            if (paused) Time.timeScale = savedTimeScale;
        }

        private void Update()
        {
            if (resultShown) return;
            if (cancel != null && cancel.WasPressedThisFrame()) HandleCancel();
            bool menuOpen = paused || (levelUp != null && levelUp.IsOpen);
            hud.gameObject.SetActive(!menuOpen);
            pickupToast.SetVisible(!menuOpen);
            if (menuOpen) return;

            float remaining = director.Remaining;
            timerText.text = $"{(int)remaining / 60}:{(int)remaining % 60:00}";
            bool low = remaining <= lowTimeSeconds && director.State == SurvivalState.Playing;
            timerText.color = low ? Color.Lerp(UiKit.DangerColor, Color.white, Mathf.PingPong(Time.unscaledTime * 2f, 1f) * 0.5f) : UiKit.TextColor;
            killsText.SetWords($"Slain {director.Kills}     Archmages {director.BossesDefeated}/{director.BossCount}",
                $"討伐 {director.Kills}　大魔導士 {director.BossesDefeated}/{director.BossCount}");
            if (!warnedMinute && low)
            {
                warnedMinute = true;
                ShowBanner("The Hourglass Wanes", "One minute remains", UiKit.DangerColor);
            }
            if (spawner != null && spawner.PhaseIndex > lastPhase)
            {
                lastPhase = spawner.PhaseIndex;
                if (lastPhase > 0) ShowBanner("The Depths Stir", "More foes gather, and they grow stronger", BannerRed);
            }

            UpdateBosses();
            UpdateBanner();
            UpdateEffects();
            UpdateGear();
        }

        // ---------- HP・経験値 ----------

        private void BuildStatus()
        {
            var top = Vector2.up;
            var status = UiKit.Rect(hud, "Status");
            UiKit.Place(status, top, new Vector2(32f, -20f), new Vector2(364f, 112f));
            var setting = UiKit.Picture(status, "GarnetSetting", Resources.Load<Sprite>("UI/VitalitySetting"), Color.white, false);
            UiKit.Place(setting.rectTransform, top, new Vector2(0f, -8f), new Vector2(368f, 68f));
            var garnet = Resources.Load<Sprite>("UI/VitalityGarnet");
            recentDamage = GarnetFill(setting.rectTransform, "RecentDamage", Lighting.WhitePixel, new Color32(255, 206, 137, 255));
            hpFill = GarnetFill(setting.rectTransform, "HpBar", garnet, Color.white);
            hpFill.fillAmount = recentDamage.fillAmount = 0f;
            hpText = UiKit.Number(status, "", UiKit.TextColor, TextAnchor.MiddleLeft);
            UiKit.Place(hpText.rectTransform, top, new Vector2(76f, -1f), new Vector2(280f, 42f));

            var gem = UiKit.Picture(status, "Gem", PixelIcons.Get(PixelIcons.Icon.Gem), Color.white);
            UiKit.Place(gem.rectTransform, top, new Vector2(0f, -81f), new Vector2(20f, 20f));
            levelText = UiKit.Label(status, "", UiKit.Small, UiKit.TextColor, TextAnchor.MiddleLeft);
            UiKit.Place(levelText.rectTransform, top, new Vector2(30f, -72f), new Vector2(112f, 38f));
            expFill = BuildGauge(status, "ExpBar", new Vector2(144f, -86f), new Vector2(216f, 9f), UiKit.ExpColor);
        }

        private static Image GarnetFill(RectTransform setting, string name, Sprite sprite, Color tint)
        {
            var image = UiKit.Picture(setting, name, sprite, tint, false);
            UiKit.Place(image.rectTransform, Vector2.up, new Vector2(64f, -38f), new Vector2(280f, 14f));
            image.type = Image.Type.Filled;
            image.fillMethod = Image.FillMethod.Horizontal;
            image.fillOrigin = (int)Image.OriginHorizontal.Left;
            return image;
        }

        private static RectTransform BuildGauge(Transform parent, string name, Vector2 position, Vector2 size, Color color)
        {
            var track = UiKit.Rect(parent, name);
            UiKit.Place(track, Vector2.up, position, size);
            var back = track.gameObject.AddComponent<SlantedGauge>();
            back.color = new Color32(27, 26, 34, 232);
            back.raycastTarget = false;
            var fill = UiKit.Rect(track, "Fill");
            UiKit.Stretch(fill);
            var ink = fill.gameObject.AddComponent<SlantedGauge>();
            ink.color = color;
            ink.raycastTarget = false;
            return fill;
        }

        private void RefreshHp(float hp, float max)
        {
            if (hpFill == null) return;
            float fraction = Mathf.Clamp01(hp / Mathf.Max(0.01f, max));
            if (fraction < hpFill.fillAmount) damageHold = 0.25f;
            else if (fraction > hpFill.fillAmount) recentDamage.fillAmount = fraction;
            hpFill.fillAmount = fraction;
            recentDamage.enabled = recentDamage.fillAmount > fraction;
            hpText.text = $"{Mathf.CeilToInt(hp)}/{Mathf.CeilToInt(max)}";
        }

        private void RefreshExp()
        {
            expFill.anchorMax = new Vector2(Mathf.Clamp01(experience.Exp / experience.Required), 1f);
            levelText.text = $"Lv {experience.Level}";
        }

        private void HandleExp(float exp, float required)
        {
            if (experience.Level > lastLevel || exp > lastExp + 0.0001f)
            {
                // 続けて拾うほど音が高くなる
                orbStreak = Time.unscaledTime - orbTime < 0.6f ? Mathf.Min(orbStreak + 1, 14) : 0;
                orbTime = Time.unscaledTime;
                GameAudio.Play(Sfx.Orb, 0.45f, 1f + orbStreak * 0.045f, 0.035f);
            }
            lastExp = exp;
            lastLevel = experience.Level;
            RefreshExp();
        }

        private void HandleLevelUp(int level)
        {
            GameAudio.Play(Sfx.LevelUp);
            Fx.Glow(player.transform.position, new Color(1f, 0.9f, 0.5f), 24, 0.9f, 0.12f, 1.2f);
            RefreshExp();
        }

        private void HandleItem(ItemPickupInfo info)
        {
            itemsPicked++;
            AddGear(info);
            GameAudio.Play(info.Rarity >= ItemRarity.Rare ? Sfx.ItemRare : Sfx.Item);
            Fx.Glow(player.transform.position, ItemRarityColors.Get(info.Rarity), 14, 0.6f);
        }

        // ---------- 時間 ----------

        private void BuildTimer()
        {
            var top = new Vector2(0.5f, 1f);
            var timer = UiKit.Rect(hud, "Timer");
            UiKit.Place(timer, top, new Vector2(0f, -14f), new Vector2(420f, 116f));
            var icon = UiKit.Picture(timer, "Hourglass", PixelIcons.Get(PixelIcons.Icon.Hourglass), Color.white);
            UiKit.Place(icon.rectTransform, top, Vector2.zero, new Vector2(24f, 24f));
            timerText = UiKit.Heading(timer, "10:00", UiKit.HeadingSize, UiKit.TextColor, TextAnchor.MiddleCenter);
            UiKit.Place(timerText.rectTransform, top, new Vector2(0f, -18f), new Vector2(280f, 70f));
            killsText = UiKit.Label(timer, "", UiKit.Small, UiKit.SubText, TextAnchor.MiddleCenter);
            UiKit.Place(killsText.rectTransform, top, new Vector2(0f, -86f), new Vector2(420f, 36f));
        }

        // ---------- 装備欄(拾った装備を左下に並べる) ----------

        private class GearSlot
        {
            public RectTransform Root;
            public Text Count;
            public int Amount;
        }

        private readonly Dictionary<string, GearSlot> gear = new Dictionary<string, GearSlot>();
        private RectTransform gearRow;

        private void BuildGear()
        {
            gearRow = UiKit.Rect(hud, "Gear");
            UiKit.Place(gearRow, Vector2.zero, new Vector2(16f, 16f), new Vector2(1000f, 72f));
        }

        private void AddGear(ItemPickupInfo info)
        {
            if (gearRow == null || info.Icon == null) return;
            if (!gear.TryGetValue(info.Name, out var slot))
            {
                if (gear.Count >= 12) return;
                var back = UiKit.Panel(gearRow, "Slot", UiKit.BarBackSprite);
                UiKit.Place(back.rectTransform, Vector2.zero, new Vector2(gear.Count * 76f, 0f), new Vector2(68f, 68f));
                var band = UiKit.Picture(back.transform, "Rarity", Lighting.WhitePixel, ItemRarityColors.Get(info.Rarity), false);
                UiKit.Place(band.rectTransform, new Vector2(0.5f, 0f), new Vector2(0f, 6f), new Vector2(48f, 4f), new Vector2(0.5f, 0f));
                var icon = UiKit.Picture(back.transform, "Icon", info.Icon, Color.white);
                UiKit.Stretch(icon.rectTransform, 10f);
                var count = UiKit.Number(back.transform, "", UiKit.TextColor, TextAnchor.LowerRight);
                UiKit.Place(count.rectTransform, new Vector2(1f, 0f), new Vector2(0f, -4f), new Vector2(60f, 36f), new Vector2(1f, 0f));
                slot = new GearSlot { Root = back.rectTransform, Count = count };
                gear.Add(info.Name, slot);
            }
            slot.Amount++;
            slot.Count.text = slot.Amount > 1 ? slot.Amount.ToString() : "";
            // 拾った瞬間に少し跳ねる
            slot.Root.localScale = Vector3.one * 1.25f;
        }

        private void UpdateGear()
        {
            foreach (var slot in gear.Values)
                slot.Root.localScale = Vector3.Lerp(slot.Root.localScale, Vector3.one, Time.unscaledDeltaTime * 10f);
        }

        // ---------- 主 ----------

        private void BuildArrows()
        {
            leftArrow = UiKit.Number(hud, "", UiKit.TextColor, TextAnchor.MiddleLeft);
            UiKit.Place(leftArrow.rectTransform, new Vector2(0f, 0.5f), new Vector2(64f, 0f), new Vector2(420f, 40f), new Vector2(0f, 0.5f));
            leftArrowIcon = UiKit.Picture(hud, "LeftArrow", PixelIcons.Get(PixelIcons.Icon.Arrow), Color.white);
            UiKit.Place(leftArrowIcon.rectTransform, new Vector2(0f, 0.5f), new Vector2(34f, 0f), new Vector2(36f, 36f), new Vector2(0.5f, 0.5f));
            leftArrowIcon.rectTransform.localScale = new Vector3(-1f, 1f, 1f);

            rightArrow = UiKit.Number(hud, "", UiKit.TextColor, TextAnchor.MiddleRight);
            UiKit.Place(rightArrow.rectTransform, new Vector2(1f, 0.5f), new Vector2(-64f, 0f), new Vector2(420f, 40f), new Vector2(1f, 0.5f));
            rightArrowIcon = UiKit.Picture(hud, "RightArrow", PixelIcons.Get(PixelIcons.Icon.Arrow), Color.white);
            UiKit.Place(rightArrowIcon.rectTransform, new Vector2(1f, 0.5f), new Vector2(-34f, 0f), new Vector2(36f, 36f), new Vector2(0.5f, 0.5f));
        }

        private void BuildBossBars()
        {
            for (int i = 0; i < 2; i++)
            {
                var root = UiKit.Panel(hud, "BossBar" + i);
                UiKit.Place(root.rectTransform, new Vector2(0.5f, 0f), new Vector2(0f, 110f + i * 100f), new Vector2(800f, 92f), new Vector2(0.5f, 0f));
                var crown = UiKit.Picture(root.transform, "Crown", PixelIcons.Get(PixelIcons.Icon.Crown), Color.white);
                UiKit.Place(crown.rectTransform, new Vector2(0f, 0.5f), new Vector2(42f, 0f), new Vector2(36f, 36f), new Vector2(0.5f, 0.5f));
                var name = UiKit.Label(root.transform, "", UiKit.Body, UiKit.Accent, TextAnchor.MiddleLeft);
                UiKit.Place(name.rectTransform, new Vector2(0f, 1f), new Vector2(80f, -3f), new Vector2(700f, 48f), new Vector2(0f, 1f));
                var fill = UiKit.Bar(root.transform, "Bar", new Vector2(0f, 0f), new Vector2(80f, 14f), new Vector2(692f, 26f), UiKit.Blood, out _);
                root.gameObject.SetActive(false);
                bossBars.Add(new BossBar { Root = root.gameObject, Fill = fill, Name = name });
            }
        }

        private void UpdateBosses()
        {
            var lairs = director.Bosses;
            bool anyBattle = false;
            for (int i = 0; i < bossBars.Count; i++)
            {
                var lair = i < lairs.Count ? lairs[i] : null;
                var bossStats = lair != null ? lair.Stats : null;
                bool fighting = lair != null && lair.InBattle && bossStats != null && !bossStats.IsDead;
                if (fighting)
                {
                    anyBattle = true;
                    if (introduced.Add(lair))
                    {
                        ShowBanner(lair.DisplayName, lair.Title, BannerRed);
                        GameAudio.Play(Sfx.BossRoar);
                        CameraShake.Shake(0.8f);
                    }
                }
                bossBars[i].Root.SetActive(fighting);
                if (fighting)
                {
                    // 右下の取得通知とボス名が同じ帯を使うため、狭い画面だけ左へ寄せる
                    var bar = (RectTransform)bossBars[i].Root.transform;
                    float x = Mathf.Min(0f, (hud.rect.width - bar.rect.width) * 0.5f - pickupToast.RightInset - 12f);
                    bar.anchoredPosition = new Vector2(x, bar.anchoredPosition.y);
                    bossBars[i].Fill.anchorMax = new Vector2(Mathf.Clamp01(bossStats.HP / Mathf.Max(0.01f, bossStats.MaxHP)), 1f);
                    bossBars[i].Name.text = lair.DisplayName;
                }
            }
            if (director.State == SurvivalState.Playing && !stats.IsDead)
                GameAudio.PlayMusic(anyBattle ? MusicTrack.Boss : MusicTrack.Cave);

            UpdateArrow(leftArrow, leftArrowIcon, lairs.Count > 0 ? lairs[0] : null, true);
            UpdateArrow(rightArrow, rightArrowIcon, lairs.Count > 1 ? lairs[1] : null, false);
        }

        // 画面の外にいる主の方向と距離。倒した主は「Slain」
        private void UpdateArrow(LocalizedLabel label, Image icon, BossLair lair, bool left)
        {
            if (lair == null) return;
            if (lair.Defeated)
            {
                label.enabled = icon.enabled = true;
                label.text = "Slain";
                label.color = UiKit.SubText;
                icon.color = new Color(1f, 1f, 1f, 0.3f);
                icon.rectTransform.localScale = new Vector3(left ? -1f : 1f, 1f, 1f);
                return;
            }
            var cam = Camera.main;
            if (cam == null) return;
            var position = lair.Position;
            var view = cam.WorldToViewportPoint(position);
            bool onScreen = view.x > 0f && view.x < 1f && view.y > 0f && view.y < 1f;
            label.enabled = icon.enabled = !onScreen;
            if (onScreen) return;
            int meters = Mathf.RoundToInt(Mathf.Abs(position.x - player.transform.position.x));
            string shortName = lair.DisplayName.Split(' ')[0];
            var japanese = GameText.Japanese(shortName);
            label.SetWords(left ? $"{shortName}   {meters}m" : $"{meters}m   {shortName}",
                left ? $"{japanese}　{meters}m" : $"{meters}m　{japanese}");
            label.color = lair.InBattle ? UiKit.DangerColor : UiKit.TextColor;
            float pulse = 1f + Mathf.Sin(Time.unscaledTime * 4f) * 0.08f;
            icon.rectTransform.localScale = new Vector3(left ? -pulse : pulse, pulse, 1f);
            icon.color = Color.white;
        }

        // ---------- 見出し ----------

        private void BuildBanner()
        {
            var root = UiKit.Rect(hud, "Banner");
            UiKit.Place(root, new Vector2(0.5f, 0.7f), Vector2.zero, new Vector2(1500f, 200f), new Vector2(0.5f, 0.5f));
            banner = root.gameObject.AddComponent<CanvasGroup>();
            banner.alpha = 0f;
            var band = UiKit.Picture(root, "Band", Lighting.WhitePixel, new Color(0.02f, 0f, 0.03f, 0.7f), false);
            UiKit.Place(band.rectTransform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(1500f, 188f), new Vector2(0.5f, 0.5f));
            var top = UiKit.Ornament(root, "RuleTop", 1400f);
            UiKit.Place(top, new Vector2(0.5f, 0.5f), new Vector2(0f, 94f), top.sizeDelta, new Vector2(0.5f, 0.5f));
            var bottom = UiKit.Ornament(root, "RuleBottom", 1400f);
            UiKit.Place(bottom, new Vector2(0.5f, 0.5f), new Vector2(0f, -94f), bottom.sizeDelta, new Vector2(0.5f, 0.5f));
            bannerTitle = UiKit.Heading(root, "", UiKit.TitleSize, UiKit.Accent, TextAnchor.MiddleCenter);
            UiKit.Place(bannerTitle.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0f, 29f), new Vector2(1500f, 96f), new Vector2(0.5f, 0.5f));
            bannerSub = UiKit.Label(root, "", UiKit.Body, UiKit.TextColor, TextAnchor.MiddleCenter);
            UiKit.Place(bannerSub.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0f, -52f), new Vector2(1500f, 48f), new Vector2(0.5f, 0.5f));
        }

        private void ShowBanner(string title, string sub, Color color)
        {
            bannerTitle.text = title;
            bannerTitle.color = color;
            bannerSub.text = sub;
            bannerTime = 0f;
        }

        private void UpdateBanner()
        {
            bannerTime += Time.unscaledDeltaTime;
            float a = bannerTime < 0.3f ? bannerTime / 0.3f : bannerTime < 2.6f ? 1f : 1f - (bannerTime - 2.6f) / 0.6f;
            banner.alpha = Mathf.Clamp01(a);
            float s = bannerTime < 0.3f ? Mathf.Lerp(1.25f, 1f, bannerTime / 0.3f) : 1f;
            banner.transform.localScale = new Vector3(s, s, 1f);
        }

        // ---------- 画面のふち ----------

        private void BuildVignette()
        {
            vignette = UiKit.Picture(hud, "Vignette", UiKit.Vignette, new Color(0.02f, 0f, 0.03f, 0.8f), false);
            UiKit.Stretch(vignette.rectTransform);
            hurtFlash = UiKit.Picture(hud, "Hurt", UiKit.Vignette, new Color(0.7f, 0.04f, 0.08f, 0f), false);
            UiKit.Stretch(hurtFlash.rectTransform);
        }

        private void HandleDamaged(float amount)
        {
            hurtTimer = 0.45f;
        }

        private void UpdateEffects()
        {
            if (recentDamage.enabled)
            {
                if (damageHold > 0f) damageHold -= Time.deltaTime;
                else recentDamage.fillAmount = Mathf.MoveTowards(recentDamage.fillAmount, hpFill.fillAmount, Time.deltaTime * 1.5f);
                recentDamage.enabled = recentDamage.fillAmount > hpFill.fillAmount;
            }
            hurtTimer = Mathf.Max(0f, hurtTimer - Time.unscaledDeltaTime);
            float lowHp = stats.IsDead ? 0f : Mathf.InverseLerp(0.35f, 0.1f, stats.HP / Mathf.Max(0.01f, stats.MaxHP));
            float pulse = lowHp * (0.35f + 0.25f * Mathf.Sin(Time.unscaledTime * 5f));
            hurtFlash.color = new Color(0.7f, 0.04f, 0.08f, Mathf.Max(hurtTimer / 0.45f * 0.36f, pulse * 0.6f));
        }

        // ---------- ポーズ ----------

        private void HandleCancel()
        {
            if (resultShown) return;
            if (subRoot != null)
            {
                CloseSub();
                return;
            }
            if (paused) Resume();
            else Pause();
        }

        private void Pause()
        {
            if (paused || stats.IsDead || director.State != SurvivalState.Playing || (levelUp != null && levelUp.IsOpen) || SceneFlow.IsBusy) return;
            paused = true;
            savedTimeScale = Time.timeScale;
            Time.timeScale = 0f;
            GameAudio.SetMusicDuck(0.35f);
            GameAudio.Play(Sfx.Pause);

            var frame = MenuScreens.Window(menus, "Pause", "Respite", new Vector2(660f, 780f), out pauseRoot);
            var column = UiKit.Column(frame, "Buttons", 16f);
            UiKit.Place(column, new Vector2(0.5f, 1f), new Vector2(0f, -156f), new Vector2(460f, 520f));
            var resume = UiKit.Button(column, "Resume", new Vector2(440f, 84f), Resume);
            var settings = UiKit.Button(column, "Settings", new Vector2(440f, 84f), () => OpenSub(true));
            var how = UiKit.Button(column, "How to Play", new Vector2(440f, 84f), () => OpenSub(false));
            var retry = UiKit.Button(column, "Restart", new Vector2(440f, 84f), () => Leave(null));
            var title = UiKit.Button(column, "Return to Title", new Vector2(440f, 84f), () => Leave(titleScene));
            UiKit.LinkVertical(resume, settings, how, retry, title);
            int stageSeed = director.Stage != null ? director.Stage.Seed : 0;
            var seed = UiKit.Label(frame, "", UiKit.Small, UiKit.SubText, TextAnchor.LowerCenter);
            seed.SetWords($"Seed {stageSeed}", $"シード {stageSeed}");
            UiKit.Place(seed.rectTransform, new Vector2(0.5f, 0f), new Vector2(0f, 26f), new Vector2(400f, 40f), new Vector2(0.5f, 0f));
            pauseFirst = resume;
            UiKit.Select(resume);
        }

        private void Resume()
        {
            if (!paused) return;
            CloseSub();
            if (pauseRoot != null) Destroy(pauseRoot.gameObject);
            paused = false;
            Time.timeScale = savedTimeScale > 0f ? savedTimeScale : 1f;
            GameAudio.SetMusicDuck(1f);
            GameAudio.Play(Sfx.UiBack);
        }

        private void OpenSub(bool settings)
        {
            pauseRoot.gameObject.SetActive(false);
            var first = settings ? MenuScreens.Settings(menus, CloseSub, out subRoot) : MenuScreens.HowToPlay(menus, CloseSub, out subRoot);
            UiKit.Select(first);
        }

        private void CloseSub()
        {
            if (subRoot == null) return;
            Destroy(subRoot.gameObject);
            subRoot = null;
            if (pauseRoot != null)
            {
                pauseRoot.gameObject.SetActive(true);
                UiKit.Select(pauseFirst);
            }
        }

        private void Leave(string scene)
        {
            GameAudio.PlayMusic(MusicTrack.None);
            if (string.IsNullOrEmpty(scene)) SceneFlow.Reload();
            else SceneFlow.Load(scene);
        }

        // ---------- 結果 ----------

        private void HandleState(SurvivalState state)
        {
            if (state == SurvivalState.BossClear || state == SurvivalState.TimeClear) StartCoroutine(ShowResult(state));
        }

        private void HandlePlayerDied()
        {
            if (director.State == SurvivalState.Playing || director.State == SurvivalState.GameOver) StartCoroutine(ShowResult(SurvivalState.GameOver));
        }

        private IEnumerator ShowResult(SurvivalState state)
        {
            if (resultShown) yield break;
            resultShown = true;
            if (paused) Resume();
            GameAudio.PlayMusic(MusicTrack.None);
            GameAudio.Play(state == SurvivalState.GameOver ? Sfx.GameOver : Sfx.Clear);
            hud.gameObject.SetActive(false);
            pickupToast.SetVisible(false);
            var data = new MenuScreens.ResultData
            {
                Seconds = director.Elapsed,
                Level = experience.Level,
                Kills = director.Kills,
                Bosses = director.BossesDefeated,
                BossTotal = director.BossCount,
                Items = itemsPicked,
                Seed = director.Stage != null ? director.Stage.Seed : 0,
            };
            switch (state)
            {
                case SurvivalState.BossClear:
                    data.Title = "Victory";
                    data.TitleColor = UiKit.Accent;
                    data.Rank = data.Seconds <= 300f ? "S" : data.Seconds <= 450f ? "A" : "B";
                    break;
                case SurvivalState.TimeClear:
                    data.Title = "Endured";
                    data.TitleColor = UiKit.GoodColor;
                    data.Rank = data.Bosses > 0 ? "A" : "B";
                    break;
                default:
                    data.Title = "You Have Fallen";
                    data.TitleColor = UiKit.DangerColor;
                    data.Rank = data.Seconds >= 300f ? "C" : "D";
                    break;
            }
            yield return EndingPresentation.Play(menus, state);
            if (state != SurvivalState.GameOver)
            {
                GameAudio.PlayMusic(MusicTrack.Title);
                yield return EndingPresentation.Credits(menus);
                GameAudio.PlayMusic(MusicTrack.None);
            }
            var first = MenuScreens.Result(menus, data, () => Leave(null), () => Leave(titleScene), out _);
            UiKit.Select(first);
        }
    }
}
