using AEON.Contracts;
using AEON.Domain;
using Microsoft.EntityFrameworkCore;

namespace AEON.Application;

public sealed class Portfolio(IAeonDb db)
{
    public Task<AssetInfo[]> AssetsAsync(CancellationToken ct) =>
        db.Assets.Where(a => a.IsActive && a.Network.IsActive)
            .OrderBy(a => a.Network.Code).ThenBy(a => a.Symbol)
            .Select(a => new AssetInfo(a.AssetId, a.NetworkId, a.Network.Code,
                a.Symbol, a.Name, a.Decimals, a.Network.IsTestnet, a.AssetType, a.ContractAddress,
                a.Network.Name, a.Network.ChainId,
                db.Assets.Where(n => n.NetworkId == a.NetworkId && n.AssetType == "NATIVE").Select(n => n.Symbol).First(),
                a.Network.ExplorerTxUrl))
            .ToArrayAsync(ct);

    public async Task<WalletInfo?> CreateAsync(Guid owner, CreateWalletRequest request, CancellationToken ct)
    {
        if (!await db.Networks.AnyAsync(n => n.NetworkId == request.NetworkId && n.IsActive, ct))
            return null;

        var wallet = new Wallet { OwnerUserId = owner, NetworkId = request.NetworkId, Label = request.Label.Trim() };
        db.Wallets.Add(wallet);
        await db.SaveChangesAsync(ct);
        return ToInfo(wallet);
    }

    public Task<WalletInfo[]> ListAsync(Guid owner, CancellationToken ct) =>
        db.Wallets.AsNoTracking().Where(w => w.OwnerUserId == owner)
            .OrderByDescending(w => w.CreatedAt).Select(w => ToInfo(w)).ToArrayAsync(ct);

    public Task<WalletInfo?> GetAsync(Guid owner, Guid id, CancellationToken ct) =>
        db.Wallets.AsNoTracking().Where(w => w.OwnerUserId == owner && w.WalletId == id)
            .Select(w => ToInfo(w)).SingleOrDefaultAsync(ct);

    private static WalletInfo ToInfo(Wallet w) =>
        new(w.WalletId, w.NetworkId, w.Label, w.CustodyType, w.Status, w.CreatedAt);
}
