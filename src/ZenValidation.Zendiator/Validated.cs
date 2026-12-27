using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;

namespace ZenValidation.Zendiator;

[Union]
public readonly struct Validated<TValue> : IUnion
{
    private readonly TValue? _value;
    private readonly ValidationResult _failure;
    private readonly bool _isSuccess;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Validated(TValue value)
    {
        ArgumentNullException.ThrowIfNull(value);
        _value = value;
        _failure = default;
        _isSuccess = true;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Validated(in ValidationResult failure)
    {
        if (failure.IsValid)
            throw new ArgumentException("Failure result cannot be valid.", nameof(failure));
        _value = default;
        _failure = failure;
        _isSuccess = false;
    }

    public bool HasValue => _isSuccess || !_failure.IsValid;
    public bool IsValid => _isSuccess;

    public object? Value => _isSuccess ? _value : (!_failure.IsValid ? _failure : null);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool TryGetValue([MaybeNullWhen(false)] out TValue value)
    {
        value = _value;
        return _isSuccess;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool TryGetValue(out ValidationResult failure)
    {
        failure = _failure;
        return !_isSuccess && !_failure.IsValid;
    }

    public static implicit operator Validated<TValue>(TValue value) => new(value);
    public static implicit operator Validated<TValue>(in ValidationResult failure) => new(in failure);
}
