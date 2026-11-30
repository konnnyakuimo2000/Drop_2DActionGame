using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using UnityEngine;

namespace Drop
{
    // バランス調整用の記録: 経験値・レベル・アイテムの配置/ドロップ/取得・敵を倒した数・被ダメージを、出来事ごとに CSV へ書く
    // 敵の動きを学習するための記録(Enemy_PlayLogger)とは別のファイル。保存先は ML/BalanceLogs/balance_日時.csv
    // 列: t(秒), event, name, a, b, detail。1 行目に地形のシード値
    //  event: item_placed(最初に置かれたアイテム) / item_drop(敵が落としたアイテム) / item_pick(取得) / exp(経験値の増加) /
    //         level_up(レベルと、そのときのステータス) / kill(倒した敵) / damage(被ダメージ) / snapshot(10 秒ごとの状態)
    public class Enemy_BalanceLogger : MonoBehaviour
    {
        private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

        private StreamWriter writer;
        private PlayerController player;
        private PlayerExperience exp;
        private Stats stats;
        private Func<int> enemyCount;
        private readonly HashSet<GameObject> knownItems = new HashSet<GameObject>();
        private float totalExp, banked, lastRequired, snapshotTimer, scanTimer, startTime, prevHP;
        private int kills, picks, drops;
        private bool started;

        public void Begin(int seed, Func<int> aliveEnemies)
        {
            enemyCount = aliveEnemies;
            player = PlayerController.Current;
            stats = player.Stats;
            exp = PlayerExperience.Of(player);
            startTime = Time.time;
            prevHP = stats.HP;
            lastRequired = exp.Required;

            string dir = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "ML", "BalanceLogs"));
            Directory.CreateDirectory(dir);
            writer = new StreamWriter(Path.Combine(dir, $"balance_{DateTime.Now:yyyyMMdd_HHmmss}.csv"));
            writer.WriteLine($"# seed={seed}");
            writer.WriteLine("t,event,name,a,b,detail");

            exp.OnExpChanged += (cur, required) =>
            {
                // レベルをまたいでも増加量が分かるよう、これまでの合計で記録する
                float now = banked + cur;
                Row("exp", "", now - totalExp, now, $"level={exp.Level} {cur.ToString("0.##", Inv)}/{required.ToString("0.##", Inv)}");
                totalExp = now;
            };
            exp.OnLevelUp += level =>
            {
                banked += lastRequired;
                lastRequired = exp.Required;
                Row("level_up", "", level, banked, StatsText());
            };
            stats.OnHPChanged += (hp, max) =>
            {
                if (hp < prevHP) Row("damage", "", prevHP - hp, hp, "maxHP=" + max.ToString("0.##", Inv));
                prevHP = hp;
            };
            ItemPickupNotifier.OnPicked += OnPicked;
            started = true;
        }

        // 敵が出たときに PlayStage から呼ぶ。倒れたら記録する
        public void Watch(GameObject enemy)
        {
            if (!started || !enemy.TryGetComponent(out Stats s)) return;
            string n = enemy.name.Replace("(Clone)", "");
            float born = Time.time;
            s.OnDied += () =>
            {
                kills++;
                Row("kill", n, kills, Time.time - born, "");
            };
        }

        // 最初から置かれているアイテムを記録する(地形の生成後に呼ぶ)
        public void LogPlacedItems()
        {
            foreach (var aura in FindObjectsByType<ItemRarityAura>(FindObjectsSortMode.None))
            {
                knownItems.Add(aura.gameObject);
                Row("item_placed", ItemName(aura.gameObject), aura.transform.position.x, aura.transform.position.y, "");
            }
        }

        private void OnPicked(ItemPickupInfo info)
        {
            picks++;
            Row("item_pick", info.Name, (int)info.Rarity, picks, info.Effect.Replace("\n", ";"));
        }

        private static string ItemName(GameObject go) => go.name.Replace("(Clone)", "").Replace("Pickup_", "");

        private string StatsText()
        {
            return string.Format(Inv, "maxHP={0:0.##} atk={1:0.##} def={2:0.##} move={3:0.##} jump={4:0.##} kick={5:0.##} luck={6:0.##} dropRate={7:0.##} range={8:0.##}",
                stats.MaxHP, stats.Attack, stats.Defense, stats.MoveSpeed, stats.JumpPower, stats.DropKickSpeed, stats.Luck, stats.DropRate, stats.PickupRange);
        }

        private void Row(string ev, string name, float a, float b, string detail)
        {
            if (writer == null) return;
            writer.WriteLine($"{(Time.time - startTime).ToString("0.##", Inv)},{ev},{name},{a.ToString("0.###", Inv)},{b.ToString("0.###", Inv)},{detail.Replace(',', ';')}");
        }

        private void Update()
        {
            if (!started) return;

            // 敵が落としたアイテムは、新しく現れたものとして見つける
            scanTimer -= Time.deltaTime;
            if (scanTimer <= 0f)
            {
                scanTimer = 0.25f;
                foreach (var aura in FindObjectsByType<ItemRarityAura>(FindObjectsSortMode.None))
                {
                    if (!knownItems.Add(aura.gameObject)) continue;
                    drops++;
                    Row("item_drop", ItemName(aura.gameObject), aura.transform.position.x, aura.transform.position.y, "rarity=" + aura.Rarity);
                }
            }

            snapshotTimer -= Time.deltaTime;
            if (snapshotTimer <= 0f)
            {
                snapshotTimer = 10f;
                Row("snapshot", "", exp.Level, totalExp, $"hp={stats.HP.ToString("0.##", Inv)}/{stats.MaxHP.ToString("0.##", Inv)} kills={kills} picks={picks} drops={drops} enemies={enemyCount()} x={player.transform.position.x.ToString("0", Inv)} " + StatsText());
                writer.Flush();
            }
        }

        private void OnDestroy()
        {
            ItemPickupNotifier.OnPicked -= OnPicked;
            writer?.Dispose();
        }
    }
}
