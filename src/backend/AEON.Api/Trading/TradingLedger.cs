using AEON.Domain;
using AEON.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace AEON.Api;

internal sealed class TradingLedger(AeonDb db)
{
    internal static string ClaimKey(Guid userId) => $"dev-credit:{userId:N}";

    public async Task ClaimAsync(Guid id, CancellationToken ct)
    {
        var key = ClaimKey(id);
        if (await db.Journals.AnyAsync(j => j.IdempotencyKey == key, ct)) return;
        await MoveAsync(null, id, 10m, "DEPOSIT", key, "Начисление учебных ETH", null, null, ct);
    }

    public async Task<Guid> MoveAsync(Guid? sender, Guid? recipient, decimal amount,
        string operation, string key, string description, Guid? deal, string? requestHash, CancellationToken ct)
    {
        const string main = "USER_MAIN", custody = "SYSTEM_CUSTODY", escrow = "SYSTEM_ESCROW";
        const string transit = "SYSTEM_WITHDRAWAL_TRANSIT";
        var (from, to) = operation switch
        {
            "DEPOSIT" => (custody, main),
            "TRANSFER" => (main, main),
            "ESCROW_LOCK" => (main, escrow),
            "ESCROW_RELEASE" or "ESCROW_REFUND" => (escrow, main),
            "WITHDRAWAL_HOLD" => (main, transit),
            "WITHDRAWAL_REVERT" => (transit, main),
            "WITHDRAWAL_SETTLE" => (transit, custody),
            _ => throw new InvalidOperationException("Unsupported journal operation.")
        };
        // A refund remains possible after a user is blocked. New transfers,
        // deposits and holds require an active account at commit time.
        var refund = operation is "ESCROW_REFUND" or "WITHDRAWAL_REVERT";
        foreach (var owner in new[] { sender, recipient }.OfType<Guid>().Distinct().Order())
            await TradingUsers.ObserveAsync(db, owner, ct, requireActive: !refund);
        var source = await AccountAsync(sender, from, ct);
        var target = await AccountAsync(recipient, to, ct);
        var journal = new LedgerJournal
        {
            IdempotencyKey = key, Operation = operation, DealId = deal,
            Description = description, RequestHash = requestHash
        };
        journal.Transfer(source, target, amount);
        db.Journals.Add(journal);
        return journal.JournalId;
    }

    private async Task<LedgerAccount> AccountAsync(Guid? owner, string type, CancellationToken ct)
    {
        if (owner.HasValue != (type == "USER_MAIN"))
            throw new InvalidOperationException("Ledger posting owner does not match the account type.");
        var account = await db.AccountsLedger.SingleOrDefaultAsync(a => a.OwnerUserId == owner &&
            a.AccountType == type && a.AssetId == Sepolia.EtherId, ct);
        if (account is not null) return account;
        account = new LedgerAccount { OwnerUserId = owner, AccountType = type };
        db.AccountsLedger.Add(account);
        return account;
    }
}
