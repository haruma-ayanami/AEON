using System.Net.Mail;
using System.Threading.RateLimiting;
using AEON.Api;
using AEON.Application;
using AEON.Infrastructure;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Microsoft.Extensions.FileProviders;
using Microsoft.AspNetCore.HttpOverrides;
using System.Net;

var builder = WebApplication.CreateBuilder(args);
var trustedProxies = (builder.Configuration.GetSection("Proxy:KnownProxies").Get<string[]>() ?? [])
    .Where(value => !string.IsNullOrWhiteSpace(value)).Select(value => value.Trim()).ToArray();
if (trustedProxies.Length > 0)
{
    builder.Services.Configure<ForwardedHeadersOptions>(options =>
    {
        options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
        options.ForwardLimit = 1;
        options.KnownIPNetworks.Clear();
        options.KnownProxies.Clear();
        foreach (var proxy in trustedProxies) options.KnownProxies.Add(IPAddress.Parse(proxy));
    });
}
builder.Logging.AddFilter("Microsoft.AspNetCore.Hosting.Diagnostics", LogLevel.Warning);
builder.Logging.AddFilter("Microsoft.EntityFrameworkCore.Database.Command", LogLevel.Warning);
var connection = builder.Configuration.GetConnectionString("Aeon")
    ?? throw new InvalidOperationException("Set ConnectionStrings__Aeon.");

if (!builder.Environment.IsDevelopment() &&
    (string.IsNullOrWhiteSpace(builder.Configuration["Smtp:Host"]) ||
     string.IsNullOrWhiteSpace(builder.Configuration["Smtp:From"])))
    throw new InvalidOperationException("Set Smtp__Host and Smtp__From.");

builder.Services.AddDbContext<AeonDb>(options => options.UseNpgsql(connection).UseSnakeCaseNamingConvention());
builder.Services.AddScoped<IAeonDb>(services => services.GetRequiredService<AeonDb>());
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<IPasswords, Passwords>();
builder.Services.AddScoped<Accounts>();
builder.Services.AddScoped<SecondFactor>();
builder.Services.AddScoped<ISecondFactor>(services => services.GetRequiredService<SecondFactor>());
builder.Services.AddScoped<Confirmation>();
builder.Services.AddTrading();
builder.Services.AddMarketData(builder.Configuration);
builder.Services.AddNativeChains(builder.Configuration);
builder.Services.AddAeonPasskeys(builder.Configuration);
if (!string.IsNullOrWhiteSpace(builder.Configuration["Smtp:Host"]))
    builder.Services.AddHostedService<NotificationSender>();
builder.Services.AddScoped<Portfolio>();
builder.Services.AddScoped<ChainPortfolio>();
builder.Services.AddScoped<IAddressProofs, AddressProofs>();
builder.Services.AddSingleton<IEthereumSignatures, EthereumSignatures>();
builder.AddAeonAuthentication();
builder.Services.AddControllers();
builder.Services.AddOpenApi();
builder.Services.AddProblemDetails();
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.AddPolicy("auth", context => RateLimitPartition.GetFixedWindowLimiter(
        context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 20, Window = TimeSpan.FromMinutes(1) }));
});

var app = builder.Build();
if (trustedProxies.Length > 0) app.UseForwardedHeaders();
if (args.Contains("--create-admin"))
{
    await BootstrapAdmin.CreateAsync(app.Services);
    return;
}
if (args.Contains("--prepare-local"))
{
    await Demo.PrepareAsync(app);
    return;
}
if (args.Contains("--migrate"))
{
    await using var scope = app.Services.CreateAsyncScope();
    await scope.ServiceProvider.GetRequiredService<AeonDb>().Database.MigrateAsync();
    return;
}
app.Use(async (context, next) =>
{
    context.Response.Headers["X-Content-Type-Options"] = "nosniff";
    context.Response.Headers["Referrer-Policy"] = "strict-origin-when-cross-origin";
    context.Response.Headers["X-Frame-Options"] = "DENY";
    context.Response.Headers["Permissions-Policy"] = "camera=(), microphone=(), geolocation=()";
    if (context.Request.Path.StartsWithSegments("/api"))
        context.Response.Headers.CacheControl = "no-store";
    await next();
});
app.UseExceptionHandler(handler => handler.Run(async context =>
{
    var error = context.Features.Get<IExceptionHandlerFeature>()?.Error;
    var (status, title) = error switch
    {
        DbUpdateConcurrencyException => (409, "Конфликт изменений. Повторите запрос."),
        DbUpdateException { InnerException: PostgresException { SqlState: PostgresErrorCodes.UniqueViolation } }
            => (409, "Запись уже существует."),
        SmtpException => (503, "Письмо не отправлено. Повторите запрос через /auth/resend."),
        _ => (500, "Ошибка сервера.")
    };
    await Results.Problem(statusCode: status, title: title).ExecuteAsync(context);
}));
if (app.Environment.IsDevelopment()) app.MapOpenApi();
else app.UseHttpsRedirection();
var webRoot = Path.GetFullPath(builder.Configuration["Web:Root"]
    ?? Path.Combine(app.Environment.ContentRootPath, "../../web/dist"));
if (File.Exists(Path.Combine(webRoot, "index.html")))
{
    var files = new StaticFileOptions { FileProvider = new PhysicalFileProvider(webRoot) };
    app.UseDefaultFiles(new DefaultFilesOptions { FileProvider = files.FileProvider });
    app.UseStaticFiles(files);
    app.MapFallbackToFile("index.html", files);
    app.MapFallback("/api/{**path}", () => Results.NotFound()).WithOrder(int.MaxValue - 1);
}
app.UseRouting();
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();
app.MapControllers();
app.MapHub<P2PHub>("/hubs/p2p", options => options.CloseOnAuthenticationExpiration = true);
app.MapGet("/health/live", () => Results.Ok());
app.MapGet("/health/ready", async (AeonDb db, CancellationToken ct) =>
    await db.Database.CanConnectAsync(ct) && !(await db.Database.GetPendingMigrationsAsync(ct)).Any()
        ? Results.Ok() : Results.StatusCode(503));
app.Run();
