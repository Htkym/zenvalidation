# Validate Blazor forms and ASP.NET Core Minimal APIs

Use `ZenValidation.Blazor` in a Blazor app and `ZenValidation.AspNetCore` in a Minimal API host.
Register validators in each app with `builder.Services.AddZenValidation()`.
Each integration resolves `IAsyncValidator<T>` first, then `IValidator<T>`.

The examples use this model and validator.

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

## Validate a Blazor form

Add `ZenEditContextValidator` inside an interactive `EditForm`.
Use `OnSubmit` and await the component's `ValidateAsync()` before saving. This works for synchronous and asynchronous rules.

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

Editing `StartDate` also checks `EndDate`. Unknown fields and changes on a nested model trigger a full check.
The component stores nested errors under their complete paths on the root model. Use `ValidationSummary` to display them.
Set `RuleSet` to select a named group. Set `IncludeWarnings="true"` to include warnings and informational messages.
Blazor treats every message in its store as a validation failure.

A submit always checks the full model. A later edit, a new submission or a replaced context invalidates a pending submission.
The component cancels obsolete work and checks the session generation even when a validator ignores cancellation.
Independent fields can complete in either order.

The component also handles `EditContext.OnValidationRequested`.
A direct form validation request returns a failure while asynchronous rules are pending, so it cannot submit unchecked data.
Use the component's awaitable method for asynchronous rules on both .NET 10 and .NET 11.
The method includes messages from other synchronous `EditContext` validators. On .NET 11 it also awaits validators registered through `ValidationRequestedEventArgs.AddAsyncValidator` before returning.

## Reject invalid Minimal API requests

Add `ZenValidation.AspNetCore` to your host. It brings in the matching `Microsoft.AspNetCore.OpenApi` dependency for .NET 10 or .NET 11. Register the schema transformer for the model and validator declared above.
Put the top-level statements before the type declarations in `Program.cs`.

```csharp
using ZenValidation.AspNetCore;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddZenValidation();
builder.Services.AddOpenApi(options =>
    options.AddZenValidationSchema<Booking, BookingValidator>());

var app = builder.Build();
app.MapOpenApi();
app.MapPost("/bookings", (Booking request) => Results.Ok(request))
    .WithZenValidation<Booking>();
app.Run();
```

The filter checks argument zero by default. For a handler such as `(HttpContext http, Booking request)`, pass `argumentIndex: 1`.
An incorrect index, missing payload or unregistered validator stops the request before the handler runs.
The filter passes `HttpContext.RequestAborted` to asynchronous rules.

Errors return HTTP 400 with a validation problem document keyed by property path.
Warnings alone allow the handler to run. The extension also adds the HTTP 400 response to OpenAPI.
Use `.AddEndpointFilter<ZenValidationEndpointFilter<Booking>>()` for a first-argument check without adding response metadata.

The transformer copies required properties, string lengths, collection sizes, numeric bounds, patterns and formats from the generated schema.
It respects the JSON naming policy and `[JsonPropertyName]`.
Keep server validation enabled for constraints that OpenAPI cannot express, including comparisons between two fields.

## Choose one server validation boundary

For an endpoint that dispatches an already protected [Zendiator route](zendiator.md), let the route validate the message.
Use `.WithZenValidation<T>()` when the endpoint owns validation.
The Zendiator analyzer reports `ZVAL2006` when it detects overlapping boundaries.

A successful filter records the payload at `HttpContext.Items[ZenValidationHttpContextMarkers.ValidatedPayloadKey]`.
Repeated filters for the same request type and object instance reuse that check within the request.
A replacement object requires a fresh check. Avoid mutating a validated payload between filters.
The marker does not authorize skipping validation in another scope.
