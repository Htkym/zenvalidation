using System.Buffers;
using System.Runtime.CompilerServices;

namespace ZenValidation.Internal;

public ref struct ValidationBuffer
{
    private Span<ValidationToken> _span;
    private ValidationToken[]? _rented;
    private List<string?>? _dynamicMessages;
    private List<int[]?>? _deepIndices;
    private int _count;
    private readonly bool _failFast;
    private readonly bool _truncate;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValidationBuffer(Span<ValidationToken> initialBuffer, bool failFast = false, bool truncate = false)
    {
        _span = initialBuffer;
        _rented = null;
        _dynamicMessages = null;
        _deepIndices = null;
        _count = 0;
        _failFast = failFast;
        _truncate = truncate;
    }

    public void Prefix(int offset, ValidationChildPath path, scoped ReadOnlySpan<int> indices)
    {
        for (int i = offset; i < Math.Min(_count, _span.Length); i++)
        {
            var original = _span[i];
            var token = path.Map(original, indices);
            var slot = token.DynamicSlot;
            if (!_truncate && path.Combine(original, indices, slot < 0 ? null : _deepIndices![slot]) is { } deep)
            {
                if (slot < 0)
                {
                    _dynamicMessages ??= [];
                    _deepIndices ??= [];
                    token = token with
                    {
                        DynamicSlot = _deepIndices.Count
                    };
                    _dynamicMessages.Add(null);
                    _deepIndices.Add(deep);
                }
                else
                    _deepIndices![slot] = deep;
            }
            _span[i] = token;
        }
    }

    public readonly int Count => _count;
    public readonly bool TokensOnly => _truncate;
    public readonly bool ShouldStop => _failFast && _count > 0;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Add(int descriptorId, int index0 = -1, int index1 = -1)
    {
        int idx = _count;
        var span = _span;
        if ((uint)idx < (uint)span.Length)
        {
            span[idx] = new ValidationToken(descriptorId, index0, index1);
            _count = idx + 1;
            return;
        }
        if (_truncate)
        {
            _count++;
            return;
        }
        GrowAndAdd(new ValidationToken(descriptorId, index0, index1));
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public void AddDynamic(int descriptorId, string? customMessage, int index0 = -1, int index1 = -1, int[]? deepIndices = null)
    {
        if (_truncate)
        {
            Add(descriptorId, index0, index1);
            return;
        }
        _dynamicMessages ??= [];
        _deepIndices ??= [];
        int slot = _dynamicMessages.Count;
        _dynamicMessages.Add(customMessage);
        _deepIndices.Add(deepIndices);

        var token = new ValidationToken(descriptorId, index0, index1, slot);
        if ((uint)_count < (uint)_span.Length)
        {
            _span[_count++] = token;
            return;
        }
        GrowAndAdd(in token);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private void GrowAndAdd(in ValidationToken token)
    {
        _span = Grow(_span, ref _rented);
        _span[_count++] = token;
    }

    public static ValidationToken[] Grow(scoped ReadOnlySpan<ValidationToken> written, ref ValidationToken[]? rented)
    {
        var next = ArrayPool<ValidationToken>.Shared.Rent(Math.Max(checked(written.Length * 2), 16));
        written.CopyTo(next);
        if (rented != null)
            ArrayPool<ValidationToken>.Shared.Return(rented);
        return rented = next;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValidationResult ToResult()
    {
        int count = _count;
        if (count == 0)
        {
            ReleasePool();
            return default;
        }
        if (count == 1 && _dynamicMessages is null)
        {
            var first = _span[0];
            ReleasePool();
            return new ValidationResult(in first);
        }
        return ToResultSlow(count);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private ValidationResult ToResultSlow(int count)
    {
        var written = _span[..count];
        var first = written[0];
        ValidationToken[]? rest = count > 1 ? written[1..].ToArray() : null;
        ReleasePool();

        if (_dynamicMessages is null)
        {
            return new ValidationResult(in first, rest);
        }
        var payload = new ValidationDynamicPayload(rest, _dynamicMessages.ToArray(), _deepIndices?.ToArray());
        return new ValidationResult(in first, payload);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public int CopyTo(Span<ValidationToken> destination)
    {
        int count = _count;
        int copied = Math.Min(count, destination.Length);
        if (copied > 0)
        {
            _span[..copied].CopyTo(destination);
        }
        ReleasePool();
        return count;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Dispose() => ReleasePool();

    private void ReleasePool()
    {
        if (_rented is not null)
        {
            ArrayPool<ValidationToken>.Shared.Return(_rented, clearArray: false);
            _rented = null;
            _span = default;
            _count = 0;
        }
    }
}
