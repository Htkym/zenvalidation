using global::Zendiator;

namespace ZenValidation.Zendiator;

[ZendiatorModule]
internal sealed class ZenValidationModule
{
    public static void Configure(ZendiatorConfiguration c)
    {
        c.AddOpenMiddleware(
            typeof(ZenConventionUnionMiddleware<,>),
            when: static r => r.IsAssignableTo<IValidated>() && !r.HasAttribute<ValidateAttribute>() &&
                !r.HasAttribute<ValidateAsyncAttribute>() && !r.HasAttribute<ValidateInlineAttribute>() &&
                !r.HasAttribute<ValidateOrThrowAttribute>() && !r.HasAttribute<ValidateAsyncOrThrowAttribute>());
        c.AddOpenMiddleware(
            typeof(ZenConventionGuardMiddleware<>),
            when: static r => r.IsAssignableTo<IValidatedOrThrow>() && !r.IsAssignableTo<IValidated>() &&
                !r.HasAttribute<ValidateAttribute>() && !r.HasAttribute<ValidateAsyncAttribute>() &&
                !r.HasAttribute<ValidateInlineAttribute>() && !r.HasAttribute<ValidateOrThrowAttribute>() &&
                !r.HasAttribute<ValidateAsyncOrThrowAttribute>());
    }
}
