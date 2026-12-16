using System.Security.Cryptography;
using AEON.Application;
using AEON.Contracts;
using AEON.Domain;
using Microsoft.AspNetCore.DataProtection;

namespace AEON.Api;

public sealed class AddressProofs(IDataProtectionProvider provider, IEthereumSignatures signatures,
    IConfiguration config, IWebHostEnvironment environment, TimeProvider clock) : IAddressProofs
{
    private ITimeLimitedDataProtector Protector(Guid owner, Guid walletId) =>
        provider.CreateProtector("AEON.Sepolia.Link.v1", owner.ToString(), walletId.ToString(), Origin())
            .ToTimeLimitedDataProtector();

    private string Origin()
    {
        var origin = config["Ethereum:Origin"] ?? (environment.IsDevelopment() ? "http://127.0.0.1:5180" : null);
        if (!Uri.TryCreate(origin, UriKind.Absolute, out var uri) || uri.UserInfo != "" ||
            (uri.Scheme != "https" && !(environment.IsDevelopment() && uri.Scheme == "http" && uri.IsLoopback)))
            throw new InvalidOperationException("Set Ethereum__Origin to the client origin.");
        return uri.GetLeftPart(UriPartial.Authority);
    }

    public AddressChallenge Issue(Guid owner, Guid walletId, string address, long chainId)
    {
        var issued = clock.GetUtcNow().UtcDateTime;
        var expires = issued.AddMinutes(5);
        var nonce = Convert.ToHexString(RandomNumberGenerator.GetBytes(16));
        var origin = Origin();
        var message = $"{origin} wants you to sign in with your Ethereum account:\n{address}\n\n" +
            $"Link this testnet address to AEON account {owner}, wallet {walletId}. No transfer is requested.\n\n" +
            $"URI: {origin}/\nVersion: 1\nChain ID: {chainId}\nNonce: {nonce}\n" +
            $"Issued At: {issued:O}\nExpiration Time: {expires:O}";
        return new AddressChallenge(message, Protector(owner, walletId).Protect(message, expires), expires);
    }

    public string? Verify(Guid owner, Guid walletId, AddressProof proof, long chainId)
    {
        try
        {
            var message = Protector(owner, walletId).Unprotect(proof.Token);
            if (!message.Contains($"\nChain ID: {chainId}\n", StringComparison.Ordinal)) return null;
            var address = message.Split('\n', 3)[1];
            return signatures.Verify(message, proof.Signature, address) ? address : null;
        }
        catch (Exception ex) when (ex is CryptographicException or FormatException) { return null; }
    }
}
