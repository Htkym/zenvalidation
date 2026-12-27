using BenchmarkDotNet.Attributes;

namespace ZenValidation.Benchmarks;

[MemoryDiagnoser]
public class ComplexBenchmarks
{
    private readonly FluentCheckout _fluent = new();
    private readonly CraftCheckout _craft = new();
    private readonly CheckoutOrderValidator _zero = new(new AddressValidator(), new OrderLineValidator());
    private readonly Annotations<CheckoutOrder> _annotations = new();
    private CheckoutOrder _order = null!;

    private readonly ValidationToken[] _tokens = new ValidationToken[16];

    [Params(0, 1, 4)]
    public int Failures
    {
        get; set;
    }

    [Params(3, 32)]
    public int Lines
    {
        get; set;
    }

    [GlobalSetup]
    public void Setup()
    {
        var lines = Enumerable.Range(0, Lines).Select(_ => new OrderLine()).ToArray();
        _order = new CheckoutOrder { Lines = lines };
        var last = $"Lines[{Lines - 1}]";
        switch (Failures)
        {
            case 0:
                Check(_order, []);
                break;
            case 1:
                lines[^1] = new()
                {
                    UnitPrice = 0
                };
                Check(_order, [$"{last}.UnitPrice"]);
                break;
            case 4:
                _order = _order with
                {
                    CustomerId = "",
                    Discount = _order.Subtotal + 1
                };
                lines[^1] = new()
                {
                    Quantity = 0,
                    UnitPrice = 0
                };
                Check(_order, ["CustomerId", "Discount", $"{last}.Quantity", $"{last}.UnitPrice"]);
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(Failures));
        }

        Check(new()
        {
            Lines = [],
            Address = new()
            {
                PostalCode = " "
            }
        }, ["Lines", "Address.PostalCode"]);
        Check(new()
        {
            Lines = [new() { Quantity = -1 }, new() { UnitPrice = 0 }],
            Address = new()
            {
                PostalCode = "12345678901"
            }
        },
            ["Lines[0].Quantity", "Lines[1].UnitPrice", "Address.PostalCode"]);
        Check(new()
        {
            Lines = [new()],
            Discount = 48,
            Address = new()
            {
                PostalCode = "1234567890"
            }
        }, []);
    }

    private void Check(CheckoutOrder order, string[] expected)
    {
        Span<ValidationToken> tokens = stackalloc ValidationToken[16];
        Parity.CheckZen(expected, CheckoutOrderRules.Validate(order), CheckoutOrderRules.ValidateFirst(order),
            CheckoutOrderRules.IsValid(order), CheckoutOrderRules.ValidateTokens(order, tokens), tokens);
        Parity.Check(expected, Handwritten.Validate(order), Handwritten.IsValid(order),
            _fluent.Validate(order), _craft.Validate(order), _zero.Validate(order),
            CheckoutOrder.Validate(order), _annotations.Paths(order));
    }

    [Benchmark]
    public int Zen() => CheckoutOrderRules.Validate(_order).Count;

    [Benchmark]
    public int Tokens() => CheckoutOrderRules.ValidateTokens(_order, _tokens);

    [Benchmark(Baseline = true)]
    public int Manual() => Handwritten.Validate(_order)?.Count ?? 0;

    [Benchmark]
    public int FluentValidation() => _fluent.Validate(_order).Errors.Count;

    [Benchmark]
    public int ValiCraft() => _craft.Validate(_order)?.Errors.Count ?? 0;

    [Benchmark]
    public int ZeroAlloc() => _zero.Validate(_order).Failures.Length;

    [Benchmark]
    public int Immediate() => CheckoutOrder.Validate(_order).Errors.Count;

    [Benchmark]
    public int DataAnnotations() => _annotations.Count(_order);

    internal void Add(List<Measurement> list)
    {
        Setup();
        string suite = $"Complex{Lines}/{Failures}";
        list.AddRange([
            new(suite, "ZenValidation", Zen, Failures, Failures == 4 ? 72 : 0),
            new(suite, "Handwritten", Manual, Failures),
            new(suite, "FluentValidation", FluentValidation, Failures),
            new(suite, "ValiCraft", ValiCraft, Failures),
            new(suite, "ZeroAlloc.Validation", ZeroAlloc, Failures),
            new(suite, "Immediate.Validations", Immediate, Failures),
            new(suite, "Microsoft.Extensions.Validation", DataAnnotations, Failures),
            new(suite, "ZenValidation.Tokens", Tokens, Failures, 0),
            new(suite + "/First", "ZenValidation", () => CheckoutOrderRules.ValidateFirst(_order).Count, Math.Min(1, Failures), 0),
            new(suite + "/Decision", "Handwritten", () => Handwritten.IsValid(_order) ? 1 : 0, Failures == 0 ? 1 : 0, 0),
            new(suite + "/Decision", "ZenValidation", () => CheckoutOrderRules.IsValid(_order) ? 1 : 0, Failures == 0 ? 1 : 0, 0)
        ]);
    }
}
