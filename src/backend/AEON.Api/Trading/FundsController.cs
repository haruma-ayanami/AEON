using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using AEON.Domain;
using AEON.Infrastructure;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using static AEON.Api.TradeInputs;

namespace AEON.Api;

public record InternalTransfer([Required, MaxLength(32)] string Nickname, decimal Amount, Guid RequestId,
    [MaxLength(6)] string? Code);

[ApiController, Authorize, TradeErrors]
[Route("api/v1/funds")]
public sealed class FundsController(AeonDb db, IWebHostEnvironment env, TradingService service) : ControllerBase
{
    private Guid Owner => Guid.Parse(User.FindFirstValue("sub")!);

    [HttpGet]
    public async Task<IActionResult> Balance(CancellationToken ct)
    {
        var owner = Owner;
        var key = TradingLedger.ClaimKey(owner);
        var dev = env.IsDevelopment();
        return Ok(await db.Users.Where(u => u.UserId == owner).Select(u => new
        {
            available = db.AccountsLedger.Where(a => a.OwnerUserId == u.UserId && a.AssetId == Sepolia.EtherId)
                .Select(a => a.Balance).FirstOrDefault(),
            locked = (from escrow in db.Escrows
                      join deal in db.Deals on escrow.DealId equals deal.DealId
                      where deal.SellerId == u.UserId && escrow.Status == "LOCKED"
                      select escrow.Amount).Sum() +
                db.Withdrawals.Where(w => w.UserId == u.UserId && w.Status == "PENDING").Sum(w => w.Amount),
            symbol = "ETH",
            canRequestDeposit = dev,
            canClaim = dev && !db.Journals.Any(j => j.IdempotencyKey == key)
        }).SingleAsync(ct));
    }

    [HttpGet("history")]
    public async Task<IActionResult> History(CancellationToken ct, [FromQuery, Range(0, int.MaxValue)] int offset = 0,
        [FromQuery, Range(1, 200)] int limit = 100)
    {
        var owner = Owner;
        var query = from entry in db.Entries
                    join journal in db.Journals on entry.JournalId equals journal.JournalId
                    join account in db.AccountsLedger on entry.AccountId equals account.AccountId
                    where account.OwnerUserId == owner && account.AssetId == Sepolia.EtherId
                    orderby entry.EntryId descending
                    select new
                    {
                        entry.JournalId, journal.Operation, entry.Amount, entry.BalanceAfter,
                        entry.CreatedAt, journal.Description, journal.DealId
                    };
        return Ok(await query.Skip(offset).Take(limit).ToArrayAsync(ct));
    }

    [HttpPost("claim")]
    public async Task<IActionResult> Claim(CancellationToken ct)
    {
        if (!env.IsDevelopment()) return NotFound();
        await new TradingLedger(db).ClaimAsync(Owner, ct);
        await db.SaveChangesAsync(ct);
        return NoContent();
    }

    [HttpPost("transfer"), EnableRateLimiting("auth")]
    public async Task<IActionResult> Transfer(InternalTransfer input, CancellationToken ct)
    {
        Amount(input.Amount);
        var owner = Owner;
        var key = $"transfer:{owner:N}:{input.RequestId:N}";
        var hash = Fingerprint(input.RequestId, new { input.Nickname, input.Amount });
        var existing = await db.Journals.SingleOrDefaultAsync(j => j.IdempotencyKey == key, ct);
        if (existing is not null)
        {
            CheckReplay(existing.RequestHash, hash);
            return NoContent();
        }
        var nickname = input.Nickname.Trim().TrimStart('@');
        var to = await db.Users.Where(u => u.Nickname == nickname && u.Status == "ACTIVE")
            .Select(u => (Guid?)u.UserId).SingleOrDefaultAsync(ct);
        if (!to.HasValue) return Problem(statusCode: 404, title: "Получатель не найден.");
        if (to == owner) return Problem(statusCode: 400, title: "Нельзя перевести средства себе.");
        var from = (await service.ConfirmAsync(owner, input.Code, ct)).Nickname;
        var id = await new TradingLedger(db).MoveAsync(owner, to, input.Amount, "TRANSFER", key,
            $"@{from} → @{nickname}", null, hash, ct);
        db.Audit.Add(new AuditLog { ActorId = owner, Action = "TRANSFER", ResourceId = id });
        db.Notifications.Add(new Notification
        {
            UserId = to.Value, Title = "Входящий перевод", Body = $"От @{from} получено {input.Amount} учебных ETH.",
            Kind = "FUNDS", ResourceId = id
        });
        await db.SaveChangesAsync(ct);
        return NoContent();
    }
}
