# UmaFactorPlanner

『ウマ娘 プリティーダービー』の因子周回を計画する Windows デスクトップアプリです。

> 開発初期です。レースの計算(コースデータ・スキルの発動位置・加速スキルの効果)と、スキルデータの読み込みを Core に実装した段階で、画面と因子周回の計画機能はまだありません。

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
| `src/UmaFactorPlanner.Core` | モデルとドメインロジック。`Racing` にレースの計算、`Skills` にスキル、`Data` にコース・係数・スキルのデータ(JSON) |
| `tests/UmaFactorPlanner.Tests` | テスト |

MVVM には [CommunityToolkit.Mvvm](https://github.com/CommunityToolkit/dotnet)、DI には Microsoft.Extensions.Hosting を使っています。

## レースの計算について

単走のレースを時間積分で計算します。他のウマ娘、枠、乱数、下り坂加速モードは扱いません。係数には有志の検証値を含み、ゲーム内の結果と一致しないことがあります。

## 免責

個人が作成した非公式のツールです。株式会社 Cygames とは関係ありません。ゲームの名称などの権利は、それぞれの権利者に帰属します。

## ライセンス

[MIT License](LICENSE)
