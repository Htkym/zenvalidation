using System.Collections.Concurrent;

namespace ZenValidation.Internal;

public sealed class ValidationChildPath(ushort propertyId, string prefix, byte arity)
{
    private readonly ConcurrentDictionary<int, int> _mapped = new();

    internal ValidationToken Map(ValidationToken token, ReadOnlySpan<int> indices)
    {
        var id = _mapped.GetOrAdd(token.DescriptorId, static (id, self) => self.MapDescriptor(id), this);
        return new(id, arity == 0 ? token.Index0 : indices[0], arity switch
        {
            0 => token.Index1,
            1 => token.Index0,
            _ => indices[1]
        }, token.DynamicSlot);
    }

    internal int[]? Combine(ValidationToken child, ReadOnlySpan<int> indices, int[]? childIndices)
    {
        if (arity == 0)
            return childIndices;
        int count = arity + child.Descriptor.PathArity;
        if (count <= 2)
            return null;
        var all = new int[count];
        indices.CopyTo(all);
        if (childIndices != null)
            childIndices.CopyTo(all, arity);
        else
        {
            if (arity < count)
                all[arity] = child.Index0;
            if (arity + 1 < count)
                all[arity + 1] = child.Index1;
        }
        return all;
    }

    private int MapDescriptor(int id)
    {
        var d = ValidationDescriptorRegistry.Get(id);
        var template = d.PathTemplate;
        for (int i = d.PathArity - 1; i >= 0 && arity > 0; i--)
            template = template.Replace("{" + i + "}", "{" + (arity + i) + "}", StringComparison.Ordinal);
        return ValidationDescriptorRegistry.RegisterBlock([new(propertyId, d.PropertyName, prefix + "." + template,
            d.ErrorCode, d.DefaultMessage, checked((byte)(arity + d.PathArity)), d.Severity)]);
    }
}
