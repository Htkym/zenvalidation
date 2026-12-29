namespace ZenValidation.Generator.Tests;

public sealed record Entry(string? Colour, int Quantity, IReadOnlyCollection<int>? Items, bool Active);

[ZenValidator]
public sealed partial class EntryRules : Validator<Entry>
{
    protected override void DefineRules(RuleBuilder<Entry> rules)
    {
        rules.For(m => m.Colour).Cascade(CascadeMode.Stop)
            .NotNull().When(m => m.Active, ApplyConditionTo.CurrentValidator)
            .MinimumLength(2).WithMessage("{PropertyName} needs {MinLength} characters")
            .MaximumLength(5).WithMessage("{PropertyName} allows {MaxLength} characters")
            .IsEnumName<Colour>().WithName("Paint colour");
        rules.For(m => m.Quantity).GreaterThan(0).WithMessage("{PropertyName} > {ComparisonValue}");
        rules.For(m => m.Items).Length(1, 3).WithMessage("{PropertyName} needs {MinLength} to {MaxLength} items")
            .ForEachValue<int>(x => x.GreaterThan(0)).When(m => m.Active, ApplyConditionTo.CurrentValidator);
    }
}

public sealed record CustomerCheck(int Id, bool Required, bool Check);

[ZenValidator]
public sealed partial class CustomerCheckRules(Lookup lookup) : Validator<CustomerCheck>
{
    protected override void DefineRules(RuleBuilder<CustomerCheck> rules)
    {
        rules.For(m => m.Id).Cascade(CascadeMode.Stop)
            .GreaterThan(0).When(m => m.Required, ApplyConditionTo.CurrentValidator)
            .MustAsync((id, ct) => lookup.Check(id)).When(m => m.Check, ApplyConditionTo.CurrentValidator);
    }
}

public class RuleCompatibilityTests
{
    [Fact]
    public void DisplayNameAndConstantArgumentsChangeOnlyTheMessage()
    {
        var result = EntryRules.Validate(new("X", 0, [], true));
        Assert.Equal(3, result.Count);
        Assert.Equal("Paint colour needs 2 characters", result[0].Message);
        Assert.Equal("Colour", result[0].PropertyPath);
        Assert.Equal("Colour", result[0].PropertyName);
        Assert.Equal("MinLength", result[0].ErrorCode);
        Assert.Equal("Quantity > 0", result[1].Message);
        Assert.Equal("Items needs 1 to 3 items", result[2].Message);
        Assert.Equal("Paint colour allows 5 characters", EntryRules.ValidateFirst(new("Purple", 1, null, false))[0].Message);
    }

    [Fact]
    public void CurrentConditionDoesNotSuppressAdjacentRulesOrTheirConstraints()
    {
        Assert.True(EntryRules.IsValid(new(null, 1, [-1], false)));
        Assert.Equal("NotNull", EntryRules.ValidateFirst(new(null, 1, [-1], true))[0].ErrorCode);
        var input = new Entry("BLUE", 1, [-1], false);
        Assert.False(EntryRules.IsValid(input));
        Assert.Equal("'Paint colour' is not a defined name.", EntryRules.Validate(input)[0].Message);
        var mask = EntryRules.GetAffectedMask(EntryRules.Members.Active.Mask);
        Assert.True(mask.Intersects(EntryRules.Members.Colour.Mask));
        Assert.True(mask.Intersects(EntryRules.Members.Items.Mask));
        var active = new Entry("Azure", 1, [-1], true);
        var error = EntryRules.ValidateMask(active, mask);
        Assert.Equal(1, error.Count);
        Assert.Equal("Items[0]", error[0].PropertyPath);
        Span<ValidationToken> tokens = stackalloc ValidationToken[1];
        Assert.Equal(1, EntryRules.ValidateTokens(active, tokens));
        Assert.Equal(error[0].Token, tokens[0]);
        Assert.True(EntryRules.IsValid(new("Blue", 1, [1, 2, 3], true)));
        Assert.Equal("Length", EntryRules.ValidateFirst(new("Red", 1, [1, 2, 3, 4], false))[0].ErrorCode);
        var colour = EntryRules.Schema.Constraints.ToArray().Single(c => c.PropertyName == "Colour");
        Assert.False(colour.IsRequired);
        Assert.Equal(2, colour.MinLength);
        Assert.Equal(5, colour.MaxLength);
    }

    [Fact]
    public async Task CurrentConditionKeepsTheAsyncStageIndependentOfTheSyncRule()
    {
        var lookup = new Lookup();
        var validator = new CustomerCheckRules(lookup);
        var ct = TestContext.Current.CancellationToken;
        Assert.True((await validator.ValidateAsync(new(-1, false, false), ct)).IsValid);
        Assert.Equal("GreaterThan", (await validator.ValidateAsync(new(-1, true, true), ct))[0].ErrorCode);
        Assert.Equal(0, lookup.Calls);
        Assert.Equal("MustAsync", (await validator.ValidateFirstAsync(new(-1, false, true), ct))[0].ErrorCode);
        Assert.Equal(1, lookup.Calls);
    }
}
