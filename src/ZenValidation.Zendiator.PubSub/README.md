# ZenValidation.Zendiator.PubSub

Check a message once before a Zendiator.PubSub topic delivers it to any subscriber.
This package references ZenValidation and Zendiator.PubSub 2.2.0. Topics work independently of mediator registration and the ZenValidation.Zendiator adapter.

## Return a validation result

Run these commands in a .NET 11 console project. For .NET 10, use `Microsoft.Extensions.DependencyInjection` 10.0.0.

```sh
dotnet add package ZenValidation.Zendiator.PubSub --version 0.3.0
dotnet add package Microsoft.Extensions.DependencyInjection --version 11.0.0
```

Replace `Program.cs` with the following code and run `dotnet run`.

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

The program prints `Delivered 3, rejected 1`. The rejected message never reaches the subscriber.
For an asynchronous publisher, use `await publisher.PublishValidatedAsync(message, validator, token)`.
For a keyed topic, call `publisher.TryPublish(key, in message, keyedValidator)`.

## Reject invalid messages for every caller

For the same example, replace the topic registration with these calls before building the provider.

```csharp
services.AddZenValidation();
services.AddZendiatorPubSub(options => options.AddSyncTopic<StockChange>());
services.AddValidatedTopic<StockChange>();
```

The decorator uses a synchronous validator and throws `ValidationException` if an ordinary publish fails validation.
Register decorators after all topics and bridges. Use `AddValidatedKeyedTopic<TKey, TMessage>()` for keyed topics.

[Publisher options and lifetimes](https://github.com/Htkym/zenvalidation/blob/main/docs/pubsub.md) · [Forward notifications](https://github.com/Htkym/zenvalidation/blob/main/docs/pubsub.md#forward-mediator-notifications)

[日本語](https://github.com/Htkym/zenvalidation/blob/main/README.ja.md) · [Source and issues](https://github.com/Htkym/zenvalidation)
