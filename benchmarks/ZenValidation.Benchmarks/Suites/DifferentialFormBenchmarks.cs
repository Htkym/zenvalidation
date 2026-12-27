using BenchmarkDotNet.Attributes;
using ZenValidation.Reactive;

namespace ZenValidation.Benchmarks;

public sealed class BookingForm
{
    public DateOnly StartDate { get; set; } = new(2027, 1, 1);
    public DateOnly EndDate { get; set; } = new(2027, 1, 3);
    public string FirstName { get; set; } = "Ada";
    public string LastName { get; set; } = "Lovelace";
    public string Street { get; set; } = "10 King Street";
    public string City { get; set; } = "London";
    public string Region { get; set; } = "Greater London";
    public string PostalCode { get; set; } = "SW1A 1AA";
    public string Country { get; set; } = "UK";
    public string Document { get; set; } = "A10001";
    public string Nationality { get; set; } = "British";
    public string Email { get; set; } = "ada@example.org";
    public string Phone { get; set; } = "+442070001234";
    public string ContactName { get; set; } = "Anne";
    public string ContactPhone { get; set; } = "+442070001235";
    public string HotelCode { get; set; } = "LHR";
    public string RoomCode { get; set; } = "TW";
    public string BoardCode { get; set; } = "BB";
    public string Currency { get; set; } = "GBP";
    public string Reference { get; set; } = "BK357";
}

[ZenValidator]
public sealed partial class BookingRules : Validator<BookingForm>
{
    protected override void DefineRules(RuleBuilder<BookingForm> rules)
    {
        rules.For(x => x.StartDate).Must(date => date != default);
        rules.For(x => x.EndDate).GreaterThan(x => x.StartDate);
        rules.For(x => x.FirstName).NotEmpty();
        rules.For(x => x.LastName).NotEmpty();
        rules.For(x => x.Street).NotEmpty();
        rules.For(x => x.City).NotEmpty();
        rules.For(x => x.Region).NotEmpty();
        rules.For(x => x.PostalCode).NotEmpty();
        rules.For(x => x.Country).NotEmpty();
        rules.For(x => x.Document).NotEmpty();
        rules.For(x => x.Nationality).NotEmpty();
        rules.For(x => x.Email).Email();
        rules.For(x => x.Phone).NotEmpty();
        rules.For(x => x.ContactName).NotEmpty();
        rules.For(x => x.ContactPhone).NotEmpty();
        rules.For(x => x.HotelCode).NotEmpty();
        rules.For(x => x.RoomCode).NotEmpty();
        rules.For(x => x.BoardCode).NotEmpty();
        rules.For(x => x.Currency).NotEmpty();
        rules.For(x => x.Reference).NotEmpty();
    }
}

[MemoryDiagnoser]
public class DifferentialFormBenchmarks : IDisposable
{
    private readonly BookingForm _form = new();
    private readonly ValidationSession<BookingForm> _session = new(BookingRules.Instance);
    private PropertyToken<BookingForm> _start;
    private PropertyMask _affected;

    [GlobalSetup]
    public void Setup()
    {
        IValidator<BookingForm> validator = BookingRules.Instance;
        if (!validator.TryGetPropertyToken(nameof(BookingForm.StartDate), out _start) ||
            !validator.TryGetPropertyToken(nameof(BookingForm.EndDate), out var end) ||
            !validator.TryGetPropertyToken(nameof(BookingForm.Country), out var country))
            throw new InvalidOperationException("Missing booking field token.");

        _affected = _start.Mask | end.Mask;
        if (validator.GetAffectedMask(_start.Mask) != _affected)
            throw new InvalidOperationException("Changing the start date must only revalidate the date range.");

        var date = _form.StartDate;
        var previousCountry = _form.Country;
        _form.StartDate = _form.EndDate;
        _form.Country = "";
        var result = validator.ValidateMask(_form, _affected);
        if (result.Count != 1 || result[0].PropertyId != end.Id || _session.ValidateAll(_form).Count != 2)
            throw new InvalidOperationException("The form must reject the date range and country.");

        _form.StartDate = date;
        if (_session.ValidateFieldChanged(_form, _start) != _affected ||
            _session.GetErrors(end.Id).Count != 0 || _session.GetErrors(country.Id).Count != 1)
            throw new InvalidOperationException("Revalidating the dates must preserve the country error.");

        _form.Country = previousCountry;
        _session.ValidateAll(_form).ThrowIfInvalid();
    }

    [Benchmark(Baseline = true)]
    public int Full() => BookingRules.Validate(_form).Count;

    [Benchmark]
    public int Changed() => BookingRules.ValidateMask(_form, BookingRules.GetAffectedMask(_start.Mask)).Count;

    [Benchmark]
    public int FullSession() => _session.ValidateAll(_form).Count;

    [Benchmark]
    public int ChangedSession() => _session.ValidateFieldChanged(_form, _start) == _affected ? 0 : -1;

    [GlobalCleanup]
    public void Dispose() => _session.Dispose();

    internal void Add(List<Measurement> list)
    {
        Setup();
        list.AddRange([
            new("Form", "Full", Full, 0, 0),
            new("Form", "Changed", Changed, 0, 0),
            new("FormSession", "Full", FullSession, 0, 0),
            new("FormSession", "Changed", ChangedSession, 0, 0)
        ]);
    }
}
