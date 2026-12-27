using ZenValidation;

if (args is not ["--verify"]) throw new ArgumentException("Pass --verify.");

var ok = new Basket("a@b.cd", [new(1), new(2)]);
var one = new Basket("a@b.cd", [new(1), new(0)]);
var many = new Basket("invalid", [new(0), new(0)]);
if (BasketValidator.Validate(one)[0].PropertyPath != "Items[1].Quantity" ||
    BasketValidator.Validate(many).ToDictionary().Count != 3 || BasketValidator.Schema.HasAsyncRules)
    throw new InvalidOperationException("Incorrect generated schema or error details.");

Run(1_000);
var start = GC.GetAllocatedBytesForCurrentThread();
var checksum = Run(10_000);
var bytes = GC.GetAllocatedBytesForCurrentThread() - start;
if (checksum != 50_000 || bytes != 0)
    throw new InvalidOperationException($"checksum={checksum}, allocated={bytes}");
Console.WriteLine($"Standalone checksum={checksum}, allocated={bytes} B");

int Run(int count)
{
    Span<ValidationToken> tokens = stackalloc ValidationToken[3];
    var total = 0;
    for (int i = 0; i < count; i++)
    {
        total += BasketValidator.Validate(ok).Count;
        total += BasketValidator.Validate(one).Count;
        total += BasketValidator.ValidateFirst(many).Count;
        total += BasketValidator.ValidateTokens(many, tokens);
    }
    return total;
}

public record Basket(string Email, Item[] Items);
public record Item(int Quantity);

[ZenValidator]
public sealed partial class BasketValidator : Validator<Basket>
{
    protected override void DefineRules(RuleBuilder<Basket> rules)
    {
        rules.For(x => x.Email).NotEmpty().Email();
        rules.For(x => x.Items).NotEmpty().ForEach<Item>(items => items.For(x => x.Quantity).GreaterThan(0));
    }
}
