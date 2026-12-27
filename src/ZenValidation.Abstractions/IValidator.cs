using System.Diagnostics.CodeAnalysis;

namespace ZenValidation;

public interface IValidator<T>
{
    bool IsValid(in T instance, string? ruleSet = null);
    ValidationResult Validate(in T instance, string? ruleSet = null);
    ValidationResult ValidateFirst(in T instance, string? ruleSet = null);
    int ValidateTokens(in T instance, Span<ValidationToken> destination, string? ruleSet = null);
    PropertyMask GetAffectedMask(PropertyMask changedMask);
    ValidationResult ValidateMask(in T instance, PropertyMask targetMask, string? ruleSet = null);
    bool TryGetPropertyToken(ReadOnlySpan<char> propertyName, out PropertyToken<T> token);
    bool TryGetPropertyName(ushort propertyId, [NotNullWhen(true)] out string? propertyName);
}

public interface IAsyncValidator<T>
{
    ValueTask<ValidationResult> ValidateAsync(T instance, CancellationToken cancellationToken = default, string? ruleSet = null);
    ValueTask<ValidationResult> ValidateFirstAsync(T instance, CancellationToken cancellationToken = default, string? ruleSet = null);
    PropertyMask GetAffectedMask(PropertyMask changedMask);
    ValueTask<ValidationResult> ValidateMaskAsync(T instance, PropertyMask targetMask, CancellationToken cancellationToken = default, string? ruleSet = null);
    bool TryGetPropertyToken(ReadOnlySpan<char> propertyName, out PropertyToken<T> token);
    bool TryGetPropertyName(ushort propertyId, [NotNullWhen(true)] out string? propertyName);
}

public interface IKeyedValidator<TKey, TMessage> where TKey : notnull
{
    bool IsValid(in TKey key, in TMessage message);
    ValidationResult Validate(in TKey key, in TMessage message);
}

public interface IAsyncKeyedValidator<TKey, TMessage> where TKey : notnull
{
    ValueTask<ValidationResult> ValidateAsync(TKey key, TMessage message, CancellationToken cancellationToken = default);
}
