using System.Net.Http.Json;
using System.Numerics;
using System.Text;
using System.Text.Json;
using AEON.Domain;

namespace AEON.Infrastructure;

public sealed class EvmRpc(HttpClient http)
{
    private long requestId;
    public async Task<JsonElement> CallAsync(string method, object[] parameters, CancellationToken ct)
    {
        var id = Interlocked.Increment(ref requestId);
        using var response = await http.PostAsJsonAsync("", new { jsonrpc = "2.0", id, method, @params = parameters }, ct);
        response.EnsureSuccessStatusCode();
        var body = await response.Content.ReadFromJsonAsync<JsonElement>(ct);
        if (!body.TryGetProperty("id", out var responseId) || responseId.GetInt64() != id ||
            body.TryGetProperty("error", out _) || !body.TryGetProperty("result", out var result) ||
            result.ValueKind == JsonValueKind.Null) throw new InvalidDataException($"No valid response for {method}.");
        return result;
    }

    public async Task<(string Name, string Symbol, short Decimals)> MetadataAsync(string address, long chainId, CancellationToken ct)
    {
        if ((long)EvmUnits.Parse((await CallAsync("eth_chainId", [], ct)).GetString()!) != chainId)
            throw new InvalidDataException("RPC is not connected to the selected network.");
        var block = await CallAsync("eth_getBlockByNumber", ["finalized", false], ct);
        var hash = block.GetProperty("hash").GetString()!;
        if (hash is null || hash.Length != 66 || !hash.StartsWith("0x") || !hash.Skip(2).All(Uri.IsHexDigit))
            throw new InvalidDataException("Invalid finalized block hash.");
        object blockRef = new { blockHash = hash, requireCanonical = true };
        var code = (await CallAsync("eth_getCode", [address, blockRef], ct)).GetString();
        if (code is null or "0x" or "0x0") throw new InvalidDataException("Address has no contract code.");
        async Task<string> Read(string data) => (await CallAsync("eth_call", [new { to = address, data }, blockRef], ct)).GetString()!;
        var decimalsHex = await Read("0x313ce567");
        if (decimalsHex.Length != 66) throw new InvalidDataException("Invalid decimals result.");
        var decimals = EvmUnits.Parse(decimalsHex);
        if (decimals > 18) throw new InvalidDataException("Token decimals must be between 0 and 18.");
        var balance = await Read("0x70a08231" + new string('0', 64));
        if (balance.Length != 66) throw new InvalidDataException("Contract has no valid balanceOf result.");
        EvmUnits.Parse(balance);
        var symbol = DecodeText(await Read("0x95d89b41"), 16);
        var name = DecodeText(await Read("0x06fdde03"), 100);
        return (name, symbol, (short)decimals);
    }

    private static string DecodeText(string hex, int maxLength)
    {
        if (!hex.StartsWith("0x") || hex.Length > 4098) throw new InvalidDataException("Invalid token metadata.");
        var bytes = Convert.FromHexString(hex[2..]);
        byte[] text;
        if (bytes.Length == 32) text = bytes.TakeWhile(b => b != 0).ToArray();
        else
        {
            if (bytes.Length < 64 || new BigInteger(bytes.AsSpan(0, 32), true, true) != 32)
                throw new InvalidDataException("Invalid ABI string offset.");
            var length = new BigInteger(bytes.AsSpan(32, 32), true, true);
            if (length < 1 || length > maxLength * 4 || length > bytes.Length - 64)
                throw new InvalidDataException("Invalid ABI string length.");
            text = bytes.AsSpan(64, (int)length).ToArray();
        }
        var result = new UTF8Encoding(false, true).GetString(text).Trim();
        if (result.Length < 1 || result.Length > maxLength || result.Any(char.IsControl))
            throw new InvalidDataException("Token metadata is empty or too long.");
        return result;
    }
}
