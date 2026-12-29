# ZenValidation.Zendiator

Validate CQRS requests, static notifications and streams before Zendiator handlers run.
This adapter includes middleware, `ZenValidationModule` and a Roslyn route analyzer. It references ZenValidation and Zendiator 2.2.0.

## Return a typed failure

Run these commands in a .NET 11 console project. For .NET 10, use `Microsoft.Extensions.DependencyInjection` 10.0.0.

```sh
dotnet add package ZenValidation.Zendiator --version 0.3.0
dotnet add package Microsoft.Extensions.DependencyInjection --version 11.0.0
```

Replace `Program.cs` with this example. Run `dotnet run` to see the validation message for a quantity of zero.

```csharp
using Microsoft.Extensions.DependencyInjection;
using ZenValidation;
using ZenValidation.Zendiator;
using Zendiator;

var services = new ServiceCollection();
services.AddZenValidation();
services.AddZendiator();
using var provider = services.BuildServiceProvider(validateScopes: true);
using var scope = provider.CreateScope();
var sender = scope.ServiceProvider.GetRequiredService<IZendiator>();
var outcome = sender.Send(new Submit(0));
if (outcome.TryGetValue(out ValidationResult errors))
    Console.WriteLine(errors[0].Message);

[ValidateInline]
public readonly record struct Submit(int Quantity) : ISyncRequest<Validated<int>>
{
    [Handler]
    public static Validated<int> Handle(Submit request) => new(request.Quantity);
}

[ZenValidator]
public sealed partial class SubmitValidator : Validator<Submit>
{
    protected override void DefineRules(RuleBuilder<Submit> rules) =>
        rules.For(x => x.Quantity).GreaterThan(0);
}
```

## Choose the failure contract

- `[ValidateInline]` returns a `Validated<T>` containing a success value or a `ValidationResult`.
- `[Validate]` returns a `ValidationFailed` case of a response union. Zendiator.AspNetCore maps that case to HTTP 400.
- `[ValidateOrThrow]` throws a `ValidationException` before dispatch.

Use `[ValidateAsync]` and `[ValidateAsyncOrThrow]` for asynchronous checks.
For marker interfaces, replace `services.AddZendiator()` with `services.AddZendiator(c => c.AddModule<ZenValidationModule>())`.
Use `IZendiator` when calling `SendAll` or `SendAllAsync` across assemblies.

[Request and notification routes](https://github.com/Htkym/zenvalidation/blob/main/docs/zendiator.md) · [Dynamic topic validation](https://github.com/Htkym/zenvalidation/blob/main/docs/pubsub.md) · [Compiler diagnostics](https://github.com/Htkym/zenvalidation/blob/main/docs/diagnostics.md)

[日本語](https://github.com/Htkym/zenvalidation/blob/main/README.ja.md) · [Source and issues](https://github.com/Htkym/zenvalidation)
