# 難易度シミュレータ

サバイバル(10 分の洞窟)の 1 プレイを、腕前の違う 3 人(初心者・ふつう・上手)で何百回も試し、難しさを数字で出す道具です。
ゲームと同じ設定ファイル `Assets/Settings/Resources/Difficulty.json` を読むので、このファイルを直すと、ゲームとシミュレータの両方が変わります。
Codex などのエージェントが、コマンドだけで難易度を調整できるようにしてあります。

## 使い方

`Drop2DActionGame` フォルダで、標準の Python 3.8 以上を使います。外部のライブラリは要りません。

```
python Tools/DifficultySim/simulate.py                         # 3 人とも 400 回ずつ
python Tools/DifficultySim/simulate.py --profile average       # ふつうの人だけ
python Tools/DifficultySim/simulate.py --runs 1000 --seed 2    # 回数と乱数の種を変える
python Tools/DifficultySim/simulate.py --set drops.chance=0.15 --set boss.hp=200   # ファイルを変えずに試す
python Tools/DifficultySim/simulate.py --quiet --json out.json # 判定だけ表示し、結果を JSON で書き出す
```

- `--set` は、`Difficulty.json` の値を一時的に上書きします。配列の要素は番号か id で指します(`phases.2.interval=2.5`、`enemies.Charger.hp=1.3`)。
- 目標(`targets.json`)をすべて満たすと終了コード 0、満たさないものがあると 1 を返します。
- 乱数の種が同じなら、同じ結果になります。調整の前後は、同じ種で比べてください。

## 調整の進め方(エージェント向け)

1. そのまま動かして、目標の判定(`OK` / `NG`)と表を見る。
2. `--set` で値を少しずつ変えて、目標に近づく組み合わせを探す。
3. 決まったら、`Difficulty.json` を書き換える。
4. 種を 2〜3 個変えて(`--seed 1`、`--seed 2`、`--seed 3`)、結果が安定しているか確かめる。
5. 変えた値と、前後の数字(倒れる割合、クリアの割合、主との戦いの秒数など)を報告する。

### 変えてよいもの・いけないもの

| ファイル | 扱い |
|---|---|
| `Assets/Settings/Resources/Difficulty.json` | 調整で変えるのはこのファイルだけ |
| `Tools/DifficultySim/targets.json` | チームで決めた目標。頼まれたときだけ変える |
| `Tools/DifficultySim/model.json` | 腕前と敵の動きの見積もり。実際の遊びの記録と合わせるとき以外は変えない |
| 敵・プレイヤー・アイテムのプレハブ | 変えない(ほかの担当のもの)。敵の強さは `Difficulty.json` の倍率で調整する |

`Difficulty.json` は Unity の `JsonUtility` で読むので、コメントは書けません。項目の名前を変えたり消したりしないでください。

## Difficulty.json の項目

| 項目 | 意味 |
|---|---|
| `timeLimitSeconds` | 制限時間(秒)。生き残ると生存クリア |
| `startDelaySeconds` | 始まってから敵を出さない秒数 |
| `maxAlive` | 同時にいる敵の上限 |
| `scaling` | 経過時間 t(分)による敵の強化。HP と速さは ×(1 + 値 × t)、攻撃と防御は + 値 × t、経験値は ×(1 + 値 × t)。速さの倍率は `maxSpeedMultiplier` まで |
| `enemies[]` | 敵の種類ごとの調整。`hp`・`attack`・`speed` はプレハブの値に掛ける倍率、`exp` は倒したときの経験値、`maxAlive` は同時にいる数の上限(0 は上限なし) |
| `phases[]` | `fromMinute` 分からの出方。`interval` 秒ごとに、画面の左右それぞれへ `minCount`〜`maxCount` 体。`spawn[]` の `weight` の比で種類を選ぶ |
| `boss` | 左右の主。巣に入ったときの経過時間 t(分)で、HP は `hp` ×(1 + `hpPerMinute` × t)、攻撃は `attack` + `attackPerMinute` × t。`exp` は倒したときの経験値、`minDropRarity` は必ず落とすアイテムの最低のレア度(0 コモン〜4 レジェンダリー) |
| `drops` | 敵が倒れたときにアイテムを落とす確率 `chance`(×(1 + プレイヤーのドロップ率))と、アイテムごとの出やすさ `itemWeights`(プレハブ名で指定。表にないものは 1) |
| `terrain` | 落下蹴りで地形を壊す設定。`kickMinSpeed` 未満の速さでは壊さない。穴の半径(マス)は `kickRadius` + (速さ − `kickMinSpeed`) × `kickRadiusPerSpeed`、上限 `kickMaxRadius` |

敵の id は `Patroller`、`Splitter`、`Charger`、`Shooter`、`Spiker`、`Taunter`、`Guard`、`Teleporter`、`QLearner`、`Online`、`Cheater`、`MLAgent` です(チームの敵のプレハブと同じ並び)。

## 出力の読み方

```
== average  (runs 400)
   victory 27%  endured 0%  fallen 73%  median death 1.45 min  boss TTK 9.8 s  boss win 0.888
   at end: level 10.2  attack 102.22  kills 151.2
```

- `victory`: 左右の主を両方倒した割合。`endured`: 時間切れまで生き残った割合。`fallen`: 倒れた割合
- `median death`: 倒れた回の、倒れた時刻の中央値(分)
- `boss TTK`: 主を倒すまでの平均の秒数。`boss win`: 主に挑んで勝った割合
- `at end`: 終わったときのレベル・攻撃力・倒した数の平均
- 表(`--quiet` なしで出る): 1 分ごとの、生き残っている割合、レベル、攻撃力、最大 HP、HP、敵の数、倒した数、受けたダメージの合計

## モデルについて

プレイヤーの腕前(1 秒に何回蹴るか、どれだけ当たるか、どれだけ避けるか、いつ主に挑むか)と、敵の動き(向かってくる割合、攻撃の多さ、蹴りをかわす割合)は、`model.json` の見積もりです。
実際に遊んだ記録(倒れた時刻、主との戦いの秒数など)と比べて合っていなければ、`model.json` を直してから難易度を調整してください。
レベルアップの選択肢、必要な経験値、アイテムの効果、敵とプレイヤーの基本の強さは、スクリプトとプレハブから毎回読み直すので、ゲームが変わればシミュレータも合わせて変わります。

扱いの簡単にしている点:

- 敵は「向かってくる」「近くで戦う」「倒される」の 3 つの状態だけで動く。地形や足場の形は見ない
- 一時的な効果(一定秒数だけの強化)は秒数どおりに効くが、無敵のアイテムは「その間は被弾しない」とだけ扱う
- 学習する敵(QLearner、Online、Cheater、MLAgent)の賢さは、`threat` と `dodge` の大きさで表している
