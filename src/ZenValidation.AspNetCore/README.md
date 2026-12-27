# ZenValidation.AspNetCore

Validate ASP.NET Core Minimal API requests and expose constraints in OpenAPI on .NET 10 and .NET 11.
The package includes ZenValidation through its dependencies. Reference the matching version of `Microsoft.AspNetCore.OpenApi` in your host.

## Validate a POST request

In a web project with an `Order` DTO and a generated `OrderValidator`, register validation before building the application.

```csharp
using ZenValidation.AspNetCore;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddZenValidation();
builder.Services.AddOpenApi(options => options.AddZenValidationSchema<Order, OrderValidator>());
var app = builder.Build();
app.MapOpenApi();
app.MapPost("/orders", (Order order) => Results.Ok(order)).WithZenValidation<Order>();
app.Run();
```

Invalid input returns HTTP 400 with a validation problem document keyed by property path.
Pass `argumentIndex` when the request is not the first argument. Use one validation boundary when dispatching to a protected Zendiator route.

[Minimal API example and schema mapping](https://github.com/Htkym/zenvalidation/blob/main/docs/blazor-aspnetcore.md#reject-invalid-minimal-api-requests) · [Order validator](https://github.com/Htkym/zenvalidation/blob/main/docs/getting-started.md#validate-an-order)

[日本語](https://github.com/Htkym/zenvalidation/blob/main/README.ja.md) · [Source and issues](https://github.com/Htkym/zenvalidation)
