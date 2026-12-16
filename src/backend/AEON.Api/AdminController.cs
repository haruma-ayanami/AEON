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

public record Decision(bool Approve, [MaxLength(300)] string? Reason);
public record FlagAddress([Required, MaxLength(42)] string Address, [MaxLength(300)] string? Reason);
public record SetRole([Required, RegularExpression("USER|ARBITER|ADMIN")] string Role);

[Authorize(Roles = "ADMIN"), ApiController, Route("api/v1/admin")]
public sealed class AdminController(AeonDb db, IDataProtectionProvider protection) : ControllerBase
{
    private Guid Actor => Guid.Parse(User.FindFirstValue("sub")!);

    private void Log(string action, Guid? id = null) =>
        db.Audit.Add(new AuditLog { ActorId = Actor, Action = action, ResourceId = id });

    [HttpGet("overview")]
    public async Task<IActionResult> Overview(CancellationToken ct) => Ok(new
    {
        Users = await db.Users.CountAsync(ct), Active = await db.Users.CountAsync(x => x.Status == "ACTIVE", ct),
        Wallets = await db.Wallets.CountAsync(ct), Offers = await db.Offers.CountAsync(x => x.Status == "ACTIVE", ct),
        Deals = await db.Deals.CountAsync(ct), Disputes = await db.Deals.CountAsync(x => x.Status == "DISPUTE", ct),
        Locked = await db.Escrows.Where(x => x.Status == "LOCKED").SumAsync(x => x.Amount, ct)
            + await db.Withdrawals.Where(w => w.Status == "PENDING").SumAsync(w => w.Amount, ct),
        Pending = await db.Verifications.CountAsync(v => v.Status == "PENDING", ct),
        LastSync = await db.Set<AddressBalance>().MaxAsync(b => (DateTimeOffset?)b.UpdatedAt, ct)
    });

    [HttpGet("system")]
    public async Task<IActionResult> SystemStatus(CancellationToken ct)
    {
        var accounts = await db.AccountsLedger.Select(a => new
        {
            a.Balance, Posted = db.Entries.Where(e => e.AccountId == a.AccountId).Sum(e => e.Amount)
        }).ToListAsync(ct);
        return Ok(new
        {
            Accounts = accounts.Count, Mismatches = accounts.Count(a => a.Balance != a.Posted),
            Net = accounts.Sum(a => a.Balance), PendingMail = await (from n in db.Notifications
                join u in db.Users on n.UserId equals u.UserId
                where n.CreatedAt >= u.EmailAlertsSince && n.EmailedAt == null && n.Attempts < 3 select n).CountAsync(ct),
            SyncedAt = await db.Set<AddressBalance>().MaxAsync(b => (DateTimeOffset?)b.UpdatedAt, ct),
            SyncedBlock = await db.Set<AddressBalance>().MaxAsync(b => (long?)b.BlockNumber, ct),
            Addresses = await db.Addresses.CountAsync(ct), Runtime = Environment.Version.ToString()
        });
    }

    [HttpGet("catalog")]
    public async Task<IActionResult> Catalog(CancellationToken ct) =>
        Ok(await db.Assets.Select(a => new { a.AssetId, a.Symbol, a.Name, a.Network.Code, a.Decimals, a.IsActive,
            a.AssetType, a.ContractAddress })
            .ToArrayAsync(ct));

    [HttpPost("catalog/{id:int}")]
    public async Task<IActionResult> ToggleAsset(int id, Decision request, CancellationToken ct)
    {
        var asset = await db.Assets.FindAsync([id], ct);
        if (asset is null) return NotFound();
        db.Entry(asset).Property(a => a.IsActive).CurrentValue = request.Approve;
        Log(request.Approve ? $"ASSET_VISIBLE_{id}" : $"ASSET_HIDDEN_{id}");
        await db.SaveChangesAsync(ct);
        return NoContent();
    }

