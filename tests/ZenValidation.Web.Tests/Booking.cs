using System.Diagnostics.CodeAnalysis;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace ZenValidation.Web.Tests;

public sealed class Booking
{
    [JsonPropertyName("contact")]
    public string? Email
    {
        get; set;
    }

    public double StartDate { get; set; } = 1;
    public double EndDate { get; set; } = 3;
    public List<string>? Guests { get; set; } = ["guest"];
}

[ZenValidator]
internal sealed partial class BookingRules : Validator<Booking>
{
    [GeneratedRegex("@", RegexOptions.None, 1000)]
    private static partial Regex Contact();

    protected override void DefineRules(RuleBuilder<Booking> rules)
    {
        rules.For(x => x.Email).NotEmpty().WithMessage("Enter an email address.").Length(3, 120).Email().Matches(Contact);
        rules.For(x => x.Email).NotEqual("warn@example.com").WithSeverity(ValidationSeverity.Warning).WithMessage("Check the address.");
        rules.For(x => x.StartDate).GreaterThan(0.5).LessThanOrEqualTo(15);
        rules.For(x => x.EndDate).GreaterThanOrEqualTo(2).LessThan(20).GreaterThan(x => x.StartDate);
        rules.For(x => x.Guests).NotEmpty().MaximumLength(4)
            .MaxLength(1).When(x => x.Guests != null && x.Guests.Contains("solo"), ApplyConditionTo.CurrentValidator);
    }
}

internal sealed class ObservingValidator : IAsyncValidator<Booking>
{
    public static ValidationResult InvalidEmail => BookingRules.Instance.ValidateFirst(new Booking());
    public static ValidationResult InvalidDates => BookingRules.Instance.ValidateFirst(new Booking { Email = "a@b.com", StartDate = 4 });
    public List<(PropertyMask Mask, string? RuleSet)> Calls { get; } = [];

    public Func<PropertyMask, CancellationToken, ValueTask<ValidationResult>>? CheckAsync
    {
        get; init;
    }

    public bool Full
    {
        get; init;
    }
    public PropertyMask GetAffectedMask(PropertyMask changedMask) => Full ? PropertyMask.All : BookingRules.GetAffectedMask(changedMask);

    public ValueTask<ValidationResult> ValidateAsync(Booking instance, CancellationToken cancellationToken = default, string? ruleSet = null)
        => ValidateMaskAsync(instance, PropertyMask.All, cancellationToken, ruleSet);

    public ValueTask<ValidationResult> ValidateMaskAsync(Booking instance, PropertyMask targetMask,
        CancellationToken cancellationToken = default, string? ruleSet = null)
    {
        Calls.Add((targetMask, ruleSet));
        return CheckAsync?.Invoke(targetMask, cancellationToken) ?? new(BookingRules.Instance.ValidateMask(instance, targetMask, ruleSet));
    }

    public bool TryGetPropertyToken(ReadOnlySpan<char> propertyName, out PropertyToken<Booking> token)
        => BookingRules.TryGetPropertyToken(propertyName, out token);

    public bool TryGetPropertyName(ushort propertyId, [NotNullWhen(true)] out string? propertyName)
        => BookingRules.TryGetPropertyName(propertyId, out propertyName);

    public ValueTask<ValidationResult> ValidateFirstAsync(Booking instance, CancellationToken cancellationToken = default, string? ruleSet = null)
        => throw new NotSupportedException();
}
