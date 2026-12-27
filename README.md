# ZenValidation 0.1.1 for .NET 10 and .NET 11

[日本語](README.ja.md) · [Getting started](docs/getting-started.md) · [Migrating from FluentValidation](docs/migrating-from-fluentvalidation.md) · [Benchmarks](#net-validation-benchmarks) · [Documentation index](llms.txt)

ZenValidation is a source-generated C# validation library for .NET 10 and .NET 11. It offers a fluent API for validating DTOs, nested objects and collections. Use it as a FluentValidation alternative when you want separate validator classes, build-time diagnostics and Native AOT support.

A Roslyn incremental source generator turns `DefineRules` into ordinary C# checks. A result stores the first error inline. In the [measured workloads](docs/benchmarks-0.1.1.md), valid inputs and one failure allocated **0 B** after warmup, including failures at an indexed path such as `Lines[2].UnitPrice`.

Use the core on its own, or integrate it with [ASP.NET Core Minimal APIs and Blazor](docs/blazor-aspnetcore.md) or [Zendiator](docs/zendiator.md).

## Install

Use C# 14 or later. Add `ZenValidation` to the project that declares validators. The package includes the source generator.

All five packages include `net10.0` and `net11.0` assemblies. The example uses .NET 11. For .NET 10, change `-f net11.0` to `-f net10.0`.

```sh
dotnet new console -n Orders -f net11.0
cd Orders
dotnet add package ZenValidation --version 0.1.1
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

| Input and failures | ZenValidation 0.1.1 | Handwritten C# | FluentValidation 12.2.0 | ValiCraft 1.0.49 | ZeroAlloc.Validation 3.2.0 | Immediate.Validations 3.10.0 | Microsoft.Extensions.Validation 11.0.1 |
| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| Flat, valid | 6.02 ns / 0 B | 5.27 ns / 0 B | 141.16 ns / 680 B | 6.84 ns / 0 B | 6.05 ns / 0 B | 38.08 ns / 240 B | 388.15 ns / 1,216 B |
| Flat, 1 error | 7.29 ns / 0 B | 17.41 ns / 120 B | 835.68 ns / 2,936 B | 57.56 ns / 272 B | 31.94 ns / 56 B | 709.23 ns / 2,072 B | 690.05 ns / 1,680 B |
| Flat, 3 errors | 15.32 ns / 56 B | 21.73 ns / 120 B | 2,051.10 ns / 5,312 B | 101.20 ns / 488 B | 66.10 ns / 120 B | 1,502.62 ns / 3,888 B | 912.19 ns / 2,248 B |
| 3 lines, valid | 10.54 ns / 0 B | 9.64 ns / 0 B | 1,184.06 ns / 3,608 B | 37.40 ns / 144 B | 12.58 ns / 0 B | 201.68 ns / 1,200 B | 2,163.19 ns / 6,600 B |
| 3 lines, 1 error | 11.09 ns / 0 B | 45.33 ns / 184 B | 2,152.36 ns / 5,864 B | 90.42 ns / 480 B | 63.16 ns / 120 B | 942.13 ns / 3,224 B | 2,250.65 ns / 6,928 B |
| 3 lines, 4 errors | 17.72 ns / 72 B | 65.46 ns / 240 B | 3,684.18 ns / 10,944 B | 210.00 ns / 1,272 B | 130.92 ns / 272 B | 2,259.75 ns / 7,792 B | 2,803.84 ns / 7,960 B |
| 32 lines, valid | 25.97 ns / 0 B | 31.82 ns / 0 B | 8,839.51 ns / 27,912 B | 176.34 ns / 1,536 B | 47.11 ns / 0 B | 1,256.01 ns / 8,160 B | 13,838.68 ns / 45,288 B |
| 32 lines, 1 error | 25.95 ns / 0 B | 66.54 ns / 184 B | 9,483.92 ns / 30,168 B | 252.99 ns / 1,872 B | 91.79 ns / 120 B | 1,973.31 ns / 10,184 B | 11,554.37 ns / 45,616 B |
| 32 lines, 4 errors | 35.44 ns / 72 B | 91.15 ns / 248 B | 13,019.13 ns / 35,248 B | 395.70 ns / 2,672 B | 162.66 ns / 280 B | 3,522.56 ns / 14,760 B | 13,648.18 ns / 46,648 B |

[.NET 10 and .NET 11 results for 0.1.1](docs/benchmarks-0.1.1.md) · [Raw .NET 11 samples](docs/measurements/0.1.1/net11.tsv) · [Benchmark source](benchmarks/ZenValidation.Benchmarks)

## Build and test

Install the SDK in `global.json` and the .NET 10 runtime. From the repository root, run the following commands.

```sh
dotnet build ZenValidation.slnx -c Release
dotnet test --solution ZenValidation.slnx -c Release --no-build
dotnet pack ZenValidation.slnx -c Release --no-build -o artifacts/packages
```

[Native AOT samples](docs/getting-started.md#run-native-binaries) · [NuGet release workflow](docs/releasing.md) · [Report an issue](https://github.com/Htkym/zenvalidation/issues) · [MIT license](LICENSE)
