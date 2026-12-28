using Microsoft.Extensions.DependencyInjection;
using ZenValidation;
using ZenValidation.Zendiator;
using Zendiator;
using ZenValidation.Zendiator.PubSub;
using Zendiator.PubSub;

if (args is not ["--verify"]) throw new ArgumentException("Pass --verify.");

var services = new ServiceCollection();
services.AddZenValidation();
services.AddZendiator();
services.AddZendiatorPubSub(options => options.AddSyncTopic<Quantity>());
services.AddValidatedTopic<Quantity>();
using var provider = services.BuildServiceProvider(validateScopes: true);
using var scope = provider.CreateScope();
var mediator = scope.ServiceProvider.GetRequiredService<IZendiator>();
var accepted = new Quantity(7);
var rejected = new Quantity(0);
var publisher = scope.ServiceProvider.GetRequiredService<ISyncPublisher<Quantity>>();
var subscriber = scope.ServiceProvider.GetRequiredService<ISyncSubscriber<Quantity>>();
var delivered = 0;
using var subscription = subscriber.Subscribe((in Quantity item) => delivered += item.Count);

Run(25_000);
Quantity.Handled = 0;
delivered = 0;
var start = GC.GetAllocatedBytesForCurrentThread();
var checksum = Run(10_000);
var bytes = GC.GetAllocatedBytesForCurrentThread() - start;
if (checksum != 80_000 || bytes != 0 || Quantity.Handled != 10_000)
    throw new InvalidOperationException($"checksum={checksum}, allocated={bytes}, handled={Quantity.Handled}");
if (delivered != 70_000)
    throw new InvalidOperationException($"delivered={delivered}");
Console.WriteLine($"Zendiator.PubSub delivered={delivered}");
Console.WriteLine($"Zendiator Send checksum={checksum}, allocated={bytes} B");

int Run(int count)
{
    var total = 0;
    for (int i = 0; i < count; i++)
    {
        if (mediator.Send(accepted).TryGetValue(out int value))
            total += value;
        if (mediator.Send(rejected).TryGetValue(out ValidationResult failure))
            total += failure.Count;
        publisher.Publish(in accepted);
        if (publisher.TryPublish(in rejected, QuantityValidator.Instance).IsValid)
            throw new InvalidOperationException("A rejected message passed validation.");
    }
    return total;
}

[ValidateInline]
public readonly record struct Quantity(int Count) : ISyncRequest<Validated<int>>
{
    public static int Handled;

    [Handler]
    public static Validated<int> Handle(Quantity request)
    {
        Handled++;
        return new(request.Count);
    }
}

[ZenValidator]
public sealed partial class QuantityValidator : Validator<Quantity>
{
    protected override void DefineRules(RuleBuilder<Quantity> rules) => rules.For(x => x.Count).GreaterThan(0);
}
