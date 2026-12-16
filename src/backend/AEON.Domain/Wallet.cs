namespace AEON.Domain;

public sealed class BlockchainNetwork
{
    public short NetworkId { get; init; }
    public required string Code { get; init; }
    public required string Name { get; init; }
    public required string Family { get; init; }
    public long? ChainId { get; init; }
    public bool IsTestnet { get; init; }
    public bool IsActive { get; init; }
    public string? ExplorerTxUrl { get; init; }
}

public sealed class Asset
{
    public int AssetId { get; init; }
    public short NetworkId { get; init; }
    public BlockchainNetwork Network { get; init; } = null!;
    public required string Symbol { get; init; }
    public required string Name { get; init; }
    public required string AssetType { get; init; }
    public short Decimals { get; init; }
    public string? ContractAddress { get; init; }
    public bool IsActive { get; init; }
}

public sealed class Wallet
{
    public Guid WalletId { get; init; } = Guid.CreateVersion7();
    public Guid OwnerUserId { get; init; }
    public short NetworkId { get; init; }
    public BlockchainNetwork Network { get; init; } = null!;
    public required string Label { get; init; }
    public string CustodyType { get; init; } = "NON_CUSTODIAL";
    public string Purpose { get; init; } = "USER";
    public string Status { get; init; } = "ACTIVE";
    public DateTimeOffset CreatedAt { get; init; } = DateTimeOffset.UtcNow;
}
