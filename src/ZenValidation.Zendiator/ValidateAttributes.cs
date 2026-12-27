using global::Zendiator;

namespace ZenValidation.Zendiator;

public interface IValidated;
public interface IValidatedOrThrow;

public abstract class ValidationSettingsAttribute : Attribute
{
    public string? RuleSet
    {
        get; init;
    }
    public bool FailFast
    {
        get; init;
    }

    internal ValidationResult Evaluate<T>(IValidator<T> validator, in T request) =>
        FailFast ? validator.ValidateFirst(in request, RuleSet) : validator.Validate(in request, RuleSet);

    internal ValueTask<ValidationResult> EvaluateAsync<T>(IAsyncValidator<T> validator, T request, CancellationToken token) =>
        FailFast ? validator.ValidateFirstAsync(request, token, RuleSet) : validator.ValidateAsync(request, token, RuleSet);
}

[AttributeUsage(AttributeTargets.Class | AttributeTargets.Struct, Inherited = false)]
[Middleware(typeof(ZenUnionValidationMiddleware<>))]
public sealed class ValidateAttribute : ValidationSettingsAttribute;

[AttributeUsage(AttributeTargets.Class | AttributeTargets.Struct, Inherited = false)]
[Middleware(typeof(ZenInlineValidatedMiddleware<>))]
public sealed class ValidateInlineAttribute : ValidationSettingsAttribute;

[AttributeUsage(AttributeTargets.Class | AttributeTargets.Struct | AttributeTargets.Method, Inherited = false)]
[Middleware(typeof(ZenGuardValidationMiddleware<>))]
public sealed class ValidateOrThrowAttribute : ValidationSettingsAttribute;

[AttributeUsage(AttributeTargets.Class | AttributeTargets.Struct, Inherited = false)]
[Middleware(typeof(ZenAsyncUnionValidationMiddleware<>))]
public sealed class ValidateAsyncAttribute : ValidationSettingsAttribute;

[AttributeUsage(AttributeTargets.Class | AttributeTargets.Struct | AttributeTargets.Method, Inherited = false)]
[Middleware(typeof(ZenAsyncGuardValidationMiddleware<>))]
public sealed class ValidateAsyncOrThrowAttribute : ValidationSettingsAttribute;
