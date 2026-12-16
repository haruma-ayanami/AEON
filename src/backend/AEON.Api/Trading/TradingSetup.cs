using System.Security.Claims;
using System.Security.Cryptography;
using System.Text.Json;
using AEON.Domain;
using AEON.Infrastructure;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace AEON.Api;

public static class TradingSetup
{
    internal const string PaymentKey = "AEON.P2P.TestPayment.v1";

    public static IServiceCollection AddTrading(this IServiceCollection services)
    {
        services.AddSignalR();
        services.AddSingleton<EvidenceFiles>();
        services.AddScoped<TradingService>();
        services.AddHostedService<PaymentTimeoutService>();
        return services;
    }

    public static async Task SeedAsync(AeonDb db, IDataProtectionProvider protection, Guid aliceId, Guid bobId,
        CancellationToken ct = default)
    {
        var ledger = new TradingLedger(db);
        foreach (var id in new[] { aliceId, bobId })
        {
            await ledger.ClaimAsync(id, ct);
            await db.SaveChangesAsync(ct);
        }

        var protector = protection.CreateProtector(PaymentKey);
        foreach (var (owner, side, price, method, key) in new[]
        {
            (aliceId, "SELL", 253000m, "SBP", "c5070f90-e3dc-4740-9cb4-830ad96e3441"),
            (bobId, "BUY", 249000m, "BANK_CARD", "c5070f90-e3dc-4740-9cb4-830ad96e3442"),
            (bobId, "SELL", 254500m, "BANK_CARD", "c5070f90-e3dc-4740-9cb4-830ad96e3443"),
            (aliceId, "BUY", 248500m, "SBP", "c5070f90-e3dc-4740-9cb4-830ad96e3444")
        })
        {
            var requestId = Guid.Parse(key);
            if (await db.Offers.AnyAsync(o => o.OwnerId == owner && o.RequestId == requestId, ct)) continue;
            db.Offers.Add(new Offer
            {
                OwnerId = owner, Method = method, Side = side, Price = price,
                RequestId = requestId, RequestHash = "demo", PaymentWindowMin = 30,
                Terms = "Учебная сделка. Подтвердите оплату в приложении без перевода реальных денег.",
                MinOrderFiat = 100, MaxOrderFiat = 100000, TotalAmount = 2m, AvailableAmount = 2m,
                EncryptedDetails = side == "SELL" ? protector.Protect("Демо-банк AEON • учебная оплата") : null
            });
        }
        await db.SaveChangesAsync(ct);
    }
}

[Authorize]
public sealed class P2PHub(AeonDb db) : Hub
{
    public async Task Watch(Guid dealId)
    {
        var user = Context.User!;
        var id = Guid.Parse(user.FindFirstValue("sub")!);
        var moderator = user.IsInRole("ADMIN") || user.IsInRole("ARBITER");
        if (!await db.Deals.AnyAsync(d => d.DealId == dealId &&
            (d.BuyerId == id || d.SellerId == id || (moderator && d.Status == "DISPUTE")), Context.ConnectionAborted))
            throw new HubException("Сделка недоступна.");
        await Groups.AddToGroupAsync(Context.ConnectionId, dealId.ToString(), Context.ConnectionAborted);
    }
}

[AttributeUsage(AttributeTargets.Class)]
internal sealed class TradeErrorsAttribute : ExceptionFilterAttribute
{
    public override void OnException(ExceptionContext context)
    {
        var databaseError = context.Exception as PostgresException
            ?? (context.Exception as DbUpdateException)?.InnerException as PostgresException;
        if (databaseError?.SqlState is PostgresErrorCodes.DeadlockDetected or PostgresErrorCodes.SerializationFailure)
        {
            context.Result = new ObjectResult(new ProblemDetails
            {
                Status = 409, Title = "Конфликт одновременных операций. Обновите состояние и повторите запрос."
            }) { StatusCode = 409 };
            context.ExceptionHandled = true;
            return;
        }
        if (context.Exception is not TradeException ex) return;
        context.Result = new ObjectResult(new ProblemDetails { Status = ex.Status, Title = ex.Message })
            { StatusCode = ex.Status };
        context.ExceptionHandled = true;
    }
}

internal static class TradeInputs
{
    public static string Fingerprint(Guid requestId, object request)
    {
        if (requestId == Guid.Empty) throw new TradeException("Не задан идентификатор запроса.");
        return Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(request)));
    }

    public static void CheckReplay(string? original, string hash)
    {
        if (original != hash) throw new TradeException("Идентификатор уже использован для другого запроса.", 409);
    }

    public static void Amount(decimal value)
    {
        if (value is <= 0 or > 1000000m || decimal.Round(value, 8) != value)
            throw new TradeException("Укажите положительную сумму ETH до 1 000 000, не более 8 знаков после запятой.");
    }

    public static string Details(string? value) =>
        string.IsNullOrWhiteSpace(value) || value.Length > 500
            ? throw new TradeException("Укажите учебные реквизиты до 500 символов.")
            : value.Trim();
}
