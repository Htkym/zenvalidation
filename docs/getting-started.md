# Get started with ZenValidation in a C# console app

Create a console app with C# 14 or later. Use `net10.0` in place of `net11.0` to target .NET 10.

```sh
dotnet new console -n Orders -f net11.0
cd Orders
dotnet add package ZenValidation --version 0.3.0
```

Skip to [Validate an order](#validate-an-order) to call the generated validator directly.
The example needs no mediator or DI container.

## Build a local NuGet feed

Use the .NET 11 SDK and the .NET 10 runtime. Keep nuget.org enabled for public dependencies.
For a source checkout, run these commands from the repository root instead of installing from NuGet.org.

```powershell
dotnet pack src/ZenValidation.Abstractions -c Release -o artifacts/packages
dotnet pack src/ZenValidation -c Release -o artifacts/packages
$feed = (Resolve-Path artifacts/packages).Path
dotnet new console -n Orders -f net10.0 -o .local/Orders --no-restore
dotnet add .local/Orders package ZenValidation --version 0.3.0 --no-restore
dotnet restore .local/Orders "-p:RestoreAdditionalProjectSources=$feed"
```

To try an adapter from this checkout, pack the corresponding project into the same feed.
For example, run `dotnet pack src/ZenValidation.Zendiator.PubSub -c Release -o artifacts/packages` for dynamic topics.
Use that package ID in the application project and restore with the same `RestoreAdditionalProjectSources` argument.
Run `cd .local/Orders` before continuing.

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

Run `dotnet run --no-restore` from the console project. Expect `Lines[1].Quantity POSITIVE`.
Change `new(0)` to `new(1)`. The same program should print nothing.

## Inspect the validation plan

Inspect the XML summary on a generated validation method to see rule names and member paths.
Read `ValidationError.Message` for the actual failure text.
The generator marks `AppendErrors` and helpers ending in `Static` with `EditorBrowsableState.Never` to keep them out of editor suggestions.
To save the rule table, run `dotnet build -p:ZenValidationEmitPlan=true` or add this setting to the project file.

```xml
<PropertyGroup>
  <ZenValidationEmitPlan>true</ZenValidationEmitPlan>
</PropertyGroup>
```

Open `obj/ZenValidationPlan.md`. Each row identifies the validator, model, mode, property, rule and fields the rule reads.
By default the build generates validation code in memory and leaves the report disabled.

For `<TargetFrameworks>net10.0;net11.0</TargetFrameworks>`, a Release build writes the first target's report to `obj/ZenValidationPlan.md`.
Find the second at `obj/Release/net11.0/ZenValidationPlan.md`. Each subsequent target uses its own intermediate directory.
Clean the matching configuration or build with the setting disabled to remove its report.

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

In the console project, run `dotnet add package Microsoft.Extensions.DependencyInjection --version 11.0.0`. Use version `10.0.0` for .NET 10.
For a local package feed, append `--no-restore` to the install command. Run `dotnet restore "-p:RestoreAdditionalProjectSources=$feed"` in the console project.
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

## Add an integration to an existing application

Keep domain models and validators in a library that references `ZenValidation`.
Choose the package for the application that calls the validator.

| Application | Package and example |
| --- | --- |
| Console app or worker that calls a validator directly | [ZenValidation](#validate-an-order) |
| Request handlers, static notifications or streams | [ZenValidation.Zendiator](zendiator.md#reuse-a-standalone-validator) |
| Dynamic topic publishers and subscribers | [ZenValidation.Zendiator.PubSub](pubsub.md) |
| Minimal APIs or Blazor forms | [ZenValidation.AspNetCore or ZenValidation.Blazor](blazor-aspnetcore.md) |

The Zendiator adapters use the published 2.2.0 packages. Each works independently.
Use both for [forwarded notifications](pubsub.md#forward-mediator-notifications) that need both validation APIs.

## Run native binaries

Run the smoke test script from the repository root.

Install a native linker and the .NET Native AOT prerequisites for the target platform.
Use `pwsh -NoProfile -File scripts/Test-NativeAot.ps1` on Windows x64.
On Linux x64 pass `-RuntimeIdentifier linux-x64`.
The script publishes the standalone and Zendiator examples for both `net10.0` and `net11.0`, then verifies checksums and per-thread allocations.
The integration executable exercises both `Send` and dynamic topic delivery. Its output includes `Zendiator.PubSub delivered=70000`.
