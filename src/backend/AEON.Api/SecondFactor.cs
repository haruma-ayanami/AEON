using AEON.Application;
using AEON.Domain;
using Microsoft.AspNetCore.DataProtection;
using OtpNet;
using System.Security.Cryptography;
using System.Text;

namespace AEON.Api;

public sealed class SecondFactor(IDataProtectionProvider provider) : ISecondFactor
{
    private IDataProtector Protector(Guid id) => provider.CreateProtector("AEON.TOTP.v1", id.ToString());

    public (string Secret, string Token) Prepare(AppUser user)
    {
        var secret = Base32Encoding.ToString(KeyGeneration.GenerateRandomKey(20));
        return (secret, Protector(user.UserId).CreateProtector(user.SecurityStamp.ToString())
            .ToTimeLimitedDataProtector().Protect(secret, TimeSpan.FromMinutes(10)));
    }

    public bool Enable(AppUser user, string token, string code)
    {
        var secret = Protector(user.UserId).CreateProtector(user.SecurityStamp.ToString())
            .ToTimeLimitedDataProtector().Unprotect(token);
        user.TotpSecret = Protector(user.UserId).Protect(secret);
        return Verify(user, code);
    }

    public bool Verify(AppUser user, string? code)
    {
        if (user.TotpSecret is null || code is null) return false;
        if (code.Length == 23)
        {
            var raw = code.Replace("-", "").ToUpperInvariant();
            if (raw.Length != 20 || !raw.All(Uri.IsHexDigit)) return false;
            var candidate = SHA256.HashData(Encoding.ASCII.GetBytes(raw));
            for (var i = 0; i < user.RecoveryCodeHashes.Length; i++)
            {
                if (!CryptographicOperations.FixedTimeEquals(candidate, Convert.FromHexString(user.RecoveryCodeHashes[i]))) continue;
                user.RecoveryCodeHashes = user.RecoveryCodeHashes.Where((_, index) => index != i).ToArray();
                return true;
            }
            return false;
        }
        if (code?.Length != 6 || user.TotpSecret is null) return false;
        var key = Base32Encoding.ToBytes(Protector(user.UserId).Unprotect(user.TotpSecret));
        var totp = new Totp(key);
        if (!totp.VerifyTotp(code, out var step, new VerificationWindow(1, 1)) || step <= user.LastTotpStep)
            return false;
        user.LastTotpStep = step;
        return true;
    }

    public string[] GenerateRecoveryCodes(AppUser user)
    {
        var codes = Enumerable.Range(0, 10).Select(_ => Convert.ToHexString(RandomNumberGenerator.GetBytes(10))).ToArray();
        user.RecoveryCodeHashes = codes.Select(code => Convert.ToHexString(SHA256.HashData(Encoding.ASCII.GetBytes(code)))).ToArray();
        return codes.Select(code => string.Join("-", Enumerable.Range(0, 4).Select(i => code.Substring(i * 5, 5)))).ToArray();
    }
}
