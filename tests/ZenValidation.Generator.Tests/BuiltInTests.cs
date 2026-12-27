using System.Globalization;

namespace ZenValidation.Generator.Tests;

public record Limits(Guid Id, string? Code, decimal? Amount, int? Size, DateOnly Date, string[] Aliases);

[ZenValidator]
public sealed partial class LimitRules : Validator<Limits>
{
    protected override void DefineRules(RuleBuilder<Limits> rules)
    {
        rules.For(x => x.Id).NotEmpty();
        rules.For(x => x.Code).Cascade(CascadeMode.Stop).NotNull().MinLength(2).MaxLength(4);
        rules.For(x => x.Amount).PrecisionScale(5, 2, true);
        rules.For(x => x.Size).GreaterThanOrEqualTo(0).LessThan(10);
        rules.For(x => x.Date).GreaterThan(default(DateOnly));
        rules.For(x => x.Aliases).ForEachValue<string>(alias => alias.NotEmpty().ExactLength(3));
    }
}

public sealed record Customer(string Name, int Age, bool Active, string? Tag);
[ZenValidator]
public sealed partial class CustomerRules : Validator<Customer>
{
    protected override void DefineRules(RuleBuilder<Customer> rules)
    {
        rules.When(x => x.Active, active =>
        {
            active.For(x => x.Name).NotEqual("none").Unless(x => x.Age == 0);
            active.For(x => x.Age).ExclusiveBetween(0, 130)
                .WithMessage((in Customer m, int v) => v.ToString(CultureInfo.InvariantCulture));
        });
        rules.Unless(x => x.Active, disabled => disabled.For(x => x.Tag).Null());
        rules.For(x => x.Name).Must((in Customer x, string n) => x.Tag != n);
    }
}

public class BuiltInTests
{
    [Fact]
    public void OptionalValuesAndCascadeUseTheSameRulesForEachApi()
    {
        var model = new Limits(Guid.NewGuid(), "OK", 12.3400m, null, new(2026, 1, 1), ["abc"]);
        Assert.True(LimitRules.IsValid(model));
        var bad = model with
        {
            Id = Guid.Empty,
            Code = null,
            Amount = 1000m,
            Size = 10,
            Date = default,
            Aliases = ["", "x"]
        };
        var result = LimitRules.Validate(bad);
        Assert.Equal(8, result.Count);
        Assert.Equal("NotNull", result[1].ErrorCode);
        Assert.Equal("Aliases[1]", result[7].PropertyPath);
        Span<ValidationToken> tokens = stackalloc ValidationToken[8];
        Assert.Equal(result.Count, LimitRules.ValidateTokens(bad, tokens));
        for (int i = 0; i < tokens.Length; i++)
            Assert.Equal(result[i].Token, tokens[i]);
        Assert.Equal(1, LimitRules.ValidateFirst(bad).Count);
    }

    [Fact]
    public void ConditionsAndModelPredicatesContributeToAffectedFields()
    {
        var model = new Customer("none", 130, true, "none");
        var result = CustomerRules.Validate(model);
        Assert.Equal(3, result.Count);
        Assert.Equal("130", result[1].Message);
        Assert.Equal("Null", CustomerRules.Validate(model with
        {
            Active = false
        })[0].ErrorCode);
        var changed = CustomerRules.GetAffectedMask(CustomerRules.Members.Active.Mask);
        Assert.True(changed.Intersects(CustomerRules.Members.Name.Mask));
        Assert.True(changed.Intersects(CustomerRules.Members.Age.Mask));
        Assert.True(changed.Intersects(CustomerRules.Members.Tag.Mask));
        Assert.True(CustomerRules.GetAffectedMask(CustomerRules.Members.Tag.Mask).Intersects(CustomerRules.Members.Name.Mask));
    }

    [Theory]
    [InlineData(27)]
    [InlineData(28)]
    [InlineData(29)]
    [InlineData(59)]
    [InlineData(60)]
    [InlineData(61)]
    [InlineData(80)]
    public void ArrayFallbackKeepsScalarAndCollectionOrder(int count)
    {
        var model = new Limits(Guid.Empty, "OK", 0, 1, new(2026, 1, 1), Enumerable.Repeat("", count).ToArray());
        var result = LimitRules.Validate(model);
        var tokens = new ValidationToken[1 + 2 * count];
        Assert.Equal(tokens.Length, LimitRules.ValidateTokens(model, tokens));
        Assert.Equal(tokens.Length, result.Count);
        for (int i = 0; i < tokens.Length; i++)
            Assert.Equal(result[i].Token, tokens[i]);
        Assert.Equal($"Aliases[{count - 1}]", result[result.Count - 1].PropertyPath);
    }
}
