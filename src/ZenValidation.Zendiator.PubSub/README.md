# ZenValidation.Zendiator.PubSub

Validate a message once before a Zendiator.PubSub topic delivers it to any subscriber.
This package brings in ZenValidation and Zendiator.PubSub 2.1.0 for .NET 10 and .NET 11.
Zendiator.PubSub includes the Zendiator runtime. You can use topics without registering a mediator or installing ZenValidation.Zendiator.

## Return a validation result

Import `ZenValidation.Zendiator.PubSub` and `Zendiator.PubSub`. Pass a generated validator to a synchronous publisher.

```csharp
var result = publisher.TryPublish(in message, StockChangeValidator.Instance);
if (!result.IsValid)
    Console.WriteLine(result[0].PropertyPath);
```

Use `PublishValidatedAsync` for an asynchronous publisher. For a keyed topic, pass the key before the message and use a keyed validator.

## Reject invalid messages for every caller

Register the validators with `services.AddZenValidation()` and the topics with `services.AddZendiatorPubSub(...)`.
Then call `services.AddValidatedTopic<StockChange>()` or `services.AddValidatedKeyedTopic<int, StockChange>()`.
The decorated publisher throws `ValidationException` before delivery if validation fails.

[Runnable topic example](https://github.com/Htkym/zenvalidation/blob/main/docs/pubsub.md) · [Mediator integration](https://github.com/Htkym/zenvalidation/blob/main/docs/zendiator.md) · [日本語](https://github.com/Htkym/zenvalidation/blob/main/README.ja.md)
