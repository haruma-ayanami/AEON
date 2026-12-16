using System.Net;
using System.Security.Cryptography;
using AEON.Application;
using AEON.Domain;
using AEON.Infrastructure;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace AEON.Api;

internal static class Demo
{
    private static bool Enabled(IServiceProvider services)
    {
        var config = services.GetRequiredService<IConfiguration>();
        return services.GetRequiredService<IHostEnvironment>().IsDevelopment() &&
            config.GetValue<bool>("Demo:Enabled") &&
            new NpgsqlConnectionStringBuilder(config.GetConnectionString("Aeon")).Database == "aeon_local";
    }

    public static bool Allowed(HttpContext ctx) => Enabled(ctx.RequestServices) &&
        ctx.Connection.RemoteIpAddress is { } ip && IPAddress.IsLoopback(ip) &&
        ctx.Request.Host.Host is "localhost" or "127.0.0.1" or "[::1]" &&
        (!ctx.Request.Headers.TryGetValue("Origin", out var origin) ||
            Uri.TryCreate(origin, UriKind.Absolute, out var uri) && uri.IsLoopback);

    public static async Task PrepareAsync(WebApplication app)
    {
        if (!Enabled(app.Services)) throw new InvalidOperationException("Use an isolated aeon_local development database.");
        await using var scope = app.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AeonDb>();
        await db.Database.MigrateAsync();
        if (await db.Users.AnyAsync(u => u.IsDemo)) return;
        if (await db.Users.AnyAsync()) throw new InvalidOperationException("Demo requires an empty database.");
        await using var transaction = await db.Database.BeginTransactionAsync();
        var hasher = scope.ServiceProvider.GetRequiredService<IPasswords>();
        async Task<AppUser> AddAsync(string name, string role)
        {
            var user = new AppUser
            {
                IsDemo = true, Role = role, Nickname = name, Email = name + "@aeon.example",
                PasswordHash = await hasher.HashAsync(Convert.ToHexString(RandomNumberGenerator.GetBytes(32)))
            };
            user.Confirm(DateTimeOffset.UtcNow);
            db.Users.Add(user);
            db.Wallets.Add(new Wallet { OwnerUserId = user.UserId, NetworkId = 1, Label = "Sepolia" });
            return user;
        }
        var alice = await AddAsync("alice", "USER");
        var bob = await AddAsync("bob", "USER");
        await AddAsync("admin", "ADMIN");
        await db.SaveChangesAsync();
        await TradingSetup.SeedAsync(db, scope.ServiceProvider.GetRequiredService<IDataProtectionProvider>(),
            alice.UserId, bob.UserId);
        await transaction.CommitAsync();
    }
}

public record DemoRequest(string Account);

[ApiController, Route("api/v1/auth")]
public sealed class LocalController(AeonDb db, Accounts accounts, IWebHostEnvironment env, IConfiguration config) : ControllerBase
{
    [HttpGet("options")]
    public IActionResult Options() => Ok(new
    {
        demo = Demo.Allowed(HttpContext),
        localMail = env.IsDevelopment() && string.IsNullOrEmpty(config["Smtp:Host"])
    });

    [HttpPost("demo"), EnableRateLimiting("auth"), ResponseCache(NoStore = true)]
    public async Task<IActionResult> SignIn(DemoRequest request, CancellationToken ct)
    {
        if (!Demo.Allowed(HttpContext)) return NotFound();
        var user = await db.Users.SingleOrDefaultAsync(u => u.IsDemo && u.Nickname == request.Account, ct);
        if (user is null || user.TwoFactorEnabled || !user.RecordLogin(true, DateTimeOffset.UtcNow))
            return Unauthorized();
        return Ok(await accounts.StartAsync(user, HttpContext.Connection.RemoteIpAddress!, ct));
    }
}
