using AEON.Domain;
using Microsoft.EntityFrameworkCore;
namespace AEON.Infrastructure;
public sealed partial class AeonDb
{
    public DbSet<PasskeyCredential> Passkeys => Set<PasskeyCredential>();
    public DbSet<PasskeyChallenge> PasskeyChallenges => Set<PasskeyChallenge>();
    private static void MapPasskeys(ModelBuilder model)
    {
        var key = model.Entity<PasskeyCredential>();
        key.ToTable("passkey", "identity");
        key.HasKey(k => k.Id);
        key.HasIndex(k => k.CredentialId).IsUnique();
        key.Property(k => k.Version).IsConcurrencyToken();
        key.Property(k => k.Label).HasMaxLength(100);
        key.HasOne<AppUser>().WithMany().HasForeignKey(k => k.UserId).OnDelete(DeleteBehavior.Restrict);
        var challenge = model.Entity<PasskeyChallenge>();
        challenge.ToTable("passkey_challenge", "identity");
        challenge.HasKey(c => c.Id);
        challenge.Property(c => c.UsedAt).IsConcurrencyToken();
        challenge.HasIndex(c => c.ExpiresAt);
        challenge.HasOne<AppUser>().WithMany().HasForeignKey(c => c.UserId).OnDelete(DeleteBehavior.Restrict);
    }
}
