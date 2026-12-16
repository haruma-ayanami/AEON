using AEON.Domain;
using Microsoft.EntityFrameworkCore;

namespace AEON.Infrastructure;

public sealed partial class AeonDb
{
    public DbSet<NativeWatchAddress> NativeAddresses => Set<NativeWatchAddress>();
    public DbSet<NativeTransfer> NativeTransfers => Set<NativeTransfer>();

    private static void MapNativeChains(ModelBuilder model)
    {
        var address = model.Entity<NativeWatchAddress>();
        address.ToTable("native_watch_address", "chain");
        address.HasKey(a => a.AddressId);
        address.HasIndex(a => new { a.WalletId, a.Address }).IsUnique();
        address.HasIndex(a => a.UpdatedAt);
        address.Property(a => a.Address).HasMaxLength(100);
        address.Property(a => a.Label).HasMaxLength(100);
        address.Property(a => a.Error).HasMaxLength(40);
        address.Property(a => a.ConfirmedUnits).HasPrecision(38, 0);
        address.Property(a => a.PendingUnits).HasPrecision(38, 0);
        address.Property(a => a.Version).IsConcurrencyToken();
        address.HasOne(a => a.Wallet).WithMany().HasForeignKey(a => new { a.WalletId, a.NetworkId })
            .HasPrincipalKey(w => new { w.WalletId, w.NetworkId }).OnDelete(DeleteBehavior.Restrict);
        var transfer = model.Entity<NativeTransfer>();
        transfer.ToTable("native_transfer", "chain");
        transfer.HasKey(t => t.TransferId);
        transfer.HasIndex(t => new { t.AddressId, t.TxHash }).IsUnique();
        transfer.Property(t => t.TxHash).HasMaxLength(100);
        transfer.Property(t => t.DeltaUnits).HasPrecision(38, 0);
        transfer.HasOne<NativeWatchAddress>().WithMany().HasForeignKey(t => t.AddressId).OnDelete(DeleteBehavior.Restrict);
    }
}
