using System.Numerics;
using System.Security.Cryptography;

namespace AEON.Domain;

public static class NativeAddressFormat
{
    public static byte[]? Base58(string value)
    {
        const string chars = "123456789ABCDEFGHJKLMNPQRSTUVWXYZabcdefghijkmnopqrstuvwxyz";
        if (value.Length is < 1 or > 100) return null;
        BigInteger number = 0;
        foreach (var c in value)
        {
            var n = chars.IndexOf(c);
            if (n < 0) return null;
            number = number * 58 + n;
        }
        var data = number == 0 ? [] : number.ToByteArray(true, true);
        return new byte[value.TakeWhile(c => c == '1').Count()].Concat(data).ToArray();
    }

    public static string? Normalize(string family, string value)
    {
        if (family == "SOLANA")
            return value.Length is >= 32 and <= 44 && Base58(value)?.Length == 32 ? value : null;
        if (family != "BITCOIN") return null;
        if (value.StartsWith("tb1", StringComparison.OrdinalIgnoreCase)) return Segwit(value);
        var bytes = Base58(value);
        if (bytes?.Length != 25 || bytes[0] is not (111 or 196)) return null;
        var checksum = SHA256.HashData(SHA256.HashData(bytes[..21]));
        return CryptographicOperations.FixedTimeEquals(checksum.AsSpan(0,4), bytes.AsSpan(21,4)) ? value : null;
    }

    private static string? Segwit(string value)
    {
        if (value.Length is < 14 or > 90 || value.Any(char.IsLower) && value.Any(char.IsUpper)) return null;
        value = value.ToLowerInvariant();
        const string alphabet = "qpzry9x8gf2tvdw0s3jn54khce6mua7l";
        var data = value[3..].Select(c => alphabet.IndexOf(c)).ToArray();
        if (data.Any(n => n < 0) || data.Length < 7 || data[0] > 16) return null;
        uint chk = 1;
        uint[] generators = [0x3b6a57b2,0x26508e6d,0x1ea119fa,0x3d4233dd,0x2a1462b3];
        foreach (var part in new[] {3,3,0,20,2}.Concat(data))
        {
            var top = chk >> 25;
            chk = (chk & 0x1ffffff) << 5 ^ (uint)part;
            for (var i = 0; i < 5; i++) if ((top >> i & 1) != 0) chk ^= generators[i];
        }
        if (chk != (data[0] == 0 ? 1u : 0x2bc830a3u)) return null;
        var bits = 0; var accumulator = 0; var length = 0;
        foreach (var part in data.Skip(1).Take(data.Length - 7))
        {
            accumulator = ((accumulator << 5) | part) & 0xffff;
            bits += 5;
            while (bits >= 8) { bits -= 8; length++; }
        }
        if (bits >= 5 || ((accumulator << (8-bits)) & 255) != 0 || length is < 2 or > 40 ||
            data[0] == 0 && length is not (20 or 32)) return null;
        return value;
    }
}
