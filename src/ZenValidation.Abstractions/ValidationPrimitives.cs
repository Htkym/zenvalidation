using System.Numerics;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;

namespace ZenValidation;

public enum ValidationSeverity : byte
{
    Error = 0,
    Warning = 1,
    Info = 2
}

public enum CascadeMode : byte
{
    Continue = 0,
    Stop = 1
}

public sealed class ValidationRuleDescriptor
{
    public ValidationRuleDescriptor(
        ushort propertyId,
        string propertyName,
        string pathTemplate,
        string errorCode,
        string defaultMessage,
        byte pathArity = 0,
        ValidationSeverity severity = ValidationSeverity.Error)
    {
        PropertyId = propertyId;
        PropertyName = propertyName;
        PathTemplate = pathTemplate;
        ErrorCode = errorCode;
        DefaultMessage = defaultMessage;
        PathArity = pathArity;
        Severity = severity;

        if (pathArity == 1)
        {
            int open = pathTemplate.IndexOf("[{0}]", StringComparison.Ordinal);
            PathPrefix = open >= 0 ? pathTemplate[..open] : pathTemplate;
            PathSuffix = open >= 0 ? pathTemplate[(open + 5)..] : string.Empty;
        }
        else
        {
            PathPrefix = pathTemplate;
            PathSuffix = string.Empty;
        }
    }

    public ushort PropertyId
    {
        get;
    }
    public ValidationSeverity Severity
    {
        get;
    }
    public byte PathArity
    {
        get;
    }
    public string PropertyName
    {
        get;
    }
    public string PathTemplate
    {
        get;
    }
    internal CompositeFormat IndexedPathFormat => field ??= CompositeFormat.Parse(PathTemplate);
    public string PathPrefix
    {
        get;
    }
    public string PathSuffix
    {
        get;
    }
    public string ErrorCode
    {
        get;
    }
    public string DefaultMessage
    {
        get;
    }
}

public static class ValidationDescriptorRegistry
{
    private static readonly object Gate = new();
    private static ValidationRuleDescriptor[] s_items = CreateInitial();
    private static int s_count = 1;

    private static ValidationRuleDescriptor[] CreateInitial()
    {
        var table = new ValidationRuleDescriptor[128];
        table[0] = new ValidationRuleDescriptor(0, string.Empty, string.Empty, string.Empty, string.Empty);
        return table;
    }

