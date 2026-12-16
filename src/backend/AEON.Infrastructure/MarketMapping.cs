using AEON.Domain;
using Microsoft.EntityFrameworkCore;

namespace AEON.Infrastructure;

public sealed partial class AeonDb
{
    public DbSet<MarketQuote> MarketQuotes => Set<MarketQuote>();
    public DbSet<MarketFeedState> MarketFeed => Set<MarketFeedState>();

    private static void MapMarket(ModelBuilder model)
    {
        var quote = model.Entity<MarketQuote>();
        quote.ToTable("market_quote", "analytics", table =>
            table.HasCheckConstraint("ck_market_price", "usd > 0 AND rub > 0"));
        quote.HasKey(x => new { x.CoinId, x.At });
        quote.Property(x => x.CoinId).HasMaxLength(64);
        quote.Property(x => x.Usd).HasPrecision(28, 12);
        quote.Property(x => x.Rub).HasPrecision(28, 12);
        quote.Property(x => x.Change24h).HasPrecision(18, 8);
        var feed = model.Entity<MarketFeedState>();
        feed.ToTable("market_feed_state", "analytics");
        feed.HasKey(x => x.Id);
        feed.Property(x => x.Id).ValueGeneratedNever();
        feed.Property(x => x.Error).HasMaxLength(64);
    }
}
