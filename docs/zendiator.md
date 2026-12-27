# Validate Zendiator CQRS requests and notifications in C#

The public-dependency build targets Zendiator 2.0.0. The [2.1 development build](#build-against-a-local-zendiator-snapshot) adds modules, cascaded dispatch and dynamic topics.

Install `ZenValidation.Zendiator` in the project that registers the mediator. For console applications, also reference `Microsoft.Extensions.DependencyInjection`. ZenValidation.Zendiator includes the route analyzer. The `ZenValidation` and `Zendiator` dependencies supply both generators.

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

For a C# 15 response union on .NET 11, declare `public union Receipt(Accepted, ValidationFailed);`. Read the compact failure through `ValidationFailed.Result`. Accessing `Errors` creates and caches the dictionary. Zendiator.AspNetCore 2.1 maps this case to HTTP 400 and advertises `HttpValidationProblemDetails` on the endpoint.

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

## Validate dynamic topics in Zendiator 2.1

Import `Zendiator.PubSub` and `ZenValidation.Zendiator.PubSub`. Choose the API that matches the caller's failure handling.

For a typed result, use `publisher.TryPublish(in message, validator)` or `await publisher.PublishValidatedAsync(message, validator, token)`. For a keyed topic, pass the key first and supply an `IKeyedValidator<TKey, TMessage>`. Asynchronous publishers also accept asynchronous validators.

To throw on invalid input, decorate the publishers after registering all topics and mediator bridges.

```csharp
services.AddZendiatorPubSub(options =>
{
    options.AddTopic<Updated>();
    options.AddSyncTopic<Updated>();
    options.AddKeyedTopic<int, Updated>();
});
services.AddValidatedTopic<Updated>();
services.AddValidatedKeyedTopic<int, Updated>();
```

The decorators resolve `IValidator<Updated>` and `IKeyedValidator<int, Updated>`. Match the lifetime of the validator to the publisher. A singleton publisher cannot use a scoped validator.

The publisher checks the message once, even with zero subscribers. An invalid message reaches no subscribers. A subscriber exception propagates to the caller. The result-returning extensions reuse an existing decorator's check when both use the same validator instance.

For `UsePubSub()` with static subscribers, put the guard on the notification. The bridge runs after static handlers. A publisher decorator alone protects only dynamic subscribers. Choose one validation boundary per route to avoid duplicate checks at the bridge or HTTP endpoint.

## Build against a local Zendiator snapshot

A clean checkout uses Zendiator 2.0.0. To include 2.1 APIs, run the preparation script against a checkout containing commit `97e73414e911cb1b33a1fe3973c3280ba0b07805`.

```powershell
pwsh -NoProfile -File scripts/Prepare-Zendiator.ps1 -Repository ../zendiator
dotnet test --project tests/ZenValidation.Zendiator.Tests/ZenValidation.Zendiator.Tests.csproj -c Release
```

The script packs a Git archive under `artifacts/zendiator`. Its `2.1.0-local.97e7341` packages select the local build automatically. The integration package then uses version `0.1.0-local.97e7341`. Add `-p:ZendiatorVersion=2.0.0` to the build, test or pack command to use the public release.

See the [native sample](../samples/ZenValidation.Zendiator.AotSmoke/Program.cs) and the [diagnostic reference](diagnostics.md).
