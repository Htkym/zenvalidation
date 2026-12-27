using System.Diagnostics.CodeAnalysis;
using ZenValidation.Reactive;

namespace ZenValidation.Tests;

public sealed class SessionTests
{
    private static readonly int Id = ValidationDescriptorRegistry.RegisterBlock([
        new(0, "Start", "Start", "Past", "Past"),
        new(91, "End", "End", "Before", "Before start")]);

    [Fact]
    public async Task OverlappingChangesOnlyReplaceTheirOwnFields()
    {
        var validator = new Manual();
        using var session = new ValidationSession<object>(validator);
        object model = new();
        var old = session.ValidateFieldChangedAsync(model, new(0, "Start"), TestContext.Current.CancellationToken);
        var current = session.ValidateFieldChangedAsync(model, new(91, "End"), TestContext.Current.CancellationToken);
        validator.Calls[1].SetResult(default);
        Assert.Equal(PropertyMask.FromBit(91), await current);
        validator.Calls[0].SetResult(Errors());
        Assert.Equal(PropertyMask.FromBit(0), await old);
        Assert.Empty(session.GetErrors(91));
        Assert.Single(session.GetErrors(0));
        Assert.True(session.HasErrors);
        var pending = session.ValidateFieldChangedAsync(model, new(0, "Start"), TestContext.Current.CancellationToken);
        var clear = session.ValidateAllAsync(model, TestContext.Current.CancellationToken);
        validator.Calls[3].SetResult(default);
        Assert.True((await clear).IsValid);
        validator.Calls[2].SetResult(Errors());
        Assert.True((await pending).IsEmpty);
        Assert.False(session.HasErrors);
    }

    [Fact]
    public async Task ChangingModelAndReturningToOriginalOrDisposingInvalidatesPendingWork()
    {
        var validator = new Manual();
        using var session = new ValidationSession<object>(validator);
        var model = new object();
        var old = session.ValidateChangedAsync(model, PropertyMask.All, TestContext.Current.CancellationToken);
        var other = session.ValidateChangedAsync(new(), PropertyMask.All, TestContext.Current.CancellationToken);
        var current = session.ValidateChangedAsync(model, PropertyMask.FromBit(91), TestContext.Current.CancellationToken);
        validator.Calls[0].SetResult(Errors());
        validator.Calls[1].SetResult(Errors());
        Assert.True((await old).IsEmpty);
        Assert.True((await other).IsEmpty);
        session.Dispose();
        validator.Calls[2].SetResult(Errors());
        Assert.True((await current).IsEmpty);
        Assert.False(session.HasErrors);
    }

    [Fact]
    public async Task CanceledWorkCannotCommitEvenWhenRuleIgnoresToken()
    {
        using var source = new CancellationTokenSource();
        var validator = new Manual();
        using var session = new ValidationSession<object>(validator);
        var pending = session.ValidateAllAsync(new(), source.Token);
        source.Cancel();
        validator.Calls[0].SetResult(Errors());
        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await pending);
        Assert.False(session.HasErrors);
    }

    private static ValidationResult Errors()
    {
        var buffer = new Internal.ValidationBuffer(stackalloc ValidationToken[2]);
        buffer.Add(Id);
        buffer.Add(Id + 1);
        return buffer.ToResult();
    }

    private sealed class Manual : IAsyncValidator<object>
    {
        public readonly List<TaskCompletionSource<ValidationResult>> Calls = [];
        public PropertyMask GetAffectedMask(PropertyMask changedMask) => changedMask | PropertyMask.FromBit(91);
        public ValueTask<ValidationResult> ValidateMaskAsync(object instance, PropertyMask targetMask, CancellationToken cancellationToken = default, string? ruleSet = null)
        {
            Calls.Add(new(TaskCreationOptions.RunContinuationsAsynchronously));
            return new(Calls[^1].Task);
        }
        public ValueTask<ValidationResult> ValidateAsync(object instance, CancellationToken cancellationToken = default, string? ruleSet = null)
            => ValidateMaskAsync(instance, PropertyMask.All, cancellationToken, ruleSet);
        public ValueTask<ValidationResult> ValidateFirstAsync(object instance, CancellationToken cancellationToken = default, string? ruleSet = null) => throw new NotSupportedException();
        public bool TryGetPropertyToken(ReadOnlySpan<char> propertyName, out PropertyToken<object> token) => throw new NotSupportedException();
        public bool TryGetPropertyName(ushort propertyId, [NotNullWhen(true)] out string? propertyName) => throw new NotSupportedException();
    }
}