    public static int RegisterBlock(ReadOnlySpan<ValidationRuleDescriptor> descriptors)
    {
        if (descriptors.IsEmpty)
            return 0;
        lock (Gate)
        {
            int baseId = s_count;
            int required = baseId + descriptors.Length;
            if (required > s_items.Length)
            {
                int nextCap = Math.Max(s_items.Length * 2, required);
                var next = new ValidationRuleDescriptor[nextCap];
                Array.Copy(s_items, next, baseId);
                descriptors.CopyTo(next.AsSpan(baseId));
                Volatile.Write(ref s_items, next);
            }
            else
            {
                descriptors.CopyTo(s_items.AsSpan(baseId));
            }
            s_count = required;
            return baseId;
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static ValidationRuleDescriptor Get(int descriptorId) => Volatile.Read(ref s_items)[descriptorId];
}

[StructLayout(LayoutKind.Sequential)]
public readonly record struct ValidationToken(
    int DescriptorId,
    int Index0 = -1,
    int Index1 = -1,
    int DynamicSlot = -1)
{
    public ValidationRuleDescriptor Descriptor
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => ValidationDescriptorRegistry.Get(DescriptorId);
    }
}

internal sealed class ValidationDynamicPayload(
    ValidationToken[]? restTokens,
    string?[]? messages,
    int[]?[]? deepIndices)
{
    public ValidationToken[]? RestTokens { get; } = restTokens;
    public string?[]? Messages { get; } = messages;
    public int[]?[]? DeepIndices { get; } = deepIndices;
}

public readonly struct ValidationError
{
    private readonly ValidationToken _token;
    private readonly ValidationDynamicPayload? _dynamic;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal ValidationError(in ValidationToken token, ValidationDynamicPayload? dynamicPayload)
    {
        _token = token;
        _dynamic = dynamicPayload;
    }

    public ValidationToken Token => _token;
    internal int[]? DeepIndices => _token.DynamicSlot < 0 ? null : _dynamic?.DeepIndices?[_token.DynamicSlot];
    public ushort PropertyId => _token.Descriptor.PropertyId;
    public string PropertyName => _token.Descriptor.PropertyName;
    public string ErrorCode => _token.Descriptor.ErrorCode;
    public ValidationSeverity Severity => _token.Descriptor.Severity;
    public int Index0 => _token.Index0;
    public int Index1 => _token.Index1;

    public string Message
    {
        get
        {
            if (_token.DynamicSlot >= 0 && _dynamic?.Messages is { } msgs &&
                (uint)_token.DynamicSlot < (uint)msgs.Length && msgs[_token.DynamicSlot] is { } custom)
            {
                return custom;
            }
            return _token.Descriptor.DefaultMessage;
        }
    }

    public string PropertyPath
    {
        get
        {
            var d = _token.Descriptor;
            if (d.PathArity == 0)
                return d.PathTemplate;
            if (d.PathArity == 1)
                return $"{d.PathPrefix}[{_token.Index0}]{d.PathSuffix}";
            if (d.PathArity == 2)
                return string.Format(null, d.IndexedPathFormat, _token.Index0, _token.Index1);
            if (_token.DynamicSlot >= 0 && _dynamic?.DeepIndices is { } deep &&
                (uint)_token.DynamicSlot < (uint)deep.Length && deep[_token.DynamicSlot] is { } indices)
            {
                var boxed = new object[indices.Length];
                for (int i = 0; i < indices.Length; i++)
                    boxed[i] = indices[i];
                return string.Format(d.PathTemplate, boxed);
            }
            return d.PathTemplate;
        }
    }
}

[StructLayout(LayoutKind.Sequential)]
public readonly struct ValidationResult
{
    private readonly ValidationToken _first;
    private readonly object? _payload;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal ValidationResult(in ValidationToken first, object? payload = null)
    {
        _first = first;
        _payload = payload;
    }

    public static ValidationResult Valid => default;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static ValidationResult FromFailures(int baseId, ulong bits)
    {
        if (bits == 0)
            return default;
        var first = new ValidationToken(baseId + BitOperations.TrailingZeroCount(bits));
        bits &= bits - 1;
        return new(in first, bits == 0 ? null : Remaining(baseId, bits));
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static ValidationResult FromIndexedFailures(int baseId, ulong bits, ulong higher, int prefix, int stride)
    {
        if ((bits | higher) == 0)
            return default;
        var first = IndexedToken(baseId, ref bits, ref higher, prefix, stride);
        if ((bits | higher) == 0)
            return new(in first);
        var tokens = new ValidationToken[BitOperations.PopCount(bits) + BitOperations.PopCount(higher)];
        for (int i = 0; i < tokens.Length; i++)
            tokens[i] = IndexedToken(baseId, ref bits, ref higher, prefix, stride);
        return new(in first, tokens);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static ValidationToken IndexedToken(int baseId, ref ulong bits, ref ulong higher, int prefix, int stride)
    {
        int bit;
        if (bits != 0)
        {
            bit = BitOperations.TrailingZeroCount(bits);
            bits &= bits - 1;
        }
        else
        {
            bit = 64 + BitOperations.TrailingZeroCount(higher);
            higher &= higher - 1;
        }
        if (bit < prefix)
            return new(baseId + bit);
        var position = (uint)(bit - prefix);
        return new(baseId + prefix + (int)(position % (uint)stride), (int)(position / (uint)stride));
    }

    private static ValidationToken[] Remaining(int baseId, ulong bits)
    {
        var tokens = new ValidationToken[BitOperations.PopCount(bits)];
        for (int i = 0; i < tokens.Length; i++)
        {
            tokens[i] = new(baseId + BitOperations.TrailingZeroCount(bits));
            bits &= bits - 1;
        }
        return tokens;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static ValidationResult FromTokens(ValidationToken first, ReadOnlySpan<ValidationToken> rest)
        => new(in first, rest.Length switch
        {
            0 => null,
            1 => new[] { rest[0] },
            2 => new[] { rest[0], rest[1] },
            3 => new[] { rest[0], rest[1], rest[2] },
            _ => rest.ToArray()
        });

    public static ValidationResult FromToken(ValidationToken token) => new(in token);

    public bool IsValid
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => _first.DescriptorId == 0;
    }

    public int Count
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get
        {
            if (_first.DescriptorId == 0)
                return 0;
            if (_payload is null)
                return 1;
            if (_payload is ValidationToken[] arr)
                return 1 + arr.Length;
            var dyn = (ValidationDynamicPayload)_payload;
            return 1 + (dyn.RestTokens?.Length ?? 0);
        }
    }

    public ValidationError this[int index]
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get
        {
            if (_first.DescriptorId != 0)
            {
                var dyn = _payload as ValidationDynamicPayload;
                if (index == 0)
                    return new ValidationError(in _first, dyn);
                var rest = _payload as ValidationToken[] ?? dyn?.RestTokens;
                if (rest is not null && (uint)(index - 1) < (uint)rest.Length)
                {
                    return new ValidationError(in rest[index - 1], dyn);
                }
            }
            ThrowOutOfRange();
            return default;
        }
    }

    public Enumerator GetEnumerator() => new(in this);

    public void ThrowIfInvalid()
    {
        if (!IsValid)
            ThrowValidationException(in this);
    }

    public IReadOnlyDictionary<string, string[]> ToDictionary(bool includeWarnings = false)
        => IsValid ? EmptyDictionary.Instance : BuildDictionary(includeWarnings);

    private IReadOnlyDictionary<string, string[]> BuildDictionary(bool includeWarnings)
    {
        Dictionary<string, List<string>>? temp = null;
        foreach (var err in this)
        {
            if (!includeWarnings && err.Severity != ValidationSeverity.Error)
                continue;
            temp ??= new(Count, StringComparer.Ordinal);
            ref var list = ref CollectionsMarshal.GetValueRefOrAddDefault(temp, err.PropertyPath, out _);
            (list ??= new(1)).Add(err.Message);
        }
        if (temp is null)
            return EmptyDictionary.Instance;
        var result = new Dictionary<string, string[]>(temp.Count, StringComparer.Ordinal);
        foreach (var pair in temp)
            result[pair.Key] = pair.Value.ToArray();
        return result;
    }

    [DoesNotReturn]
    private static void ThrowOutOfRange() => throw new ArgumentOutOfRangeException("index");

    [DoesNotReturn]
    private static void ThrowValidationException(in ValidationResult result) => throw new ValidationException(result);

    public struct Enumerator
    {
        private readonly ValidationResult _result;
        private int _index;
        private readonly int _count;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal Enumerator(in ValidationResult result)
        {
            _result = result;
            _index = -1;
            _count = result.Count;
        }

        public readonly ValidationError Current => _result[_index];

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public bool MoveNext() => ++_index < _count;
    }

    private static class EmptyDictionary
    {
        public static readonly IReadOnlyDictionary<string, string[]> Instance =
            System.Collections.ObjectModel.ReadOnlyDictionary<string, string[]>.Empty;
    }
}

public sealed class ValidationException(ValidationResult result)
    : Exception(BuildSummary(in result))
{
    public ValidationResult Result { get; } = result;

    private static string BuildSummary(in ValidationResult result)
        => result.Count == 1
            ? $"Validation failed: {result[0].PropertyPath}: {result[0].Message}"
            : $"Validation failed with {result.Count} errors.";
}
