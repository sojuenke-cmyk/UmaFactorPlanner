# UmaTrainingPlanner

『ウマ娘 プリティーダービー』の育成をサポートする Windows デスクトップアプリ(育成プランナー)。v1.4.0 までの名前は UmaFactorPlanner(因子周回プランナー)。

- GitHub の旧リポジトリ名 `UmaFactorPlanner` で新しいリポジトリを作らない。公開済みのアプリのデータ更新が、旧 URL からの転送に頼っているため
- 保存先は `AppDataFolder` が決め、前の名前のフォルダーを引き継ぐ

## 環境

| 項目 | 内容 |
| --- | --- |
| OS | Windows 11 |
| SDK | .NET SDK 11.0.100(`global.json` で固定、`rollForward: latestFeature`) |
| 言語 | C#(`LangVersion: latest`、.NET 11 SDK の既定)、Nullable 有効、警告はエラー扱い |
| UI | WPF(`net11.0-windows10.0.22621.0`。ゲームのウィンドウを撮る Windows の API を使うため) |
| MVVM | CommunityToolkit.Mvvm 8.4.2 |
| DI・起動 | Microsoft.Extensions.Hosting 11.0.0 |
| テスト | xUnit 2.9.3 |
| ソリューション | `UmaTrainingPlanner.slnx` |
| Git | 既定ブランチ `main` |

## コマンド

```powershell
dotnet build UmaTrainingPlanner.slnx
dotnet test UmaTrainingPlanner.slnx
dotnet run --project src/UmaTrainingPlanner
```

## 構成

- `src/UmaTrainingPlanner` : WPF アプリ。`Views/`、`ViewModels/`、`Services/`(WPF を使うサービス)、`App.xaml.cs`(DI の構成)
- `src/UmaTrainingPlanner.Core` : Model とドメインロジック。`net11.0` で、WPF に依存しない
  - `Racing/` : コース、計算式、発動位置、シミュレーター
  - `Skills/` : スキル、条件式の解析、ID による紐付け
  - `Evaluation/` : コースでの発動判定と、スキルのバ身評価
  - `Cards/` : 育成ウマ娘とサポートカード、育成イベント
  - `Scenarios/` : 育成シナリオで取れるスキル。本育成で選べるのは `selectable` のものだけ、因子周回ではすべて(新シナリオが出たら `Data/scenarios.json` に足して切り替える)
  - `Decks/` : 編成で取れるスキル(択一の判定)、サポートカードの点数、編成のカバー
  - `Training/` : トレーニングの上昇量、サポートカードの性能(凸数と固有効果)、駿大祭の効果。シナリオ独自の効果に対応しているのは駿大祭だけ
  - `Planning/` : 計画、狙うスキルの選び方、保存
  - `Succession/` : 設計図、適性・遺伝子・相性の計算
  - `Images/` : 不足画像の取得
  - `Importing/` : 因子の画像の読み取り。白因子の名前はスキルのデータと `Data/BuiltIn/factor-names.json`(レースやシナリオなどの因子。増えたら足す)から作る
  - `Updates/` : データだけのリリースの取得と検証(`DataPackage.SupportedFormat` がアプリの読めるデータの形式)
  - `Data/` : コース・係数表・スキル・カード・シナリオ(トレーニングの上昇量を含む)・相性・画像の取得元の JSON(埋め込みリソース)。数値の変更はここで行う
    - JSON は 2 スペースで整形する。値だけの配列は 120 桁まで 1 行にする。1 要素 1 行に詰めた形にしない
- `tests/UmaTrainingPlanner.Tests` : Core と ViewModel のテスト
- `tools/New-DataPackage.ps1` : データだけのリリースの zip と manifest を作る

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

- 版は `src/UmaTrainingPlanner/UmaTrainingPlanner.csproj` の `Version`。README の zip の名前も合わせる
- win-x64 の自己完結で発行し(単一ファイルにすると、WPF の DirectWriteForwarder を読み込めず起動しない)、`LICENSE` と同梱ライブラリのライセンス表記を入れた zip にする。zip を展開して起動を確かめ、SHA-256 をリリースに書く

### データだけのリリース

- コードの変更が要らないデータの更新(カード・スキル・イベントの追加など)は、アプリの版を上げずに、データだけをリリースする。アプリは起動時に GitHub の Releases を確かめて取得し、再起動で反映する
- 手順: データを更新し、`Data/data-package.json` の `version` を上げる(日付 `yyyy-MM-dd`、同じ日の 2 回目以降は `.2` のように付ける)→ テスト → コミットとプッシュ → `./tools/New-DataPackage.ps1 -OutputDirectory <出力先>` → タグ `data-<版>` で `gh release create data-<版> <出力先>/data.zip <出力先>/data-manifest.json --latest=false` を作る(`--latest=false` を忘れると、README の最新版へのリンクがデータのリリースを指す)
- 公開済みのアプリ(`SupportedFormat` が同じもの)で読めて、計算も正しいデータだけを出す。main にリリースしていないコードの変更があり、データがそれに頼るときは、アプリのリリースにする
- アプリのリリースでも、データを変えたら `version` を上げる。上げないと、それより新しい版の取得済みデータを持つ人には、取得済みのほうが使われる
- 公開済みのアプリが同じデータを使い続けられるよう、なるべく形式を上げずに済む形にする。既存の JSON への項目の追加は、古いアプリが無視するので形式を上げなくてよい。ファイルの増減は、古いアプリが受け取らなくなる(一覧が完全に同じものだけを使う)
- 計算と合わせて変えるもの(トレーニングの決まりなど)は `Data/BuiltIn/` に置く。データのリリースには入らず、アプリのリリースで変える
- 上のようにできず、データの形(既存の項目や意味)を変えたら `DataPackage.SupportedFormat` と `data-package.json` の `format` を両方上げる。古いアプリは新しい形式のデータを取得しない
- データのリリースは消さない。古いアプリが、その形式で最も新しいデータを探すため

## README と LICENSE

- 機能・必要な環境・ビルド手順・構成が変わったら、同じ作業の中で `README.md` を更新する
- `LICENSE` は MIT。著作権表示の年や、依存ライブラリ・同梱データの追加で表記が必要になったら更新する。ライセンスの種類はユーザーの指示なしに変えない

## ゲーム仕様の扱い

- 計算式の明確な不具合は実装時に修正し、テストを付ける
- 非公式の検証値はコードに埋め込まず、更新できるデータとして分離する
- アプリで使うゲームの画像は、リポジトリにもリリースにも入れない。初回起動時とデータ更新時に、不足分だけを U-tools から取得して `%LOCALAPPDATA%/UmaTrainingPlanner/images` に置く(2026-11-29 ユーザー決定)
  - 1 件ずつ間隔を空けて取得し、403/429 で止める。中断・再開でき、画像が無くてもアプリは動く
- スキルの説明文などの文章はデータに含める(2026-11-29 ユーザー決定)
