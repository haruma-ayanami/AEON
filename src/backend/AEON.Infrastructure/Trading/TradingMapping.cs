using AEON.Domain;
using Microsoft.EntityFrameworkCore;

namespace AEON.Infrastructure;

public sealed partial class AeonDb
{
    public DbSet<LedgerAccount> AccountsLedger => Set<LedgerAccount>();
    public DbSet<LedgerJournal> Journals => Set<LedgerJournal>();
    public DbSet<LedgerEntry> Entries => Set<LedgerEntry>();
    public DbSet<Offer> Offers => Set<Offer>();
    public DbSet<Deal> Deals => Set<Deal>();
    public DbSet<Escrow> Escrows => Set<Escrow>();
    public DbSet<DealStatusHistory> DealHistory => Set<DealStatusHistory>();
    public DbSet<ChatMessage> ChatMessages => Set<ChatMessage>();
    public DbSet<Dispute> Disputes => Set<Dispute>();
    public DbSet<DealFeedback> Feedback => Set<DealFeedback>();
    public DbSet<WithdrawalWhitelist> Whitelist => Set<WithdrawalWhitelist>();
    public DbSet<Withdrawal> Withdrawals => Set<Withdrawal>();
    public DbSet<PracticeDeposit> Deposits => Set<PracticeDeposit>();

