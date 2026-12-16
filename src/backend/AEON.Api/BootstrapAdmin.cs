using System.Net.Mail;
using AEON.Application;
using AEON.Domain;
using AEON.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace AEON.Api;

internal static class BootstrapAdmin
{
    internal static async Task CreateAsync(IServiceProvider provider)
    {
        await using var scope = provider.CreateAsyncScope();
        var config = scope.ServiceProvider.GetRequiredService<IConfiguration>();
        var email = config["BootstrapAdmin:Email"]?.Trim().ToLowerInvariant();
        var password = config["BootstrapAdmin:Password"];
        if (email is null || !MailAddress.TryCreate(email, out var address) || address.Address != email ||
            email.Any(char.IsControl) || email.Length > 254 || password?.Length is not (>= 16 and <= 128))
            throw new InvalidOperationException("Set BootstrapAdmin__Email and BootstrapAdmin__Password (16–128 characters).");
        var db = scope.ServiceProvider.GetRequiredService<AeonDb>();
        if ((await db.Database.GetPendingMigrationsAsync()).Any())
            throw new InvalidOperationException("Apply migrations first.");
        await using var tx = await db.Database.BeginTransactionAsync();
        await db.Database.ExecuteSqlRawAsync("SELECT pg_advisory_xact_lock(705631241)");
        if (await db.Users.AnyAsync(u => u.Role == "ADMIN"))
            throw new InvalidOperationException("An administrator already exists. Use the existing administrator to assign roles.");
        if (await db.Users.AnyAsync(u => u.Email == email))
            throw new InvalidOperationException("This email is already registered. Use a new bootstrap administrator email.");
        var user = new AppUser { Email = email, Nickname = "admin_" + Guid.NewGuid().ToString("N")[..12],
            Role = "ADMIN", PasswordHash = await scope.ServiceProvider.GetRequiredService<IPasswords>().HashAsync(password) };
        user.Confirm(DateTimeOffset.UtcNow);
        db.Users.Add(user);
        db.Audit.Add(new AuditLog { ActorId = user.UserId, Action = "BOOTSTRAP_ADMIN" });
        await db.SaveChangesAsync();
        await tx.CommitAsync();
        Console.WriteLine("Initial administrator created. Enable two-factor authentication after signing in.");
    }
}
