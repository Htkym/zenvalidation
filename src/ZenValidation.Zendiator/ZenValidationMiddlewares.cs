using System.Runtime.CompilerServices;
using global::Zendiator;

namespace ZenValidation.Zendiator;

[Middleware]
public sealed class ZenUnionValidationMiddleware<TRequest>(IValidator<TRequest> validator)
{
    public ValidationFailed? Before(in TRequest request, ValidateAttribute settings)
    {
        var result = settings.Evaluate(validator, in request);
        return result.IsValid ? null : new ValidationFailed(result);
    }
}

[Middleware]
public sealed class ZenInlineValidatedMiddleware<TRequest>(IValidator<TRequest> validator)
{
    public ValidationResult? Before(in TRequest request, ValidateInlineAttribute settings)
    {
        var result = settings.Evaluate(validator, in request);
        return result.IsValid ? null : result;
    }
}

[Middleware]
public sealed class ZenGuardValidationMiddleware<TRequest>(IValidator<TRequest> validator)
{
    public void Finally(in TRequest request, ValidateOrThrowAttribute settings, SendExitInfo exit) =>
        MultiValidation<TRequest>.Complete(in request, settings, exit.Success);

    public void Before(in TRequest request, ValidateOrThrowAttribute settings)
    {
        if (!MultiValidation<TRequest>.IsRepeat(in request, settings))
            settings.Evaluate(validator, in request).ThrowIfInvalid();
    }
}

[Middleware]
public sealed class ZenAsyncUnionValidationMiddleware<TRequest>(IAsyncValidator<TRequest> validator)
{
    public ValueTask<UnionOutcome<ValidationFailed>> BeforeAsync(
        TRequest request, ValidateAsyncAttribute settings, CancellationToken token)
    {
        var pending = settings.EvaluateAsync(validator, request, token);
        return pending.IsCompletedSuccessfully ? new(Outcome(pending.Result)) : AwaitOutcomeAsync(pending);
    }

    private static UnionOutcome<ValidationFailed> Outcome(ValidationResult result) =>
        result.IsValid ? default : new UnionOutcome<ValidationFailed>(new ValidationFailed(result));

    [AsyncMethodBuilder(typeof(PoolingAsyncValueTaskMethodBuilder<>))]
    private static async ValueTask<UnionOutcome<ValidationFailed>> AwaitOutcomeAsync(ValueTask<ValidationResult> pending) =>
        Outcome(await pending.ConfigureAwait(false));
}

[Middleware]
public sealed class ZenAsyncGuardValidationMiddleware<TRequest>(IAsyncValidator<TRequest> validator)
{
    public void Finally(in TRequest request, ValidateAsyncOrThrowAttribute settings, SendExitInfo exit) =>
        MultiValidation<TRequest>.Complete(in request, settings, exit.Success);

    public ValueTask BeforeAsync(TRequest request, ValidateAsyncOrThrowAttribute settings, CancellationToken token)
    {
        if (MultiValidation<TRequest>.IsRepeat(in request, settings))
            return default;
        var pending = settings.EvaluateAsync(validator, request, token);
        if (!pending.IsCompletedSuccessfully)
            return AwaitThrowAsync(pending);

        pending.Result.ThrowIfInvalid();
        return default;
    }

    [AsyncMethodBuilder(typeof(PoolingAsyncValueTaskMethodBuilder))]
    private static async ValueTask AwaitThrowAsync(ValueTask<ValidationResult> pending) =>
        (await pending.ConfigureAwait(false)).ThrowIfInvalid();
}

[Middleware]
public sealed class ZenConventionUnionMiddleware<TRequest, TResponse>(IValidator<TRequest> validator)
{
    public ValidationFailed? Before(in TRequest request)
    {
        var result = validator.Validate(in request);
        return result.IsValid ? null : new ValidationFailed(result);
    }
}

[Middleware]
public sealed class ZenConventionGuardMiddleware<TRequest>(IValidator<TRequest> validator)
{
    public void Finally(in TRequest request, SendExitInfo exit) =>
        MultiValidation<TRequest>.Complete(in request, typeof(IValidatedOrThrow), exit.Success);

    public void Before(in TRequest request)
    {
        if (!MultiValidation<TRequest>.IsRepeat(in request, typeof(IValidatedOrThrow)))
            validator.Validate(in request).ThrowIfInvalid();
    }
}
