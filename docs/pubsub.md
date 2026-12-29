# Validate Zendiator.PubSub topics in C#

Use `ZenValidation.Zendiator.PubSub` when subscribers join and leave at runtime.
It references `ZenValidation` and `Zendiator.PubSub` 2.2.0. [Zendiator.PubSub](https://github.com/Htkym/zendiator/blob/v2.2.0/src/Zendiator.PubSub/Zendiator.PubSub.csproj) brings in the Zendiator runtime.
You can publish and subscribe without installing `ZenValidation.Zendiator` or calling `AddZendiator()`.
For requests or static notifications, see [Zendiator routes](zendiator.md).

## Validate once before delivery

Start with a .NET 10 or .NET 11 console project. Add the topic package and the DI container.
To try the package from a checkout, [build a local NuGet feed](getting-started.md#build-a-local-nuget-feed).
Use `Microsoft.Extensions.DependencyInjection` 10.0.0 for .NET 10 or 11.0.0 for .NET 11.

```sh
dotnet add package ZenValidation.Zendiator.PubSub --version 0.3.0
dotnet add package Microsoft.Extensions.DependencyInjection --version 11.0.0
```

Replace `Program.cs` with this example. The subscriber adds each accepted quantity to a running total.

```csharp
using Microsoft.Extensions.DependencyInjection;
using ZenValidation;
using ZenValidation.Zendiator.PubSub;
using Zendiator;
using Zendiator.PubSub;

var services = new ServiceCollection();
services.AddZendiatorPubSub(options => options.AddSyncTopic<StockChange>());
using var provider = services.BuildServiceProvider(validateScopes: true);
using var scope = provider.CreateScope();
var publisher = scope.ServiceProvider.GetRequiredService<ISyncPublisher<StockChange>>();
var subscriber = scope.ServiceProvider.GetRequiredService<ISyncSubscriber<StockChange>>();
var delivered = 0;
using var subscription = subscriber.Subscribe((in StockChange change) => delivered += change.Quantity);

var accepted = new StockChange(3);
var invalid = new StockChange(-1);
var validator = StockChangeValidator.Instance;
publisher.TryPublish(in accepted, validator).ThrowIfInvalid();
var rejected = publisher.TryPublish(in invalid, validator);
Console.WriteLine($"Delivered {delivered}, rejected {rejected.Count}");

public readonly record struct StockChange(int Quantity);

[ZenValidator]
public sealed partial class StockChangeValidator : Validator<StockChange>
{
    protected override void DefineRules(RuleBuilder<StockChange> rules) =>
        rules.For(x => x.Quantity).GreaterThan(0);
}
```

Run `dotnet run`. Expect `Delivered 3, rejected 1`. The publisher validates once even when nobody subscribes.
Any failure, including a warning or informational entry, prevents delivery. Inspect the returned `ValidationResult` to decide what to report.
Exceptions from subscribers propagate to the caller.

## Choose how to handle failures

| Goal | API |
| --- | --- |
| Inspect a synchronous result | `publisher.TryPublish(in message, validator)` |
| Await a result | `await publisher.PublishValidatedAsync(message, validator, token)` |
| Check the routing key against the payload | `publisher.TryPublish(key, in message, keyedValidator)` |
| Enforce validation on every publish | Register a decorator with `AddValidatedTopic<T>()` or `AddValidatedKeyedTopic<TKey, T>()` |

Keyed topics use `IKeyedValidator<TKey, TMessage>`. Asynchronous publishers also accept `IAsyncValidator<TMessage>` or `IAsyncKeyedValidator<TKey, TMessage>`.
Use the result-returning methods when callers need error details or a rule awaits external work.

## Enforce validation for all publishers

For the example above, replace the service registration with these calls.

```csharp
services.AddZenValidation();
services.AddZendiatorPubSub(options => options.AddSyncTopic<StockChange>());
services.AddValidatedTopic<StockChange>();
```

Register the decorator after all topics and mediator bridges, before building the service provider. It resolves a synchronous validator and throws `ValidationException` before delivering invalid input.
Match the validator lifetime to the publisher. A singleton publisher cannot use a scoped validator.
The result-returning overloads that take a synchronous validator reuse the decorator's check when both use the same validator instance.

## Forward mediator notifications

Install both `ZenValidation.Zendiator` and `ZenValidation.Zendiator.PubSub` when you validate both routes and topics.
With `UsePubSub()`, the mediator calls static handlers before forwarding the notification to dynamic subscribers.
Put `[ValidateOrThrow]` on the notification to reject it before either group runs.
A topic decorator protects only the dynamic subscribers. Choose one place to validate a forwarded message to avoid duplicate checks.

See [Zendiator.PubSub registration and lifetimes](https://github.com/Htkym/zendiator/blob/v2.2.0/docs/pubsub.md) and the [combined Native AOT example](../samples/ZenValidation.Zendiator.AotSmoke/Program.cs).
