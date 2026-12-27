# ZenValidation

[English](README.md) · [導入手順](docs/getting-started.md) · [規則一覧](docs/rules.md) · [性能測定](docs/benchmarks.md)

ZenValidation は、C# で記述した検証規則をビルド時に条件式へ変換します。規則はモデルとは別の `partial` クラスに定義します。外部サービスが必要な場合は、コンストラクターで受け取れます。

コアは .NET 10 と 11 で動作します。C# 14 以降を使ってください。`ZenValidation` パッケージにソースジェネレーターが含まれています。`unsafe` の有効化は不要です。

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

この例では、2行目の数量が0なので `Lines[1].Quantity POSITIVE` と表示されます。検証結果は最初のエラーを構造体の中に保持し、`PropertyPath` を読み出したときに添字付きの文字列を作ります。

| 目的 | 呼び出す API |
| --- | --- |
| 合否だけを判定する | `OrderValidator.IsValid(order)` |
| 最初のエラーで止める | `OrderValidator.ValidateFirst(order)` |
| 全エラーを取得する | `OrderValidator.Validate(order)` |
| 用意した領域にトークンを書き込む | `OrderValidator.ValidateTokens(order, destination)` |
| 変更した項目と依存先を再検証する | `ValidationSession<Order>.ValidateFieldChanged` |
| 外部サービスに非同期で問い合わせる | `IAsyncValidator<Order>.ValidateAsync` |

x64 では、結果の構造体は24バイトです。初期化後の組み込み規則の検証では、正常時とエラー1件のときのヒープ割り当ては0バイト、3件で56バイト、4件で72バイトです。動的メッセージや3段以上の添字がある場合は追加の領域を使います。[測定結果](docs/benchmarks.md)に、入力条件や測定値のばらつきも掲載しています。

## パッケージ

| パッケージ | 用途 |
| --- | --- |
| `ZenValidation.Abstractions` | 外部パッケージに依存しないインターフェイス、規則の定義、結果型、スキーマ |
| `ZenValidation` | ソース生成、組み込み規則、DI 登録、差分検証 |
| [`ZenValidation.Zendiator`](docs/zendiator.md) | メッセージの検証、応答の Union、検証漏れの診断。動的配信には Zendiator 2.1 が必要です。 |
| [`ZenValidation.Blazor`](docs/blazor-aspnetcore.md) | `EditContext` と連携したフォーム検証 |
| [`ZenValidation.AspNetCore`](docs/blazor-aspnetcore.md) | Minimal API の入力検証と OpenAPI への制約の反映 |

利用側のプロジェクトをビルドすると、`obj/ZenValidationPlan.md` で検証対象と依存先を確認できます。未対応の構文や検証漏れについては[診断一覧](docs/diagnostics.md)を参照してください。

## ソースからのビルド

`global.json` で指定した SDK と .NET 10 ランタイムを使います。通常のビルドでは公開版の Zendiator 2.0.0 を参照します。動的配信を試す場合は、[ローカル版 2.1 の準備手順](docs/zendiator.md)を先に実行してください。

```sh
dotnet build ZenValidation.slnx -c Release
dotnet test --solution ZenValidation.slnx -c Release --no-build
dotnet pack ZenValidation.slnx -c Release --no-build -o artifacts/packages
```

[MIT ライセンス](LICENSE)
