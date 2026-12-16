using AEON.Application;
using AEON.Domain;
using AEON.Infrastructure;
using Fido2NetLib;
using Fido2NetLib.Objects;
using Microsoft.EntityFrameworkCore;

namespace AEON.Api;

public static class PasskeySetup
{
    public static IServiceCollection AddAeonPasskeys(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddScoped<PasskeyService>();
        return services;
    }
}

public sealed class PasskeyService(AeonDb db, IConfiguration config, IWebHostEnvironment env,
    IPasswords passwords, ISecondFactor factor, TimeProvider clock)
{
    public (Fido2 Fido, string Origin) RelyingParty(string? requestedOrigin)
    {
        var allowed = config.GetSection("Passkeys:Origins").Get<string[]>() ??
            (env.IsDevelopment() ? ["http://localhost:5180", "http://127.0.0.1:5180", "http://localhost:5183", "http://localhost:5173", "http://127.0.0.1:5173"] : []);
        if (requestedOrigin is null || !allowed.Contains(requestedOrigin, StringComparer.Ordinal) ||
            !Uri.TryCreate(requestedOrigin, UriKind.Absolute, out var origin) ||
            origin.UserInfo.Length != 0 || origin.GetLeftPart(UriPartial.Authority) != requestedOrigin ||
            (origin.Scheme != "https" && !(env.IsDevelopment() && origin.IsLoopback && origin.Scheme == "http")))
            throw new PasskeyRejectedException("Недопустимый origin passkey.", 400);
        var rpId = config["Passkeys:RpId"] ?? origin.Host;
        if (origin.Host != rpId && !origin.Host.EndsWith("." + rpId, StringComparison.OrdinalIgnoreCase))
            throw new PasskeyRejectedException("Origin не соответствует RP ID.", 400);
        return (new Fido2(new Fido2Configuration
        {
            RPID = rpId, RPName = "AEON", Origins = new HashSet<string>([requestedOrigin]),
            Timeout = 60000, ChallengeSize = 32
        }), requestedOrigin);
    }

    public async Task<AppUser> ConfirmAsync(Guid owner, string password, string? code, CancellationToken ct)
    {
        var user = await db.Users.SingleAsync(u => u.UserId == owner, ct);
        if (user.IsDemo || !await passwords.VerifyAsync(password, user.PasswordHash))
            throw new PasskeyRejectedException("Неверный пароль или учебный профиль.", 400);
        if (user.Status != "ACTIVE" || user.LockedUntil > clock.GetUtcNow() ||
            user.TwoFactorEnabled && !factor.Verify(user, code))
            throw new PasskeyRejectedException("Требуется действующий код 2FA.", 403);
        user.Touch();
        return user;
    }

    public async Task<PasskeyChallenge> ChallengeAsync(Guid id, string kind, Guid? owner,
        string origin, CancellationToken ct)
    {
        var challenge = await db.PasskeyChallenges.SingleOrDefaultAsync(c =>
            c.Id == id && c.Kind == kind && c.UserId == owner && c.Origin == origin, ct);
        if (challenge is null || challenge.UsedAt != null || challenge.ExpiresAt <= clock.GetUtcNow())
            throw new PasskeyRejectedException("Запрос passkey истёк или уже использован.", 400);
        // Persist consumption before signature validation. Invalid responses cannot reuse a challenge.
        challenge.UsedAt = clock.GetUtcNow();
        await db.SaveChangesAsync(ct);
        return challenge;
    }

    public async Task<PasskeyChallenge> SaveAsync(string kind, string options, string origin,
        AppUser? owner, string? label, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        await db.PasskeyChallenges.Where(c => c.ExpiresAt < now).ExecuteDeleteAsync(ct);
        var challenge = new PasskeyChallenge
        {
            Kind = kind, Options = options, Origin = origin, UserId = owner?.UserId,
            SecurityStamp = owner?.SecurityStamp, Label = label, ExpiresAt = now.AddMinutes(5)
        };
        db.PasskeyChallenges.Add(challenge);
        await db.SaveChangesAsync(ct);
        return challenge;
    }
}

public sealed class PasskeyRejectedException(string message, int status = 400) : Exception(message)
{
    public int Status { get; } = status;
}
