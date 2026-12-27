using System.Collections.Concurrent;

namespace ZenValidation.Internal;

public sealed class ValidationChildPath(ushort propertyId, string prefix, byte arity)
{
    private readonly ConcurrentDictionary<int, int> _mapped = new();

    public ValidationToken Map(ValidationToken token, int first, int second)
    {
        var id = _mapped.GetOrAdd(token.DescriptorId, static (id, self) => self.MapDescriptor(id), this);
        return new(id, arity == 0 ? token.Index0 : first, arity switch
        {
            0 => token.Index1,
            1 => token.Index0,
            _ => second
        }, token.DynamicSlot);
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
