#if ZENDIATOR_21
using Microsoft.Extensions.DependencyInjection;
using Xunit;
using global::Zendiator;
using global::Zendiator.PubSub;
using ZenValidation.Zendiator.PubSub;

namespace ZenValidation.Zendiator.Tests;

public sealed class PubSubTests : IDisposable
{
    private readonly Calls _calls = new();
    private readonly ServiceProvider _provider;
    private readonly IServiceScope _scope;
    private IServiceProvider Services => _scope.ServiceProvider;
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public PubSubTests()
    {
        var services = new ServiceCollection();
        services.AddSingleton(_calls).AddZenValidation();
        services.AddZendiatorPubSub(options => options.AddTopic<Dynamic>().AddSyncTopic<Dynamic>()
            .AddKeyedTopic<int, Dynamic>().AddSyncKeyedTopic<int, Dynamic>());
        services.AddValidatedTopic<Dynamic>().AddValidatedKeyedTopic<int, Dynamic>();
        services.AddValidatedTopic<Dynamic>().AddValidatedKeyedTopic<int, Dynamic>();
        _provider = services.BuildServiceProvider(validateScopes: true);
        _scope = _provider.CreateScope();
    }

    public void Dispose()
    {
        _scope.Dispose();
        _provider.Dispose();
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(8)]
    [InlineData(32)]
    public async Task Checks_once_at_topic_entry_for_any_number_of_subscribers(int count)
    {
        var publisher = Services.GetRequiredService<IPublisher<Dynamic>>();
        var syncPublisher = Services.GetRequiredService<ISyncPublisher<Dynamic>>();
        var subscriber = Services.GetRequiredService<ISubscriber<Dynamic>>();
        var syncSubscriber = Services.GetRequiredService<ISyncSubscriber<Dynamic>>();
        var validator = Services.GetRequiredService<IValidator<Dynamic>>();
        var subscriptions = new List<PubSubSubscription>();
        for (var i = 0; i < count; i++)
        {
            subscriptions.Add(subscriber.SubscribeAsync(async (message, token) =>
            {
                await Task.Yield();
                token.ThrowIfCancellationRequested();
                _calls.Handle(message.Number);
            }));
            subscriptions.Add(syncSubscriber.Subscribe((in Dynamic message) => _calls.Handle(message.Number)));
        }

        Assert.Equal((count, count), (subscriber.SubscriberCount, syncSubscriber.SubscriberCount));
        var valid = new Dynamic(2);
        var invalid = new Dynamic(0);
        Assert.False((await publisher.PublishValidatedAsync(invalid, validator, Token)).IsValid);
        Assert.False(syncPublisher.TryPublish(in invalid, validator, Token).IsValid);
        await Assert.ThrowsAsync<ValidationException>(async () => await publisher.PublishAsync(invalid, Token));
        Assert.Throws<ValidationException>(() => syncPublisher.Publish(in invalid, Token));
        Assert.Equal((4, 0), (_calls.Checks, _calls.Handles));

        Assert.True((await publisher.PublishValidatedAsync(valid, validator, Token, PublishStrategy.ParallelWhenAll)).IsValid);
        Assert.True(syncPublisher.TryPublish(in valid, validator, Token).IsValid);
        await publisher.PublishAsync(valid, Token);
        syncPublisher.Publish(in valid, Token);
        Assert.Equal((8, count * 4), (_calls.Checks, _calls.Handles));
        foreach (var subscription in subscriptions)
            subscription.Dispose();
    }

