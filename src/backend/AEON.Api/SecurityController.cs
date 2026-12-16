using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using System.Security.Cryptography;
using AEON.Application;
using AEON.Contracts;
using AEON.Domain;
using AEON.Infrastructure;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;

namespace AEON.Api;

public record EmailRequest([Required, SingleEmail, MaxLength(254)] string Email);
public record ResetRequest([Required, MaxLength(1024)] string Token,
    [Required, StringLength(128, MinimumLength = 12)] string Password, [MaxLength(24)] string? Code);
public record SecurityRequest([Required, MaxLength(128)] string Password,
    [MaxLength(24)] string? Code, [MaxLength(1024)] string? Token,
    [StringLength(128, MinimumLength = 12)] string? NewPassword);

[Authorize, ApiController, Route("api/v1/security")]
[EnableRateLimiting("auth"), ResponseCache(NoStore = true)]
public sealed class SecurityController(AeonDb db, IDataProtectionProvider protection,
    IPasswords passwords, SecondFactor factor) : ControllerBase
{
    private Guid Owner => Guid.Parse(User.FindFirstValue("sub")!);
    private Guid Current => Guid.Parse(User.FindFirstValue("sid")!);
    private ITimeLimitedDataProtector Recovery =>
        protection.CreateProtector("AEON.Recovery.v1").ToTimeLimitedDataProtector();

    [AllowAnonymous, HttpPost("recover")]
    public async Task<IActionResult> Recover(EmailRequest request, CancellationToken ct)
    {
        var user = await db.Users.SingleOrDefaultAsync(u =>
            u.Email == request.Email && u.Status == "ACTIVE" && !u.IsDemo, ct);
        if (user is not null)
        {
            var token = Recovery.Protect($"{user.UserId}:{user.SecurityStamp}", TimeSpan.FromMinutes(30));
            var sender = HttpContext.RequestServices.GetRequiredService<Confirmation>();
            await sender.DeliverAsync(user, token, "восстановление пароля", ct);
        }
        return Accepted();
    }

    [AllowAnonymous, HttpPost("reset")]
    public async Task<IActionResult> Reset(ResetRequest request, CancellationToken ct)
    {
        string payload;
        try { payload = Recovery.Unprotect(request.Token); }
        catch (Exception ex) when (ex is CryptographicException or FormatException) { return BadRequest(); }
        var parts = payload.Split(':');
        var id = Guid.Parse(parts[0]);
        var user = await db.Users.SingleOrDefaultAsync(u => u.UserId == id && u.Status == "ACTIVE" && !u.IsDemo, ct);
        if (user is null || user.SecurityStamp.ToString() != parts[1] ||
            (user.TwoFactorEnabled && !factor.Verify(user, request.Code))) return BadRequest();
        user.PasswordHash = await passwords.HashAsync(request.Password);
        return await ChangedAsync(user, "PASSWORD_RESET", "Пароль восстановлен", ct);
    }

    [HttpGet("sessions")]
    public async Task<IActionResult> Sessions(CancellationToken ct)
    {
        var now = DateTimeOffset.UtcNow;
        return Ok(await db.Sessions.Where(x => x.UserId == Owner && x.RevokedAt == null &&
            x.SecurityStamp == x.User.SecurityStamp && x.ExpiresAt > now)
            .OrderByDescending(x => x.CreatedAt)
            .Select(x => new { x.SessionId, x.CreatedAt, x.ExpiresAt, IpAddress = x.IpAddress.ToString(), Current = x.SessionId == Current })
            .ToArrayAsync(ct));
    }

    [HttpDelete("sessions/{id:guid}")]
    public async Task<IActionResult> EndSession(Guid id, CancellationToken ct)
    {
        var session = await db.Sessions.SingleOrDefaultAsync(s =>
            s.UserId == Owner && s.SessionId == id && s.RevokedAt == null, ct);
        if (session is null) return NotFound();
        session.Revoke("LOGOUT", DateTimeOffset.UtcNow);
        db.Audit.Add(new AuditLog { ActorId = Owner, Action = "REVOKE_SESSION", ResourceId = id });
        await db.SaveChangesAsync(ct);
        return NoContent();
    }

    [HttpPost("{operation:regex(^(password|setup|enable|disable|backup)$)}")]
    public async Task<IActionResult> UpdateSecurity(string operation, SecurityRequest request, CancellationToken ct)
    {
        var user = await db.Users.SingleAsync(u => u.UserId == Owner, ct);
        if (user.IsDemo || !await passwords.VerifyAsync(request.Password, user.PasswordHash))
            return Problem(statusCode: 400, title: "Неверный пароль или учебный профиль.");
        if (operation == "setup" && !user.TwoFactorEnabled)
        {
            var setup = factor.Prepare(user);
            return Ok(new { setup.Secret, setup.Token,
                Uri = $"otpauth://totp/AEON:{Uri.EscapeDataString(user.Email)}?secret={setup.Secret}&issuer=AEON" });
        }
        if (operation == "enable" && !user.TwoFactorEnabled && request.Token != null && request.Code != null)
        {
            try
            {
                if (!factor.Enable(user, request.Token, request.Code)) return BadRequest();
            }
            catch (Exception e) when (e is CryptographicException or FormatException) { return BadRequest(); }
            return await BackupChangedAsync(user, "MFA_ENABLED", "Двухфакторная защита включена", ct);
        }
        if (user.TwoFactorEnabled && !factor.Verify(user, request.Code)) return BadRequest();
        if (operation == "backup" && user.TwoFactorEnabled)
            return await BackupChangedAsync(user, "MFA_BACKUP_REPLACED", "Резервные коды обновлены", ct);
        if (operation == "disable" && user.TwoFactorEnabled)
        {
            user.TotpSecret = null;
            user.LastTotpStep = 0;
            user.RecoveryCodeHashes = [];
            return await ChangedAsync(user, "MFA_DISABLED", "Двухфакторная защита отключена", ct);
        }
        if (operation == "password" && !string.IsNullOrWhiteSpace(request.NewPassword))
        {
            user.PasswordHash = await passwords.HashAsync(request.NewPassword);
            return await ChangedAsync(user, "PASSWORD_CHANGED", "Пароль изменён", ct);
        }
        return BadRequest();
    }

    private async Task<IActionResult> BackupChangedAsync(AppUser user, string action, string title, CancellationToken ct)
    {
        var codes = factor.GenerateRecoveryCodes(user);
        await ChangedAsync(user, action, title, ct);
        return Ok(new { RecoveryCodes = codes });
    }

    private async Task<IActionResult> ChangedAsync(AppUser user, string action, string title, CancellationToken ct)
    {
        user.Touch(true);
        db.Audit.Add(new AuditLog { ActorId = user.UserId, Action = action });
        db.Notifications.Add(new Notification { UserId = user.UserId, Kind = "SECURITY",
            Title = title, Body = "Все предыдущие сеансы завершены." });
        await db.SaveChangesAsync(ct);
        return NoContent();
    }
}