    [HttpGet("users")]
    public async Task<IActionResult> Users([FromQuery, MaxLength(100)] string? q, CancellationToken ct)
    {
        var query = db.Users.AsQueryable();
        if (!string.IsNullOrWhiteSpace(q))
            query = query.Where(u => u.Email.Contains(q) || u.Nickname.ToLower().Contains(q.ToLower()));
        return Ok(await query.OrderByDescending(u => u.CreatedAt).Take(100)
            .Select(u => new { u.UserId, u.Nickname, u.Email, u.Status, u.BlockedReason, u.Role, u.KycLevel }).ToArrayAsync(ct));
    }

    [HttpPost("users/{id:guid}/status")]
    public async Task<IActionResult> Status(Guid id, Decision request, CancellationToken ct)
    {
        var target = await db.Users.SingleOrDefaultAsync(u => u.UserId == id, ct);
        if (target is null) return NotFound();
        if (id == Actor || target.Role == "ADMIN" || target.Status is not ("ACTIVE" or "BLOCKED")) return Forbid();
        if (!request.Approve && string.IsNullOrWhiteSpace(request.Reason)) return BadRequest();
        target.SetBlocked(request.Approve ? null : request.Reason);
        Log(request.Approve ? "USER_UNBLOCKED" : "USER_BLOCKED", id);
        await db.SaveChangesAsync(ct);
        return NoContent();
    }

    [HttpPost("users/{id:guid}/role")]
    public async Task<IActionResult> AssignRole(Guid id, SetRole request, CancellationToken ct)
    {
        if (id == Actor) return Forbid();
        var target = await db.Users.SingleOrDefaultAsync(u => u.UserId == id, ct);
        if (target is null) return NotFound();
        if (target.IsDemo || target.Status != "ACTIVE") return Conflict();
        target.Role = request.Role;
        target.Touch(true);
        Log($"ROLE_{request.Role}", id);
        await db.SaveChangesAsync(ct);
        return NoContent();
    }

    [HttpGet("kyc")]
    public async Task<IActionResult> Queue(CancellationToken ct)
    {
        var items = await (from v in db.Verifications join u in db.Users on v.UserId equals u.UserId
            where v.Status == "PENDING" orderby v.CreatedAt select new { v, u.Nickname }).Take(100).ToArrayAsync(ct);
        return Ok(items.Select(x => new { x.v.VerificationId, x.v.UserId, x.Nickname, x.v.Country, x.v.CreatedAt,
            Name = protection.CreateProtector("AEON.KYC.Name", x.v.UserId.ToString()).Unprotect(x.v.NameProtected) }));
    }

    [HttpPost("kyc/{id:guid}")]
    public async Task<IActionResult> Review(Guid id, Decision request, CancellationToken ct)
    {
        var entry = await db.Verifications.SingleOrDefaultAsync(v => v.VerificationId == id, ct);
        if (entry is null) return NotFound();
        if (entry.UserId == Actor) return Forbid();
        if (entry.Status != "PENDING") return Conflict();
        if (!request.Approve && string.IsNullOrWhiteSpace(request.Reason)) return BadRequest();
        var user = await db.Users.SingleAsync(u => u.UserId == entry.UserId, ct);
        entry.Status = request.Approve ? "APPROVED" : "REJECTED";
        entry.Reason = request.Reason;
        entry.ReviewedAt = DateTimeOffset.UtcNow;
        entry.ReviewerId = Actor;
        if (request.Approve) { user.KycLevel = 1; user.Touch(); }
        db.Notifications.Add(new Notification { UserId = user.UserId, Kind = "KYC", Title = "Проверка профиля",
            Body = request.Approve ? "Присвоен уровень 1" : request.Reason!, ResourceId = id });
        Log("KYC_" + entry.Status, id);
        await db.SaveChangesAsync(ct);
        return NoContent();
    }

