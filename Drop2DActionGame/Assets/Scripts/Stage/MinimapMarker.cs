using System.Collections.Generic;
using UnityEngine;

namespace Drop
{
    // 付けたものを、ミニマップに目立つ印で出す(ボスなど)。付いていない敵は小さな赤い点になる
    public class MinimapMarker : MonoBehaviour
    {
        [SerializeField] private Color color = new Color(1f, 0.3f, 0.9f, 1f);
        [SerializeField] private Vector2 size = new Vector2(10f, 10f);

        // シーン内の印。ドメインリロードが無効なので、Play のたびに空にする
        private static readonly List<MinimapMarker> all = new List<MinimapMarker>();

        public static IReadOnlyList<MinimapMarker> All => all;

        public Color Color
        {
            get => color;
            set => color = value;
        }

        public Vector2 Size
        {
            get => size;
            set => size = value;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() => all.Clear();

        private void OnEnable() => all.Add(this);

        private void OnDisable() => all.Remove(this);
    }
}
