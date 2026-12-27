using System.Runtime.CompilerServices;
using global::Zendiator;
using global::Zendiator.PubSub;

namespace ZenValidation.Zendiator.PubSub;

public static class ZenPubSubPublisherExtensions
{
    public static ValueTask<ValidationResult> PublishValidatedAsync<TMessage>(
        this IPublisher<TMessage> publisher,
        TMessage message,
        IValidator<TMessage> validator,
        CancellationToken cancellationToken = default,
        PublishStrategy? strategy = null)
    {
        ArgumentNullException.ThrowIfNull(publisher);
        ArgumentNullException.ThrowIfNull(validator);
        cancellationToken.ThrowIfCancellationRequested();
        var result = validator.Validate(in message);
        if (!result.IsValid)
            return new(result);

        if (publisher is ValidatingPublisher<TMessage> validated)
            publisher = validated.InnerFor(validator);
        return Complete(publisher.PublishAsync(message, cancellationToken, strategy));
    }

    public static ValueTask<ValidationResult> PublishValidatedAsync<TKey, TMessage>(
        this IPublisher<TKey, TMessage> publisher,
        TKey key,
        TMessage message,
        IKeyedValidator<TKey, TMessage> validator,
        CancellationToken cancellationToken = default,
        PublishStrategy? strategy = null) where TKey : notnull
    {
        ArgumentNullException.ThrowIfNull(publisher);
        ArgumentNullException.ThrowIfNull(validator);
        cancellationToken.ThrowIfCancellationRequested();
        var result = validator.Validate(in key, in message);
        if (!result.IsValid)
            return new(result);

        if (publisher is ValidatingKeyedPublisher<TKey, TMessage> validated)
            publisher = validated.InnerFor(validator);
        return Complete(publisher.PublishAsync(key, message, cancellationToken, strategy));
    }

    [AsyncMethodBuilder(typeof(PoolingAsyncValueTaskMethodBuilder<>))]
    public static async ValueTask<ValidationResult> PublishValidatedAsync<TMessage>(
        this IPublisher<TMessage> publisher,
        TMessage message,
        IAsyncValidator<TMessage> validator,
        CancellationToken cancellationToken = default,
        PublishStrategy? strategy = null)
    {
        ArgumentNullException.ThrowIfNull(publisher);
        ArgumentNullException.ThrowIfNull(validator);
        cancellationToken.ThrowIfCancellationRequested();
        var result = await validator.ValidateAsync(message, cancellationToken).ConfigureAwait(false);
        cancellationToken.ThrowIfCancellationRequested();
        if (result.IsValid)
            await publisher.PublishAsync(message, cancellationToken, strategy).ConfigureAwait(false);
        return result;
    }

    [AsyncMethodBuilder(typeof(PoolingAsyncValueTaskMethodBuilder<>))]
    public static async ValueTask<ValidationResult> PublishValidatedAsync<TKey, TMessage>(
        this IPublisher<TKey, TMessage> publisher,
        TKey key,
        TMessage message,
        IAsyncKeyedValidator<TKey, TMessage> validator,
        CancellationToken cancellationToken = default,
        PublishStrategy? strategy = null) where TKey : notnull
    {
        ArgumentNullException.ThrowIfNull(publisher);
        ArgumentNullException.ThrowIfNull(validator);
        cancellationToken.ThrowIfCancellationRequested();
        var result = await validator.ValidateAsync(key, message, cancellationToken).ConfigureAwait(false);
        cancellationToken.ThrowIfCancellationRequested();
        if (result.IsValid)
            await publisher.PublishAsync(key, message, cancellationToken, strategy).ConfigureAwait(false);
        return result;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static ValidationResult TryPublish<TMessage>(
        this ISyncPublisher<TMessage> publisher,
        in TMessage message,
        IValidator<TMessage> validator,
        CancellationToken cancellationToken = default,
        PublishStrategy? strategy = null)
    {
        ArgumentNullException.ThrowIfNull(publisher);
        ArgumentNullException.ThrowIfNull(validator);
        cancellationToken.ThrowIfCancellationRequested();
        var result = validator.Validate(in message);
        if (!result.IsValid)
            return result;

        if (publisher is ValidatingSyncPublisher<TMessage> validated)
            publisher = validated.InnerFor(validator);
        publisher.Publish(in message, cancellationToken, strategy);
        return result;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static ValidationResult TryPublish<TKey, TMessage>(
        this ISyncPublisher<TKey, TMessage> publisher,
        TKey key,
        in TMessage message,
        IKeyedValidator<TKey, TMessage> validator,
        CancellationToken cancellationToken = default,
        PublishStrategy? strategy = null) where TKey : notnull
    {
        ArgumentNullException.ThrowIfNull(publisher);
        ArgumentNullException.ThrowIfNull(validator);
        cancellationToken.ThrowIfCancellationRequested();
        var result = validator.Validate(in key, in message);
        if (!result.IsValid)
            return result;

        if (publisher is ValidatingSyncKeyedPublisher<TKey, TMessage> validated)
            publisher = validated.InnerFor(validator);
        publisher.Publish(key, in message, cancellationToken, strategy);
        return result;
    }

    private static ValueTask<ValidationResult> Complete(ValueTask pending) =>
        pending == default ? default : AwaitPublishAsync(pending);

    [AsyncMethodBuilder(typeof(PoolingAsyncValueTaskMethodBuilder<>))]
    private static async ValueTask<ValidationResult> AwaitPublishAsync(ValueTask pending)
    {
        await pending.ConfigureAwait(false);
        return ValidationResult.Valid;
    }
}
