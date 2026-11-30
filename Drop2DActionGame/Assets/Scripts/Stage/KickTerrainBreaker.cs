using UnityEngine;

namespace Drop
{
    // 落下蹴りで地形にぶつかると、ぶつかった所の岩を壊す。穴の大きさは蹴りの速さで決まる(難易度の設定の terrain)
    // プレイヤーの落下蹴りの当たり判定(Hitbox)が有効な間を「蹴っている」とみなす。PlayerController は変えない
    // StageGenerator がプレイヤーに付ける
    [RequireComponent(typeof(Rigidbody2D))]
    public class KickTerrainBreaker : MonoBehaviour
    {
        // 蹴りが終わってからも、この秒数のうちにぶつかれば壊す(着地と蹴りの終わりが同じ瞬間になるため)
        [SerializeField] private float grace = 0.12f;
        // 続けて壊すまでの間(秒)
        [SerializeField] private float cooldown = 0.15f;

        private Rigidbody2D rb;
        private Hitbox kick;
        private StageGenerator stage;
        private float lastKickTime = -99f;
        private float lastBreakTime = -99f;
        private Vector2 kickVelocity;

        private void Awake()
        {
            rb = GetComponent<Rigidbody2D>();
            kick = GetComponentInChildren<Hitbox>(true);
        }

        private void Start() => stage = FindAnyObjectByType<StageGenerator>();

        private void FixedUpdate()
        {
            if (kick == null || !kick.Active) return;
            lastKickTime = Time.time;
            kickVelocity = rb.linearVelocity;
        }

        private void OnCollisionEnter2D(Collision2D collision)
        {
            var terrain = DifficultyConfig.Current.terrain;
            if (stage == null || terrain == null || !terrain.kickBreaksTerrain) return;
            if (Time.time - lastKickTime > grace || Time.time - lastBreakTime < Mathf.Max(cooldown, terrain.kickCooldown)) return;
            if (stage.Tilemap == null || collision.collider.gameObject != stage.Tilemap.gameObject) return;
            float speed = kickVelocity.magnitude;
            if (speed < terrain.kickMinSpeed) return;

            var dir = kickVelocity / speed;
            var point = collision.contactCount > 0 ? collision.GetContact(0).point : (Vector2)transform.position;
            float radius = Mathf.Min(terrain.kickMaxRadius, terrain.kickRadius + (speed - terrain.kickMinSpeed) * terrain.kickRadiusPerSpeed);
            int broken = stage.DestroyTerrain(point + dir * terrain.kickDepth, radius);
            if (broken <= 0) return;

            lastBreakTime = Time.time;
            var palette = CaveTileSet.DefaultPalette(stage.BiomeAt(point.x));
            Fx.Burst(point, palette.light, 10 + broken * 2, 6f, 0.14f, 0.7f, 0.8f);
            Fx.Burst(point, palette.crustLight, 6 + broken, 4f, 0.1f, 0.5f, 1f);
            CameraShake.Shake(Mathf.Min(0.45f, 0.15f + broken * 0.015f));
            GameAudio.Play(Sfx.BossSlam, 0.4f, 1.5f, 0.12f);
        }
    }
}
