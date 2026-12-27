# ZenValidation 0.1.0 日本語ガイド

[English](README.md) · [導入手順](docs/getting-started.md) · [FluentValidation からの移行](docs/migrating-from-fluentvalidation.md) · [性能比較](#性能比較) · [ドキュメント索引](llms.txt)

ZenValidation は .NET 10 / .NET 11 向けの C# 入力検証ライブラリです。DTO、入れ子のオブジェクト、コレクションの検証規則を、モデルから独立したクラスに Fluent API で記述できます。FluentValidation からの移行を検討している場合や、Native AOT に対応したい場合にも使えます。

Roslyn の増分ソースジェネレーターが、ビルド時に `DefineRules` を C# の条件式に変換します。最初のエラーは検証結果の構造体に保持します。[測定したケース](docs/benchmarks.md)では、ウォームアップ後の正常入力とエラー 1 件の割り当ては **0 B** でした。`Lines[2].UnitPrice` のように添字を含むエラーも対象です。

単独で利用できるほか、[ASP.NET Core Minimal API と Blazor](docs/blazor-aspnetcore.md)、[Zendiator](docs/zendiator.md) とも連携できます。

## インストール

C# 14 以降を使用します。バリデーターを定義するプロジェクトに `ZenValidation` を追加してください。ソースジェネレーターも同梱しています。

以下のコマンドは 0.1.0 を取得できる NuGet ソースがある場合に使えます。公開前に試すには、[ローカルフィードの作成手順](docs/getting-started.md#build-a-local-nuget-feed)をご覧ください。

```sh
dotnet new console -n Orders -f net10.0
cd Orders
dotnet add package ZenValidation --version 0.1.0
```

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
添字付きのパスは `PropertyPath` を読み取るときに組み立てます。エラーの種類を判別するだけなら `ErrorCode` を使えます。

## 用途別の API

| 目的 | API |
| --- | --- |
| 合否だけを判定する | [`OrderValidator.IsValid(order)`](docs/getting-started.md#choose-a-return-type) |
| 最初のエラーで処理を止める | [`OrderValidator.ValidateFirst(order)`](docs/getting-started.md#choose-a-return-type) |
| すべてのエラーと対象パスを取得する | [`OrderValidator.Validate(order)`](docs/getting-started.md#choose-a-return-type) |
| 用意した `Span<ValidationToken>` に失敗を書き込む | [`OrderValidator.ValidateTokens(order, destination)`](docs/getting-started.md#choose-a-return-type) |
| データベースや外部サービスに問い合わせる | [`MustAsync` と `IAsyncValidator<T>.ValidateAsync`](docs/rules.md#await-external-checks) |
| 編集した項目と依存先を再検証する | [`ValidationSession<T>.ValidateFieldChanged`](docs/rules.md#revalidate-a-form) |
| DI コンテナーに登録する | [`services.AddZenValidation()`](docs/getting-started.md#register-validators) |

条件分岐、ルールセット、カスケード、子バリデーター、メッセージの指定方法は[検証規則の一覧](docs/rules.md)にまとめています。
規則が参照する項目は `obj/ZenValidationPlan.md` で確認できます。ビルドエラーやメッセージの検証漏れについては[診断一覧](docs/diagnostics.md)をご覧ください。

## NuGet パッケージ

| パッケージ | 用途 |
| --- | --- |
| [ZenValidation](src/ZenValidation/README.md) | バリデーターの定義、ソース生成、DI 登録 |
| [ZenValidation.Abstractions](src/ZenValidation.Abstractions/README.md) | DI に依存せずに検証結果やインターフェイスを共有するライブラリ |
| [ZenValidation.AspNetCore](src/ZenValidation.AspNetCore/README.md) | Minimal API のエンドポイントフィルター、HTTP 400 応答、OpenAPI スキーマ |
| [ZenValidation.Blazor](src/ZenValidation.Blazor/README.md) | `EditForm` と `EditContext` の差分検証、非同期規則の適用 |
| [ZenValidation.Zendiator](src/ZenValidation.Zendiator/README.md) | CQRS の要求検証、応答 Union、ルート診断 |

初期状態では Zendiator 2.0.0 を参照します。動的 Pub/Sub を使う場合は[開発版 2.1 の準備手順](docs/zendiator.md#build-against-a-local-zendiator-snapshot)をご覧ください。

## 性能比較

各セルは全件検証 1 回あたりの**平均実行時間 / マネージドヒープの割り当て量**です。手書き C# は失敗時にリストへエラーを追加します。7 実装で合否、エラー件数、対象のプロパティパスが一致することを確認しました。

.NET 11.0.0、Release、Windows 11 x64、Intel Core Ultra 7 258V の高性能コア 4 基を使用しました。ウォームアップ後に実行順を交互に入れ替えて各 8 ペアを測り、呼び出し側でエラー件数を読み取りました。

| 入力とエラー件数 | ZenValidation 0.1.0 | 手書き C# | FluentValidation 12.2.0 | ValiCraft 1.0.49 | ZeroAlloc.Validation 3.2.0 | Immediate.Validations 3.10.0 | Microsoft.Extensions.Validation 11.0.1 |
| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| 平坦、正常 | 5.71 ns / 0 B | 4.52 ns / 0 B | 124.89 ns / 680 B | 6.40 ns / 0 B | 6.05 ns / 0 B | 38.81 ns / 240 B | 416.61 ns / 1,216 B |
| 平坦、1 件 | 6.09 ns / 0 B | 16.68 ns / 120 B | 719.38 ns / 2,936 B | 55.07 ns / 272 B | 29.07 ns / 56 B | 663.68 ns / 2,072 B | 548.15 ns / 1,680 B |
| 平坦、3 件 | 15.51 ns / 56 B | 20.05 ns / 120 B | 1,590.23 ns / 5,312 B | 87.05 ns / 488 B | 70.98 ns / 120 B | 1,529.47 ns / 3,888 B | 1,110.34 ns / 2,248 B |
| 3 明細、正常 | 9.47 ns / 0 B | 9.28 ns / 0 B | 1,177.27 ns / 3,608 B | 25.95 ns / 144 B | 9.56 ns / 0 B | 172.78 ns / 1,200 B | 1,781.23 ns / 6,600 B |
| 3 明細、1 件 | 10.58 ns / 0 B | 45.19 ns / 184 B | 1,979.96 ns / 5,864 B | 97.01 ns / 480 B | 60.81 ns / 120 B | 828.17 ns / 3,224 B | 2,193.81 ns / 6,928 B |
| 3 明細、4 件 | 17.43 ns / 72 B | 60.43 ns / 240 B | 3,827.82 ns / 10,944 B | 198.79 ns / 1,272 B | 136.79 ns / 272 B | 2,228.27 ns / 7,792 B | 2,621.88 ns / 7,960 B |
| 32 明細、正常 | 24.14 ns / 0 B | 28.96 ns / 0 B | 7,568.52 ns / 27,912 B | 166.06 ns / 1,536 B | 37.18 ns / 0 B | 1,128.08 ns / 8,160 B | 11,025.52 ns / 45,288 B |
| 32 明細、1 件 | 27.47 ns / 0 B | 69.71 ns / 184 B | 10,988.72 ns / 30,168 B | 295.37 ns / 1,872 B | 89.90 ns / 120 B | 1,909.43 ns / 10,184 B | 11,932.31 ns / 45,616 B |
| 32 明細、4 件 | 33.38 ns / 72 B | 91.05 ns / 248 B | 12,931.59 ns / 35,248 B | 371.88 ns / 2,672 B | 140.04 ns / 280 B | 2,995.52 ns / 14,760 B | 11,357.36 ns / 46,648 B |

[.NET 10 / 11 の中央値・四分位範囲・測定条件](docs/benchmarks.md) · [.NET 11 の測定データ](docs/measurements/net11.tsv) · [ベンチマークの実装](benchmarks/ZenValidation.Benchmarks)

## ビルドとテスト

`global.json` で指定した SDK と .NET 10 ランタイムを用意し、リポジトリのルートで実行してください。

```sh
dotnet build ZenValidation.slnx -c Release
dotnet test --solution ZenValidation.slnx -c Release --no-build
dotnet pack ZenValidation.slnx -c Release --no-build -o artifacts/packages
```

[Native AOT サンプル](docs/getting-started.md#run-native-binaries) · [NuGet 公開手順](docs/releasing.md) · [問題を報告する](https://github.com/Htkym/zenvalidation/issues) · [MIT ライセンス](LICENSE)
