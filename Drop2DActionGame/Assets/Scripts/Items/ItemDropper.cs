using System;
using UnityEngine;
using Random = UnityEngine.Random;

namespace Drop
{
    // 敵が倒れたとき、確率でその場にアイテムを落とす。シーンに1つ置く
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
            if (Random.value >= CurrentDropChance()) return;
            var prefab = Pick();
            if (prefab == null) return;

            var item = Instantiate(prefab, enemy.transform.position, Quaternion.identity);
            if (item.TryGetComponent(out Rigidbody2D body) && body.bodyType == RigidbodyType2D.Dynamic)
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
