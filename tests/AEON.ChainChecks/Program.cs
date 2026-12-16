using System.Net;
using System.Numerics;
using System.Text;
using System.Text.Json;
using AEON.Domain;
using AEON.Infrastructure;
using AEON.Worker;

const string address = "0x0000000000000000000000000000000000000001";
const string contract = "0x0000000000000000000000000000000000000002";
var blockHash = "0x" + new string('a', 64);
var txHash = "0x" + new string('b', 64);
const string topic = "0xddf252ad1be2c89b69c2b068fc378daa952ba7f163c4a11628f55a4df523b3ef";
static JsonElement Json(object value) => JsonSerializer.SerializeToElement(value);
static void Assert(bool valid, string message) { if (!valid) throw new Exception(message); }
static async Task Reject(Func<Task> action, string message)
{
    try { await action(); } catch (InvalidDataException) { return; }
    throw new Exception(message);
}
string Word(BigInteger n) => "0x" + n.ToString("x").TrimStart('0').PadLeft(64, '0');
string Text(string value) => "0x" + new string('0', 62) + "20" +
    Encoding.UTF8.GetByteCount(value).ToString("x").PadLeft(64, '0') +
    Convert.ToHexString(Encoding.UTF8.GetBytes(value)).ToLowerInvariant().PadRight(64, '0');
Assert(EvmUnits.ToDecimal(BigInteger.Parse("1234567890123456789"), 18) == 1.234567890123456789m, "Fraction changed.");
Assert(EvmUnits.ToDecimal(1234567, 6) == 1.234567m, "Six decimals changed.");
await Reject(() => Task.FromResult(EvmUnits.ToDecimal(BigInteger.Pow(10, 70), 18)), "Overflow accepted.");
await Reject(() => Task.FromResult(EvmUnits.ToDecimal(BigInteger.Parse("123456789012345678901234567891"), 18)), "Rounding accepted.");

var reportedChainId = "0xaa36a7";
var badReceipt = false;
var wrongBlock = false;
var handler = new FakeRpc(request =>
{
    var method = request.GetProperty("method").GetString();
    var parameters = request.GetProperty("params");
    object result = method switch
    {
        "eth_chainId" => reportedChainId,
        "eth_getCode" => "0x60006000",
        "eth_getBlockByNumber" => new { hash = blockHash, number = "0x10" },
        "eth_getTransactionReceipt" => new { transactionHash = txHash, blockHash, blockNumber = "0x10", status = badReceipt ? "0x0" : "0x1" },
        "eth_getLogs" => new[] { new {
            removed = false, address = contract, blockNumber = "0x10",
            blockHash = wrongBlock ? "0x" + new string('c', 64) : blockHash, transactionHash = txHash, logIndex = "0x2",
            topics = new[] { topic, Word(0), Word(1) }, data = Word(1234567)
        } },
        "eth_call" => parameters[0].GetProperty("data").GetString() switch {
            "0x313ce567" => Word(6), "0x95d89b41" => Text("TEST"), "0x06fdde03" => Text("Test Token"),
            _ => Word(1234567)
        },
        _ => throw new Exception("Unexpected RPC " + method)
    };
    if (method == "eth_call")
        Assert(parameters[1].GetProperty("blockHash").GetString() == blockHash &&
            parameters[1].GetProperty("requireCanonical").GetBoolean(), "eth_call not pinned to canonical block.");
    return Json(result);
});
using var http = new HttpClient(handler) { BaseAddress = new Uri("https://rpc.invalid") };
var metadata = await new EvmRpc(http).MetadataAsync(contract, 11155111, default);
Assert(metadata is ("Test Token", "TEST", 6), "Metadata ABI decoding failed.");
var asset = new Asset { AssetId = 2, NetworkId = 1, Name = "Test Token", Symbol = "TEST",
    AssetType = "ERC20", ContractAddress = contract, Decimals = 6, IsActive = true };
var block = new Block(16, blockHash, "0x" + new string('0', 64), DateTimeOffset.UtcNow, Json(Array.Empty<object>()));
var rpc = new SepoliaRpc(http);
await Reject(async () => await rpc.FinalizedHeightAsync(97, default), "Wrong chain was accepted.");
reportedChainId = "0x61";
Assert(await rpc.FinalizedHeightAsync(97, default) == 16, "BSC testnet head was not read.");
reportedChainId = "0x13882";
Assert(await rpc.FinalizedHeightAsync(80002, default) == 16, "Amoy head was not read.");
reportedChainId = "0xaa36a7";
Assert(await rpc.BalanceAsync(address, asset, block, default) == 1.234567m, "Token balance incorrect.");
var transfers = await rpc.TokenTransfersAsync(asset, block, new HashSet<string> { address }, default);
Assert(transfers.Length == 1 && transfers[0].Position == 2 && transfers[0].Amount == 1.234567m,
    "Event matching/dedup/precision failed.");
badReceipt = true;
await Reject(async () => await rpc.TokenTransfersAsync(asset, block, new HashSet<string> { address }, default),
    "Failed receipt accepted.");
badReceipt = false;
wrongBlock = true;
await Reject(async () => await rpc.TokenTransfersAsync(asset, block, new HashSet<string> { address }, default),
    "Mismatched finalized block accepted.");
Console.WriteLine("PASS: exact units, overflow/rounding rejection, ABI metadata, canonical balanceOf, Transfer dedup, receipt and block verification.");

sealed class FakeRpc(Func<JsonElement, JsonElement> respond) : HttpMessageHandler
{
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        var body = JsonSerializer.Deserialize<JsonElement>(await request.Content!.ReadAsStringAsync(ct));
        var result = respond(body);
        return new HttpResponseMessage(HttpStatusCode.OK) {
            Content = new StringContent(JsonSerializer.Serialize(new { jsonrpc = "2.0", id = body.GetProperty("id").GetInt64(), result }),
                Encoding.UTF8, "application/json")
        };
    }
}
