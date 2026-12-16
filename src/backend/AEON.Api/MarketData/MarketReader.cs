using System.Globalization;
using System.Numerics;
using AEON.Domain;
using AEON.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace AEON.Api;

public record MarketPrice(int AssetId, string Symbol, string Name, string Network,
    string? Usd, string? Rub, decimal? Change24h, DateTimeOffset? UpdatedAt, bool IsStale);

public sealed class MarketReader(AeonDb db, MarketSettings settings, TimeProvider clock)
{
    public static string Number(decimal value) => value.ToString("0.############################", CultureInfo.InvariantCulture);
    private bool Stale(MarketQuote? quote) => !settings.Enabled || quote is null || quote.At < clock.GetUtcNow() - settings.Freshness;
    private async Task<(Asset[] Assets, Dictionary<string, MarketQuote> Quotes)> ReadAsync(CancellationToken ct)
    {
        var assets = await db.Assets.AsNoTracking().Include(a => a.Network)
            .Where(a => a.IsActive && a.Network.IsActive && a.Network.IsTestnet).OrderBy(a => a.AssetId).ToArrayAsync(ct);
        var latest = await db.MarketQuotes.AsNoTracking().Where(q =>
            !db.MarketQuotes.Any(next => next.CoinId == q.CoinId && next.At > q.At)).ToArrayAsync(ct);
        return (assets, latest.ToDictionary(q => q.CoinId));
    }

    private MarketQuote? For(Asset asset, Dictionary<string, MarketQuote> quotes) =>
        MarketProvider.Coin(asset) is { } coin && quotes.TryGetValue(coin, out var quote) ? quote : null;

    public async Task<object> PricesAsync(CancellationToken ct)
    {
        var (assets, quotes) = await ReadAsync(ct);
        var feed = await db.MarketFeed.AsNoTracking().SingleOrDefaultAsync(f => f.Id == 1, ct);
        var prices = assets.Select(asset =>
        {
            var quote = For(asset, quotes);
            return new MarketPrice(asset.AssetId, asset.Symbol, asset.Name, asset.Network.Code,
                quote is null ? null : Number(quote.Usd), quote is null ? null : Number(quote.Rub),
                quote?.Change24h, quote?.At, Stale(quote));
        }).ToArray();
        var mapped = assets.Where(a => MarketProvider.Coin(a) is not null).ToArray();
        var isStale = !settings.Enabled || mapped.Any(a => Stale(For(a, quotes))) || feed?.Error is not null;
        var status = !settings.Enabled ? "disabled" : quotes.Count == 0 ? "unavailable" : isStale ? "stale" : "live";
        return new { settings.Enabled, Status = status, Source = MarketProvider.Source, ReferenceOnly = true,
            UpdatedAt = prices.Select(p => p.UpdatedAt).Max(), FetchedAt = feed?.LastSuccessAt,
            IsStale = isStale, Error = feed?.Error,
            LastAttemptAt = feed?.LastAttemptAt, NextAttemptAt = feed?.NextAttemptAt, Prices = prices };
    }

    public async Task<object?> HistoryAsync(int assetId, int days, CancellationToken ct)
    {
        var asset = await db.Assets.AsNoTracking().Include(a => a.Network).SingleOrDefaultAsync(a => a.AssetId == assetId, ct);
        if (asset is null) return null;
        var coin = MarketProvider.Coin(asset);
        var since = clock.GetUtcNow().AddDays(-days);
        var rows = coin is null ? [] : await db.MarketQuotes.AsNoTracking()
            .Where(q => q.CoinId == coin && q.At >= since).OrderBy(q => q.At).Take(110000).ToArrayAsync(ct);
        var bucketSeconds = Math.Max(300, days * 86400 / 600);
        var points = rows.GroupBy(q => q.At.ToUnixTimeSeconds() / bucketSeconds).Select(g => g.Last())
            .Select(q => new { Timestamp = q.At, At = q.At, Usd = Number(q.Usd), Rub = Number(q.Rub) }).ToArray();
        return new { AssetId = assetId, asset.Symbol, Source = MarketProvider.Source, ReferenceOnly = true,
            IsStale = Stale(rows.LastOrDefault()), Points = points };
    }

