using Bunit;
using Microsoft.AspNetCore.Components.Forms;
using Microsoft.Extensions.DependencyInjection;
using Xunit;
using ZenValidation.Blazor;

namespace ZenValidation.Web.Tests;

public sealed class EditContextTests
{
    private static Task<bool> RequestValidationAsync(EditContext context)
#if NET11_0_OR_GREATER
        => context.ValidateAsync(Xunit.TestContext.Current.CancellationToken);
#else
        => Task.FromResult(context.Validate());
#endif

    [Fact]
    public async Task FullFallbackCanReplaceAnErrorOutsideTheMask()
    {
        await using var ui = new BunitContext();
        var id = ValidationDescriptorRegistry.RegisterBlock([new(140, "Extra", "Extra", "Missing", "Required")]);
        var result = ValidationResult.FromToken(new(id));
        var validator = new ObservingValidator { Full = true, CheckAsync = (_, _) => new(result) };
        ui.Services.AddSingleton<IAsyncValidator<Booking>>(validator);
        var context = new EditContext(new Booking());
        var component = ui.Render<ZenEditContextValidator<Booking>>(p => p.AddCascadingValue(context));
        var email = context.Field(nameof(Booking.Email));
        await component.InvokeAsync(() => context.NotifyFieldChanged(email));
        Assert.Equal("Required", Assert.Single(context.GetValidationMessages(context.Field("Extra"))));
        result = default;
        await component.InvokeAsync(() => context.NotifyFieldChanged(email));
        Assert.Empty(context.GetValidationMessages());
    }

    [Fact]
    public async Task EditingStartRevalidatesEndPreservesEmailAndSubmitChecksEverything()
    {
        await using var ui = new BunitContext();
        var validator = new ObservingValidator();
        ui.Services.AddSingleton<IAsyncValidator<Booking>>(validator);
        var booking = new Booking { StartDate = 4, EndDate = 3 };
        var context = new EditContext(booking);
        var component = ui.Render<ZenEditContextValidator<Booking>>(p => p.AddCascadingValue(context).Add(x => x.RuleSet, "book"));
        var start = context.Field(nameof(Booking.StartDate));
        var end = context.Field(nameof(Booking.EndDate));
        var email = context.Field(nameof(Booking.Email));

        await component.InvokeAsync(() => context.NotifyFieldChanged(start));
        Assert.Equal((BookingRules.Members.StartDate.Mask | BookingRules.Members.EndDate.Mask, "book"), Assert.Single(validator.Calls));
        Assert.Single(context.GetValidationMessages(end));
        Assert.Empty(context.GetValidationMessages(email));
        await component.InvokeAsync(() => context.NotifyFieldChanged(email));
        booking.StartDate = 2;
        await component.InvokeAsync(() => context.NotifyFieldChanged(start));
        Assert.Empty(context.GetValidationMessages(end));
        Assert.Single(context.GetValidationMessages(email));

        booking.Email = "a@b.com";
        booking.StartDate = 4;
        Assert.False(await component.InvokeAsync(() => RequestValidationAsync(context)));
        Assert.Equal(PropertyMask.All, validator.Calls[^1].Mask);
        Assert.Empty(context.GetValidationMessages(email));
        Assert.Single(context.GetValidationMessages(end));

        booking.EndDate = 5;
        await component.InvokeAsync(() => context.NotifyFieldChanged(new FieldIdentifier(new object(), "Email")));
        Assert.Equal(PropertyMask.All, validator.Calls[^1].Mask);
        Assert.Empty(context.GetValidationMessages());
    }

    [Fact]
    public async Task WarningVisibilityChangesWithoutDisturbingMessagesFromOtherValidators()
    {
        await using var ui = new BunitContext();
        ui.Services.AddZenValidation();
        var context = new EditContext(new Booking { Email = "warn@example.com" });
        var component = ui.Render<ZenEditContextValidator<Booking>>(p => p.AddCascadingValue(context));
        Assert.True(await component.InvokeAsync(() => RequestValidationAsync(context)));
        var other = new ValidationMessageStore(context);
        other.Add(context.Field(nameof(Booking.Email)), "External error.");
        component.Render(p => p.Add(x => x.IncludeWarnings, true));
        Assert.Contains("Check the address.", context.GetValidationMessages());
        await ui.DisposeComponentsAsync();
        Assert.Equal("External error.", Assert.Single(context.GetValidationMessages()));
    }

