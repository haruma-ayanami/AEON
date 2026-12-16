using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using AEON.Application;
using AEON.Contracts;
using AEON.Domain;
using AEON.Infrastructure;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace AEON.Api;

public record RegisterToken([Required, RegularExpression("0x[0-9a-fA-F]{40}")] string ContractAddress,
    [Range(1, short.MaxValue)] short NetworkId = 1);

[ApiController, Authorize(Roles = "ADMIN"), Route("api/v1/admin/tokens")]
public sealed class AssetTokensController(AeonDb db, IConfiguration config,
    IEthereumSignatures signatures, IWebHostEnvironment env) : ControllerBase
{
    [HttpPost]
    public async Task<ActionResult<AssetInfo>> Add(RegisterToken request, CancellationToken ct)
    {
        var network = await db.Networks.SingleOrDefaultAsync(n => n.NetworkId == request.NetworkId &&
            n.Family == "EVM" && n.IsTestnet && n.IsActive && n.ChainId != null, ct);
        if (network is null) return Problem(statusCode: 400, title: "Тестовая сеть EVM недоступна.");
        var rpcUrl = config[$"Evm:RpcUrls:{network.Code}"] ??
            (network.Code == "ETH_SEPOLIA" ? config["Ethereum:RpcUrl"] : null);
        if (!Uri.TryCreate(rpcUrl, UriKind.Absolute, out var endpoint) ||
            (endpoint.Scheme != "https" && !(env.IsDevelopment() && endpoint.Scheme == "http" && endpoint.IsLoopback)))
            return Problem(statusCode: 503, title: "Настройте RPC выбранной сети для чтения метаданных токена.");
        var address = signatures.Normalize(request.ContractAddress);
        if (address is null) return BadRequest();
        if (await db.Assets.AnyAsync(a => a.NetworkId == network.NetworkId && a.ContractAddress == address, ct))
            return Conflict();
        (string Name, string Symbol, short Decimals) metadata;
        try
        {
            using var http = new HttpClient(new SocketsHttpHandler { AllowAutoRedirect = false })
            {
                BaseAddress = endpoint, Timeout = TimeSpan.FromSeconds(20), MaxResponseContentBufferSize = 64 * 1024
            };
            metadata = await new EvmRpc(http).MetadataAsync(address, network.ChainId!.Value, ct);
        }
        catch (Exception ex) when (ex is HttpRequestException or InvalidDataException or FormatException or
            System.Text.Json.JsonException or System.Text.DecoderFallbackException or OverflowException or
            InvalidOperationException or ArgumentOutOfRangeException or KeyNotFoundException)
        {
            return Problem(statusCode: 422, title: "Не удалось подтвердить контракт ERC-20 в выбранной сети.");
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            return Problem(statusCode: 503, title: "Узел EVM не ответил вовремя.");
        }

        // Catalog IDs are explicitly assigned. Serialize allocation across API instances.
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await db.Database.ExecuteSqlRawAsync("SELECT pg_advisory_xact_lock(705631240)", ct);
        if (await db.Assets.AnyAsync(a => a.NetworkId == network.NetworkId &&
            (a.ContractAddress == address || a.Symbol == metadata.Symbol), ct))
            return Problem(statusCode: 409, title: "Контракт или тикер уже зарегистрирован.");
        var next = checked(await db.Assets.MaxAsync(a => a.AssetId, ct) + 1);
        var asset = new Asset
        {
            AssetId = next, NetworkId = network.NetworkId, Name = metadata.Name,
            Symbol = metadata.Symbol, Decimals = metadata.Decimals, ContractAddress = address,
            AssetType = "ERC20", IsActive = true
        };
        db.Assets.Add(asset);
        db.Audit.Add(new AuditLog { ActorId = Guid.Parse(User.FindFirstValue("sub")!),
            Action = $"TOKEN_ADDED_{next}" });
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        var native = await db.Assets.Where(a => a.NetworkId == network.NetworkId && a.AssetType == "NATIVE")
            .Select(a => a.Symbol).SingleAsync(ct);
        return new AssetInfo(asset.AssetId, asset.NetworkId, network.Code, asset.Symbol, asset.Name,
            asset.Decimals, network.IsTestnet, asset.AssetType, asset.ContractAddress,
            network.Name, network.ChainId, native, network.ExplorerTxUrl);
    }
}
