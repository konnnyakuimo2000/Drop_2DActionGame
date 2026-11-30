using UnityEngine;

namespace Drop
{
    // 被弾したあとの無敵時間をのばす。レベルでさらにのびる
    public class CharmEffect : PassiveEffect
    {
        [SerializeField] private float invincibleSeconds = 1.2f;
        [SerializeField] private float secondsPerLevel = 0.2f;

        private float lastHP;

        private void OnEnable()
        {
            lastHP = Stats.HP;
            Stats.OnHPChanged += HandleHPChanged;
        }

        private void OnDisable() => Stats.OnHPChanged -= HandleHPChanged;

        private void HandleHPChanged(float hp, float max)
        {
            // 最大HPの低下で切り詰められた分を除き、被弾硬直中のHP減少だけを見る。
            if (hp > 0f && hp < Mathf.Min(lastHP, max) && Stats.IsStunned && Stats.IsInvincible)
                Stats.SetInvincible(invincibleSeconds + secondsPerLevel * (Level - 1));
            lastHP = hp;
        }
    }
}
