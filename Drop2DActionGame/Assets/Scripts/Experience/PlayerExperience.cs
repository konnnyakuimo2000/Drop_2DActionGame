using System;
using UnityEngine;

namespace Drop
{
    // プレイヤーの経験値とレベル。必要な経験値は baseRequired + requiredPerLevel × (レベル - 1)
    // プレハブに付いていなければ、Of で取得したときに自動で付ける
    [DisallowMultipleComponent]
    public class PlayerExperience : MonoBehaviour
    {
        [SerializeField, Min(1f)] private float baseRequired = 5f;
        [SerializeField, Min(0f)] private float requiredPerLevel = 3f;

        public int Level { get; private set; } = 1;
        public float Exp { get; private set; }
        public float Required => baseRequired + requiredPerLevel * (Level - 1);

        // (今のレベルでたまった経験値, 次のレベルまでに必要な経験値)
        public event Action<float, float> OnExpChanged;
        // 上がったあとのレベル。一度に複数上がったときは1レベルごとに呼ぶ
        public event Action<int> OnLevelUp;

        public static PlayerExperience Of(PlayerController player) =>
            player.TryGetComponent(out PlayerExperience e) ? e : player.gameObject.AddComponent<PlayerExperience>();

        public void Add(float amount)
        {
            if (amount <= 0f) return;
            Exp += amount;
            while (Exp >= Required)
            {
                Exp -= Required;
                Level++;
                OnLevelUp?.Invoke(Level);
            }
            OnExpChanged?.Invoke(Exp, Required);
        }
    }
}
