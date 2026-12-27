#if NET11_0_OR_GREATER && ZENDIATOR_21
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Metadata;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Xunit;
using global::Zendiator;

namespace ZenValidation.Zendiator.Tests;

public sealed class HttpTests
{
    [Fact]
    public async Task Union_failure_maps_to_a_validation_problem_with_matching_endpoint_metadata()
    {
        var calls = new Calls();
        var builder = WebApplication.CreateSlimBuilder();
        RouteTests.Register(builder.Services, calls);
        await using var app = builder.Build();
        app.MapZendiatorEndpoints();
        var endpoint = ((IEndpointRouteBuilder)app).DataSources.SelectMany(source => source.Endpoints)
            .OfType<RouteEndpoint>().Single(route => route.RoutePattern.RawText == "/orders");
        var badRequest = endpoint.Metadata.GetOrderedMetadata<IProducesResponseTypeMetadata>().Single(m => m.StatusCode == 400);
        Assert.Equal(typeof(HttpValidationProblemDetails), badRequest.Type);

        await using var scope = app.Services.CreateAsyncScope();
        var http = new DefaultHttpContext
        {
            RequestServices = scope.ServiceProvider,
            RequestAborted = TestContext.Current.CancellationToken
        };
        http.Request.Method = HttpMethods.Post;
        http.Request.ContentType = "application/json";
        http.Request.Body = new MemoryStream("""{"number":0}"""u8.ToArray());
        using var body = new MemoryStream();
        http.Response.Body = body;
        await endpoint.RequestDelegate!(http);
        Assert.Equal(400, http.Response.StatusCode);
        Assert.StartsWith("application/problem+json", http.Response.ContentType, StringComparison.Ordinal);
        using var problem = JsonDocument.Parse(body.ToArray());
        Assert.Equal("Enter a positive number.", problem.RootElement.GetProperty("errors").GetProperty("Number")[0].GetString());
        Assert.Equal((1, 0), (calls.Checks, calls.Handles));
    }
}
#endif
