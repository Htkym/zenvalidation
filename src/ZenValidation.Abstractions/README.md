# ZenValidation.Abstractions

Use these dependency-free .NET 10 contracts in shared libraries that receive C# validators or return validation results.
They run on .NET 10 and .NET 11. Install [ZenValidation](https://github.com/Htkym/zenvalidation/blob/main/src/ZenValidation/README.md) in the project that generates validators.

## Consume a validator

```csharp
using ZenValidation;

public static class InputCheck
{
    public static ValidationResult Check<T>(IValidator<T> validator, T model)
        => validator.Validate(in model);
}
```

Iterate `ValidationResult` to read each error's `PropertyPath`, `ErrorCode`, `Message` and `Severity`.
Use `IAsyncValidator<T>.ValidateAsync` for asynchronous checks. `ValidationSchema<T>` describes generated constraints.

[Validator contracts](https://github.com/Htkym/zenvalidation/blob/main/src/ZenValidation.Abstractions/IValidator.cs) · [Results and tokens](https://github.com/Htkym/zenvalidation/blob/main/docs/getting-started.md#choose-a-return-type)

[日本語](https://github.com/Htkym/zenvalidation/blob/main/README.ja.md) · [Source and issues](https://github.com/Htkym/zenvalidation)
