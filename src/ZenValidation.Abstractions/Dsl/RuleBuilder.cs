namespace ZenValidation;

[AttributeUsage(AttributeTargets.Class, Inherited = false)]
public sealed class ZenValidatorAttribute : Attribute
{
    public CascadeMode DefaultPropertyCascade { get; set; } = CascadeMode.Continue;
}

public enum ApplyConditionTo
{
    AllValidators,
    CurrentValidator
}

public abstract class Validator<T>
{
    protected abstract void DefineRules(RuleBuilder<T> rules);
}

public abstract class KeyedValidator<TKey, TMessage> where TKey : notnull
{
    protected abstract void DefineRules(KeyedRuleBuilder<TKey, TMessage> rules);
}

public delegate bool RefPredicate<T>(in T instance);
public delegate bool PropertyPredicate<T, in TProp>(in T instance, TProp value);
public delegate string PropertyMessageFactory<T, in TProp>(in T instance, TProp value);

public readonly ref struct RuleBuilder<T>
{
    public PropertyRuleBuilder<T, TProp> For<TProp>(Func<T, TProp> selector) => default;
    public void When(Func<T, bool> condition, Action<RuleBuilder<T>> configure)
    {
    }
    public void When(RefPredicate<T> condition, Action<RuleBuilder<T>> configure)
    {
    }
    public void Unless(Func<T, bool> condition, Action<RuleBuilder<T>> configure)
    {
    }
    public void Unless(RefPredicate<T> condition, Action<RuleBuilder<T>> configure)
    {
    }
    public void RuleSet(string name, Action<RuleBuilder<T>> configure)
    {
    }
}

public readonly ref struct KeyedRuleBuilder<TKey, TMessage> where TKey : notnull
{
    public PropertyRuleBuilder<TMessage, TProp> ForMessage<TProp>(Func<TMessage, TProp> selector) => default;
    public KeyedRuleChain<TKey, TMessage> MustMatch(Func<TKey, TMessage, bool> predicate) => default;
}

public readonly ref struct KeyedRuleChain<TKey, TMessage> where TKey : notnull
{
    public KeyedRuleChain<TKey, TMessage> WithErrorCode(string errorCode) => default;
    public KeyedRuleChain<TKey, TMessage> WithMessage(string message) => default;
}

public readonly ref struct PropertyRuleBuilder<T, TProp>
{
    public PropertyRuleBuilder<T, TProp> Cascade(CascadeMode mode) => default;
    public PropertyRuleBuilder<T, TProp> NotNull() => default;
    public PropertyRuleBuilder<T, TProp> Null() => default;
    public PropertyRuleBuilder<T, TProp> NotEmpty() => default;
    public PropertyRuleBuilder<T, TProp> Empty() => default;
    public PropertyRuleBuilder<T, TProp> Equal(TProp expected) => default;
    public PropertyRuleBuilder<T, TProp> Equal(Func<T, TProp> otherProperty) => default;
    public PropertyRuleBuilder<T, TProp> NotEqual(TProp unexpected) => default;
    public PropertyRuleBuilder<T, TProp> NotEqual(Func<T, TProp> otherProperty) => default;
    public PropertyRuleBuilder<T, TProp> GreaterThan(TProp threshold) => default;
    public PropertyRuleBuilder<T, TProp> GreaterThan(Func<T, TProp> otherProperty) => default;
    public PropertyRuleBuilder<T, TProp> GreaterThanOrEqualTo(TProp threshold) => default;
    public PropertyRuleBuilder<T, TProp> GreaterThanOrEqualTo(Func<T, TProp> otherProperty) => default;
    public PropertyRuleBuilder<T, TProp> LessThan(TProp threshold) => default;
    public PropertyRuleBuilder<T, TProp> LessThan(Func<T, TProp> otherProperty) => default;
    public PropertyRuleBuilder<T, TProp> LessThanOrEqualTo(TProp threshold) => default;
    public PropertyRuleBuilder<T, TProp> LessThanOrEqualTo(Func<T, TProp> otherProperty) => default;
    public PropertyRuleBuilder<T, TProp> InclusiveBetween(TProp from, TProp to) => default;
    public PropertyRuleBuilder<T, TProp> ExclusiveBetween(TProp from, TProp to) => default;
    public PropertyRuleBuilder<T, TProp> Length(int min, int max) => default;
    public PropertyRuleBuilder<T, TProp> ExactLength(int exact) => default;
    public PropertyRuleBuilder<T, TProp> MinLength(int min) => default;
    public PropertyRuleBuilder<T, TProp> MaxLength(int max) => default;
    public PropertyRuleBuilder<T, TProp> MinimumLength(int min) => default;
    public PropertyRuleBuilder<T, TProp> MaximumLength(int max) => default;
    public PropertyRuleBuilder<T, TProp> Email() => default;
    public PropertyRuleBuilder<T, TProp> Matches(string regexPattern) => default;
    public PropertyRuleBuilder<T, TProp> Matches(Func<System.Text.RegularExpressions.Regex> generatedRegexFactory) => default;
    public PropertyRuleBuilder<T, TProp> PrecisionScale(int expectedPrecision, int expectedScale, bool ignoreTrailingZeros = false) => default;
    public PropertyRuleBuilder<T, TProp> IsInEnum() => default;
    public PropertyRuleBuilder<T, TProp> IsEnumName<TEnum>() where TEnum : struct, Enum => default;
    public PropertyRuleBuilder<T, TProp> Must(Func<TProp, bool> predicate) => default;
    public PropertyRuleBuilder<T, TProp> Must(PropertyPredicate<T, TProp> predicate) => default;
    public PropertyRuleBuilder<T, TProp> MustAsync(Func<TProp, CancellationToken, ValueTask<bool>> predicate) => default;
    public PropertyRuleBuilder<T, TProp> MustAsync(Func<T, TProp, CancellationToken, ValueTask<bool>> predicate) => default;
    public PropertyRuleBuilder<T, TProp> SetValidator<TChildValidator>() => default;
    public PropertyRuleBuilder<T, TProp> ForEach<TElement>(Action<RuleBuilder<TElement>> elementRules) => default;
    public PropertyRuleBuilder<T, TProp> ForEachValue<TElement>(Action<PropertyRuleBuilder<T, TElement>> elementRules) => default;
    public PropertyRuleBuilder<T, TProp> When(Func<T, bool> condition) => default;
    public PropertyRuleBuilder<T, TProp> When(RefPredicate<T> condition) => default;
    public PropertyRuleBuilder<T, TProp> When(Func<T, bool> condition, ApplyConditionTo applyConditionTo) => default;
    public PropertyRuleBuilder<T, TProp> When(RefPredicate<T> condition, ApplyConditionTo applyConditionTo) => default;
    public PropertyRuleBuilder<T, TProp> Unless(Func<T, bool> condition) => default;
    public PropertyRuleBuilder<T, TProp> Unless(RefPredicate<T> condition) => default;
    public PropertyRuleBuilder<T, TProp> WithName(string name) => default;
    public PropertyRuleBuilder<T, TProp> WithErrorCode(string errorCode) => default;
    public PropertyRuleBuilder<T, TProp> WithMessage(string message) => default;
    public PropertyRuleBuilder<T, TProp> WithMessage(PropertyMessageFactory<T, TProp> messageFactory) => default;
    public PropertyRuleBuilder<T, TProp> WithSeverity(ValidationSeverity severity) => default;
}
