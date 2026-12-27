using System.Collections.Immutable;
using System.Text.RegularExpressions;
using Microsoft.Extensions.DependencyInjection;
using ZenValidation.Reactive;

namespace ZenValidation.Generator.Tests;

[Flags]
public enum Access
{
    Read = 1, Write = 2
}
public enum Colour
{
    Red = 1, Blue = 2, Azure = Blue
}
public record Booking(string? Code, int Start, int End, bool Active, Access Access = Access.Read, Colour Colour = Colour.Red);
[ZenValidator]
public sealed partial class BookingValidator : Validator<Booking>
{
    [GeneratedRegex("^[A-Z]+$")]
    private static partial Regex Upper();
    protected override void DefineRules(RuleBuilder<Booking> rules)
    {
        rules.For(x => x.Code).NotEmpty().Length(2, 5).Matches(Upper);
        rules.For(x => x.End).GreaterThan(x => x.Start).When(x => x.Active);
        rules.For(x => x.Access).IsInEnum();
        rules.For(x => x.Colour).IsInEnum();
        rules.RuleSet("submit", r => r.For(x => x.Code).Matches("X").WithSeverity(ValidationSeverity.Warning));
    }
}

public record Envelope(Booking? Booking, ImmutableArray<int> Scores, IReadOnlyList<string> Tags);
[ZenValidator]
public sealed partial class EnvelopeValidator : Validator<Envelope>
{
    protected override void DefineRules(RuleBuilder<Envelope> rules)
    {
        rules.For(x => x.Booking).NotNull().SetValidator<BookingValidator>();
        rules.For(x => x.Scores).NotEmpty().ForEachValue<int>(score => score.InclusiveBetween(1, 5));
        rules.For(x => x.Tags).ForEachValue<string>(tag => tag.NotEmpty());
    }
}

public record Ticket(int Owner, int Limit);
[ZenValidator]
public sealed partial class TopicValidator : KeyedValidator<int, Ticket>
{
    protected override void DefineRules(KeyedRuleBuilder<int, Ticket> rules)
    {
        rules.MustMatch((k, t) => k == t.Owner).WithErrorCode("ROUTE");
        rules.ForMessage(m => m.Owner).GreaterThan(0);
    }
}

public sealed class Lookup
{
    public int Calls;
    public async ValueTask<bool> Check(int id)
    {
        await Task.Yield();
        Calls++;
        return id == 3;
    }
}

[ZenValidator]
public sealed partial class TicketValidator(Lookup lookup) : Validator<Ticket>
{
    protected override void DefineRules(RuleBuilder<Ticket> rules)
    {
        rules.For(x => x.Owner).Cascade(CascadeMode.Stop).GreaterThan(0)
            .MustAsync((m, v, ct) => lookup.Check(v)).WithErrorCode("UNKNOWN");
        rules.For(x => x.Limit).GreaterThan(0).WithMessage((in Ticket m, int value) => $"Limit {value}");
    }
}

public record Packet(Ticket Ticket);
[ZenValidator]
public sealed partial class PacketValidator(TicketValidator validator) : Validator<Packet>
{
    protected override void DefineRules(RuleBuilder<Packet> rules) => rules.For(x => x.Ticket).SetValidator<TicketValidator>();
    public TicketValidator Child => validator;
}

public class ConsumerTests
{
    [Fact]
    public void CorrelatedMasksClearOnlyAffectedFields()
    {
        var model = new Booking("a", 5, 3, true, (Access)3);
        IValidator<Booking> validator = BookingValidator.Instance;
        Assert.True(validator.TryGetPropertyToken("Start", out var start));
        Assert.True(validator.TryGetPropertyName(start.Id, out var name));
        Assert.Equal("Start", name);
        using var session = new ValidationSession<Booking>(validator);
        Assert.Equal(3, session.ValidateAll(model).Count);
        var affected = validator.GetAffectedMask(BookingValidator.Members.Active.Mask);
        Assert.True(affected.Intersects(BookingValidator.Members.End.Mask));
        Assert.Equal(1, validator.ValidateMask(model, affected).Count);
        Assert.Equal(1, validator.Validate(model, "submit").Count);
        Assert.Empty(validator.Validate(model, "submit").ToDictionary());
        Assert.Equal(4, validator.Validate(model, "*").Count);
        Assert.True(validator.IsValid(model with
        {
            Active = false,
            Code = "OK"
        }));
        Assert.Equal(2, validator.Validate(model with
        {
            Active = false,
            Code = null,
            Colour = (Colour)42
        }).Count);
    }

    [Fact]
    public void NestedAndCollectionFailuresKeepParentIdAndOrder()
    {
        var request = new Envelope(new("A", 3, 2, true, (Access)8), [2, 7], ["", "ok"]);
        var result = EnvelopeValidator.Validate(request);
        Assert.Equal(5, result.Count);
        Assert.Equal("Booking.Code", result[0].PropertyPath);
        Assert.Equal("Booking.End", result[1].PropertyPath);
        Assert.Equal(EnvelopeValidator.Members.Booking.Id, result[2].PropertyId);
        Assert.Equal("Scores[1]", result[3].PropertyPath);
        Assert.Equal("Tags[0]", result[4].PropertyPath);
        Assert.Equal("NotNull", EnvelopeValidator.ValidateFirst(request with
        {
            Booking = null
        })[0].ErrorCode);
        Assert.True(TopicValidator.IsValid(1, new(1, 0)));
        Assert.Equal("ROUTE", TopicValidator.Validate(2, new(1, 0))[0].ErrorCode);
    }

    [Fact]
    public async Task RegistrationResolvesScopedDependenciesAndAwaitsChild()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var provider = new ServiceCollection().AddScoped<Lookup>().AddZenValidation().BuildServiceProvider(true);
        await using var scope = provider.CreateAsyncScope();
        var services = scope.ServiceProvider;
        Assert.Same(BookingValidator.Instance, services.GetRequiredService<IValidator<Booking>>());
        Assert.Same(BookingValidator.Schema, services.GetRequiredService<ValidationSchema<Booking>>());
        Assert.True(services.GetRequiredService<ValidationSchema<Ticket>>().HasAsyncRules);
        var packets = services.GetRequiredService<IAsyncValidator<Packet>>();
        var lookup = services.GetRequiredService<Lookup>();
        Assert.Null(services.GetService<IValidator<Packet>>());
        Assert.Equal("Ticket.Limit", (await packets.ValidateFirstAsync(new(new(2, -1)), ct))[0].PropertyPath);
        Assert.Equal("GreaterThan", (await packets.ValidateAsync(new(new(0, 1)), ct))[0].ErrorCode);
        Assert.Equal(0, lookup.Calls);
        var result = await packets.ValidateAsync(new(new(2, -1)), ct);
        Assert.Equal(2, result.Count);
        Assert.Equal("Limit -1", result[0].Message);
        Assert.Equal("UNKNOWN", result[1].ErrorCode);
        Assert.Equal(1, lookup.Calls);
    }
}
