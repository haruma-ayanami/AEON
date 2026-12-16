namespace AEON.Domain;

// Test credits are kept separate from observed on-chain address balances.
public sealed class LedgerAccount
{
    public Guid AccountId { get; init; } = Guid.CreateVersion7();
    public Guid? OwnerUserId { get; init; }
    public int AssetId { get; init; } = Sepolia.EtherId;
    public string AccountType { get; init; } = "USER_MAIN";
    public decimal Balance { get; private set; }
    public int Version { get; private set; }
    public DateTimeOffset CreatedAt { get; init; } = DateTimeOffset.UtcNow;
    public DateTimeOffset UpdatedAt { get; private set; } = DateTimeOffset.UtcNow;

    internal LedgerEntry Post(Guid journalId, decimal delta)
    {
        Balance += delta;
        Version++;
        UpdatedAt = DateTimeOffset.UtcNow;
        return new LedgerEntry
        {
            AccountId = AccountId, JournalId = journalId, Amount = delta,
            BalanceAfter = Balance, CreatedAt = UpdatedAt
        };
    }
}

public sealed class LedgerJournal
{
    public Guid JournalId { get; init; } = Guid.CreateVersion7();
    public int AssetId { get; init; } = Sepolia.EtherId;
    public required string IdempotencyKey { get; init; }
    public required string Operation { get; init; }
    public required string Description { get; init; }
    public string? RequestHash { get; init; }
    public Guid? DealId { get; init; }
    public DateTimeOffset CreatedAt { get; init; } = DateTimeOffset.UtcNow;
    public List<LedgerEntry> Entries { get; private set; } = [];

    public void Transfer(LedgerAccount from, LedgerAccount to, decimal amount)
    {
        if (Entries.Count != 0 || from.AccountId == to.AccountId || amount <= 0 ||
            from.AssetId != AssetId || to.AssetId != AssetId)
            throw new InvalidOperationException("Invalid ledger operation.");
        if (from.AccountType != "SYSTEM_CUSTODY" && from.Balance < amount)
            throw new TradeException("Недостаточно доступных ETH.", 409);

        Entries.Add(from.Post(JournalId, -amount));
        Entries.Add(to.Post(JournalId, amount));
    }
}

public sealed class LedgerEntry
{
    public long EntryId { get; init; }
    public Guid JournalId { get; init; }
    public Guid AccountId { get; init; }
    public decimal Amount { get; init; }
    public decimal BalanceAfter { get; init; }
    public DateTimeOffset CreatedAt { get; init; }
}

public sealed class TradeException(string message, int status = 400) : Exception(message)
{
    public int Status { get; } = status;
}
