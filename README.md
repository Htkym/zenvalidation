# ZenValidation 0.3.0 for .NET 10 and .NET 11

[日本語](README.ja.md) · [Getting started](docs/getting-started.md) · [Migrating from FluentValidation](docs/migrating-from-fluentvalidation.md) · [Benchmarks](#net-validation-benchmarks) · [Documentation index](llms.txt)

Call `OrderValidator.Validate(order)` in the endpoint that accepts the order. A Roslyn generator turns your rules into typed C# checks. Standalone validation needs no DI container. The same rules work with Native AOT on .NET 10 and 11.

- **Recheck dependent fields.** If the end date depends on the start date, editing the start date revalidates both. The generated `GetAffectedMask` tracks dependencies. [ValidationSession](docs/rules.md#revalidate-a-form) keeps a late asynchronous response from replacing newer results.
- **Publish matching OpenAPI constraints.** [ASP.NET Core](docs/blazor-aspnetcore.md) reads required fields, collection sizes and patterns from generated metadata without reflecting over validators. Pass a `[GeneratedRegex]` method to `Matches` to reuse its pattern.
- **Catch mistakes in the editor.** A synchronous call to an asynchronous validator produces `ZVAL0006`. [Optional code fixes](docs/diagnostics.md#install-editor-fixes) can repair declarations and convert supported FluentValidation constructor rules.

The result holds its first failure inline. In the [order benchmarks](#net-validation-benchmarks), collecting the result for valid inputs or a single failure allocated **0 B** after warmup. If the result contains only warnings or informational messages, `ToDictionary()` now returns a shared empty dictionary. Formatting an indexed path or creating a nonempty dictionary still allocates.

## Install

Use C# 14 or later. Add `ZenValidation` to the project that declares validators. The package includes the source generator.

All six runtime packages include `net10.0` and `net11.0` assemblies. The example uses .NET 11. For .NET 10, change `-f net11.0` to `-f net10.0`.

```sh
dotnet new console -n Orders -f net11.0
cd Orders
dotnet add package ZenValidation
```

These commands install the latest stable package. To try this checkout, [build a local NuGet feed](docs/getting-started.md#build-a-local-nuget-feed).

## Validate a collection in C#

Replace `Program.cs` with the following example and run `dotnet run`. The second line has a quantity of zero.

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

The program prints `Lines[1].Quantity POSITIVE`. Change `new(0)` to `new(1)` to make the order valid.
Reading `PropertyPath` formats the index. Use `ErrorCode` to identify a failure without formatting its path or message.

## Which validation API should I use?

| Goal | API |
| --- | --- |
| Check validity without collecting errors | [`OrderValidator.IsValid(order)`](docs/getting-started.md#choose-a-return-type) |
| Stop at the first error | [`OrderValidator.ValidateFirst(order)`](docs/getting-started.md#choose-a-return-type) |
| Return every error and property path | [`OrderValidator.Validate(order)`](docs/getting-started.md#choose-a-return-type) |
| Write failures into a reusable `Span<ValidationToken>` | [`OrderValidator.ValidateTokens(order, destination)`](docs/getting-started.md#choose-a-return-type) |
| Check a database or remote service | [`MustAsync` and `IAsyncValidator<T>.ValidateAsync`](docs/rules.md#await-external-checks) |
| Recheck dependent fields after an edit | [`ValidationSession<T>.ValidateFieldChanged`](docs/rules.md#revalidate-a-form) |
| Use dependency injection | [`services.AddZenValidation()`](docs/getting-started.md#register-validators) |

See the [rule reference](docs/rules.md) for conditions, rule sets, cascade modes, child validators and custom messages.
Build with `-p:ZenValidationEmitPlan=true` to list the fields each rule reads in [`obj/ZenValidationPlan.md`](docs/getting-started.md#inspect-the-validation-plan). The [diagnostic reference](docs/diagnostics.md) explains build errors and missing validation on message routes.

## NuGet packages

| Package | Where to use it |
| --- | --- |
| [ZenValidation](src/ZenValidation/README.md) | Applications and libraries that define validators or register them with DI |
| [ZenValidation.Abstractions](src/ZenValidation.Abstractions/README.md) | Shared contracts that consume validation results without a runtime dependency on DI |
| [ZenValidation.AspNetCore](src/ZenValidation.AspNetCore/README.md) | Minimal API endpoint filters, HTTP 400 validation problems and OpenAPI schemas |
| [ZenValidation.Blazor](src/ZenValidation.Blazor/README.md) | Interactive `EditForm` and `EditContext` validation with asynchronous rules |
| [ZenValidation.Zendiator](docs/zendiator.md) | Zendiator 2.2 requests, static notifications, streams, response unions and route diagnostics |
| [ZenValidation.Zendiator.PubSub](docs/pubsub.md) | Validate once before publishing to dynamic topics, including keyed topics |
| [ZenValidation.CodeFixes](src/ZenValidation.CodeFixes/README.md) | Optional Roslyn actions for declarations, regexes, routes and migration. Set `PrivateAssets="all"`. |

## Use Zendiator 2.2

Keep [shared validators](docs/zendiator.md#reuse-a-standalone-validator) in a project that references only `ZenValidation`. Choose the adapter where messages enter the application.

- **Requests and static notifications.** Install `ZenValidation.Zendiator`, call `AddZenValidation()` and `AddZendiator()`, then [select a validation attribute](docs/zendiator.md#choose-a-validation-attribute). For marker interfaces, register `AddZendiator(c => c.AddModule<ZenValidationModule>())`.
- **Dynamic topics.** Install `ZenValidation.Zendiator.PubSub` and register topics with `AddZendiatorPubSub()`. [Validate once](docs/pubsub.md) with `TryPublish` or `PublishValidatedAsync`, regardless of the subscriber count.
- **Both in one app.** Install both adapters. If `UsePubSub()` forwards a static notification, apply `[ValidateOrThrow]` before the first handler. You can skip a second check when the topic receives the same payload. Validate a new outbound payload before publishing it.

See [how to upgrade from 0.2.0](docs/zendiator.md#upgrade-from-zenvalidation-020).

## Boundaries and non-goals

Use a direct condition for a single local check. Use ZenValidation when rules need reusable error paths, cross-field dependencies or consistent validation across endpoints. Keep `DefineRules` declarative. Use `When`, `RuleSet` or `ForEach` for control flow. The generator rejects unsupported statements with `ZVAL0002`.

There is no runtime expression interpreter or global validator configuration. Return stable error codes and localize messages at the application boundary. Review generated OpenAPI patterns for compatibility with client regex engines.

## .NET validation benchmarks

All seven implementations agreed on validity, failure counts and property paths. The tables show **mean time / median managed bytes per call**. Each implementation collects every error and the caller reads the count. The handwritten validator stores failures in a list.

We used Release builds on Windows 11 x64 and logical processors 0–3 of an Intel Core Ultra 7 258V. Each comparison used six fresh processes, or thirty for the valid flat input. Each process ran eight alternating pairs after warmup. In these 108 comparisons, ZenValidation had the lowest mean and median latency and matched or beat each peer on allocation.

### .NET 10.0.16

| Input and failures | ZenValidation 0.3.0 | Handwritten C# | FluentValidation 12.2.0 | ValiCraft 1.0.49 | ZeroAlloc.Validation 3.2.0 | Immediate.Validations 3.10.0 | Microsoft.Extensions.Validation 10.0.16 |
| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| Flat, valid | 4.59 ns / 0 B | 4.92 ns / 0 B | 128.40 ns / 680 B | 6.30 ns / 0 B | 5.76 ns / 0 B | 34.31 ns / 240 B | 423.78 ns / 792 B |
| Flat, 1 error | 5.23 ns / 0 B | 15.19 ns / 120 B | 668.22 ns / 2,952 B | 45.09 ns / 272 B | 26.85 ns / 56 B | 545.57 ns / 2,080 B | 576.34 ns / 1,232 B |
| Flat, 3 errors | 12.44 ns / 56 B | 18.08 ns / 120 B | 1,399.20 ns / 5,360 B | 70.05 ns / 488 B | 53.85 ns / 120 B | 1,137.81 ns / 3,912 B | 775.15 ns / 1,592 B |
| 3 lines, valid | 7.49 ns / 0 B | 8.52 ns / 0 B | 1,052.56 ns / 3,608 B | 24.90 ns / 144 B | 10.75 ns / 0 B | 156.97 ns / 1,200 B | 2,016.38 ns / 4,956 B |
| 3 lines, 1 error | 8.33 ns / 0 B | 38.27 ns / 184 B | 1,754.30 ns / 5,880 B | 83.78 ns / 480 B | 57.11 ns / 120 B | 764.70 ns / 3,232 B | 2,224.79 ns / 5,396 B |
| 3 lines, 4 errors | 14.88 ns / 72 B | 57.78 ns / 240 B | 3,317.52 ns / 11,008 B | 175.99 ns / 1,272 B | 115.13 ns / 272 B | 2,153.18 ns / 7,824 B | 2,667.59 ns / 6,116 B |
| 32 lines, valid | 20.24 ns / 0 B | 24.81 ns / 0 B | 7,501.81 ns / 27,912 B | 145.08 ns / 1,536 B | 35.98 ns / 0 B | 1,036.53 ns / 8,160 B | 12,868.85 ns / 36,568 B |
| 32 lines, 1 error | 23.22 ns / 0 B | 55.73 ns / 184 B | 8,458.45 ns / 30,184 B | 226.51 ns / 1,872 B | 81.57 ns / 120 B | 1,681.56 ns / 10,192 B | 13,334.58 ns / 37,008 B |
| 32 lines, 4 errors | 26.99 ns / 72 B | 74.09 ns / 248 B | 9,858.50 ns / 35,312 B | 307.29 ns / 2,672 B | 143.32 ns / 280 B | 3,031.60 ns / 14,792 B | 13,566.41 ns / 37,728 B |

### .NET 11.0.1

| Input and failures | ZenValidation 0.3.0 | Handwritten C# | FluentValidation 12.2.0 | ValiCraft 1.0.49 | ZeroAlloc.Validation 3.2.0 | Immediate.Validations 3.10.0 | Microsoft.Extensions.Validation 11.0.1 |
| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| Flat, valid | 4.46 ns / 0 B | 4.81 ns / 0 B | 124.19 ns / 680 B | 6.25 ns / 0 B | 5.59 ns / 0 B | 32.71 ns / 240 B | 342.31 ns / 1,296 B |
| Flat, 1 error | 5.27 ns / 0 B | 14.95 ns / 120 B | 663.23 ns / 2,936 B | 47.24 ns / 272 B | 27.65 ns / 56 B | 527.81 ns / 2,072 B | 519.93 ns / 1,760 B |
| Flat, 3 errors | 12.40 ns / 56 B | 17.62 ns / 120 B | 1,371.20 ns / 5,312 B | 69.65 ns / 488 B | 51.04 ns / 120 B | 1,070.69 ns / 3,888 B | 760.99 ns / 2,308 B |
| 3 lines, valid | 7.36 ns / 0 B | 9.00 ns / 0 B | 1,029.92 ns / 3,608 B | 25.41 ns / 144 B | 10.57 ns / 0 B | 159.68 ns / 1,200 B | 1,657.69 ns / 6,800 B |
| 3 lines, 1 error | 7.91 ns / 0 B | 36.24 ns / 184 B | 1,700.43 ns / 5,864 B | 82.30 ns / 480 B | 54.68 ns / 120 B | 694.26 ns / 3,224 B | 1,851.90 ns / 7,128 B |
| 3 lines, 4 errors | 13.77 ns / 72 B | 57.03 ns / 240 B | 3,154.32 ns / 10,944 B | 171.11 ns / 1,272 B | 106.74 ns / 272 B | 1,952.62 ns / 7,792 B | 2,328.43 ns / 8,140 B |
| 32 lines, valid | 19.57 ns / 0 B | 26.87 ns / 0 B | 7,430.89 ns / 27,912 B | 150.08 ns / 1,536 B | 37.80 ns / 0 B | 1,011.32 ns / 8,160 B | 10,288.19 ns / 46,068 B |
| 32 lines, 1 error | 21.82 ns / 0 B | 55.48 ns / 184 B | 8,155.91 ns / 30,168 B | 223.01 ns / 1,872 B | 81.29 ns / 120 B | 1,585.01 ns / 10,184 B | 10,609.55 ns / 46,396 B |
| 32 lines, 4 errors | 26.42 ns / 72 B | 75.90 ns / 248 B | 9,941.67 ns / 35,248 B | 317.98 ns / 2,672 B | 139.07 ns / 280 B | 2,886.69 ns / 14,760 B | 11,344.03 ns / 47,408 B |

[Method and Zendiator 2.2 results](docs/benchmarks-0.3.0.md) · [.NET 10](docs/measurements/0.3.0/net10.tsv) · [.NET 11](docs/measurements/0.3.0/net11.tsv) · [Benchmark source](benchmarks/ZenValidation.Benchmarks)

## Build and test

Install the SDK in `global.json` and the .NET 10 runtime. From the repository root, run the following commands.

```sh
dotnet build ZenValidation.slnx -c Release
dotnet test --solution ZenValidation.slnx -c Release --no-build
dotnet pack ZenValidation.slnx -c Release --no-build -o artifacts/packages
```

[Native AOT samples](docs/getting-started.md#run-native-binaries) · [NuGet release workflow](docs/releasing.md) · [Report an issue](https://github.com/Htkym/zenvalidation/issues) · [MIT license](LICENSE)
