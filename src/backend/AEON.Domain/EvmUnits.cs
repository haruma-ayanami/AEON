using System.Globalization;
using System.Numerics;

namespace AEON.Domain;

// Reject amounts which the decimal-backed persistence model cannot represent exactly.
public static class EvmUnits
{
    public static BigInteger Parse(string hex)
    {
        if (hex.Length is < 3 or > 66 || !hex.StartsWith("0x", StringComparison.Ordinal) ||
            !hex.Skip(2).All(Uri.IsHexDigit)) throw new InvalidDataException("Invalid EVM quantity.");
        return BigInteger.Parse("0" + hex[2..], NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture);
    }

    public static decimal ToDecimal(BigInteger units, int decimals)
    {
        if (decimals is < 0 or > 18 || units < 0) throw new InvalidDataException("Invalid asset amount.");
        var scale = BigInteger.Pow(10, decimals);
        var whole = BigInteger.DivRem(units, scale, out var fraction);
        var text = whole.ToString(CultureInfo.InvariantCulture) + (decimals == 0 ? "" :
            "." + fraction.ToString(CultureInfo.InvariantCulture).PadLeft(decimals, '0'));
        if (!decimal.TryParse(text, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var value))
            throw new InvalidDataException("Asset amount exceeds supported precision.");
        var bits = decimal.GetBits(value);
        var coefficient = (BigInteger)(uint)bits[0] | ((BigInteger)(uint)bits[1] << 32) | ((BigInteger)(uint)bits[2] << 64);
        var decimalScale = (bits[3] >> 16) & 255;
        if (decimalScale > decimals || coefficient * BigInteger.Pow(10, decimals - decimalScale) != units)
            throw new InvalidDataException("Asset amount exceeds supported precision.");
        return value;
    }
}
