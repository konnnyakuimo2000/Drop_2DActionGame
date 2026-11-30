using UnityEngine;

namespace Drop
{
    // 敵の弾・とげ用の使い捨て攻撃判定。Spawn で生成する(画像不要、白い四角を着色)
    // telegraph 秒の間は半透明で予告だけ、その後 lifetime 秒だけ当たり判定が有効になる
    public class Enemy_Hazard : MonoBehaviour
    {
        private static Sprite square;

        // 弾・とげの材質。空なら既定のまま(暗いステージでは、光の影響を受けない材質に差し替えて見やすくする)
        public static Material Material { get; set; }

        // ドメインのリロードが無効なので、Play のたびに既定に戻す(差し替えたシーンの設定を、ほかのシーンに持ち越さない)
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetMaterial() => Material = null;

        private float damage, lifetime, telegraph, age;
        private Vector2 velocity;
        private bool breakOnWall;
        private Color color;
        private SpriteRenderer sr;
        private Collider2D col;

        public static Enemy_Hazard Spawn(Vector2 position, Vector2 size, Color color, float damage, Vector2 velocity,
            float lifetime, float telegraph = 0f, bool breakOnWall = false, Enemy_Fx.Shape shape = Enemy_Fx.Shape.Box)
        {
            if (square == null)
            {
                var tex = new Texture2D(1, 1);
                tex.SetPixel(0, 0, Color.white);
                tex.Apply();
                square = Sprite.Create(tex, new Rect(0, 0, 1, 1), new Vector2(0.5f, 0.5f), 1f);
            }

            var go = new GameObject("Hazard");
            go.transform.position = position;
            go.transform.localScale = size;
            var h = go.AddComponent<Enemy_Hazard>();
            h.sr = go.AddComponent<SpriteRenderer>();
            // 見た目の形(弾は円、とげは三角、氷はひし形など)。当たり判定は四角のまま
            h.sr.sprite = shape == Enemy_Fx.Shape.Box ? square : Enemy_Fx.Get(shape);
            if (Material != null) h.sr.sharedMaterial = Material;
            h.sr.sortingOrder = 5;
            h.col = go.AddComponent<BoxCollider2D>();
            h.col.isTrigger = true;
            go.AddComponent<Rigidbody2D>().bodyType = RigidbodyType2D.Kinematic;
            h.damage = damage;
            h.velocity = velocity;
            h.lifetime = lifetime;
            h.telegraph = telegraph;
            h.breakOnWall = breakOnWall;
            h.color = color;
            h.Refresh();
            return h;
        }

        // 足元の地面の Y を探す(Stats を持つものと trigger は無視)
        public static bool FindGround(Vector2 from, out float y)
        {
            foreach (var hit in Physics2D.RaycastAll(from, Vector2.down, 30f))
            {
                if (hit.collider.isTrigger || hit.collider.GetComponentInParent<Stats>() != null) continue;
                y = hit.point.y;
                return true;
            }
            y = 0f;
            return false;
        }

        // 見えているか: range 以内で、間に地形がない(needLine のとき)。見失っても memory 秒のあいだは見えているとする(lost は呼び出し側が持つ)
        public static bool Sees(Vector2 from, Vector2 to, float range, bool needLine, float memory, ref float lost)
        {
            bool visible = Vector2.Distance(from, to) < range;
            if (visible && needLine)
                foreach (var hit in Physics2D.LinecastAll(from, to))
                    if (!hit.collider.isTrigger && hit.collider.GetComponentInParent<Stats>() == null) { visible = false; break; }
            lost = visible ? memory : lost - Time.fixedDeltaTime;
            return lost > 0f;
        }

        // プレイヤーが落下蹴り中で、このまま敵に当たるか。当たるなら避ける向き(-1 / 1)を返す
        // 蹴りは斜め下へ一直線。着地点の近くで、蹴りの進路上に敵がいれば危険
        public static bool DiveThreat(Vector2 enemy, Vector2 player, Vector2 playerVelocity, out float escapeDir)
        {
            escapeDir = 0f;
            if (playerVelocity.y > -5f || Mathf.Abs(playerVelocity.x) < 8f) return false;
            float dy = Mathf.Max(0f, player.y - enemy.y);
            float land = player.x + playerVelocity.x * dy / -playerVelocity.y;
            bool ahead = (enemy.x - player.x) * Mathf.Sign(playerVelocity.x) > -1f;
            if (!ahead || Mathf.Abs(enemy.x - land) > 3f) return false;
            escapeDir = enemy.x >= land ? 1f : -1f;
            return true;
        }

        private void Refresh()
        {
            bool live = age >= telegraph;
            col.enabled = live;
            sr.color = live ? color : new Color(color.r, color.g, color.b, 0.3f);
        }

        private void Update()
        {
            bool wasLive = age >= telegraph;
            age += Time.deltaTime;
            if (age >= telegraph + lifetime) { Destroy(gameObject); return; }
            if (!wasLive && age >= telegraph) Refresh();
            if (age >= telegraph) transform.position += (Vector3)(velocity * Time.deltaTime);
        }

        private void OnTriggerStay2D(Collider2D other)
        {
            if (other.isTrigger) return;
            if (PlayerController.TryGetFromCollider(other, out var player))
            {
                float dir = Mathf.Sign(player.transform.position.x - transform.position.x);
                player.Stats.TakeDamage(damage, new Vector2(dir * 6f, 8f), Team.Enemy);
                if (breakOnWall) Destroy(gameObject);
            }
            else if (breakOnWall && other.GetComponentInParent<Stats>() == null) Destroy(gameObject);
        }
    }
}
