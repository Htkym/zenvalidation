# ZenValidation

[日本語](README.ja.md) · [Getting started](docs/getting-started.md) · [Rules](docs/rules.md) · [Measurements](docs/benchmarks.md)

ZenValidation compiles fluent C# validation rules into checks on your model. Declare the rules in a separate partial class.
Use the generated static methods directly, or inject a validator when a rule needs a service.

The core targets .NET 10 and runs on .NET 11. It requires C# 14 and no unsafe settings.
The `ZenValidation` package includes its source generator. For a local package feed, follow [the build instructions](docs/getting-started.md).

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

The program prints `Lines[1].Quantity POSITIVE`. The result holds the first failure inline.
Reading `PropertyPath` formats the index. The validator can report the same error without building the string.

| Need | Call |
| --- | --- |
| Check a condition | `OrderValidator.IsValid(order)` |
| Stop at the first failure | `OrderValidator.ValidateFirst(order)` |
| Return every failure | `OrderValidator.Validate(order)` |
| Write tokens to a caller-owned span | `OrderValidator.ValidateTokens(order, destination)` |
| Recheck dependent fields | `ValidationSession<Order>.ValidateFieldChanged` |
| Check an external service | `IAsyncValidator<Order>.ValidateAsync` |

On x64 the result occupies 24 bytes. For built-in rules, success and a single error need no heap allocation after warmup.
Three errors need 56 bytes and four need 72 bytes. Dynamic messages and deeply indexed paths can require extra storage.
See [benchmarks](docs/benchmarks.md) for input sizes, timing distributions and comparable results.

## Packages

| Package | Purpose |
| --- | --- |
| `ZenValidation.Abstractions` | Dependency-free contracts, DSL, validation results and schema types |
| `ZenValidation` | Generator, rule helpers, DI registration and incremental sessions |
| [`ZenValidation.Zendiator`](docs/zendiator.md) | Message validation, response unions and route diagnostics. Dynamic topics require Zendiator 2.1. |
| [`ZenValidation.Blazor`](docs/blazor-aspnetcore.md) | Bind form errors to an `EditContext` |
| [`ZenValidation.AspNetCore`](docs/blazor-aspnetcore.md) | Validate Minimal API inputs and apply constraints to OpenAPI |

Inspect `obj/ZenValidationPlan.md` in the consuming project to see the rules and their dependencies.
See the [diagnostic reference](docs/diagnostics.md) for unsupported constructs and missing route validation.

## Build from source

Use the SDK in `global.json` and install the .NET 10 runtime. The default build uses public Zendiator 2.0.0.
For the unreleased topic integration, see [local 2.1 setup](docs/zendiator.md).

```sh
dotnet build ZenValidation.slnx -c Release
dotnet test --solution ZenValidation.slnx -c Release --no-build
dotnet pack ZenValidation.slnx -c Release --no-build -o artifacts/packages
```

[MIT license](LICENSE)
