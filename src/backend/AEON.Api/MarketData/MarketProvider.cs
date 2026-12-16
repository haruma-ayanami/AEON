using System.Text.Json;
using AEON.Domain;

namespace AEON.Api;

public static class MarketProvider
{
    public const string Source = "CoinGecko";
    public static readonly string[] Coins = ["ethereum", "polygon-ecosystem-token", "binancecoin", "usd-coin", "solana", "bitcoin"];
    public const string Path = "simple/price?ids=ethereum,polygon-ecosystem-token,binancecoin,usd-coin,solana,bitcoin&vs_currencies=usd,rub&include_last_updated_at=true&include_24hr_change=true&precision=12";

    public static string? Coin(Asset asset)
    {
        if (asset.AssetType == "NATIVE") return asset.Network.Code switch
        {
            "ETH_SEPOLIA" => "ethereum", "POLYGON_AMOY" => "polygon-ecosystem-token", "BSC_TESTNET" => "binancecoin",
            "SOL_DEVNET" => "solana", "BTC_TESTNET" => "bitcoin", _ => null
        };
        if (asset.AssetType != "ERC20") return null;
        return (asset.Network.Code, asset.ContractAddress?.ToLowerInvariant()) switch
        {
            ("ETH_SEPOLIA", "0x1c7d4b196cb0c7b01d743fbc6116a902379c7238") => "usd-coin",
            ("POLYGON_AMOY", "0x41e94eb019c0762f9bfcf9fb1e58725bfb0e7582") => "usd-coin",
            _ => null
        };
    }

    public static MarketQuote[] Parse(JsonElement body, DateTimeOffset now)
    {
        if (body.ValueKind != JsonValueKind.Object) throw new InvalidDataException("Invalid price payload.");
        var quotes = new List<MarketQuote>();
        foreach (var coin in Coins)
        {
            if (!body.TryGetProperty(coin, out var item)) continue;
            if (item.ValueKind != JsonValueKind.Object ||
                !item.TryGetProperty("usd", out var usdNode) || usdNode.ValueKind != JsonValueKind.Number || !usdNode.TryGetDecimal(out var usd) ||
                !item.TryGetProperty("rub", out var rubNode) || rubNode.ValueKind != JsonValueKind.Number || !rubNode.TryGetDecimal(out var rub) ||
                !item.TryGetProperty("last_updated_at", out var stamp) || stamp.ValueKind != JsonValueKind.Number || !stamp.TryGetInt64(out var unix) ||
                usd <= 0 || rub <= 0 || usd > 1_000_000_000_000m || rub > 1_000_000_000_000m)
                throw new InvalidDataException("Invalid quote fields.");
            DateTimeOffset at;
            try { at = DateTimeOffset.FromUnixTimeSeconds(unix); }
            catch (ArgumentOutOfRangeException) { throw new InvalidDataException("Invalid quote timestamp."); }
            if (at > now.AddMinutes(2) || at < now.AddDays(-7)) throw new InvalidDataException("Invalid quote age.");
            decimal? change = item.TryGetProperty("usd_24h_change", out var changeNode) &&
                changeNode.ValueKind == JsonValueKind.Number && changeNode.TryGetDecimal(out var number) &&
                number is >= -100 and <= 1_000_000 ? decimal.Round(number, 8) : null;
            // Do not silently round a price beyond the database's declared precision.
            if (decimal.Round(usd, 12) != usd || decimal.Round(rub, 12) != rub)
                throw new InvalidDataException("Quote precision exceeds storage.");
            quotes.Add(new MarketQuote { CoinId = coin, At = at, Usd = usd, Rub = rub,
                Change24h = change, FetchedAt = now });
        }
        if (quotes.Count == 0) throw new InvalidDataException("Provider returned no quotes.");
        return quotes.ToArray();
    }
}
