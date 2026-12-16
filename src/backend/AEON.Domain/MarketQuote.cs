namespace AEON.Domain;

public sealed class MarketQuote
{
    public required string CoinId { get; init; }
    public DateTimeOffset At { get; init; }
    public decimal Usd { get; init; }
    public decimal Rub { get; init; }
    public decimal? Change24h { get; init; }
    public DateTimeOffset FetchedAt { get; init; }
}

public sealed class MarketFeedState
{
    public int Id { get; init; } = 1;
    public DateTimeOffset? LastAttemptAt { get; set; }
    public DateTimeOffset? LastSuccessAt { get; set; }
    public DateTimeOffset NextAttemptAt { get; set; }
    public int Failures { get; set; }
    public string? Error { get; set; }
}
