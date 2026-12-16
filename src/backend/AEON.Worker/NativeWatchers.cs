using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using AEON.Domain;
using AEON.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace AEON.Worker;

public static class NativeWatchSetup
{
    public static IServiceCollection AddNativeWatchers(this IServiceCollection services, IConfiguration config)
    {
        services.AddSingleton(new NativeWatchSettings(config));
        services.AddHttpClient("AEON.Native", http =>
        {
            http.Timeout = TimeSpan.FromSeconds(20);
            http.MaxResponseContentBufferSize = 8 * 1024 * 1024;
            http.DefaultRequestHeaders.UserAgent.ParseAdd("AEON/1.0");
        }).ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler { AllowAutoRedirect = false });
        services.AddHostedService<NativeWatchWorker>();
        return services;
    }
}

public sealed class NativeWatchSettings(IConfiguration config)
{
    public bool Enabled => config.GetValue("NativeChains:Enabled", false);
    public TimeSpan Interval => TimeSpan.FromSeconds(Math.Clamp(config.GetValue("NativeChains:PollSeconds",60),30,3600));
    public Uri Solana => Endpoint(config["NativeChains:SolanaRpcUrl"] ?? "https://api.devnet.solana.com");
    public Uri Bitcoin => Endpoint((config["NativeChains:BitcoinApiUrl"] ?? "https://blockstream.info/testnet/api/").TrimEnd('/') + "/");
    private static Uri Endpoint(string value)
    {
        if (!Uri.TryCreate(value,UriKind.Absolute,out var uri) || uri.Scheme != "https" && !(uri.Scheme == "http" && uri.IsLoopback))
            throw new InvalidOperationException("Native chain endpoint must use HTTPS or loopback.");
        return uri;
    }
}