    [HttpGet("audit")]
    public async Task<IActionResult> Audit(CancellationToken ct) =>
        Ok(await (from a in db.Audit join u in db.Users on a.ActorId equals u.UserId into users
            from user in users.DefaultIfEmpty() orderby a.AuditId descending
            select new { a.AuditId, a.Action, a.CreatedAt, a.ResourceId, Nickname = user == null ? "System" : user.Nickname })
            .Take(150).ToArrayAsync(ct));

    [HttpGet("offers")]
    public async Task<IActionResult> Offers(CancellationToken ct) =>
        Ok(await (from o in db.Offers join u in db.Users on o.OwnerId equals u.UserId
            orderby o.CreatedAt descending select new { o.OfferId, u.Nickname, o.Status, o.Price, o.Side, o.AvailableAmount })
            .Take(150).ToArrayAsync(ct));

    [HttpPost("offers/{id:guid}")]
    public async Task<IActionResult> Moderate(Guid id, Decision request, CancellationToken ct)
    {
        var offer = await db.Offers.FindAsync([id], ct);
        if (offer is null) return NotFound();
        if (offer.Status == "CLOSED" || request.Approve != (offer.Status == "BLOCKED")) return Conflict();
        if (!request.Approve && string.IsNullOrWhiteSpace(request.Reason)) return BadRequest();
        offer.ChangeStatus(request.Approve ? "PAUSED" : "BLOCKED", DateTimeOffset.UtcNow);
        db.Notifications.Add(new Notification { UserId = offer.OwnerId, Kind = "MODERATION", Title = "Модерация объявления",
            Body = request.Approve ? "Блокировка снята. Вы можете активировать объявление." : request.Reason! });
        Log(request.Approve ? "OFFER_UNBLOCKED" : "OFFER_BLOCKED", id);
        await db.SaveChangesAsync(ct);
        return NoContent();
    }

    [HttpGet("deals")]
    public async Task<IActionResult> Deals(CancellationToken ct) =>
        Ok(await (from d in db.Deals join b in db.Users on d.BuyerId equals b.UserId
            join s in db.Users on d.SellerId equals s.UserId orderby d.CreatedAt descending
            select new { d.DealNumber, d.Status, d.Amount, d.FiatAmount, Buyer = b.Nickname, Seller = s.Nickname })
            .Take(150).ToArrayAsync(ct));

    [HttpGet("ledger")]
    public async Task<IActionResult> Ledger(CancellationToken ct) =>
        Ok(await (from e in db.Entries join a in db.AccountsLedger on e.AccountId equals a.AccountId
            join j in db.Journals on e.JournalId equals j.JournalId
            join u in db.Users on a.OwnerUserId equals u.UserId into users
            from u in users.DefaultIfEmpty() orderby e.EntryId descending
            select new { e.EntryId, e.CreatedAt, j.Operation, e.Amount, e.BalanceAfter,
                Account = u == null ? a.AccountType : u.Nickname }).Take(200).ToArrayAsync(ct));

    [HttpGet("risk")]
    public async Task<IActionResult> Labels(CancellationToken ct) =>
        Ok(await db.RiskLabels.OrderByDescending(x => x.CreatedAt).Take(100).ToArrayAsync(ct));

    [HttpPost("risk")]
    public async Task<IActionResult> Flag(FlagAddress request, [FromServices] IEthereumSignatures signatures, CancellationToken ct)
    {
        var address = signatures.Normalize(request.Address);
        if (address is null) return BadRequest();
        var label = await db.RiskLabels.FindAsync([address], ct);
        if (string.IsNullOrWhiteSpace(request.Reason))
        {
            if (label is null) return NotFound();
            db.RiskLabels.Remove(label);
            Log("RISK_REMOVED");
        }
        else
        {
            if (label is null) db.RiskLabels.Add(new RiskLabel { Address = address, Reason = request.Reason });
            else label.Reason = request.Reason;
            Log("RISK_LABELED");
        }
        await db.SaveChangesAsync(ct);
        return NoContent();
    }
}
