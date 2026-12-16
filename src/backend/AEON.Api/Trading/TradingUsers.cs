using AEON.Domain;
using AEON.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace AEON.Api;

internal static class TradingUsers
{
    internal static async Task RequireMarketAsync(AeonDb db, CancellationToken ct)
    {
        if (!await db.Assets.AnyAsync(a => a.AssetId == Sepolia.EtherId && a.IsActive &&
            a.AssetType == "NATIVE" && a.Network.IsActive && a.Network.IsTestnet &&
            a.Network.ChainId == Sepolia.ChainId, ct))
            throw new TradeException("Актив или сеть временно недоступны для новых сделок.", 409);
    }

    // Include the observed security status in the same optimistic transaction
    // as the money movement. A concurrent block changes Version and cancels it.
    internal static async Task<AppUser> ObserveAsync(AeonDb db, Guid id, CancellationToken ct,
        bool requireActive = true)
    {
        var user = await db.Users.SingleOrDefaultAsync(u => u.UserId == id, ct);
        if (user is null || requireActive && user.Status != "ACTIVE")
            throw new TradeException("Учётная запись недоступна.", 403);
        user.Touch();
        return user;
    }
}
