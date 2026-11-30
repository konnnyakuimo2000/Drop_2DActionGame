using System.Collections.Generic;
using UnityEngine;

namespace Drop
{
    // 経路をたどってプレイヤーを追う部品: 地形(StageGenerator のマス)の上で、歩く・段差を跳び上がる・隙間を跳び越える・穴へ降りる経路を探し、
    // 敵に付けるだけで、その経路に沿って動かす。敵本来の動きのあとに動き、追っている間だけ左右の速度とジャンプを上書きする
    // プレイヤーが sightRange 以内で、stopDistance より遠いときだけ働く(近いとき・見失ったときは敵本来の動きのまま)
    // ステージ生成器がないシーンでは何もしない
    [DefaultExecutionOrder(110)]
    [RequireComponent(typeof(Rigidbody2D), typeof(Stats), typeof(Collider2D))]
    public class Enemy_PathChase : MonoBehaviour
    {
        [SerializeField] private float sightRange = 22f;
        // これより近いときは、敵本来の動き(距離を取る敵などのため)
        [SerializeField] private float stopDistance = 0.5f;
        [SerializeField] private float repathInterval = 0.4f;
        // 跳び上がれる高さ(マス)と、跳び越える隙間の幅(マス)
        [SerializeField] private int maxJumpHeight = 3;
        [SerializeField] private int maxGap = 3;

        private enum Kind { Walk, Jump, Fall }

        private struct Step
        {
            public int X, Y;
            public Kind Kind;
            public int Height, Width; // Jump: 高さの差と、横に進むマス数
        }

        // true のあいだは経路を追わない(溜め・突進中など、敵本来の動きを優先したいとき)
        public bool Paused { get; set; }

        private static StageGenerator stage;

        private Rigidbody2D rb;
        private Stats stats;
        private Collider2D col;
        private readonly RaycastHit2D[] hits = new RaycastHit2D[2];
        private readonly List<Step> path = new List<Step>();
        private int index;
        private float repathTimer, stuckTimer, jumpCooldown;
        private Vector2 stuckFrom;

        private void Awake()
        {
            rb = GetComponent<Rigidbody2D>();
            stats = GetComponent<Stats>();
            col = GetComponent<Collider2D>();
        }

        private bool Grounded()
        {
            int n = col.Cast(Vector2.down, new ContactFilter2D(), hits, 0.05f);
            for (int i = 0; i < n; i++) if (!hits[i].collider.isTrigger && hits[i].collider.GetComponentInParent<Stats>() == null) return true;
            return false;
        }

        // ---------- マスの判定 ----------

        private static bool Solid(int x, int y) => stage.IsSolid(x, y);
        private static bool Free(int x, int y) => !stage.IsSolid(x, y);
        // 立てる場所: 自分のマスが空いていて、足元が地面
        private static bool Standable(int x, int y) => Free(x, y) && Solid(x, y - 1);

        // 下へ最大 limit マス探して、立てるマスを返す
        private static bool FindStand(int x, int y, int limit, out int standY)
        {
            for (int k = 0; k <= limit; k++)
            {
                if (Solid(x, y - k)) break;
                if (Standable(x, y - k)) { standY = y - k; return true; }
            }
            standY = y;
            return false;
        }

        // ---------- 経路探索(A*) ----------

        private readonly Dictionary<long, float> cost = new Dictionary<long, float>();
        private readonly Dictionary<long, long> prev = new Dictionary<long, long>();
        private readonly Dictionary<long, Step> via = new Dictionary<long, Step>();
        private readonly List<(float f, long key)> open = new List<(float, long)>();

        private static long Key(int x, int y) => ((long)(x + 100000) << 20) | (long)(y + 100000);
        private static int KeyX(long k) => (int)(k >> 20) - 100000;
        private static int KeyY(long k) => (int)(k & 0xFFFFF) - 100000;

        private IEnumerable<(Step step, float price)> Neighbors(int x, int y)
        {
            for (int dir = -1; dir <= 1; dir += 2)
            {
                int nx = x + dir;
                if (Standable(nx, y)) yield return (new Step { X = nx, Y = y, Kind = Kind.Walk }, 1f);

                // 隣の足元が空いていれば、降りる
                if (Free(nx, y) && !Solid(nx, y - 1) && FindStand(nx, y - 1, 10, out int fy))
                    yield return (new Step { X = nx, Y = fy, Kind = Kind.Fall }, 2f + (y - fy));

                // 跳び上がる・跳び越える: 横に d マス、高さ h マス上(h は 0 以上)
                for (int d = 1; d <= maxGap + 1; d++)
                {
                    for (int h = (d == 1 ? 1 : 0); h <= maxJumpHeight; h++)
                    {
                        int tx = x + dir * d, ty = y + h;
                        if (!Standable(tx, ty)) continue;
                        // 飛んでいく間、頭の高さの通り道が空いている
                        int top = y + Mathf.Max(h, 1);
                        bool clear = true;
                        for (int i = 0; i <= d && clear; i++)
                            for (int yy = y + 1; yy <= top; yy++)
                                if (Solid(x + dir * i, yy) && !(i == d && yy <= ty)) { clear = false; break; }
                        if (!clear) continue;
                        yield return (new Step { X = tx, Y = ty, Kind = Kind.Jump, Height = h, Width = d }, 3f + d + h * 1.5f);
                    }
                }
            }
        }

