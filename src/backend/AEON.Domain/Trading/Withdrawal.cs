namespace AEON.Domain;

public sealed class WithdrawalWhitelist
{
    public Guid WhitelistId { get; init; } = Guid.CreateVersion7();
    public Guid UserId { get; init; }
    public short NetworkId { get; init; } = 1;
    public required string Address { get; init; }
    public required string Label { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? RemovedAt { get; set; }
    public int Version { get; set; }
}

public sealed class Withdrawal
{
    public Guid WithdrawalId { get; init; } = Guid.CreateVersion7();
    public Guid UserId { get; init; }
    public Guid WhitelistId { get; init; }
    public Guid RequestId { get; init; }
    public int AssetId { get; init; } = Sepolia.EtherId;
    public required string Address { get; init; }
    public required string Label { get; init; }
    public decimal Amount { get; init; }
    public Guid HoldJournalId { get; init; }
    public Guid? SettleJournalId { get; set; }
    public string Status { get; set; } = "PENDING";
    public DateTimeOffset CreatedAt { get; init; }
    public DateTimeOffset? MfaVerifiedAt { get; init; }
    public DateTimeOffset? ReviewedAt { get; set; }
    public Guid? ReviewedBy { get; set; }
    public string? Reason { get; set; }
}
