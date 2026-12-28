# ZenValidation 0.2.0 for .NET 10 and .NET 11

[日本語](README.ja.md) · [Getting started](docs/getting-started.md) · [Migrating from FluentValidation](docs/migrating-from-fluentvalidation.md) · [Benchmarks](#net-validation-benchmarks) · [Documentation index](llms.txt)

ZenValidation is a source-generated C# validation library for .NET 10 and .NET 11. It offers a fluent API for validating DTOs, nested objects and collections. Use it as a FluentValidation alternative when you want separate validator classes, build-time diagnostics and Native AOT support.

A Roslyn incremental source generator turns `DefineRules` into ordinary C# checks. A result stores the first error inline. In the [measured workloads](docs/benchmarks-0.1.1.md), valid inputs and one failure allocated **0 B** after warmup, including failures at an indexed path such as `Lines[2].UnitPrice`.

For standalone validation, install only `ZenValidation`. You can call generated validators directly without a mediator, a web framework or a DI container.
Add an integration in the application that handles [HTTP or forms](docs/blazor-aspnetcore.md), [Zendiator requests](docs/zendiator.md) or [dynamic topics](docs/pubsub.md).

## Install

Use C# 14 or later. Add `ZenValidation` to the project that declares validators. The package includes the source generator.

All six packages include `net10.0` and `net11.0` assemblies. The example uses .NET 11. For .NET 10, change `-f net11.0` to `-f net10.0`.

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
Inspect `obj/ZenValidationPlan.md` to see which fields each rule reads. The [diagnostic reference](docs/diagnostics.md) explains build errors and missing validation on message routes.

## NuGet packages

| Package | Where to use it |
| --- | --- |
| [ZenValidation](src/ZenValidation/README.md) | Applications and libraries that define validators or register them with DI |
| [ZenValidation.Abstractions](src/ZenValidation.Abstractions/README.md) | Shared contracts that consume validation results without a runtime dependency on DI |
| [ZenValidation.AspNetCore](src/ZenValidation.AspNetCore/README.md) | Minimal API endpoint filters, HTTP 400 validation problems and OpenAPI schemas |
| [ZenValidation.Blazor](src/ZenValidation.Blazor/README.md) | Interactive `EditForm` and `EditContext` validation with asynchronous rules |
| [ZenValidation.Zendiator](docs/zendiator.md) | Zendiator 2.1 requests, static notifications, streams, response unions and route diagnostics |
| [ZenValidation.Zendiator.PubSub](docs/pubsub.md) | Validate once before publishing to dynamic topics, including keyed topics |

Each integration brings in the core. Choose either Zendiator adapter independently, or install both to validate routes and topics in one app.
[Reuse standalone validators](docs/zendiator.md#reuse-a-standalone-validator) from a project that references only `ZenValidation`. See [upgrading from 0.1.1](docs/zendiator.md#upgrade-from-zenvalidation-011).

## .NET validation benchmarks

See [ZenValidation 0.2.0 with Zendiator 2.1.0](docs/benchmarks-0.2.0.md) for request latency and dynamic topic delivery. The table below covers standalone validation in 0.1.1.

All seven implementations agreed on validity, error counts and property paths for full validation. In the [0.1.1 comparison](docs/benchmarks-0.1.1.md), ZenValidation had the lowest aggregate mean and median time in all 108 paired comparisons on .NET 10 and .NET 11. It allocated the fewest bytes or tied for fewest in every comparison.

The table shows **mean time / median managed bytes per call** on .NET 11.0.0, Release, Windows 11 x64, Intel Core Ultra 7 258V, four performance cores. After warmup we measured eight alternating pairs per process, with 30 launches for the valid flat order and six for each other input. Handwritten C# collects failures in a list. The caller reads the error count.

| Input and failures | ZenValidation 0.1.1 | Handwritten C# | FluentValidation 12.2.0 | ValiCraft 1.0.49 | ZeroAlloc.Validation 3.2.0 | Immediate.Validations 3.10.0 | Microsoft.Extensions.Validation 11.0.1 |
| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| Flat, valid | 6.10 ns / 0 B | 6.18 ns / 0 B | 160.17 ns / 680 B | 7.89 ns / 0 B | 7.45 ns / 0 B | 42.99 ns / 240 B | 1,126.84 ns / 1,216 B |
| Flat, 1 error | 7.11 ns / 0 B | 21.34 ns / 120 B | 829.57 ns / 2,936 B | 58.40 ns / 272 B | 34.89 ns / 56 B | 620.31 ns / 2,072 B | 711.89 ns / 1,760 B |
| Flat, 3 errors | 15.14 ns / 56 B | 19.79 ns / 120 B | 1,635.26 ns / 5,312 B | 90.20 ns / 488 B | 62.64 ns / 120 B | 1,311.67 ns / 3,888 B | 951.44 ns / 2,308 B |
| 3 lines, valid | 8.53 ns / 0 B | 11.91 ns / 0 B | 1,270.58 ns / 3,608 B | 30.46 ns / 144 B | 13.26 ns / 0 B | 195.39 ns / 1,200 B | 2,088.28 ns / 6,740 B |
| 3 lines, 1 error | 9.49 ns / 0 B | 48.66 ns / 184 B | 2,087.44 ns / 5,864 B | 110.05 ns / 480 B | 70.79 ns / 120 B | 863.58 ns / 3,224 B | 2,361.11 ns / 7,068 B |
| 3 lines, 4 errors | 18.02 ns / 72 B | 94.51 ns / 240 B | 4,200.15 ns / 10,944 B | 227.54 ns / 1,272 B | 127.71 ns / 272 B | 2,519.94 ns / 7,792 B | 2,786.94 ns / 8,080 B |
| 32 lines, valid | 25.15 ns / 0 B | 34.11 ns / 0 B | 11,419.04 ns / 27,912 B | 192.36 ns / 1,536 B | 53.00 ns / 0 B | 1,372.40 ns / 8,160 B | 13,591.26 ns / 45,428 B |
| 32 lines, 1 error | 26.77 ns / 0 B | 72.14 ns / 184 B | 10,321.70 ns / 30,168 B | 262.73 ns / 1,872 B | 105.94 ns / 120 B | 2,015.02 ns / 10,184 B | 13,406.59 ns / 45,756 B |
| 32 lines, 4 errors | 33.73 ns / 72 B | 96.34 ns / 248 B | 12,313.96 ns / 35,248 B | 383.34 ns / 2,672 B | 182.20 ns / 280 B | 3,524.16 ns / 14,760 B | 14,501.87 ns / 46,768 B |

[.NET 10 and .NET 11 results for 0.1.1](docs/benchmarks-0.1.1.md) · [Raw .NET 11 samples](docs/measurements/0.1.1/net11.tsv) · [Benchmark source](benchmarks/ZenValidation.Benchmarks)

## Build and test

Install the SDK in `global.json` and the .NET 10 runtime. From the repository root, run the following commands.

```sh
dotnet build ZenValidation.slnx -c Release
dotnet test --solution ZenValidation.slnx -c Release --no-build
dotnet pack ZenValidation.slnx -c Release --no-build -o artifacts/packages
```

[Native AOT samples](docs/getting-started.md#run-native-binaries) · [NuGet release workflow](docs/releasing.md) · [Report an issue](https://github.com/Htkym/zenvalidation/issues) · [MIT license](LICENSE)
