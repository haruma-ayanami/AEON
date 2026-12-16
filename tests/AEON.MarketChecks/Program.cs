using System.Text.Json;
using AEON.Api;
using AEON.Domain;

var now = DateTimeOffset.UtcNow;
string Payload(string usd, string rub, long time, string change = "null") =>
    "{\"ethereum\":{\"usd\":" + usd + ",\"rub\":" + rub + ",\"last_updated_at\":" + time + ",\"usd_24h_change\":" + change + "}}";
var checks = 0;
if (!MarketProvider.Path.Contains("precision=12", StringComparison.Ordinal))
    throw new Exception("Provider precision must match numeric(28,12) quote storage.");
void Require(bool condition, string message)
{
    if (!condition) throw new Exception(message);
    checks++;
}
void Reject(string payload)
{
    try
    {
        MarketProvider.Parse(JsonSerializer.Deserialize<JsonElement>(payload), now);
        throw new Exception("Invalid quote accepted.");
    }
    catch (InvalidDataException) { checks++; }
}
var parsed = MarketProvider.Parse(JsonSerializer.Deserialize<JsonElement>(
    Payload("1234.567890123456", "98765.4321", now.ToUnixTimeSeconds(), "-3.1415926535")), now);
Require(parsed.Length == 1 && parsed[0].Usd == 1234.567890123456m && parsed[0].Rub == 98765.4321m,
    "Prices changed during parsing.");
Require(parsed[0].Change24h == -3.14159265m && parsed[0].At == DateTimeOffset.FromUnixTimeSeconds(now.ToUnixTimeSeconds()),
    "Change/timestamp were not preserved.");
Reject(Payload("0", "100", now.ToUnixTimeSeconds()));
Reject(Payload("-1", "100", now.ToUnixTimeSeconds()));
Reject(Payload("10", "0", now.ToUnixTimeSeconds()));
Reject(Payload("10", "100", now.AddMinutes(3).ToUnixTimeSeconds()));
Reject(Payload("10", "100", now.AddDays(-8).ToUnixTimeSeconds()));
Reject(Payload("1.1234567890123", "100", now.ToUnixTimeSeconds()));
Reject(Payload("1000000000001", "100", now.ToUnixTimeSeconds()));
Reject("""{"unexpected":{"usd":100}}""");
Reject("[]");
var network = new BlockchainNetwork { NetworkId = 1, Code = "ETH_SEPOLIA", Name = "Sepolia", Family = "EVM" };
var native = new Asset { AssetId = 1, NetworkId = 1, Network = network, AssetType = "NATIVE", Symbol = "ETH", Name = "Ether" };
Require(MarketProvider.Coin(native) == "ethereum", "Native mapping missing.");
var spoof = new Asset { AssetId = 2, NetworkId = 1, Network = network, AssetType = "ERC20", Symbol = "USDC",
    Name = "Not Circle", ContractAddress = "0x0000000000000000000000000000000000000001" };
Require(MarketProvider.Coin(spoof) is null, "Arbitrary ticker inherited a legitimate quote.");
var circle = new Asset { AssetId = 3, NetworkId = 1, Network = network, AssetType = "ERC20", Symbol = "USDC",
    Name = "USDC", ContractAddress = "0x1c7D4B196Cb0C7B01d743Fbc6116a902379C7238" };
Require(MarketProvider.Coin(circle) == "usd-coin", "Known contract mapping missing.");
Require(MarketReader.Number(0.000000000000000001m) == "0.000000000000000001", "Decimal formatting lost precision.");
Console.WriteLine($"PASS: {checks} market quote validation, freshness, precision and contract identity checks.");
