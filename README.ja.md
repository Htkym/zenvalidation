# ZenValidation 0.1.1 日本語ガイド

[English](README.md) · [導入手順](docs/getting-started.md) · [FluentValidation からの移行](docs/migrating-from-fluentvalidation.md) · [性能比較](#性能比較) · [ドキュメント索引](llms.txt)

ZenValidation は .NET 10 / .NET 11 向けの C# 入力検証ライブラリです。DTO、入れ子のオブジェクト、コレクションの検証規則を、モデルから独立したクラスに Fluent API で記述できます。FluentValidation からの移行を検討している場合や、Native AOT に対応したい場合にも使えます。

Roslyn の増分ソースジェネレーターが、ビルド時に `DefineRules` を C# の条件式に変換します。最初のエラーは検証結果の構造体に保持します。[測定したケース](docs/benchmarks-0.1.1.md)では、ウォームアップ後の正常入力とエラー 1 件の割り当ては **0 B** でした。`Lines[2].UnitPrice` のように添字を含むエラーも対象です。

単独で利用できるほか、[ASP.NET Core Minimal API と Blazor](docs/blazor-aspnetcore.md)、[Zendiator](docs/zendiator.md) とも連携できます。

## インストール

C# 14 以降を使用します。バリデーターを定義するプロジェクトに `ZenValidation` を追加してください。ソースジェネレーターも同梱しています。

全 5 パッケージに `net10.0` と `net11.0` 用の DLL が含まれます。以下の例では .NET 11 を使います。.NET 10 で試す場合は `-f net11.0` を `-f net10.0` に変更してください。

```sh
dotnet new console -n Orders -f net11.0
cd Orders
dotnet add package ZenValidation --version 0.1.1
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

| 入力とエラー件数 | ZenValidation 0.1.1 | 手書き C# | FluentValidation 12.2.0 | ValiCraft 1.0.49 | ZeroAlloc.Validation 3.2.0 | Immediate.Validations 3.10.0 | Microsoft.Extensions.Validation 11.0.1 |
| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| 平坦、正常 | 6.02 ns / 0 B | 5.27 ns / 0 B | 141.16 ns / 680 B | 6.84 ns / 0 B | 6.05 ns / 0 B | 38.08 ns / 240 B | 388.15 ns / 1,216 B |
| 平坦、1 件 | 7.29 ns / 0 B | 17.41 ns / 120 B | 835.68 ns / 2,936 B | 57.56 ns / 272 B | 31.94 ns / 56 B | 709.23 ns / 2,072 B | 690.05 ns / 1,680 B |
| 平坦、3 件 | 15.32 ns / 56 B | 21.73 ns / 120 B | 2,051.10 ns / 5,312 B | 101.20 ns / 488 B | 66.10 ns / 120 B | 1,502.62 ns / 3,888 B | 912.19 ns / 2,248 B |
| 3 明細、正常 | 10.54 ns / 0 B | 9.64 ns / 0 B | 1,184.06 ns / 3,608 B | 37.40 ns / 144 B | 12.58 ns / 0 B | 201.68 ns / 1,200 B | 2,163.19 ns / 6,600 B |
| 3 明細、1 件 | 11.09 ns / 0 B | 45.33 ns / 184 B | 2,152.36 ns / 5,864 B | 90.42 ns / 480 B | 63.16 ns / 120 B | 942.13 ns / 3,224 B | 2,250.65 ns / 6,928 B |
| 3 明細、4 件 | 17.72 ns / 72 B | 65.46 ns / 240 B | 3,684.18 ns / 10,944 B | 210.00 ns / 1,272 B | 130.92 ns / 272 B | 2,259.75 ns / 7,792 B | 2,803.84 ns / 7,960 B |
| 32 明細、正常 | 25.97 ns / 0 B | 31.82 ns / 0 B | 8,839.51 ns / 27,912 B | 176.34 ns / 1,536 B | 47.11 ns / 0 B | 1,256.01 ns / 8,160 B | 13,838.68 ns / 45,288 B |
| 32 明細、1 件 | 25.95 ns / 0 B | 66.54 ns / 184 B | 9,483.92 ns / 30,168 B | 252.99 ns / 1,872 B | 91.79 ns / 120 B | 1,973.31 ns / 10,184 B | 11,554.37 ns / 45,616 B |
| 32 明細、4 件 | 35.44 ns / 72 B | 91.15 ns / 248 B | 13,019.13 ns / 35,248 B | 395.70 ns / 2,672 B | 162.66 ns / 280 B | 3,522.56 ns / 14,760 B | 13,648.18 ns / 46,648 B |

[0.1.1 の .NET 10 / 11 測定結果](docs/benchmarks-0.1.1.md) · [.NET 11 の測定データ](docs/measurements/0.1.1/net11.tsv) · [ベンチマークの実装](benchmarks/ZenValidation.Benchmarks)

## ビルドとテスト

`global.json` で指定した SDK と .NET 10 ランタイムを用意し、リポジトリのルートで実行してください。

```sh
dotnet build ZenValidation.slnx -c Release
dotnet test --solution ZenValidation.slnx -c Release --no-build
dotnet pack ZenValidation.slnx -c Release --no-build -o artifacts/packages
```

[Native AOT サンプル](docs/getting-started.md#run-native-binaries) · [NuGet 公開手順](docs/releasing.md) · [問題を報告する](https://github.com/Htkym/zenvalidation/issues) · [MIT ライセンス](LICENSE)
