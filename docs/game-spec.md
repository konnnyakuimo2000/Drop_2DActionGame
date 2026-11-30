# ゲームの最終仕様(案)

Drop_2DActionGame の完成形の仕様です。数値はすべて仮で、遊んで調整します。「決めること」の節に、チームで決める必要がある点をまとめました。

試作は `Scenes/Sandbox/SandBox_konjac_title.unity`(タイトル)から遊べます。敵・主・エフェクト・回復のポーションは、チームのメンバーが作ったもの(PR #4、#5、#11、#16)を使っています。

## 0. 世界観

**タイトル**: Drop — The Wandless Descent(仮)

だれもが魔法を使う世界。地の底には、左右どこまでも続く「魔導の坑洞」があり、両端には坑洞を支配する二人の大魔導が棲んでいる。プレイヤーは、杖を持たず魔法も使わない探検家「ドロップ」。頼れるのは鉄靴で放つドロップキックだけ。魔法の世界を、あえて物理攻撃一本で進む。

| 場所 | 見た目 | 主 |
|---|---|---|
| 灯火の祠(真ん中) | 灰色の石、石灯籠と光る石碑 | なし(出発地点) |
| 菌糸の洞(左) | 苔むした緑の岩、光るキノコと青い結晶、先の光る垂れ苔。主の巣は紫の菌糸 | Mycola the Sporebound(Archmage of the Fungal Hollow) |
| 熾火の坑道(右) | 赤茶の岩、ところどころ光る熾火の地表、橙の結晶、舞い上がる火の粉 | Ignas the Emberborn(Archmage of the Ember Pits) |

- 坑洞は暗く、ランタンの光と、光る鉱石・キノコのまわりだけが明るい。
- 絵はすべてドット絵。地形は 1 ピクセルずつ描く(32 ピクセルで 1 マス)。画面は 960×540 で描いて整数倍に拡大する(1080p で 2 倍)。
- 画面の文は英語で、ゴシック調(黒字体)。書体は 2 つで、どちらも SIL Open Font License(再配布できる)。ライセンス文は `Art/Fonts/` に置いた。外部の素材とライセンスの一覧は `docs/third-party-licenses.md`。
  - 見出しと数字: Jacquard 12(1 em が 21 ドット)
  - 本文: Jacquarda Bastarda 9(1 em が 13 ドット。数字が小文字の高さなので、数字の多い表示には使わない)
- 特定の既存作品の名前・キャラクター・絵はまねしない。ピクセル単位で描く洞窟と、暗闇に光る鉱石という雰囲気だけを取り入れる。

## 1. 概要

左右に長く広がる洞窟の真ん中から始まり、時間とともに増えて強くなる敵をしのぐ、横スクロールのサバイバルアクションです。

- 洞窟は遊ぶたびに自動で作られる。地形は落下蹴りで壊せる。
- 洞窟の左右の端に主(最終ボス)の巣がある。
- 敵は画面の左右の外から出てきて、時間が経つほど数が増え、強くなる。
- 敵を倒して経験値とアイテム(装備)を集め、レベルアップでプレイヤーを強くする。
- 難しさにかかわる数値は、`Assets/Settings/Resources/Difficulty.json` にまとめた(11 節)。

### クリアとゲームオーバー

| 結果 | 条件 | ランク |
|---|---|---|
| 討伐クリア(Victory) | 制限時間内に、左右の主を両方倒す | 5 分以内 S、7 分 30 秒以内 A、それより後 B |
| 生存クリア(Endured) | 倒れずに制限時間が過ぎる | 主を1体でも倒していれば A、そうでなければ B |
| ゲームオーバー(You Have Fallen) | HP が 0 になる | 5 分以上生きのびたら C、それより前なら D |

## 2. 洞窟の自動生成

### 全体の形

```
[壁][主の巣 L][ 菌糸の洞 ][ 灯火の祠 ][ 熾火の坑道 ][主の巣 R][壁]
 x = -194      -162                0                162     194
```

### 作り方

1. 全体を岩で埋め、真ん中から両端まで、段差 2 マス以内・天井まで 5 マス以上の通り道を必ず通す。
2. 大きな空洞(足場の階段つき)、上の抜け道、岩の中の小さな穴、つらら、光る飾りを足す。アイテムは空洞の一番上の足場や抜け道に置く。
3. 当たり判定は Tilemap のマス。見た目は `CavePixelRenderer` が 1 ピクセルずつ描く(カメラのまわりの区画だけを別のスレッドで作る)。
4. 模様(岩の濃淡、鉱石、苔、奥の壁など)の乱数は `CaveRandom`。座標とシード値から決まるので、どの区画から描いても絵がつながる。使い道と作り方はファイルの先頭に書いた。

### 地形の破壊

- 落下蹴りが地形にぶつかると、ぶつかった所の岩が壊れる(`KickTerrainBreaker`)。蹴りの速さが 8 以上のときだけで、穴の半径は 1.2 マス、速いほど広がる(最大 2.2 マス)。値は `Difficulty.json` の `terrain`。
- 当たり判定はすぐ消える。見た目は、壊れたまわりの狭い範囲だけを別のスレッドで描き直し、表示中の区画の絵に重ねる。ミニマップも書き換わる。
- 外枠の岩盤(一番外側のマス)は壊れない。支えの岩が壊れた飾り(石灯籠、結晶など)は崩れる。
- ほかの仕組みからも `StageGenerator.DestroyTerrain(中心, 半径)` で壊せる。壊れたときは `TerrainChanged` で知らせる。

## 3. 制限時間

- 制限時間は 10 分(`Difficulty.json` の `timeLimitSeconds`)。HUD の上の中央に残り時間を出す。残り 1 分で赤く点滅し、見出しで知らせる。
- レベルアップの選択画面やポーズ中は、タイマーも止まる。

## 4. 敵の出現

### 出現する場所

- 始まってから 6 秒は出さない。画面の左右のすぐ外から出す。主の巣の中には出さない。
- 敵はうすく光る(左は青緑、右は橙)。

### 敵の種類(PR #16 の敵)

敵は o-hir0 さんのプレハブ(`Prefabs/Enemies`)をそのまま使い、出す前に見た目だけドット絵(`Art/Enemies/Skins`)に差し替える。動きと攻撃はプレハブのまま。

| id | プレハブ | 動き | 見た目 |
|---|---|---|---|
| Patroller | Enemy_Patroller | 巡回する | 紫の泥 |
| Splitter | Enemy_Splitter | 倒すと 2 体に分裂(2 回まで) | 緑の群れ泥 |
| Charger | Enemy_Charger | 溜めて突進 | 角の石像 |
| Shooter | Enemy_Shooter | 距離を取って弾を撃つ | 深紅の術師 |
| Spiker | Enemy_Spiker | 地面からとげ | いばらの魔女 |
| Taunter | Enemy_Taunter | 挑発して避ける | 小鬼 |
| Guard | Enemy_Guard | 守ってから反撃 | 盾の騎士 |
| Teleporter | Enemy_Teleporter | 消えて頭上から落ちる | 亡霊 |
| QLearner | Enemy_QLearner | 戦いながら学ぶ(Q 学習) | 見習い魔術師 |
| Online | Enemy_Online | プレイヤーの癖を覚える | 鏡の仮面の術師 |
| Cheater | Enemy_Cheater | 先を読んで動く | 先見の術師 |
| MLAgent | Enemy_MLAgent(学習済みモデル Enemy_v1) | 強化学習で動く | 影の蹴り手 |

- `Enemy_MLAgent` にはプレハブがなかったので、突進型と同じ作りで `Prefabs/Survival/Enemy_MLAgent.prefab` を作った。
- 敵の弾やとげ(`Enemy_Hazard`)は、暗い洞窟でも見えるよう、光の影響を受けない材質で描く。

### 出現の増え方

`Difficulty.json` の `phases`。今の値:

| 経過時間 | 出現間隔(左右それぞれ) | 1 回に出る数 | 出る敵 |
|---|---|---|---|
| 0:06〜 | 4 秒 | 1 | Patroller、Splitter |
| 1:00〜 | 3.5 秒 | 1〜2 | + Charger、Shooter |
| 2:30〜 | 3 秒 | 2 | + Spiker、Taunter、Guard |
| 4:00〜 | 2.5 秒 | 2〜3 | + Teleporter、QLearner、Online |
| 6:00〜 | 2 秒 | 3 | + Cheater、MLAgent(全種) |
| 8:00〜 | 1.5 秒 | 3〜4 | 全種、強い敵が多め |

- 同時にいる敵の上限は 60 体。重い敵は種類ごとにも上限がある(Cheater・Online 2 体、MLAgent 3 体など)。
- 段階が上がると「The Depths Stir」と見出しで知らせる。

## 5. 敵のスケーリング

出現したときの経過時間 t(分)で強くする(`Difficulty.json` の `scaling` と、種類ごとの倍率 `enemies`)。

| ステータス | 式 |
|---|---|
| 最大 HP | プレハブの値 × 種類の倍率 ×(1 + 0.25 t) |
| 攻撃力 | (プレハブの値 + 0.2 t)× 種類の倍率 |
| 防御力 | プレハブの値 + 0.1 t |
| 移動速度 | プレハブの値 × 種類の倍率 × (1 + 0.03 t)、上限 ×1.3 |
| 経験値 | 種類の経験値 × (1 + 0.15 t) |

## 6. 主(最終ボス)

- 主の動きは o-hir0 さんのボス(`Enemy_Boss`)。体力で 3 段階に変わり、突進・扇撃ち・叩きつけ(衝撃波)・落雷・全方位弾・瞬間移動を使う。段階が変わる瞬間は無敵。
- 見た目と名前だけを左右で変える(菌糸と熾火の大魔導の絵)。
- プレイヤーが巣の奥へ 2.5 マス入ると戦いが始まり、入口を光る封印でふさぐ(床から天井まで。蹴りでは壊れない)。名前の見出し、咆哮、画面のゆれで知らせ、HUD の下に HP バーを出す。
- 強さは戦いが始まったときの経過時間 t(分)で決まる(`Difficulty.json` の `boss`)。今の値: HP 120 ×(1 + 0.2 t)、攻撃 2 + 0.15 t、防御 1、経験値 50。
- 倒すと封印が解け、アイテムを必ず1個落とす(レア度はエピック以上)。

## 7. プレイヤー

- 魔法を使わない格闘家。攻撃はドロップキックだけ(空中で Space)。腰のランタンでまわりを照らす。
- 倒れると、体が破片になって飛び散る(nukoys7 さんの `PlayerDeathEffect`)。
- 落下蹴りが敵に触れると、火花が出る(nukoys7 さんの `EnemyDeathEffect` と `killEnemy`)。
- 成長: 経験値の玉、レベルアップで 3 枚のカードから強化を選ぶ、敵が落とすアイテムを拾う。

## 8. アイテム(装備)

効果は変えていない。名前は `ItemPickupNotifier` の表で決めている(英語)。参照を切らないよう、ファイルとプレハブの名前は前のまま。

| ファイル名 | 名前 | 効果(コモンのとき) |
|---|---|---|
| Onigiri | Woolen Socks | HP を 2 回復 |
| Bandage | Binding Tape | 最大 HP +1、HP を 1 回復 |
| IronPlate | Iron Kneeguard | 防御 +1 |
| Dumbbell | Leaden Anklet | 攻撃 +0.5 |
| Sneaker | Acrobat's Shoes | 移動速度 ×1.1 |
| Feather | Plumed Anklet | ジャンプ力 ×1.1 |
| DrillToe | Spiral Toecap | キック速度 ×1.3 |
| Pufferfish | Reckless Shorts | 攻撃 ×1.5、最大 HP ×0.7 |
| EnergyDrink | Warrior's Headband | 移動速度 ×1.5、攻撃 ×1.2(10 秒) |
| JumpUpBoots(Pickup_JumpUp、PR #5) | Spring-Heeled Boots | ジャンプ力 ×1.5(5 秒) |
| Konjac | Meteor Trousers | 移動速度 ×1.5(10 秒)、無敵 3 秒（レア度で最大9秒）。無敵終了後6秒で再使用可能 |
| Magnet | Lodestone Soles | まわりのアイテムを引き寄せる |
| Omamori | Black Belt | 被弾後の無敵は1.2秒から最大2秒。最大HP低下では発動しない |
| OnsenManju | Mending Wraps | HPを1回復。Lv 1で8秒ごと、以降は1レベルにつき1秒短縮、Lv 5で4秒ごと |
| VampireFang | Vampire Heel | 敵を倒すと HP を回復 |
| ThunderBattery | Thunder Spur | ときどき近くの敵に雷 |
| Kettle | Orbiting Kickball | まわりを回る玉が敵に当たる |
| GoldenChikuwa | Golden Greaves | 敵を倒すたびに攻撃が上がる(上限なし) |
| HealthPotionPickup(PR #4) | Healing Draught | HP を 3 回復 |

- 回復のポーション(Domingo1230505 さん)は、スクリプトとプレハブの中身が空だったので、回復の処理と、ほかのアイテムと同じ部品(絵、当たり判定、レア度の光)を足した。
- 出やすさと落とす確率は `Difficulty.json` の `drops`。

## 9. 画面

### タイトル

- 後ろで生成した洞窟の中を、カメラがゆっくり流れる。
- 題字「Drop」、副題「The Wandless Descent」、一言「In a realm ruled by sorcery, one wanderer goes down with nothing but a drop kick.」
- Begin the Descent / How to Play / Settings / Quit。

### ゲーム中の HUD

| 表示 | 場所 |
|---|---|
| HP(ハート、バー、数字)、経験値とレベル | 左上 |
| 残り時間、倒した数(Slain)、倒した主の数(Archmages) | 上の中央 |
| 坑洞の地図(The Depths) | 右上 |
| 主の名前と方向・距離(画面の外にいるとき)。倒した主は「Slain」 | 左右の端 |
| 主の HP バー(戦っている主の数だけ) | 下の中央 |
| 拾ったアイテムの通知(絵、名前、レア度、効果) | 右下 |
| 装備欄、操作の案内(最初の 14 秒) | 左下 |
| 見出し(主の登場、残り 1 分、段階が上がったとき、クリア) | 中央の上 |

- 地図の大きさはステージの大きさから決める(1 マスを 2 ドット、縦横の比はステージと同じ)。全体が入らないときは、カメラのまわりだけを出してスクロールし、画面の外にある主の巣の印は地図の縁に寄せる。

### UI の見た目

- 黒紫のパネルに、くすんだ金の二重の縁と角の鋲。見出しは金色で、下に菱形の飾り線。選んでいる部品の左に短剣の印。
- 見出しには血の色の影を落とす。数字は見出しの書体の小さい大きさで書く。
- 文字の大きさは書体ごとのドットの格子の倍数(見出し 21、本文 13)、UI 全体の拡大率は 0.5 刻み。
- 枠・アイコン・画面の縁の暗がりの絵は `Art/UI/Resources/UI` の PNG。枠は 16×16 を 9 分割で伸ばす(縁は 5 ドット)。

### メニュー

- **Respite**(ポーズ、Esc): Resume / Settings / How to Play / Restart / Return to Title。
- **Settings**: Music、Sounds、Screen Shake、Fullscreen。
- **The Wanderer's Creed**(遊び方): 世界観、操作、こつ。
- **Level**(レベルアップ): Choose a boon。
- **結果**: Victory / Endured / You Have Fallen、Rank、Time、Level、Foes Slain、Archmages Slain、Relics Claimed、Seed。Rise Again / Return to Title。

## 10. 音

音のファイルは使わず、起動中にコードで波形を作る(レトロな電子音)。BGM はタイトル、洞窟、ボス戦。地形が壊れたときは低い衝撃音。

## 11. 難易度の調整

- 難しさにかかわる数値は `Assets/Settings/Resources/Difficulty.json` にまとめた。ゲームは起動時にこれを読む。項目は、制限時間、敵の出方(段階・間隔・数・種類の重み)、時間による強化、敵の種類ごとの倍率と経験値と上限、主の強さ、ドロップ、地形の壊れ方。
- 難易度シミュレータ(`Drop2DActionGame/Tools/DifficultySim`)は、同じ `Difficulty.json` と、プレハブ・スクリプトの値を読み、初心者・ふつう・上手の 3 人で何百回も遊んだ結果(倒れる割合、クリアの割合、主との戦いの秒数、レベル)を出す。`targets.json` の目標と比べて判定する。
- 外部のライブラリは要らない(標準の Python)。Codex などのエージェントが、コマンドだけで調整できる。使い方は `Tools/DifficultySim/README.md`。

```
cd Drop2DActionGame
python Tools/DifficultySim/simulate.py
python Tools/DifficultySim/simulate.py --profile average --set drops.chance=0.15
```

## 12. 担当ごとの作業

| 担当 | 試作で作ったもの・変えたもの |
|---|---|
| ステージ、UI | `StageGenerator`、`CavePixelRenderer`、`KickTerrainBreaker`(地形の破壊)、`MinimapView`、`Scripts/UI/`(ゴシック調の英語の画面)、書体 |
| 敵の動かし方 | 敵はチームのプレハブのまま。見た目の差し替え(`EnemySpawner.ApplySkin`)、主の巣(`BossLair`)、出し方(`EnemySpawner`、`Difficulty.json`) |
| 入力、移動、キャラクターの動作 | 主人公の絵、`PlayerSkin`。プレイヤーのファイルは変えていない |
| ステータス、当たり判定 | なし |
| アイテム | 名前と通知の英語化、回復のポーションの中身、ドロップの設定の読み込み(`ItemDropper.ApplyConfig`) |
| 未定 | `Scripts/Presentation/`、`Scripts/Survival/`、`Tools/DifficultySim/` |

### ほかのメンバーのファイルに入れた変更(最小限)

| ファイル | 変更 |
|---|---|
| `Enemies/Enemy_Boss.cs`(o-hir0 さん) | 画面上部の HP バーを出さないためのスイッチ `ShowHealthBar` を足した(既定は今までどおり出す) |
| `Enemies/Enemy_Hazard.cs`(o-hir0 さん) | 弾・とげの材質を外から差し替える `Material` を足した(既定は今までどおり。Play のたびに既定に戻す) |
| `Effects/EnemyDeathEffect.cs`(nukoys7 さん) | 触れるたびに出ていた `Debug.Log("touch")` を消した |
| `Items/HealthPotionPickup.cs` とプレハブ(Domingo1230505 さん) | 空だった中身に回復の処理を入れ、プレハブに絵・当たり判定・レア度の光を足した |

## 13. 決めること

1. **ボスは両方倒す必要があるか**: 今は「両方倒すとクリア」。
2. **制限時間**: 10 分でよいか。
3. **本番への組み込み方**: 試作のシーンを本番にするか、`Main.unity` に移すか。
4. **アイテムの強さ**: シミュレータでは、黄金の鉄靴(攻撃の上がり方に上限がない)と捨て身の短パン(レア度が高いほど最大 HP が大きく減る)が重なって、攻撃が数百、最大 HP が 1 近くまで行く。主もすぐ倒れる。効果の上限を決めるか。
5. **アイテムの出る量**: 倒した数が多いので、落とす確率 25% だと 1 プレイで数十個になる。`Difficulty.json` の `drops.chance` で調整するか。
6. **地形の破壊の範囲**: 今は外枠以外どこでも壊せる。主の巣の床など、壊せない場所を作るか。
7. **ML-Agents の計測ファイル**: 機械学習の敵が動いたシーンを遊ぶと、`Assets/ML-Agents/Timers/` に計測のファイルができる。`.gitignore` に入れるか。
8. **アイテムのファイル名**: 絵と名前は装備に変えたが、ファイルとプレハブの名前は前のまま(Onigiri、Konjac など)。
