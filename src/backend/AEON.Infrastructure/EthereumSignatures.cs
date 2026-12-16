using AEON.Application;
using Nethereum.Signer;
using Nethereum.Util;

namespace AEON.Infrastructure;

public sealed class EthereumSignatures : IEthereumSignatures
{
    public string? Normalize(string address)
    {
        if (address.Length != 42 || !address.StartsWith("0x", StringComparison.Ordinal) ||
            !address.AsSpan(2).ContainsAnyExcept('0') || !address.Skip(2).All(Uri.IsHexDigit)) return null;

        var canonical = AddressUtil.Current.ConvertToChecksumAddress(address);
        var digits = address[2..];
        if (digits.Any(char.IsLower) && digits.Any(char.IsUpper) && canonical != address) return null;
        return canonical;
    }

    public bool Verify(string message, string signature, string address)
    {
        if (signature.Length != 132 || !signature.StartsWith("0x", StringComparison.Ordinal)) return false;
        var v = signature[^2..].ToLowerInvariant();
        if (v is "00" or "01") signature = signature[..^2] + (v == "00" ? "1b" : "1c");
        else if (v is not ("1b" or "1c")) return false;
        try
        {
            var recovered = new EthereumMessageSigner().EncodeUTF8AndEcRecover(message, signature);
            return string.Equals(recovered, address, StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            // Invalid curve points and malformed ECDSA values cannot prove ownership.
            return false;
        }
    }
}
