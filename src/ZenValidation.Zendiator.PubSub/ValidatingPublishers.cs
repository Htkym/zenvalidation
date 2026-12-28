using global::Zendiator;
using global::Zendiator.PubSub;

namespace ZenValidation.Zendiator.PubSub;

public sealed class ValidatingPublisher<TMessage>(
    IPublisher<TMessage> inner, IValidator<TMessage> validator) : IPublisher<TMessage>
{
    internal IPublisher<TMessage> InnerFor(IValidator<TMessage> candidate) =>
        ReferenceEquals(validator, candidate) ? inner : this;

    public ValueTask PublishAsync(TMessage message, CancellationToken cancellationToken = default, PublishStrategy? strategy = null)
    {
        cancellationToken.ThrowIfCancellationRequested();
        validator.Validate(in message).ThrowIfInvalid();
        return inner.PublishAsync(message, cancellationToken, strategy);
    }
}

public sealed class ValidatingKeyedPublisher<TKey, TMessage>(
    IPublisher<TKey, TMessage> inner, IKeyedValidator<TKey, TMessage> validator) : IPublisher<TKey, TMessage>
    where TKey : notnull
{
    internal IPublisher<TKey, TMessage> InnerFor(IKeyedValidator<TKey, TMessage> candidate) =>
        ReferenceEquals(validator, candidate) ? inner : this;

    public ValueTask PublishAsync(TKey key, TMessage message, CancellationToken cancellationToken = default, PublishStrategy? strategy = null)
    {
        cancellationToken.ThrowIfCancellationRequested();
        validator.Validate(in key, in message).ThrowIfInvalid();
        return inner.PublishAsync(key, message, cancellationToken, strategy);
    }
}

public sealed class ValidatingSyncPublisher<TMessage>(
    ISyncPublisher<TMessage> inner, IValidator<TMessage> validator) : ISyncPublisher<TMessage>
{
    internal ISyncPublisher<TMessage> InnerFor(IValidator<TMessage> candidate) =>
        ReferenceEquals(validator, candidate) ? inner : this;

    public void Publish(in TMessage message, CancellationToken cancellationToken = default, PublishStrategy? strategy = null)
    {
        cancellationToken.ThrowIfCancellationRequested();
        validator.Validate(in message).ThrowIfInvalid();
        inner.Publish(in message, cancellationToken, strategy);
    }
}

public sealed class ValidatingSyncKeyedPublisher<TKey, TMessage>(
    ISyncPublisher<TKey, TMessage> inner, IKeyedValidator<TKey, TMessage> validator) : ISyncPublisher<TKey, TMessage>
    where TKey : notnull
{
    internal ISyncPublisher<TKey, TMessage> InnerFor(IKeyedValidator<TKey, TMessage> candidate) =>
        ReferenceEquals(validator, candidate) ? inner : this;

    public void Publish(TKey key, in TMessage message, CancellationToken cancellationToken = default, PublishStrategy? strategy = null)
    {
        cancellationToken.ThrowIfCancellationRequested();
        validator.Validate(in key, in message).ThrowIfInvalid();
        inner.Publish(key, in message, cancellationToken, strategy);
    }
}
