namespace Microsoft.Extensions.DependencyInjection;

public static class ZenValidationServiceCollectionExtensions
{
    public static IServiceCollection AddZenValidation(this IServiceCollection services)
        => throw new InvalidOperationException("Enable the ZenValidation source generator and its ZenValidation.Generated interceptor namespace in the calling project.");
}
