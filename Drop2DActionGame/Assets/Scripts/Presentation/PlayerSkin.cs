using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace Drop
{
    // プレイヤーの見た目を「灯り守」のドット絵に差し替え、動きに合わせてコマを切り替える
    // ヘルメットのランプの光、ジャンプ・キック・着地の効果音と土ぼこりもここで出す
    // Player.prefab は変えず、シーンに置いたこのコンポーネントが開始時にプレイヤーへ適用する
    public class PlayerSkin : MonoBehaviour
    {
        [SerializeField] private Sprite[] idle = new Sprite[0];
        [SerializeField] private Sprite[] run = new Sprite[0];
        [SerializeField] private Sprite jump;
        [SerializeField] private Sprite fall;
        [SerializeField] private Sprite kick;
        [SerializeField] private Sprite hurt;
        [SerializeField] private float runFps = 12f;
        [SerializeField] private float idleFps = 2.5f;
        // 足の位置を当たり判定の底に合わせる
        [SerializeField] private Vector3 visualOffset = new Vector3(0f, 0.04f, 0f);
        [Header("ランプ")]
        [SerializeField] private Color lampColor = new Color(1f, 0.88f, 0.62f);
        [SerializeField] private float lampIntensity = 1.7f;
        [SerializeField] private float lampRadius = 9.5f;
        [SerializeField] private Color auraColor = new Color(0.7f, 0.8f, 1f);
        [SerializeField] private float auraRadius = 3.5f;

        private PlayerController player;
        private SpriteRenderer body;
        private Rigidbody2D rb;
        private Stats stats;
        private Collider2D col;
        private Hitbox kickBox;
        private Light2D lamp;
        private int groundMask;
        private float animTime;
        private bool wasGrounded = true;
        private bool wasKicking;
        private float lastVy;

        private void Start()
        {
            player = PlayerController.Current != null ? PlayerController.Current : FindAnyObjectByType<PlayerController>();
            if (player == null)
            {
                enabled = false;
                return;
            }
            var visual = player.transform.Find("Visual");
            if (visual != null && visual.TryGetComponent(out body))
            {
                body.color = Color.white;
                body.transform.localScale = Vector3.one;
                body.transform.localPosition = visualOffset;
            }
            // 元の目は使わない
            var eye = player.transform.Find("Eye");
            if (eye != null) eye.gameObject.SetActive(false);

            rb = player.GetComponent<Rigidbody2D>();
            stats = player.Stats;
            col = player.GetComponent<Collider2D>();
            kickBox = player.GetComponentInChildren<Hitbox>(true);
            if (kickBox != null) kickBox.OnHit += HandleKickHit;
            groundMask = LayerMask.GetMask("Ground");

            // 腰に提げたランタンの位置から照らす
            lamp = Lighting.PointLight(player.transform, new Vector3(0.15f, -0.45f, 0f), lampColor, lampIntensity, lampRadius, 1.2f);
            // 足元がまったく見えなくならないよう、うすい光をまとう
            Lighting.PointLight(player.transform, Vector3.zero, auraColor, 0.6f, auraRadius, 0.5f);
        }

        private void OnDestroy()
        {
            if (kickBox != null) kickBox.OnHit -= HandleKickHit;
        }

        private void LateUpdate()
        {
            if (player == null || body == null) return;
            animTime += Time.deltaTime;
            bool grounded = IsGrounded();
            var v = rb != null ? rb.linearVelocity : Vector2.zero;
            bool kicking = kickBox != null && kickBox.Active;

            Sprite next;
            if (stats.IsDead) next = hurt;
            else if (kicking) next = kick;
            else if (stats.IsStunned) next = hurt;
            else if (!grounded) next = v.y > 0.5f ? jump : fall;
            else if (Mathf.Abs(v.x) > 0.6f) next = Frame(run, runFps);
            else next = Frame(idle, idleFps);
            if (next != null) body.sprite = next;
            // 被弾の点滅(Stats)が元の青色に戻すので、毎フレーム白に戻す
            body.color = Color.white;

            if (!stats.IsDead)
            {
                // 跳んだ・蹴った・着地した瞬間
                if (wasGrounded && !grounded && v.y > stats.JumpPower * 0.6f)
                {
                    GameAudio.Play(Sfx.Jump, 0.6f);
                    Dust(0.4f);
                }
                if (kicking && !wasKicking) GameAudio.Play(Sfx.Kick, 0.7f);
                if (!wasGrounded && grounded && lastVy < -8f) Dust(Mathf.InverseLerp(-8f, -20f, lastVy));
            }
            // ランプは倒れたら消える
            if (lamp != null) lamp.intensity = Mathf.MoveTowards(lamp.intensity, stats.IsDead ? 0.2f : lampIntensity, Time.deltaTime * 2f);

            wasGrounded = grounded;
            wasKicking = kicking;
            lastVy = v.y;
        }

        private void HandleKickHit(Stats target)
        {
            CameraShake.Shake(0.2f);
            Fx.Burst(target.transform.position, new Color(1f, 0.95f, 0.6f), 10, 7f, 0.1f, 0.35f);
        }

        private void Dust(float amount)
        {
            var b = col.bounds;
            Fx.Burst(new Vector3(b.center.x, b.min.y + 0.05f, 0f), new Color(0.7f, 0.65f, 0.6f), 4 + Mathf.RoundToInt(6 * amount), 2.5f, 0.1f, 0.4f, 0.2f);
        }

        private Sprite Frame(Sprite[] frames, float fps)
        {
            if (frames == null || frames.Length == 0) return null;
            return frames[Mathf.FloorToInt(animTime * fps) % frames.Length];
        }

        private bool IsGrounded()
        {
            if (col == null) return true;
            var b = col.bounds;
            return Physics2D.OverlapBox(new Vector2(b.center.x, b.min.y - 0.03f), new Vector2(b.size.x * 0.85f, 0.1f), 0f, groundMask) != null;
        }
    }
}
