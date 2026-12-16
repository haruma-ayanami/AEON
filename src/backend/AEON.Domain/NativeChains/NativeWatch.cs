namespace AEON.Domain;

public sealed class NativeWatchAddress
{
    public Guid AddressId { get; init; } = Guid.CreateVersion7();
    public Guid WalletId { get; init; }
    public Wallet Wallet { get; init; } = null!;
    public short NetworkId { get; init; }
    public required string Address { get; init; }
    public required string Label { get; init; }
    public DateTimeOffset CreatedAt { get; init; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? UpdatedAt { get; set; }
    public decimal ConfirmedUnits { get; set; }
    public decimal PendingUnits { get; set; }
    public long? BlockNumber { get; set; }
    public string? Error { get; set; }
    public int Version { get; set; }
}

public sealed class NativeTransfer
{
    public Guid TransferId { get; init; } = Guid.CreateVersion7();
    public Guid AddressId { get; init; }
    public required string TxHash { get; init; }
    public decimal DeltaUnits { get; set; }
    public required string Status { get; set; }
    public DateTimeOffset? BlockTime { get; set; }
    public long? BlockNumber { get; set; }
}
