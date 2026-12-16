using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using AEON.Application;
using AEON.Domain;
using AEON.Infrastructure;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace AEON.Api;

public record EditProfile([Required, RegularExpression("[a-zA-Z0-9_]{3,32}")] string Nickname);
public record VerifyProfile([Required, StringLength(150, MinimumLength = 3)] string Name,
    [Required, RegularExpression("[A-Z]{2}")] string Country);

[ApiController, Authorize, Route("api/v1")]
public sealed class ProfileController(AeonDb db, IDataProtectionProvider protection) : ControllerBase
{
    private Guid Owner => Guid.Parse(User.FindFirstValue("sub")!);

    [HttpPatch("me")]
    public async Task<IActionResult> Edit(EditProfile request, CancellationToken ct)
    {
        var user = await db.Users.SingleAsync(u => u.UserId == Owner, ct);
        if (user.IsDemo) return Forbid();
        user.Nickname = request.Nickname;
        user.Touch();
        db.Audit.Add(new AuditLog { ActorId = Owner, Action = "PROFILE_UPDATED" });
        await db.SaveChangesAsync(ct);
        return NoContent();
    }

    [HttpGet("notifications")]
    public async Task<IActionResult> Inbox(CancellationToken ct) =>
        Ok(await db.Notifications.Where(n => n.UserId == Owner).OrderByDescending(n => n.CreatedAt)
            .Take(100).ToArrayAsync(ct));

    [HttpPost("notifications/read")]
    public async Task<IActionResult> Read([FromQuery] Guid? id, CancellationToken ct)
    {
        var now = DateTimeOffset.UtcNow;
        await db.Notifications.Where(n => n.UserId == Owner && n.ReadAt == null &&
            (!id.HasValue || n.NotificationId == id))
            .ExecuteUpdateAsync(b => b.SetProperty(n => n.ReadAt, now), ct);
        return NoContent();
    }

    [HttpGet("kyc")]
    public async Task<IActionResult> Kyc(CancellationToken ct) =>
        Ok(await db.Verifications.Where(v => v.UserId == Owner).OrderByDescending(v => v.CreatedAt)
            .Select(v => new { v.Status, v.Country, v.CreatedAt, v.ReviewedAt, v.Reason }).Take(10).ToArrayAsync(ct));

    [HttpPost("kyc")]
    public async Task<IActionResult> Submit(VerifyProfile request, CancellationToken ct)
    {
        var user = await db.Users.SingleAsync(u => u.UserId == Owner, ct);
        if (user.KycLevel > 0) return Conflict();
        var entry = new KycVerification
        {
            UserId = Owner, Country = request.Country,
            NameProtected = protection.CreateProtector("AEON.KYC.Name", Owner.ToString()).Protect(request.Name.Trim())
        };
        db.Verifications.Add(entry);
        db.Audit.Add(new AuditLog { ActorId = Owner, Action = "KYC_REQUESTED", ResourceId = entry.VerificationId });
        await db.SaveChangesAsync(ct);
        return Accepted();
    }

    [HttpGet("analytics")]
    public async Task<IActionResult> Analytics([FromQuery, Range(1, 365)] int days = 30, CancellationToken ct = default)
    {
        var start = new DateTimeOffset(DateTime.UtcNow.Date.AddDays(1 - days));
        var accounts = db.AccountsLedger.Where(a => a.OwnerUserId == Owner);
        var history = await (from e in db.Entries join a in accounts on e.AccountId equals a.AccountId
            where e.CreatedAt >= start orderby e.EntryId
            select new { e.Amount, e.BalanceAfter, e.CreatedAt }).ToListAsync(ct);
        var current = await accounts.Select(a => a.Balance).SingleOrDefaultAsync(ct);
        var locked = await (from e in db.Escrows join d in db.Deals on e.DealId equals d.DealId
            where d.SellerId == Owner && e.Status == "LOCKED" select e.Amount).SumAsync(ct);
        locked += await db.Withdrawals.Where(w => w.UserId == Owner && w.Status == "PENDING").SumAsync(w => w.Amount, ct);
        var chain = await db.Addresses.Where(a => a.Wallet.OwnerUserId == Owner)
            .SelectMany(a => a.Balances).Where(b => b.AssetId == Sepolia.EtherId)
            .Select(b => new { b.Balance, b.UpdatedAt }).ToArrayAsync(ct);
        var completed = db.Deals.Where(x => x.Status == "COMPLETED" && x.CompletedAt >= start);
        var own = completed.Where(x => x.SellerId == Owner || x.BuyerId == Owner);
        var prices = await completed.OrderByDescending(x => x.CompletedAt).Select(x => x.Price).Take(100).ToArrayAsync(ct);
        var byDay = history.ToLookup(e => e.CreatedAt.UtcDateTime.Date);
        var running = history.Count == 0 ? current : history[0].BalanceAfter - history[0].Amount;
        var points = Enumerable.Range(0, days).Select(i =>
        {
            var date = start.UtcDateTime.AddDays(i);
            var events = byDay[date];
            running = events.LastOrDefault()?.BalanceAfter ?? running;
            return new { Date = DateOnly.FromDateTime(date), Available = running,
                Inflow = events.Where(e => e.Amount > 0).Sum(e => e.Amount),
                Outflow = -events.Where(e => e.Amount < 0).Sum(e => e.Amount) };
        }).ToArray();
        var distribution = prices.Order().ToArray();
        var estimate = prices.Length < 10 ? null : new
        {
            Median = distribution[distribution.Length / 2],
            Low = distribution[distribution.Length / 10],
            High = distribution[(distribution.Length - 1) * 9 / 10]
        };
        return Ok(new { Available = current, Locked = locked, Estimate = estimate,
            Chain = chain.Length == 0 ? (decimal?)null : chain.Sum(x => x.Balance),
            Points = points, Completed = await own.CountAsync(ct), Volume = await own.SumAsync(x => x.Amount, ct),
            Market = prices.Length == 0 ? null : new { Low = prices.Min(), High = prices.Max(),
                Average = Math.Round(prices.Average(), 2), Count = prices.Length } });
    }

    [HttpGet("analytics/risk")]
    public async Task<IActionResult> Risk([FromServices] IEthereumSignatures signatures,
        [FromQuery, Required, MaxLength(42)] string address, CancellationToken ct)
    {
        var canonical = signatures.Normalize(address);
        if (canonical is null) return BadRequest();
        var label = await db.RiskLabels.FindAsync([canonical], ct);
        var own = await db.Addresses.AnyAsync(a => a.Address == canonical && a.Wallet.OwnerUserId == Owner, ct);
        var known = await db.Transfers.AnyAsync(t => t.ToAddress == canonical &&
            db.Addresses.Any(a => a.Wallet.OwnerUserId == Owner && a.Address == t.FromAddress), ct);
        return Ok(new { Address = canonical, Own = own, Known = known, Flag = label?.Reason,
            Score = label is not null ? 95 : own ? 5 : known ? 20 : 50 });
    }
}
