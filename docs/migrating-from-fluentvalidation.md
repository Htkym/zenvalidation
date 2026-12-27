# Migrate from FluentValidation to ZenValidation

Use this guide to port a C# validator one model at a time. ZenValidation generates checks at compile time.
Keep the DTO unchanged. Compare the returned property paths and error codes before switching your endpoint or form.

## Move rules out of the constructor

Consider this FluentValidation validator for a required name and a positive quantity.

```csharp
using FluentValidation;

public sealed record Line(string Name, int Quantity);

public sealed class LineValidator : AbstractValidator<Line>
{
    public LineValidator()
    {
        RuleFor(x => x.Name).NotEmpty().MaximumLength(32);
        RuleFor(x => x.Quantity).GreaterThan(0).WithErrorCode("POSITIVE");
    }
}
```

Install [ZenValidation](getting-started.md). Replace the validator with a partial class.
Keep each builder call in `DefineRules` so the generator can analyze it.

```csharp
using ZenValidation;

var result = LineValidator.Validate(new Line("Notebook", 0));
Console.WriteLine($"{result[0].PropertyPath} {result[0].ErrorCode}");

public sealed record Line(string Name, int Quantity);

[ZenValidator]
public sealed partial class LineValidator : Validator<Line>
{
    protected override void DefineRules(RuleBuilder<Line> rules)
    {
        rules.For(x => x.Name).NotEmpty().MaxLength(32);
        rules.For(x => x.Quantity).GreaterThan(0).WithErrorCode("POSITIVE");
    }
}
```

The example prints `Quantity POSITIVE`. A validator without constructor arguments exposes static methods and a shared `Instance`.

## Choose the corresponding API

| FluentValidation idiom | ZenValidation API |
| --- | --- |
| `AbstractValidator<T>` and `RuleFor` | `[ZenValidator]`, `Validator<T>` and `rules.For` |
| `MinimumLength` and `MaximumLength` | `MinLength` and `MaxLength` |
| `RuleForEach(x => x.Lines).ChildRules(...)` | `rules.For(x => x.Lines).ForEach<Line>(...)` |
| `SetValidator(new ChildValidator())` | `SetValidator<ChildValidator>()` |
| `When`, `Unless`, `RuleSet` | [Block or chain conditions and named rule sets](rules.md#control-evaluation) |
| `MustAsync` | [A predicate returning `ValueTask<bool>` and an async validator](rules.md#await-external-checks) |
| `result.Errors` | Iterate `result` or use `result.Count` and `result[index]` |
| `failure.PropertyName` | `error.PropertyPath` for the full path, including indices |
| `failure.ErrorMessage` | `error.Message` |
| `AddValidatorsFromAssemblyContaining` | [`services.AddZenValidation()` in the validator assembly](getting-started.md#register-validators) |

## Check behavior at the boundary

- Test null and blank input, minimum and maximum lengths, collection indices and [email format](rules.md). Email predicates can differ.
- Run conditions through `When` or `Unless`. The generator reports [ZVAL0002](diagnostics.md) for unsupported control flow inside `DefineRules`.
- Await validators that contain asynchronous rules, including rules in a child validator. Pass the caller's cancellation token.
- Decide whether warnings should block submission. A warning contributes to `ValidationResult.Count`. `ToDictionary()` excludes warnings by default.
- When both packages coexist, qualify `ZenValidation.IValidator<T>` to disambiguate the two interfaces.
