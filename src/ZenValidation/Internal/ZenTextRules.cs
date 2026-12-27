using System.Buffers;
using System.Numerics;
using System.Runtime.CompilerServices;

namespace ZenValidation.Internal;

public static class ZenTextRules
{
    private static readonly SearchValues<char> ForbiddenEmailChars =
        SearchValues.Create(" \t\r\n\0<>()[]\\,;:\"");

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool IsValidEmail(ReadOnlySpan<char> value)
    {
        if (value.Length is < 5 or > 320)
            return false;
        if (value.ContainsAny(ForbiddenEmailChars))
            return false;

        int at = value.IndexOf('@');
        if (at <= 0 || at != value.LastIndexOf('@'))
            return false;

        var local = value[..at];
        var domain = value[(at + 1)..];
        if (local.Length > 64 || domain.Length < 3)
            return false;
        if (local[0] == '.' || local[^1] == '.' || domain[0] == '.' || domain[^1] == '.')
            return false;

        int dot = domain.LastIndexOf('.');
        return dot > 0 && dot < domain.Length - 1;
    }
}

public static class ZenDecimalRules
{
    private static readonly UInt128[] PowersOf10 = CreatePowersOf10();

    private static UInt128[] CreatePowersOf10()
    {
        var table = new UInt128[30];
        UInt128 current = 1;
        for (int i = 0; i < table.Length; i++)
        {
            table[i] = current;
            current *= 10;
        }
        return table;
    }

    public static bool ExceedsPrecisionScale(decimal value, int expectedPrecision, int expectedScale, bool ignoreTrailingZeros)
    {
        Span<int> bits = stackalloc int[4];
        decimal.GetBits(value, bits);

        uint lo = (uint)bits[0];
        uint mid = (uint)bits[1];
        uint hi = (uint)bits[2];
        int scale = (bits[3] >> 16) & 0x7F;

        UInt128 mantissa = ((UInt128)hi << 64) | ((UInt128)mid << 32) | lo;
        if (mantissa == 0)
        {
            int effectiveZeroScale = ignoreTrailingZeros ? 0 : scale;
            return effectiveZeroScale > expectedScale;
        }

        if (ignoreTrailingZeros)
        {
            while (scale > 0 && mantissa % 10 == 0)
            {
                mantissa /= 10;
                scale--;
            }
        }

        int precision = CountBase10Digits(mantissa);
        int integerDigits = Math.Max(precision - scale, 0);
        int maxIntegerDigits = expectedPrecision - expectedScale;
        return scale > expectedScale || integerDigits > maxIntegerDigits;
    }

    private static int CountBase10Digits(UInt128 value)
    {
        int low = 1, high = 29;
        while (low < high)
        {
            int mid = (low + high) >> 1;
            if (value < PowersOf10[mid])
                high = mid;
            else
                low = mid + 1;
        }
        return low;
    }
}
