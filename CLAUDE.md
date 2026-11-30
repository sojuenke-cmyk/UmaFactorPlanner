# UmaFactorPlanner

『ウマ娘 プリティーダービー』の因子周回を計画する Windows デスクトップアプリ。

## 環境

| 項目 | 内容 |
| --- | --- |
| OS | Windows 11 |
| SDK | .NET SDK 11.0.100(`global.json` で固定、`rollForward: latestFeature`) |
| 言語 | C#(`LangVersion: latest`、.NET 11 SDK の既定)、Nullable 有効、警告はエラー扱い |
| UI | WPF(`net11.0-windows`) |
| MVVM | CommunityToolkit.Mvvm 8.4.2 |
| DI・起動 | Microsoft.Extensions.Hosting 11.0.0 |
| テスト | xUnit 2.9.3 |
| ソリューション | `UmaFactorPlanner.slnx` |
| Git | 既定ブランチ `main` |

## コマンド

```powershell
dotnet build UmaFactorPlanner.slnx
dotnet test UmaFactorPlanner.slnx
dotnet run --project src/UmaFactorPlanner
```

## 構成

- `src/UmaFactorPlanner` : WPF アプリ。`Views/`、`ViewModels/`、`Services/`(WPF を使うサービス)、`App.xaml.cs`(DI の構成)
- `src/UmaFactorPlanner.Core` : Model とドメインロジック。`net11.0` で、WPF に依存しない
  - `Racing/` : コース、計算式、発動位置、シミュレーター
  - `Skills/` : スキル、条件式の解析、ID による紐付け
  - `Evaluation/` : コースでの発動判定と、スキルのバ身評価
  - `Cards/` : 育成ウマ娘とサポートカード、育成イベント
  - `Scenarios/` : 育成シナリオで取れるスキル。本育成で選べるのは `selectable` のものだけ、因子周回ではすべて(新シナリオが出たら `Data/scenarios.json` に足して切り替える)
  - `Decks/` : 編成で取れるスキル(択一の判定)、サポートカードの点数、編成のカバー
  - `Planning/` : 計画、狙うスキルの選び方、保存
  - `Succession/` : 設計図、適性・遺伝子・相性の計算
  - `Images/` : 不足画像の取得
  - `Data/` : コース・係数表・スキル・カード・シナリオ・相性・画像の取得元の JSON(埋め込みリソース)。数値の変更はここで行う
    - JSON は 2 スペースで整形する。値だけの配列は 120 桁まで 1 行にする。1 要素 1 行に詰めた形にしない
- `tests/UmaFactorPlanner.Tests` : Core と ViewModel のテスト

## MVVM の規約

- 依存の向きは View → ViewModel → Core(Model)だけ。逆向きに参照しない
- View のコードビハインドは `InitializeComponent` と `DataContext` の設定だけ。処理を書かない
- ViewModel は `ObservableObject` を継承し、`[ObservableProperty]`(partial プロパティ)と `[RelayCommand]` を使う
- ViewModel から `Window`・`MessageBox` などの WPF の型を使わない。ダイアログやファイル操作はインターフェイスを介したサービスにする
- View・ViewModel・サービスは `App.xaml.cs` で DI に登録し、コンストラクターで受け取る
- 計算(継承率・因子の獲得率・相性など)は Core に置き、テストを付ける

## Git

- コミットとプッシュを分けて確認しない。確認するときは「コミットとプッシュ」を 1 回で聞き、了承されたら両方行う

## リリース

- 版は `src/UmaFactorPlanner/UmaFactorPlanner.csproj` の `Version`。README の zip の名前も合わせる
- win-x64 の自己完結で発行し(単一ファイルにすると、WPF の DirectWriteForwarder を読み込めず起動しない)、`LICENSE` と同梱ライブラリのライセンス表記を入れた zip にする。zip を展開して起動を確かめ、SHA-256 をリリースに書く
- 新しい版をリリースして確認したら、古いリリースとタグを削除する(2026-12-01 ユーザー指示)

## README と LICENSE

- 機能・必要な環境・ビルド手順・構成が変わったら、同じ作業の中で `README.md` を更新する
- `LICENSE` は MIT。著作権表示の年や、依存ライブラリ・同梱データの追加で表記が必要になったら更新する。ライセンスの種類はユーザーの指示なしに変えない

## ゲーム仕様の扱い

- 計算式の明確な不具合は実装時に修正し、テストを付ける
- 非公式の検証値はコードに埋め込まず、更新できるデータとして分離する
- アプリで使うゲームの画像は、リポジトリにもリリースにも入れない。初回起動時とデータ更新時に、不足分だけを U-tools から取得して `%LOCALAPPDATA%/UmaFactorPlanner/images` に置く(2026-11-29 ユーザー決定)
  - 1 件ずつ間隔を空けて取得し、403/429 で止める。中断・再開でき、画像が無くてもアプリは動く
- スキルの説明文などの文章はデータに含める(2026-11-29 ユーザー決定)
