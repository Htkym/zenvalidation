using System.Buffers;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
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
        if (Vector256.IsHardwareAccelerated && (uint)(value.Length - 8) <= 8)
        {
            var chars = MemoryMarshal.Cast<char, ushort>(value);
            var text = Vector256.Create(Vector128.Create(chars), Vector128.Create(chars[^8..]));
            var atChars = Vector256.Equals(text, Vector256.Create((ushort)'@'));
            var ats = atChars.ExtractMostSignificantBits();
            var single = (ats & 255) | ((ats >> 8) << (value.Length - 8));
            if (!BitOperations.IsPow2(single) || single == 1)
                return false;
            var dotChars = Vector256.Equals(text, Vector256.Create((ushort)'.'));
            var dots = dotChars.ExtractMostSignificantBits();
            var positions = (dots & 255) | ((dots >> 8) << (value.Length - 8));
            if ((positions & (1 | (single >> 1) | (single << 1) | (1u << (value.Length - 1)))) != 0 || positions <= single)
                return false;
            var lower = text | Vector256.Create((ushort)32);
            var letters = Vector256.LessThan(lower - Vector256.Create((ushort)'a'), Vector256.Create((ushort)26));
            var digits = Vector256.LessThan(text - Vector256.Create((ushort)'0'), Vector256.Create((ushort)10));
            return Vector256.EqualsAll(letters | digits | atChars | dotChars, Vector256<ushort>.AllBitsSet)
                || !value.ContainsAny(ForbiddenEmailChars);
        }
        int at = value.IndexOf('@');
        if (at <= 0 || at != value.LastIndexOf('@') || value.ContainsAny(ForbiddenEmailChars))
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