    [Fact]
    public async Task Key_must_match_before_any_keyed_subscriber_can_run()
    {
        var publisher = Services.GetRequiredService<IPublisher<int, Dynamic>>();
        var syncPublisher = Services.GetRequiredService<ISyncPublisher<int, Dynamic>>();
        var validator = Services.GetRequiredService<IKeyedValidator<int, Dynamic>>();
        using var first = Services.GetRequiredService<ISubscriber<int, Dynamic>>().Subscribe(2, m => _calls.Handle(m.Number));
        using var second = Services.GetRequiredService<ISyncSubscriber<int, Dynamic>>().Subscribe(2, (in Dynamic m) => _calls.Handle(m.Number));

        var mismatched = new Dynamic(3);
        var failed = await publisher.PublishValidatedAsync(2, mismatched, validator, Token);
        Assert.Equal("KeyMismatch", failed[0].ErrorCode);
        Assert.False(syncPublisher.TryPublish(2, in mismatched, validator, Token).IsValid);
        await Assert.ThrowsAsync<ValidationException>(async () => await publisher.PublishAsync(2, mismatched, Token));
        Assert.Throws<ValidationException>(() => syncPublisher.Publish(2, in mismatched, Token));
        Assert.Equal((4, 0), (_calls.Checks, _calls.Handles));

        var valid = new Dynamic(2);
        Assert.True((await publisher.PublishValidatedAsync(2, valid, validator, Token)).IsValid);
        Assert.True(syncPublisher.TryPublish(2, in valid, validator, Token).IsValid);
        await publisher.PublishAsync(2, valid, Token);
        syncPublisher.Publish(2, in valid, Token);
        Assert.Equal((8, 4), (_calls.Checks, _calls.Handles));
    }

    [Fact]
    public async Task Suspended_validation_must_finish_before_publish_and_honor_cancellation()
    {
        _calls.Suspend = true;
        var publisher = Services.GetRequiredService<IPublisher<ParallelLookup>>();
        var keyed = Services.GetRequiredService<IPublisher<int, ParallelLookup>>();
        var validator = Services.GetRequiredService<IAsyncValidator<ParallelLookup>>();
        var keyedValidator = Services.GetRequiredService<IAsyncKeyedValidator<int, ParallelLookup>>();
        using var subscriber = Services.GetRequiredService<ISubscriber<ParallelLookup>>().Subscribe(m => _calls.Handle(m.Number));
        using var keyedSubscriber = Services.GetRequiredService<ISubscriber<int, ParallelLookup>>().Subscribe(2, m => _calls.Handle(m.Number));
        var message = new ParallelLookup(2);
        Assert.False((await publisher.PublishValidatedAsync(new ParallelLookup(0), validator, Token)).IsValid);
        var failed = await keyed.PublishValidatedAsync(2, new ParallelLookup(1), keyedValidator, Token);
        Assert.Equal("KeyMismatch", failed[0].ErrorCode);
        Assert.Equal(0, _calls.Handles);
        Assert.True((await publisher.PublishValidatedAsync(message, validator, Token)).IsValid);
        Assert.True((await keyed.PublishValidatedAsync(2, message, keyedValidator, Token)).IsValid);
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(Token);
        _calls.OnCheck = cancellation.Cancel;
        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () =>
            await keyed.PublishValidatedAsync(2, message, keyedValidator, cancellation.Token));
        Assert.Equal(2, _calls.Handles);
    }

    [Fact]
    public async Task Cancellation_precedes_validation_and_subscriber_failures_are_not_lost()
    {
        var publisher = Services.GetRequiredService<IPublisher<Dynamic>>();
        var validator = Services.GetRequiredService<IValidator<Dynamic>>();
        var message = new Dynamic(1);
        var canceled = new CancellationToken(canceled: true);
        var failure = await Assert.ThrowsAsync<OperationCanceledException>(async () =>
            await publisher.PublishValidatedAsync(message, validator, canceled));
        Assert.Equal(canceled, failure.CancellationToken);
        Assert.Equal(0, _calls.Checks);

        var original = new FormatException();
        using var registration = Services.GetRequiredService<ISubscriber<Dynamic>>().SubscribeAsync(async (_, _) =>
        {
            await Task.Yield();
            throw original;
        });
        Assert.Same(original, await Assert.ThrowsAsync<FormatException>(async () =>
            await publisher.PublishValidatedAsync(message, validator, Token)));
        Assert.Equal(1, _calls.Checks);
    }
}
#endif
