# ZenValidation rule reference for C#

For a complete example of DTO and collection validation, start with [the order tutorial](getting-started.md#validate-an-order).

Place `[ZenValidator]` on a partial class. Override `DefineRules` with direct builder calls.
The generator reads this method at build time. Use the [validation plan](getting-started.md#inspect-the-validation-plan) to inspect each rule's dependencies.
Keep `if` statements, loops, local variables and arbitrary extension methods outside `DefineRules`. Unsupported statements produce `ZVAL0002`.

| Rule | Contract |
| --- | --- |
| `NotNull`, `Null` | Require a value or its absence. |
| `NotEmpty`, `Empty` | Test whitespace, empty collections, `Guid.Empty` or the type's default value. |
| `Length`, `ExactLength`, `MinLength`, `MaxLength` | Count UTF-16 code units in strings and elements in arrays or collections with a supported `Count`. Bounds are inclusive. Null skips these checks. |
| `MinimumLength`, `MaximumLength` | Aliases for `MinLength` and `MaxLength` with the same error codes. |
| `Email` | Check one `@`, a dotted domain and lengths of 5–320 characters overall and at most 64 before `@`. Reject leading or trailing dots and forbidden separators. This is a format check. |
| `Matches` | Supply a constant regex or a parameterless regex factory such as a `GeneratedRegex` method. |
| `Equal`, `NotEqual` | Compare against a value or another member with the default equality comparer. |
| `GreaterThan`, `GreaterThanOrEqualTo`, `LessThan`, `LessThanOrEqualTo` | Compare values or select another property. Null target values skip ordering checks. |
| `InclusiveBetween`, `ExclusiveBetween` | Use closed or open bounds, respectively. |
| `PrecisionScale(p, s, ignoreTrailingZeros)` | Allow at most `p - s` integer digits and `s` fractional digits. |
| `IsInEnum` | Accept declared values or, for flags, combinations of known bits. |
| `IsEnumName<TEnum>()` | Match a string against the exact, case-sensitive names of declared enum members, including aliases. Null skips the check. |
| `Must`, `MustAsync` | Check the value, or the model and value. Async predicates receive a cancellation token and return `ValueTask<bool>`. |
| `SetValidator<TValidator>` | Apply child rules to a non-null value. Add `NotNull` if the child is mandatory. |
| `ForEach<T>`, `ForEachValue<T>` | Validate properties on each non-null element, or check each element directly, including nulls. |
| `ForMessage`, `MustMatch` | In a keyed validator, check the payload and the relation between its key and payload. |

Use constants for fixed bounds, codes and rule set names. Match a selector to a chain of members rooted in its parameter.
A missing intermediate object skips a nested selector. Check the object separately if it must exist.

For `List<T>`, `ICollection<T>` and `IReadOnlyCollection<T>`, length rules read `Count`.
For example, `rules.For(x => x.Lines).NotNull().Length(1, 20);` requires a collection with 1 to 20 items.
OpenAPI uses `minItems` and `maxItems` for [array schemas](blazor-aspnetcore.md#publish-generated-constraints).

## Control evaluation

`CascadeMode.Continue` is the default. Use `Cascade(CascadeMode.Stop)` on a chain or
`[ZenValidator(DefaultPropertyCascade = CascadeMode.Stop)]` on the class to skip subsequent checks after a failure.
`ValidateFirst` stops across all chains. A chain-level `When` or `Unless` applies to the whole chain.
A block-level condition applies to every chain inside the block.

Use `When(predicate, ApplyConditionTo.CurrentValidator)` to guard only the preceding check.
Here every reference must be present, but only expedited orders require eight characters.

```csharp
rules.For(x => x.Reference).NotEmpty().MinimumLength(8)
    .When(x => x.Expedited, ApplyConditionTo.CurrentValidator);
```

Omit the second argument or pass `ApplyConditionTo.AllValidators` for a chain-wide condition.
Use a block when several properties depend on the same condition.

```csharp
rules.When(x => x.Active, active =>
{
    active.For(x => x.End).GreaterThan(x => x.Start)
        .WithErrorCode("END_AFTER_START")
        .WithMessage("Choose an end date after the start date.");
});
rules.RuleSet("submit", submit => submit.For(x => x.Reference).NotEmpty());
```

When a validator defines named rule sets, omit `ruleSet` to run unnamed rules. Pass `"submit"` for that set or `"*"` for all sets.
A validator with no named sets always runs its default rules.
`WithSeverity`, `WithErrorCode` and `WithMessage` describe the preceding check.
Any emitted token makes `ValidationResult.IsValid` false. By default `ToDictionary()` and `ValidationSession.HasErrors` count only errors.
`ToDictionary(includeWarnings: true)` includes warnings and informational entries.
With no errors, `ToDictionary()` returns the shared empty dictionary even if the result contains warnings.

## Set a display name and message

`WithName` sets the display name for a chain. `PropertyName`, `PropertyPath` and field tokens keep the original member identity.

```csharp
rules.For(x => x.Reference).Length(2, 12)
    .WithName("Order code")
    .WithMessage("{PropertyName} must contain {MinLength} to {MaxLength} characters.");
```

The generator produces `Order code must contain 2 to 12 characters.` from the literal.
It also replaces `{ComparisonValue}` for equality and ordering checks against constants.
Unknown placeholders and placeholders without a constant argument stay literal.
For values available only at runtime, pass a message factory to `WithMessage`.

## Await external checks

```csharp
public record Registration(string Email);
public interface IAccounts
{
    ValueTask<bool> IsFreeAsync(string email, CancellationToken ct);
}

[ZenValidator]
public sealed partial class RegistrationRules(IAccounts accounts) : Validator<Registration>
{
    protected override void DefineRules(RuleBuilder<Registration> rules)
    {
        rules.For(x => x.Email).Cascade(CascadeMode.Stop)
            .NotEmpty().Email()
            .MustAsync((email, ct) => accounts.IsFreeAsync(email, ct))
            .WithErrorCode("EMAIL_IN_USE");
    }
}
```

Resolve `IAsyncValidator<Registration>` and await `ValidateAsync` or `ValidateFirstAsync`.
Use `MustAsync((value, ct) => ...)` for a single property or `MustAsync((model, value, ct) => ...)` for a model-dependent check.
An async child also makes its parent asynchronous. Synchronous rules run before external checks in the same scope.
A malformed email in the example returns synchronously without calling the account service.
Await each returned `ValueTask` once. Keep inputs stable during validation and keep predicates free of side effects.
A uniqueness check still needs a database constraint to prevent concurrent writes.

## Revalidate a form

Use `ZenValidation.Reactive.ValidationSession<T>` for one form and dispose it when the form closes.
Look up a token with `TryGetPropertyToken` or use `MyValidator.Members.Start`.
Call `ValidateFieldChanged` or await `ValidateFieldChangedAsync` after an edit.
The returned mask contains the fields whose results the session committed. Read current errors with `GetErrors(id)`.

`GetAffectedMask` includes dependent fields. A comparison of `End` against `Start` adds `End` to the mask when `Start` changes.
Passing the whole model into an opaque operation can trigger a conservative full pass.
The mask tracks 128 positions. Larger models fall back to full validation.
A newer edit, model replacement or disposal prevents an older result from overwriting the affected entries.
Use the session store for current UI state. The result returned by `ValidateAllAsync` describes the call's own input.

See [Blazor and Minimal APIs](blazor-aspnetcore.md) for submission, schema and error handling.
