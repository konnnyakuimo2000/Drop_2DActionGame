using UnityEngine;

namespace Drop
{
    // 瞬間移動型: 消えて、予告の印を出したあと、プレイヤーの頭上に現れて落ちてくる。着地すると左右に衝撃波を飛ばす
    // 印の位置は移動先を少し先読みしている。印を見て横に動けば避けられる
    [RequireComponent(typeof(Rigidbody2D), typeof(Stats), typeof(Collider2D))]
    public class Enemy_Teleporter : MonoBehaviour
    {
        // 見える距離(壁にさえぎられると見えない。見失っても少しのあいだは覚えている)
        [SerializeField] private float sightRange = 16f;
        private float lostTimer;
        [SerializeField] private float visibleTime = 2.5f;
        [SerializeField] private float vanishTime = 0.9f;
        [SerializeField] private float dropHeight = 5f;

        private Rigidbody2D rb;
        private Stats stats;
        private Collider2D col;
        private SpriteRenderer sr;
        private Color baseColor;
        private readonly RaycastHit2D[] hits = new RaycastHit2D[1];
        private float timer, fallTimer;
        private bool vanished, falling;
        private Vector2 target;

        private void Awake()
        {
            rb = GetComponent<Rigidbody2D>();
            stats = GetComponent<Stats>();
            col = GetComponent<Collider2D>();
            sr = GetComponentInChildren<SpriteRenderer>();
            baseColor = sr.color;
            stats.OnDied += () => Destroy(gameObject);
            timer = visibleTime;
        }

        private bool Grounded => col.Cast(Vector2.down, new ContactFilter2D(), hits, 0.05f) > 0;

        private void FixedUpdate()
        {
            var player = PlayerController.Current;
            if (player == null || stats.IsStunned) return;
            if (!vanished && !falling && !Enemy_Hazard.Sees(transform.position, player.transform.position, sightRange, false, 1.5f, ref lostTimer))
            {
                rb.linearVelocity = new Vector2(0f, rb.linearVelocity.y);
                return;
            }

            if (vanished)
            {
                timer -= Time.fixedDeltaTime;
                if (timer > 0f) return;
                // 現れて落ちる
                vanished = false;
                falling = true;
                fallTimer = 0f;
                rb.simulated = true;
                sr.color = baseColor;
                transform.position = new Vector3(target.x, target.y + dropHeight, 0f);
                rb.linearVelocity = new Vector2(0f, -8f);
                return;
            }

            if (falling)
            {
                fallTimer += Time.fixedDeltaTime;
                if (Grounded && fallTimer > 0.2f)
                {
                    falling = false;
                    timer = visibleTime;
                    foreach (float s in new[] { -1f, 1f })
                        Enemy_Hazard.Spawn(transform.position + Vector3.right * s * 0.8f, new Vector2(0.6f, 0.6f), new Color(1f, 0.3f, 0.8f),
                            stats.Attack, new Vector2(s * 8f, 0f), 1.0f);
                }
                return;
            }

            // 通常時: ゆっくり近づく。時間が来たら消える
            timer -= Time.fixedDeltaTime;
            float dx = player.transform.position.x - transform.position.x;
            rb.linearVelocity = new Vector2(Mathf.Sign(dx) * stats.MoveSpeed, rb.linearVelocity.y);
            if (timer > 0f) return;

            vanished = true;
            timer = vanishTime;
            rb.simulated = false;
            sr.color = new Color(baseColor.r, baseColor.g, baseColor.b, 0.1f);
            var prb = player.GetComponent<Rigidbody2D>();
            Vector2 p = (Vector2)player.transform.position + prb.linearVelocity * vanishTime * 0.6f;
            float gy = Enemy_Hazard.FindGround(p + Vector2.up * 2f, out float y) ? y + col.bounds.extents.y : p.y;
            target = new Vector2(p.x, gy);
            // 着地点の予告(薄い柱)
            Enemy_Hazard.Spawn(new Vector2(target.x, gy + dropHeight / 2f), new Vector2(1f, dropHeight), new Color(1f, 0.3f, 0.8f),
                stats.Attack, Vector2.zero, 0.2f, vanishTime);
        }
    }
}
