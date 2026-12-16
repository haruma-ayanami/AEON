using System.Globalization;
using AEON.Contracts;
using AEON.Domain;
using Microsoft.EntityFrameworkCore;

namespace AEON.Application;

public interface IEthereumSignatures
{
    string? Normalize(string address);
    bool Verify(string message, string signature, string address);
}

public interface IAddressProofs
{
    AddressChallenge Issue(Guid owner, Guid walletId, string address, long chainId);
    string? Verify(Guid owner, Guid walletId, AddressProof proof, long chainId);
}

public sealed class ChainPortfolio(IAeonDb db, TimeProvider clock)
{
    public Task<Wallet?> FindAsync(Guid owner, Guid id, CancellationToken ct) =>
        db.Wallets.AsNoTracking().Include(w => w.Network).SingleOrDefaultAsync(w => w.WalletId == id &&
            w.OwnerUserId == owner && w.CustodyType == "NON_CUSTODIAL" &&
            w.Network.Family == "EVM" && w.Network.ChainId != null && w.Network.IsTestnet &&
            w.Network.IsActive && w.Status == "ACTIVE", ct);

    public async Task<AddressInfo> LinkAsync(Wallet wallet, string address, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        var linked = new WalletAddress
        {
            WalletId = wallet.WalletId, NetworkId = wallet.NetworkId, Address = address,
            OwnershipVerifiedAt = now, CreatedAt = now
        };
        db.Addresses.Add(linked);
        await db.SaveChangesAsync(ct);
        return new AddressInfo(linked.AddressId, address, now, null, []);
    }

    public Task<bool> IsLinkedAsync(short networkId, string address, CancellationToken ct) =>
        db.Addresses.AnyAsync(a => a.NetworkId == networkId && a.Address == address, ct);

    private IQueryable<WalletAddress> Owned(Guid owner, Guid walletId) =>
        db.Addresses.AsNoTracking().Where(a => a.WalletId == walletId && a.Wallet.OwnerUserId == owner)
            .Include(a => a.Balances);

    public async Task<AddressInfo[]> ListAsync(Guid owner, Guid walletId, CancellationToken ct)
    {
        var addresses = await Owned(owner, walletId).OrderBy(a => a.CreatedAt).ToArrayAsync(ct);
        var assets = await db.Assets.Where(a => db.Wallets.Any(w => w.WalletId == walletId &&
            w.OwnerUserId == owner && w.NetworkId == a.NetworkId) && a.IsActive)
            .OrderBy(a => a.AssetId).ToArrayAsync(ct);
        return addresses.Select(a =>
        {
            var native = assets.SingleOrDefault(asset => asset.AssetType == "NATIVE");
            var balance = a.Balances.SingleOrDefault(b => b.AssetId == native?.AssetId);
            return new AddressInfo(a.AddressId, a.Address, a.OwnershipVerifiedAt,
                balance is null ? null : new BalanceInfo(native!.Symbol, Format(balance.Balance),
                    balance.FirstBlock, balance.BlockNumber, balance.UpdatedAt),
                assets.Select(asset =>
                {
                    var state = a.Balances.SingleOrDefault(b => b.AssetId == asset.AssetId);
                    return new AssetBalanceInfo(asset.AssetId, asset.Symbol,
                        state is null ? null : Format(state.Balance), state?.FirstBlock, state?.BlockNumber, state?.UpdatedAt);
                }).ToArray());
        }).ToArray();
    }

    public async Task<TransferInfo[]?> TransfersAsync(Guid owner, Guid walletId, Guid addressId,
        int offset, int limit, CancellationToken ct, int assetId = 0)
    {
        var address = await Owned(owner, walletId).SingleOrDefaultAsync(a => a.AddressId == addressId, ct);
        if (address is null) return null;
        var asset = await db.Assets.SingleOrDefaultAsync(a => a.NetworkId == address.NetworkId && a.IsActive &&
            (assetId == 0 ? a.AssetType == "NATIVE" : a.AssetId == assetId), ct);
        if (asset is null) return [];
        var balance = address.Balances.SingleOrDefault(b => b.AssetId == assetId);
        if (balance is null) return [];

        var rows = await db.Transfers.AsNoTracking().Include(t => t.Transaction)
            .Where(t => t.AssetId == balance.AssetId && t.Transaction.NetworkId == address.NetworkId &&
                t.Transaction.BlockNumber >= balance.FirstBlock && t.Transaction.BlockNumber <= balance.BlockNumber &&
                (t.FromAddress == address.Address || t.ToAddress == address.Address))
            .OrderByDescending(t => t.Transaction.BlockNumber).ThenByDescending(t => t.TransferId)
            .Skip(offset).Take(limit).ToArrayAsync(ct);
        return rows.Select(t => new TransferInfo(t.Transaction.TxHash, t.Transaction.BlockNumber,
            t.Transaction.BlockTime, t.FromAddress, t.ToAddress,
            t.FromAddress == t.ToAddress ? "SELF" : t.FromAddress == address.Address ? "OUT" : "IN",
            Format(t.Amount), asset.Symbol, asset.AssetId, asset.Decimals, t.Position)).ToArray();
    }

    private static string Format(decimal amount) => amount.ToString("0.##################", CultureInfo.InvariantCulture);
}