        private bool Search(int sx, int sy, int gx, int gy)
        {
            path.Clear();
            cost.Clear(); prev.Clear(); via.Clear(); open.Clear();
            long start = Key(sx, sy), goal = Key(gx, gy);
            cost[start] = 0f;
            open.Add((Mathf.Abs(gx - sx) + Mathf.Abs(gy - sy), start));
            int expanded = 0;
            while (open.Count > 0 && expanded++ < 3000)
            {
                int best = 0;
                for (int i = 1; i < open.Count; i++) if (open[i].f < open[best].f) best = i;
                long cur = open[best].key;
                open.RemoveAt(best);
                if (cur == goal) { Rebuild(start, goal); return true; }
                int cx = KeyX(cur), cy = KeyY(cur);
                foreach (var (step, price) in Neighbors(cx, cy))
                {
                    long nk = Key(step.X, step.Y);
                    float nc = cost[cur] + price;
                    if (cost.TryGetValue(nk, out float old) && old <= nc) continue;
                    cost[nk] = nc;
                    prev[nk] = cur;
                    via[nk] = step;
                    open.Add((nc + Mathf.Abs(gx - step.X) + Mathf.Abs(gy - step.Y), nk));
                }
            }
            return false;
        }

        private void Rebuild(long start, long goal)
        {
            for (long k = goal; k != start; k = prev[k]) path.Add(via[k]);
            path.Reverse();
            index = 0;
        }

        // ---------- 追う ----------

        private void FixedUpdate()
        {
            var player = PlayerController.Current;
            if (player == null || stats.IsStunned || Paused) return;
            if (stage == null) stage = FindAnyObjectByType<StageGenerator>();
            if (stage == null || !stage.IsGenerated) return;

            Vector2 me = col.bounds.center, target = player.transform.position;
            float dx = target.x - me.x;
            if (Mathf.Abs(dx) > sightRange || Mathf.Abs(dx) < stopDistance) { path.Clear(); return; }

            bool grounded = Grounded();
            jumpCooldown -= Time.fixedDeltaTime;
            repathTimer -= Time.fixedDeltaTime;
            if (grounded && (repathTimer <= 0f || path.Count == 0 || index >= path.Count)) Repath(player);

            // 動けていなければ、経路を引き直して小さく跳ぶ
            stuckTimer += Time.fixedDeltaTime;
            if (stuckTimer > 1f)
            {
                if (Vector2.Distance(me, stuckFrom) < 0.3f && grounded) { path.Clear(); Hop(6f); }
                stuckFrom = me;
                stuckTimer = 0f;
            }

            if (path.Count == 0 || index >= path.Count)
            {
                // 経路がなければ、まっすぐ向かう
                rb.linearVelocity = new Vector2(Mathf.Sign(dx) * stats.MoveSpeed, rb.linearVelocity.y);
                return;
            }
            Follow(grounded);
        }

        private void Repath(PlayerController player)
        {
            repathTimer = repathInterval;
            var b = col.bounds;
            int sx = Mathf.FloorToInt(b.center.x), sy = Mathf.FloorToInt(b.min.y + 0.1f);
            if (!Standable(sx, sy) && !FindStand(sx, sy, 4, out sy)) return;

            var pb = player.GetComponent<Collider2D>().bounds;
            int gx = Mathf.FloorToInt(pb.center.x), gy = Mathf.FloorToInt(pb.min.y + 0.1f);
            if (!Standable(gx, gy) && !FindStand(gx, gy, 12, out gy)) return;

            if (!Search(sx, sy, gx, gy)) path.Clear();
        }

        private void Follow(bool grounded)
        {
            var b = col.bounds;
            // 着いた足場まで進んだら、次へ
            while (index < path.Count)
            {
                var s = path[index];
                bool near = Mathf.Abs(b.center.x - (s.X + 0.5f)) < 0.35f && Mathf.Abs(b.min.y - s.Y) < 0.6f;
                if (!near) break;
                index++;
            }
            if (index >= path.Count) return;

            var step = path[index];
            float tx = step.X + 0.5f;
            float dir = Mathf.Sign(tx - b.center.x);
            float vx = dir * stats.MoveSpeed, vy = rb.linearVelocity.y;

            if (step.Kind == Kind.Jump && grounded && jumpCooldown <= 0f)
            {
                // 跳び出す位置(いまの足場の端)まで来たら跳ぶ
                float g = Mathf.Abs(Physics2D.gravity.y) * rb.gravityScale;
                vy = Mathf.Min(Mathf.Sqrt(2f * g * (Mathf.Max(step.Height, 1) + 0.8f)), 18f);
                // 空中にいる時間で割って、着地点まで届く横の速さにする
                float air = (vy + Mathf.Sqrt(Mathf.Max(0f, vy * vy - 2f * g * step.Height))) / g;
                vx = dir * Mathf.Clamp(Mathf.Abs(tx - b.center.x) / Mathf.Max(air, 0.1f), stats.MoveSpeed, 12f);
                jumpCooldown = 0.5f;
            }
            else if (step.Kind == Kind.Jump && !grounded)
            {
                // 跳んでいる間は、着地点へ向かう速さを保つ
                vx = Mathf.Abs(rb.linearVelocity.x) > 0.1f ? rb.linearVelocity.x : vx;
            }
            rb.linearVelocity = new Vector2(vx, vy);
        }

        private void Hop(float speed)
        {
            if (jumpCooldown > 0f) return;
            rb.linearVelocity = new Vector2(rb.linearVelocity.x, speed);
            jumpCooldown = 0.5f;
        }
    }
}
