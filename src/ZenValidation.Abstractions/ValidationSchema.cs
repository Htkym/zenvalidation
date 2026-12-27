using System.Diagnostics.CodeAnalysis;

namespace ZenValidation;

public readonly record struct PropertyToken<T>(ushort Id, string Name)
{
    public PropertyMask Mask => PropertyMask.FromBit(Id);
}

public readonly record struct PropertyMask(ulong Low, ulong High = 0UL)
{
    public static PropertyMask None => default;
    public static PropertyMask All => new(ulong.MaxValue, ulong.MaxValue);
    public bool IsEmpty => (Low | High) == 0UL;

    public static PropertyMask FromBit(ushort bit)
        => bit < 64 ? new(1UL << bit, 0UL) : bit < 128 ? new(0UL, 1UL << (bit - 64)) : All;

    public bool Intersects(PropertyMask other) => ((Low & other.Low) | (High & other.High)) != 0UL;
    public static PropertyMask operator |(PropertyMask a, PropertyMask b) => new(a.Low | b.Low, a.High | b.High);
    public static PropertyMask operator &(PropertyMask a, PropertyMask b) => new(a.Low & b.Low, a.High & b.High);
}

public readonly record struct PropertyConstraint(
    ushort PropertyId,
    string PropertyName,
    bool IsRequired,
    int? MinLength = null,
    int? MaxLength = null,
    double? Minimum = null,
    double? Maximum = null,
    bool ExclusiveMinimum = false,
    bool ExclusiveMaximum = false,
    string? Pattern = null,
    string? Format = null,
    string? JsonPropertyName = null);

public sealed class ValidationSchema<T>(
    ValidationRuleDescriptor[] rules,
    PropertyConstraint[] constraints,
    bool hasAsyncRules)
{
    public ReadOnlySpan<ValidationRuleDescriptor> Rules => rules;
    public ReadOnlySpan<PropertyConstraint> Constraints => constraints;
    public bool HasAsyncRules { get; } = hasAsyncRules;
}

public interface IValidationSchemaProvider<T>
{
    static abstract ValidationSchema<T> Schema
    {
        get;
    }
}
