using System;
using System.Collections.Generic;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Drop
{
    // シーン内の敵を定期的に探して OnDied を購読し、倒れたら onDied を呼ぶ
    // 探す間隔より短い間に出現して倒れた敵は数えない
    public class EnemyDeathWatcher
    {
        private const float ScanInterval = 0.5f;

        private readonly Action<Stats> onDied;
        private readonly Dictionary<Stats, Action> watched = new Dictionary<Stats, Action>();
        private readonly List<Stats> removed = new List<Stats>();
        private float scanTimer;

        public EnemyDeathWatcher(Action<Stats> onDied) => this.onDied = onDied;

        // 持ち主の Update から毎フレーム呼ぶ
        public void Tick(float deltaTime)
        {
            scanTimer -= deltaTime;
            if (scanTimer > 0f) return;
            scanTimer = ScanInterval;

            foreach (var s in Object.FindObjectsByType<Stats>())
            {
                if (s.Team != Team.Enemy || s.IsDead || watched.ContainsKey(s)) continue;
                var enemy = s;
                Action handler = () => onDied(enemy);
                enemy.OnDied += handler;
                watched.Add(enemy, handler);
            }

            // 消えた敵を外す
            removed.Clear();
            foreach (var key in watched.Keys)
                if (key == null || key.IsDead) removed.Add(key);
            foreach (var key in removed)
            {
                if (key != null) key.OnDied -= watched[key];
                watched.Remove(key);
            }
        }

        // 持ち主の OnDisable から呼ぶ
        public void Clear()
        {
            foreach (var pair in watched)
                if (pair.Key != null) pair.Key.OnDied -= pair.Value;
            watched.Clear();
            scanTimer = 0f;
        }
    }
}
