using System.Numerics;
using System.Runtime.CompilerServices;

namespace ZenValidation.Reactive;

public sealed class ValidationSession<T> : IDisposable
{
    private readonly IValidator<T>? _sync;
    private readonly IAsyncValidator<T>? _async;
    private readonly Dictionary<ushort, List<ValidationError>> _errors = [];
    private FieldGenerations _generations;
    private readonly Lock _gate = new();
    private T? _model;
    private ulong _sequence;
    private ulong _nextSync;
    private ulong _lastFullGeneration;
    private bool _disposed;

    public ValidationSession(IValidator<T> validator) => _sync = validator ?? throw new ArgumentNullException(nameof(validator));

    public ValidationSession(IAsyncValidator<T> asyncValidator, IValidator<T>? syncPreValidator = null)
    {
        _async = asyncValidator ?? throw new ArgumentNullException(nameof(asyncValidator));
        _sync = syncPreValidator;
    }

    public bool HasErrors
    {
        get
        {
            lock (_gate)
            {
                foreach (var list in _errors.Values)
                    foreach (var error in list)
                        if (error.Severity == ValidationSeverity.Error)
                            return true;
                return false;
            }
        }
    }

    public IReadOnlyList<ValidationError> GetErrors()
    {
        lock (_gate)
            return _errors.Count == 0 ? [] : _errors.Values.SelectMany(static list => list).ToArray();
    }

    public IReadOnlyList<ValidationError> GetErrors(ushort propertyId)
    {
        lock (_gate)
            return _errors.TryGetValue(propertyId, out var list) ? list.ToArray() : [];
    }

    public PropertyMask ValidateFieldChanged(in T model, PropertyToken<T> changedProperty, string? ruleSet = null)
    {
        var validator = _sync ?? throw new InvalidOperationException("Use ValidateFieldChangedAsync for async validators.");
        var affected = validator.GetAffectedMask(changedProperty.Mask);
        var generation = Begin(model, affected);
        var result = validator.ValidateMask(in model, affected, ruleSet);
        return Commit(model, affected, generation, result);
    }

    public ValidationResult ValidateAll(in T model, string? ruleSet = null)
    {
        var validator = _sync ?? throw new InvalidOperationException("Use ValidateAllAsync for async validators.");
        var generation = Begin(model, PropertyMask.All);
        var result = validator.Validate(in model, ruleSet);
        Commit(model, PropertyMask.All, generation, result);
        return result;
    }

    public ValueTask<PropertyMask> ValidateFieldChangedAsync(T model, PropertyToken<T> changedProperty,
        CancellationToken cancellationToken = default, string? ruleSet = null)
        => ValidateChangedAsync(model, changedProperty.Mask, cancellationToken, ruleSet);

    public async ValueTask<PropertyMask> ValidateChangedAsync(T model, PropertyMask changed,
        CancellationToken cancellationToken = default, string? ruleSet = null)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var affected = _async?.GetAffectedMask(changed) ?? _sync!.GetAffectedMask(changed);
        var generation = Begin(model, affected);
        var result = _async is null
            ? _sync!.ValidateMask(in model, affected, ruleSet)
            : await _async.ValidateMaskAsync(model, affected, cancellationToken, ruleSet).ConfigureAwait(false);
        cancellationToken.ThrowIfCancellationRequested();
        return Commit(model, affected, generation, result);
    }

    public async ValueTask<ValidationResult> ValidateAllAsync(T model, CancellationToken cancellationToken = default, string? ruleSet = null)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var generation = Begin(model, PropertyMask.All);
        var result = _async is null
            ? _sync!.Validate(in model, ruleSet)
            : await _async.ValidateAsync(model, cancellationToken, ruleSet).ConfigureAwait(false);
        cancellationToken.ThrowIfCancellationRequested();
        Commit(model, PropertyMask.All, generation, result);
        return result;
    }

    private bool IsCurrent(T model) => typeof(T).IsValueType || ReferenceEquals(model, _model);

    private ulong Begin(T model, PropertyMask mask)
    {
        if (_async is null)
        {
            ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed), this);
            return Interlocked.Increment(ref _nextSync);
        }
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            Mark(model, mask, checked(_sequence + 1));
            return _sequence;
        }
    }

    private void Mark(T model, PropertyMask mask, ulong generation)
    {
        if (!IsCurrent(model))
        {
            _model = model;
            _errors.Clear();
            if (_sequence != 0)
                mask = PropertyMask.All;
        }
        _sequence = generation;
        if (mask == PropertyMask.All)
        {
            _lastFullGeneration = generation;
            return;
        }
        MarkBits(mask.Low, 0);
        MarkBits(mask.High, 64);

        void MarkBits(ulong bits, int offset)
        {
            while (bits != 0)
            {
                _generations[offset + BitOperations.TrailingZeroCount(bits)] = generation;
                bits &= bits - 1;
            }
        }
    }

    private PropertyMask Commit(T model, PropertyMask mask, ulong generation, in ValidationResult result)
    {
        lock (_gate)
        {
            if (_disposed)
                return default;
            if (_async is null && generation > _sequence)
                Mark(model, mask, generation);
            else if (!IsCurrent(model))
                return default;
            if (_sequence != generation)
                mask = KeepCurrentFields(mask, generation);
            if (mask.IsEmpty || result.IsValid && _errors.Count == 0)
                return mask;
            UpdateErrors(mask, result);
            return mask;
        }
    }

    private void UpdateErrors(PropertyMask mask, in ValidationResult result)
    {
        if (mask == PropertyMask.All)
            _errors.Clear();
        else if (_errors.Count > 0)
        {
            var clear = mask;
            while (!clear.IsEmpty)
                _errors.Remove(TakeBit(ref clear));
        }
        foreach (var error in result)
        {
            var id = error.PropertyId;
            if (!mask.Intersects(PropertyMask.FromBit(id)))
                continue;
            if (!_errors.TryGetValue(id, out var list))
                _errors[id] = list = new(1);
            list.Add(error);
        }
    }

    private PropertyMask KeepCurrentFields(PropertyMask pending, ulong generation)
    {
        if (generation < _lastFullGeneration)
            return default;
        PropertyMask mask = default;
        while (!pending.IsEmpty)
        {
            var bit = TakeBit(ref pending);
            if (_generations[bit] <= generation)
            {
                _generations[bit] = generation;
                mask |= PropertyMask.FromBit(bit);
            }
        }
        return mask;
    }

    private static ushort TakeBit(ref PropertyMask mask)
    {
        var (low, high) = mask;
        if (low != 0)
        {
            mask = new(low & (low - 1), high);
            return (ushort)BitOperations.TrailingZeroCount(low);
        }
        mask = new(0, high & (high - 1));
        return (ushort)(64 + BitOperations.TrailingZeroCount(high));
    }

    public void Dispose()
    {
        lock (_gate)
        {
            _disposed = true;
            _model = default;
            _errors.Clear();
        }
    }

    [InlineArray(128)]
    private struct FieldGenerations
    {
        private ulong _element0;
    }
}
