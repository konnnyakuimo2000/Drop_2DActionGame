using UnityEngine;

namespace Drop
{
    // 一定時間ごとに HP を回復する。レベルが上がるごとに回復間隔を1秒短縮する
    public class RegenEffect : PassiveEffect
    {
        [SerializeField] private float amount = 1f;
        [SerializeField] private float interval = 8f;

        private float timer;

        private void Update()
        {
            if (Stats.IsDead) return;
            timer += Time.deltaTime;
            if (timer < Mathf.Max(1f, interval - (Level - 1f))) return;
            timer = 0f;
            if (Stats.HP < Stats.MaxHP) Stats.Heal(amount);
        }
    }
}
