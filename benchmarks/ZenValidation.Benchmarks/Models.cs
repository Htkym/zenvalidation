using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Validation;
using ZenValidation.Internal;
using DA = System.ComponentModel.DataAnnotations;
using IV = Immediate.Validations.Shared;
using ZA = ZeroAlloc.Validation;

namespace ZenValidation.Benchmarks;

#pragma warning disable ASP0029

[ZA.Validate, IV.Validate, ValidatableType]
public sealed partial record CreateOrder : IV.IValidationTarget<CreateOrder>
{
    [ZA.Must(nameof(HasText)), ZA.MaxLength(32)]
    [HasText, IV.MaxLength(32)]
    [DA.Required, DA.MaxLength(32)]
    public string CustomerId { get; init; } = "ACME-123";

    [ZA.Must(nameof(IsEmail)), IsEmail, EmailCheck]
    public string Email { get; init; } = "user@acme.co";

    [ZA.GreaterThan(0), IV.GreaterThan(0), DA.Range(1, int.MaxValue)]
    public int Quantity { get; init; } = 4;

    [ZA.GreaterThan(0), IV.GreaterThan(0), DA.Range(1, int.MaxValue)]
    public int UnitPrice { get; init; } = 12;

    public bool HasText(string value) => !string.IsNullOrWhiteSpace(value);
    public bool IsEmail(string value) => ZenTextRules.IsValidEmail(value);
}

[ZA.Validate, IV.Validate, ValidatableType]
public sealed partial record CheckoutOrder : IV.IValidationTarget<CheckoutOrder>
{
    [ZA.Must(nameof(HasText)), ZA.MaxLength(32)]
    [HasText, IV.MaxLength(32)]
    [DA.Required, DA.MaxLength(32)]
    public string CustomerId { get; init; } = "ACME-123";

    [ZA.Must(nameof(IsEmail)), IsEmail, EmailCheck]
    public string Email { get; init; } = "user@acme.co";

    [ZA.GreaterThan(0), IV.GreaterThan(0), DA.Range(1, int.MaxValue)]
    public int Quantity { get; init; } = 4;

    [ZA.GreaterThan(0), IV.GreaterThan(0), DA.Range(1, int.MaxValue)]
    public int UnitPrice { get; init; } = 12;

    public int Subtotal { get; init; } = 48;

    [ZA.Must(nameof(WithinSubtotal)), IV.LessThanOrEqual(nameof(Subtotal)), WithinSubtotalCheck]
    public int Discount { get; init; } = 1;

    public Address Address { get; init; } = new();

    [ZA.NotEmpty, HasLines, DA.MinLength(1)]
    public required OrderLine[] Lines
    {
        get; init;
    }

    public bool HasText(string value) => !string.IsNullOrWhiteSpace(value);
    public bool IsEmail(string value) => ZenTextRules.IsValidEmail(value);
    public bool WithinSubtotal(int value) => value <= Subtotal;
}

[ZA.Validate, IV.Validate, ValidatableType]
public sealed partial record Address : IV.IValidationTarget<Address>
{
    [ZA.Must(nameof(HasText)), ZA.MaxLength(10)]
    [HasText, IV.MaxLength(10)]
    [DA.Required, DA.MaxLength(10)]
    public string PostalCode { get; init; } = "94016";

    public bool HasText(string value) => !string.IsNullOrWhiteSpace(value);
}

[ZA.Validate, IV.Validate, ValidatableType]
public sealed partial record OrderLine : IV.IValidationTarget<OrderLine>
{
    [ZA.GreaterThan(0), IV.GreaterThan(0), DA.Range(1, int.MaxValue)]
    public int Quantity { get; init; } = 2;

    [ZA.GreaterThan(0), IV.GreaterThan(0), DA.Range(1, int.MaxValue)]
    public int UnitPrice { get; init; } = 14;
}

internal sealed class HasTextAttribute : IV.ValidatorAttribute
{
    public static bool ValidateProperty(string value) => !string.IsNullOrWhiteSpace(value);
    public static string DefaultMessage => "{PropertyName} is required.";
}

internal sealed class IsEmailAttribute : IV.ValidatorAttribute
{
    public static bool ValidateProperty(string value) => ZenTextRules.IsValidEmail(value);
    public static string DefaultMessage => "{PropertyName} is invalid.";
}

internal sealed class EmailCheckAttribute : DA.ValidationAttribute
{
    public override bool IsValid(object? value) => value is string email && ZenTextRules.IsValidEmail(email);
}

internal sealed class WithinSubtotalCheckAttribute : DA.ValidationAttribute
{
    protected override DA.ValidationResult? IsValid(object? value, DA.ValidationContext context) =>
        (int)value! <= ((CheckoutOrder)context.ObjectInstance).Subtotal ? DA.ValidationResult.Success : new("Discount exceeds subtotal.");
}

internal sealed class HasLinesAttribute : IV.ValidatorAttribute
{
    public static bool ValidateProperty(OrderLine[] value) => value.Length != 0;
    public static string DefaultMessage => "At least one line is required.";
}

internal sealed class Annotations<T> where T : class
{
#if NET11_0_OR_GREATER
    private readonly IValidatableTypeInfo _info;
#else
    private readonly IValidatableInfo _info;
#endif
    private readonly ValidationOptions _options;

    public Annotations()
    {
        using var services = new ServiceCollection().AddValidation().BuildServiceProvider();
        _options = services.GetRequiredService<IOptions<ValidationOptions>>().Value;
        _info = _options.TryGetValidatableTypeInfo(typeof(T), out var info)
            ? info : throw new InvalidOperationException($"Missing metadata for {typeof(T)}.");
    }

    public int Count(T model)
    {
        var errors = Validate(model).ValidationErrors;
        if (errors is null)
            return 0;

        int count = 0;
        foreach (var item in errors)
#if NET11_0_OR_GREATER
            count += item.Value.Count;
#else
            count += item.Value.Length;
#endif
        return count;
    }

    public IEnumerable<string> Paths(T model)
    {
        if (Validate(model).ValidationErrors is { } errors)
            foreach (var pair in errors)
                foreach (var error in pair.Value)
                    yield return pair.Key;
    }

    private ValidateContext Validate(T model)
    {
#if NET11_0_OR_GREATER
        var context = new ValidateContext { ValidationOptions = _options };
        _info.Validate(model, context);
#else
        var context = new ValidateContext
        {
            ValidationContext = new DA.ValidationContext(model),
            ValidationOptions = _options
        };
        var task = _info.ValidateAsync(model, context, default);
        if (!task.IsCompleted)
            throw new InvalidOperationException("Expected synchronous DataAnnotations validation.");

        task.GetAwaiter().GetResult();
#endif
        return context;
    }
}
