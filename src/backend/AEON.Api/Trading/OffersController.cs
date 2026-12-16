using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using AEON.Contracts;
using AEON.Domain;
using AEON.Infrastructure;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using static AEON.Api.TradeInputs;

namespace AEON.Api;

[Authorize, ApiController, TradeErrors]
[Route("api/v1/p2p/offers")]
public sealed class OffersController(AeonDb db, TradingService service, TimeProvider clock) : ControllerBase
{
    private Guid Owner => Guid.Parse(User.FindFirstValue("sub")!);

    [HttpGet]
    public async Task<IActionResult> Offers(CancellationToken ct, [FromQuery] string? side = null,
        [FromQuery] string? method = null, [FromQuery] decimal? fiatAmount = null, [FromQuery] bool mine = false,
        [FromQuery, Range(0, 3)] int minKyc = 0,
        [FromQuery, Range(0, int.MaxValue)] int offset = 0, [FromQuery, Range(1, 200)] int limit = 100)
    {
        var owner = Owner;
        var query = from o in db.Offers
                    join u in db.Users on o.OwnerId equals u.UserId
                    where u.KycLevel >= minKyc && (mine ? o.OwnerId == owner : o.Status == "ACTIVE" && u.Status == "ACTIVE" &&
                        db.Assets.Any(a => a.AssetId == o.AssetId && a.IsActive && a.Network.IsActive))
                    select new
                    {
                        o.OfferId, o.OwnerId, u.Nickname, u.KycLevel, o.Side, o.Price, o.TotalAmount,
                        availableAmount = mine || o.Side == "BUY" ? o.AvailableAmount :
                            Math.Min(o.AvailableAmount, db.AccountsLedger.Where(a => a.OwnerUserId == o.OwnerId &&
                                a.AssetId == o.AssetId).Select(a => a.Balance).FirstOrDefault()),
                        o.MinOrderFiat, o.MaxOrderFiat, o.PaymentWindowMin, o.Method, o.Terms, o.Status, o.CreatedAt,
                        positive = db.Feedback.Count(f => f.RecipientId == o.OwnerId && f.Rating == "POSITIVE"),
                        negative = db.Feedback.Count(f => f.RecipientId == o.OwnerId && f.Rating == "NEGATIVE")
                    };
        if (!mine) query = query.Where(o => o.availableAmount * o.Price >= o.MinOrderFiat);
        if (side is not null) query = query.Where(o => o.Side == side);
        if (method is not null) query = query.Where(o => o.Method == method);
        if (fiatAmount.HasValue)
            query = query.Where(o => o.MinOrderFiat <= fiatAmount && o.MaxOrderFiat >= fiatAmount &&
                o.availableAmount * o.Price >= fiatAmount);
        return Ok(await query.OrderBy(o => side == "BUY" ? -o.Price : o.Price).ThenByDescending(o => o.OfferId)
            .Skip(offset).Take(limit).ToArrayAsync(ct));
    }

    [HttpPost]
    public Task<IActionResult> Publish(PublishOffer input, CancellationToken ct) => PublishCore(input, null, ct);

    [HttpGet("{id:guid}")]
    public async Task<IActionResult> Own(Guid id, CancellationToken ct)
    {
        var offer = await db.Offers.AsNoTracking().SingleOrDefaultAsync(o => o.OwnerId == Owner && o.OfferId == id, ct);
        if (offer is null) return NotFound();
        return Ok(new { offer.OfferId, offer.Side, offer.Method, offer.Price,
            TotalAmount = offer.AvailableAmount, offer.MinOrderFiat, offer.MaxOrderFiat,
            offer.PaymentWindowMin, offer.Terms, offer.Status,
            Details = offer.EncryptedDetails == null ? "" : service.Payments.Unprotect(offer.EncryptedDetails) });
    }

    [HttpPost("{id:guid}/replace")]
    public Task<IActionResult> Replace(Guid id, PublishOffer input, CancellationToken ct) => PublishCore(input, id, ct);

