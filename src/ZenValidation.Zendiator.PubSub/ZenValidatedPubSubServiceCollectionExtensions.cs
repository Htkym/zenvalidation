using Microsoft.Extensions.DependencyInjection;
using global::Zendiator.PubSub;

namespace ZenValidation.Zendiator.PubSub;

public static class ZenValidatedPubSubServiceCollectionExtensions
{
    public static IServiceCollection AddValidatedTopic<TMessage>(this IServiceCollection services)
    {
        var asyncPublisher = Registered<IPublisher<TMessage>>(services);
        if (asyncPublisher)
            services.AddValidatedTopicDecorator<TMessage>();
        if (!asyncPublisher || Registered<ISyncPublisher<TMessage>>(services))
            services.AddValidatedSyncTopicDecorator<TMessage>();
        return services;
    }

    public static IServiceCollection AddValidatedKeyedTopic<TKey, TMessage>(this IServiceCollection services)
        where TKey : notnull
    {
        var asyncPublisher = Registered<IPublisher<TKey, TMessage>>(services);
        if (asyncPublisher)
            services.AddValidatedKeyedTopicDecorator<TKey, TMessage>();
        if (!asyncPublisher || Registered<ISyncPublisher<TKey, TMessage>>(services))
            services.AddValidatedSyncKeyedTopicDecorator<TKey, TMessage>();
        return services;
    }

    public static IServiceCollection AddValidatedTopicDecorator<TMessage>(this IServiceCollection services) =>
        Decorate<IPublisher<TMessage>>(services,
            static (inner, sp) => new ValidatingPublisher<TMessage>(inner, sp.GetRequiredService<IValidator<TMessage>>()));

    public static IServiceCollection AddValidatedKeyedTopicDecorator<TKey, TMessage>(this IServiceCollection services)
        where TKey : notnull =>
        Decorate<IPublisher<TKey, TMessage>>(services,
            static (inner, sp) => new ValidatingKeyedPublisher<TKey, TMessage>(inner, sp.GetRequiredService<IKeyedValidator<TKey, TMessage>>()));

    public static IServiceCollection AddValidatedSyncTopicDecorator<TMessage>(this IServiceCollection services) =>
        Decorate<ISyncPublisher<TMessage>>(services,
            static (inner, sp) => new ValidatingSyncPublisher<TMessage>(inner, sp.GetRequiredService<IValidator<TMessage>>()));

    public static IServiceCollection AddValidatedSyncKeyedTopicDecorator<TKey, TMessage>(this IServiceCollection services)
        where TKey : notnull =>
        Decorate<ISyncPublisher<TKey, TMessage>>(services,
            static (inner, sp) => new ValidatingSyncKeyedPublisher<TKey, TMessage>(inner, sp.GetRequiredService<IKeyedValidator<TKey, TMessage>>()));

    private static bool Registered<T>(IServiceCollection services) =>
        services.Any(d => !d.IsKeyedService && d.ServiceType == typeof(T));

    private static IServiceCollection Decorate<T>(IServiceCollection services, Func<T, IServiceProvider, T> wrap)
        where T : class
    {
        for (var i = services.Count - 1; i >= 0; i--)
        {
            var descriptor = services[i];
            if (descriptor.IsKeyedService || descriptor.ServiceType != typeof(T))
                continue;
            if (descriptor.ImplementationFactory?.Target is Decorator<T>)
                return services;

            var decorator = new Decorator<T>(wrap);
            var lifetime = descriptor.Lifetime;
            services[i] = descriptor.ImplementationInstance is { } instance
                ? new ServiceDescriptor(typeof(T), decorator, instance)
                : descriptor.ImplementationFactory is { } factory
                    ? new ServiceDescriptor(typeof(T), decorator, (sp, _) => factory(sp), lifetime)
                    : new ServiceDescriptor(typeof(T), decorator, descriptor.ImplementationType!, lifetime);
            services.Insert(i + 1, ServiceDescriptor.Describe(typeof(T), decorator.Create, lifetime));
            return services;
        }

        throw new InvalidOperationException($"Register {typeof(T)} via AddZendiatorPubSub before adding validation.");
    }

    private sealed class Decorator<T>(Func<T, IServiceProvider, T> wrap) where T : class
    {
        public T Create(IServiceProvider services) => wrap(services.GetRequiredKeyedService<T>(this), services);
    }
}