    [Fact]
    public async Task IndependentAsyncFieldsCanFinishInReverseOrder()
    {
        await using var ui = new BunitContext();
        var first = new TaskCompletionSource<ValidationResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        var committed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var validator = new ObservingValidator
        {
            CheckAsync = (mask, _) => mask == BookingRules.Members.Email.Mask ? new(first.Task) : new(ObservingValidator.InvalidDates)
        };
        ui.Services.AddSingleton<IAsyncValidator<Booking>>(validator);
        var context = new EditContext(new Booking());
        var component = ui.Render<ZenEditContextValidator<Booking>>(p => p.AddCascadingValue(context));
        var email = context.Field(nameof(Booking.Email));
        var end = context.Field(nameof(Booking.EndDate));
        context.OnValidationStateChanged += (_, _) =>
        {
            if (context.GetValidationMessages(email).Any())
                committed.TrySetResult();
        };

        await component.InvokeAsync(() => context.NotifyFieldChanged(email));
        await component.InvokeAsync(() => context.NotifyFieldChanged(context.Field(nameof(Booking.StartDate))));
        Assert.Single(context.GetValidationMessages(end));
        first.SetResult(ObservingValidator.InvalidEmail);
        await committed.Task.WaitAsync(TimeSpan.FromSeconds(5), Xunit.TestContext.Current.CancellationToken);
        Assert.Single(context.GetValidationMessages(email));
        Assert.Single(context.GetValidationMessages(end));
    }

    [Fact]
    public async Task NewEditRejectsTheOlderSubmitEvenWhenTheValidatorIgnoresCancellation()
    {
        await using var ui = new BunitContext();
        var slow = new TaskCompletionSource<ValidationResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        CancellationToken submitted = default;
        var validator = new ObservingValidator
        {
            CheckAsync = (mask, cancellation) =>
            {
                if (mask != PropertyMask.All)
                    return new ValueTask<ValidationResult>(ValidationResult.Valid);
                submitted = cancellation;
                return new(slow.Task);
            }
        };
        ui.Services.AddSingleton<IAsyncValidator<Booking>>(validator);
        var context = new EditContext(new Booking());
        var component = ui.Render<ZenEditContextValidator<Booking>>(p => p.AddCascadingValue(context));
        Task<bool> submit = null!;
        await component.InvokeAsync(() => { submit = component.Instance.ValidateAsync(); });
        Assert.False(submit.IsCompleted);
        await component.InvokeAsync(() => context.NotifyFieldChanged(context.Field(nameof(Booking.Email))));
        Assert.True(submitted.IsCancellationRequested);
        slow.SetResult(ObservingValidator.InvalidEmail);
        Assert.False(await submit);
        Assert.Empty(context.GetValidationMessages());
    }

    [Fact]
    public async Task AnEditDuringAnotherValidatorsSubmissionCheckInvalidatesTheSubmission()
    {
        await using var ui = new BunitContext();
        var validator = new ObservingValidator { CheckAsync = (_, _) => new(ValidationResult.Valid) };
        ui.Services.AddSingleton<IAsyncValidator<Booking>>(validator);
        var context = new EditContext(new Booking());
        var component = ui.Render<ZenEditContextValidator<Booking>>(p => p.AddCascadingValue(context));
        context.OnValidationRequested += (_, _) => context.NotifyFieldChanged(context.Field(nameof(Booking.Email)));
        Assert.False(await component.InvokeAsync(component.Instance.ValidateAsync));
        Assert.Empty(context.GetValidationMessages());
    }

#if NET11_0_OR_GREATER
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task SubmitAwaitsAsyncFormValidatorsAndRejectsAnInterveningEdit(bool asyncRules)
    {
        await using var ui = new BunitContext();
        if (asyncRules)
            ui.Services.AddSingleton<IAsyncValidator<Booking>>(new ObservingValidator());
        else
            ui.Services.AddSingleton<IValidator<Booking>>(BookingRules.Instance);

        var context = new EditContext(new Booking { Email = "a@b.com" });
        var component = ui.Render<ZenEditContextValidator<Booking>>(p => p.AddCascadingValue(context));
        var pending = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        context.OnValidationRequested += (_, args) => args.AddAsyncValidator(_ => pending.Task);
        Task<bool> submit = null!;
        await component.InvokeAsync(() => { submit = component.Instance.ValidateAsync(); });
        Assert.False(submit.IsCompleted);
        await component.InvokeAsync(() => context.NotifyFieldChanged(context.Field(nameof(Booking.Email))));
        pending.SetResult();
        Assert.False(await submit);
        Assert.Empty(context.GetValidationMessages());
        Assert.True(await component.InvokeAsync(component.Instance.ValidateAsync));
    }
#endif

