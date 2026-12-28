using global::Zendiator;

namespace ZenValidation.Zendiator;

public sealed class ValidationFailed(ValidationResult result) : IValidationErrors
{
    private IReadOnlyDictionary<string, string[]>? _cachedErrors;

    public ValidationResult Result
    {
        get;
    } = result.IsValid
        ? throw new ArgumentException("A failure needs at least one validation error.", nameof(result))
        : result;

    public IReadOnlyDictionary<string, string[]> Errors => _cachedErrors ??= Result.ToDictionary();
}
