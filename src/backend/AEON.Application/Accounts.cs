using System.Net;
using System.Security.Cryptography;
using System.Text;
using AEON.Contracts;
using AEON.Domain;
using Microsoft.EntityFrameworkCore;

namespace AEON.Application;

public interface IAeonDb
{
    DbSet<AppUser> Users { get; }
    DbSet<UserSession> Sessions { get; }
    DbSet<Notification> Notifications { get; }
    DbSet<AuditLog> Audit { get; }
    DbSet<BlockchainNetwork> Networks { get; }
    DbSet<Asset> Assets { get; }
    DbSet<Wallet> Wallets { get; }
    DbSet<WalletAddress> Addresses { get; }
    DbSet<ChainTransfer> Transfers { get; }
    Task<int> SaveChangesAsync(CancellationToken ct);
}

public interface IPasswords
{
    Task<string> HashAsync(string password);
    Task<bool> VerifyAsync(string password, string? hash);
}

public interface IAccessTokens
{
    string Create(Guid userId, Guid sessionId, string role, bool demo, DateTimeOffset expiresAt);
}

public interface ISecondFactor
{
    bool Verify(AppUser user, string? code);
}

public sealed class CodeRequiredException : Exception;

public interface IConfirmation
{
    Task SendAsync(AppUser user, CancellationToken ct);
    Guid? Read(string token);
}

public sealed class Accounts(IAeonDb db, IPasswords passwords, IConfirmation confirmation,
    IAccessTokens tokens, TimeProvider clock, ISecondFactor factor)
{
    public async Task RegisterAsync(RegisterRequest request, CancellationToken ct)
    {
        var user = new AppUser
        {
            Email = request.Email.Trim().ToLowerInvariant(),
            Nickname = request.Nickname,
            TermsVersion = "1.0", TermsAcceptedAt = clock.GetUtcNow(),
            PasswordHash = await passwords.HashAsync(request.Password)
        };
        db.Users.Add(user);
        await db.SaveChangesAsync(ct);
        await confirmation.SendAsync(user, ct);
    }

    public async Task ResendAsync(LoginRequest request, CancellationToken ct)
    {
        var user = await FindUserAsync(request.Email, ct);
        if (await passwords.VerifyAsync(request.Password, user?.PasswordHash)
            && user?.Status == "PENDING_VERIFICATION")
            await confirmation.SendAsync(user, ct);
    }

    public async Task<bool> ConfirmAsync(string token, CancellationToken ct)
    {
        if (confirmation.Read(token) is not Guid id) return false;
        var user = await db.Users.SingleOrDefaultAsync(u => u.UserId == id, ct);
        if (user?.Confirm(clock.GetUtcNow()) != true) return false;
        await db.SaveChangesAsync(ct);
        return true;
    }

    private Task<AppUser?> FindUserAsync(string email, CancellationToken ct)
    {
        var normalized = email.Trim().ToLowerInvariant();
        return db.Users.SingleOrDefaultAsync(u => u.Email == normalized, ct);
    }

    public async Task<TokenPair?> LoginAsync(LoginRequest request, IPAddress ip, CancellationToken ct)
    {
        var user = await FindUserAsync(request.Email, ct);
        var valid = await passwords.VerifyAsync(request.Password, user?.PasswordHash);
        var now = clock.GetUtcNow();
        if (user is null) return null;
        if (valid && user.TwoFactorEnabled && user.Status == "ACTIVE" && !(user.LockedUntil > now))
        {
            if (string.IsNullOrEmpty(request.Code)) throw new CodeRequiredException();
            valid = factor.Verify(user, request.Code);
        }
        if (!user.RecordLogin(valid, now))
        {
            await db.SaveChangesAsync(ct);
            return null;
        }
        return await StartAsync(user, ip, ct);
    }

    public Task<TokenPair> StartAsync(AppUser user, IPAddress ip, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        db.Audit.Add(new AuditLog { ActorId = user.UserId, Action = "LOGIN" });
        db.Notifications.Add(new Notification { UserId = user.UserId, Kind = "SECURITY",
            Title = "Вход в аккаунт", Body = $"Установлено соединение с {ip}" });
        return IssueAsync(user, ip, now, now.AddDays(14), ct);
    }

    public async Task<TokenPair?> RefreshAsync(string token, IPAddress ip, CancellationToken ct)
    {
        var hash = Digest(token);
        var now = clock.GetUtcNow();
        var old = await ActiveSessions(now).Include(s => s.User).SingleOrDefaultAsync(s => s.RefreshTokenHash == hash, ct);
        if (old is null) return null;

        // Both changes commit together. RevokedAt is a concurrency token.
        old.Revoke("ROTATED", now);
        return await IssueAsync(old.User, ip, now, old.ExpiresAt, ct);
    }

    private async Task<TokenPair> IssueAsync(AppUser user, IPAddress ip, DateTimeOffset now,
        DateTimeOffset deadline, CancellationToken ct)
    {
        var refresh = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        var session = new UserSession
        {
            UserId = user.UserId, IpAddress = ip, RefreshTokenHash = Digest(refresh), SecurityStamp = user.SecurityStamp,
            CreatedAt = now, LastActivityAt = now, ExpiresAt = deadline
        };
        db.Sessions.Add(session);
        var expires = now.AddMinutes(10) < deadline ? now.AddMinutes(10) : deadline;
        var access = tokens.Create(user.UserId, session.SessionId, user.Role, user.IsDemo, expires);
        await db.SaveChangesAsync(ct);
        return new TokenPair(access, expires, refresh, deadline);
    }

    public async Task LogoutAsync(Guid userId, Guid sessionId, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        var session = await ActiveSessions(now)
            .SingleOrDefaultAsync(s => s.SessionId == sessionId && s.UserId == userId, ct);
        if (session is null) return;
        session.Revoke("LOGOUT", now);
        await db.SaveChangesAsync(ct);
    }

    private IQueryable<UserSession> ActiveSessions(DateTimeOffset now) =>
        db.Sessions.Where(s => s.RevokedAt == null && s.ExpiresAt > now && s.User.Status == "ACTIVE" &&
            s.SecurityStamp == s.User.SecurityStamp);

    public Task<bool> IsActiveAsync(Guid userId, Guid sessionId, CancellationToken ct) =>
        ActiveSessions(clock.GetUtcNow()).AnyAsync(s => s.UserId == userId && s.SessionId == sessionId, ct);

    public Task<Profile> ProfileAsync(Guid id, CancellationToken ct) =>
        db.Users.Where(u => u.UserId == id)
            .Select(u => new Profile(u.UserId, u.Email, u.Nickname, u.CreatedAt, u.Role,
                u.TotpSecret != null, u.KycLevel, db.Notifications.Count(n => n.UserId == id && n.ReadAt == null),
                u.IsDemo)).SingleAsync(ct);

    private static string Digest(string token) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
}
