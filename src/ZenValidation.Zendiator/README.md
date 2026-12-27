# ZenValidation.Zendiator

Validate CQRS requests, notifications and streams before Zendiator handlers run.
The package supplies validation middleware and a Roslyn route analyzer for .NET 10 and .NET 11.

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

Use `IZendiator` when calling `SendAll` or `SendAllAsync` across assemblies.
The standard package targets Zendiator 2.0.0. Dynamic Pub/Sub requires a separate build against 2.1.

[Request example and route configuration](https://github.com/Htkym/zenvalidation/blob/main/docs/zendiator.md) · [Compiler diagnostics](https://github.com/Htkym/zenvalidation/blob/main/docs/diagnostics.md)

[日本語](https://github.com/Htkym/zenvalidation/blob/main/README.ja.md) · [Source and issues](https://github.com/Htkym/zenvalidation)
