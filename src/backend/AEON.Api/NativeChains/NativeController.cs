using System.ComponentModel.DataAnnotations;
using System.Globalization;
using System.Security.Claims;
using AEON.Domain;
using AEON.Infrastructure;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace AEON.Api;

public record AddNativeWatch([Required, MaxLength(100)] string Address, [Required, MaxLength(100)] string Label);

public static class NativeChainsSetup
{
    public static IServiceCollection AddNativeChains(this IServiceCollection services, IConfiguration config) => services;
}

[Authorize, ApiController, Route("api/v1/native/wallets/{walletId:guid}/addresses")]
public sealed class NativeController(AeonDb db) : ControllerBase
{
    private Guid Owner => Guid.Parse(User.FindFirstValue("sub")!);
    private Task<Wallet?> Find(Guid id, CancellationToken ct) => db.Wallets.AsNoTracking().Include(w => w.Network)
        .SingleOrDefaultAsync(w => w.WalletId == id && w.OwnerUserId == Owner && w.Status == "ACTIVE" &&
            w.Network.IsActive && w.Network.IsTestnet &&
            (w.Network.Code == "SOL_DEVNET" && w.Network.Family == "SOLANA" ||
             w.Network.Code == "BTC_TESTNET" && w.Network.Family == "BITCOIN"), ct);
    private static string Units(decimal value, short network) =>
        (value / (network == 4 ? 1_000_000_000m : 100_000_000m)).ToString("0.#########", CultureInfo.InvariantCulture);
    private static object View(NativeWatchAddress a) => new
    {
        a.AddressId, a.Address, a.Label, WatchOnly = true, a.CreatedAt, a.Error, HistoryLimited = true,
        Balance = a.UpdatedAt is null ? null : new
        {
            Confirmed = Units(a.ConfirmedUnits,a.NetworkId), Pending = Units(a.PendingUnits,a.NetworkId),
            UpdatedAt = a.UpdatedAt, a.BlockNumber
        }
    };

    [HttpGet]
    public async Task<IActionResult> List(Guid walletId, CancellationToken ct)
    {
        if (await Find(walletId, ct) is null) return NotFound();
        return Ok((await db.NativeAddresses.AsNoTracking().Where(a => a.WalletId == walletId)
            .OrderBy(a => a.CreatedAt).ToArrayAsync(ct)).Select(View));
    }

    [HttpPost]
    public async Task<IActionResult> Add(Guid walletId, AddNativeWatch request, CancellationToken ct)
    {
        if (User.HasClaim("demo", "true")) return Forbid();
        var wallet = await Find(walletId, ct);
        if (wallet is null) return NotFound();
        var canonical = NativeAddressFormat.Normalize(wallet.Network.Family, request.Address.Trim());
        if (canonical is null) return Problem(statusCode:400,title:"Неверный адрес выбранной тестовой сети.");
        if (await db.NativeAddresses.AnyAsync(a => a.WalletId == walletId && a.Address == canonical, ct)) return Conflict();
        if (await db.NativeAddresses.CountAsync(a => a.WalletId == walletId, ct) >= 20)
            return Problem(statusCode:409,title:"В кошельке допустимо до 20 наблюдаемых адресов.");
        var user = await db.Users.SingleAsync(u => u.UserId == Owner, ct);
        if (user.Status != "ACTIVE") return Forbid();
        user.Touch();
        var address = new NativeWatchAddress { WalletId = walletId, NetworkId = wallet.NetworkId,
            Address = canonical, Label = request.Label.Trim() };
        db.NativeAddresses.Add(address);
        db.Audit.Add(new AuditLog { ActorId = Owner, Action = "WATCH_ADDRESS_ADDED", ResourceId = address.AddressId });
        await db.SaveChangesAsync(ct);
        return CreatedAtAction(nameof(List), new { walletId }, View(address));
    }

    [HttpGet("{addressId:guid}/transfers")]
    public async Task<IActionResult> Transfers(Guid walletId, Guid addressId, CancellationToken ct,
        [FromQuery, Range(0,int.MaxValue)] int offset = 0, [FromQuery, Range(1,100)] int limit = 25)
    {
        if (await Find(walletId, ct) is null) return NotFound();
        var address = await db.NativeAddresses.AsNoTracking().SingleOrDefaultAsync(a => a.WalletId == walletId && a.AddressId == addressId,ct);
        if (address is null) return NotFound();
        var rows = await db.NativeTransfers.AsNoTracking().Where(t => t.AddressId == addressId)
            .OrderByDescending(t => t.BlockTime).ThenByDescending(t => t.TransferId).Skip(offset).Take(limit).ToArrayAsync(ct);
        return Ok(rows.Select(t => new { t.TxHash, Direction = t.DeltaUnits > 0 ? "IN" : t.DeltaUnits < 0 ? "OUT" : "SELF",
            Amount = Units(Math.Abs(t.DeltaUnits),address.NetworkId), t.Status, CreatedAt = t.BlockTime, t.BlockNumber, NetChange = true }));
    }
}