    public async Task<object> SummaryAsync(CancellationToken ct)
    {
        var (assets, quotes) = await ReadAsync(ct);
        var since = clock.GetUtcNow().AddDays(-7);
        var rows = await db.MarketQuotes.AsNoTracking().Where(q => q.At >= since).ToArrayAsync(ct);
        return new { ReferenceOnly = true, Source = MarketProvider.Source, Assets = assets.Select(asset =>
        {
            var coin = MarketProvider.Coin(asset);
            var samples = rows.Where(q => q.CoinId == coin).OrderBy(q => q.At).ToArray();
            var span = samples.Length == 0 ? TimeSpan.Zero : samples[^1].At - samples[0].At;
            var enough = samples.Length >= 12 && span >= TimeSpan.FromHours(1);
            return new
            {
                asset.AssetId, asset.Symbol, Samples = samples.Length,
                FirstAt = samples.FirstOrDefault()?.At, LastAt = samples.LastOrDefault()?.At,
                IsStale = Stale(For(asset, quotes)),
                Trend = !enough ? null : new
                {
                    ChangePercent = decimal.Round((samples[^1].Usd / samples[0].Usd - 1) * 100, 4),
                    MeanUsd = Number(samples.Average(q => q.Usd)), MinUsd = Number(samples.Min(q => q.Usd)),
                    MaxUsd = Number(samples.Max(q => q.Usd))
                }
            };
        }).ToArray() };
    }

    public async Task<object> PortfolioAsync(Guid owner, CancellationToken ct)
    {
        var (assets, quotes) = await ReadAsync(ct);
        var owned = await db.Addresses.AsNoTracking().Include(a => a.Balances)
            .Where(a => a.Wallet.OwnerUserId == owner && a.Status == "ACTIVE" && a.Wallet.Status == "ACTIVE")
            .ToArrayAsync(ct);
        var positions = new List<object>();
        var watches = await db.NativeAddresses.AsNoTracking().Where(a => a.Wallet.OwnerUserId == owner &&
            a.Wallet.Status == "ACTIVE").ToArrayAsync(ct);
        decimal usdTotal = 0, rubTotal = 0;
        var unpriced = 0;
        var unsynced = 0;
        foreach (var asset in assets)
        {
            var addresses = owned.Where(a => a.NetworkId == asset.NetworkId).ToArray();
            var native = asset.AssetType == "NATIVE" ? watches.Where(a => a.NetworkId == asset.NetworkId).ToArray() : [];
            if (addresses.Length == 0 && native.Length == 0) continue;
            var balances = addresses.Select(a => a.Balances.SingleOrDefault(b => b.AssetId == asset.AssetId)).ToArray();
            decimal? amount = null;
            if (balances.All(b => b is not null))
            {
                try { amount = balances.Sum(b => b!.Balance); }
                catch (OverflowException) { /* Aggregate exceeds supported decimal precision. */ }
            }
            if (native.Length > 0)
            {
                amount = null;
                if (native.All(a => a.UpdatedAt.HasValue))
                {
                    try { amount = EvmUnits.ToDecimal(new BigInteger(native.Sum(a => a.ConfirmedUnits)), asset.Decimals); }
                    catch (Exception ex) when (ex is OverflowException or InvalidDataException) { }
                }
            }
            var quote = For(asset, quotes);
            decimal? usd = null, rub = null;
            if (amount.HasValue && quote is not null)
            {
                try { usd = checked(amount.Value * quote.Usd); rub = checked(amount.Value * quote.Rub); }
                catch (OverflowException) { usd = rub = null; }
            }
            if (!amount.HasValue) unsynced++;
            if (usd is null || rub is null) unpriced++;
            else
            {
                try { usdTotal = checked(usdTotal + usd.Value); rubTotal = checked(rubTotal + rub.Value); }
                catch (OverflowException) { unpriced++; }
            }
            positions.Add(new
            {
                asset.AssetId, asset.Symbol, asset.Name, Network = asset.Network.Code,
                Amount = amount is null ? null : Number(amount.Value),
                UsdValue = usd is null ? null : Number(usd.Value), RubValue = rub is null ? null : Number(rub.Value),
                UpdatedAt = quote?.At, IsStale = Stale(quote),
                WatchOnly = native.Length > 0,
                BalanceUpdatedAt = native.Length > 0 ? native.Select(a => a.UpdatedAt).Min() :
                    balances.Where(b => b is not null).Select(b => (DateTimeOffset?)b!.UpdatedAt).Min()
            });
        }
        return new { ReferenceOnly = true, Source = MarketProvider.Source, Positions = positions,
            Totals = new { Usd = unpriced == 0 ? Number(usdTotal) : null, Rub = unpriced == 0 ? Number(rubTotal) : null },
            UnpricedCount = unpriced, UnsyncedCount = unsynced };
    }
}
