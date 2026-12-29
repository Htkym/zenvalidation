using System.Globalization;
using System.Runtime.CompilerServices;
using CsCheck;
using ZenValidation.Internal;

namespace ZenValidation.Tests;

public class CoreTests
{
    [Fact]
    public void InlineLayoutAndOverflowPreserveIndexedErrorsAndCustomMessages()
    {
        Assert.Equal(16, Unsafe.SizeOf<ValidationToken>());
        Assert.False(RuntimeHelpers.IsReferenceOrContainsReferences<ValidationToken>());
        Assert.Equal(24, Unsafe.SizeOf<ValidationResult>());
        int id = ValidationDescriptorRegistry.RegisterBlock([
            new(7, "Item", "Items[{0}]", "Invalid", "Bad item", 1),
            new(7, "Key", "A[{0}].B[{1}].C[{2}].Key", "Key", "Missing", 3, ValidationSeverity.Warning)]);
        var buffer = new ValidationBuffer(stackalloc ValidationToken[16]);
        for (int i = 0; i < 100; i++)
            buffer.Add(id, i);
        buffer.AddDynamic(id + 1, "Bad key", 2, 3, [2, 3, 4]);
        var result = buffer.ToResult();
        Assert.Equal(101, result.Count);
        Assert.Equal("Items[99]", result[99].PropertyPath);
        Assert.Equal("A[2].B[3].C[4].Key", result[100].PropertyPath);
        Assert.Equal("Bad key", result[100].Message);
        Assert.Equal(100, result.ToDictionary().Count);
        Assert.Equal(101, result.ToDictionary(true).Count);
        Assert.Throws<ArgumentOutOfRangeException>(() => result[101]);
        Assert.Equal(101, Assert.Throws<ValidationException>(result.ThrowIfInvalid).Result.Count);
    }

    [Fact]
    public void FilteringFindsTheFirstErrorAfterAdvisories()
    {
        int id = ValidationDescriptorRegistry.RegisterBlock([
            new(1, "Amount", "Amount", "Low", "Low amount", severity: ValidationSeverity.Warning),
            new(1, "Amount", "Amount", "Negative", "Negative amount")]);
        var buffer = new ValidationBuffer(stackalloc ValidationToken[3]);
        buffer.Add(id);
        buffer.AddDynamic(id + 1, "Refund required");
        buffer.Add(id + 1);
        Assert.Equal(["Refund required", "Negative amount"], buffer.ToResult().ToDictionary()["Amount"]);
    }

    [Fact]
    public void TwoIndexPathsPreserveCompositeFormatting()
    {
        const string template = "{{Rows}}[{1:D3}].Cells[{0,4}].Value{1}";
        int id = ValidationDescriptorRegistry.RegisterBlock([
            new(1, "Value", template, "Invalid", "Invalid", 2),
            new(2, "Bad", "{2}", "Invalid", "Invalid", 2)]);
        var error = ValidationResult.FromToken(new(id + 1, 1, 2))[0];
        Assert.Throws<FormatException>(() => error.PropertyPath);
        var previous = CultureInfo.CurrentCulture;
        var culture = (CultureInfo)CultureInfo.InvariantCulture.Clone();
        culture.NumberFormat.NegativeSign = "~";
        try
        {
            CultureInfo.CurrentCulture = culture;
            Gen.Select(Gen.Int, Gen.Int).Sample((first, second) =>
            {
                var result = ValidationResult.FromToken(new(id, first, second));
                return result[0].PropertyPath == string.Format(template, first, second);
            }, iter: 10_000);
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    [Fact]
    public void BlankTextMatchesUnicodeWhiteSpace()
    {
        Assert.True(ZenTextRules.IsBlank(null));
        const string alphabet = " \t\r\n\v\f\u0085\u00a0\u1680\u2003\u2028\u2029\u202f\u205f\u3000";
        var padding = Gen.String[Gen.Int[0, alphabet.Length - 1].Select(i => alphabet[i]), 0, 16];
        Gen.Select(padding, Gen.Char, Gen.Bool).Sample((spaces, ch, prepend) =>
        {
            var text = prepend ? ch + spaces : spaces + ch;
            return ZenTextRules.IsBlank(spaces) && ZenTextRules.IsBlank(text) == string.IsNullOrWhiteSpace(text);
        }, iter: 10_000);
    }

    [Fact]
    public void EmailSeparatorsMatchTheScalarContract()
    {
        const string alphabet = "abc.ABC1-+@é例\u0140\u012e\u0120 \t";
        var segment = Gen.String[Gen.Int[0, alphabet.Length - 1].Select(i => alphabet[i]), 0, 9];
        Gen.Select(segment, segment, segment, Gen.Bool, Gen.Char).Sample((left, middle, right, add, extra) =>
        {
            var input = left + (add ? "@" : "") + middle + "." + right + extra;
            var parts = input.Split('@');
            var valid = input.Length is >= 5 and <= 320 && parts.Length == 2 &&
                parts[0].Length is > 0 and <= 64 && parts[1].Length >= 3 &&
                parts[1].Contains('.') && parts.All(p => p[0] != '.' && p[^1] != '.') &&
                !input.Any(ch => " \t\r\n\0<>()[]\\,;:\"".Contains(ch));
            return ZenTextRules.IsValidEmail(input) == valid;
        }, iter: 10000);
    }

    [Fact]
    public void DecimalPrecisionMatchesInvariantText()
    {
        Gen.Select(Gen.Decimal, Gen.Int[1, 29], Gen.Int[0, 28], Gen.Bool)
            .Sample((value, precision, rawScale, trim) =>
            {
                var scale = Math.Min(rawScale, precision);
                var parts = Math.Abs(value).ToString(CultureInfo.InvariantCulture).Split('.');
                var fraction = parts.Length > 1 ? parts[1] : "";
                if (trim)
                    fraction = fraction.TrimEnd('0');
                var fits = parts[0].TrimStart('0').Length <= precision - scale && fraction.Length <= scale;
                return fits != ZenDecimalRules.ExceedsPrecisionScale(value, precision, scale, trim);
            }, iter: 10_000);
    }
}
