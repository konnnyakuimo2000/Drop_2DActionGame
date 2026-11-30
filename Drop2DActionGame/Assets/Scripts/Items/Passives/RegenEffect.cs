using UnityEngine;

namespace Drop
{
    // 一定時間ごとに HP を回復する。レベルが上がるごとに回復間隔を intervalPerLevel 秒短縮する(minInterval 秒まで)
    public class RegenEffect : PassiveEffect
    {
        [SerializeField] private float amount = 0.5f;
        [SerializeField] private float interval = 10f;
        [SerializeField] private float intervalPerLevel = 0.5f;
        [SerializeField] private float minInterval = 3f;

        private float timer;

        private void Update()
        {
            if (Stats.IsDead) return;
            timer += Time.deltaTime;
            if (timer < Mathf.Max(minInterval, interval - (Level - 1f) * intervalPerLevel)) return;
            timer = 0f;
            if (Stats.HP < Stats.MaxHP) Stats.Heal(amount);
        }
    }
}
