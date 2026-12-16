using System.ComponentModel.DataAnnotations;
using AEON.Infrastructure;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace AEON.Api;

[Authorize, ApiController]
[Route("api/v1/p2p/traders")]
public sealed class TradersController(AeonDb db) : ControllerBase
{
    [HttpGet("{id:guid}")]
    public async Task<IActionResult> Trader(Guid id, CancellationToken ct, [FromQuery, Range(0, int.MaxValue)] int offset = 0,
        [FromQuery, Range(1, 200)] int limit = 25)
    {
        var user = await db.Users.Where(u => u.UserId == id && u.Status == "ACTIVE")
            .Select(u => new { u.Nickname, u.CreatedAt, u.KycLevel }).SingleOrDefaultAsync(ct);
        if (user is null) return NotFound();
        var deals = db.Deals.Where(x => x.BuyerId == id || x.SellerId == id);
        var ratings = db.Feedback.Where(f => f.RecipientId == id);
        var feedback = await (from f in ratings join a in db.Users on f.AuthorId equals a.UserId
                              orderby f.CreatedAt descending, f.FeedbackId descending
                              select new { a.Nickname, f.Rating, f.Comment, f.CreatedAt })
            .Skip(offset).Take(limit).ToArrayAsync(ct);
        return Ok(new
        {
            userId = id, user.Nickname, user.CreatedAt, user.KycLevel, feedback,
            completed = await deals.CountAsync(x => x.Status == "COMPLETED", ct),
            cancelled = await deals.CountAsync(x => x.Status == "CANCELLED", ct),
            positive = await ratings.CountAsync(x => x.Rating == "POSITIVE", ct),
            negative = await ratings.CountAsync(x => x.Rating == "NEGATIVE", ct)
        });
    }
}
