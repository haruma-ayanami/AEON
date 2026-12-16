using AEON.Domain;
using AEON.Contracts;
using AEON.Application;
using AEON.Infrastructure;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using static AEON.Api.TradeInputs;

namespace AEON.Api;

public sealed class TradingService(AeonDb db, IDataProtectionProvider protection, TimeProvider clock, ISecondFactor factor,
    IHubContext<P2PHub> hub, ILogger<TradingService> log)
{
    internal IDataProtector Payments { get; } = protection.CreateProtector(TradingSetup.PaymentKey);

    internal async Task<AppUser> ConfirmAsync(Guid owner, string? code, CancellationToken ct)
    {
        var user = await db.Users.SingleAsync(u => u.UserId == owner, ct);
        if (user.Status != "ACTIVE") throw new TradeException("Учётная запись недоступна.", 403);
        if (user.TwoFactorEnabled && !factor.Verify(user, code))
            throw new TradeException("Укажите новый код из приложения для аутентификации.", 403);
        // Protect the consumed TOTP step, the daily limit and concurrent security changes.
        user.Touch();
        return user;
    }

    public async Task<Guid> OpenAsync(Guid actor, OpenDeal input, CancellationToken ct)
    {
        Amount(input.Amount);
        var hash = Fingerprint(input.RequestId, input);
        var existing = await db.Deals.SingleOrDefaultAsync(d => d.TakerId == actor && d.RequestId == input.RequestId, ct);
        if (existing is not null)
        {
            CheckReplay(existing.RequestHash, hash);
            return existing.DealId;
        }
        await TradingUsers.ObserveAsync(db, actor, ct);
        await TradingUsers.RequireMarketAsync(db, ct);
        var offer = await db.Offers.SingleOrDefaultAsync(o => o.OfferId == input.OfferId &&
            db.Users.Any(u => u.UserId == o.OwnerId && u.Status == "ACTIVE"), ct)
            ?? throw new TradeException("Объявление недоступно.", 404);
        if (offer.OwnerId == actor) throw new TradeException("Нельзя откликнуться на своё объявление.");
        await TradingUsers.ObserveAsync(db, offer.OwnerId, ct);
        var selling = offer.Side == "SELL";
        var now = clock.GetUtcNow();
        var deal = new Deal
        {
            OfferId = input.OfferId, TakerId = actor, RequestId = input.RequestId, RequestHash = hash,
            BuyerId = selling ? actor : offer.OwnerId, SellerId = selling ? offer.OwnerId : actor,
            Price = offer.Price, Amount = input.Amount, FiatAmount = offer.Reserve(input.Amount, now),
            Method = offer.Method, CreatedAt = now, PaymentDeadlineAt = now.AddMinutes(offer.PaymentWindowMin),
            EncryptedDetails = selling ? offer.EncryptedDetails! : Payments.Protect(Details(input.Details))
        };
        db.Deals.Add(deal);
        db.DealHistory.Add(new DealStatusHistory
        {
            DealId = deal.DealId, ActorUserId = actor, ToStatus = "CREATED", CreatedAt = now
        });
        db.DealHistory.Add(deal.Transition("ESCROW_LOCKED", actor, now));
        var lockId = await new TradingLedger(db).MoveAsync(deal.SellerId, null, deal.Amount, "ESCROW_LOCK",
            $"lock:{deal.DealId:N}", "Резервирование ETH по сделке", deal.DealId, null, ct);
        db.Escrows.Add(new Escrow
        {
            DealId = deal.DealId, LockJournalId = lockId, Amount = deal.Amount, LockedAt = now
        });
        await SaveAsync(deal, actor, "ESCROW_LOCK", "Создана сделка. Учебные ETH зарезервированы.", ct);
        return deal.DealId;
    }

    internal async Task<Deal> FindAsync(Guid id, Guid actor, bool arbiter, CancellationToken ct)
    {
        var deal = await db.Deals.SingleOrDefaultAsync(d => d.DealId == id, ct);
        if (deal is null || !(deal.Participates(actor) ||
            arbiter && (deal.Status == "DISPUTE" || await db.Disputes.AnyAsync(s => s.DealId == id && s.ArbiterId == actor, ct))))
            throw new TradeException("Сделка не найдена.", 404);
        return deal;
    }

    internal async Task PaidAsync(Deal deal, Guid actor, CancellationToken ct)
    {
        db.DealHistory.Add(deal.Transition("PAYMENT_SENT", actor, clock.GetUtcNow()));
        await SaveAsync(deal, actor, "PAYMENT_SENT", "Покупатель отметил оплату. Проверьте поступление.", ct);
    }

    internal async Task DisputeAsync(Deal deal, Guid actor, string reason, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        db.DealHistory.Add(deal.Transition("DISPUTE", actor, now));
        db.Disputes.Add(new Dispute
        {
            DealId = deal.DealId, OpenedBy = actor, OpenedAt = now, Description = reason.Trim()
        });
        await SaveAsync(deal, actor, "DISPUTE", "Открыт спор. Средства остаются заблокированными.", ct);
    }

    internal async Task ResolveAsync(Deal deal, Guid actor, ResolveDeal input, CancellationToken ct)
    {
        if (deal.Participates(actor)) throw new TradeException("Нельзя разрешать свой спор.", 403);
        var dispute = await db.Disputes.SingleOrDefaultAsync(d => d.DealId == deal.DealId && d.Status == "OPEN", ct)
            ?? throw new TradeException("Открытый спор не найден.", 409);
        dispute.ArbiterId = actor;
        dispute.Resolution = input.Resolution;
        dispute.ResolutionComment = input.Comment.Trim();
        dispute.ResolvedAt = clock.GetUtcNow();
        dispute.Status = "RESOLVED";
        await SettleAsync(deal, actor, input.Resolution == "RELEASE_TO_BUYER", true, ct);
    }

    internal async Task SettleAsync(Deal deal, Guid? actor, bool release, bool arbitration, CancellationToken ct)
    {
        if ((deal.Status == "DISPUTE") != arbitration)
            throw new TradeException("Во время спора решение принимает арбитр.", 409);
        var reason = release ? null : arbitration ? "DISPUTE_REFUND" :
            actor is null ? "PAYMENT_TIMEOUT" : "BUYER_CANCELLED";
        var now = clock.GetUtcNow();
        db.DealHistory.Add(deal.Transition(release ? "COMPLETED" : "CANCELLED", actor, now, reason));
        var escrow = await db.Escrows.SingleAsync(e => e.DealId == deal.DealId, ct);
        if (escrow.Status != "LOCKED" || escrow.Amount != deal.Amount)
            throw new TradeException("Эскроу уже закрыто или сумма не совпадает.", 409);
        if (!release)
        {
            var offer = await db.Offers.SingleAsync(o => o.OfferId == deal.OfferId, ct);
            offer.Restore(deal.Amount, now);
        }
        var operation = release ? "ESCROW_RELEASE" : "ESCROW_REFUND";
        var text = release ? "ETH перечислены покупателю." :
            reason == "PAYMENT_TIMEOUT" ? "Время оплаты истекло. ETH возвращены продавцу." : "ETH возвращены продавцу.";
        escrow.SettleJournalId = await new TradingLedger(db).MoveAsync(null,
            release ? deal.BuyerId : deal.SellerId, deal.Amount, operation,
            $"settle:{deal.DealId:N}", text, deal.DealId, null, ct);
        escrow.Status = release ? "RELEASED" : "REFUNDED";
        escrow.SettledAt = now;
        await SaveAsync(deal, actor, operation, text, ct);
    }

    internal async Task SaveAsync(Deal deal, Guid? actor, string action, string message, CancellationToken ct)
    {
        if (actor.HasValue) await TradingUsers.ObserveAsync(db, actor.Value, ct);
        if (actor.HasValue && action != "CHAT")
            db.Audit.Add(new AuditLog { ActorId = actor.Value, Action = action, ResourceId = deal.DealId });
        foreach (var id in new[] { deal.BuyerId, deal.SellerId })
        {
            if (id == actor) continue;
            db.Notifications.Add(new Notification
            {
                UserId = id, Title = deal.DealNumber == 0 ? "Новая сделка P2P" : $"Сделка №{deal.DealNumber}",
                Body = message, ResourceId = deal.DealId, Kind = "P2P"
            });
        }

        // All balance deltas, escrow, audit, notifications and status changes share a single EF transaction.
        await db.SaveChangesAsync(ct);
        try { await hub.Clients.Group(deal.DealId.ToString()).SendAsync("changed", deal.DealId, ct); }
        catch (Exception ex) { log.LogWarning(ex, "Unable to deliver deal change {DealId}", deal.DealId); }
    }
}

