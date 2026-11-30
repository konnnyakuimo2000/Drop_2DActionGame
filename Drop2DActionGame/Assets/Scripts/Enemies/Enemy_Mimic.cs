using System.Collections.Generic;
using UnityEngine;

namespace Drop
{
    // プレイヤーの動き(横移動・ジャンプ)を delay 秒遅れでそのまま再現する。mirror で左右反転
    [RequireComponent(typeof(Rigidbody2D), typeof(Stats), typeof(Collider2D))]
    public class Enemy_Mimic : MonoBehaviour
    {
        [SerializeField] private float delay = 1.5f;
        [SerializeField] private bool mirror;

        private Rigidbody2D rb;
        private Stats stats;
        private Collider2D col;
        private Rigidbody2D playerRb;
        private readonly RaycastHit2D[] hits = new RaycastHit2D[1];
        private readonly Queue<(float time, Vector2 velocity)> record = new Queue<(float, Vector2)>();
        private Vector2 current;

        private void Awake()
        {
            rb = GetComponent<Rigidbody2D>();
            stats = GetComponent<Stats>();
            col = GetComponent<Collider2D>();
            stats.OnDied += () => Destroy(gameObject);
        }

        private bool Grounded => col.Cast(Vector2.down, new ContactFilter2D(), hits, 0.05f) > 0;

        private void FixedUpdate()
        {
            var player = PlayerController.Current;
            if (player == null) return;
            if (playerRb == null) playerRb = player.GetComponent<Rigidbody2D>();

            record.Enqueue((Time.time, playerRb.linearVelocity));
            while (record.Count > 0 && record.Peek().time <= Time.time - delay) current = record.Dequeue().velocity;
            if (stats.IsStunned) return;

            rb.linearVelocity = new Vector2(current.x * (mirror ? -1f : 1f), rb.linearVelocity.y);
            if (current.y > 0.5f && Grounded) rb.linearVelocity = new Vector2(rb.linearVelocity.x, stats.JumpPower);
        }
    }
}
