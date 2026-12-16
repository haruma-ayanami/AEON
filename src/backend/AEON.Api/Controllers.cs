using System.Net;
using System.Security.Claims;
using AEON.Application;
using AEON.Contracts;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace AEON.Api;

[ApiController]
[Route("api/v1/auth")]
[EnableRateLimiting("auth")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class AuthController(Accounts accounts) : ControllerBase
{
    private IPAddress ClientIp => HttpContext.Connection.RemoteIpAddress ?? IPAddress.None;

    [HttpPost("register")]
    public async Task<IActionResult> Register(RegisterRequest request, CancellationToken ct)
    {
        if (!request.AcceptedTerms) return Problem(statusCode: 400, title: "Требуется согласие с условиями.");
        await accounts.RegisterAsync(request, ct);
        return Accepted();
    }

    [HttpPost("resend")]
    public async Task<IActionResult> Resend(LoginRequest request, CancellationToken ct)
    {
        await accounts.ResendAsync(request, ct);
        return Accepted();
    }

    [HttpPost("confirm")]
    public async Task<IActionResult> Confirm(ConfirmRequest request, CancellationToken ct) =>
        await accounts.ConfirmAsync(request.Token, ct) ? NoContent() : BadRequest();

    [HttpPost("login")]
    public async Task<ActionResult<TokenPair>> Login(LoginRequest request, CancellationToken ct)
    {
        try { return await accounts.LoginAsync(request, ClientIp, ct) is { } pair ? Ok(pair) : Unauthorized(); }
        catch (CodeRequiredException) { return Problem(statusCode: 403, title: "Требуется код 2FA."); }
    }

    [HttpPost("refresh")]
    public async Task<ActionResult<TokenPair>> Refresh(RefreshRequest request, CancellationToken ct) =>
        await accounts.RefreshAsync(request.RefreshToken, ClientIp, ct) is { } pair ? Ok(pair) : Unauthorized();

    [Authorize, HttpPost("logout")]
    public async Task<IActionResult> Logout(CancellationToken ct)
    {
        await accounts.LogoutAsync(Guid.Parse(User.FindFirstValue("sub")!),
            Guid.Parse(User.FindFirstValue("sid")!), ct);
        return NoContent();
    }
}

[ApiController, Authorize]
[Route("api/v1")]
public sealed class PortfolioController(Portfolio portfolio, Accounts accounts) : ControllerBase
{
    private Guid Owner => Guid.Parse(User.FindFirstValue("sub")!);

    [HttpGet("me")]
    public Task<Profile> Me(CancellationToken ct) => accounts.ProfileAsync(Owner, ct);

    [AllowAnonymous, HttpGet("assets")]
    public Task<AssetInfo[]> Assets(CancellationToken ct) => portfolio.AssetsAsync(ct);

    [HttpGet("wallets")]
    public Task<WalletInfo[]> Wallets(CancellationToken ct) => portfolio.ListAsync(Owner, ct);

    [HttpGet("wallets/{id:guid}")]
    public async Task<ActionResult<WalletInfo>> Wallet(Guid id, CancellationToken ct) =>
        await portfolio.GetAsync(Owner, id, ct) is { } wallet ? Ok(wallet) : NotFound();

    [HttpPost("wallets")]
    public async Task<ActionResult<WalletInfo>> Create(CreateWalletRequest request, CancellationToken ct)
    {
        if (User.HasClaim("demo", "true")) return Forbid();
        var wallet = await portfolio.CreateAsync(Owner, request, ct);
        if (wallet is null) return Problem(statusCode: 400, title: "Сеть недоступна.");
        return CreatedAtAction(nameof(Wallet), new { id = wallet.WalletId }, wallet);
    }
}
