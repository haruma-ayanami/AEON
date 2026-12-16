using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using AEON.Application;
using AEON.Domain;
using AEON.Infrastructure;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;

namespace AEON.Api;

public record AddDestination([Required, MaxLength(42)] string Address,
    [Required, MaxLength(64)] string Label, [MaxLength(6)] string? Code);

public record RequestWithdrawal(Guid WhitelistId, decimal Amount, Guid RequestId, [MaxLength(6)] string? Code);
public record ReviewWithdrawal([Required] bool? Approve, [MaxLength(500)] string? Reason);

[Authorize, ApiController, TradeErrors]
[Route("api/v1")]
public sealed class WithdrawalsController(AeonDb db, TimeProvider clock, TradingService service,
    IEthereumSignatures signatures) : ControllerBase
{
    private Guid Owner => Guid.Parse(User.FindFirstValue("sub")!);

    private async Task CheckAddressAsync(string address, CancellationToken ct)
    {
        if (await db.RiskLabels.AnyAsync(x => x.Address == address, ct))
            throw new TradeException("Заявка на этот адрес запрещена из-за отметки риска.", 409);
    }

    [HttpGet("funds/whitelist")]
    public async Task<IActionResult> Destinations(CancellationToken ct) =>
        Ok(await db.Whitelist.Where(x => x.UserId == Owner && x.RemovedAt == null)
            .OrderByDescending(x => x.CreatedAt)
            .Select(x => new { id = x.WhitelistId, x.Address, x.Label, x.CreatedAt }).ToArrayAsync(ct));

    [HttpPost("funds/whitelist"), EnableRateLimiting("auth")]
    public async Task<IActionResult> Add(AddDestination input, CancellationToken ct)
    {
        var address = signatures.Normalize(input.Address);
        if (address is null) throw new TradeException("Неверный адрес Ethereum.");
        var user = await service.ConfirmAsync(Owner, input.Code, ct);
        await CheckAddressAsync(address, ct);
        var item = await db.Whitelist.SingleOrDefaultAsync(x => x.UserId == user.UserId && x.Address == address, ct);
        if (item is { RemovedAt: null }) throw new TradeException("Адрес уже добавлен.", 409);
        if (await db.Whitelist.CountAsync(x => x.UserId == user.UserId && x.RemovedAt == null, ct) >= 50)
            throw new TradeException("Допустимо до 50 доверенных адресов.", 409);
        if (item is null)
        {
            item = new WithdrawalWhitelist { UserId = Owner, Address = address, Label = input.Label.Trim() };
            db.Whitelist.Add(item);
        }
        item.CreatedAt = clock.GetUtcNow();
        item.RemovedAt = null;
        item.Label = input.Label.Trim();
        item.Version++;
        db.Audit.Add(new AuditLog { ActorId = Owner, Action = "WHITELIST_ADD", ResourceId = item.WhitelistId });
        await db.SaveChangesAsync(ct);
        return NoContent();
    }

    [HttpDelete("funds/whitelist/{id:guid}")]
    public async Task<IActionResult> Remove(Guid id, CancellationToken ct)
    {
        var item = await db.Whitelist.SingleOrDefaultAsync(x =>
            x.WhitelistId == id && x.UserId == Owner && x.RemovedAt == null, ct);
        if (item is null) return NotFound();
        if (await db.Withdrawals.AnyAsync(w => w.WhitelistId == id && w.Status == "PENDING", ct))
            throw new TradeException("У адреса есть незавершённые заявки.", 409);
        item.RemovedAt = clock.GetUtcNow();
        item.Version++;
        db.Audit.Add(new AuditLog { ActorId = Owner, Action = "WHITELIST_REMOVE", ResourceId = item.WhitelistId });
        await db.SaveChangesAsync(ct);
        return NoContent();
    }

    [HttpGet("funds/withdrawals")]
    public Task<IActionResult> Mine(CancellationToken ct, [FromQuery, Range(0, int.MaxValue)] int offset = 0,
        [FromQuery, Range(1, 200)] int limit = 100) => ListAsync(false, offset, limit, ct);

    [Authorize(Roles = "ADMIN"), HttpGet("admin/withdrawals")]
    public Task<IActionResult> Queue(CancellationToken ct, [FromQuery, Range(0, int.MaxValue)] int offset = 0,
        [FromQuery, Range(1, 200)] int limit = 100) => ListAsync(true, offset, limit, ct);

    private async Task<IActionResult> ListAsync(bool admin, int offset, int limit, CancellationToken ct)
    {
        var owner = Owner;
        var query = from w in db.Withdrawals
                    join u in db.Users on w.UserId equals u.UserId
                    where admin || w.UserId == owner
                    orderby w.Status == "PENDING" descending, w.CreatedAt descending, w.WithdrawalId descending
                    select new
                    {
                        w.WithdrawalId, w.UserId, u.Nickname, w.Address, w.Label, w.Amount, w.Status,
                        w.CreatedAt, w.ReviewedAt, w.Reason,
                        risk = db.RiskLabels.Where(x => x.Address == w.Address).Select(x => x.Reason).FirstOrDefault()
                    };
        return Ok(await query.Skip(offset).Take(limit).ToArrayAsync(ct));
    }

    [EnableRateLimiting("auth"), HttpPost("funds/withdrawals")]
    public async Task<IActionResult> RequestFunds(RequestWithdrawal input, CancellationToken ct)
    {
        TradeInputs.Amount(input.Amount);
        if (input.RequestId == Guid.Empty) throw new TradeException("Не задан идентификатор заявки.");
        var owner = Owner;
        var replay = await db.Withdrawals.SingleOrDefaultAsync(w => w.UserId == owner &&
            w.RequestId == input.RequestId, ct);
        if (replay is not null)
        {
            if (replay.WhitelistId != input.WhitelistId || replay.Amount != input.Amount)
                throw new TradeException("Идентификатор использован для другой заявки.", 409);
            return NoContent();
        }
        var user = await service.ConfirmAsync(Owner, input.Code, ct);
        var item = await db.Whitelist.SingleOrDefaultAsync(x =>
            x.WhitelistId == input.WhitelistId && x.UserId == owner && x.RemovedAt == null, ct);
        if (item is null) return NotFound();
        await CheckAddressAsync(item.Address, ct);

        var now = clock.GetUtcNow();
        var since = now.AddHours(-24);
        var limit = user.KycLevel > 0 ? 10m : 5m;
        var used = await db.Withdrawals.Where(w => w.UserId == owner && w.CreatedAt > since &&
            (w.Status == "PENDING" || w.Status == "APPROVED")).SumAsync(w => w.Amount, ct);
        if (used + input.Amount > limit)
            throw new TradeException($"За 24 часа можно списать до {limit} учебных ETH. Использовано {used}.", 409);

        item.Version++;
        var hold = await new TradingLedger(db).MoveAsync(owner, null, input.Amount, "WITHDRAWAL_HOLD",
            $"hold:{owner:N}:{input.RequestId:N}", $"Резерв под учебное списание · {item.Label}", null, null, ct);
        var withdrawal = new Withdrawal
        {
            UserId = owner, WhitelistId = item.WhitelistId, RequestId = input.RequestId,
            Amount = input.Amount, Address = item.Address, Label = item.Label, HoldJournalId = hold,
            CreatedAt = now, MfaVerifiedAt = user.TwoFactorEnabled ? now : null
        };
        db.Withdrawals.Add(withdrawal);
        await SaveAsync(withdrawal, "Заявка на учебное списание отправлена на проверку.", ct);
        return NoContent();
    }

    [HttpPost("funds/withdrawals/{id:guid}/cancel")]
    public async Task<IActionResult> Cancel(Guid id, CancellationToken ct)
    {
        var item = await db.Withdrawals.SingleOrDefaultAsync(w => w.WithdrawalId == id && w.UserId == Owner, ct);
        if (item is null) return NotFound();
        await FinishAsync(item, "CANCELLED", null, ct);
        return NoContent();
    }

    [Authorize(Roles = "ADMIN"), HttpPost("admin/withdrawals/{id:guid}")]
    public async Task<IActionResult> Decide(Guid id, ReviewWithdrawal input, CancellationToken ct)
    {
        var item = await db.Withdrawals.SingleOrDefaultAsync(w => w.WithdrawalId == id, ct);
        if (item is null) return NotFound();
        if (item.UserId == Owner) return Forbid();
        if (input.Approve == true)
        {
            await CheckAddressAsync(item.Address, ct);
            await TradingUsers.ObserveAsync(db, item.UserId, ct);
        }
        else if (string.IsNullOrWhiteSpace(input.Reason)) throw new TradeException("Укажите причину отказа.");
        await FinishAsync(item, input.Approve == true ? "APPROVED" : "REJECTED", input.Reason?.Trim(), ct);
        return NoContent();
    }

    private async Task FinishAsync(Withdrawal item, string target, string? reason, CancellationToken ct)
    {
        if (item.Status != "PENDING") throw new TradeException("Заявка уже закрыта.", 409);
        var approved = target == "APPROVED";
        var text = approved ? "Учебное списание завершено. Транзакция в сети не создавалась."
            : target == "CANCELLED" ? "Заявка отменена. Резерв возвращён." : "Заявка отклонена. Резерв возвращён.";
        item.SettleJournalId = await new TradingLedger(db).MoveAsync(null, approved ? null : item.UserId,
            item.Amount, approved ? "WITHDRAWAL_SETTLE" : "WITHDRAWAL_REVERT",
            $"withdrawal:{item.WithdrawalId:N}", text, null, null, ct);
        item.ReviewedBy = Owner;
        item.ReviewedAt = clock.GetUtcNow();
        item.Status = target;
        item.Reason = reason;
        await SaveAsync(item, text, ct);
    }

    private async Task SaveAsync(Withdrawal item, string text, CancellationToken ct)
    {
        await TradingUsers.ObserveAsync(db, Owner, ct);
        db.Audit.Add(new AuditLog { ActorId = Owner, Action = $"WITHDRAWAL_{item.Status}", ResourceId = item.WithdrawalId });
        db.Notifications.Add(new Notification
        {
            UserId = item.UserId, Kind = "FUNDS", Title = $"Учебное списание · {item.Amount} ETH",
            Body = text, ResourceId = item.WithdrawalId
        });
        await db.SaveChangesAsync(ct);
    }
}