internal sealed class NativeWatchWorker(IServiceScopeFactory scopes, IHttpClientFactory clients,
    NativeWatchSettings settings, ILogger<NativeWatchWorker> log) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!settings.Enabled) return;
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                var db = scope.ServiceProvider.GetRequiredService<AeonDb>();
                var before = DateTimeOffset.UtcNow - settings.Interval;
                var ids = await db.NativeAddresses.AsNoTracking().Where(a => a.Wallet.Status == "ACTIVE" &&
                    a.Wallet.Network.IsActive && a.Wallet.Network.IsTestnet &&
                    (a.UpdatedAt == null || a.UpdatedAt < before))
                    .OrderBy(a => a.UpdatedAt).Take(100).Select(a => a.AddressId).ToArrayAsync(stoppingToken);
                foreach (var id in ids)
                {
                    if (stoppingToken.IsCancellationRequested) break;
                    await SyncAsync(id, stoppingToken);
                }
            }
            catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
            { log.LogWarning("Native watch polling delayed: {Reason}", ex.GetType().Name); }
            try { await Task.Delay(settings.Interval, stoppingToken); }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
        }
    }

    private async Task SyncAsync(Guid id, CancellationToken stoppingToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AeonDb>();
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken);
        limit.CancelAfter(TimeSpan.FromSeconds(60));
        var ct = limit.Token;
        try
        {
            await using var transaction = await db.Database.BeginTransactionAsync(ct);
            var lockKey = BitConverter.ToInt64(SHA256.HashData(id.ToByteArray()),0);
            if (!await db.Database.SqlQuery<bool>($"SELECT pg_try_advisory_xact_lock({lockKey}) AS \"Value\"").SingleAsync(ct)) return;
            var address = await db.NativeAddresses.Include(a => a.Wallet).ThenInclude(w => w.Network)
                .SingleAsync(a => a.AddressId == id,ct);
            if (!address.Wallet.Network.IsTestnet || address.Wallet.Status != "ACTIVE") return;
            using var http = clients.CreateClient("AEON.Native");
            var snapshot = address.Wallet.Network.Code switch
            {
                "SOL_DEVNET" => await SolanaAsync(http,address.Address,ct),
                "BTC_TESTNET" => await BitcoinAsync(http,address.Address,ct),
                _ => throw new InvalidDataException("Unsupported native network.")
            };
            if (snapshot.Rows is not null)
            {
            var hashes = snapshot.Rows.Select(r=>r.Hash).ToArray();
            var existing = await db.NativeTransfers.Where(t=>t.AddressId==id && hashes.Contains(t.TxHash)).ToDictionaryAsync(t=>t.TxHash,ct);
            // This table is a bounded recent-history snapshot, not an archival index.
            db.NativeTransfers.RemoveRange(await db.NativeTransfers.Where(t=>t.AddressId==id && !hashes.Contains(t.TxHash)).ToArrayAsync(ct));
            foreach (var row in snapshot.Rows.DistinctBy(r=>r.Hash))
            {
                if (!existing.TryGetValue(row.Hash,out var item))
                {
                    item = new NativeTransfer { AddressId=id,TxHash=row.Hash,Status=row.Status };
                    db.NativeTransfers.Add(item);
                }
                item.DeltaUnits=row.Delta; item.Status=row.Status; item.BlockTime=row.Time; item.BlockNumber=row.Height;
            }
            }
            address.ConfirmedUnits=snapshot.Confirmed; address.PendingUnits=snapshot.Pending;
            address.BlockNumber=snapshot.Height; address.UpdatedAt=DateTimeOffset.UtcNow;
            address.Error=snapshot.Rows is null ? "HISTORY_UNAVAILABLE" : null; address.Version++;
            await db.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
        }
        catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
        {
            db.ChangeTracker.Clear();
            var address=await db.NativeAddresses.SingleOrDefaultAsync(a=>a.AddressId==id,stoppingToken);
            if(address is null)return;
            address.Error=ex is InvalidDataException ? "INVALID_PROVIDER_DATA" : "PROVIDER_UNAVAILABLE";
            address.Version++;
            try { await db.SaveChangesAsync(stoppingToken); }
            catch(DbUpdateConcurrencyException) { }
            log.LogWarning("Native address sync deferred: {Reason}",ex.GetType().Name);
        }
    }

    private sealed record Snapshot(decimal Confirmed,decimal Pending,long Height,List<NativeObservation>? Rows);
    private static long rpcId;
    private static async Task<JsonElement> Rpc(HttpClient http,Uri endpoint,string method,object[] parameters,CancellationToken ct)
    {
        var id=Interlocked.Increment(ref rpcId);
        using var response=await http.PostAsJsonAsync(endpoint,new {jsonrpc="2.0",id,method,@params=parameters},ct);
        response.EnsureSuccessStatusCode();
        var root=await response.Content.ReadFromJsonAsync<JsonElement>(ct);
        if(root.GetProperty("id").GetInt64()!=id || root.TryGetProperty("error",out _) ||
            !root.TryGetProperty("result",out var result))throw new InvalidDataException("Invalid RPC response.");
        return result;
    }

    private async Task<Snapshot> SolanaAsync(HttpClient http,string address,CancellationToken ct)
    {
        if((await Rpc(http,settings.Solana,"getGenesisHash",[],ct)).GetString()!="EtWTRABZaYq6iMfeYKouRu166VU2xqa1wcaWoxPkrZBG")
            throw new InvalidDataException("RPC is not Solana Devnet.");
        var balance=await Rpc(http,settings.Solana,"getBalance",[address,new {commitment="finalized"}],ct);
        var amount=NativeParsers.Nonnegative(balance.GetProperty("value"));
        var height=balance.GetProperty("context").GetProperty("slot").GetInt64();
        // Public Devnet RPC limits transaction history separately from balance requests.
        // A throttled history must not discard a successfully fetched finalized balance.
        using var historyLimit=CancellationTokenSource.CreateLinkedTokenSource(ct);
        historyLimit.CancelAfter(TimeSpan.FromSeconds(12));
        var historyCt=historyLimit.Token;
        try
        {
        var signatures=await Rpc(http,settings.Solana,"getSignaturesForAddress",[address,new {commitment="finalized",limit=5}],historyCt);
        var rows=new List<NativeObservation>();
        foreach(var entry in signatures.EnumerateArray())
        {
            var signature=entry.GetProperty("signature").GetString()!;
            if(entry.GetProperty("slot").GetInt64()>height)continue;
            await Task.Delay(250,historyCt);
            var tx=await Rpc(http,settings.Solana,"getTransaction",[signature,new {commitment="finalized",encoding="jsonParsed",maxSupportedTransactionVersion=0}],historyCt);
            if(tx.ValueKind==JsonValueKind.Null)throw new InvalidDataException("Finalized transaction unavailable.");
            var row=NativeParsers.Solana(tx,signature,address);
            if(row is not null && row.Height<=height)rows.Add(row);
        }
        return new(amount,0,height,rows);
        }
        catch(Exception ex) when (!ct.IsCancellationRequested && ex is HttpRequestException or OperationCanceledException or InvalidDataException)
        {
            log.LogWarning("Solana history deferred: {Reason}",ex.GetType().Name);
            return new(amount,0,height,null);
        }
    }

    private async Task<Snapshot> BitcoinAsync(HttpClient http,string address,CancellationToken ct)
    {
        async Task<string> Text(string path)
        {
            using var response=await http.GetAsync(new Uri(settings.Bitcoin,path),ct);
            response.EnsureSuccessStatusCode();
            return (await response.Content.ReadAsStringAsync(ct)).Trim();
        }
        if(await Text("block-height/0")!="000000000933ea01ad0ee984209779baaec3ced90fa3f408719526f8d77f4943")
            throw new InvalidDataException("Explorer is not Bitcoin Testnet3.");
        var height=long.Parse(await Text("blocks/tip/height"),System.Globalization.CultureInfo.InvariantCulture);
        var info=JsonSerializer.Deserialize<JsonElement>(await Text("address/"+address));
        decimal Net(JsonElement stats)=>NativeParsers.Nonnegative(stats.GetProperty("funded_txo_sum"))-
            NativeParsers.Nonnegative(stats.GetProperty("spent_txo_sum"));
        var confirmed=Net(info.GetProperty("chain_stats"));
        if(confirmed<0)throw new InvalidDataException("Negative confirmed Bitcoin balance.");
        var pending=Net(info.GetProperty("mempool_stats"));
        var transactions=JsonSerializer.Deserialize<JsonElement>(await Text("address/"+address+"/txs"));
        if(long.Parse(await Text("blocks/tip/height"),System.Globalization.CultureInfo.InvariantCulture)!=height)
            throw new InvalidDataException("Bitcoin tip changed during snapshot.");
        return new(confirmed,pending,height,transactions.EnumerateArray().Select(tx=>NativeParsers.Bitcoin(tx,address)).Take(50).ToList());
    }
}
