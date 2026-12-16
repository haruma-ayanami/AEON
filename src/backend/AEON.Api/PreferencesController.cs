using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using AEON.Domain;
using AEON.Infrastructure;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace AEON.Api;

public record PaymentRequest([Required, RegularExpression("SBP|BANK_CARD|CASH")] string Method,
    [Required, MaxLength(64)] string Label, [Required, MaxLength(500)] string Details);
public record AlertPreference(bool Enabled);

[Authorize, ApiController, Route("api/v1"), ResponseCache(NoStore = true)]
public sealed class PreferencesController(AeonDb db, IDataProtectionProvider protection, IConfiguration config) : ControllerBase
{
    private Guid Owner => Guid.Parse(User.FindFirstValue("sub")!);
    private IDataProtector PaymentKey => protection.CreateProtector("AEON.Payments.v1", Owner.ToString());
    private bool CanMail => !User.HasClaim("demo", "true") && !string.IsNullOrWhiteSpace(config["Smtp:Host"]);

    [HttpGet("payment-details")]
    public async Task<IActionResult> All(CancellationToken ct)
    {
        var items = await db.PaymentDetails.Where(x => x.UserId == Owner).OrderBy(x => x.Label).ToArrayAsync(ct);
        return Ok(items.Select(x => new { x.Id, x.Method, x.Label, Details = PaymentKey.Unprotect(x.ProtectedData) }));
    }

    [HttpPost("payment-details")]
    public async Task<IActionResult> Add(PaymentRequest request, CancellationToken ct)
    {
        var item = new PaymentDetail { UserId = Owner, Method = request.Method,
            Label = request.Label.Trim(), ProtectedData = PaymentKey.Protect(request.Details.Trim()) };
        db.PaymentDetails.Add(item);
        db.Audit.Add(new AuditLog { ActorId = Owner, Action = "PAYMENT_DETAIL_ADDED", ResourceId = item.Id });
        await db.SaveChangesAsync(ct);
        return Ok(new { item.Id });
    }

    [HttpDelete("payment-details/{id:guid}")]
    public async Task<IActionResult> Remove(Guid id, CancellationToken ct)
    {
        var item = await db.PaymentDetails.SingleOrDefaultAsync(x => x.Id == id && x.UserId == Owner, ct);
        if (item is null) return NotFound();
        db.PaymentDetails.Remove(item);
        db.Audit.Add(new AuditLog { ActorId = Owner, Action = "PAYMENT_DETAIL_REMOVED", ResourceId = id });
        await db.SaveChangesAsync(ct);
        return NoContent();
    }

    [HttpGet("preferences")]
    public async Task<IActionResult> Preferences(CancellationToken ct)
    {
        var user = await db.Users.AsNoTracking().SingleAsync(x => x.UserId == Owner, ct);
        return Ok(new { user.TermsAcceptedAt, user.TermsVersion, EmailEnabled = user.EmailAlertsSince != null,
            EmailAvailable = CanMail });
    }

    [HttpPost("preferences")]
    public async Task<IActionResult> Update(AlertPreference request, CancellationToken ct)
    {
        if (request.Enabled && !CanMail) return BadRequest();
        var user = await db.Users.SingleAsync(x => x.UserId == Owner, ct);
        user.EmailAlertsSince = request.Enabled ? DateTimeOffset.UtcNow : null;
        user.Touch();
        db.Audit.Add(new AuditLog { ActorId = Owner, Action = request.Enabled ? "MAIL_ENABLED" : "MAIL_DISABLED" });
        await db.SaveChangesAsync(ct);
        return NoContent();
    }
}