    private static void MapTrading(ModelBuilder model)
    {
        var account = model.Entity<LedgerAccount>();
        account.ToTable("ledger_account", "funds", t =>
        {
            t.HasCheckConstraint("ck_account_owner", "(account_type = 'USER_MAIN') = (owner_user_id IS NOT NULL)");
            t.HasCheckConstraint("ck_balance_nonnegative", "account_type = 'SYSTEM_CUSTODY' OR balance >= 0");
        });
        account.HasKey(x => x.AccountId);
        account.HasOne<AppUser>().WithMany().HasForeignKey(x => x.OwnerUserId).OnDelete(DeleteBehavior.Restrict);
        account.HasOne<Asset>().WithMany().HasForeignKey(x => x.AssetId).OnDelete(DeleteBehavior.Restrict);
        account.HasIndex(x => new { x.OwnerUserId, x.AssetId, x.AccountType }).IsUnique().AreNullsDistinct(false);
        account.Property(x => x.Version).IsConcurrencyToken();
        account.Property(x => x.Balance).HasPrecision(38, 18);

        var journal = model.Entity<LedgerJournal>();
        journal.ToTable("ledger_journal", "funds");
        journal.HasKey(x => x.JournalId);
        journal.HasOne<Asset>().WithMany().HasForeignKey(x => x.AssetId).OnDelete(DeleteBehavior.Restrict);
        journal.HasOne<Deal>().WithMany().HasForeignKey(x => x.DealId).OnDelete(DeleteBehavior.Restrict);
        journal.HasIndex(x => x.IdempotencyKey).IsUnique();

        var entry = model.Entity<LedgerEntry>();
        entry.ToTable("ledger_entry", "funds", t => t.HasCheckConstraint("ck_nonzero_entry", "amount <> 0"));
        entry.HasKey(x => x.EntryId);
        entry.Property(x => x.Amount).HasPrecision(38, 18);
        entry.Property(x => x.BalanceAfter).HasPrecision(38, 18);
        entry.HasOne<LedgerAccount>().WithMany().HasForeignKey(x => x.AccountId).OnDelete(DeleteBehavior.Restrict);
        entry.HasOne<LedgerJournal>().WithMany(x => x.Entries).HasForeignKey(x => x.JournalId).OnDelete(DeleteBehavior.Restrict);
        entry.HasIndex(x => new { x.AccountId, x.CreatedAt });
        entry.HasIndex(x => new { x.JournalId, x.AccountId }).IsUnique();

        var offer = model.Entity<Offer>();
        offer.ToTable("offer", "p2p", t =>
        {
            t.HasCheckConstraint("ck_offer_limit", "min_order_fiat > 0 AND max_order_fiat >= min_order_fiat AND payment_window_min BETWEEN 15 AND 60");
            t.HasCheckConstraint("ck_offer_inventory", "price > 0 AND total_amount > 0 AND available_amount BETWEEN 0 AND total_amount");
            t.HasCheckConstraint("ck_offer_side", "side IN ('BUY','SELL') AND (side <> 'SELL' OR encrypted_details IS NOT NULL)");
            t.HasCheckConstraint("ck_offer_status", "status IN ('ACTIVE','PAUSED','BLOCKED','CLOSED')");
        });
        offer.HasKey(x => x.OfferId);
        offer.HasOne<AppUser>().WithMany().HasForeignKey(x => x.OwnerId).OnDelete(DeleteBehavior.Restrict);
        offer.HasOne<Asset>().WithMany().HasForeignKey(x => x.AssetId).OnDelete(DeleteBehavior.Restrict);
        offer.HasIndex(x => new { x.OwnerId, x.RequestId }).IsUnique();
        offer.HasIndex(x => new { x.Status, x.Side, x.Price });
        offer.Property(x => x.Version).IsConcurrencyToken();
        offer.Property(x => x.Price).HasPrecision(38, 18);
        offer.Property(x => x.TotalAmount).HasPrecision(38, 18);
        offer.Property(x => x.AvailableAmount).HasPrecision(38, 18);
        offer.Property(x => x.MinOrderFiat).HasPrecision(24, 4);
        offer.Property(x => x.MaxOrderFiat).HasPrecision(24, 4);

        var deal = model.Entity<Deal>();
        deal.ToTable("deal", "p2p", t =>
        {
            t.HasCheckConstraint("ck_deal_parties", "buyer_id <> seller_id AND taker_id IN (buyer_id, seller_id)");
            t.HasCheckConstraint("ck_deal_amount", "amount > 0 AND price > 0 AND fiat_amount > 0");
            t.HasCheckConstraint("ck_deal_state", "status IN ('ESCROW_LOCKED','PAYMENT_SENT','DISPUTE','COMPLETED','CANCELLED') AND (status = 'COMPLETED') = (completed_at IS NOT NULL) AND (status = 'CANCELLED') = (cancel_reason IS NOT NULL)");
        });
        deal.HasKey(x => x.DealId);
        deal.Property(x => x.DealNumber).UseIdentityAlwaysColumn();
        deal.HasIndex(x => x.DealNumber).IsUnique();
        deal.HasIndex(x => new { x.TakerId, x.RequestId }).IsUnique();
        deal.HasIndex(x => new { x.Status, x.PaymentDeadlineAt });
        deal.HasOne<Offer>().WithMany().HasForeignKey(x => x.OfferId).OnDelete(DeleteBehavior.Restrict);
        deal.HasOne<AppUser>().WithMany().HasForeignKey(x => x.SellerId).OnDelete(DeleteBehavior.Restrict);
        deal.HasOne<AppUser>().WithMany().HasForeignKey(x => x.BuyerId).OnDelete(DeleteBehavior.Restrict);
        deal.Property(x => x.Version).IsConcurrencyToken();
        deal.Property(x => x.Amount).HasPrecision(38, 18);
        deal.Property(x => x.Price).HasPrecision(38, 18);
        deal.Property(x => x.FiatAmount).HasPrecision(24, 4);

        var escrow = model.Entity<Escrow>();
        escrow.ToTable("escrow", "p2p", t => t.HasCheckConstraint("ck_escrow_state",
            "amount > 0 AND status IN ('LOCKED','RELEASED','REFUNDED') AND (status = 'LOCKED') = (settle_journal_id IS NULL)"));
        escrow.HasKey(x => x.EscrowId);
        escrow.HasOne<Deal>().WithOne().HasForeignKey<Escrow>(x => x.DealId).OnDelete(DeleteBehavior.Restrict);
        escrow.HasOne<LedgerJournal>().WithOne().HasForeignKey<Escrow>(x => x.LockJournalId).OnDelete(DeleteBehavior.Restrict);
        escrow.HasOne<LedgerJournal>().WithOne().HasForeignKey<Escrow>(x => x.SettleJournalId).OnDelete(DeleteBehavior.Restrict);
        escrow.Property(x => x.Amount).HasPrecision(38, 18);
        escrow.Property(x => x.Status).IsConcurrencyToken();

        var history = model.Entity<DealStatusHistory>();
        history.ToTable("deal_status_history", "p2p");
        history.HasKey(x => x.HistoryId);
        history.HasOne<Deal>().WithMany().HasForeignKey(x => x.DealId).OnDelete(DeleteBehavior.Restrict);
        history.HasOne<AppUser>().WithMany().HasForeignKey(x => x.ActorUserId).OnDelete(DeleteBehavior.Restrict);

        var chat = model.Entity<ChatMessage>();
        chat.ToTable("chat_message", "p2p");
        chat.HasKey(x => x.MessageId);
        chat.HasIndex(x => new { x.DealId, x.CreatedAt });
        chat.HasIndex(x => new { x.DealId, x.SenderId, x.RequestId }).IsUnique();
        chat.HasOne<Deal>().WithMany().HasForeignKey(x => x.DealId).OnDelete(DeleteBehavior.Restrict);
        chat.HasOne<AppUser>().WithMany().HasForeignKey(x => x.SenderId).OnDelete(DeleteBehavior.Restrict);

        var dispute = model.Entity<Dispute>();
        dispute.ToTable("dispute", "p2p", t => t.HasCheckConstraint("ck_dispute_state",
            "(status = 'RESOLVED') = (resolution IS NOT NULL AND resolved_at IS NOT NULL)"));
        dispute.HasKey(x => x.DisputeId);
        dispute.HasOne<Deal>().WithOne().HasForeignKey<Dispute>(x => x.DealId).OnDelete(DeleteBehavior.Restrict);
        dispute.HasOne<AppUser>().WithMany().HasForeignKey(x => x.OpenedBy).OnDelete(DeleteBehavior.Restrict);
        dispute.HasOne<AppUser>().WithMany().HasForeignKey(x => x.ArbiterId).OnDelete(DeleteBehavior.Restrict);

        var feedback = model.Entity<DealFeedback>();
        feedback.ToTable("deal_feedback", "p2p", t => t.HasCheckConstraint("ck_feedback_sides",
            "author_id <> recipient_id AND rating IN ('POSITIVE','NEGATIVE')"));
        feedback.HasKey(x => x.FeedbackId);
        feedback.HasIndex(x => new { x.DealId, x.AuthorId }).IsUnique();
        feedback.HasOne<Deal>().WithMany().HasForeignKey(x => x.DealId).OnDelete(DeleteBehavior.Restrict);
        feedback.HasOne<AppUser>().WithMany().HasForeignKey(x => x.AuthorId).OnDelete(DeleteBehavior.Restrict);
        feedback.HasOne<AppUser>().WithMany().HasForeignKey(x => x.RecipientId).OnDelete(DeleteBehavior.Restrict);

        var addresses = model.Entity<WithdrawalWhitelist>();
        addresses.ToTable("withdrawal_whitelist", "funds");
        addresses.HasKey(x => x.WhitelistId);
        addresses.Property(x => x.Version).IsConcurrencyToken();
        addresses.HasOne<AppUser>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Restrict);
        addresses.HasOne<BlockchainNetwork>().WithMany().HasForeignKey(x => x.NetworkId).OnDelete(DeleteBehavior.Restrict);
        addresses.HasIndex(x => new { x.UserId, x.NetworkId, x.Address }).IsUnique();

