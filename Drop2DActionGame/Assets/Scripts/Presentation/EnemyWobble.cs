using UnityEngine;

namespace Drop
{
    // 敵の見た目(子の Visual)を、呼吸するように伸び縮みさせる。上下に速く動くと縦に伸びる
    // ドット絵は右向きに描いてあるので、進む向き(止まっているときはプレイヤーの方)へ左右反転する
    public class EnemyWobble : MonoBehaviour
    {
        [SerializeField] private float speed = 6f;
        [SerializeField] private float amount = 0.06f;

        private Transform visual;
        private SpriteRenderer sr;
        private Vector3 baseScale;
        private Rigidbody2D rb;
        private float phase;
        private float facing = 1f;

        private void Awake()
        {
            visual = transform.Find("Visual");
            if (visual != null)
            {
                baseScale = visual.localScale;
                sr = visual.GetComponent<SpriteRenderer>();
            }
            rb = GetComponent<Rigidbody2D>();
            phase = Random.Range(0f, Mathf.PI * 2f);
        }

        private void LateUpdate()
        {
            if (visual == null) return;
            float breathe = Mathf.Sin(Time.time * speed + phase) * amount;
            float stretch = rb != null ? Mathf.Clamp(rb.linearVelocity.y * 0.012f, -0.12f, 0.12f) : 0f;
            float sy = 1f + breathe + Mathf.Abs(stretch);
            float sx = 1f - breathe - Mathf.Abs(stretch) * 0.6f;
            visual.localScale = new Vector3(baseScale.x * sx, baseScale.y * sy, baseScale.z);

            if (sr == null) return;
            float vx = rb != null ? rb.linearVelocity.x : 0f;
            if (Mathf.Abs(vx) > 0.3f) facing = Mathf.Sign(vx);
            else if (PlayerController.Current != null)
            {
                float dx = PlayerController.Current.transform.position.x - transform.position.x;
                if (Mathf.Abs(dx) > 0.2f) facing = Mathf.Sign(dx);
            }
            sr.flipX = facing < 0f;
        }
    }
}
