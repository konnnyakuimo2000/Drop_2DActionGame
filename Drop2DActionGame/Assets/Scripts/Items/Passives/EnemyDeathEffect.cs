using UnityEngine;

namespace Drop
{
    // 敵が倒れたときに働く効果の土台
    public abstract class EnemyDeathEffect : PassiveEffect
    {
        private EnemyDeathWatcher watcher;

        protected abstract void OnEnemyDied(Stats enemy);

        private void Awake() => watcher = new EnemyDeathWatcher(OnEnemyDied);

        private void OnDisable() => watcher.Clear();

        private void Update() => watcher.Tick(Time.deltaTime);
    }
}
