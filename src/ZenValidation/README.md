# ZenValidation for .NET 10 and .NET 11

ZenValidation is a source-generated C# validation library with a fluent API for DTOs, nested objects and collections.
NuGet selects the matching `net10.0` or `net11.0` assembly. This package includes the Roslyn generator and references ZenValidation.Abstractions. Use C# 14 or later.
The example runs without dependency injection, a web framework or a mediator.

## Validate an order

Run `dotnet add package ZenValidation --version 0.3.0` in a console project. Replace `Program.cs` with this example.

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

The program prints `Lines[1].Quantity POSITIVE`. Use `ValidateFirst` for one failure, `IsValid` for a boolean or `ValidateTokens` for a caller-owned span.
Build with `dotnet build -p:ZenValidationEmitPlan=true` to write [the validation plan](https://github.com/Htkym/zenvalidation/blob/main/docs/getting-started.md#inspect-the-validation-plan).
The plan lists the properties each rule reads. Opening a generated validation method also shows its rule summary.

Use `services.AddZenValidation()` to register injectable validators in the declaring assembly.
Asynchronous rules use `IAsyncValidator<T>`. The core supports Native AOT.

Keep validators in your model's project or a separate class library. Add [request validation](https://github.com/Htkym/zenvalidation/blob/main/docs/zendiator.md) or [topic validation](https://github.com/Htkym/zenvalidation/blob/main/docs/pubsub.md) to the application that dispatches messages.

[Getting started](https://github.com/Htkym/zenvalidation/blob/main/docs/getting-started.md) · [Rule reference](https://github.com/Htkym/zenvalidation/blob/main/docs/rules.md) · [FluentValidation migration](https://github.com/Htkym/zenvalidation/blob/main/docs/migrating-from-fluentvalidation.md) · [Benchmarks](https://github.com/Htkym/zenvalidation/blob/main/README.md#net-validation-benchmarks)

[日本語](https://github.com/Htkym/zenvalidation/blob/main/README.ja.md) · [Source and issues](https://github.com/Htkym/zenvalidation)
