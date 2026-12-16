using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using AEON.Contracts;
using AEON.Domain;
using AEON.Infrastructure;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;

namespace AEON.Api;

public record ReleaseEscrow([MaxLength(6)] string? Code);

[Authorize, ApiController, TradeErrors]
[Route("api/v1/p2p")]
public sealed class DealsController(AeonDb db, TradingService service, EvidenceFiles storage) : ControllerBase
{
    private Guid Owner => Guid.Parse(User.FindFirstValue("sub")!);
    private bool Arbiter => User.IsInRole("ADMIN") || User.IsInRole("ARBITER");

    [HttpGet("deals")]
    public Task<IActionResult> Deals(CancellationToken ct, [FromQuery, Range(0, int.MaxValue)] int offset = 0,
        [FromQuery, Range(1, 200)] int limit = 100) => ListAsync(false, offset, limit, ct);

    [Authorize(Roles = "ADMIN,ARBITER"), HttpGet("disputes")]
    public Task<IActionResult> Disputes(CancellationToken ct, [FromQuery, Range(0, int.MaxValue)] int offset = 0,
        [FromQuery, Range(1, 200)] int limit = 100) => ListAsync(true, offset, limit, ct);

    private async Task<IActionResult> ListAsync(bool disputes, int offset, int limit, CancellationToken ct)
    {
        var owner = Owner;
        var query = from d in db.Deals
                    join b in db.Users on d.BuyerId equals b.UserId
                    join s in db.Users on d.SellerId equals s.UserId
                    where disputes ? d.Status == "DISPUTE" && d.BuyerId != owner && d.SellerId != owner :
                        d.BuyerId == owner || d.SellerId == owner
                    orderby d.DealNumber descending
                    select new
                    {
                        d.DealId, d.DealNumber, d.BuyerId, d.SellerId, d.OfferId, d.Amount, d.Price, d.FiatAmount,
                        buyerNickname = b.Nickname, sellerNickname = s.Nickname, d.Method, d.Status, d.CreatedAt,
                        d.PaymentDeadlineAt, d.PaidAt, d.CompletedAt, d.CancelReason
                    };
        return Ok(await query.Skip(offset).Take(limit).ToArrayAsync(ct));
    }

    [HttpGet("deals/{id:guid}")]
    public async Task<IActionResult> Room(Guid id, CancellationToken ct)
    {
        var d = await service.FindAsync(id, Owner, Arbiter, ct);
        var names = await db.Users.Where(u => u.UserId == d.BuyerId || u.UserId == d.SellerId)
            .ToDictionaryAsync(u => u.UserId, u => u.Nickname, ct);
        var terms = await db.Offers.Where(o => o.OfferId == d.OfferId).Select(o => o.Terms).SingleAsync(ct);
        var rows = await (from m in db.ChatMessages join u in db.Users on m.SenderId equals u.UserId
                              where m.DealId == id orderby m.CreatedAt, m.MessageId
                              select new { m.MessageId, m.SenderId, u.Nickname, m.Body, m.CreatedAt }).ToArrayAsync(ct);
        var messages = rows.Select(m =>
        {
            var file = storage.Read(id, m.MessageId, m.Body);
            return new
            {
                m.MessageId, m.SenderId, m.Nickname, m.CreatedAt,
                body = file is null ? m.Body : "",
                attachment = file is null ? null : new { file.Name, file.Size }
            };
        }).ToArray();
        var feedback = await db.Feedback.Where(f => f.DealId == id)
            .Select(f => new { f.AuthorId, f.Rating, f.Comment }).ToArrayAsync(ct);
        var history = await db.DealHistory.Where(h => h.DealId == id)
            .OrderBy(h => h.HistoryId).Select(h => new { h.ToStatus, h.CreatedAt }).ToArrayAsync(ct);
        var dispute = await db.Disputes.Where(s => s.DealId == id)
            .Select(s => new { s.OpenedBy, s.Description, s.Resolution, s.ResolutionComment, s.OpenedAt })
            .SingleOrDefaultAsync(ct);
        return Ok(new
        {
            d.DealId, d.DealNumber, d.BuyerId, d.SellerId, d.OfferId, d.Amount, d.Price, d.FiatAmount,
            buyerNickname = names[d.BuyerId], sellerNickname = names[d.SellerId], d.Method, d.Status, d.CreatedAt,
            d.PaymentDeadlineAt, d.PaidAt, d.CompletedAt, d.CancelReason, terms, messages, feedback, history, dispute,
            details = d.Status is "COMPLETED" or "CANCELLED" ? "" : service.Payments.Unprotect(d.EncryptedDetails)
        });
    }

