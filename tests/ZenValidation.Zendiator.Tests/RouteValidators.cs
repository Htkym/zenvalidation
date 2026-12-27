namespace ZenValidation.Zendiator.Tests;

public sealed class Calls
{
    public int Checks;
    public int Handles;
    public bool Suspend;
    public Action? OnHandle;
    public Action? OnCheck;

    public bool Check(int number)
    {
        Interlocked.Increment(ref Checks);
        OnCheck?.Invoke();
        return number > 0;
    }

    public async ValueTask<bool> CheckAsync(int number, CancellationToken token)
    {
        if (Suspend)
            await Task.Yield();
        token.ThrowIfCancellationRequested();
        return Check(number);
    }

    public int Handle(int number)
    {
        Interlocked.Increment(ref Handles);
        OnHandle?.Invoke();
        return number;
    }
}

[ZenValidator]
public sealed partial class InlineValidator(Calls calls) : Validator<InlineRequest>
{
    protected override void DefineRules(RuleBuilder<InlineRequest> rules) =>
        rules.RuleSet("write", r => r.For(x => x.Number).Must(n => calls.Check(n)).WithErrorCode("Positive").GreaterThan(0));
}

[ZenValidator]
public sealed partial class VoidValidator(Calls calls) : Validator<VoidRequest>
{
    protected override void DefineRules(RuleBuilder<VoidRequest> rules) =>
        rules.For(x => x.Number).Must(n => calls.Check(n));
}

[ZenValidator]
public sealed partial class AsyncValidator(Calls calls) : Validator<AsyncRequest>
{
    protected override void DefineRules(RuleBuilder<AsyncRequest> rules) =>
        rules.RuleSet("async", r => r.For(x => x.Number)
            .MustAsync((_, n, token) => calls.CheckAsync(n, token))
            .MustAsync((_, n, token) => new ValueTask<bool>(n > 0)));
}

[ZenValidator]
public sealed partial class LookupValidator(Calls calls) : Validator<Lookup>
{
    protected override void DefineRules(RuleBuilder<Lookup> rules) =>
        rules.For(x => x.Number).Must(n => calls.Check(n));
}

[ZenValidator]
public sealed partial class ParallelLookupValidator(Calls calls) : Validator<ParallelLookup>
{
    protected override void DefineRules(RuleBuilder<ParallelLookup> rules) =>
        rules.For(x => x.Number).MustAsync((_, n, token) => calls.CheckAsync(n, token));
}

[ZenValidator]
public sealed partial class NoticeValidator(Calls calls) : Validator<Notice>
{
    protected override void DefineRules(RuleBuilder<Notice> rules) =>
        rules.For(x => x.Number).Must(n => calls.Check(n));
}

[ZenValidator]
public sealed partial class RowsValidator(Calls calls) : Validator<Rows>
{
    protected override void DefineRules(RuleBuilder<Rows> rules) =>
        rules.For(x => x.Number).MustAsync((_, n, token) => calls.CheckAsync(n, token));
}

#if NET11_0_OR_GREATER
[ZenValidator]
public sealed partial class SaveValidator(Calls calls) : Validator<Save>
{
    protected override void DefineRules(RuleBuilder<Save> rules) =>
        rules.For(x => x.Number).Must(n => calls.Check(n)).WithMessage("Enter a positive number.");
}

[ZenValidator]
public sealed partial class SaveAsyncValidator(Calls calls) : Validator<SaveAsync>
{
    protected override void DefineRules(RuleBuilder<SaveAsync> rules) =>
        rules.For(x => x.Number).MustAsync((_, n, token) => calls.CheckAsync(n, token));
}

#if ZENDIATOR_21
[ZenValidator]
public sealed partial class AutoSaveValidator(Calls calls) : Validator<AutoSave>
{
    protected override void DefineRules(RuleBuilder<AutoSave> rules) =>
        rules.For(x => x.Number).Must(n => calls.Check(n));
}
#endif
#endif

#if ZENDIATOR_21
[ZenValidator]
public sealed partial class AutoGuardValidator(Calls calls) : Validator<AutoGuard>
{
    protected override void DefineRules(RuleBuilder<AutoGuard> rules) =>
        rules.For(x => x.Number).Must(n => calls.Check(n));
}

[ZenValidator]
public sealed partial class DynamicValidator(Calls calls) : Validator<Dynamic>
{
    protected override void DefineRules(RuleBuilder<Dynamic> rules) =>
        rules.For(x => x.Number).Must(n => calls.Check(n));
}

[ZenValidator]
public sealed partial class LookupKeyValidator(Calls calls) : KeyedValidator<int, ParallelLookup>
{
    protected override void DefineRules(KeyedRuleBuilder<int, ParallelLookup> rules)
    {
        rules.MustMatch((key, x) => key == x.Number).WithErrorCode("KeyMismatch");
        rules.ForMessage(x => x.Number).MustAsync((_, number, token) => calls.CheckAsync(number, token));
    }
}

[ZenValidator]
public sealed partial class DynamicKeyValidator(Calls calls) : KeyedValidator<int, Dynamic>
{
    protected override void DefineRules(KeyedRuleBuilder<int, Dynamic> rules) =>
        rules.MustMatch((key, x) => calls.Check(key == x.Number ? x.Number : 0)).WithErrorCode("KeyMismatch");
}
#endif
