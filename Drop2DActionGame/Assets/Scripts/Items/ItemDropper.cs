using System;
using UnityEngine;
using Random = UnityEngine.Random;

namespace Drop
{
    // 敵が倒れたとき、その場に経験値の玉と、確率でアイテムを落とす。シーンに1つ置く
    // 経験値の量は敵の ExperienceReward、付いていなければ experiencePerEnemy
    // 確率は dropChance × (1 + プレイヤーの DropRate)。どれを落とすかは weight の比で選ぶ
    // レア度は、落ちたアイテムの ItemRarityAura が出現時にプレイヤーの運で決める
    public class ItemDropper : MonoBehaviour
    {
        [Serializable]
        private struct Entry
        {
            public GameObject prefab;
            [Min(0f)] public float weight;
        }

        [SerializeField, Range(0f, 1f)] private float dropChance = 0.3f;
        [SerializeField] private Entry[] items = Array.Empty<Entry>();
        [SerializeField] private ExperienceOrb experienceOrb;
        [SerializeField, Min(0f)] private float experiencePerEnemy = 1f;
        // 経験値を何個の玉に分けて飛び散らせるか。経験値 1 あたり orbsPerExperience 個、orbCount の範囲に収める
        // 合計の経験値は変わらない
        [SerializeField, Min(0f)] private float orbsPerExperience = 4f;
        [SerializeField] private Vector2Int orbCount = new Vector2Int(4, 16);
        [SerializeField] private Vector2 orbBurstSpeed = new Vector2(4f, 9f);
        // アイテムが飛び散る速さ(最小, 最大)と、飛んでいる間の拾えない時間
        [SerializeField] private Vector2 itemBurstSpeed = new Vector2(4f, 8f);
        [SerializeField, Min(0f)] private float itemScatterTime = 0.6f;

        private EnemyDeathWatcher watcher;

        private void Awake() => watcher = new EnemyDeathWatcher(HandleEnemyDied);

        private void OnDisable() => watcher.Clear();

        private void Update() => watcher.Tick(Time.deltaTime);

        // 難易度の設定(ドロップの確率と、アイテムごとの出やすさ)を当てる。表にないアイテムの出やすさは 1
        public void ApplyConfig(DifficultyConfig config)
        {
            if (config == null || config.drops == null) return;
            dropChance = Mathf.Clamp01(config.drops.chance);
            for (int i = 0; i < items.Length; i++)
                if (items[i].prefab != null) items[i].weight = Mathf.Max(0f, config.ItemWeightOf(items[i].prefab.name));
        }

        public float CurrentDropChance()
        {
            var player = PlayerController.Current;
            float rate = player != null ? player.Stats.DropRate : 0f;
            return Mathf.Clamp01(dropChance * (1f + rate));
        }

        private void HandleEnemyDied(Stats enemy)
        {
            DropExperience(enemy);
            if (Random.value >= CurrentDropChance()) return;
            var prefab = Pick();
            if (prefab != null) DropScatter.Launch(Instantiate(prefab, enemy.transform.position, Quaternion.identity), itemBurstSpeed, itemScatterTime);
        }

        private void DropExperience(Stats enemy)
        {
            if (experienceOrb == null) return;
            float amount = enemy.TryGetComponent(out ExperienceReward reward) ? reward.Amount : experiencePerEnemy;
            if (amount <= 0f) return;
            int count = Mathf.Clamp(Mathf.RoundToInt(amount * orbsPerExperience), Mathf.Max(1, orbCount.x), Mathf.Max(1, orbCount.y));
            float each = amount / count;
            for (int i = 0; i < count; i++)
            {
                var orb = Instantiate(experienceOrb, enemy.transform.position, Quaternion.identity);
                orb.Amount = each;
                // 上向きの扇形に飛び散らせる
                if (orb.TryGetComponent(out Rigidbody2D body) && body.bodyType == RigidbodyType2D.Dynamic)
                {
                    float angle = Random.Range(20f, 160f) * Mathf.Deg2Rad;
                    float speed = Random.Range(orbBurstSpeed.x, orbBurstSpeed.y);
                    body.linearVelocity = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * speed;
                }
            }
        }

        private GameObject Pick()
        {
            float total = 0f;
            foreach (var e in items) if (e.prefab != null) total += e.weight;
            if (total <= 0f) return null;
            float pick = Random.value * total;
            foreach (var e in items)
            {
                if (e.prefab == null) continue;
                pick -= e.weight;
                if (pick < 0f) return e.prefab;
            }
            return null;
        }
    }
}
