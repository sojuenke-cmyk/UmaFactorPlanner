# UmaFactorPlanner

『ウマ娘 プリティーダービー』の因子周回を計画する Windows デスクトップアプリです。

レースの条件から収益の高いスキルを出し、本育成で取れないものを、因子周回のサポートカードで集める計画を立てます。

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

## 因子周回

1. コース・脚質などの条件を入れる。対人イベントの開催条件は、ボタンで設定できる。スキルがバ身の大きい順に並び、収益(バ身、またはバ身 ÷ スキルポイント)の高いものから、狙うスキルにチェックを入れる。「上位」に数を入れると、その数までを自動で狙う
2. 本育成のウマ娘・育成シナリオ・サポートカードを入れる。そこで取れるスキルは外れる。択一のスキルは残り、チェックを外すと除ける
3. 収益の高いスキルほど重くした合計点の順に、因子周回のサポートカードの候補が並ぶ。回復や妨害など収益の無いスキルは、チェックすると、狙うスキルの最小の重みで数える。ダブルクリックすると編成に入る
4. 因子周回の編成に入れると、狙うスキルをどれだけカバーできているかが出る

スキルは、緑・速度・加速・回復・妨害・その他の効果と、シナリオスキルで絞り込めます。スキルを選ぶと、そのスキルを持つサポートカードと、取れる育成シナリオが出ます。選べる育成シナリオは、本育成では最新のものだけ、因子周回ではすべてです。

順位などの展開で決まる条件は、満たすものとして計算します。他のウマ娘への効果や持久力の回復は、バ身に含みません。育成ウマ娘の覚醒は、すべて解放したものとして扱います。

## 因子設計図

育成ウマ娘から 4 代前までのウマ娘と赤因子を決めると、それぞれの育成開始時の適性、相性、付く見込みのある遺伝子が出ます。ウマ娘は相性の高い順のアイコンから選べます。枠をドラッグすると、継承元ごと別の枠へコピーします。共通の G1 勝利による相性のボーナスは含みません。

## 保存するデータ

計画と設計図を `%LOCALAPPDATA%/UmaFactorPlanner/plans.json` に保存します。1 つ前の内容は `plans.json.bak` に残ります。

## 構成

| パス | 内容 |
| --- | --- |
| `src/UmaFactorPlanner` | WPF アプリ(View・ViewModel) |
| `src/UmaFactorPlanner.Core` | モデルとドメインロジック。`Racing` にレースの計算、`Skills` にスキル、`Evaluation` にコースでのスキル評価、`Cards` に育成ウマ娘とサポートカード、`Scenarios` に育成シナリオ、`Factors` に因子、`Decks` に編成で取れるスキルとサポートカードの点数、`Planning` に計画と保存、`Succession` に設計図と相性、`Images` に画像の取得、`Data` に各データ(JSON) |
| `tests/UmaFactorPlanner.Tests` | テスト |

MVVM には [CommunityToolkit.Mvvm](https://github.com/CommunityToolkit/dotnet)、DI には Microsoft.Extensions.Hosting を使っています。

## レースの計算について

単走のレースを時間積分で計算します。他のウマ娘、枠、乱数、下り坂加速モードは扱いません。係数には有志の検証値を含み、ゲーム内の結果と一致しないことがあります。

## 画像について

カードの画像は同梱していません。起動時に、手元に無い画像だけを [U-tools](https://xn--gck1f423k.xn--1bvt37a.tools) から 1 件ずつ取得し、`%LOCALAPPDATA%/UmaFactorPlanner/images` に保存します(全部で約 220 MB)。途中で中断でき、次回は続きから取得します。

## 免責

個人が作成した非公式のツールです。株式会社 Cygames とは関係ありません。ゲームの名称などの権利は、それぞれの権利者に帰属します。

## ライセンス

[MIT License](LICENSE)

ゲームに由来する名称・文章・画像は MIT License の対象外です。これらの権利は、それぞれの権利者に帰属します。
