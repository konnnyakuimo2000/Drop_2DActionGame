using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Drop
{
    // プレイヤーに付けると、Shift(Player/Sprint)で足元の前にジャンプ台(JumpPad)を置ける
    // 置ける数と、置いてから消えるまでの時間、連続で置けない時間は、Inspector で調整する
    // 数が上限なら、いちばん古いものを消して置く
    [RequireComponent(typeof(Collider2D))]
    public class JumpPadLauncher : MonoBehaviour
    {
        [SerializeField] private GameObject padPrefab;
        [SerializeField, Min(0f)] private float cooldown = 2.5f;
        [SerializeField, Min(1)] private int maxPads = 3;
        // 置いてから消えるまでの秒数。0 以下なら消えない
        [SerializeField] private float padLifetime = 20f;
        // 向いている方向へ、体の中心から何マス先に置くか
        [SerializeField, Min(0f)] private float placeDistance = 1.6f;

        private readonly List<GameObject> pads = new List<GameObject>();
        private InputAction place;
        private Collider2D col;
        private Stats stats;
        private float timer;

        // 次に置けるまでの割合(0 = 置ける、1 = 置いた直後)
        public float CooldownRatio => cooldown > 0f ? Mathf.Clamp01(timer / cooldown) : 0f;
        public int ActivePads
        {
            get
            {
                pads.RemoveAll(p => p == null);
                return pads.Count;
            }
        }

        private void Awake()
        {
            col = GetComponent<Collider2D>();
            stats = GetComponent<Stats>();
            place = InputSystem.actions.FindAction("Player/Sprint");
        }

        private void Update()
        {
            timer -= Time.deltaTime;
            if (place == null || padPrefab == null || timer > 0f) return;
            if (stats != null && (stats.IsDead || stats.IsStunned)) return;
            if (place.WasPressedThisFrame()) Place();
        }

        private void Place()
        {
            var b = col.bounds;
            // 向きは、体の向き(左右反転)から決める
            float dir = Mathf.Sign(transform.localScale.x);
            int ground = LayerMask.GetMask("Ground");
            // 前に置けなければ、足元に置く
            if (!Floor(b.center.x + dir * placeDistance, b, ground, out float x, out float y) && !Floor(b.center.x, b, ground, out x, out y)) return;

            float height = padPrefab.transform.localScale.y;
            var pad = Instantiate(padPrefab, new Vector3(x, y + height * 0.5f, 0f), Quaternion.identity);
            pads.RemoveAll(p => p == null);
            pads.Add(pad);
            while (pads.Count > maxPads)
            {
                Destroy(pads[0]);
                pads.RemoveAt(0);
            }
            if (padLifetime > 0f) Destroy(pad, padLifetime);
            timer = cooldown;
        }

        // x の位置の地面(足元の少し上から下へ探す)
        private static bool Floor(float x, Bounds b, int ground, out float px, out float py)
        {
            px = x;
            py = 0f;
            var hit = Physics2D.Raycast(new Vector2(x, b.min.y + 0.6f), Vector2.down, 3f, ground);
            // 地面の中から始まった(壁の中)ときは、置けない
            if (hit.collider == null || hit.distance <= 0.001f) return false;
            py = hit.point.y;
            return true;
        }
    }
}
