using Microsoft.Extensions.DependencyInjection;
using Xunit;
using global::Zendiator;
#if ZENDIATOR_21
using ZenValidation.Zendiator.PubSub;
using global::Zendiator.PubSub;
#endif

namespace ZenValidation.Zendiator.Tests;

public sealed class RouteTests : IDisposable
{
    private delegate int[] DirectSend(in Lookup request, CancellationToken token);

    private readonly Calls _calls = new();
    private readonly ServiceProvider _provider;
    private readonly IServiceScope _scope;
    private readonly IZendiator _mediator;
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    internal static void Register(IServiceCollection services, Calls calls)
    {
        services.AddSingleton(calls).AddZenValidation();
#if ZENDIATOR_21
        services.AddZendiator(c =>
        {
            c.AddModule<ZenValidationModule>();
            c.AddNotification<Dynamic>();
            c.UsePubSub();
        });
        services.AddValidatedTopic<Dynamic>();
#else
        services.AddZendiator();
#endif
    }

    public RouteTests()
    {
        var services = new ServiceCollection();
        Register(services, _calls);
        _provider = services.BuildServiceProvider(validateScopes: true);
        _scope = _provider.CreateScope();
        _mediator = _scope.ServiceProvider.GetRequiredService<IZendiator>();
    }

    public void Dispose()
    {
        _scope.Dispose();
        _provider.Dispose();
    }

