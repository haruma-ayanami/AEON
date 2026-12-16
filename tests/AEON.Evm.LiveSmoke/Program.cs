using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using Nethereum.Signer;

var baseUrl = args.FirstOrDefault() ?? "http://127.0.0.1:5180";
if (!Uri.TryCreate(baseUrl, UriKind.Absolute, out var uri) || !uri.IsLoopback)
    throw new InvalidOperationException("Live smoke is restricted to local AEON.");
using var client = new HttpClient { BaseAddress = new Uri(baseUrl + "/api/v1/"), Timeout = TimeSpan.FromSeconds(35) };
async Task<JsonElement> Request(string path, object? body = null, int status = 200, HttpClient? http = null)
{
    using var response = body is null ? await (http ?? client).GetAsync(path) :
        await (http ?? client).PostAsJsonAsync(path, body);
    var text = await response.Content.ReadAsStringAsync();
    if ((int)response.StatusCode != status)
        throw new InvalidOperationException($"{path}: expected {status}, received {(int)response.StatusCode}: {text}");
    return text.Length == 0 ? default : JsonSerializer.Deserialize<JsonElement>(text);
}
var nickname = "evm_" + Guid.NewGuid().ToString("N")[..12];
var email = nickname + "@example.org";
var password = Convert.ToHexString(RandomNumberGenerator.GetBytes(24));
await Request("auth/register", new { email, nickname, password, acceptedTerms = true }, 202);
var directory = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AEON", "maildrop");
var mail = Directory.GetFiles(directory, "*.txt").Select(File.ReadAllLines)
    .Single(lines => lines.Length >= 2 && lines[0] == email);
await Request("auth/confirm", new { token = mail[1] }, 204);
var session = await Request("auth/login", new { email, password });
client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", session.GetProperty("accessToken").GetString());
using var admin = new HttpClient { BaseAddress = client.BaseAddress, Timeout = client.Timeout };
var demo = await Request("auth/demo", new { account = "admin" }, http: admin);
admin.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", demo.GetProperty("accessToken").GetString());
// Circle testnet USDC address, verified against developers.circle.com/stablecoins/usdc-contract-addresses.
const string contract = "0x1c7D4B196Cb0C7B01d743Fbc6116a902379C7238";
var assets = await Request("assets");
var token = assets.EnumerateArray().FirstOrDefault(a =>
    a.GetProperty("networkId").GetInt32() == 1 && string.Equals(a.GetProperty("contractAddress").GetString(), contract, StringComparison.OrdinalIgnoreCase));
if (token.ValueKind == JsonValueKind.Undefined)
    token = await Request("admin/tokens", new { contractAddress = contract, networkId = 1 }, http: admin);
if (token.GetProperty("symbol").GetString() != "USDC" || token.GetProperty("decimals").GetInt32() != 6)
    throw new InvalidOperationException("Unexpected token metadata from provider.");
Console.WriteLine("PASS: live ERC20 contract metadata and catalog registration");
var checks = new List<(Guid Wallet, Guid Address, int Native, int Network)>();
foreach (var networkId in new[] { 1, 2, 3 })
{
    assets = await Request("assets");
    var native = assets.EnumerateArray().Single(a =>
        a.GetProperty("networkId").GetInt32() == networkId && a.GetProperty("assetType").GetString() == "NATIVE");
    var wallet = await Request("wallets", new { networkId, label = "Live smoke " + networkId }, 201);
    var walletId = wallet.GetProperty("walletId").GetGuid();
    // Fresh disposable key stays only in this process and signs ownership messages, never transactions.
    var key = EthECKey.GenerateKey();
    var address = key.GetPublicAddress();
    var challenge = await Request($"wallets/{walletId}/addresses/challenge", new { address });
    var message = challenge.GetProperty("message").GetString()!;
    var chainId = native.GetProperty("chainId").GetInt64();
    if (!message.Contains($"Chain ID: {chainId}\n")) throw new InvalidOperationException("Wrong ownership chain.");
    var signer = new EthereumMessageSigner();
    var invalid = signer.EncodeUTF8AndSign(message + "altered", key);
    await Request($"wallets/{walletId}/addresses", new { token = challenge.GetProperty("token").GetString(), signature = invalid }, 400);
    var proof = new { token = challenge.GetProperty("token").GetString(), signature = signer.EncodeUTF8AndSign(message, key) };
    var linked = await Request($"wallets/{walletId}/addresses", proof, 201);
    await Request($"wallets/{walletId}/addresses", proof, 409);
    checks.Add((walletId, linked.GetProperty("addressId").GetGuid(), native.GetProperty("assetId").GetInt32(), networkId));
    Console.WriteLine($"PASS: network {networkId} ownership signature, tampering and replay rejection");
}
var deadline = DateTime.UtcNow.AddSeconds(150);
var waiting = checks.ToList();
while (waiting.Count != 0 && DateTime.UtcNow < deadline)
{
    foreach (var item in waiting.ToArray())
    {
        var addresses = await Request($"wallets/{item.Wallet}/addresses");
        var address = addresses.EnumerateArray().Single(a => a.GetProperty("addressId").GetGuid() == item.Address);
        var balances = address.GetProperty("balances").EnumerateArray().ToArray();
        var expected = item.Network == 1 ? new[] { item.Native, token.GetProperty("assetId").GetInt32() } : new[] { item.Native };
        if (expected.Any(id => !balances.Any(b => b.GetProperty("assetId").GetInt32() == id && b.GetProperty("amount").ValueKind == JsonValueKind.String))) continue;
        foreach (var id in expected)
        {
            var balance = balances.Single(b => b.GetProperty("assetId").GetInt32() == id);
            if (balance.GetProperty("amount").GetString() != "0") throw new InvalidOperationException("Unexpected disposable address balance.");
            await Request($"wallets/{item.Wallet}/addresses/{item.Address}/transfers?assetId={id}");
        }
        waiting.Remove(item);
        Console.WriteLine($"PASS: network {item.Network} finalized native/token balances and history API");
    }
    if (waiting.Count != 0) await Task.Delay(TimeSpan.FromSeconds(5));
}
if (waiting.Count != 0) throw new InvalidOperationException("Background synchronization timeout. Check worker logs/providers.");
Console.WriteLine("PASS: live testnet integration. No transaction was broadcast.");
