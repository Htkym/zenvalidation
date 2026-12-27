namespace ZenValidation.Benchmarks;

[ZenValidator]
public sealed partial class CreateOrderRules : Validator<CreateOrder>
{
    protected override void DefineRules(RuleBuilder<CreateOrder> rules)
    {
        rules.For(x => x.CustomerId).NotEmpty().MaxLength(32);
        rules.For(x => x.Email).Email();
        rules.For(x => x.Quantity).GreaterThan(0);
        rules.For(x => x.UnitPrice).GreaterThan(0);
    }
}

[ZenValidator]
public sealed partial class CheckoutOrderRules : Validator<CheckoutOrder>
{
    protected override void DefineRules(RuleBuilder<CheckoutOrder> rules)
    {
        rules.For(x => x.CustomerId).NotEmpty().MaxLength(32);
        rules.For(x => x.Email).Email();
        rules.For(x => x.Quantity).GreaterThan(0);
        rules.For(x => x.UnitPrice).GreaterThan(0);
        rules.For(x => x.Discount).LessThanOrEqualTo(x => x.Subtotal);
        rules.For(x => x.Address.PostalCode).NotEmpty().MaxLength(10);
        rules.For(x => x.Lines).NotEmpty().ForEach<OrderLine>(line =>
        {
            line.For(x => x.Quantity).GreaterThan(0);
            line.For(x => x.UnitPrice).GreaterThan(0);
        });
    }
}
