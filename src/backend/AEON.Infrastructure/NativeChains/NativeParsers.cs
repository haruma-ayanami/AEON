using System.Text.Json;

namespace AEON.Infrastructure;

public sealed record NativeObservation(string Hash, decimal Delta, string Status, DateTimeOffset? Time, long? Height);
public static class NativeParsers
{
    public static decimal Nonnegative(JsonElement value)
    {
        if (!value.TryGetDecimal(out var number) || number < 0 || decimal.Truncate(number) != number)
            throw new InvalidDataException("Invalid smallest-unit amount.");
        return number;
    }
    public static DateTimeOffset? Time(JsonElement value)
    {
        if (value.ValueKind == JsonValueKind.Null) return null;
        var unix = value.GetInt64();
        if (unix < 0) throw new InvalidDataException("Invalid block time.");
        return DateTimeOffset.FromUnixTimeSeconds(unix);
    }
    public static NativeObservation? Solana(JsonElement tx, string signature, string address)
    {
        if (NativeAddressFormatBase58(signature) != 64) throw new InvalidDataException("Invalid signature.");
        var meta = tx.GetProperty("meta");
        if (meta.ValueKind == JsonValueKind.Null) return null;
        var keys = tx.GetProperty("transaction").GetProperty("message").GetProperty("accountKeys").EnumerateArray().ToArray();
        var index = Array.FindIndex(keys, key => (key.ValueKind == JsonValueKind.String ? key.GetString() : key.GetProperty("pubkey").GetString()) == address);
        if (index < 0) throw new InvalidDataException("Transaction does not include watched address.");
        var pre = meta.GetProperty("preBalances").EnumerateArray().ToArray();
        var post = meta.GetProperty("postBalances").EnumerateArray().ToArray();
        if (pre.Length != keys.Length || post.Length != keys.Length) throw new InvalidDataException("Invalid account balance arrays.");
        var delta = Nonnegative(post[index]) - Nonnegative(pre[index]);
        return new(signature, delta, meta.GetProperty("err").ValueKind == JsonValueKind.Null ? "CONFIRMED" : "FAILED",
            Time(tx.GetProperty("blockTime")), tx.GetProperty("slot").GetInt64());
    }
    private static int? NativeAddressFormatBase58(string value) => AEON.Domain.NativeAddressFormat.Base58(value)?.Length;
    public static NativeObservation Bitcoin(JsonElement tx, string address)
    {
        var hash = tx.GetProperty("txid").GetString()!;
        if (hash.Length != 64 || !hash.All(Uri.IsHexDigit)) throw new InvalidDataException("Invalid transaction hash.");
        decimal delta = 0;
        foreach (var output in tx.GetProperty("vout").EnumerateArray())
            if (output.TryGetProperty("scriptpubkey_address", out var dest) && dest.GetString() == address)
                delta += Nonnegative(output.GetProperty("value"));
        foreach (var input in tx.GetProperty("vin").EnumerateArray())
            if (input.TryGetProperty("prevout", out var prev) && prev.ValueKind == JsonValueKind.Object &&
                prev.TryGetProperty("scriptpubkey_address", out var source) && source.GetString() == address)
                delta -= Nonnegative(prev.GetProperty("value"));
        var state = tx.GetProperty("status");
        var confirmed = state.GetProperty("confirmed").GetBoolean();
        return new(hash.ToLowerInvariant(), delta, confirmed ? "CONFIRMED" : "PENDING",
            confirmed ? Time(state.GetProperty("block_time")) : null,
            confirmed ? state.GetProperty("block_height").GetInt64() : null);
    }
}
