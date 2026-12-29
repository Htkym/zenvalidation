# ZenValidation 0.3.0 日本語ガイド

[English](README.md) · [導入手順](docs/getting-started.md) · [FluentValidation からの移行](docs/migrating-from-fluentvalidation.md) · [性能比較](#性能比較) · [ドキュメント索引](llms.txt)

注文を受け付けるエンドポイントで `OrderValidator.Validate(order)` を直接呼び出せます。Roslyn のソースジェネレーターが検証規則を型付きの C# コードに変換します。単独で使う場合は DI コンテナーが不要です。.NET 10 と .NET 11 の Native AOT に対応しています。

- **関連する項目も再検証します。** 終了日が開始日に依存する場合は、開始日の編集時に両方を検証します。生成された `GetAffectedMask` が依存関係を追跡し、[`ValidationSession<T>`](docs/rules.md#revalidate-a-form) が古い非同期処理の結果による上書きを防ぎます。
- **入力の制約を OpenAPI に反映します。** [ASP.NET Core との連携](docs/blazor-aspnetcore.md)では、生成済みの情報から必須項目、要素数、正規表現を取得します。バリデーターをリフレクションで調べる必要はありません。`Matches` に `[GeneratedRegex]` のメソッドを渡すと、そのパターンも使えます。
- **ビルド時に呼び出しの誤りを見つけます。** 非同期の規則を持つバリデーターを同期 API から呼ぶと `ZVAL0006` が出ます。[エディターの修正機能](docs/diagnostics.md#install-editor-fixes)を追加すると、宣言の修正や FluentValidation の定型的な規則の移行ができます。

最初のエラーは結果の構造体に保持します。[注文の検証](#性能比較)では、入力が正常な場合もエラーが 1 件の場合も、ウォームアップ後に結果を取得する際の割り当ては **0 B** でした。警告と情報メッセージしかない場合、`ToDictionary()` は空の辞書を再利用します。添字付きのパスを文字列に変換したり、エラーを含む辞書を作成したりすると、メモリの割り当てが発生します。

## インストール

C# 14 以降を使用します。バリデーターを定義するプロジェクトに `ZenValidation` を追加してください。ソースジェネレーターも同梱しています。

実行時に使う 6 パッケージに `net10.0` と `net11.0` 用の DLL が含まれます。以下の例では .NET 11 を使います。.NET 10 で試す場合は `-f net11.0` を `-f net10.0` に変更してください。

```sh
dotnet new console -n Orders -f net11.0
cd Orders
dotnet add package ZenValidation
```

このコマンドで公開済みの最新安定版が入ります。手元のソースを試す場合は[ローカルの NuGet フィードを作成](docs/getting-started.md#build-a-local-nuget-feed)してください。

## 注文明細の入力を検証する

`Program.cs` を次のコードに置き換え、`dotnet run` を実行します。2 行目の明細の数量を 0 にしています。

```csharp
using ZenValidation;

var order = new Order("Ada", [new(2), new(0)]);
var result = OrderValidator.Validate(order);
foreach (var error in result)
    Console.WriteLine($"{error.PropertyPath} {error.ErrorCode}");

public record Order(string Customer, Line[] Lines);
public record Line(int Quantity);

[ZenValidator]
public sealed partial class OrderValidator : Validator<Order>
{
    protected override void DefineRules(RuleBuilder<Order> rules)
    {
        rules.For(x => x.Customer).NotEmpty().MaxLength(32);
        rules.For(x => x.Lines).NotEmpty().ForEach<Line>(line =>
            line.For(x => x.Quantity).GreaterThan(0).WithErrorCode("POSITIVE"));
    }
}
```

`Lines[1].Quantity POSITIVE` と表示されます。`new(0)` を `new(1)` に変えると検証に成功します。
添字付きのパスは `PropertyPath` の読み取り時に組み立てます。エラーの種類を判別するだけなら `ErrorCode` で十分です。

## 用途別の API

| 目的 | API |
| --- | --- |
| 合否だけを判定する | [`OrderValidator.IsValid(order)`](docs/getting-started.md#choose-a-return-type) |
| 最初のエラーで処理を止める | [`OrderValidator.ValidateFirst(order)`](docs/getting-started.md#choose-a-return-type) |
| すべてのエラーと対象パスを取得する | [`OrderValidator.Validate(order)`](docs/getting-started.md#choose-a-return-type) |
| 用意した `Span<ValidationToken>` に失敗を書き込む | [`OrderValidator.ValidateTokens(order, destination)`](docs/getting-started.md#choose-a-return-type) |
| データベースや外部サービスに問い合わせる | [`MustAsync` と `IAsyncValidator<T>.ValidateAsync`](docs/rules.md#await-external-checks) |
| 編集した項目と、その値に依存する項目を再検証する | [`ValidationSession<T>.ValidateFieldChanged`](docs/rules.md#revalidate-a-form) |
| DI コンテナーに登録する | [`services.AddZenValidation()`](docs/getting-started.md#register-validators) |

条件分岐、ルールセット、カスケード、子バリデーター、メッセージの指定方法は[検証規則の一覧](docs/rules.md)にまとめています。
ビルド時に `-p:ZenValidationEmitPlan=true` を指定すると、各規則が参照する項目を [`obj/ZenValidationPlan.md`](docs/getting-started.md#inspect-the-validation-plan) で確認できます。ビルドエラーやメッセージの検証漏れについては[診断一覧](docs/diagnostics.md)をご覧ください。

## NuGet パッケージ

| パッケージ | 用途 |
| --- | --- |
| [ZenValidation](src/ZenValidation/README.md) | バリデーターの定義、ソース生成、DI 登録 |
| [ZenValidation.Abstractions](src/ZenValidation.Abstractions/README.md) | DI に依存せずに検証結果やインターフェイスを共有するライブラリ |
| [ZenValidation.AspNetCore](src/ZenValidation.AspNetCore/README.md) | Minimal API のエンドポイントフィルター、HTTP 400 応答、OpenAPI スキーマ |
| [ZenValidation.Blazor](src/ZenValidation.Blazor/README.md) | `EditForm` と `EditContext` の差分検証、非同期規則の適用 |
| [ZenValidation.Zendiator](docs/zendiator.md) | Zendiator 2.2 の要求、静的な通知、ストリーム、応答 Union、ルート診断 |
| [ZenValidation.Zendiator.PubSub](docs/pubsub.md) | キー付きトピックを含む動的な Pub/Sub で、配信前にメッセージを 1 回検証 |
| [ZenValidation.CodeFixes](src/ZenValidation.CodeFixes/README.md) | 宣言、正規表現、検証属性、移行用のコード修正。`PrivateAssets="all"` を指定 |

## Zendiator 2.2 と連携する

[共通の検証規則を定義するプロジェクト](docs/zendiator.md#reuse-a-standalone-validator)では `ZenValidation` だけを参照します。アプリ側では使う機能に応じてパッケージを選んでください。どちらも `ZenValidation` を依存関係に含みます。

- **要求や静的な通知を検証する場合**は `ZenValidation.Zendiator` を追加し、`AddZenValidation()` と `AddZendiator()` を呼びます。マーカーインターフェイスでルールを適用するには `AddZendiator(c => c.AddModule<ZenValidationModule>())` を使います。
- **動的なトピックだけを使う場合**は `ZenValidation.Zendiator.PubSub` を追加し、`AddZendiatorPubSub()` でトピックを登録します。`TryPublish` や `PublishValidatedAsync` にバリデーターを渡せます。`Zendiator.PubSub` の依存関係で Zendiator 本体も入りますが、`ZenValidation.Zendiator` の追加や `AddZendiator()` の呼び出しは不要です。
- **両方を使う場合**は 2 つのパッケージを追加します。`UsePubSub()` で静的な通知を転送する場合、最初のハンドラーより前に検証するには通知に `[ValidateOrThrow]` を付けます。同じ入力をトピック側で再検証する必要はありません。

0.2.0 から移行する場合は[更新手順](docs/zendiator.md#upgrade-from-zenvalidation-020)をご覧ください。

## 使い分けと対象外の機能

その場で一度だけ使う単純な判定には、直接条件式を書けます。エラーパスや項目間の依存関係を扱う場合、複数のエンドポイントで同じ規則を使う場合に ZenValidation が役立ちます。

`DefineRules` 内の分岐や繰り返しには `When`、`RuleSet`、`ForEach` を使います。未対応の文は `ZVAL0002` で検出します。ZenValidation は実行時に式木を解釈しません。全バリデーターを一括で設定するオプションもありません。多言語対応にはアプリ側でエラーコードに応じたメッセージを用意してください。OpenAPI に反映した正規表現は、クライアント側でも利用できるか確認してください。

## 性能比較

9 種類の注文を使い、各実装の合否、エラー数、プロパティパスが一致することを確認しました。どの実装もすべてのエラーを集め、呼び出し側は件数を読み取ります。手書きの C# ではエラーをリストに格納します。

表の各セルには、1 回あたりの平均時間とマネージドメモリの割り当て量の中央値を示しています。比較対象は手書きの C# と 5 つのライブラリです。両ランタイムを合わせた 108 通りの比較すべてで、ZenValidation は処理時間が平均・中央値ともに最短で、割り当て量も同率を含めて最小でした。

測定環境は Windows 11 x64、Intel Core Ultra 7 258V の論理 CPU 0〜3、Release ビルドです。入力ごとにプロセスを 6 回起動し、平坦なモデルの正常入力だけは 30 回に増やしました。各プロセスでウォームアップを済ませてから実行順を交互に入れ替え、8 ペアずつ測定しています。

### .NET 10.0.16

| 入力とエラー件数 | ZenValidation 0.3.0 | 手書き C# | FluentValidation 12.2.0 | ValiCraft 1.0.49 | ZeroAlloc.Validation 3.2.0 | Immediate.Validations 3.10.0 | Microsoft.Extensions.Validation 10.0.16 |
| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| 平坦、正常 | 4.59 ns / 0 B | 4.92 ns / 0 B | 128.40 ns / 680 B | 6.30 ns / 0 B | 5.76 ns / 0 B | 34.31 ns / 240 B | 423.78 ns / 792 B |
| 平坦、1 件 | 5.23 ns / 0 B | 15.19 ns / 120 B | 668.22 ns / 2,952 B | 45.09 ns / 272 B | 26.85 ns / 56 B | 545.57 ns / 2,080 B | 576.34 ns / 1,232 B |
| 平坦、3 件 | 12.44 ns / 56 B | 18.08 ns / 120 B | 1,399.20 ns / 5,360 B | 70.05 ns / 488 B | 53.85 ns / 120 B | 1,137.81 ns / 3,912 B | 775.15 ns / 1,592 B |
| 3 明細、正常 | 7.49 ns / 0 B | 8.52 ns / 0 B | 1,052.56 ns / 3,608 B | 24.90 ns / 144 B | 10.75 ns / 0 B | 156.97 ns / 1,200 B | 2,016.38 ns / 4,956 B |
| 3 明細、1 件 | 8.33 ns / 0 B | 38.27 ns / 184 B | 1,754.30 ns / 5,880 B | 83.78 ns / 480 B | 57.11 ns / 120 B | 764.70 ns / 3,232 B | 2,224.79 ns / 5,396 B |
| 3 明細、4 件 | 14.88 ns / 72 B | 57.78 ns / 240 B | 3,317.52 ns / 11,008 B | 175.99 ns / 1,272 B | 115.13 ns / 272 B | 2,153.18 ns / 7,824 B | 2,667.59 ns / 6,116 B |
| 32 明細、正常 | 20.24 ns / 0 B | 24.81 ns / 0 B | 7,501.81 ns / 27,912 B | 145.08 ns / 1,536 B | 35.98 ns / 0 B | 1,036.53 ns / 8,160 B | 12,868.85 ns / 36,568 B |
| 32 明細、1 件 | 23.22 ns / 0 B | 55.73 ns / 184 B | 8,458.45 ns / 30,184 B | 226.51 ns / 1,872 B | 81.57 ns / 120 B | 1,681.56 ns / 10,192 B | 13,334.58 ns / 37,008 B |
| 32 明細、4 件 | 26.99 ns / 72 B | 74.09 ns / 248 B | 9,858.50 ns / 35,312 B | 307.29 ns / 2,672 B | 143.32 ns / 280 B | 3,031.60 ns / 14,792 B | 13,566.41 ns / 37,728 B |

### .NET 11.0.1

| 入力とエラー件数 | ZenValidation 0.3.0 | 手書き C# | FluentValidation 12.2.0 | ValiCraft 1.0.49 | ZeroAlloc.Validation 3.2.0 | Immediate.Validations 3.10.0 | Microsoft.Extensions.Validation 11.0.1 |
| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| 平坦、正常 | 4.46 ns / 0 B | 4.81 ns / 0 B | 124.19 ns / 680 B | 6.25 ns / 0 B | 5.59 ns / 0 B | 32.71 ns / 240 B | 342.31 ns / 1,296 B |
| 平坦、1 件 | 5.27 ns / 0 B | 14.95 ns / 120 B | 663.23 ns / 2,936 B | 47.24 ns / 272 B | 27.65 ns / 56 B | 527.81 ns / 2,072 B | 519.93 ns / 1,760 B |
| 平坦、3 件 | 12.40 ns / 56 B | 17.62 ns / 120 B | 1,371.20 ns / 5,312 B | 69.65 ns / 488 B | 51.04 ns / 120 B | 1,070.69 ns / 3,888 B | 760.99 ns / 2,308 B |
| 3 明細、正常 | 7.36 ns / 0 B | 9.00 ns / 0 B | 1,029.92 ns / 3,608 B | 25.41 ns / 144 B | 10.57 ns / 0 B | 159.68 ns / 1,200 B | 1,657.69 ns / 6,800 B |
| 3 明細、1 件 | 7.91 ns / 0 B | 36.24 ns / 184 B | 1,700.43 ns / 5,864 B | 82.30 ns / 480 B | 54.68 ns / 120 B | 694.26 ns / 3,224 B | 1,851.90 ns / 7,128 B |
| 3 明細、4 件 | 13.77 ns / 72 B | 57.03 ns / 240 B | 3,154.32 ns / 10,944 B | 171.11 ns / 1,272 B | 106.74 ns / 272 B | 1,952.62 ns / 7,792 B | 2,328.43 ns / 8,140 B |
| 32 明細、正常 | 19.57 ns / 0 B | 26.87 ns / 0 B | 7,430.89 ns / 27,912 B | 150.08 ns / 1,536 B | 37.80 ns / 0 B | 1,011.32 ns / 8,160 B | 10,288.19 ns / 46,068 B |
| 32 明細、1 件 | 21.82 ns / 0 B | 55.48 ns / 184 B | 8,155.91 ns / 30,168 B | 223.01 ns / 1,872 B | 81.29 ns / 120 B | 1,585.01 ns / 10,184 B | 10,609.55 ns / 46,396 B |
| 32 明細、4 件 | 26.42 ns / 72 B | 75.90 ns / 248 B | 9,941.67 ns / 35,248 B | 317.98 ns / 2,672 B | 139.07 ns / 280 B | 2,886.69 ns / 14,760 B | 11,344.03 ns / 47,408 B |

[測定条件と Zendiator 2.2 の連携結果](docs/benchmarks-0.3.0.md) · [.NET 10](docs/measurements/0.3.0/net10.tsv) · [.NET 11](docs/measurements/0.3.0/net11.tsv) · [計測コード](benchmarks/ZenValidation.Benchmarks)

## ビルドとテスト

`global.json` で指定した SDK と .NET 10 ランタイムを用意し、リポジトリのルートで実行してください。

```sh
dotnet build ZenValidation.slnx -c Release
dotnet test --solution ZenValidation.slnx -c Release --no-build
dotnet pack ZenValidation.slnx -c Release --no-build -o artifacts/packages
```

[Native AOT サンプル](docs/getting-started.md#run-native-binaries) · [NuGet 公開手順](docs/releasing.md) · [問題を報告する](https://github.com/Htkym/zenvalidation/issues) · [MIT ライセンス](LICENSE)
