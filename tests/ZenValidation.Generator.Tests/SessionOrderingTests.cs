using ZenValidation.Reactive;

namespace ZenValidation.Generator.Tests;

public sealed class Counter
{
    public int Left
    {
        get; set;
    }
    public int Right
    {
        get; set;
    }
}

[ZenValidator]
public sealed partial class CounterRules(Func<int, bool> check) : Validator<Counter>
{
    protected override void DefineRules(RuleBuilder<Counter> rules)
    {
        rules.For(x => x.Left).Must(check);
        rules.For(x => x.Right).GreaterThan(0);
    }
}

public class SessionOrderingTests
{
    [Fact]
    public void ReentrantEditWinsWithoutDiscardingUnrelatedResults()
    {
        var model = new Counter();
        Action? reenter = null;
        var rules = new CounterRules(n =>
        {
            if (n == 0)
                reenter?.Invoke();
            return n > 0;
        });
        using var session = new ValidationSession<Counter>(rules);
        reenter = () =>
        {
            model.Left = 1;
            session.ValidateFieldChanged(model, CounterRules.Members.Left);
        };
        session.ValidateAll(model);
        Assert.Empty(session.GetErrors(CounterRules.Members.Left.Id));
        Assert.Single(session.GetErrors(CounterRules.Members.Right.Id));
        model.Left = 0;
        reenter = () => session.ValidateAll(new Counter { Left = 1, Right = 1 });
        Assert.True(session.ValidateFieldChanged(model, CounterRules.Members.Left).IsEmpty);
        Assert.False(session.HasErrors);
    }
}
