# Validate Zendiator CQRS requests and notifications in C#

Install `ZenValidation.Zendiator` in the project that registers the mediator.
The package includes the route analyzer and `ZenValidationModule`. It brings in ZenValidation and Zendiator 2.1.0.
Requests, streams and static notifications work without the dynamic topic package.

```sh
dotnet add package ZenValidation.Zendiator --version 0.2.0
dotnet add package Microsoft.Extensions.DependencyInjection --version 11.0.0
```

The second command supplies the DI container for a .NET 11 console app. Use 10.0.0 on .NET 10.
ASP.NET Core already provides the container. For a source checkout, see [Build a local NuGet feed](getting-started.md#build-a-local-nuget-feed).

## Return a typed failure

Use `[ValidateInline]` with `Validated<T>` when the caller handles a validation failure as an ordinary result.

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

Read the successful value with `TryGetValue(out int value)`. Reading `Value` can box a value type. A default `Validated<T>` has no case. The constructor rejects a null success or a failure with no errors.

## Choose a validation attribute

| Attribute | Validator | Failure |
| --- | --- | --- |
| `[Validate]` | `IValidator<T>` | Returns a `ValidationFailed` case of the response union. |
| `[ValidateInline]` | `IValidator<T>` | Returns a `ValidationResult` case of `Validated<TValue>`. |
| `[ValidateAsync]` | `IAsyncValidator<T>` | Returns a `ValidationFailed` case after asynchronous validation. |
| `[ValidateOrThrow]` | `IValidator<T>` | Throws `ValidationException` before the handler runs. |
| `[ValidateAsyncOrThrow]` | `IAsyncValidator<T>` | Awaits validation and throws `ValidationException` on failure. |

Set `FailFast = true` to request the first error. Use `RuleSet = "create"` to select a named rule set. An asynchronous validator needs an asynchronous route.

For a C# 15 response union on .NET 11, declare `public union Receipt(Accepted, ValidationFailed);`. Read the compact failure through `ValidationFailed.Result`. Accessing `Errors` creates and caches the dictionary. `ValidationFailed` implements `IValidationErrors`. Add `Zendiator.AspNetCore` 2.1.0 to map this case to HTTP 400 and advertise `HttpValidationProblemDetails` on the endpoint.
See the [HTTP response and endpoint metadata test](../tests/ZenValidation.Zendiator.Tests/HttpTests.cs).

## Share validation across handlers

Place a throwing attribute on the message for `SendAll`, `SendAllAsync`, `Publish`, `PublishAsync` and `StreamAsync`. A handler attribute applies only to that handler. An invalid stream request fails before the producer starts. Validate a cascaded message on its own route.

Resolve `IZendiator` through dependency injection. For multi-handler requests, the package generates an explicit interface method that scopes validation to one dispatch. Nested and concurrent dispatches each have their own scope.

Use immutable messages. Each handler receives the message that passed the common check.

The generator also forwards direct calls to `Mediator.SendAll` and `Mediator.SendAllAsync` through that interface. This applies in the project that registers the mediator, when the argument has the exact request type. It covers named compositions and the span overload. Use `IZendiator` for delegates, dynamic dispatch, calls from other assemblies, and arguments that require type inference or conversion. Those concrete calls can repeat validation on each branch.

## Use marker interfaces in Zendiator 2.1

Implement `IValidated` on a request with a `ValidationFailed` response case, or `IValidatedOrThrow` on a guarded request. Register the module in your composition.

```csharp
services.AddZenValidation();
services.AddZendiator(c => c.AddModule<ZenValidationModule>());
```

The module skips messages with explicit validation attributes. Zendiator reads module declarations in the registering project, so the package includes the declaration through `buildTransitive`.

## Reuse a standalone validator

Put `Order`, `Line` and `OrderValidator` from the [standalone example](../README.md#validate-a-collection-in-c) in a class library.
Add `using ZenValidation;` and reference only `ZenValidation` there. The library can call `OrderValidator.Validate(order)` directly.

Reference that library from a console app with `ZenValidation.Zendiator` and the DI container.
Keep the request, handler and marker interface in the app. This example uses the module to reject invalid orders before the handler runs.

```csharp
using Microsoft.Extensions.DependencyInjection;
using ZenValidation;
using ZenValidation.Zendiator;
using Zendiator;

var services = new ServiceCollection();
services.AddZenValidation();
services.AddZendiator(c => c.AddModule<ZenValidationModule>());
using var provider = services.BuildServiceProvider(validateScopes: true);
using var scope = provider.CreateScope();
var sender = scope.ServiceProvider.GetRequiredService<IZendiator>();
try
{
    sender.Send(new PlaceOrder(new Order("Ada", [new(2), new(0)])));
}
catch (ValidationException failure)
{
    Console.WriteLine(failure.Result[0].PropertyPath);
}

public sealed record PlaceOrder(Order Order) : ISyncRequest<int>, IValidatedOrThrow
{
    [Handler]
    public static int Handle(PlaceOrder request) => request.Order.Lines.Length;
}

[ZenValidator]
public sealed partial class PlaceOrderValidator : Validator<PlaceOrder>
{
    protected override void DefineRules(RuleBuilder<PlaceOrder> rules) =>
        rules.For(x => x.Order).NotNull().SetValidator<OrderValidator>();
}
```

The app prints `Order.Lines[1].Quantity`. The request validator reuses the same rules as the standalone call.

## Validate dynamic topics in Zendiator 2.1

Use [ZenValidation.Zendiator.PubSub](pubsub.md) for `TryPublish`, `PublishValidatedAsync` and publisher decorators.
The two adapters are independent. Install both when a project needs the features of both.

## Upgrade from ZenValidation 0.1.1

For existing routes, update `ZenValidation.Zendiator` to 0.2.0.
Align any direct references to Zendiator packages with [Zendiator 2.1.0](https://github.com/Htkym/zendiator/blob/v2.1.0/docs/upgrading.md) and rebuild the projects that generate routes.
Keep `ZenValidation.Zendiator` 0.1.1 if the application must stay on Zendiator 2.0.

If you used the local 2.1 preview, remove its package source and version overrides.
Add `ZenValidation.Zendiator.PubSub` for dynamic topics. Its extension methods keep the `ZenValidation.Zendiator.PubSub` namespace.
Standalone validators need no registration or package changes for Zendiator.

See the [native sample](../samples/ZenValidation.Zendiator.AotSmoke/Program.cs) and the [diagnostic reference](diagnostics.md).
