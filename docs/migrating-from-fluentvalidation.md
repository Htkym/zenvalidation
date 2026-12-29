# Migrate from FluentValidation to ZenValidation

Use this guide to port a C# validator one model at a time. ZenValidation generates checks at compile time.
Keep the DTO unchanged. Compare the returned property paths and error codes before switching your endpoint or form.

## Convert a validator in the editor

Reference both FluentValidation and ZenValidation 0.3.0 in the project during migration.
[Install ZenValidation.CodeFixes](diagnostics.md#install-editor-fixes) with `PrivateAssets="all"`.
For an eligible class, open `ZVAL3001` and choose **Convert constructor rules to ZenValidation**.

The action handles a top-level, concrete, non-generic `AbstractValidator<T>` with only a public parameterless constructor.
Use direct `RuleFor(x => x.Member)` statements. Supported chains include null and empty checks, constant length bounds and basic comparisons against constants.
They can also set constant error codes and messages.

Port custom extensions, async rules, email checks, control flow and child validators by hand.
After conversion, update callers and dependency injection registrations. Compare error codes, message text and paths before removing FluentValidation.

The migration action leaves the whole constructor in place if a message needs a runtime placeholder such as `{PropertyValue}` or a token the preceding rule cannot supply.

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

For a manual migration, install [ZenValidation](getting-started.md) and replace the validator with a partial class.
The following console program shows the converted rules and a call to the generated entry point.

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
| `MinimumLength` and `MaximumLength` | Keep either name or use `MinLength` and `MaxLength`. |
| `WithName` and `WithMessage` | [Set a display name and expand supported placeholders](rules.md#set-a-display-name-and-message) at build time. |
| `IsEnumName<TEnum>()` | Match a declared enum name with exact casing. |
| `RuleForEach(x => x.Lines).ChildRules(...)` | `rules.For(x => x.Lines).ForEach<Line>(...)` |
| `SetValidator(new ChildValidator())` | `SetValidator<ChildValidator>()` |
| `When`, `Unless`, `RuleSet` | [Block or chain conditions and named rule sets](rules.md#control-evaluation) |
| `When(condition, ApplyConditionTo.CurrentValidator)` | Guard the preceding check with `When(condition, ZenValidation.ApplyConditionTo.CurrentValidator)`. |
| `MustAsync` | [Return `ValueTask<bool>` from a predicate](rules.md#await-external-checks) that takes `(value, ct)` or `(model, value, ct)`. |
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
- Check display names separately from field paths. `WithName` changes the label in a message and keeps the property path intact.
- Replace global validator options and runtime localization lookups with explicit rules and stable error codes. Localize the codes in your application.
