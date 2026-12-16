using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace AEON.Api;

[Authorize, ApiController, Route("api/v1/market")]
public sealed class MarketController(MarketReader reader) : ControllerBase
{
    [HttpGet("prices")]
    public Task<object> Prices(CancellationToken ct) => reader.PricesAsync(ct);

    [HttpGet("history")]
    public async Task<IActionResult> History([FromQuery, Range(1, int.MaxValue)] int assetId,
        CancellationToken ct, [FromQuery, Range(1, 365)] int days = 30)
    {
        var history = await reader.HistoryAsync(assetId, days, ct);
        return history is null ? NotFound() : Ok(history);
    }

    [HttpGet("summary")]
    public Task<object> Summary(CancellationToken ct) => reader.SummaryAsync(ct);

    [HttpGet("portfolio")]
    public Task<object> Portfolio(CancellationToken ct) =>
        reader.PortfolioAsync(Guid.Parse(User.FindFirstValue("sub")!), ct);
}
