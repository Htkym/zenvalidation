using System.Buffers;

namespace ZenValidation.Internal;

public struct AsyncValidationCollector
{
    private ValidationToken _first;
    private ValidationToken[]? _rest;
    private List<string?>? _messages;
    private List<int[]?>? _indices;
    public int Count { get; private set; }

    public void Add(int descriptorId, int index0 = -1, int index1 = -1) => Append(new(descriptorId, index0, index1));

    public void AddDynamic(int descriptorId, string? message, int index0 = -1, int index1 = -1, int[]? deepIndices = null)
    {
        _messages ??= [];
        _indices ??= [];
        Append(new(descriptorId, index0, index1, _messages.Count));
        _messages.Add(message);
        _indices.Add(deepIndices);
    }

    public void AddChild(ValidationError error, ValidationChildPath path, int first = -1, int second = -1)
    {
        var token = path.Map(error.Token, first, second);
        if (token.DynamicSlot < 0) Append(token);
        else AddDynamic(token.DescriptorId, error.Message, token.Index0, token.Index1);
    }

    private void Append(ValidationToken token)
    {
        if (Count == 0) _first = token;
        else
        {
            _rest ??= ArrayPool<ValidationToken>.Shared.Rent(16);
            if (Count > _rest.Length)
            {
                var next = ArrayPool<ValidationToken>.Shared.Rent(Count * 2);
                _rest.CopyTo(next, 0);
                ArrayPool<ValidationToken>.Shared.Return(_rest);
                _rest = next;
            }
            _rest[Count - 1] = token;
        }
        Count++;
    }

    public readonly bool Failed(int start, int end, int i = -1, int j = -1)
    {
        for (var k = 0; k < Count; k++)
        {
            var t = k == 0 ? _first : _rest![k - 1];
            if (t.DescriptorId >= start && t.DescriptorId <= end && t.Index0 == i && t.Index1 == j)
                return true;
        }
        return false;
    }

    public readonly ValidationResult ToResult()
    {
        var rest = Count > 1 ? _rest.AsSpan(0, Count - 1).ToArray() : null;
        return new(in _first, _messages == null ? rest : new ValidationDynamicPayload(rest, _messages.ToArray(), _indices?.ToArray()));
    }

    public void Dispose()
    {
        if (_rest != null) ArrayPool<ValidationToken>.Shared.Return(_rest);
        this = default;
    }
}

