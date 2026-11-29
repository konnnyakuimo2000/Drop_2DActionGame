using System.Collections.Generic;
using UnityEngine;

namespace Drop
{
    // 落としたアイテムを飛び散らせる。飛んでいる間(delay 秒)は拾う判定(トリガー)を切っておく
    // 切っている間に重なっていても、判定を戻したときに OnTriggerEnter2D が呼ばれて拾える
    public class DropScatter : MonoBehaviour
    {
        private readonly List<Collider2D> triggers = new List<Collider2D>();
        private float remaining;

        // 上向きの扇形のランダムな向きに飛ばす
        public static void Launch(GameObject item, Vector2 speedRange, float delay)
        {
            float angle = Random.Range(20f, 160f) * Mathf.Deg2Rad;
            float speed = Random.Range(speedRange.x, speedRange.y);
            LaunchWithVelocity(item, new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * speed, delay);
        }

        public static void LaunchWithVelocity(GameObject item, Vector2 velocity, float delay)
        {
            if (item.TryGetComponent(out Rigidbody2D body) && body.bodyType == RigidbodyType2D.Dynamic)
                body.linearVelocity = velocity;
            if (delay <= 0f) return;
            var scatter = item.AddComponent<DropScatter>();
            scatter.remaining = delay;
            foreach (var c in item.GetComponentsInChildren<Collider2D>())
            {
                if (!c.isTrigger || !c.enabled) continue;
                c.enabled = false;
                scatter.triggers.Add(c);
            }
        }

        private void Update()
        {
            remaining -= Time.deltaTime;
            if (remaining > 0f) return;
            foreach (var c in triggers)
                if (c != null) c.enabled = true;
            Destroy(this);
        }
    }
}
