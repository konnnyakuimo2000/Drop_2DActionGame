using UnityEngine;

namespace Drop
{
    // 取得アイテムによる無敵の再使用時刻をプレイヤーごとに保持する。
    [DisallowMultipleComponent]
    public class PickupInvincibility : MonoBehaviour
    {
        private const float RecoverySeconds = 6f;
        private double availableAt;

        public bool TryGrant(Stats stats, float seconds, out float wait)
        {
            double now = Time.timeAsDouble;
            wait = (float)(availableAt - now);
            if (wait > 0f) return false;
            stats.SetInvincible(seconds);
            availableAt = now + seconds + RecoverySeconds;
            return true;
        }
    }
}
