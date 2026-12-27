# Get started with ZenValidation in a C# console app

Use the [install commands](../README.md#install) to create a .NET 10 or .NET 11 console app, then go to [the example](#validate-an-order).
ZenValidation 0.1.1 ships separate assemblies for both target frameworks.

## Build a local NuGet feed

Use the .NET 11 SDK and the .NET 10 runtime. Keep nuget.org enabled for public dependencies.
Run these commands from the checkout root to build the two core packages. They need no mediator or web framework.

```powershell
dotnet pack src/ZenValidation.Abstractions -c Release -o artifacts/packages
dotnet pack src/ZenValidation -c Release -o artifacts/packages
$feed = (Resolve-Path artifacts/packages).Path
dotnet new console -n Orders -f net10.0 -o .local/Orders --no-restore
dotnet add .local/Orders package ZenValidation --version 0.1.1 --no-restore
dotnet restore .local/Orders "-p:RestoreAdditionalProjectSources=$feed"
```

## Validate an order

Replace the console project’s `Program.cs` with this code.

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

Run `dotnet run --project .local/Orders --no-restore`. Expect `Lines[1].Quantity POSITIVE`.
Change `new(0)` to `new(1)`. The same program should print nothing.
Open `.local/Orders/obj/ZenValidationPlan.md` to inspect each rule and its input fields.

## Choose a return type

`IsValid` stops on the first failure. `ValidateFirst` keeps its details. `Validate` returns all violations in evaluation order.
Read the indexer, iterate the result or call `ThrowIfInvalid()` to raise a `ValidationException` with the original result.

For bulk input, allocate a buffer once outside the loop. The return value includes failures beyond the buffer capacity.

```csharp
Span<ValidationToken> destination = stackalloc ValidationToken[16];
int total = OrderValidator.ValidateTokens(order, destination);
foreach (var token in destination[..Math.Min(total, destination.Length)])
    Console.WriteLine(token.Descriptor.ErrorCode);
```

Use `Validate` when you need dynamic messages or indices beyond the first two. Tokens contain only descriptor IDs and fixed-size data.
Never persist an ID across processes or use it as a stable wire code. Use `ErrorCode` for that purpose.

## Register validators

For this example, run `dotnet add .local/Orders package Microsoft.Extensions.DependencyInjection --version 10.0.0` from the checkout root. Use version `11.0.0` for a .NET 11 project.
Put the following statements before the type declarations and add `using Microsoft.Extensions.DependencyInjection;`.

```csharp
var services = new ServiceCollection();
services.AddZenValidation();
using var provider = services.BuildServiceProvider(validateScopes: true);
using var scope = provider.CreateScope();
var validator = scope.ServiceProvider.GetRequiredService<IValidator<Order>>();
var accepted = new Order("Ada", [new(2), new(1)]);
validator.Validate(accepted).ThrowIfInvalid();
```

The source generator intercepts the registration call in the assembly containing the validators. Keep the package’s analyzer and `buildTransitive` assets enabled.
Call it inside that assembly if you package validators in a separate project.
A class without constructor parameters exposes static methods and a shared `Instance`.
A validator with constructor parameters has instance methods. The generated factory resolves dependencies from the current scope.
Keep shared validators stateless. Register dependencies before building the provider.
Use one default validator per model and mode. An existing DI registration wins.

## Run native binaries

Install a native linker and the .NET Native AOT prerequisites for the target platform.
Use `pwsh -NoProfile -File scripts/Test-NativeAot.ps1` on Windows x64.
On Linux x64 pass `-RuntimeIdentifier linux-x64`.
The script publishes the standalone and Zendiator examples for both `net10.0` and `net11.0`, then verifies checksums and per-thread allocations.
The integration executable includes dynamic topics when you [prepare the 2.1 feed](zendiator.md) first.
