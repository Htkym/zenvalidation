using BenchmarkDotNet.Attributes;

namespace ZenValidation.Benchmarks;

[MemoryDiagnoser]
public class FlatBenchmarks
{
    private readonly FluentOrder _fluent = new();
    private readonly CraftOrder _craft = new();
    private readonly CreateOrderValidator _zero = new();
    private readonly Annotations<CreateOrder> _annotations = new();
    private CreateOrder _order = null!;

    private readonly ValidationToken[] _tokens = new ValidationToken[16];

    [Params(0, 1, 3)]
    public int Failures
    {
        get; set;
    }

    [GlobalSetup]
    public void Setup()
    {
        _order = Failures switch
        {
            0 => new(),
            1 => new() { UnitPrice = 0 },
            3 => new() { CustomerId = "", Email = "invalid", Quantity = 0 },
            _ => throw new ArgumentOutOfRangeException(nameof(Failures))
        };

        Check(_order, Failures switch
        {
            0 => [],
            1 => ["UnitPrice"],
            _ => ["CustomerId", "Email", "Quantity"]
        });
        Check(new()
        {
            CustomerId = new string('x', 32),
            UnitPrice = 1
        }, []);
        Check(new()
        {
            CustomerId = new string('x', 33),
            Quantity = -1
        }, ["CustomerId", "Quantity"]);
        Check(new()
        {
            CustomerId = " ",
            Email = "a@b"
        }, ["CustomerId", "Email"]);
    }

    private void Check(CreateOrder order, string[] expected)
    {
        Span<ValidationToken> tokens = stackalloc ValidationToken[16];
        Parity.CheckZen(expected, CreateOrderRules.Validate(order), CreateOrderRules.ValidateFirst(order),
            CreateOrderRules.IsValid(order), CreateOrderRules.ValidateTokens(order, tokens), tokens);
        Parity.Check(expected, Handwritten.Validate(order), Handwritten.IsValid(order),
            _fluent.Validate(order), _craft.Validate(order), _zero.Validate(order),
            CreateOrder.Validate(order), _annotations.Paths(order));
    }

    [Benchmark]
    public int Zen() => CreateOrderRules.Validate(_order).Count;

    [Benchmark]
    public int Tokens() => CreateOrderRules.ValidateTokens(_order, _tokens);

    [Benchmark(Baseline = true)]
    public int Manual() => Handwritten.Validate(_order)?.Count ?? 0;

    [Benchmark]
    public int FluentValidation() => _fluent.Validate(_order).Errors.Count;

    [Benchmark]
    public int ValiCraft() => _craft.Validate(_order)?.Errors.Count ?? 0;

    [Benchmark]
    public int ZeroAlloc() => _zero.Validate(_order).Failures.Length;

    [Benchmark]
    public int Immediate() => CreateOrder.Validate(_order).Errors.Count;

    [Benchmark]
    public int DataAnnotations() => _annotations.Count(_order);

    internal void Add(List<Measurement> list)
    {
        Setup();
        string suite = $"Flat/{Failures}";
        list.AddRange([
            new(suite, "ZenValidation", Zen, Failures, Failures == 3 ? 56 : 0),
            new(suite, "Handwritten", Manual, Failures),
            new(suite, "FluentValidation", FluentValidation, Failures),
            new(suite, "ValiCraft", ValiCraft, Failures),
            new(suite, "ZeroAlloc.Validation", ZeroAlloc, Failures),
            new(suite, "Immediate.Validations", Immediate, Failures),
            new(suite, "Microsoft.Extensions.Validation", DataAnnotations, Failures),
            new(suite, "ZenValidation.Tokens", Tokens, Failures, 0),
            new(suite + "/First", "ZenValidation", () => CreateOrderRules.ValidateFirst(_order).Count, Math.Min(1, Failures), 0),
            new(suite + "/Decision", "Handwritten", () => Handwritten.IsValid(_order) ? 1 : 0, Failures == 0 ? 1 : 0, 0),
            new(suite + "/Decision", "ZenValidation", () => CreateOrderRules.IsValid(_order) ? 1 : 0, Failures == 0 ? 1 : 0, 0)
        ]);
    }
}
