# ZenValidation.Zendiator

Validate CQRS requests, notifications and streams before Zendiator handlers run.
The package supplies middleware, a registration module and a Roslyn route analyzer for .NET 10 and .NET 11.
It references ZenValidation and Zendiator 2.1.0. For standalone validation, install [ZenValidation](https://github.com/Htkym/zenvalidation/blob/main/src/ZenValidation/README.md) alone.

## Choose the failure contract

- `[ValidateInline]` returns a `Validated<T>` containing a success value or a `ValidationResult`.
- `[Validate]` returns a `ValidationFailed` case of a response union.
- `[ValidateOrThrow]` throws a `ValidationException` before dispatch.
- `[ValidateAsync]` and `[ValidateAsyncOrThrow]` await asynchronous rules.

Register the validator and the mediator in the application.

```csharp
services.AddZenValidation();
services.AddZendiator();
```

For marker interfaces, use `services.AddZendiator(c => c.AddModule<ZenValidationModule>())` in place of the second call.
Use `IZendiator` when calling `SendAll` or `SendAllAsync` across assemblies.
`ValidationFailed` implements `IValidationErrors` for HTTP 400 responses from Zendiator.AspNetCore.

Static notifications work with this package. For dynamic subscriptions, add [ZenValidation.Zendiator.PubSub](https://github.com/Htkym/zenvalidation/blob/main/docs/pubsub.md).

[Request example and route configuration](https://github.com/Htkym/zenvalidation/blob/main/docs/zendiator.md) · [Compiler diagnostics](https://github.com/Htkym/zenvalidation/blob/main/docs/diagnostics.md)

[日本語](https://github.com/Htkym/zenvalidation/blob/main/README.ja.md) · [Source and issues](https://github.com/Htkym/zenvalidation)
