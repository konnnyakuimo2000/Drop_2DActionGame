using UnityEngine;

namespace Drop
{
    // 敵に付けると、倒したときに落とす経験値の量を変えられる。付いていなければ ItemDropper の既定値
    public class ExperienceReward : MonoBehaviour
    {
        [SerializeField, Min(0f)] private float amount = 1f;

        // 時間による強化などで掛ける倍率
        public float Multiplier { get; set; } = 1f;

        // 倍率を掛ける前の量。実行時に付けた敵では、難易度の設定から入れる
        public float BaseAmount
        {
            get => amount;
            set => amount = Mathf.Max(0f, value);
        }

        public float Amount => amount * Multiplier;
    }
}
