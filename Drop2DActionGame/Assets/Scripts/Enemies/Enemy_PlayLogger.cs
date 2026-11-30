using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Drop
{
    // プレイ記録: 本物のプレイヤーの状態と操作を、毎物理フレーム CSV に書き出す(敵がプレイヤーの癖を学習するための元データ)
    // 保存先: プロジェクトの ML/Logs/play_日時.csv。1 行目に地形のシード値(同じ地形を再現できる)
    // 列: プレイヤーの位置・速度・接地・蹴り中・体力 / 操作(移動・ジャンプを押している・押した瞬間) / 一番近い敵との相対位置と速度 /
    //     周りの地形(左右 ±2〜8 の地面の高さ、左右の壁と天井までの距離) / 与えたダメージ回数・受けたダメージ回数
    public class Enemy_PlayLogger : MonoBehaviour
    {
        private static readonly float[] GroundOffsets = { -8f, -6f, -4f, -2f, 2f, 4f, 6f, 8f };

        private StreamWriter writer;
        private Func<IEnumerable<GameObject>> enemies;
        private PlayerController player;
        private Rigidbody2D rb;
        private Collider2D col;
        private Stats stats;
        private InputAction move, jump;
        private bool jumpPressed;
        private int hitsDealt, hitsTaken;
        private float flushTimer;
        private LayerMask groundMask;
        private readonly RaycastHit2D[] hits = new RaycastHit2D[1];
        private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

        // seed: 地形のシード値 / enemyList: いま出ている敵
        public void Begin(int seed, Func<IEnumerable<GameObject>> enemyList)
        {
            enemies = enemyList;
            player = PlayerController.Current;
            rb = player.GetComponent<Rigidbody2D>();
            col = player.GetComponent<Collider2D>();
            stats = player.Stats;
            move = InputSystem.actions.FindAction("Player/Move");
            jump = InputSystem.actions.FindAction("Player/Jump");
            groundMask = LayerMask.GetMask("Ground");

            foreach (var h in player.GetComponentsInChildren<Hitbox>(true)) h.OnHit += _ => hitsDealt++;
            float prevHP = stats.HP;
            stats.OnHPChanged += (hp, _) =>
            {
                if (hp < prevHP) hitsTaken++;
                prevHP = hp;
            };

            string dir = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "ML", "Logs"));
            Directory.CreateDirectory(dir);
            string path = Path.Combine(dir, $"play_{DateTime.Now:yyyyMMdd_HHmmss}.csv");
            writer = new StreamWriter(path);
            writer.WriteLine($"# seed={seed} fixedDeltaTime={Time.fixedDeltaTime.ToString(Inv)}");
            var cols = new List<string>
            {
                "t", "px", "py", "vx", "vy", "grounded", "diving", "hp", "move", "jumpHeld", "jumpPressed",
                "enemy", "ex", "ey", "evx", "evy", "enemiesNear"
            };
            foreach (float o in GroundOffsets) cols.Add("g" + o.ToString("0", Inv));
            cols.AddRange(new[] { "wallL", "wallR", "ceil", "hitsDealt", "hitsTaken" });
            writer.WriteLine(string.Join(",", cols));
            Debug.Log("プレイ記録を開始: " + path);
        }

        private void Update()
        {
            // 押した瞬間は物理フレームの間に起きるので、取りこぼさないよう記録しておく
            if (jump != null && jump.WasPressedThisFrame()) jumpPressed = true;
        }

        private bool Grounded => col.Cast(Vector2.down, new ContactFilter2D(), hits, 0.05f) > 0;

        private float Wall(float dir)
        {
            var hit = Physics2D.Raycast(col.bounds.center, new Vector2(dir, 0f), 8f, groundMask);
            return hit.collider != null ? hit.distance : 8f;
        }

        // 頭上の天井までの距離(洞窟の高さ)
        private float Ceiling()
        {
            var hit = Physics2D.Raycast(col.bounds.center, Vector2.up, 12f, groundMask);
            return hit.collider != null ? hit.distance : 12f;
        }

        private void FixedUpdate()
        {
            if (writer == null || player == null || stats.IsDead) return;
            Vector2 p = rb.position, v = rb.linearVelocity;
            float feet = col.bounds.min.y;
            bool diving = stats.KeepInvincible && !Grounded;

            // 一番近い敵
            string enemyName = "none";
            Vector2 e = Vector2.zero, ev = Vector2.zero;
            float best = float.MaxValue;
            int near = 0;
            foreach (var go in enemies())
            {
                if (go == null) continue;
                float d = Vector2.Distance(go.transform.position, p);
                if (d < 10f) near++;
                if (d >= best) continue;
                best = d;
                enemyName = go.name.Replace("(Clone)", "");
                e = (Vector2)go.transform.position - p;
                var erb = go.GetComponent<Rigidbody2D>();
                ev = erb != null ? erb.linearVelocity : Vector2.zero;
            }

            var sb = new System.Text.StringBuilder(256);
            void Add(float f) { sb.Append(f.ToString("0.###", Inv)); sb.Append(','); }
            Add(Time.time); Add(p.x); Add(p.y); Add(v.x); Add(v.y);
            Add(Grounded ? 1 : 0); Add(diving ? 1 : 0); Add(stats.HP);
            Add(move.ReadValue<Vector2>().x); Add(jump.IsPressed() ? 1 : 0); Add(jumpPressed ? 1 : 0);
            sb.Append(enemyName).Append(',');
            Add(e.x); Add(e.y); Add(ev.x); Add(ev.y); Add(near);
            foreach (float o in GroundOffsets)
                Add(Enemy_Hazard.FindGround(new Vector2(p.x + o, p.y + 0.5f), out float y) ? y - feet : -99f);
            Add(Wall(-1f)); Add(Wall(1f)); Add(Ceiling());
            Add(hitsDealt); sb.Append(hitsTaken);
            writer.WriteLine(sb.ToString());

            jumpPressed = false;
            hitsDealt = 0;
            hitsTaken = 0;

            flushTimer += Time.fixedDeltaTime;
            if (flushTimer > 5f) { flushTimer = 0f; writer.Flush(); }
        }

        private void OnDestroy() => writer?.Dispose();
    }
}
