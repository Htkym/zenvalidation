using BenchmarkDotNet.Attributes;
using Microsoft.Extensions.DependencyInjection;
using ZenValidation.Zendiator;
using global::Zendiator;
#if ZENDIATOR_21
using ZenValidation.Zendiator.PubSub;
using global::Zendiator.PubSub;
#endif

namespace ZenValidation.Benchmarks;

[ValidateInline]
public readonly record struct Reserve(int Count) : ISyncRequest<Validated<int>>
{
    [Handler]
    public static Validated<int> Handle(Reserve command) => command.Count;
}

[ZenValidator]
public sealed partial class ReserveValidator : Validator<Reserve>
{
    protected override void DefineRules(RuleBuilder<Reserve> rules) => rules.For(x => x.Count).GreaterThan(0);
}

#if NET11_0_OR_GREATER
public sealed record Reserved(int Count);
public union Outcome(Reserved, ValidationFailed);

[Validate]
public readonly record struct ReferenceReserve(int Count) : ISyncRequest<Outcome>
{
    [Handler]
    public static Outcome Handle(ReferenceReserve command) => new Reserved(command.Count);
}

[ZenValidator]
public sealed partial class ReferenceValidator : Validator<ReferenceReserve>
{
    protected override void DefineRules(RuleBuilder<ReferenceReserve> rules) => rules.For(x => x.Count).GreaterThan(0);
}
#endif

[MemoryDiagnoser]
public class ZendiatorEndToEndBenchmarks : IDisposable
{
    private readonly ServiceProvider _provider;
    private readonly IServiceScope _scope;
    private readonly IZendiator _mediator;

    public ZendiatorEndToEndBenchmarks()
    {
        var services = new ServiceCollection();
        services.AddZenValidation();
        services.AddZendiator();
        _provider = services.BuildServiceProvider(validateScopes: true);
        _scope = _provider.CreateScope();
        _mediator = _scope.ServiceProvider.GetRequiredService<IZendiator>();
    }

    [Benchmark]
    public int Accepted() => _mediator.Send(new Reserve(7)).TryGetValue(out int value) ? value : -1;

    [Benchmark]
    public int Rejected() => _mediator.Send(new Reserve(0)).TryGetValue(out ValidationResult result) ? result.Count : -1;

#if NET11_0_OR_GREATER
    [Benchmark]
    public int ReferenceRejected() => _mediator.Send(new ReferenceReserve(0)) is ValidationFailed failed ? failed.Result.Count : -1;
#endif

    internal void Add(List<Measurement> list)
    {
        list.Add(new("Send/Accepted", "Inline", Accepted, 7, 0));
        list.Add(new("Send/Rejected", "Inline", Rejected, 1, 0));
#if NET11_0_OR_GREATER
        list.Add(new("Send/Rejected", "Reference", ReferenceRejected, 1, MaximumBytes: 64));
#endif
    }

    [GlobalCleanup]
    public void Dispose()
    {
        _scope.Dispose();
        _provider.Dispose();
    }
}

#if ZENDIATOR_21
[MemoryDiagnoser]
public class TopicBenchmarks : IDisposable
{
    private readonly CheckoutOrder _order = new() { Lines = [new(), new(), new()] };
    private readonly List<PubSubSubscription> _subscriptions = [];
    private readonly ServiceProvider _provider;
    private readonly ISyncPublisher<CheckoutOrder> _publisher;
    private readonly ServiceProvider _baseline;
    private readonly ISyncPublisher<Reserve> _quantity;
    private readonly ISyncPublisher<Reserve> _baselineQuantity;
    private readonly ISyncPublisher<CheckoutOrder> _unchecked;
    private readonly IValidator<CheckoutOrder> _validator = CheckoutOrderRules.Instance;
    private int _delivered;

    [Params(0, 1, 8, 32)]
    public int Subscribers
    {
        get; set;
    }

