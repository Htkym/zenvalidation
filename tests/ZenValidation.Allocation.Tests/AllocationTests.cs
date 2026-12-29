using ZenValidation.Internal;

namespace ZenValidation.Allocation.Tests;

public sealed record Line(int Quantity, decimal UnitPrice);
public sealed record Cart(string Customer, decimal Subtotal, decimal Discount, Line?[] Lines);

[ZenValidator]
public sealed partial class CartValidator : Validator<Cart>
{
    protected override void DefineRules(RuleBuilder<Cart> rules)
    {
        rules.For(x => x.Customer).NotEmpty().MaxLength(32);
        rules.For(x => x.Discount).LessThanOrEqualTo(x => x.Subtotal).WithErrorCode("DISCOUNT");
        rules.For(x => x.Lines).NotEmpty().ForEach<Line>(line =>
        {
            line.For(x => x.Quantity).GreaterThan(0);
            line.For(x => x.UnitPrice).GreaterThan(0m);
        });
    }
}

[ZenValidator]
public sealed partial class ContactValidator(Func<string, ValueTask<bool>> unique) : Validator<Contact>
{
    protected override void DefineRules(RuleBuilder<Contact> rules)
        => rules.For(x => x.Email).Cascade(CascadeMode.Stop).NotEmpty().Email()
            .MustAsync((model, value, ct) => unique(value)).WithErrorCode("UNIQUE");
}

public sealed record Contact(string Email);

public class AllocationTests
{
    [Fact]
    public void FilteredWarningsAndInformationDoNotAllocate()
    {
        int id = ValidationDescriptorRegistry.RegisterBlock([
            new(1, "Amount", "Amount", "Low", "Low amount", severity: ValidationSeverity.Warning),
            new(1, "Amount", "Amount", "Limit", "Limit", severity: ValidationSeverity.Info)]);
        var result = ValidationResult.FromTokens(new(id), [new(id + 1)]);
        Check(() => result.ToDictionary().Count, 0, 0);
        Assert.Same(ValidationResult.Valid.ToDictionary(), result.ToDictionary());
        Assert.Equal(["Low amount", "Limit"], result.ToDictionary(includeWarnings: true)["Amount"]);
    }

    [Fact]
    public void TwoIndicesAllocateOnlyThePathString()
    {
        int id = ValidationDescriptorRegistry.RegisterBlock([
            new(1, "Quantity", "Rows[{0}].Lines[{1}].Quantity", "Required", "Missing", 2)]);
        var error = ValidationResult.FromToken(new(id, 123, 45))[0];
        const string expected = "Rows[123].Lines[45].Quantity";
        Assert.Equal(expected, error.PropertyPath);
        Check(() => error.PropertyPath.Length, expected.Length, 80);
    }

    [Fact]
    public void GeneratedResultAndCallerBuffersHaveExactCosts()
    {
        var good = new Cart("OK", 10, 0, [new(1, 10), new(1, 10), new(1, 10)]);
        var one = good with
        {
            Lines = [new(1, 10), new(1, 10), new(1, 0)]
        };
        var three = one with
        {
            Discount = 11,
            Customer = ""
        };
        var four = three with
        {
            Lines = [new(1, 10), new(1, 10), new(0, 0)]
        };
        Assert.Equal("Lines[2].UnitPrice", CartValidator.Validate(one)[0].PropertyPath);
        Assert.Equal("DISCOUNT", CartValidator.Validate(four)[1].ErrorCode);
        Check(() => CartValidator.Validate(good).Count, 0, 0);
        Check(() => CartValidator.Validate(one).Count, 1, 0);
        Check(() => CartValidator.Validate(three).Count, 3, 56);
        Check(() => CartValidator.Validate(four).Count, 4, 72);
        Check(() => CartValidator.ValidateFirst(four).Count, 1, 0);
        Check(() => CartValidator.ValidateTokens(four, stackalloc ValidationToken[4]), 4, 0);
        Check(() => CartValidator.ValidateTokens(four, stackalloc ValidationToken[1]), 4, 0);
        var many = good with
        {
            Lines = Enumerable.Repeat(new Line(0, 0), 32).ToArray()
        };
        Assert.Equal("Lines[31].UnitPrice", CartValidator.Validate(many)[63].PropertyPath);
        Check(() => CartValidator.ValidateTokens(many, stackalloc ValidationToken[64]), 64, 0);
    }

    [Fact]
    public void ArrayDecisionSkipsNullsAndRejectsAnErrorAtAnyPosition()
    {
        for (int length = 1; length <= 9; length++)
        {
            var cart = new Cart("OK", 10, 0, new Line[length]);
            Assert.True(CartValidator.IsValid(cart));
            for (int i = 0; i < length; i++)
            {
                cart.Lines[i] = new Line(1, 0);
                Assert.False(CartValidator.IsValid(cart));
                cart.Lines[i] = new Line(1, 1);
            }
            Assert.True(CartValidator.IsValid(cart));
        }
    }

    [Fact]
    public void CompletedAsyncChecksAndEarlyFailuresDoNotAllocate()
    {
        int calls = 0;
        var validator = new ContactValidator(email => { calls++; return new(email[0] == 'a'); });
        Contact bad = new(""), free = new("a@b.cd"), used = new("b@b.cd");
        var ct = TestContext.Current.CancellationToken;
        Check(() => validator.ValidateAsync(bad, ct).Result.Count, 1, 0);
        Assert.Equal(0, calls);
        Check(() => validator.ValidateAsync(free, ct).Result.Count, 0, 0);
        Check(() => validator.ValidateAsync(used, ct).Result.Count, 1, 0);
        Assert.Equal(40000, calls);
    }

    private static void Check(Func<int> run, int expected, int bytes)
    {
        const int iterations = 10000;
        int warmup = 0;
        for (int i = 0; i < iterations; i++)
            warmup += run();
        Assert.Equal(expected * iterations, warmup);
        var before = GC.GetAllocatedBytesForCurrentThread();
        int count = 0;
        for (int i = 0; i < iterations; i++)
            count += run();
        var actual = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.Equal(expected * iterations, count);
        Assert.Equal(bytes * iterations, actual);
    }
}