        var withdrawal = model.Entity<Withdrawal>();
        withdrawal.ToTable("withdrawal", "funds", t =>
        {
            t.HasCheckConstraint("ck_withdrawal_amount", "amount > 0");
            t.HasCheckConstraint("ck_withdrawal_state", "status IN ('PENDING','APPROVED','REJECTED','CANCELLED') AND (status = 'PENDING') = (settle_journal_id IS NULL) AND (status = 'PENDING') = (reviewed_at IS NULL)");
            t.HasCheckConstraint("ck_withdrawal_approver", "status <> 'APPROVED' OR (reviewed_by IS NOT NULL AND reviewed_by <> user_id)");
        });
        withdrawal.HasKey(x => x.WithdrawalId);
        withdrawal.HasIndex(x => new { x.UserId, x.RequestId }).IsUnique();
        withdrawal.HasIndex(x => new { x.Status, x.CreatedAt });
        withdrawal.Property(x => x.Status).IsConcurrencyToken();
        withdrawal.Property(x => x.Amount).HasPrecision(38, 18);
        withdrawal.HasOne<WithdrawalWhitelist>().WithMany().HasForeignKey(x => new { x.WhitelistId, x.UserId })
            .HasPrincipalKey(x => new { x.WhitelistId, x.UserId }).OnDelete(DeleteBehavior.Restrict);
        withdrawal.HasOne<AppUser>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Restrict);
        withdrawal.HasOne<AppUser>().WithMany().HasForeignKey(x => x.ReviewedBy).OnDelete(DeleteBehavior.Restrict);
        withdrawal.HasOne<Asset>().WithMany().HasForeignKey(x => x.AssetId).OnDelete(DeleteBehavior.Restrict);
        withdrawal.HasOne<LedgerJournal>().WithOne().HasForeignKey<Withdrawal>(x => x.HoldJournalId).OnDelete(DeleteBehavior.Restrict);
        withdrawal.HasOne<LedgerJournal>().WithOne().HasForeignKey<Withdrawal>(x => x.SettleJournalId).OnDelete(DeleteBehavior.Restrict);

        var deposit = model.Entity<PracticeDeposit>();
        deposit.ToTable("practice_deposit", "funds", t =>
        {
            t.HasCheckConstraint("ck_dev_deposit_amount", "amount > 0 AND amount <= 10 AND amount = round(amount, 8)");
            t.HasCheckConstraint("ck_dev_deposit_status",
                "status IN ('PENDING','APPROVED','REJECTED','CANCELLED') AND (status = 'APPROVED') = (journal_id IS NOT NULL) " +
                "AND (status = 'PENDING') = (reviewed_at IS NULL) AND (status = 'PENDING') = (reviewed_by IS NULL)");
            t.HasCheckConstraint("ck_dev_deposit_actor",
                "status = 'PENDING' OR (status = 'CANCELLED') = (reviewed_by = user_id)");
        });
        deposit.HasKey(x => x.DepositId);
        deposit.HasIndex(x => new { x.UserId, x.RequestId }).IsUnique();
        deposit.HasIndex(x => x.UserId).IsUnique().HasFilter("status = 'PENDING'");
        deposit.HasIndex(x => new { x.Status, x.CreatedAt });
        deposit.Property(x => x.Amount).HasPrecision(38, 18);
        deposit.Property(x => x.Status).IsConcurrencyToken();
        deposit.Property(x => x.Reason).HasMaxLength(500);
        deposit.HasOne<AppUser>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Restrict);
        deposit.HasOne<AppUser>().WithMany().HasForeignKey(x => x.ReviewedBy).OnDelete(DeleteBehavior.Restrict);
        deposit.HasOne<LedgerJournal>().WithOne().HasForeignKey<PracticeDeposit>(x => x.JournalId).OnDelete(DeleteBehavior.Restrict);
    }
}
