namespace AEON.Domain;

public sealed class WalletAddress
{
    public Guid AddressId { get; init; } = Guid.CreateVersion7();
    public Guid WalletId { get; init; }
    public Wallet Wallet { get; init; } = null!;
    public short NetworkId { get; init; }
    public required string Address { get; init; }
    public string AddressType { get; init; } = "EOA";
    public string Status { get; init; } = "ACTIVE";
    public DateTimeOffset OwnershipVerifiedAt { get; init; }
    public DateTimeOffset CreatedAt { get; init; }
    public List<AddressBalance> Balances { get; } = [];
}

public sealed class AddressBalance
{
    public Guid AddressId { get; init; }
    public int AssetId { get; init; }
    public decimal Balance { get; set; }
    public long FirstBlock { get; init; }
    public long BlockNumber { get; set; }
    public required string BlockHash { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
}

public sealed class ChainTransaction
{
    public Guid TxId { get; init; } = Guid.CreateVersion7();
    public short NetworkId { get; init; }
    public required string TxHash { get; init; }
    public string Status { get; init; } = "CONFIRMED";
    public string Origin { get; init; } = "EXTERNAL";
    public long BlockNumber { get; init; }
    public required string BlockHash { get; init; }
    public DateTimeOffset BlockTime { get; init; }
    public DateTimeOffset CreatedAt { get; init; } = DateTimeOffset.UtcNow;
}

public sealed class ChainTransfer
{
    public Guid TransferId { get; init; } = Guid.CreateVersion7();
    public Guid TxId { get; init; }
    public required ChainTransaction Transaction { get; init; }
    public int AssetId { get; init; }
    public int Position { get; init; } = -1;
    public required string FromAddress { get; init; }
    public required string ToAddress { get; init; }
    public decimal Amount { get; init; }
    public DateTimeOffset CreatedAt { get; init; } = DateTimeOffset.UtcNow;
}
