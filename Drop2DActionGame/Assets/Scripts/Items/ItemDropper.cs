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
        // 落ちたときに跳ねる速さ。x は左右ランダムの最大
        [SerializeField] private Vector2 popVelocity = new Vector2(1.5f, 6f);

        private EnemyDeathWatcher watcher;

        private void Awake() => watcher = new EnemyDeathWatcher(HandleEnemyDied);

        private void OnDisable() => watcher.Clear();

        private void Update() => watcher.Tick(Time.deltaTime);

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
            if (prefab != null) Pop(Instantiate(prefab, enemy.transform.position, Quaternion.identity));
        }

        private void DropExperience(Stats enemy)
        {
            if (experienceOrb == null) return;
            float amount = enemy.TryGetComponent(out ExperienceReward reward) ? reward.Amount : experiencePerEnemy;
            if (amount <= 0f) return;
            var orb = Instantiate(experienceOrb, enemy.transform.position, Quaternion.identity);
            orb.Amount = amount;
            Pop(orb.gameObject);
        }

        private void Pop(GameObject dropped)
        {
            if (dropped.TryGetComponent(out Rigidbody2D body) && body.bodyType == RigidbodyType2D.Dynamic)
                body.linearVelocity = new Vector2(Random.Range(-1f, 1f) * popVelocity.x, popVelocity.y);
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