    [Fact]
    public async Task OldSubmitCannotWriteAfterRebindingTheSameModelOrDisposal()
    {
        await using var ui = new BunitContext();
        var slow = new TaskCompletionSource<ValidationResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        var validator = new ObservingValidator { CheckAsync = (_, _) => new(slow.Task) };
        ui.Services.AddSingleton<IAsyncValidator<Booking>>(validator);
        var model = new Booking();
        var original = new EditContext(model);
        var replacement = new EditContext(model);
        var host = ui.Render<Microsoft.AspNetCore.Components.CascadingValue<EditContext>>(p => p
            .Add(x => x.Value, original).AddChildContent<ZenEditContextValidator<Booking>>());
        var component = host.FindComponent<ZenEditContextValidator<Booking>>();
        Task<bool> old = null!;
        await component.InvokeAsync(() => { old = component.Instance.ValidateAsync(); });
        var before = component.Instance;
        host.Render(p => p.Add(x => x.Value, replacement).AddChildContent<ZenEditContextValidator<Booking>>());
        Assert.Same(before, host.FindComponent<ZenEditContextValidator<Booking>>().Instance);
        Assert.True(await host.InvokeAsync(() => RequestValidationAsync(original)));
        Assert.Single(validator.Calls);
        slow.SetResult(ObservingValidator.InvalidEmail);
        Assert.False(await old);
        Assert.Empty(original.GetValidationMessages());
        Assert.Empty(replacement.GetValidationMessages());

        slow = new(TaskCreationOptions.RunContinuationsAsynchronously);
        await component.InvokeAsync(() => { old = component.Instance.ValidateAsync(); });
        await ui.DisposeComponentsAsync();
        slow.SetResult(ObservingValidator.InvalidEmail);
        Assert.False(await old);
        Assert.Empty(replacement.GetValidationMessages());
    }

    [Fact]
    public async Task SynchronousSubmitFailsClosedAndExplicitAsyncSubmitIncludesOtherValidators()
    {
        await using var ui = new BunitContext();
        var slow = new TaskCompletionSource<ValidationResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        var validator = new ObservingValidator { CheckAsync = (_, _) => new(slow.Task) };
        ui.Services.AddSingleton<IAsyncValidator<Booking>>(validator);
        var context = new EditContext(new Booking());
        var component = ui.Render<ZenEditContextValidator<Booking>>(p => p.AddCascadingValue(context));
        var committed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        context.OnValidationStateChanged += (_, _) =>
        {
            if (context.GetValidationMessages(context.Field(nameof(Booking.Email))).Any())
                committed.TrySetResult();
        };
        Assert.False(await component.InvokeAsync(() => RequestValidationAsync(context)));
        slow.SetResult(ObservingValidator.InvalidEmail);
        await committed.Task.WaitAsync(TimeSpan.FromSeconds(5), Xunit.TestContext.Current.CancellationToken);
        Assert.Equal("Enter an email address.", Assert.Single(context.GetValidationMessages()));

        slow = new(TaskCreationOptions.RunContinuationsAsynchronously);
        slow.SetResult(ValidationResult.Valid);
        Assert.True(await component.InvokeAsync(component.Instance.ValidateAsync));
        var other = new ValidationMessageStore(context);
        context.OnValidationRequested += (_, _) => other.Add(context.Field(string.Empty), "External error.");
        Assert.False(await component.InvokeAsync(component.Instance.ValidateAsync));
        Assert.Equal(3, validator.Calls.Count);
    }
}
