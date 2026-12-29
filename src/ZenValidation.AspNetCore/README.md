# ZenValidation.AspNetCore

Validate Minimal API requests and expose constraints in OpenAPI on .NET 10 and .NET 11.
The package references ZenValidation and the matching `Microsoft.AspNetCore.OpenApi` dependency.

## Validate a POST request

Run `dotnet add package ZenValidation.AspNetCore --version 0.3.0` in an ASP.NET Core web project.
Save this model and validator in `Booking.cs`.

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

Replace `Program.cs` with the following code.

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

Run `dotnet run` and POST a JSON booking to `/bookings`. An end date on or before the start date returns HTTP 400 with errors keyed by property path.
The filter allows warnings alone. Pass `argumentIndex` when the request follows another handler argument.
The schema transformer reads generated constraints without scanning validators at runtime. Keep the filter for comparisons between fields.

[Minimal APIs and OpenAPI mapping](https://github.com/Htkym/zenvalidation/blob/main/docs/blazor-aspnetcore.md#reject-invalid-minimal-api-requests) · [Rule reference](https://github.com/Htkym/zenvalidation/blob/main/docs/rules.md)

[日本語](https://github.com/Htkym/zenvalidation/blob/main/README.ja.md) · [Source and issues](https://github.com/Htkym/zenvalidation)
