using UnityEngine;

namespace Drop
{
    // 敵に付けると、倒したときに落とす経験値の量を変えられる。付いていなければ ItemDropper の既定値
    public class ExperienceReward : MonoBehaviour
    {
        [SerializeField, Min(0f)] private float amount = 1f;

        public float Amount => amount;
    }
}
