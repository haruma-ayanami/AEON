using System.Net;

namespace AEON.Domain;

public sealed class AppUser
{
    public Guid UserId { get; init; } = Guid.CreateVersion7();
    public required string Email { get; init; }
    public required string Nickname { get; set; }
    public required string PasswordHash { get; set; }
    public string Role { get; set; } = "USER";
    public bool IsDemo { get; init; }
    public DateTimeOffset? EmailAlertsSince { get; set; }
    public DateTimeOffset? TermsAcceptedAt { get; init; }
    public string? TermsVersion { get; init; }
    public short KycLevel { get; set; }
    public string? TotpSecret { get; set; }
    public string[] RecoveryCodeHashes { get; set; } = [];
    public long LastTotpStep { get; set; }
    public bool TwoFactorEnabled => TotpSecret is not null;
    public Guid SecurityStamp { get; set; } = Guid.NewGuid();
    public string? BlockedReason { get; private set; }
    public string Status { get; private set; } = "PENDING_VERIFICATION";
    public DateTimeOffset CreatedAt { get; init; } = DateTimeOffset.UtcNow;
    public DateTimeOffset UpdatedAt { get; private set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? EmailVerifiedAt { get; private set; }
    public DateTimeOffset? LastLoginAt { get; private set; }
    public DateTimeOffset? LockedUntil { get; private set; }
    public short FailedLoginCount { get; private set; }
    public int Version { get; private set; }

    public void Touch(bool invalidateSessions = false)
    {
        UpdatedAt = DateTimeOffset.UtcNow;
        if (invalidateSessions) SecurityStamp = Guid.NewGuid();
        Version++;
    }

    public void SetBlocked(string? reason)
    {
        Status = reason is null ? "ACTIVE" : "BLOCKED";
        BlockedReason = reason;
        Touch(true);
    }

    public bool Confirm(DateTimeOffset now)
    {
        if (Status != "PENDING_VERIFICATION") return false;
        Status = "ACTIVE";
        UpdatedAt = now;
        EmailVerifiedAt = now;
        Version++;
        return true;
    }

    public bool RecordLogin(bool valid, DateTimeOffset now)
    {
        if (Status != "ACTIVE" || LockedUntil > now) return false;
        UpdatedAt = now;
        Version++;
        if (valid)
        {
            LastLoginAt = now;
            LockedUntil = null;
            FailedLoginCount = 0;
        }
        else if (++FailedLoginCount >= 5)
        {
            LockedUntil = now.AddMinutes(15);
            FailedLoginCount = 0;
        }
        return valid;
    }
}

public sealed class UserSession
{
    public Guid SessionId { get; init; } = Guid.CreateVersion7();
    public Guid UserId { get; init; }
    public Guid SecurityStamp { get; init; }
    public AppUser User { get; init; } = null!;
    public required string RefreshTokenHash { get; init; }
    public required IPAddress IpAddress { get; init; }
    public DateTimeOffset CreatedAt { get; init; }
    public DateTimeOffset LastActivityAt { get; init; }
    public DateTimeOffset ExpiresAt { get; init; }
    public DateTimeOffset? RevokedAt { get; private set; }
    public string? RevokeReason { get; private set; }

    public void Revoke(string reason, DateTimeOffset now)
    {
        RevokedAt = now;
        RevokeReason = reason;
    }
}
