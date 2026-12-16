using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Mail;
using System.Security.Claims;
using System.Security.Cryptography;
using AEON.Application;
using AEON.Domain;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.IdentityModel.Tokens;

namespace AEON.Api;

public static class Authentication
{
    public static void AddAeonAuthentication(this WebApplicationBuilder builder)
    {
        var configured = builder.Configuration["Jwt:Key"];
        var bytes = configured is null && builder.Environment.IsDevelopment()
            ? RandomNumberGenerator.GetBytes(32)
            : Convert.FromBase64String(configured ?? throw new InvalidOperationException("Set Jwt__Key."));
        if (bytes.Length < 32) throw new InvalidOperationException("Jwt__Key must contain at least 32 bytes.");
        var key = new SymmetricSecurityKey(bytes);
        builder.Services.AddSingleton<IAccessTokens>(new AccessTokens(key));
        builder.Services.AddDataProtection().SetApplicationName("AEON");
        builder.Services.AddScoped<IConfirmation, Confirmation>();
        builder.Services.AddAuthorization();
        builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer(options =>
        {
            options.MapInboundClaims = false;
            options.TokenValidationParameters = new TokenValidationParameters
            {
                ValidIssuer = "AEON.Api", ValidAudience = "AEON.Clients",
                RoleClaimType = "role", NameClaimType = "sub",
                IssuerSigningKey = key, ValidateIssuerSigningKey = true,
                ValidAlgorithms = [SecurityAlgorithms.HmacSha256], ClockSkew = TimeSpan.Zero
            };
            options.Events = new JwtBearerEvents
            {
                OnMessageReceived = context =>
                {
                    if (context.Request.Path.StartsWithSegments("/hubs/p2p"))
                        context.Token = context.Request.Query["access_token"].FirstOrDefault();
                    return Task.CompletedTask;
                },
                OnTokenValidated = async context =>
                {
                    var accounts = context.HttpContext.RequestServices.GetRequiredService<Accounts>();
                    if ((context.Principal?.HasClaim("demo", "true") == true && !Demo.Allowed(context.HttpContext)) ||
                        !Guid.TryParse(context.Principal?.FindFirstValue("sub"), out var userId)
                        || !Guid.TryParse(context.Principal.FindFirstValue("sid"), out var sessionId)
                        || !await accounts.IsActiveAsync(userId, sessionId, context.HttpContext.RequestAborted))
                        context.Fail("Inactive session.");
                }
            };
        });
    }
}

internal sealed class AccessTokens(SymmetricSecurityKey key) : IAccessTokens
{
    public string Create(Guid userId, Guid sessionId, string role, bool demo, DateTimeOffset expiresAt)
    {
        var jwt = new JwtSecurityToken("AEON.Api", "AEON.Clients",
            [new Claim("sub", userId.ToString()), new Claim("sid", sessionId.ToString()), new Claim("role", role),
                new Claim("demo", demo ? "true" : "false")],
            expires: expiresAt.UtcDateTime,
            signingCredentials: new SigningCredentials(key, SecurityAlgorithms.HmacSha256));
        return new JwtSecurityTokenHandler().WriteToken(jwt);
    }
}

internal sealed class Confirmation(IDataProtectionProvider provider, IConfiguration config,
    IWebHostEnvironment environment) : IConfirmation
{
    private readonly ITimeLimitedDataProtector protector =
        provider.CreateProtector("AEON.EmailVerification.v1").ToTimeLimitedDataProtector();

    public Guid? Read(string token)
    {
        try { return Guid.Parse(protector.Unprotect(token)); }
        catch (Exception e) when (e is CryptographicException or FormatException) { return null; }
    }

    public async Task SendAsync(AppUser user, CancellationToken ct)
    {
        var token = protector.Protect(user.UserId.ToString(), TimeSpan.FromMinutes(30));
        await DeliverAsync(user, token, "подтверждение почты", ct);
    }

    public async Task DeliverAsync(AppUser user, string token, string purpose, CancellationToken ct)
    {
        if (environment.IsDevelopment() && string.IsNullOrEmpty(config["Smtp:Host"]))
        {
            var directory = Directory.CreateDirectory(Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AEON", "maildrop"));
            await File.WriteAllTextAsync(Path.Combine(directory.FullName, $"{user.UserId}.txt"),
                $"{user.Email}\n{token}\n", ct);
            return;
        }

        await SendMailAsync(user.Email, purpose, $"Код действует 30 минут.\n\n{token}", ct);
    }

    public async Task SendMailAsync(string email, string purpose, string body, CancellationToken ct)
    {
        var host = config["Smtp:Host"];
        var tls = config.GetValue("Smtp:EnableSsl", true);
        if (!tls && !(environment.IsDevelopment() && host is "127.0.0.1" or "localhost" or "::1"))
            throw new InvalidOperationException("SMTP without TLS is limited to loopback in Development.");
        using var smtp = new SmtpClient(host, config.GetValue("Smtp:Port", 587))
        {
            EnableSsl = tls,
            Credentials = string.IsNullOrEmpty(config["Smtp:User"]) ? null :
                new NetworkCredential(config["Smtp:User"], config["Smtp:Password"])
        };
        using var message = new MailMessage(config["Smtp:From"]!, email, $"AEON — {purpose}", body);
        await smtp.SendMailAsync(message, ct);
    }
}
