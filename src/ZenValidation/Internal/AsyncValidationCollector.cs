using System.Buffers;

namespace ZenValidation.Internal;

public struct AsyncValidationCollector
{
    private ValidationToken _first;
    private ValidationToken[]? _rest;
    private List<string?>? _messages;
    private List<int[]?>? _indices;
    public int Count
    {
        get; private set;
    }

    public void Add(int descriptorId, int index0 = -1, int index1 = -1) => Append(new(descriptorId, index0, index1));

    public void AddDynamic(int descriptorId, string? message, int index0 = -1, int index1 = -1, int[]? deepIndices = null)
    {
        _messages ??= [];
        _indices ??= [];
        Append(new(descriptorId, index0, index1, _messages.Count));
        _messages.Add(message);
        _indices.Add(deepIndices);
    }

    public void AddChild(ValidationError error, ValidationChildPath path, ReadOnlySpan<int> indices)
    {
        var token = path.Map(error.Token, indices);
        var deep = path.Combine(error.Token, indices, error.DeepIndices);
        if (token.DynamicSlot < 0 && deep == null)
            Append(token);
        else
            AddDynamic(token.DescriptorId, error.Message, token.Index0, token.Index1, deep);
    }

    private void Append(ValidationToken token)
    {
        if (Count == 0)
            _first = token;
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

    private int _stoppedGroup;
    private int _index0;
    private int _index1;
    private List<(int Group, int[] Indices)>? _otherStops;

    public void Stop(int group, ReadOnlySpan<int> indices)
    {
        if (_stoppedGroup == 0 && indices.Length <= 2)
        {
            _stoppedGroup = group + 1;
            _index0 = indices.Length > 0 ? indices[0] : -1;
            _index1 = indices.Length > 1 ? indices[1] : -1;
        }
        else
            (_otherStops ??= []).Add((group, indices.ToArray()));
    }

    public readonly bool Stopped(int group, ReadOnlySpan<int> indices)
    {
        if (_stoppedGroup == group + 1 && indices.Length <= 2 &&
            (indices.Length == 0 || indices[0] == _index0) && (indices.Length < 2 || indices[1] == _index1))
            return true;
        if (_otherStops != null)
            foreach (var stop in _otherStops)
                if (stop.Group == group && indices.SequenceEqual(stop.Indices))
                    return true;
        return false;
    }

    public readonly ValidationResult ToResult()
    {
        var rest = Count > 1 ? _rest.AsSpan(0, Count - 1).ToArray() : null;
        return new(in _first, _messages == null ? rest : new ValidationDynamicPayload(rest, _messages.ToArray(), _indices?.ToArray()));
    }

    public void Dispose()
    {
        if (_rest != null)
            ArrayPool<ValidationToken>.Shared.Return(_rest);
        this = default;
    }
}
