using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace Drop
{
    // ステータスの伸び方をエディタ上で試算する。メニューの Drop > ステータスシミュレーター で開く
    // 値はプレハブとスクリプトの既定値から読む。プレハブを変えたら「再読み込み」を押す
    public class StatScalingSimulator : EditorWindow
    {
        private enum Tab { Level, Items, Experience, Enemies }
        private enum Strategy { Random, Prefer, Always }

        private class UpgradeDef
        {
            public string Label;
            public StatType Stat;
            public ModifierKind Kind;
            public float Min, Max, Step;

            public string RangeLabel => $"{Label}({LevelUpMenu.FormatValue(Kind, Min)}〜{LevelUpMenu.FormatValue(Kind, Max)})";
        }

        private class EffectDef
        {
            public string Label;
            // レア度の倍率 m から表示用の文字列を作る
            public Func<float, string> Format;
        }

        // 敵の値。画面で書き換えて試し、必要ならプレハブに保存する
        private class EnemyDef
        {
            public GameObject Prefab;
            public float HP, Attack, Defense, Exp;
            public bool HasReward;
        }

        private class ItemDef
        {
            public string Name;
            // 出現時に抽選しないアイテムのレア度
            public ItemRarity? FixedRarity;
            public readonly List<EffectDef> Effects = new List<EffectDef>();
        }

        private const float Col = 78f;
        private const float NameCol = 150f;

        // StatType の順に並べる
        private static readonly string[] statFields = { "maxHP", "attack", "defense", "moveSpeed", "jumpPower", "dropKickSpeed", "luck", "dropRate", "pickupRange" };
        private static readonly string[] statNames = { "最大HP", "攻撃力", "防御力", "移動速度", "ジャンプ力", "キック速度", "運", "ドロップ率", "吸い寄せ範囲" };
        private static readonly string[] strategyNames = { "ランダムに選ぶ", "出たら優先して選ぶ", "毎回選ぶ(上限)" };
        private static readonly ItemRarity[] rarities = (ItemRarity[])Enum.GetValues(typeof(ItemRarity));

        private readonly float[] baseStats = new float[statFields.Length];
        private readonly List<UpgradeDef> upgrades = new List<UpgradeDef>();
        private readonly List<ItemDef> items = new List<ItemDef>();
        private int choiceCount = 3;
        private float baseRequired = 5f;
        private float requiredPerLevel = 3f;
        private float expPerEnemy = 1f;
        private float dropChance = 0.3f;
        private string sourceNote = "";

        private Tab tab;
        private Vector2 scroll;

        // レベルごとのステータス
        private int maxLevel = 20;
        private Strategy strategy;
        private int preferred;
        private int runs = 500;
        private int seed = 1;
        private float[,] avg;
        private float[,] min;
        private float[,] max;

        // アイテムとレア度
        private float luck;
        private float dropRate;
        private int killsForDrops = 50;

        // 経験値
        private int kills = 50;

        // 敵との戦闘
        private readonly List<EnemyDef> enemies = new List<EnemyDef>();
        private int enemyIndex;

        [MenuItem("Drop/ステータスシミュレーター")]
        private static void Open() => GetWindow<StatScalingSimulator>("ステータス試算");

        private void OnEnable() => Reload();

        private void OnGUI()
        {
            using (new EditorGUILayout.HorizontalScope(EditorStyles.toolbar))
            {
                tab = (Tab)GUILayout.Toolbar((int)tab, new[] { "レベルごとのステータス", "アイテムとレア度", "経験値のたまり方", "敵との戦闘" }, EditorStyles.toolbarButton);
                GUILayout.FlexibleSpace();
                if (GUILayout.Button("再読み込み", EditorStyles.toolbarButton)) Reload();
            }
            EditorGUILayout.LabelField(sourceNote, EditorStyles.miniLabel);

            scroll = EditorGUILayout.BeginScrollView(scroll);
            switch (tab)
            {
                case Tab.Level: DrawLevelTab(); break;
                case Tab.Items: DrawItemsTab(); break;
                case Tab.Experience: DrawExperienceTab(); break;
                case Tab.Enemies: DrawEnemiesTab(); break;
            }
            EditorGUILayout.EndScrollView();
        }

        // ---------- 読み込み ----------

        private void Reload()
        {
            var notes = new List<string>();

            var player = FindPrefabWith<PlayerController>("Player");
            if (player != null && player.TryGetComponent(out Stats stats))
            {
                var so = new SerializedObject(stats);
                for (int i = 0; i < statFields.Length; i++)
                {
                    var p = so.FindProperty(statFields[i]);
                    baseStats[i] = p != null ? p.floatValue : 0f;
                }
                notes.Add("基礎値: " + player.name);
            }
            else notes.Add("Player のプレハブが見つかりません");

            ReadComponent<PlayerExperience>(player, so =>
            {
                baseRequired = so.FindProperty("baseRequired").floatValue;
                requiredPerLevel = so.FindProperty("requiredPerLevel").floatValue;
            });

            var hud = FindPrefabWith<Hud>("HUD");
            ReadComponent<LevelUpMenu>(hud, so =>
            {
                choiceCount = so.FindProperty("choiceCount").intValue;
                upgrades.Clear();
                var list = so.FindProperty("upgrades");
                for (int i = 0; i < list.arraySize; i++)
                {
                    var e = list.GetArrayElementAtIndex(i);
                    upgrades.Add(new UpgradeDef
                    {
                        Label = e.FindPropertyRelative("label").stringValue,
                        Stat = (StatType)e.FindPropertyRelative("stat").intValue,
                        Kind = (ModifierKind)e.FindPropertyRelative("kind").intValue,
                        Min = e.FindPropertyRelative("min").floatValue,
                        Max = e.FindPropertyRelative("max").floatValue,
                        Step = e.FindPropertyRelative("step").floatValue,
                    });
                }
            });
            preferred = Mathf.Clamp(preferred, 0, Mathf.Max(0, upgrades.Count - 1));

            ReadComponent<ItemDropper>(null, so =>
            {
                dropChance = so.FindProperty("dropChance").floatValue;
                expPerEnemy = so.FindProperty("experiencePerEnemy").floatValue;
            });

            LoadItems();
            LoadEnemies();
            notes.Add($"敵 {enemies.Count} 体");
            notes.Add($"アイテム {items.Count} 個");
            sourceNote = string.Join(" / ", notes);
            avg = null;
        }

        // 付いていればプレハブの値、なければスクリプトの既定値を読む
        private static void ReadComponent<T>(GameObject prefab, Action<SerializedObject> read) where T : MonoBehaviour
        {
            if (prefab != null && prefab.TryGetComponent(out T onPrefab))
            {
                read(new SerializedObject(onPrefab));
                return;
            }
            var temp = new GameObject("StatSimulatorTemp") { hideFlags = HideFlags.HideAndDontSave };
            try { read(new SerializedObject(temp.AddComponent<T>())); }
            finally { DestroyImmediate(temp); }
        }

        private static GameObject FindPrefabWith<T>(string preferredName) where T : Component
        {
            GameObject found = null;
            foreach (var guid in AssetDatabase.FindAssets("t:Prefab", new[] { "Assets/Prefabs" }))
            {
                var go = AssetDatabase.LoadAssetAtPath<GameObject>(AssetDatabase.GUIDToAssetPath(guid));
                if (go == null || !go.TryGetComponent(out T _)) continue;
                if (go.name == preferredName) return go;
                if (found == null) found = go;
            }
            return found;
        }

        private void LoadItems()
        {
            items.Clear();
            foreach (var guid in AssetDatabase.FindAssets("t:Prefab", new[] { "Assets/Prefabs/Items" }))
            {
                var path = AssetDatabase.GUIDToAssetPath(guid);
                var go = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                if (go == null) continue;
                var item = new ItemDef { Name = Path.GetFileNameWithoutExtension(path).Replace("Pickup_", "") };

                if (go.TryGetComponent(out ItemRarityAura aura))
                {
                    var so = new SerializedObject(aura);
                    var roll = so.FindProperty("rollOnSpawn");
                    if (roll != null && !roll.boolValue)
                        item.FixedRarity = (ItemRarity)so.FindProperty("rarity").intValue;
                }
                else item.FixedRarity = ItemRarity.Common;

                if (go.TryGetComponent(out StatBoostPickup boost)) AddBoostEffects(item, new SerializedObject(boost));
                if (go.TryGetComponent(out JumpUpPickup jump))
                {
                    var so = new SerializedObject(jump);
                    AddModifierEffect(item, (StatType)so.FindProperty("stat").intValue, (ModifierKind)so.FindProperty("kind").intValue,
                        so.FindProperty("value").floatValue, so.FindProperty("duration").floatValue);
                }
                if (go.TryGetComponent(out PassivePickup passive))
                {
                    var effect = new SerializedObject(passive).FindProperty("effect").objectReferenceValue;
                    string effectName = effect != null ? effect.GetType().Name : "?";
                    item.Effects.Add(new EffectDef { Label = effectName + " のレベル", Format = m => $"+{m:0.##}" });
                }
                if (item.Effects.Count > 0) items.Add(item);
            }
            items.Sort((a, b) => string.CompareOrdinal(a.Name, b.Name));
        }

        private static void AddBoostEffects(ItemDef item, SerializedObject so)
        {
            var boosts = so.FindProperty("boosts");
            for (int i = 0; i < boosts.arraySize; i++)
            {
                var b = boosts.GetArrayElementAtIndex(i);
                AddModifierEffect(item, (StatType)b.FindPropertyRelative("stat").intValue, (ModifierKind)b.FindPropertyRelative("kind").intValue,
                    b.FindPropertyRelative("value").floatValue, b.FindPropertyRelative("duration").floatValue);
            }
            float heal = so.FindProperty("heal").floatValue;
            if (heal > 0f) item.Effects.Add(new EffectDef { Label = "回復", Format = m => $"{heal * m:0.##}" });
            float inv = so.FindProperty("invincibleSeconds").floatValue;
            if (inv > 0f) item.Effects.Add(new EffectDef { Label = "無敵(秒)", Format = m => $"{inv * m:0.##}" });
        }

        private static void AddModifierEffect(ItemDef item, StatType stat, ModifierKind kind, float value, float duration)
        {
            string label = statNames[(int)stat] + (duration > 0f ? $"({duration:0.#}秒)" : "(永続)");
            item.Effects.Add(new EffectDef
            {
                Label = label,
                Format = m =>
                {
                    float v = ItemRarityTable.Scale(kind, value, m);
                    return kind == ModifierKind.Add ? $"+{v:0.##}" : $"×{v:0.##}";
                }
            });
        }

        // ---------- レベルごとのステータス ----------

        private void DrawLevelTab()
        {
            EditorGUILayout.HelpBox("レベルアップのたびに選択肢から1つ選んだときの、各レベルのステータス。アイテムは含みません。" +
                                    "上がり幅もランダムなので、試行回数ぶん繰り返した平均と、最小〜最大を出します。", MessageType.None);
            if (upgrades.Count == 0)
            {
                EditorGUILayout.HelpBox("LevelUpMenu の選択肢がありません", MessageType.Warning);
                return;
            }

            DrawProgressionSettings();
            EditorGUILayout.Space();

            bool showRange = true;
            Header("Lv", statNames);
            for (int lv = 0; lv < maxLevel; lv++)
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    GUILayout.Label((lv + 1).ToString(), GUILayout.Width(40f));
                    for (int s = 0; s < statFields.Length; s++)
                    {
                        string text = Number(avg[lv, s]);
                        if (showRange && max[lv, s] - min[lv, s] > 0.001f) text += $"\n{Number(min[lv, s])}〜{Number(max[lv, s])}";
                        GUILayout.Label(text, GUILayout.Width(Col));
                    }
                }
            }
        }

        // レベルの上げ方の設定。レベルのタブと戦闘のタブで共通
        private void DrawProgressionSettings()
        {
            EditorGUI.BeginChangeCheck();
            maxLevel = EditorGUILayout.IntSlider("最大レベル", maxLevel, 2, 100);
            strategy = (Strategy)EditorGUILayout.Popup("選び方", (int)strategy, strategyNames);
            using (new EditorGUI.DisabledScope(strategy == Strategy.Random))
            {
                var labels = upgrades.ConvertAll(u => u.RangeLabel).ToArray();
                preferred = EditorGUILayout.Popup("選ぶステータスアップ", preferred, labels);
            }
            runs = Mathf.Clamp(EditorGUILayout.IntField("試行回数", runs), 1, 100000);
            seed = EditorGUILayout.IntField("乱数のシード", seed);
            // 経験値のタブで最大レベルを変えたときも作り直す
            if (EditorGUI.EndChangeCheck() || avg == null || avg.GetLength(0) != maxLevel) SimulateLevels();
            EditorGUILayout.LabelField($"選択肢 {choiceCount} 個 / 候補 {upgrades.Count} 種", EditorStyles.miniLabel);
        }

        private void SimulateLevels()
        {
            int statCount = statFields.Length;
            avg = new float[maxLevel, statCount];
            min = new float[maxLevel, statCount];
            max = new float[maxLevel, statCount];
            for (int lv = 0; lv < maxLevel; lv++)
                for (int s = 0; s < statCount; s++) { min[lv, s] = float.MaxValue; max[lv, s] = float.MinValue; }

            var rng = new System.Random(seed);
            var add = new float[statCount];
            var mul = new float[statCount];
            var offer = new List<int>();
            int trials = runs;

            for (int run = 0; run < trials; run++)
            {
                Array.Clear(add, 0, statCount);
                for (int s = 0; s < statCount; s++) mul[s] = 1f;
                Record(0, add, mul);
                for (int lv = 1; lv < maxLevel; lv++)
                {
                    var u = upgrades[Choose(rng, offer)];
                    float value = LevelUpMenu.RollValue(u.Min, u.Max, u.Step, (float)rng.NextDouble());
                    if (u.Kind == ModifierKind.Add) add[(int)u.Stat] += value;
                    else mul[(int)u.Stat] *= value;
                    Record(lv, add, mul);
                }
            }
            for (int lv = 0; lv < maxLevel; lv++)
                for (int s = 0; s < statCount; s++) avg[lv, s] /= trials;
        }

        // LevelUpMenu と同じく、重ならない choiceCount 個から選ぶ
        private int Choose(System.Random rng, List<int> offer)
        {
            if (strategy == Strategy.Always) return preferred;
            offer.Clear();
            for (int i = 0; i < upgrades.Count; i++) offer.Add(i);
            for (int i = offer.Count - 1; i > 0; i--)
            {
                int j = rng.Next(i + 1);
                (offer[i], offer[j]) = (offer[j], offer[i]);
            }
            int count = Mathf.Min(choiceCount, offer.Count);
            int at = offer.IndexOf(preferred);
            if (strategy == Strategy.Prefer && at >= 0 && at < count) return preferred;
            return offer[rng.Next(count)];
        }

        private void Record(int lv, float[] add, float[] mul)
        {
            for (int s = 0; s < statFields.Length; s++)
            {
                // Stats.Get と同じ式
                float v = Mathf.Max(0f, (baseStats[s] + add[s]) * mul[s]);
                avg[lv, s] += v;
                min[lv, s] = Mathf.Min(min[lv, s], v);
                max[lv, s] = Mathf.Max(max[lv, s], v);
            }
        }

        // ---------- アイテムとレア度 ----------

        private void DrawItemsTab()
        {
            luck = EditorGUILayout.Slider("運", luck, 0f, 5f);
            dropRate = EditorGUILayout.Slider("ドロップ増加率", dropRate, 0f, 5f);
            killsForDrops = Mathf.Max(0, EditorGUILayout.IntField("倒す敵の数", killsForDrops));

            float chance = Mathf.Clamp01(dropChance * (1f + dropRate));
            EditorGUILayout.LabelField($"1体あたりのドロップ率 {chance:P1}(基本 {dropChance:P0} × {1f + dropRate:0.##})" +
                                       $" / {killsForDrops} 体で平均 {chance * killsForDrops:0.#} 個");
            EditorGUILayout.Space();

            var rarityNames = Array.ConvertAll(rarities, r => r.ToString());
            Header("レア度", rarityNames, "期待値");
            Row("出る確率", Array.ConvertAll(rarities, r => $"{ItemRarityTable.Chance(r, luck):P1}"), "");
            Row("効果の倍率", Array.ConvertAll(rarities, r => $"×{ItemRarityTable.Multiplier(r):0.##}"), $"×{ExpectedMultiplier():0.##}");
            EditorGUILayout.Space();

            EditorGUILayout.LabelField("アイテムごとの効果(レア度別と、今の運での期待値)", EditorStyles.boldLabel);
            Header("アイテム / 効果", rarityNames, "期待値");
            foreach (var item in items)
            {
                string title = item.Name + (item.FixedRarity != null ? $"  [固定: {item.FixedRarity}]" : "");
                EditorGUILayout.LabelField(title, EditorStyles.boldLabel);
                foreach (var e in item.Effects)
                {
                    if (item.FixedRarity is ItemRarity fixedRarity)
                    {
                        float m = ItemRarityTable.Multiplier(fixedRarity);
                        Row("  " + e.Label, Array.ConvertAll(rarities, _ => "-"), e.Format(m));
                    }
                    else Row("  " + e.Label, Array.ConvertAll(rarities, r => e.Format(ItemRarityTable.Multiplier(r))), e.Format(ExpectedMultiplier()));
                }
            }
        }

        private float ExpectedMultiplier()
        {
            float sum = 0f;
            foreach (var r in rarities) sum += ItemRarityTable.Chance(r, luck) * ItemRarityTable.Multiplier(r);
            return sum;
        }

        // ---------- 敵との戦闘 ----------

        private void LoadEnemies()
        {
            enemies.Clear();
            foreach (var guid in AssetDatabase.FindAssets("t:Prefab", new[] { "Assets/Prefabs/Enemies" }))
            {
                var go = AssetDatabase.LoadAssetAtPath<GameObject>(AssetDatabase.GUIDToAssetPath(guid));
                if (go == null || !go.TryGetComponent(out Stats stats) || stats.Team != Team.Enemy) continue;
                var e = new EnemyDef { Prefab = go };
                ReadEnemy(e);
                enemies.Add(e);
            }
            enemies.Sort((a, b) => string.CompareOrdinal(a.Prefab.name, b.Prefab.name));
            enemyIndex = Mathf.Clamp(enemyIndex, 0, Mathf.Max(0, enemies.Count - 1));
        }

        private void ReadEnemy(EnemyDef e)
        {
            var so = new SerializedObject(e.Prefab.GetComponent<Stats>());
            e.HP = so.FindProperty("maxHP").floatValue;
            e.Attack = so.FindProperty("attack").floatValue;
            e.Defense = so.FindProperty("defense").floatValue;
            e.HasReward = e.Prefab.TryGetComponent(out ExperienceReward reward);
            e.Exp = e.HasReward ? new SerializedObject(reward).FindProperty("amount").floatValue : expPerEnemy;
        }

        private static void SaveEnemy(EnemyDef e)
        {
            var so = new SerializedObject(e.Prefab.GetComponent<Stats>());
            so.FindProperty("maxHP").floatValue = e.HP;
            so.FindProperty("attack").floatValue = e.Attack;
            so.FindProperty("defense").floatValue = e.Defense;
            so.ApplyModifiedProperties();
            // 経験値は ExperienceReward が付いているときだけ保存する。付いていなければ ItemDropper の既定値
            if (e.Prefab.TryGetComponent(out ExperienceReward reward))
            {
                var r = new SerializedObject(reward);
                r.FindProperty("amount").floatValue = e.Exp;
                r.ApplyModifiedProperties();
            }
            EditorUtility.SetDirty(e.Prefab);
            AssetDatabase.SaveAssetIfDirty(e.Prefab);
        }

        private void DrawEnemiesTab()
        {
            EditorGUILayout.HelpBox("プレイヤーのレベルごとに、敵を倒すのに必要な攻撃回数と、プレイヤーが倒れるまでの被弾数を出します。" +
                                    "ダメージは max(1, 攻撃力 - 防御力)。プレイヤーのステータスは下の設定で上げたときの平均で、アイテムは含みません。" +
                                    "敵の値は書き換えて試せます。「プレハブに保存」を押すまでプレハブには反映しません。", MessageType.None);
            if (enemies.Count == 0)
            {
                EditorGUILayout.HelpBox("Prefabs/Enemies に敵のプレハブがありません", MessageType.Warning);
                return;
            }
            if (upgrades.Count == 0)
            {
                EditorGUILayout.HelpBox("LevelUpMenu の選択肢がありません", MessageType.Warning);
                return;
            }

            DrawProgressionSettings();
            EditorGUILayout.Space();

            enemyIndex = EditorGUILayout.Popup("敵", enemyIndex, enemies.ConvertAll(x => x.Prefab.name).ToArray());
            var e = enemies[enemyIndex];
            e.HP = Mathf.Max(0.01f, EditorGUILayout.FloatField("HP", e.HP));
            e.Attack = Mathf.Max(0f, EditorGUILayout.FloatField("攻撃力", e.Attack));
            e.Defense = Mathf.Max(0f, EditorGUILayout.FloatField("防御力", e.Defense));
            e.Exp = Mathf.Max(0f, EditorGUILayout.FloatField(e.HasReward ? "経験値" : "経験値(ItemDropper の既定値)", e.Exp));
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("プレハブの値に戻す")) ReadEnemy(e);
                // Samples は見本なので書き換えない
                bool isSample = AssetDatabase.GetAssetPath(e.Prefab).Contains("/Samples/");
                using (new EditorGUI.DisabledScope(isSample))
                if (GUILayout.Button(isSample ? "見本のため保存不可" : "プレハブに保存") &&
                    EditorUtility.DisplayDialog("敵のプレハブに保存", $"{e.Prefab.name} の HP・攻撃力・防御力" +
                        (e.HasReward ? "・経験値" : "") + " をプレハブに書き込みます。", "保存", "やめる"))
                    SaveEnemy(e);
            }
            EditorGUILayout.Space();

            int hpIndex = (int)StatType.MaxHP, atkIndex = (int)StatType.Attack, defIndex = (int)StatType.Defense;
            Header("Lv", new[] { "最大HP", "攻撃力", "防御力", "倒すまで(回)", "倒れるまで(回)", "到達までの敵数" });
            float total = 0f;
            for (int lv = 0; lv < maxLevel; lv++)
            {
                float hp = avg[lv, hpIndex], atk = avg[lv, atkIndex], def = avg[lv, defIndex];
                int hitsToKill = Mathf.CeilToInt(e.HP / Mathf.Max(1f, atk - e.Defense) - 0.0001f);
                int hitsToDie = Mathf.CeilToInt(hp / Mathf.Max(1f, e.Attack - def) - 0.0001f);
                string killsNeeded = e.Exp > 0f ? Mathf.CeilToInt(total / e.Exp - 0.0001f).ToString() : "-";
                Row((lv + 1).ToString(), new[] { Number(hp), Number(atk), Number(def), hitsToKill.ToString(), hitsToDie.ToString(), killsNeeded }, null, 40f);
                total += Required(lv + 1);
            }
            EditorGUILayout.LabelField("「到達までの敵数」は、この敵だけを倒し続けたときに、そのレベルに届くまでに倒す数", EditorStyles.miniLabel);
        }

        // ---------- 経験値 ----------

        private void DrawExperienceTab()
        {
            EditorGUILayout.LabelField($"必要経験値 = {baseRequired:0.##} + {requiredPerLevel:0.##} × (レベル - 1)");
            expPerEnemy = Mathf.Max(0.01f, EditorGUILayout.FloatField("敵1体の経験値", expPerEnemy));
            maxLevel = EditorGUILayout.IntSlider("最大レベル", maxLevel, 2, 100);
            kills = Mathf.Max(0, EditorGUILayout.IntField("倒した敵の数", kills));

            int reached = 1;
            float rest = kills * expPerEnemy;
            while (rest >= Required(reached)) { rest -= Required(reached); reached++; }
            EditorGUILayout.LabelField($"{kills} 体倒すと Lv {reached}(次まで {Required(reached) - rest:0.##})", EditorStyles.boldLabel);
            EditorGUILayout.Space();

            Header("Lv", new[] { "次まで", "累計", "必要な敵(累計)" });
            float total = 0f;
            for (int lv = 1; lv <= maxLevel; lv++)
            {
                Row(lv.ToString(), new[]
                {
                    lv < maxLevel ? Number(Required(lv)) : "-",
                    Number(total),
                    Mathf.CeilToInt(total / expPerEnemy - 0.0001f).ToString(),
                }, null, 40f);
                total += Required(lv);
            }
        }

        // PlayerExperience.Required と同じ式
        private float Required(int level) => baseRequired + requiredPerLevel * (level - 1);

        // ---------- 表示 ----------

        private static void Header(string first, string[] columns, string last = null)
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.Label(first, EditorStyles.boldLabel, GUILayout.Width(first == "Lv" ? 40f : NameCol));
                foreach (var c in columns) GUILayout.Label(c, EditorStyles.boldLabel, GUILayout.Width(Col));
                if (last != null) GUILayout.Label(last, EditorStyles.boldLabel, GUILayout.Width(Col));
            }
        }

        private static void Row(string first, string[] cells, string last, float firstWidth = NameCol)
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.Label(first, GUILayout.Width(firstWidth));
                foreach (var c in cells) GUILayout.Label(c, GUILayout.Width(Col));
                if (last != null) GUILayout.Label(last, GUILayout.Width(Col));
            }
        }

        private static string Number(float v) => v.ToString("0.##");
    }
}
