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
