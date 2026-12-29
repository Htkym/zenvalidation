# ZenValidation.Blazor

Validate interactive Blazor forms on .NET 10 and .NET 11. Editing a field also rechecks rules that read it.
If the user changes a date during asynchronous validation, the component discards stale results.

## Register the validator

Run `dotnet add package ZenValidation.Blazor --version 0.3.0` in the project hosting the interactive component.
The package includes ZenValidation as a dependency. Save the model and validator in `Booking.cs`.

```csharp
using ZenValidation;

public sealed class Booking
{
    public string? Email { get; set; }
    public DateOnly StartDate { get; set; }
    public DateOnly EndDate { get; set; }
}

[ZenValidator]
public sealed partial class BookingValidator : Validator<Booking>
{
    protected override void DefineRules(RuleBuilder<Booking> rules)
    {
        rules.For(x => x.Email).NotEmpty().Email();
        rules.For(x => x.EndDate).GreaterThan(x => x.StartDate);
    }
}
```

In `Program.cs`, call `builder.Services.AddZenValidation();` before `builder.Build()`. The extension uses `Microsoft.Extensions.DependencyInjection`.
If validators live in another assembly, call `AddZenValidation()` inside that assembly.

## Validate a form

Save this component as `BookingForm.razor`. Pass a callback through `Save` to handle a valid submission.

```razor
@using ZenValidation.Blazor
@using Microsoft.AspNetCore.Components.Forms

<EditForm Model="booking" OnSubmit="SubmitAsync">
    <ZenEditContextValidator TModel="Booking" @ref="validator" />
    <label>Email <InputText @bind-Value="booking.Email" /></label>
    <label>Start <InputDate @bind-Value="booking.StartDate" /></label>
    <label>End <InputDate @bind-Value="booking.EndDate" /></label>
    <ValidationSummary />
    <button type="submit">Save</button>
</EditForm>

@code {
    [Parameter] public EventCallback<Booking> Save { get; set; }

    private readonly Booking booking = new();
    private ZenEditContextValidator<Booking>? validator;

    private async Task SubmitAsync(EditContext context)
    {
        if (validator is { } current && await current.ValidateAsync() &&
            ReferenceEquals(current, validator) && ReferenceEquals(context.Model, booking))
            await Save.InvokeAsync(booking);
    }
}
```

Choose an end date after the start date. Moving the start date past the end date updates the validation summary.
`ValidateAsync()` checks the whole model and waits for asynchronous rules. On .NET 11 it also awaits other registered asynchronous form validators.
A new submission, edit or form replacement invalidates a pending submission.

[Field dependencies and validation sessions](https://github.com/Htkym/zenvalidation/blob/main/docs/rules.md#revalidate-a-form) · [Form options and messages](https://github.com/Htkym/zenvalidation/blob/main/docs/blazor-aspnetcore.md#validate-a-blazor-form)

[日本語](https://github.com/Htkym/zenvalidation/blob/main/README.ja.md) · [Source and issues](https://github.com/Htkym/zenvalidation)
