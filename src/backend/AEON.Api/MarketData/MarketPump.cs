using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using AEON.Domain;
using AEON.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace AEON.Api;

public sealed class MarketSettings(IConfiguration configuration)
{
    public bool Enabled => configuration.GetValue("MarketData:Enabled", false);
    public TimeSpan Interval => TimeSpan.FromSeconds(Math.Clamp(configuration.GetValue("MarketData:IntervalSeconds", 300), 300, 3600));
    public TimeSpan Freshness => TimeSpan.FromSeconds(Math.Clamp(configuration.GetValue("MarketData:StaleSeconds", 900), 300, 86400));
    public int RetentionDays => Math.Clamp(configuration.GetValue("MarketData:RetentionDays", 90), 7, 365);
    public string? ApiKey => configuration["MarketData:DemoApiKey"];
}

public static class MarketDataSetup
{
    public static IServiceCollection AddMarketData(this IServiceCollection services, IConfiguration config)
    {
        services.AddSingleton<MarketSettings>();
        services.AddScoped<MarketReader>();
        services.AddHttpClient("AEON.MarketData", http =>
        {
            http.BaseAddress = new Uri("https://api.coingecko.com/api/v3/");
            http.Timeout = TimeSpan.FromSeconds(20);
            http.MaxResponseContentBufferSize = 128 * 1024;
            http.DefaultRequestHeaders.UserAgent.ParseAdd("AEON/1.0");
        }).ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler { AllowAutoRedirect = false });
        services.AddHostedService<MarketPump>();
        return services;
    }
}

internal sealed class MarketPump(IServiceScopeFactory scopes, IHttpClientFactory clients,
    MarketSettings settings, TimeProvider clock, ILogger<MarketPump> log) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        if (!settings.Enabled) return;
        while (!ct.IsCancellationRequested)
        {
            try { await RefreshAsync(ct); }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { break; }
            catch (Exception ex) { log.LogWarning("Market refresh interrupted: {Kind}", ex.GetType().Name); }
            await Task.Delay(TimeSpan.FromSeconds(30), clock, ct);
        }
    }

    private async Task RefreshAsync(CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AeonDb>();
        // Lease is persisted before I/O, so multiple API instances share the same request budget.
        await using (var transaction = await db.Database.BeginTransactionAsync(ct))
        {
            await db.Database.ExecuteSqlRawAsync("SELECT pg_advisory_xact_lock(705631242)", ct);
            var state = await db.MarketFeed.SingleOrDefaultAsync(x => x.Id == 1, ct);
            if (state is null) { state = new MarketFeedState(); db.MarketFeed.Add(state); }
            if (state.NextAttemptAt > now) return;
            state.LastAttemptAt = now;
            state.NextAttemptAt = now + settings.Interval;
            await db.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
        }

        string? failure = null;
        TimeSpan? retry = null;
        MarketQuote[] quotes = [];
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, MarketProvider.Path);
            if (!string.IsNullOrEmpty(settings.ApiKey)) request.Headers.Add("x-cg-demo-api-key", settings.ApiKey);
            using var response = await clients.CreateClient("AEON.MarketData").SendAsync(request, ct);
            if (!response.IsSuccessStatusCode)
            {
                failure = response.StatusCode == HttpStatusCode.TooManyRequests ? "RATE_LIMITED" : "PROVIDER_UNAVAILABLE";
                retry = response.Headers.RetryAfter?.Delta ??
                    (response.Headers.RetryAfter?.Date is { } date ? date - clock.GetUtcNow() : null);
            }
            else
            {
                var body = await response.Content.ReadFromJsonAsync<JsonElement>(ct);
                quotes = MarketProvider.Parse(body, clock.GetUtcNow());
                if (quotes.Length != MarketProvider.Coins.Length) failure = "PARTIAL_DATA";
            }
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested) { failure = "PROVIDER_TIMEOUT"; }
        catch (Exception ex) when (ex is HttpRequestException or JsonException or InvalidDataException or InvalidOperationException)
        { failure = "INVALID_OR_UNAVAILABLE_DATA"; }

        await using var write = await db.Database.BeginTransactionAsync(ct);
        await db.Database.ExecuteSqlRawAsync("SELECT pg_advisory_xact_lock(705631242)", ct);
        var feed = await db.MarketFeed.SingleAsync(x => x.Id == 1, ct);
        foreach (var quote in quotes)
        {
            if (!await db.MarketQuotes.AnyAsync(x => x.CoinId == quote.CoinId && x.At == quote.At, ct))
                db.MarketQuotes.Add(quote);
        }
        feed.Error = failure;
        if (quotes.Length > 0) feed.LastSuccessAt = clock.GetUtcNow();
        feed.Failures = failure is null ? 0 : Math.Min(feed.Failures + 1, 6);
        var delay = failure is null ? settings.Interval :
            TimeSpan.FromSeconds(Math.Min(3600, settings.Interval.TotalSeconds * Math.Pow(2, feed.Failures)));
        if (retry is { } after && after > delay) delay = after > TimeSpan.FromHours(24) ? TimeSpan.FromHours(24) : after;
        feed.NextAttemptAt = clock.GetUtcNow() + delay;
        await db.SaveChangesAsync(ct);
        await write.CommitAsync(ct);
        var oldest = now.AddDays(-settings.RetentionDays);
        await db.MarketQuotes.Where(q => q.At < oldest).ExecuteDeleteAsync(ct);
    }
}
