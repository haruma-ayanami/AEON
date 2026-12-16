using AEON.Domain;
using AEON.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Nethereum.Util;
using Microsoft.Extensions.Configuration;

namespace AEON.Worker;

internal sealed class BlockScanner(AeonDb db, SepoliaRpc rpc, ILogger<BlockScanner> log, IConfiguration config)
{
    private const int BlocksPerBatch = 16;

    public async Task<bool> ScanAsync(CancellationToken ct)
    {
        var networkCode = config["Ethereum:NetworkCode"] ?? "ETH_SEPOLIA";
        var network = await db.Networks.AsNoTracking().SingleOrDefaultAsync(n => n.Code == networkCode &&
            n.Family == "EVM" && n.IsTestnet && n.IsActive && n.ChainId != null, ct)
            ?? throw new InvalidDataException("Selected EVM test network is missing or disabled.");
        var assets = await db.Assets.AsNoTracking().Where(a => a.NetworkId == network.NetworkId &&
            a.IsActive && (a.AssetType == "NATIVE" || a.AssetType == "ERC20"))
            .OrderBy(a => a.AssetId).ToArrayAsync(ct);
        var addresses = await db.Addresses.Include(a => a.Balances)
            .Where(a => a.NetworkId == network.NetworkId &&
                a.Status == "ACTIVE" && a.Wallet.Status == "ACTIVE").ToArrayAsync(ct);
        if (addresses.Length == 0 || assets.Length == 0) return false;
        var head = await rpc.FinalizedHeightAsync(network.ChainId!.Value, ct);

        // Each (address, asset) has its own checkpoint. Adding a token never rewinds ETH.
        foreach (var asset in assets)
        {
            AddressBalance? State(WalletAddress a) => a.Balances.SingleOrDefault(b => b.AssetId == asset.AssetId);
            var pending = addresses.Where(a => a.NetworkId == asset.NetworkId && State(a)?.BlockNumber != head).ToArray();
            if (pending.Length == 0) continue;
            if (pending.Any(a => State(a)?.BlockNumber > head))
                throw new InvalidDataException("RPC is behind the stored finalized height.");
            long Next(WalletAddress a) => State(a)?.BlockNumber + 1 ?? head;
            var start = pending.Min(Next);
            var group = pending.Where(a => Next(a) == start).ToArray();
            var watched = group.Select(a => a.Address).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var end = Math.Min(head, start + BlocksPerBatch - 1);
            var block = await rpc.BlockAsync(start, ct);
            if (group.Any(a => State(a) is { } state && state.BlockHash != block.ParentHash))
                throw new InvalidDataException("Finalized chain diverged from the stored checkpoint.");
            var rows = new List<ObservedTransfer>();
            while (true)
            {
                if (asset.AssetType == "ERC20")
                    rows.AddRange(await rpc.TokenTransfersAsync(asset, block, watched, ct));
                else
                    rows.AddRange(await NativeTransfersAsync(block, asset.Decimals, watched, ct));
                if (block.Number == end) break;
                var next = await rpc.BlockAsync(block.Number + 1, ct);
                if (next.ParentHash != block.Hash) throw new InvalidDataException("Discontinuous finalized blocks.");
                block = next;
            }

            var hashes = rows.Select(r => r.Hash).Distinct().ToArray();
            var txs = await db.Transactions.Where(t => t.NetworkId == asset.NetworkId && hashes.Contains(t.TxHash))
                .ToDictionaryAsync(t => t.TxHash, ct);
            var ids = txs.Values.Select(t => t.TxId).ToArray();
            var existing = (await db.Transfers.Where(t => ids.Contains(t.TxId))
                .Select(t => new { t.TxId, t.Position }).ToArrayAsync(ct)).Select(t => (t.TxId, t.Position)).ToHashSet();
            foreach (var row in rows.DistinctBy(r => (r.Hash, r.Position)))
            {
                if (!txs.TryGetValue(row.Hash, out var tx))
                {
                    tx = new ChainTransaction { NetworkId = asset.NetworkId, TxHash = row.Hash,
                        BlockNumber = row.Block.Number, BlockHash = row.Block.Hash, BlockTime = row.Block.Time };
                    txs[row.Hash] = tx;
                }
                else if (tx.BlockHash != row.Block.Hash)
                    throw new InvalidDataException("Stored transaction conflicts with finalized block.");
                if (!existing.Add((tx.TxId, row.Position))) continue;
                db.Transfers.Add(new ChainTransfer
                {
                    Transaction = tx, TxId = tx.TxId, AssetId = asset.AssetId, Position = row.Position,
                    FromAddress = row.From, ToAddress = row.To, Amount = row.Amount
                });
            }

            foreach (var address in group)
            {
                var value = await rpc.BalanceAsync(address.Address, asset, block, ct);
                var state = State(address);
                if (state is null)
                {
                    state = new AddressBalance { AddressId = address.AddressId, AssetId = asset.AssetId,
                        FirstBlock = start, BlockHash = block.Hash };
                    address.Balances.Add(state);
                }
                state.Balance = value;
                state.BlockNumber = end;
                state.BlockHash = block.Hash;
                state.UpdatedAt = DateTimeOffset.UtcNow;
            }
            await db.SaveChangesAsync(ct);
            log.LogInformation("{Network} asset {Asset} blocks {First}–{Last}, {Count} addresses",
                network.Code, asset.AssetId, start, end, group.Length);
            return true; // Re-evaluate the head and remaining assets on the next bounded iteration.
        }
        return false;
    }

    private async Task<ObservedTransfer[]> NativeTransfersAsync(Block block, short decimals, HashSet<string> watched, CancellationToken ct)
    {
        var rows = new List<ObservedTransfer>();
        foreach (var tx in block.Transactions.EnumerateArray())
        {
            var from = tx.GetProperty("from").GetString() ?? throw new InvalidDataException("Missing sender.");
            var to = tx.GetProperty("to").GetString();
            if (to is null || (!watched.Contains(from) && !watched.Contains(to))) continue;
            var value = EvmUnits.ToDecimal(EvmUnits.Parse(tx.GetProperty("value").GetString()!), decimals);
            if (value == 0) continue;
            var hash = SepoliaRpc.Hash(tx, "hash");
            if (!await rpc.SucceededAsync(hash, block, ct)) continue;
            rows.Add(new(hash, -1, AddressUtil.Current.ConvertToChecksumAddress(from),
                AddressUtil.Current.ConvertToChecksumAddress(to), value, block));
        }
        return rows.ToArray();
    }
}
