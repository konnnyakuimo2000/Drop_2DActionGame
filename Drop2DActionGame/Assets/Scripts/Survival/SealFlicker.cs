using UnityEngine;

namespace Drop
{
    // ボスの巣の封印を明滅させる
    public class SealFlicker : MonoBehaviour
    {
        private SpriteRenderer sr;
        private float baseAlpha;

        private void Awake()
        {
            sr = GetComponent<SpriteRenderer>();
            baseAlpha = sr != null ? sr.color.a : 1f;
        }

        private void Update()
        {
            if (sr == null) return;
            var c = sr.color;
            c.a = baseAlpha * (0.75f + 0.25f * Mathf.Sin(Time.time * 9f) * Mathf.Sin(Time.time * 3.1f));
            sr.color = c;
        }
    }
}
