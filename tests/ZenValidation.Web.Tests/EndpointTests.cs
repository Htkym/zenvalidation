using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Xunit;
using ZenValidation.AspNetCore;

namespace ZenValidation.Web.Tests;

public sealed class EndpointTests
{
    private static WebApplicationBuilder CreateBuilder()
    {
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseTestServer();
        builder.Logging.ClearProviders();
        return builder;
    }

    [Fact]
    public async Task RepeatedFiltersRejectInvalidRequestsBeforeTheHandlerAndMarkSuccessOnce()
    {
        var validator = new ObservingValidator();
        var builder = CreateBuilder();
        builder.Services.AddSingleton<IAsyncValidator<Booking>>(validator);
        await using var app = builder.Build();
        var calls = 0;
        app.MapPost("/bookings", (HttpContext http, Booking request) =>
        {
            calls++;
            return ReferenceEquals(request, http.Items[ZenValidationHttpContextMarkers.ValidatedPayloadKey]);
        }).WithZenValidation<Booking>(1).WithZenValidation<Booking>(1);
        await app.StartAsync(TestContext.Current.CancellationToken);
        using var client = app.GetTestClient();
        var token = TestContext.Current.CancellationToken;

        using var rejected = await client.PostAsJsonAsync("/bookings", new Booking(), token);
        Assert.Equal(HttpStatusCode.BadRequest, rejected.StatusCode);
        Assert.Equal("application/problem+json", rejected.Content.Headers.ContentType?.MediaType);
        using var body = await rejected.Content.ReadFromJsonAsync<JsonDocument>(token);
        Assert.Equal("Enter an email address.", body!.RootElement.GetProperty("errors").GetProperty("Email")[0].GetString());
        Assert.Equal(0, calls);

        foreach (var email in new[] { "a@b.com", "warn@example.com" })
        {
            using var result = await client.PostAsJsonAsync("/bookings", new Booking { Email = email, EndDate = 2 }, token);
            Assert.True(await result.Content.ReadFromJsonAsync<bool>(token));
        }
        Assert.Equal(2, calls);
        Assert.Equal(3, validator.Calls.Count);
    }

    [Fact]
    public async Task WrongArgumentIndexCannotBypassValidation()
    {
        var context = EndpointFilterInvocationContext.Create(new DefaultHttpContext(), new Booking());
        var filter = new ZenValidationEndpointFilter<Booking>(1);
        await Assert.ThrowsAsync<InvalidOperationException>(() => filter.InvokeAsync(context, _ => new()).AsTask());
    }

    [Fact]
    public async Task AReplacementOfTheSameTypeRequiresANewCheck()
    {
        var builder = CreateBuilder();
        builder.Services.AddZenValidation();
        await using var app = builder.Build();
        app.MapPost("/bookings", (Booking request) => request)
            .WithZenValidation<Booking>()
            .AddEndpointFilter((context, next) =>
            {
                context.Arguments[0] = new Booking();
                return next(context);
            })
            .WithZenValidation<Booking>();
        await app.StartAsync(TestContext.Current.CancellationToken);
        using var client = app.GetTestClient();
        using var result = await client.PostAsJsonAsync("/bookings", new Booking { Email = "a@b.com", EndDate = 2 },
            TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.BadRequest, result.StatusCode);
    }

    [Fact]
    public async Task AsyncEndpointPassesRequestCancellationAndDoesNotSkipAsyncRules()
    {
        var validator = new ObservingValidator
        {
            CheckAsync = async (_, cancellation) =>
            {
                await Task.Yield();
                Assert.True(cancellation.CanBeCanceled);
                return ObservingValidator.InvalidDates;
            }
        };
        var builder = CreateBuilder();
        builder.Services.AddZenValidation();
        builder.Services.AddSingleton<IAsyncValidator<Booking>>(validator);
        await using var app = builder.Build();
        app.MapPost("/bookings", (Booking request) => request).AddEndpointFilter<ZenValidationEndpointFilter<Booking>>();
        await app.StartAsync(TestContext.Current.CancellationToken);
        using var client = app.GetTestClient();
        using var response = await client.PostAsJsonAsync("/bookings", new Booking { Email = "a@b.com", EndDate = 2 },
            TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Single(validator.Calls);
    }

    [Fact]
    public async Task SchemaUsesSerializedNamesAndSeparatesExclusiveFromInclusiveBounds()
    {
        var builder = CreateBuilder();
        builder.Services.AddZenValidation();
        builder.Services.AddOpenApi(options => options.AddZenValidationSchema<Booking, BookingRules>());
        builder.Services.ConfigureHttpJsonOptions(options => options.SerializerOptions.PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower);
        await using var app = builder.Build();
        app.MapOpenApi();
        app.MapPost("/bookings", (Booking request) => request).WithZenValidation<Booking>();
        await app.StartAsync(TestContext.Current.CancellationToken);
        using var client = app.GetTestClient();
        using var document = await client.GetFromJsonAsync<JsonDocument>("/openapi/v1.json", TestContext.Current.CancellationToken);
        var root = document!.RootElement;
        Assert.True(root.GetProperty("paths").GetProperty("/bookings").GetProperty("post").GetProperty("responses").TryGetProperty("400", out _));
        var schema = root.GetProperty("components").GetProperty("schemas").GetProperty("Booking");
        var required = schema.GetProperty("required").EnumerateArray().Select(x => x.GetString()).ToArray();
        Assert.Contains("contact", required);
        Assert.Contains("guests", required);
        var properties = schema.GetProperty("properties");
        var contact = properties.GetProperty("contact");
        Assert.Equal(3, contact.GetProperty("minLength").GetInt32());
        Assert.Equal(120, contact.GetProperty("maxLength").GetInt32());
        Assert.Equal("@", contact.GetProperty("pattern").GetString());
        Assert.Equal("email", contact.GetProperty("format").GetString());
        var start = properties.GetProperty("start_date");
        Assert.Equal(0.5, start.GetProperty("exclusiveMinimum").GetDouble());
        Assert.Equal(15, start.GetProperty("maximum").GetInt32());
        var end = properties.GetProperty("end_date");
        Assert.Equal(2, end.GetProperty("minimum").GetInt32());
        Assert.Equal(20, end.GetProperty("exclusiveMaximum").GetInt32());
        var guests = properties.GetProperty("guests");
        Assert.Equal(1, guests.GetProperty("minItems").GetInt32());
        Assert.Equal(4, guests.GetProperty("maxItems").GetInt32());
        Assert.False(guests.TryGetProperty("maxLength", out _));
    }
}
