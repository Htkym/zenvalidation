using ZenValidation.Internal;

namespace ZenValidation.Benchmarks;

internal static class Handwritten
{
    internal readonly record struct Failure(string Path, string Message);

    public static bool IsValid(CreateOrder model) =>
        !string.IsNullOrWhiteSpace(model.CustomerId) &&
        model.CustomerId.Length <= 32 &&
        ZenTextRules.IsValidEmail(model.Email) &&
        model.Quantity > 0 && model.UnitPrice > 0;

    public static bool IsValid(CheckoutOrder model)
    {
        if (string.IsNullOrWhiteSpace(model.CustomerId) || model.CustomerId.Length > 32 ||
            !ZenTextRules.IsValidEmail(model.Email) || model.Quantity <= 0 || model.UnitPrice <= 0 ||
            model.Discount > model.Subtotal ||
            string.IsNullOrWhiteSpace(model.Address.PostalCode) || model.Address.PostalCode.Length > 10 ||
            model.Lines.Length == 0)
            return false;

        foreach (var line in model.Lines)
            if (line.Quantity <= 0 || line.UnitPrice <= 0)
                return false;

        return true;
    }

    public static List<Failure>? Validate(CreateOrder model) =>
        CheckOrder(model.CustomerId, model.Email, model.Quantity, model.UnitPrice);

    public static List<Failure>? Validate(CheckoutOrder model)
    {
        var errors = CheckOrder(model.CustomerId, model.Email, model.Quantity, model.UnitPrice);
        if (model.Discount > model.Subtotal)
            (errors ??= []).Add(new("Discount", "Discount exceeds subtotal."));
        if (string.IsNullOrWhiteSpace(model.Address.PostalCode))
            (errors ??= []).Add(new("Address.PostalCode", "Postal code is required."));
        if (model.Address.PostalCode.Length > 10)
            (errors ??= []).Add(new("Address.PostalCode", "Postal code exceeds ten characters."));
        if (model.Lines.Length == 0)
            (errors ??= []).Add(new("Lines", "At least one line is required."));

        for (int i = 0; i < model.Lines.Length; i++)
        {
            var line = model.Lines[i];
            if (line.Quantity <= 0)
                (errors ??= []).Add(new($"Lines[{i}].Quantity", "Quantity must be positive."));
            if (line.UnitPrice <= 0)
                (errors ??= []).Add(new($"Lines[{i}].UnitPrice", "Unit price must be positive."));
        }
        return errors;
    }

    private static List<Failure>? CheckOrder(string id, string email, int quantity, int unitPrice)
    {
        List<Failure>? errors = null;
        if (string.IsNullOrWhiteSpace(id))
            (errors ??= []).Add(new("CustomerId", "Customer ID is required."));
        if (id.Length > 32)
            (errors ??= []).Add(new("CustomerId", "Customer ID exceeds 32 characters."));
        if (!ZenTextRules.IsValidEmail(email))
            (errors ??= []).Add(new("Email", "Email is invalid."));
        if (quantity <= 0)
            (errors ??= []).Add(new("Quantity", "Quantity must be positive."));
        if (unitPrice <= 0)
            (errors ??= []).Add(new("UnitPrice", "Unit price must be positive."));
        return errors;
    }
}
