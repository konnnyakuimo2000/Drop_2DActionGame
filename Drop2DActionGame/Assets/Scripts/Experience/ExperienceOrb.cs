using System;
using System.Collections.Generic;
using UnityEngine;

namespace Drop
{
    // 触れると経験値が入って消える。Item レイヤーに置くと磁石で引き寄せられる
    // 経験値の量で色と大きさが変わる。プレイヤーの吸い寄せ範囲(Stats.PickupRange)に入ると、プレイヤーへ飛んでいく
    // 出てから scatterTime 秒は吸い寄せも拾うこともできず、飛び散る様子が見える
    // 玉が maxOrbs を超えたら、古い玉から1つの大きな玉にまとめる
    public class ExperienceOrb : MonoBehaviour
    {
        [Serializable]
        private struct Tier
        {
            // この量以上なら、この見た目
            public float minAmount;
            public Color color;
            public float scale;
        }

        [SerializeField, Min(0f)] private float amount = 1f;
        [SerializeField] private SpriteRenderer visual;
        [SerializeField] private Tier[] tiers =
        {
            new Tier { minAmount = 0f, color = new Color(0.35f, 0.8f, 1f), scale = 1f },
            new Tier { minAmount = 0.5f, color = new Color(0.4f, 1f, 0.45f), scale = 1.2f },
            new Tier { minAmount = 1.5f, color = new Color(1f, 0.4f, 0.4f), scale = 1.4f },
            new Tier { minAmount = 5f, color = new Color(1f, 0.85f, 0.25f), scale = 1.7f },
        };
        [SerializeField] private float pullSpeed = 4f;
        [SerializeField] private float pullAcceleration = 25f;
        [SerializeField, Min(0f)] private float scatterTime = 0.6f;
        [SerializeField, Min(1)] private int maxOrbs = 150;

        // シーン内の玉。古い順。ドメインリロードが無効なので、Play のたびに空にする
        private static readonly List<ExperienceOrb> active = new List<ExperienceOrb>();
        private static ExperienceOrb bank;

        private Rigidbody2D body;
        private Collider2D[] solidColliders;
        private bool pulled;
        private float speed;
        private float spawnTime;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            active.Clear();
            bank = null;
        }

        // 落とすときに ItemDropper が敵ごとの量を入れる
        public float Amount
        {
            get => amount;
            set
            {
                amount = Mathf.Max(0f, value);
                Refresh();
            }
        }

        private void Awake()
        {
            body = GetComponent<Rigidbody2D>();
            if (visual == null) visual = GetComponentInChildren<SpriteRenderer>();
            var list = new List<Collider2D>();
            foreach (var c in GetComponents<Collider2D>())
                if (!c.isTrigger) list.Add(c);
            solidColliders = list.ToArray();
            spawnTime = Time.time;
            Refresh();
        }

        private void OnEnable()
        {
            active.Add(this);
            MergeOverflow();
        }

        private void OnDisable()
        {
            active.Remove(this);
            if (bank == this) bank = null;
        }

        private void FixedUpdate()
        {
            var player = PlayerController.Current;
            if (player == null || player.Stats.IsDead || Time.time < spawnTime + scatterTime) return;
            Vector2 target = player.transform.position;
            Vector2 pos = transform.position;

            if (!pulled)
            {
                if ((target - pos).sqrMagnitude > player.Stats.PickupRange * player.Stats.PickupRange) return;
                StartPull();
            }
            // 一度寄り始めたら、だんだん速くなりながら追いかける
            speed += pullAcceleration * Time.fixedDeltaTime;
            var next = Vector2.MoveTowards(pos, target, speed * Time.fixedDeltaTime);
            if (body != null) body.MovePosition(next);
            else transform.position = next;
        }

        private void StartPull()
        {
            pulled = true;
            speed = pullSpeed;
            // 地形に引っかからないように、地面との当たり判定と重力を切る
            foreach (var c in solidColliders) c.enabled = false;
            if (body != null)
            {
                body.gravityScale = 0f;
                body.linearVelocity = Vector2.zero;
                body.bodyType = RigidbodyType2D.Kinematic;
            }
        }

        // 飛び散っている間に重なっていても、あとで拾えるように Stay で調べる
        private void OnTriggerStay2D(Collider2D other)
        {
            if (amount <= 0f || Time.time < spawnTime + scatterTime || !PlayerController.TryGetFromCollider(other, out var player)) return;
            PlayerExperience.Of(player).Add(amount);
            // 同じフレームに2回呼ばれても二重に入れない
            amount = 0f;
            Destroy(gameObject);
        }

        private void Refresh()
        {
            if (visual == null) return;
            var tier = tiers.Length > 0 ? tiers[0] : new Tier { color = Color.white, scale = 1f };
            foreach (var t in tiers)
                if (amount >= t.minAmount) tier = t;
            visual.color = tier.color;
            visual.transform.localScale = Vector3.one * tier.scale;
        }

        // 多すぎたら、いちばん古い玉を「まとめ玉」に足していく。まとめ玉がなければ、いちばん古い玉をまとめ玉にする
        private void MergeOverflow()
        {
            while (active.Count > maxOrbs)
            {
                var oldest = active.Find(o => o != bank && o != null && o.amount > 0f && !o.pulled);
                if (oldest == null) return;
                if (bank == null)
                {
                    bank = oldest;
                    active.Remove(oldest);
                    // まとめ玉は数えない(消えるまで残る)
                    continue;
                }
                bank.Amount += oldest.amount;
                oldest.amount = 0f;
                Destroy(oldest.gameObject);
                active.Remove(oldest);
            }
        }
    }
}
