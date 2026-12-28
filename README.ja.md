# ZenValidation 0.2.0 日本語ガイド

[English](README.md) · [導入手順](docs/getting-started.md) · [FluentValidation からの移行](docs/migrating-from-fluentvalidation.md) · [性能比較](#性能比較) · [ドキュメント索引](llms.txt)

ZenValidation は .NET 10 / .NET 11 向けの C# 入力検証ライブラリです。DTO、入れ子のオブジェクト、コレクションの検証規則を、モデルから独立したクラスに Fluent API で記述できます。FluentValidation からの移行を検討している場合や、Native AOT に対応したい場合にも使えます。

Roslyn の増分ソースジェネレーターが、ビルド時に `DefineRules` を C# の条件式に変換します。最初のエラーは検証結果の構造体に保持します。[測定したケース](docs/benchmarks-0.1.1.md)では、ウォームアップ後の正常入力とエラー 1 件の割り当ては **0 B** でした。`Lines[2].UnitPrice` のように添字を含むエラーも対象です。

単独で使う場合は `ZenValidation` だけを追加してください。メディエーター、Web フレームワーク、DI コンテナーを用意せずに、生成されたバリデーターを直接呼び出せます。
連携が必要なアプリにだけ、[Minimal API と Blazor](docs/blazor-aspnetcore.md)、[Zendiator の要求・通知](docs/zendiator.md)、[動的なトピック](docs/pubsub.md) 用のパッケージを追加します。

## インストール

C# 14 以降を使用します。バリデーターを定義するプロジェクトに `ZenValidation` を追加してください。ソースジェネレーターも同梱しています。

全 6 パッケージに `net10.0` と `net11.0` 用の DLL が含まれます。以下の例では .NET 11 を使います。.NET 10 で試す場合は `-f net11.0` を `-f net10.0` に変更してください。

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
| [ZenValidation.Zendiator](docs/zendiator.md) | Zendiator 2.1 の要求、静的な通知、ストリーム、応答 Union、ルート診断 |
| [ZenValidation.Zendiator.PubSub](docs/pubsub.md) | キー付きトピックを含む動的な Pub/Sub で、配信前にメッセージを 1 回検証 |

## Zendiator 2.1 と連携する

[共通の検証規則を定義するプロジェクト](docs/zendiator.md#reuse-a-standalone-validator)では `ZenValidation` だけを参照します。アプリ側では、使う機能に応じてパッケージを選びます。どちらを選んでも `ZenValidation` が一緒に入ります。

- **要求や静的な通知を検証する場合**は `ZenValidation.Zendiator` を追加し、`AddZenValidation()` と `AddZendiator()` を呼びます。マーカーインターフェイスでルールを適用するには `AddZendiator(c => c.AddModule<ZenValidationModule>())` を使います。
- **動的なトピックだけを使う場合**は `ZenValidation.Zendiator.PubSub` を追加し、`AddZendiatorPubSub()` でトピックを登録します。`TryPublish` や `PublishValidatedAsync` にバリデーターを渡せます。`Zendiator.PubSub` の依存関係で Zendiator 本体も入りますが、`ZenValidation.Zendiator` の追加や `AddZendiator()` の呼び出しは不要です。
- **両方を使う場合**は 2 つのパッケージを追加します。`UsePubSub()` で静的な通知を転送する場合、最初のハンドラーより前に検証するには通知に `[ValidateOrThrow]` を付けます。同じ入力をトピック側で再検証する必要はありません。

Zendiator 2.0 を使い続けるアプリでは `ZenValidation.Zendiator` 0.1.1 を使用してください。移行時は[更新手順](docs/zendiator.md#upgrade-from-zenvalidation-011)をご覧ください。

## 性能比較

0.2.0 の要求検証とトピック配信の測定値は [Zendiator 2.1.0 との連携ベンチマーク](docs/benchmarks-0.2.0.md)に掲載しています。以下は 0.1.1 の単独利用時の比較です。

7 実装で合否、エラー数、対象のプロパティパスが一致することを確認しました。[0.1.1 の全エラー取得の比較](docs/benchmarks-0.1.1.md)では、.NET 10 と .NET 11 の合計 108 比較すべてで、ZenValidation の実行時間が平均値と中央値の両方で最短でした。メモリ割り当ても全比較で最小または同率最小でした。

表は **平均時間 / 1 回あたりのマネージドメモリ割り当ての中央値** です。.NET 11.0.0、Release、Windows 11 x64、Intel Core Ultra 7 258V の高性能コア 4 基で測定しました。平坦なモデルの正常入力は 30 回、その他の入力は各 6 回プロセスを起動し、毎回ウォームアップ後に順序を交互に変えて 8 組ずつ測定しました。手書きの C# はエラーをリストに集めます。呼び出し側はエラー数を読み取ります。

| 入力とエラー件数 | ZenValidation 0.1.1 | 手書き C# | FluentValidation 12.2.0 | ValiCraft 1.0.49 | ZeroAlloc.Validation 3.2.0 | Immediate.Validations 3.10.0 | Microsoft.Extensions.Validation 11.0.1 |
| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| 平坦、正常 | 6.10 ns / 0 B | 6.18 ns / 0 B | 160.17 ns / 680 B | 7.89 ns / 0 B | 7.45 ns / 0 B | 42.99 ns / 240 B | 1,126.84 ns / 1,216 B |
| 平坦、1 件 | 7.11 ns / 0 B | 21.34 ns / 120 B | 829.57 ns / 2,936 B | 58.40 ns / 272 B | 34.89 ns / 56 B | 620.31 ns / 2,072 B | 711.89 ns / 1,760 B |
| 平坦、3 件 | 15.14 ns / 56 B | 19.79 ns / 120 B | 1,635.26 ns / 5,312 B | 90.20 ns / 488 B | 62.64 ns / 120 B | 1,311.67 ns / 3,888 B | 951.44 ns / 2,308 B |
| 3 明細、正常 | 8.53 ns / 0 B | 11.91 ns / 0 B | 1,270.58 ns / 3,608 B | 30.46 ns / 144 B | 13.26 ns / 0 B | 195.39 ns / 1,200 B | 2,088.28 ns / 6,740 B |
| 3 明細、1 件 | 9.49 ns / 0 B | 48.66 ns / 184 B | 2,087.44 ns / 5,864 B | 110.05 ns / 480 B | 70.79 ns / 120 B | 863.58 ns / 3,224 B | 2,361.11 ns / 7,068 B |
| 3 明細、4 件 | 18.02 ns / 72 B | 94.51 ns / 240 B | 4,200.15 ns / 10,944 B | 227.54 ns / 1,272 B | 127.71 ns / 272 B | 2,519.94 ns / 7,792 B | 2,786.94 ns / 8,080 B |
| 32 明細、正常 | 25.15 ns / 0 B | 34.11 ns / 0 B | 11,419.04 ns / 27,912 B | 192.36 ns / 1,536 B | 53.00 ns / 0 B | 1,372.40 ns / 8,160 B | 13,591.26 ns / 45,428 B |
| 32 明細、1 件 | 26.77 ns / 0 B | 72.14 ns / 184 B | 10,321.70 ns / 30,168 B | 262.73 ns / 1,872 B | 105.94 ns / 120 B | 2,015.02 ns / 10,184 B | 13,406.59 ns / 45,756 B |
| 32 明細、4 件 | 33.73 ns / 72 B | 96.34 ns / 248 B | 12,313.96 ns / 35,248 B | 383.34 ns / 2,672 B | 182.20 ns / 280 B | 3,524.16 ns / 14,760 B | 14,501.87 ns / 46,768 B |

[0.1.1 の .NET 10 / 11 測定結果](docs/benchmarks-0.1.1.md) · [.NET 11 の測定データ](docs/measurements/0.1.1/net11.tsv) · [ベンチマークの実装](benchmarks/ZenValidation.Benchmarks)

## ビルドとテスト

`global.json` で指定した SDK と .NET 10 ランタイムを用意し、リポジトリのルートで実行してください。

```sh
dotnet build ZenValidation.slnx -c Release
dotnet test --solution ZenValidation.slnx -c Release --no-build
dotnet pack ZenValidation.slnx -c Release --no-build -o artifacts/packages
```

[Native AOT サンプル](docs/getting-started.md#run-native-binaries) · [NuGet 公開手順](docs/releasing.md) · [問題を報告する](https://github.com/Htkym/zenvalidation/issues) · [MIT ライセンス](LICENSE)
