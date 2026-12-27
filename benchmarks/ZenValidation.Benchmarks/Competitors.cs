using FluentValidation;
using ValiCraft;
using ValiCraft.Attributes;
using ZenValidation.Internal;

namespace ZenValidation.Benchmarks;

public sealed class FluentOrder : AbstractValidator<CreateOrder>
{
    public FluentOrder()
    {
        RuleFor(x => x.CustomerId).NotEmpty().MaximumLength(32);
        RuleFor(x => x.Email).Must(value => ZenTextRules.IsValidEmail(value));
        RuleFor(x => x.Quantity).GreaterThan(0);
        RuleFor(x => x.UnitPrice).GreaterThan(0);
    }
}

public sealed class FluentCheckout : AbstractValidator<CheckoutOrder>
{
    public FluentCheckout()
    {
        RuleFor(x => x.CustomerId).NotEmpty().MaximumLength(32);
        RuleFor(x => x.Email).Must(value => ZenTextRules.IsValidEmail(value));
        RuleFor(x => x.Quantity).GreaterThan(0);
        RuleFor(x => x.UnitPrice).GreaterThan(0);
        RuleFor(x => x.Discount).LessThanOrEqualTo(x => x.Subtotal);
        RuleFor(x => x.Address.PostalCode).NotEmpty().MaximumLength(10);
        RuleFor(x => x.Lines).NotEmpty();
        RuleForEach(x => x.Lines).ChildRules(line =>
        {
            line.RuleFor(x => x.Quantity).GreaterThan(0);
            line.RuleFor(x => x.UnitPrice).GreaterThan(0);
        });
    }
}

[GenerateValidator]
public partial class CraftOrder : global::ValiCraft.Validator<CreateOrder>
{
    protected override void DefineRules(IValidationRuleBuilder<CreateOrder> builder)
    {
        builder.Ensure(x => x.CustomerId).IsNotNullOrWhiteSpace().HasMaxLength(32);
        builder.Ensure(x => x.Email).Is(value => ZenTextRules.IsValidEmail(value));
        builder.Ensure(x => x.Quantity).IsGreaterThan(0);
        builder.Ensure(x => x.UnitPrice).IsGreaterThan(0);
    }
}

[GenerateValidator]
public partial class CraftCheckout : global::ValiCraft.Validator<CheckoutOrder>
{
    protected override void DefineRules(IValidationRuleBuilder<CheckoutOrder> builder)
    {
        builder.Ensure(x => x.CustomerId).IsNotNullOrWhiteSpace().HasMaxLength(32);
        builder.Ensure(x => x.Email).Is(value => ZenTextRules.IsValidEmail(value));
        builder.Ensure(x => x.Quantity).IsGreaterThan(0);
        builder.Ensure(x => x.UnitPrice).IsGreaterThan(0);
        builder.Ensure(x => x.Discount).Is(_ => false).If(x => x.Discount > x.Subtotal);
        builder.Ensure(x => x.Address.PostalCode).IsNotNullOrWhiteSpace().HasMaxLength(10);
        builder.Ensure(x => x.Lines).Is(lines => lines.Length > 0);
        builder.EnsureEach(x => x.Lines, lines =>
        {
            lines.Ensure(x => x.Quantity).IsGreaterThan(0);
            lines.Ensure(x => x.UnitPrice).IsGreaterThan(0);
        });
    }
}