    public TopicBenchmarks()
    {
        var services = new ServiceCollection();
        services.AddZendiatorPubSub(o => o.AddSyncTopic<CheckoutOrder>().AddSyncTopic<Reserve>());
        _provider = services.BuildServiceProvider();
        _publisher = _provider.GetRequiredService<ISyncPublisher<CheckoutOrder>>();
        _baseline = services.BuildServiceProvider();
        _unchecked = _baseline.GetRequiredService<ISyncPublisher<CheckoutOrder>>();
        _quantity = _provider.GetRequiredService<ISyncPublisher<Reserve>>();
        _baselineQuantity = _baseline.GetRequiredService<ISyncPublisher<Reserve>>();
    }

    [GlobalSetup]
    public void Setup()
    {
        var subscriber = _provider.GetRequiredService<ISyncSubscriber<CheckoutOrder>>();
        var baseline = _baseline.GetRequiredService<ISyncSubscriber<CheckoutOrder>>();
        var quantity = _provider.GetRequiredService<ISyncSubscriber<Reserve>>();
        var quantityBaseline = _baseline.GetRequiredService<ISyncSubscriber<Reserve>>();
        for (int i = 0; i < Subscribers; i++)
        {
            _subscriptions.Add(subscriber.Subscribe(Receive));
            _subscriptions.Add(baseline.Subscribe(ValidateAndReceive));
            _subscriptions.Add(quantity.Subscribe(ReceiveQuantity));
            _subscriptions.Add(quantityBaseline.Subscribe(ValidateAndReceiveQuantity));
        }
        if (subscriber.SubscriberCount != Subscribers || baseline.SubscriberCount != Subscribers || PerSubscriber() != Subscribers || Once() != Subscribers)
            throw new InvalidOperationException("Unexpected delivery count.");
        var rejected = _order with
        {
            Discount = _order.Subtotal + 1
        };
        _delivered = 0;
        if (_publisher.TryPublish(in rejected, _validator).Count != 1 || _delivered != 0)
            throw new InvalidOperationException("Rejected message was delivered.");
    }

    private void Receive(CheckoutOrder order) => _delivered++;

    private void ValidateAndReceive(CheckoutOrder order)
    {
        _validator.Validate(in order).ThrowIfInvalid();
        Receive(order);
    }

    private void ReceiveQuantity(in Reserve message) => _delivered += message.Count;

    private void ValidateAndReceiveQuantity(in Reserve message)
    {
        ReserveValidator.Instance.Validate(in message).ThrowIfInvalid();
        ReceiveQuantity(in message);
    }

    [Benchmark]
    public int QuantityOnce()
    {
        _delivered = 0;
        _quantity.TryPublish(new Reserve(1), ReserveValidator.Instance).ThrowIfInvalid();
        return _delivered;
    }

    [Benchmark]
    public int QuantityPerSubscriber()
    {
        _delivered = 0;
        _baselineQuantity.Publish(new Reserve(1));
        return _delivered;
    }

    [Benchmark]
    public int DeliveryOnly()
    {
        _delivered = 0;
        _publisher.Publish(in _order);
        return _delivered;
    }

    [Benchmark(Baseline = true)]
    public int PerSubscriber()
    {
        _delivered = 0;
        _unchecked.Publish(in _order);
        return _delivered;
    }

    [Benchmark]
    public int Once()
    {
        _delivered = 0;
        _publisher.TryPublish(in _order, _validator).ThrowIfInvalid();
        return _delivered;
    }

    internal void Add(List<Measurement> list)
    {
        Setup();
        list.Add(new($"Topic/{Subscribers}", "PerSubscriber", PerSubscriber, Subscribers, 0));
        list.Add(new($"Topic/{Subscribers}", "Once", Once, Subscribers, 0));
        list.Add(new($"Topic/{Subscribers}/Quantity", "PerSubscriber", QuantityPerSubscriber, Subscribers, 0));
        list.Add(new($"Topic/{Subscribers}/Quantity", "Once", QuantityOnce, Subscribers, 0));
        list.Add(new($"Topic/{Subscribers}/Dispatch", "DeliveryOnly", DeliveryOnly, Subscribers, 0));
    }

    [GlobalCleanup]
    public void Dispose()
    {
        foreach (var item in _subscriptions)
            item.Dispose();
        _baseline.Dispose();
        _provider.Dispose();
    }
}
#endif
