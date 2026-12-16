using AEON.Domain;
using Microsoft.EntityFrameworkCore;

namespace AEON.Infrastructure;

internal static class ChainMapping
{
    internal static void MapChain(this ModelBuilder model)
    {
        var address = model.Entity<WalletAddress>();
        address.ToTable("wallet_address", "chain");
        address.HasKey(a => a.AddressId);
        address.Property(a => a.Address).HasMaxLength(42);
        address.HasIndex(a => new { a.NetworkId, a.Address }).IsUnique();
        address.HasOne(a => a.Wallet).WithMany()
            .HasForeignKey(a => new { a.WalletId, a.NetworkId })
            .HasPrincipalKey(w => new { w.WalletId, w.NetworkId })
            .OnDelete(DeleteBehavior.Restrict);

        var balance = model.Entity<AddressBalance>();
        balance.ToTable("address_balance", "chain", t =>
            t.HasCheckConstraint("ck_balance_state", "balance >= 0 AND first_block <= block_number"));
        balance.HasKey(b => new { b.AddressId, b.AssetId });
        balance.HasOne<WalletAddress>().WithMany(a => a.Balances)
            .HasForeignKey(b => b.AddressId).OnDelete(DeleteBehavior.Restrict);
        balance.HasOne<Asset>().WithMany().HasForeignKey(b => b.AssetId).OnDelete(DeleteBehavior.Restrict);
        balance.Property(b => b.Balance).HasPrecision(38, 18);
        balance.Property(b => b.BlockNumber).IsConcurrencyToken();

        var tx = model.Entity<ChainTransaction>();
        tx.ToTable("chain_transaction", "chain");
        tx.HasKey(x => x.TxId);
        tx.HasOne<BlockchainNetwork>().WithMany().HasForeignKey(x => x.NetworkId).OnDelete(DeleteBehavior.Restrict);
        tx.HasIndex(x => new { x.NetworkId, x.TxHash }).IsUnique();
        tx.HasIndex(x => new { x.NetworkId, x.BlockNumber });
        tx.Property(x => x.TxHash).HasMaxLength(66);

        var item = model.Entity<ChainTransfer>();
        item.ToTable("chain_transfer", "chain", t =>
            t.HasCheckConstraint("ck_positive_transfer", "amount > 0"));
        item.HasKey(x => x.TransferId);
        item.HasOne(x => x.Transaction).WithMany().HasForeignKey(x => x.TxId).OnDelete(DeleteBehavior.Restrict);
        item.HasOne<Asset>().WithMany().HasForeignKey(x => x.AssetId).OnDelete(DeleteBehavior.Restrict);
        item.HasIndex(x => new { x.TxId, x.Position }).IsUnique();
        item.HasIndex(x => x.FromAddress);
        item.HasIndex(x => x.ToAddress);
        item.Property(x => x.Amount).HasPrecision(38, 18);
    }
}
