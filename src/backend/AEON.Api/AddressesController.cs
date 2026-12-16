using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using AEON.Application;
using AEON.Contracts;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace AEON.Api;

[Authorize, ApiController]
[Route("api/v1/wallets/{walletId:guid}/addresses")]
public sealed class AddressesController(ChainPortfolio chain, IAddressProofs proofs,
    IEthereumSignatures signatures) : ControllerBase
{
    private Guid Owner => Guid.Parse(User.FindFirstValue("sub")!);

    [HttpPost("challenge")]
    public async Task<ActionResult<AddressChallenge>> Challenge(Guid walletId, AddressRequest request, CancellationToken ct)
    {
        if (User.HasClaim("demo", "true")) return Forbid();
        var wallet = await chain.FindAsync(Owner, walletId, ct);
        if (wallet is null) return NotFound();
        var address = signatures.Normalize(request.Address);
        if (address is null) return Problem(statusCode: 400, title: "Некорректный адрес Ethereum.");
        return proofs.Issue(Owner, walletId, address, wallet.Network.ChainId!.Value);
    }

    [HttpPost]
    public async Task<ActionResult<AddressInfo>> Link(Guid walletId, AddressProof proof, CancellationToken ct)
    {
        if (User.HasClaim("demo", "true")) return Forbid();
        var wallet = await chain.FindAsync(Owner, walletId, ct);
        if (wallet is null) return NotFound();
        var address = proofs.Verify(Owner, walletId, proof, wallet.Network.ChainId!.Value);
        if (address is null) return Problem(statusCode: 400, title: "Подпись не подтверждена или запрос истёк.");
        if (await chain.IsLinkedAsync(wallet.NetworkId, address, ct))
            return Problem(statusCode: 409, title: "Адрес уже привязан в этой сети.");
        var result = await chain.LinkAsync(wallet, address, ct);
        return CreatedAtAction(nameof(List), new { walletId }, result);
    }

    [HttpGet]
    public async Task<ActionResult<AddressInfo[]>> List(Guid walletId, CancellationToken ct)
    {
        if (await chain.FindAsync(Owner, walletId, ct) is null) return NotFound();
        return await chain.ListAsync(Owner, walletId, ct);
    }

    [HttpGet("{addressId:guid}/transfers")]
    public async Task<ActionResult<TransferInfo[]>> Transfers(Guid walletId, Guid addressId, CancellationToken ct,
        [FromQuery, Range(0, int.MaxValue)] int offset = 0, [FromQuery, Range(1, 100)] int limit = 25,
        [FromQuery, Range(0, int.MaxValue)] int assetId = 0)
    {
        var items = await chain.TransfersAsync(Owner, walletId, addressId, offset, limit, ct, assetId);
        return items is null ? NotFound() : Ok(items);
    }
}
