# Validate Blazor forms and ASP.NET Core Minimal APIs

Use `ZenValidation.Blazor` in a Blazor app and `ZenValidation.AspNetCore` in a Minimal API host.
Add version 0.3.0 of the corresponding package. Call `builder.Services.AddZenValidation()` before building the app.
If validators live in another assembly, put that registration call in the assembly that declares them.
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

## Publish generated constraints

`AddZenValidationSchema<Booking, BookingValidator>()` reads `BookingValidator.Schema.Constraints` directly. The transformer uses the existing JSON type information and requires no runtime scan of the validator.
It respects the JSON naming policy and `[JsonPropertyName]`.

| Unconditional rule | OpenAPI output |
| --- | --- |
| Required members | `required` |
| String length bounds | `minLength` and `maxLength` |
| Collection length bounds on an array schema | `minItems` and `maxItems` |
| Numeric comparisons against constants | Inclusive or exclusive numeric bounds |
| `Email()` | `format` |
| `Matches` with a constant or `[GeneratedRegex]` method | `pattern` |

To expose a pattern, add `using System.Text.RegularExpressions;` to the validator file.
Declare the following method in the partial validator and call `rules.For(x => x.Code).Matches(Upper);` for a string property.

```csharp
[GeneratedRegex("^[A-Z]{2}$")]
private static partial Regex Upper();
```

The generator reads the pattern directly from the attribute. A client sees `^[A-Z]{2}$` in the schema.
Regex options stay in the server implementation. A factory without a known pattern supplies no `pattern`.
The transformer uses unconditional top-level rules outside named rule sets. Keep server validation for conditional checks, child objects and comparisons between fields.

## Choose one server validation boundary

For an endpoint that dispatches an already protected [Zendiator route](zendiator.md), let the route validate the message.
Use `.WithZenValidation<T>()` when the endpoint owns validation.
The Zendiator analyzer reports `ZVAL2006` when it detects overlapping boundaries.

A successful filter records the payload at `HttpContext.Items[ZenValidationHttpContextMarkers.ValidatedPayloadKey]`.
Repeated filters for the same request type and object instance reuse that check within the request.
A replacement object requires a fresh check. Avoid mutating a validated payload between filters.
The marker does not authorize skipping validation in another scope.