    private async Task<IActionResult> PublishCore(PublishOffer input, Guid? replaces, CancellationToken ct)
    {
        var owner = Owner;
        var previous = replaces.HasValue ? await db.Offers.SingleOrDefaultAsync(o =>
            o.OfferId == replaces && o.OwnerId == owner, ct) : null;
        if (replaces.HasValue && previous is null) return NotFound();
        Amount(input.TotalAmount);
        var hash = replaces.HasValue ? Fingerprint(input.RequestId, new { Replaces = replaces, Input = input }) :
            Fingerprint(input.RequestId, input);
        var existing = await db.Offers.SingleOrDefaultAsync(o => o.OwnerId == owner && o.RequestId == input.RequestId, ct);
        if (existing is not null)
        {
            CheckReplay(existing.RequestHash, hash);
            return Ok(new { existing.OfferId });
        }
        await TradingUsers.ObserveAsync(db, owner, ct);
        await TradingUsers.RequireMarketAsync(db, ct);
        if (previous is not null && previous.Status is not ("ACTIVE" or "PAUSED"))
            throw new TradeException("Редактировать можно активное или приостановленное объявление.", 409);
        if (input.Price is <= 0 or > 1000000000m || input.MinOrderFiat <= 0 ||
            input.MinOrderFiat > input.MaxOrderFiat || input.MaxOrderFiat >
                decimal.Round(input.Price * input.TotalAmount, 2, MidpointRounding.AwayFromZero) ||
            new[] { input.MinOrderFiat, input.MaxOrderFiat, input.Price }.Any(n => decimal.Round(n, 2) != n))
            throw new TradeException("Проверьте цену и лимиты. Рубли указываются с точностью до копейки.");
        if (input.Side == "SELL" && !await db.AccountsLedger.AnyAsync(a =>
            a.OwnerUserId == owner && a.AssetId == Sepolia.EtherId && a.Balance >= input.TotalAmount, ct))
            throw new TradeException("Недостаточно доступных ETH для публикации объявления.", 409);
        var offer = new Offer
        {
            OwnerId = owner, Method = input.Method, Price = input.Price, Side = input.Side,
            Terms = input.Terms?.Trim() ?? "", AvailableAmount = input.TotalAmount, TotalAmount = input.TotalAmount,
            MinOrderFiat = input.MinOrderFiat, MaxOrderFiat = input.MaxOrderFiat, PaymentWindowMin = input.PaymentWindowMin,
            RequestId = input.RequestId, RequestHash = hash,
            EncryptedDetails = input.Side == "SELL" ? service.Payments.Protect(Details(input.Details)) : null
        };
        db.Offers.Add(offer);
        if (previous is not null)
        {
            previous.ChangeStatus("CLOSED", clock.GetUtcNow());
            db.Audit.Add(new AuditLog { ActorId = owner, Action = $"OFFER_REPLACED_BY_{offer.OfferId}", ResourceId = previous.OfferId });
        }
        db.Audit.Add(new AuditLog { ActorId = owner, Action = "OFFER_CREATE", ResourceId = offer.OfferId });
        await db.SaveChangesAsync(ct);
        return Ok(new { offer.OfferId });
    }

    [HttpPost("{id:guid}/status")]
    public async Task<IActionResult> Status(Guid id, OfferState input, CancellationToken ct)
    {
        var owner = Owner;
        var offer = await db.Offers.SingleOrDefaultAsync(o => o.OwnerId == owner && o.OfferId == id, ct);
        if (offer is null) return NotFound();
        if (offer.Status == "BLOCKED") return Forbid();
        await TradingUsers.ObserveAsync(db, owner, ct);
        offer.ChangeStatus(input.Status, clock.GetUtcNow());
        db.Audit.Add(new AuditLog { ActorId = owner, Action = $"OFFER_{input.Status}", ResourceId = offer.OfferId });
        await db.SaveChangesAsync(ct);
        return NoContent();
    }
}
