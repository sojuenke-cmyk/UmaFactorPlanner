# UmaFactorPlanner

『ウマ娘 プリティーダービー』の因子周回を計画する Windows デスクトップアプリです。

> 開発初期です。コースでのスキルの評価、所持の継承ウマ娘の登録(画像の読み取り)・検索、因子設計図ができます。周回の計画は、計算を Core に実装した段階で、画面はまだありません。

## 必要な環境

- Windows 11(開発・動作確認の環境)
- [.NET 11 SDK](https://dotnet.microsoft.com/download/dotnet/11.0)

## ビルドと実行

```powershell
git clone https://github.com/sojuenke-cmyk/UmaFactorPlanner.git
cd UmaFactorPlanner
dotnet build UmaFactorPlanner.slnx
dotnet run --project src/UmaFactorPlanner
```

テスト:

```powershell
dotnet test UmaFactorPlanner.slnx
```

## 構成

| パス | 内容 |
| --- | --- |
| `src/UmaFactorPlanner` | WPF アプリ(View・ViewModel) |
| `src/UmaFactorPlanner.Core` | モデルとドメインロジック。`Racing` にレースの計算、`Skills` にスキル、`Evaluation` にコースでのスキル評価、`Cards` に育成ウマ娘とサポートカード、`Factors` に因子、`Succession` に相性と継承の計算、`Farming` に周回の確率と記録、`Storage` に保存、`Importing` に画像の読み取り、`Images` に画像の取得、`Data` に各データ(JSON) |
| `tests/UmaFactorPlanner.Tests` | テスト |

MVVM には [CommunityToolkit.Mvvm](https://github.com/CommunityToolkit/dotnet)、DI には Microsoft.Extensions.Hosting を使っています。

## レースの計算について

単走のレースを時間積分で計算します。他のウマ娘、枠、乱数、下り坂加速モードは扱いません。係数には有志の検証値を含み、ゲーム内の結果と一致しないことがあります。

## スキルの評価

1. 「スキル評価」でコース・脚質・能力などを入れ、「評価する」を押す
2. 平均のバ身が大きい順に並ぶので、欲しい因子に印を付ける
3. 「保存」で、条件と欲しい因子を目標として残す

順位などの展開で決まる条件は、満たすものとして計算します。他のウマ娘への効果や持久力の回復は、バ身に含みません。

## 所持の登録

1. 「所持」で「画像を読み取る」を押すか、画像を落とす(複数可)
2. 黄色の因子(読み取りに自信が無いもの)を見比べて、「正しい」を押すか名前を選び直す
3. 「登録」を押す

検索は、ウマ娘や因子の名前を空白で区切って入力します。「ダート6」のように数字を付けると、その因子の星の合計の下限になります。

## 因子設計図

1. 「因子設計図」で目標を選び、左端に育成ウマ娘を決める
2. 枠を選び、所持から置くか、ウマ娘と因子を手で決める(所持を置くと継承元 2 人も入る)
3. 「継承の計算」で、相性、開始時の能力と適性、欲しい因子の発動率を見る

枠は育成ウマ娘から 4 代前までの 31 枠です。遠い世代は、遺伝子の見込みのために赤因子だけでも置けます。

## 継承の計算について

開始時の能力と適性、育成中の継承での発動率を計算します。発動率などは有志の検証値です。共通の G1 勝利による相性のボーナスは含みません。

## 周回の確率について

1 周で狙いの因子が揃う確率と、必要な周回数を計算します。獲得率は有志の検証値で、資料によって違うものや、未確認のため仮定したもの(目覚めなど)を含みます。

## 保存するデータ

所持の継承ウマ娘、周回の計画、周回の記録を `%LOCALAPPDATA%/UmaFactorPlanner/user-data.json` に保存します。1 つ前の内容は `user-data.json.bak` に残ります。

確定した文字の形は、次の読み取りのために `%LOCALAPPDATA%/UmaFactorPlanner/glyphs` に保存します。

## 因子の画像の読み取りについて

DMM 版の縦画面のスクリーンショットを、レシート因子メーカーで結合した画像を読み取ります。既知の因子名を描画したものと見比べる方式で、文字認識のソフトは要りません。書体が近いので BIZ UDゴシック(日本語の Windows に付属)を使います。

## 画像について

カードの画像は同梱していません。起動時に、手元に無い画像だけを [U-tools](https://xn--gck1f423k.xn--1bvt37a.tools) から 1 件ずつ取得し、`%LOCALAPPDATA%/UmaFactorPlanner/images` に保存します(全部で約 220 MB)。途中で中断でき、次回は続きから取得します。

## 免責

個人が作成した非公式のツールです。株式会社 Cygames とは関係ありません。ゲームの名称などの権利は、それぞれの権利者に帰属します。

## ライセンス

[MIT License](LICENSE)

ゲームに由来する名称・文章・画像は MIT License の対象外です。これらの権利は、それぞれの権利者に帰属します。
