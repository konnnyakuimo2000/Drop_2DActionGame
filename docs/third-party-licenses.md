# 外部の素材とライセンス

このリポジトリで使っている、チームの外で作られたもの(書体、パッケージ、アルゴリズム)と、そのライセンスの一覧。
外部の素材を足すときは、ライセンスを確かめてからこの文書に追記する。再配布できない素材はコミットしない(`AGENTS.md`)。

最終確認: 2026-11-30

## リポジトリに入っているもの

### 書体

| 書体 | ファイル | 著作権者 | ライセンス | 予約フォント名 |
|---|---|---|---|---|
| Jacquard 12 | `Assets/Art/Fonts/Resources/Jacquard12-Regular.ttf` | Copyright 2023 The Soft Type Project Authors | SIL Open Font License 1.1 | なし |
| Jacquarda Bastarda 9 | `Assets/Art/Fonts/Resources/JacquardaBastarda9-Regular.ttf` | Copyright 2023 The Soft Type Project Authors | SIL Open Font License 1.1 | なし |
| DotGothic16（文字サブセット） | `Assets/Art/Fonts/Resources/CreditsNames.ttf` | Copyright 2020 The DotGothic16 Project Authors | SIL Open Font License 1.1 | なし |

- 入手元は Google Fonts(github.com/google/fonts の `ofl/jacquard12` と `ofl/jacquardabastarda9`)。元のプロジェクトは github.com/scfried/soft-type-jacquard と github.com/scfried/soft-type-jacquarda-bastarda。
- ライセンス文は `Assets/Art/Fonts/Jacquard12_OFL.txt` と `Assets/Art/Fonts/JacquardaBastarda9_OFL.txt`。
- 2つのライセンス文の本文は、SIL が公開している OFL 1.1 の原文と同じ。違うのは、冒頭の案内の URL が新しい https://openfontlicense.org になっている点だけで、追加の条件や別のライセンスは含まれていない。
- Jacquard 12 と Jacquarda Bastarda 9 は原版を使用。日本語UIとクレジットのドット書体は、DotGothic16 から必要な文字を抜き出したもの。著作権表示とライセンス文は `Assets/Art/Fonts/CreditsNames_OFL.txt` に同梱。

OFL 1.1 で守ること:

- ゲームに組み込んで配布・販売してよい。書体のファイルだけを売ることはできない。
- 配布するときは、著作権表示とライセンス文を一緒に付ける。リポジトリでは上の txt がそれに当たる。ゲームのビルドを配布するときは、クレジットか同梱の文書に入れる。
- 書体を改変して配布するときも、OFL 1.1 のまま配布する。予約フォント名がないので、名前を変える義務はない。
- 作者の名前を、許可なく宣伝に使わない。

### アルゴリズム

| もの | 場所 | 出どころ | ライセンス |
|---|---|---|---|
| MurmurHash3 の仕上げ処理(fmix32) | `Assets/Scripts/Stage/CaveRandom.cs` | Austin Appleby | パブリックドメイン(作者が著作権を放棄している) |

- 洞窟の見た目の模様に使う乱数のために、アルゴリズムと定数だけを使っている。コードは自分たちで書いた。

## リポジトリに入っていないもの(Unity が取得するパッケージ)

`Packages/manifest.json` には名前と版だけがあり、中身は Unity が取得して `Library` に置く。`Library` はコミットしない。

| パッケージ | 版 | 著作権者 | ライセンス |
|---|---|---|---|
| ML-Agents(`com.unity.ml-agents`) | 4.1.0 | Unity Technologies | Apache License 2.0 |
| Inference Engine(`com.unity.ai.inference`。ML-Agents が使う) | ML-Agents に合わせて入る | Unity Technologies | Unity の利用規約(Unity Terms of Service) |
| そのほかの Unity の公式パッケージ(URP、Input System、2D など) | `manifest.json` のとおり | Unity Technologies | Unity の規約 |

- ゲームのビルドを配布するときは、ML-Agents のライセンス文(Apache License 2.0)を同梱する。
- Inference Engine には、中で使っている外部のライブラリの一覧(`Third Party Notices.md`)が付いている。

## 自分たちで作ったもの

次のものに外部の素材は使っていない。

- 絵: `Assets/Art/` の PNG(アイテム、経験値の玉、プレイヤー、敵の見た目、洞窟の飾り、UI のアイコン・枠・画面の縁の暗がり・ロゴ)。`Assets/Art/Circle.png` と `Square.png` は、ひな形を作ったときに入れた単純な図形。
- 音: 効果音と BGM は `GameAudio` が実行時に波形を作る。音声のファイルはない。
- 学習済みモデル: `Assets/Models/*.onnx` は、チームが ML-Agents で学習させたもの。
- 文: ゲームの中の英語の文(UI、敵やボスの名前)は自分たちで書いた。
