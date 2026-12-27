# ZenValidation 0.1.0 for .NET 10 and .NET 11

[日本語](README.ja.md) · [Getting started](docs/getting-started.md) · [Migrating from FluentValidation](docs/migrating-from-fluentvalidation.md) · [Benchmarks](#net-validation-benchmarks) · [Documentation index](llms.txt)

ZenValidation is a source-generated C# validation library for .NET 10 and .NET 11. It offers a fluent API for validating DTOs, nested objects and collections. Use it as a FluentValidation alternative when you want separate validator classes, build-time diagnostics and Native AOT support.

A Roslyn incremental source generator turns `DefineRules` into ordinary C# checks. A result stores the first error inline. In the [measured workloads](docs/benchmarks.md), valid inputs and one failure allocated **0 B** after warmup, including failures at an indexed path such as `Lines[2].UnitPrice`.

Use the core on its own, or integrate it with [ASP.NET Core Minimal APIs and Blazor](docs/blazor-aspnetcore.md) or [Zendiator](docs/zendiator.md).

## Install

Use C# 14 or later. Add `ZenValidation` to the project that declares validators. The package includes the source generator.

The commands assume a NuGet source containing version 0.1.0. To try the code before publication, [build a local feed](docs/getting-started.md#build-a-local-nuget-feed).

```sh
dotnet new console -n Orders -f net10.0
cd Orders
dotnet add package ZenValidation --version 0.1.0
```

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
| [ZenValidation.Zendiator](src/ZenValidation.Zendiator/README.md) | CQRS request validation, response unions and route diagnostics |

A clean build uses Zendiator 2.0.0. Dynamic Pub/Sub requires the [separate 2.1 development build](docs/zendiator.md#build-against-a-local-zendiator-snapshot).

## .NET validation benchmarks

Each cell shows **mean time / managed bytes per operation** for full validation. The handwritten C# implementation collects failures in a list. All seven implementations passed the same decision, error-count and property-path checks.

.NET 11.0.0, Release, Windows 11 x64, Intel Core Ultra 7 258V, four performance cores. Eight alternating pairs per comparison after warmup. The caller reads the error count.

| Input and failures | ZenValidation 0.1.0 | Handwritten C# | FluentValidation 12.2.0 | ValiCraft 1.0.49 | ZeroAlloc.Validation 3.2.0 | Immediate.Validations 3.10.0 | Microsoft.Extensions.Validation 11.0.1 |
| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| Flat, valid | 5.71 ns / 0 B | 4.52 ns / 0 B | 124.89 ns / 680 B | 6.40 ns / 0 B | 6.05 ns / 0 B | 38.81 ns / 240 B | 416.61 ns / 1,216 B |
| Flat, 1 error | 6.09 ns / 0 B | 16.68 ns / 120 B | 719.38 ns / 2,936 B | 55.07 ns / 272 B | 29.07 ns / 56 B | 663.68 ns / 2,072 B | 548.15 ns / 1,680 B |
| Flat, 3 errors | 15.51 ns / 56 B | 20.05 ns / 120 B | 1,590.23 ns / 5,312 B | 87.05 ns / 488 B | 70.98 ns / 120 B | 1,529.47 ns / 3,888 B | 1,110.34 ns / 2,248 B |
| 3 lines, valid | 9.47 ns / 0 B | 9.28 ns / 0 B | 1,177.27 ns / 3,608 B | 25.95 ns / 144 B | 9.56 ns / 0 B | 172.78 ns / 1,200 B | 1,781.23 ns / 6,600 B |
| 3 lines, 1 error | 10.58 ns / 0 B | 45.19 ns / 184 B | 1,979.96 ns / 5,864 B | 97.01 ns / 480 B | 60.81 ns / 120 B | 828.17 ns / 3,224 B | 2,193.81 ns / 6,928 B |
| 3 lines, 4 errors | 17.43 ns / 72 B | 60.43 ns / 240 B | 3,827.82 ns / 10,944 B | 198.79 ns / 1,272 B | 136.79 ns / 272 B | 2,228.27 ns / 7,792 B | 2,621.88 ns / 7,960 B |
| 32 lines, valid | 24.14 ns / 0 B | 28.96 ns / 0 B | 7,568.52 ns / 27,912 B | 166.06 ns / 1,536 B | 37.18 ns / 0 B | 1,128.08 ns / 8,160 B | 11,025.52 ns / 45,288 B |
| 32 lines, 1 error | 27.47 ns / 0 B | 69.71 ns / 184 B | 10,988.72 ns / 30,168 B | 295.37 ns / 1,872 B | 89.90 ns / 120 B | 1,909.43 ns / 10,184 B | 11,932.31 ns / 45,616 B |
| 32 lines, 4 errors | 33.38 ns / 72 B | 91.05 ns / 248 B | 12,931.59 ns / 35,248 B | 371.88 ns / 2,672 B | 140.04 ns / 280 B | 2,995.52 ns / 14,760 B | 11,357.36 ns / 46,648 B |

[.NET 10 and .NET 11 medians, IQR and test conditions](docs/benchmarks.md) · [Raw .NET 11 samples](docs/measurements/net11.tsv) · [Benchmark source](benchmarks/ZenValidation.Benchmarks)

## Build and test

Install the SDK in `global.json` and the .NET 10 runtime. From the repository root, run the following commands.

```sh
dotnet build ZenValidation.slnx -c Release
dotnet test --solution ZenValidation.slnx -c Release --no-build
dotnet pack ZenValidation.slnx -c Release --no-build -o artifacts/packages
```

[Native AOT samples](docs/getting-started.md#run-native-binaries) · [NuGet release workflow](docs/releasing.md) · [Report an issue](https://github.com/Htkym/zenvalidation/issues) · [MIT license](LICENSE)
