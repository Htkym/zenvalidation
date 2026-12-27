using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.Extensions.DependencyInjection;

namespace ZenValidation.AspNetCore;

public static class ZenValidationHttpContextMarkers
{
    public static readonly object ValidatedPayloadKey = new();
}

public sealed class ZenValidationEndpointFilter<TRequest>(int argumentIndex = 0) : IEndpointFilter
    where TRequest : notnull
{
    public async ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        if ((uint)argumentIndex >= (uint)context.Arguments.Count || context.Arguments[argumentIndex] is not TRequest payload)
            throw new InvalidOperationException($"Expected a {typeof(TRequest)} request at argument index {argumentIndex}.");

        var http = context.HttpContext;
        var key = typeof(ZenValidationEndpointFilter<TRequest>);
        if (http.Items.TryGetValue(key, out var validated) && ReferenceEquals(payload, validated))
            return await next(context);

        var services = http.RequestServices;
        var result = services.GetService<IAsyncValidator<TRequest>>() is { } validator
            ? await validator.ValidateAsync(payload, http.RequestAborted)
            : services.GetRequiredService<IValidator<TRequest>>().Validate(in payload);

        if (!result.IsValid && result.ToDictionary() is { Count: > 0 } errors)
            return TypedResults.ValidationProblem(errors);

        http.Items[key] = payload;
        http.Items[ZenValidationHttpContextMarkers.ValidatedPayloadKey] = payload;
        return await next(context);
    }
}

public static class ZenValidationEndpointConventionExtensions
{
    public static RouteHandlerBuilder WithZenValidation<TRequest>(this RouteHandlerBuilder builder, int argumentIndex = 0)
        where TRequest : notnull
        => builder.AddEndpointFilter(new ZenValidationEndpointFilter<TRequest>(argumentIndex))
            .ProducesValidationProblem(StatusCodes.Status400BadRequest);

    public static OpenApiOptions AddZenValidationSchema<TModel, TValidator>(this OpenApiOptions options)
        where TValidator : IValidationSchemaProvider<TModel>
        => options.AddSchemaTransformer(new ZenValidationOpenApiSchemaTransformer<TModel, TValidator>());
}
