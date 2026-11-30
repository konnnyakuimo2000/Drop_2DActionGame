using System;
using UnityEngine;

namespace Drop
{
    // 難易度の設定。Assets/Settings/Resources/Difficulty.json を起動時に読む
    // 敵の出方・時間による強化・ボス・ドロップ・地形の壊れ方をここにまとめ、ゲームとシミュレータ(Tools/DifficultySim)が同じ値を使う
    // 項目を足したら、シミュレータと Tools/DifficultySim/README.md も合わせる
    [Serializable]
    public class DifficultyConfig
    {
        public int version = 1;
        // 制限時間(秒)
        public float timeLimitSeconds = 600f;
        // 始まってから敵を出さない秒数
        public float startDelaySeconds = 6f;
        // 同時にいる敵の上限
        public int maxAlive = 60;
        public EnemyScaling scaling = new EnemyScaling();
        public EnemyTuning[] enemies = Array.Empty<EnemyTuning>();
        public SpawnPhase[] phases = Array.Empty<SpawnPhase>();
        public BossTuning boss = new BossTuning();
        public DropTuning drops = new DropTuning();
        public TerrainTuning terrain = new TerrainTuning();

        // 経過時間 t(分)による敵の強化。HP と速さは ×(1 + 値 × t)、攻撃と防御は + 値 × t
        [Serializable]
        public class EnemyScaling
        {
            public float hpPerMinute = 0.25f;
            public float attackPerMinute = 0.2f;
            public float defensePerMinute = 0.1f;
            public float speedPerMinute = 0.03f;
            public float maxSpeedMultiplier = 1.3f;
            public float expPerMinute = 0.15f;
        }

        // 敵の種類ごとの調整。hp・attack・speed はプレハブの値に掛ける倍率、exp は倒したときの経験値
        [Serializable]
        public class EnemyTuning
        {
            public string id;
            public float hp = 1f;
            public float attack = 1f;
            public float speed = 1f;
            public float exp = 1f;
            // 同時にいる数の上限。0 なら上限なし(重い敵を出しすぎないため)
            public int maxAlive;
        }

        // fromMinute 分から次の段階までの出方。interval 秒ごとに、画面の左右それぞれへ minCount〜maxCount 体
        [Serializable]
        public class SpawnPhase
        {
            public float fromMinute;
            public float interval = 4f;
            public int minCount = 1;
            public int maxCount = 1;
            public SpawnWeight[] spawn = Array.Empty<SpawnWeight>();
        }

        [Serializable]
        public class SpawnWeight
        {
            public string id;
            public float weight = 1f;
        }

        // 左右の主。巣に入って戦いが始まったときの経過時間 t(分)で強くする
        [Serializable]
        public class BossTuning
        {
            public float hp = 120f;
            public float attack = 2f;
            public float defense = 1f;
            public float hpPerMinute = 0.2f;
            public float attackPerMinute = 0.15f;
            public float exp = 50f;
            // 倒したときに必ず落とすアイテムの、最低のレア度(0 コモン 〜 4 レジェンダリー)
            public int minDropRarity = 3;
        }

        // 敵が倒れたときのアイテムの出方。確率は chance ×(1 + プレイヤーのドロップ率)
        [Serializable]
        public class DropTuning
        {
            public float chance = 0.25f;
            // 出やすさの比。表にないアイテムは 1
            public ItemWeight[] itemWeights = Array.Empty<ItemWeight>();
        }

        [Serializable]
        public class ItemWeight
        {
            // プレハブ名(例: Pickup_Konjac)
            public string prefab;
            public float weight = 1f;
        }

        // 落下蹴りで地形を壊すときの穴の大きさ(マス)。蹴りの速さが minSpeed 未満なら壊さない
        [Serializable]
        public class TerrainTuning
        {
            public bool kickBreaksTerrain = true;
            public float kickMinSpeed = 8f;
            public float kickRadius = 1.2f;
            // 蹴りの速さが 1 増えるごとに広がる半径
            public float kickRadiusPerSpeed = 0.02f;
            public float kickMaxRadius = 2.2f;
        }

        public EnemyTuning Enemy(string id)
        {
            foreach (var e in enemies)
                if (e != null && e.id == id) return e;
            return null;
        }

        public SpawnPhase PhaseAt(float minutes, out int index)
        {
            index = -1;
            SpawnPhase current = null;
            for (int i = 0; i < phases.Length; i++)
            {
                if (phases[i] == null || phases[i].fromMinute > minutes) continue;
                current = phases[i];
                index = i;
            }
            return current;
        }

        public float ItemWeightOf(string prefabName, float fallback = 1f)
        {
            foreach (var w in drops.itemWeights)
                if (w != null && w.prefab == prefabName) return w.weight;
            return fallback;
        }

        // ---------- 読み込み ----------

        private const string ResourcePath = "Difficulty";
        private static DifficultyConfig current;

        // ドメインリロードが無効なので、Play のたびに読み直す
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() => current = null;

        public static DifficultyConfig Current => current ??= Load();

        private static DifficultyConfig Load()
        {
            var text = Resources.Load<TextAsset>(ResourcePath);
            if (text == null)
            {
                Debug.LogWarning("Difficulty.json が見つからないので、既定の難易度で動かします");
                return new DifficultyConfig();
            }
            try
            {
                return JsonUtility.FromJson<DifficultyConfig>(text.text) ?? new DifficultyConfig();
            }
            catch (Exception e)
            {
                Debug.LogError($"Difficulty.json を読めませんでした: {e.Message}");
                return new DifficultyConfig();
            }
        }
    }
}