    [Fact]
    public void Inline_send_preserves_settings_and_returns_typed_cases_without_allocating()
    {
        Assert.False(default(Validated<int>).HasValue);
        Assert.Throws<ArgumentException>(() => new Validated<int>(ValidationResult.Valid));
        var token = Token;
        var good = new InlineRequest(3);
        var bad = new InlineRequest(0);
        Assert.True(_mediator.Send(good, token).TryGetValue(out int number));
        Assert.Equal(3, number);
        Assert.True(_mediator.Send(bad, token).TryGetValue(out ValidationResult failure));
        Assert.Equal("Positive", failure[0].ErrorCode);
        Assert.Equal((2, 1, 1), (_calls.Checks, _calls.Handles, failure.Count));
        for (var i = 0; i < 25_000; i++)
        {
            _mediator.Send(good, token);
            _mediator.Send(bad, token);
        }
        _calls.Checks = _calls.Handles = 0;
        var total = 0;
        var start = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < 10_000; i++)
        {
            if (_mediator.Send(good, token).TryGetValue(out int value))
                total += value;
            if (_mediator.Send(bad, token).TryGetValue(out ValidationResult result))
                total += result.Count;
        }
        var bytes = GC.GetAllocatedBytesForCurrentThread() - start;
        Assert.Equal((40_000, 20_000, 10_000), (total, _calls.Checks, _calls.Handles));
        Assert.Equal(0, bytes);
    }

    [Fact]
    public void Sync_guard_precedes_void_handler()
    {
        Assert.Throws<ValidationException>(() => _mediator.Send(new VoidRequest(0), Token));
        _mediator.Send(new VoidRequest(2), Token);
        Assert.Equal((2, 1), (_calls.Checks, _calls.Handles));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Async_guard_precedes_handler_and_preserves_settings(bool suspend)
    {
        _calls.Suspend = suspend;
        var error = await Assert.ThrowsAsync<ValidationException>(async () => await _mediator.SendAsync(new AsyncRequest(0), Token));
        var valid = _mediator.SendAsync(new AsyncRequest(2), Token);
        if (!suspend)
            Assert.True(valid.IsCompletedSuccessfully);
        Assert.Equal(2, await valid);
        Assert.Equal((2, 1, 1), (_calls.Checks, _calls.Handles, error.Result.Count));
    }

    [Fact]
    public async Task Named_registration_limits_generated_multi_routes_to_its_handlers()
    {
        var services = new ServiceCollection();
        services.AddSingleton(_calls).AddZenValidation();
        services.AddZendiator<BatchRoutes>(c =>
        {
            c.AddHandler<First>();
            c.AddHandler<Second>();
        });
        using var provider = services.BuildServiceProvider(true);
        using var scope = provider.CreateScope();
        var sender = scope.ServiceProvider.GetRequiredService<Generated.BatchRoutes.IZendiator>();
        Assert.Equal([2, 3], sender.SendAll(new Lookup(2), Token));
        var result = await sender.SendAllAsync(new ParallelLookup(2), Token);
        Assert.Equal([2, 3], result);
        Assert.Equal((2, 4), (_calls.Checks, _calls.Handles));
        var concrete = (Generated.BatchRoutes.Mediator)sender;
        Assert.Throws<ValidationException>(() => concrete.SendAll(new Lookup(0), Token));
        Assert.Equal([2, 3], concrete.SendAll(new Lookup(2), Token));
        _calls.Suspend = true;
        await Assert.ThrowsAsync<ValidationException>(async () => await concrete.SendAllAsync(new ParallelLookup(0), Token));
        var named = await concrete.SendAllAsync(new ParallelLookup(2), Token);
        Assert.Equal([2, 3], named);
        Assert.Equal((6, 8), (_calls.Checks, _calls.Handles));
    }

    [Fact]
    public async Task Concrete_multi_calls_share_validation_across_handlers_and_keep_nested_calls_separate()
    {
        var concrete = Assert.IsType<global::Zendiator.Mediator>(_mediator);
        var request = new Lookup(3);
        var token = Token;
        Assert.Throws<ValidationException>(() => concrete.SendAll(new Lookup(0), token));
        _calls.OnHandle = () =>
        {
            _calls.OnHandle = null;
            Assert.Equal([3, 4], concrete.SendAll(request));
        };
        var destination = new int[2];
        Assert.Equal(2, concrete.SendAll(in request, destination, token));
        Assert.Equal([3, 4], destination);
        Assert.Equal((3, 4), (_calls.Checks, _calls.Handles));

        _calls.Suspend = true;
        await Assert.ThrowsAsync<ValidationException>(async () => await concrete.SendAllAsync(new ParallelLookup(0), token));
        var result = await concrete.SendAllAsync(token: token, request: new ParallelLookup(5));
        Assert.Equal([5, 6], result);
        Assert.Equal((5, 6), (_calls.Checks, _calls.Handles));

        global::Zendiator.Mediator? optional = concrete;
        Assert.Equal([3, 4], Assert.IsType<int[]>(optional?.SendAll(request, token)));
        optional = null;
        Assert.Null(optional?.SendAll(request, token));
        Assert.Equal((6, 8), (_calls.Checks, _calls.Handles));
    }

    [Fact]
    public async Task Direct_calls_on_unrelated_mediators_are_untouched()
    {
        var unrelated = new Other.Mediator();
        Assert.Equal(-3, unrelated.SendAll(new Lookup(3), Token));
        Assert.Equal(-4, await unrelated.SendAllAsync(new ParallelLookup(4), Token));

        var concrete = (global::Zendiator.Mediator)_mediator;
        Assert.Equal([-5], concrete.SendAll(new OtherLookup(5), Token));
        Assert.Equal(0, _calls.Checks);
    }

    [Fact]
    public void A_reentrant_check_cannot_reuse_a_pending_or_failed_validation()
    {
        DirectSend unscoped = Assert.IsType<global::Zendiator.Mediator>(_mediator).SendAll;
        _calls.OnCheck = () =>
        {
            _calls.OnCheck = null;
            Assert.Throws<ValidationException>(() => unscoped(new Lookup(0), Token));
        };
        Assert.Throws<ValidationException>(() => _mediator.SendAll(new Lookup(0), Token));
        Assert.Equal((2, 0), (_calls.Checks, _calls.Handles));
    }

    [Fact]
    public async Task Multi_dispatch_is_scoped_to_the_call_even_for_the_same_input()
    {
        var value = new Lookup(3);
        _calls.OnHandle = () =>
        {
            _calls.OnHandle = null;
            Assert.Equal([3, 4], _mediator.SendAll(in value, Token));
        };
        var destination = new int[2];
        Assert.Equal(2, _mediator.SendAll(in value, destination, Token));
        Assert.Equal([3, 4], destination);
        Assert.Equal((2, 4), (_calls.Checks, _calls.Handles));
        Assert.Equal([3, 4], _mediator.SendAll(in value, Token));
        Assert.Equal((3, 6), (_calls.Checks, _calls.Handles));

        _calls.Suspend = true;
        var same = new ParallelLookup(2);
        var pending = Enumerable.Range(0, 8).Select(_ => _mediator.SendAllAsync(same, Token).AsTask()).ToArray();
        foreach (var result in await Task.WhenAll(pending))
            Assert.Equal([2, 3], result);
        Assert.Equal((11, 22), (_calls.Checks, _calls.Handles));
    }

    [Fact]
    public async Task Multi_routes_check_once_before_any_handler()
    {
        Assert.Throws<ValidationException>(() => _mediator.SendAll(new Lookup(0), Token));
        Assert.Equal([2, 3], _mediator.SendAll(new Lookup(2), Token));
        Assert.Equal((2, 2), (_calls.Checks, _calls.Handles));
        _calls.Suspend = true;
        await Assert.ThrowsAsync<ValidationException>(async () => await _mediator.SendAllAsync(new ParallelLookup(0), Token));
        var results = await _mediator.SendAllAsync(new ParallelLookup(2), Token);
        Assert.Equal([2, 3], results);
        Assert.Equal((4, 4), (_calls.Checks, _calls.Handles));
    }

    [Theory]
    [InlineData(PublishStrategy.SequentialStopOnFirstError)]
    [InlineData(PublishStrategy.ParallelWhenAll)]
    public async Task Common_publication_guard_precedes_subscribers(PublishStrategy strategy)
    {
        await Assert.ThrowsAsync<ValidationException>(async () => await _mediator.PublishAsync(new Notice(0), Token, strategy));
        await _mediator.PublishAsync(new Notice(1), Token, strategy);
        Assert.Equal((2, 2), (_calls.Checks, _calls.Handles));
        Assert.Throws<ValidationException>(() => _mediator.Publish(new Notice(0), Token, strategy));
        _mediator.Publish(new Notice(1), Token, strategy);
        Assert.Equal((4, 4), (_calls.Checks, _calls.Handles));
    }

    [Fact]
    public async Task Invalid_stream_never_starts_producer()
    {
        _calls.Suspend = true;
        await Assert.ThrowsAsync<ValidationException>(async () =>
        {
            await foreach (var _ in _mediator.StreamAsync(new Rows(0), Token))
                Assert.Fail("Invalid stream yielded an item.");
        });
        Assert.Equal((1, 0), (_calls.Checks, _calls.Handles));
        var rows = new List<int>();
        await foreach (var row in _mediator.StreamAsync(new Rows(3), Token))
            rows.Add(row);
        Assert.Equal([3], rows);
        Assert.Equal((2, 1), (_calls.Checks, _calls.Handles));
    }

#if NET11_0_OR_GREATER
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Union_failure_skips_the_handler_and_materializes_errors_on_demand(bool suspend)
    {
        _calls.Suspend = suspend;
        var error = Assert.IsType<ValidationFailed>(_mediator.Send(new Save(0), Token).Value);
        Assert.Equal(["Enter a positive number."], error.Errors["Number"]);
        Assert.Same(error.Errors, error.Errors);
        Assert.Equal(new Accepted(2), _mediator.Send(new Save(2), Token).Value);
        Assert.IsType<ValidationFailed>((await _mediator.SendAsync(new SaveAsync(0), Token)).Value);
        Assert.Equal(new Accepted(3), (await _mediator.SendAsync(new SaveAsync(3), Token)).Value);
        Assert.Equal((4, 2), (_calls.Checks, _calls.Handles));
    }
#endif

#if ZENDIATOR_21
    [Fact]
    public async Task Bridge_uses_the_decorated_publisher_for_sync_and_async_routes()
    {
        var sp = _scope.ServiceProvider;
        using var listener = sp.GetRequiredService<ISubscriber<Dynamic>>().Subscribe(m => _calls.Handle(m.Number));
        using var syncListener = sp.GetRequiredService<ISyncSubscriber<Dynamic>>().Subscribe((in Dynamic m) => _calls.Handle(m.Number));
        await Assert.ThrowsAsync<ValidationException>(async () => await _mediator.PublishAsync(new Dynamic(0), Token));
        Assert.Throws<ValidationException>(() => _mediator.Publish(new Dynamic(0), Token));
        Assert.Equal((2, 0), (_calls.Checks, _calls.Handles));
        await _mediator.PublishAsync(new Dynamic(1), Token);
        _mediator.Publish(new Dynamic(1), Token);
        Assert.Equal((4, 2), (_calls.Checks, _calls.Handles));
    }

    [Fact]
    public void Module_routes_and_cascaded_requests_cannot_bypass_guards()
    {
        Assert.Throws<ValidationException>(() => _mediator.Send(new AutoGuard(0), Token));
        Assert.Equal(4, _mediator.Send(new AutoGuard(4), Token));
        Assert.Throws<ValidationException>(() => _mediator.Send(new Enqueue(0), Token));
        Assert.Equal(42, _mediator.Send(new Enqueue(2), Token));
        Assert.Equal((4, 2), (_calls.Checks, _calls.Handles));
#if NET11_0_OR_GREATER
        Assert.IsType<ValidationFailed>(_mediator.Send(new AutoSave(0), Token).Value);
        Assert.Equal(new Accepted(3), _mediator.Send(new AutoSave(3), Token).Value);
        Assert.Equal((6, 3), (_calls.Checks, _calls.Handles));
#endif
    }
#endif
}
