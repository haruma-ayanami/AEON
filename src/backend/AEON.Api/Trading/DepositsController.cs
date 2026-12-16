using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using AEON.Domain;
using AEON.Infrastructure;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;

namespace AEON.Api;

public record RequestPracticeDeposit(decimal Amount, Guid RequestId);
public record ReviewPracticeDeposit([Required] bool? Approve, [MaxLength(500)] string? Reason);

[Authorize, ApiController, TradeErrors]
[Route("api/v1")]
public sealed class DepositsController(AeonDb db, TimeProvider clock, IWebHostEnvironment env) : ControllerBase
{
    private Guid Owner => Guid.Parse(User.FindFirstValue("sub")!);

    [HttpGet("funds/deposits")]
    public Task<IActionResult> Mine(CancellationToken ct, [FromQuery, Range(0, int.MaxValue)] int offset = 0,
        [FromQuery, Range(1, 200)] int limit = 100) => ListAsync(false, offset, limit, ct);

    [Authorize(Roles = "ADMIN"), HttpGet("admin/deposits")]
    public Task<IActionResult> Queue(CancellationToken ct, [FromQuery, Range(0, int.MaxValue)] int offset = 0,
        [FromQuery, Range(1, 200)] int limit = 100) => ListAsync(true, offset, limit, ct);

    private async Task<IActionResult> ListAsync(bool admin, int offset, int limit, CancellationToken ct)
    {
        var owner = Owner;
        var query = from d in db.Deposits
                    join u in db.Users on d.UserId equals u.UserId
                    where admin || d.UserId == owner
                    orderby d.Status == "PENDING" descending, d.CreatedAt descending, d.DepositId descending
                    select new
                    {
                        d.DepositId, d.UserId, u.Nickname, d.Amount, d.Status, d.CreatedAt, d.ReviewedAt, d.Reason
                    };
        return Ok(await query.Skip(offset).Take(limit).ToArrayAsync(ct));
    }

    [HttpPost("funds/deposits"), EnableRateLimiting("auth")]
    public async Task<IActionResult> Create(RequestPracticeDeposit input, CancellationToken ct)
    {
        if (!env.IsDevelopment()) return NotFound();
        if (input.RequestId == Guid.Empty) throw new TradeException("Не задан идентификатор заявки.");
        if (input.Amount is <= 0 or > PracticeDeposit.Maximum || decimal.Round(input.Amount, 8) != input.Amount)
            throw new TradeException("Укажите сумму от 0,00000001 до 10 учебных ETH.");

        var owner = Owner;
        var existing = await db.Deposits.SingleOrDefaultAsync(d => d.UserId == owner &&
            d.RequestId == input.RequestId, ct);
        if (existing is not null)
        {
            if (existing.Amount != input.Amount) throw new TradeException("Идентификатор заявки уже занят.", 409);
            return NoContent();
        }
        if (await db.Deposits.AnyAsync(d => d.UserId == owner && d.Status == "PENDING", ct))
            throw new TradeException("Сначала дождитесь решения по предыдущей заявке или отмените её.", 409);

        var item = new PracticeDeposit
        {
            RequestId = input.RequestId, UserId = owner, Amount = input.Amount, CreatedAt = clock.GetUtcNow()
        };
        db.Deposits.Add(item);
        await SaveAsync(item, "Заявка на учебное пополнение отправлена на проверку.", ct);
        return NoContent();
    }

    [HttpPost("funds/deposits/{id:guid}/cancel")]
    public async Task<IActionResult> Cancel(Guid id, CancellationToken ct)
    {
        if (!env.IsDevelopment()) return NotFound();
        var item = await db.Deposits.SingleOrDefaultAsync(d => d.DepositId == id && d.UserId == Owner, ct);
        if (item is null) return NotFound();
        item.Finish(Owner, clock.GetUtcNow(), true, null, null);
        await SaveAsync(item, "Заявка на учебное пополнение отменена.", ct);
        return NoContent();
    }

    [Authorize(Roles = "ADMIN"), HttpPost("admin/deposits/{id:guid}")]
    public async Task<IActionResult> Review(Guid id, ReviewPracticeDeposit input, CancellationToken ct)
    {
        if (!env.IsDevelopment()) return NotFound();
        var item = await db.Deposits.SingleOrDefaultAsync(d => d.DepositId == id, ct);
        if (item is null) return NotFound();
        if (item.UserId == Owner) return Forbid();
        if (item.Status != "PENDING") throw new TradeException("Заявка уже закрыта.", 409);

        Guid? journal = null;
        if (input.Approve == true)
        {
            var owner = await db.Users.SingleAsync(u => u.UserId == item.UserId, ct);
            if (owner.Status != "ACTIVE") throw new TradeException("Получатель неактивен.", 409);
            owner.Touch();
            journal = await new TradingLedger(db).MoveAsync(null, item.UserId, item.Amount, "DEPOSIT",
                $"practice-deposit:{item.DepositId:N}", "Учебное пополнение одобрено администратором", null, null, ct);
        }

        item.Finish(Owner, clock.GetUtcNow(), false, journal, input.Reason?.Trim());
        await SaveAsync(item, journal.HasValue ? "Учебные ETH зачислены на внутренний счёт."
            : $"Заявка отклонена. {item.Reason}", ct);
        return NoContent();
    }

    private async Task SaveAsync(PracticeDeposit item, string text, CancellationToken ct)
    {
        await TradingUsers.ObserveAsync(db, Owner, ct);
        db.Audit.Add(new AuditLog { ActorId = Owner, Action = $"DEPOSIT_{item.Status}", ResourceId = item.DepositId });
        db.Notifications.Add(new Notification
        {
            UserId = item.UserId, Kind = "FUNDS", Title = $"Учебное пополнение · {item.Amount} ETH",
            Body = text, ResourceId = item.DepositId
        });
        // Approval, the matching balanced journal and the request state are committed atomically.
        await db.SaveChangesAsync(ct);
    }
}
