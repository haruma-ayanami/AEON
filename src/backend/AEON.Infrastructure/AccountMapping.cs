using AEON.Domain;
using Microsoft.EntityFrameworkCore;

namespace AEON.Infrastructure;

public sealed partial class AeonDb
{
    public DbSet<Notification> Notifications => Set<Notification>();
    public DbSet<AuditLog> Audit => Set<AuditLog>();
    public DbSet<KycVerification> Verifications => Set<KycVerification>();
    public DbSet<RiskLabel> RiskLabels => Set<RiskLabel>();
    public DbSet<PaymentDetail> PaymentDetails => Set<PaymentDetail>();

    private static void MapAccounts(ModelBuilder model)
    {
        model.Entity<AppUser>().Property(x => x.Role).HasMaxLength(20).HasDefaultValue("USER");
        var notifications = model.Entity<Notification>();
        notifications.ToTable("notification", "notify");
        notifications.HasKey(n => n.NotificationId);
        notifications.HasIndex(n => new { n.UserId, n.CreatedAt });
        notifications.HasIndex(n => n.CreatedAt).HasFilter("emailed_at IS NULL AND attempts < 3");
        notifications.Property(n => n.Attempts).IsConcurrencyToken();
        notifications.HasOne<AppUser>().WithMany().HasForeignKey(n => n.UserId).OnDelete(DeleteBehavior.Restrict);

        var audit = model.Entity<AuditLog>();
        audit.ToTable("audit_log", "system");
        audit.HasKey(x => x.AuditId);
        audit.HasIndex(x => x.ActorId);

        var verification = model.Entity<KycVerification>();
        verification.ToTable("kyc_verification", "identity");
        verification.HasKey(x => x.VerificationId);
        verification.HasOne<AppUser>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Restrict);
        verification.Property(x => x.Status).IsConcurrencyToken();
        verification.HasIndex(x => x.UserId).IsUnique().HasFilter("status = 'PENDING'");
        model.Entity<RiskLabel>().ToTable("address_risk_label", "analytics").HasKey(x => x.Address);

        var payment = model.Entity<PaymentDetail>();
        payment.ToTable("user_payment_detail", "p2p");
        payment.HasKey(p => p.Id);
        payment.HasIndex(p => new { p.UserId, p.Label }).IsUnique();
        payment.HasOne<AppUser>().WithMany().HasForeignKey(p => p.UserId).OnDelete(DeleteBehavior.Restrict);
    }
}