    [HttpPost("deals")]
    public async Task<IActionResult> Open(OpenDeal input, CancellationToken ct) =>
        Ok(new { dealId = await service.OpenAsync(Owner, input, ct) });

    [HttpPost("deals/{id:guid}/paid")]
    public async Task<IActionResult> Paid(Guid id, CancellationToken ct)
    {
        await service.PaidAsync(await service.FindAsync(id, Owner, false, ct), Owner, ct);
        return NoContent();
    }

    [HttpPost("deals/{id:guid}/cancel")]
    public async Task<IActionResult> Cancel(Guid id, CancellationToken ct)
    {
        await service.SettleAsync(await service.FindAsync(id, Owner, false, ct), Owner, false, false, ct);
        return NoContent();
    }

    [HttpPost("deals/{id:guid}/release"), EnableRateLimiting("auth")]
    public async Task<IActionResult> Release(Guid id, ReleaseEscrow? input, CancellationToken ct)
    {
        var deal = await service.FindAsync(id, Owner, false, ct);
        if (deal.SellerId != Owner) return Forbid();
        await service.ConfirmAsync(Owner, input?.Code, ct);
        await service.SettleAsync(deal, Owner, true, false, ct);
        return NoContent();
    }

    [HttpPost("deals/{id:guid}/dispute")]
    public async Task<IActionResult> Dispute(Guid id, RaiseDispute input, CancellationToken ct)
    {
        await service.DisputeAsync(await service.FindAsync(id, Owner, false, ct), Owner, input.Description, ct);
        return NoContent();
    }

    [Authorize(Roles = "ADMIN,ARBITER"), HttpPost("deals/{id:guid}/resolve")]
    public async Task<IActionResult> Resolve(Guid id, ResolveDeal input, CancellationToken ct)
    {
        await service.ResolveAsync(await service.FindAsync(id, Owner, true, ct), Owner, input, ct);
        return NoContent();
    }

    [HttpPost("deals/{id:guid}/messages")]
    public async Task<IActionResult> Message(Guid id, ChatInput input, CancellationToken ct)
    {
        var deal = await service.FindAsync(id, Owner, Arbiter, ct);
        if (input.RequestId == Guid.Empty) throw new TradeException("Не задан идентификатор сообщения.");
        var owner = Owner;
        var prior = await db.ChatMessages.SingleOrDefaultAsync(m =>
            m.DealId == id && m.SenderId == owner && m.RequestId == input.RequestId, ct);
        if (prior is not null)
        {
            if (prior.Body != input.Body.Trim()) throw new TradeException("Идентификатор сообщения уже занят.", 409);
            return NoContent();
        }
        if (input.Body.TrimStart().StartsWith(EvidenceFiles.Prefix, StringComparison.Ordinal))
            throw new TradeException("Этот префикс зарезервирован для вложений.");
        deal.RecordMessage();
        db.ChatMessages.Add(new ChatMessage
        {
            DealId = id, SenderId = owner, Body = input.Body.Trim(), RequestId = input.RequestId
        });
        await service.SaveAsync(deal, owner, "CHAT", "Новое сообщение в чате сделки.", ct);
        return NoContent();
    }

    [HttpPost("deals/{id:guid}/feedback")]
    public async Task<IActionResult> Feedback(Guid id, SubmitFeedback input, CancellationToken ct)
    {
        var deal = await service.FindAsync(id, Owner, false, ct);
        if (deal.Status is not ("COMPLETED" or "CANCELLED"))
            throw new TradeException("Оставить отзыв можно после завершения сделки.", 409);
        db.Feedback.Add(new DealFeedback
        {
            DealId = id, AuthorId = Owner, RecipientId = Owner == deal.SellerId ? deal.BuyerId : deal.SellerId,
            Rating = input.Rating, Comment = input.Comment?.Trim() ?? ""
        });
        await service.SaveAsync(deal, Owner, "FEEDBACK", "Получен отзыв по сделке.", ct);
        return NoContent();
    }
}
