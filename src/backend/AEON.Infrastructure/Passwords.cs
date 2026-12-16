using System.Security.Cryptography;
using System.Text;
using AEON.Application;
using Konscious.Security.Cryptography;

namespace AEON.Infrastructure;

public sealed class Passwords : IPasswords
{
    private const string Prefix = "$argon2id$v=19$m=65536,t=3,p=2$";
    private static readonly SemaphoreSlim Slots = new(4);

    public async Task<string> HashAsync(string password)
    {
        var salt = RandomNumberGenerator.GetBytes(16);
        var hash = await DeriveAsync(password, salt);
        return $"{Prefix}{Encode(salt)}${Encode(hash)}";
    }

    public async Task<bool> VerifyAsync(string password, string? hash)
    {
        if (hash is null || !hash.StartsWith(Prefix, StringComparison.Ordinal))
        {
            await DeriveAsync(password, new byte[16]);
            return false;
        }
        var parts = hash[Prefix.Length..].Split('$');
        var actual = await DeriveAsync(password, Convert.FromBase64String(parts[0] + "=="));
        return CryptographicOperations.FixedTimeEquals(actual, Convert.FromBase64String(parts[1] + "="));
    }

    private static string Encode(byte[] data) => Convert.ToBase64String(data).TrimEnd('=');

    private static async Task<byte[]> DeriveAsync(string password, byte[] salt)
    {
        await Slots.WaitAsync();
        try
        {
            using var argon = new Argon2id(Encoding.UTF8.GetBytes(password))
            {
                Salt = salt, MemorySize = 65536, Iterations = 3, DegreeOfParallelism = 2
            };
            return await argon.GetBytesAsync(32);
        }
        finally { Slots.Release(); }
    }
}