internal sealed class PaymentTimeoutService(IServiceScopeFactory scopes, TimeProvider clock,
    ILogger<PaymentTimeoutService> log) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(10), clock);
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                var db = scope.ServiceProvider.GetRequiredService<AeonDb>();
                var service = scope.ServiceProvider.GetRequiredService<TradingService>();
                var now = clock.GetUtcNow();
                var ids = await db.Deals.Where(d => d.Status == "ESCROW_LOCKED" && d.PaymentDeadlineAt <= now)
                    .OrderBy(d => d.PaymentDeadlineAt).Take(100).Select(d => d.DealId).ToArrayAsync(stoppingToken);
                foreach (var id in ids)
                {
                    try
                    {
                        var deal = await db.Deals.SingleOrDefaultAsync(d =>
                            d.DealId == id && d.Status == "ESCROW_LOCKED", stoppingToken);
                        if (deal is not null) await service.SettleAsync(deal, null, false, false, stoppingToken);
                    }
                    catch (DbUpdateConcurrencyException) { log.LogDebug("Concurrent settlement for {Id}", id); }
                    catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
                    {
                        log.LogWarning(ex, "Unable to settle deal {Id}", id);
                    }
                    finally { db.ChangeTracker.Clear(); }
                }
            }
            catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
            {
                log.LogWarning(ex, "Failed to fetch expired deals");
            }
        }
    }
}
