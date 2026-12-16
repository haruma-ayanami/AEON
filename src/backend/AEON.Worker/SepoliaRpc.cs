using System.Text.Json;
using AEON.Domain;
using AEON.Infrastructure;
using Nethereum.Util;

namespace AEON.Worker;

internal sealed record Block(long Number, string Hash, string ParentHash, DateTimeOffset Time, JsonElement Transactions);
internal sealed record ObservedTransfer(string Hash, int Position, string From, string To, decimal Amount, Block Block);

internal sealed class SepoliaRpc(HttpClient http)
{
    private readonly EvmRpc rpc = new(http);
    private const string TransferTopic = "0xddf252ad1be2c89b69c2b068fc378daa952ba7f163c4a11628f55a4df523b3ef";

    public async Task<long> FinalizedHeightAsync(long chainId, CancellationToken ct)
    {
        if (Number(await rpc.CallAsync("eth_chainId", [], ct)) != chainId)
            throw new InvalidDataException("RPC is not connected to the selected EVM network.");
        var head = await rpc.CallAsync("eth_getBlockByNumber", ["finalized", false], ct);
        return Number(head.GetProperty("number"));
    }

    public async Task<Block> BlockAsync(long number, CancellationToken ct)
    {
        var block = await rpc.CallAsync("eth_getBlockByNumber", [$"0x{number:x}", true], ct);
        if (Number(block.GetProperty("number")) != number) throw new InvalidDataException("Unexpected height.");
        return new Block(number, Hash(block, "hash"), Hash(block, "parentHash"),
            DateTimeOffset.FromUnixTimeSeconds(Number(block.GetProperty("timestamp"))), block.GetProperty("transactions"));
    }

    public async Task<bool> SucceededAsync(string hash, Block block, CancellationToken ct)
    {
        var receipt = await rpc.CallAsync("eth_getTransactionReceipt", [hash], ct);
        if (Hash(receipt, "transactionHash") != hash || Hash(receipt, "blockHash") != block.Hash ||
            Number(receipt.GetProperty("blockNumber")) != block.Number)
            throw new InvalidDataException("Receipt does not match the finalized block.");
        return Number(receipt.GetProperty("status")) switch
        { 0 => false, 1 => true, _ => throw new InvalidDataException("Unknown receipt status.") };
    }

    public async Task<decimal> BalanceAsync(string address, Asset asset, Block block, CancellationToken ct)
    {
        object state = new { blockHash = block.Hash, requireCanonical = true };
        var value = asset.AssetType == "NATIVE"
            ? await rpc.CallAsync("eth_getBalance", [address, state], ct)
            : await rpc.CallAsync("eth_call", [new { to = asset.ContractAddress,
                data = "0x70a08231" + address[2..].PadLeft(64, '0') }, state], ct);
        if (asset.AssetType == "ERC20" && value.GetString()?.Length != 66)
            throw new InvalidDataException("Invalid balanceOf result.");
        return EvmUnits.ToDecimal(EvmUnits.Parse(value.GetString()!), asset.Decimals);
    }

    public async Task<ObservedTransfer[]> TokenTransfersAsync(Asset asset, Block block,
        HashSet<string> watched, CancellationToken ct)
    {
        var topics = watched.Select(a => "0x" + a[2..].ToLowerInvariant().PadLeft(64, '0')).ToArray();
        var rows = new Dictionary<(string, int), ObservedTransfer>();
        // Chunk addresses to keep providers' topic OR limits and requests bounded.
        foreach (var group in topics.Chunk(100))
        foreach (var from in new[] { true, false })
        {
            object?[] filterTopics = from ? [TransferTopic, group] : [TransferTopic, null, group];
            var logs = await rpc.CallAsync("eth_getLogs", [new
                { blockHash = block.Hash, address = asset.ContractAddress, topics = filterTopics }], ct);
            if (logs.ValueKind != JsonValueKind.Array) throw new InvalidDataException("Invalid logs result.");
            foreach (var item in logs.EnumerateArray())
            {
                if (item.GetProperty("removed").GetBoolean() || Hash(item, "blockHash") != block.Hash ||
                    Number(item.GetProperty("blockNumber")) != block.Number ||
                    !string.Equals(item.GetProperty("address").GetString(), asset.ContractAddress, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("Log does not match finalized contract block.");
                var eventTopics = item.GetProperty("topics").EnumerateArray().Select(t => t.GetString()!).ToArray();
                if (eventTopics.Length != 3 || !string.Equals(eventTopics[0], TransferTopic, StringComparison.OrdinalIgnoreCase))
                    continue; // NFT Transfer has four topics and is not an ERC-20 transfer.
                string Address(string topic)
                {
                    if (topic.Length != 66 || !topic.StartsWith("0x") || !topic[2..26].All(c => c == '0') ||
                        !topic.Skip(2).All(Uri.IsHexDigit)) throw new InvalidDataException("Invalid address topic.");
                    return AddressUtil.Current.ConvertToChecksumAddress("0x" + topic[26..]);
                }
                var sender = Address(eventTopics[1]);
                var recipient = Address(eventTopics[2]);
                if (!watched.Contains(sender) && !watched.Contains(recipient)) continue;
                var hash = Hash(item, "transactionHash");
                var position = checked((int)Number(item.GetProperty("logIndex")));
                var data = item.GetProperty("data").GetString()!;
                if (data.Length != 66) throw new InvalidDataException("Invalid transfer amount.");
                var amount = EvmUnits.ToDecimal(EvmUnits.Parse(data), asset.Decimals);
                if (amount > 0) rows[(hash, position)] = new(hash, position, sender, recipient, amount, block);
            }
        }
        foreach (var hash in rows.Values.Select(r => r.Hash).Distinct())
            if (!await SucceededAsync(hash, block, ct)) throw new InvalidDataException("Transfer in failed receipt.");
        return rows.Values.ToArray();
    }

    public static string Hash(JsonElement item, string field)
    {
        var hash = item.GetProperty(field).GetString();
        if (hash?.Length != 66 || !hash.StartsWith("0x", StringComparison.Ordinal) ||
            !hash.Skip(2).All(Uri.IsHexDigit)) throw new InvalidDataException("Invalid hash.");
        return hash.ToLowerInvariant();
    }

    public static long Number(JsonElement value) => (long)EvmUnits.Parse(value.GetString()!);
}
