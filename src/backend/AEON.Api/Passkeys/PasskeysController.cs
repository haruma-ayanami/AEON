using System.ComponentModel.DataAnnotations;
using System.Net;
using System.Security.Claims;
using System.Text.Json;
using AEON.Application;
using AEON.Domain;
using AEON.Infrastructure;
using Fido2NetLib;
using Fido2NetLib.Objects;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;

namespace AEON.Api;

public record PasskeyAuthorization([Required, MaxLength(128)] string Password,
    [MaxLength(24)] string? Code, [MaxLength(100)] string? Label);
public record PasskeyRegistration(Guid ChallengeId, AuthenticatorAttestationRawResponse Credential);
public record PasskeyAssertion(Guid ChallengeId, AuthenticatorAssertionRawResponse Credential);

[ApiController, Route("api/v1/passkeys"), PasskeyErrors]
[EnableRateLimiting("auth"), ResponseCache(NoStore = true)]
[RequestSizeLimit(131072)]
public sealed class PasskeysController(AeonDb db, PasskeyService service, Accounts accounts,
    TimeProvider clock) : ControllerBase
{
    private Guid Owner => Guid.Parse(User.FindFirstValue("sub")!);
    private string? Origin => Request.Headers.Origin.FirstOrDefault();

    [Authorize, HttpGet]
    public async Task<IActionResult> List(CancellationToken ct) =>
        Ok(await db.Passkeys.Where(k => k.UserId == Owner).OrderBy(k => k.CreatedAt)
            .Select(k => new { k.Id, k.Label, k.CreatedAt, k.LastUsedAt }).ToArrayAsync(ct));

    [Authorize, HttpPost("register/options")]
    public async Task<IActionResult> RegisterOptions(PasskeyAuthorization input, CancellationToken ct)
    {
        var (fido, origin) = service.RelyingParty(Origin);
        var user = await service.ConfirmAsync(Owner, input.Password, input.Code, ct);
        if (await db.Passkeys.CountAsync(k => k.UserId == Owner, ct) >= 10)
            throw new PasskeyRejectedException("Допустимо не более десяти passkey.", 409);
        var ids = await db.Passkeys.Where(k => k.UserId == Owner).Select(k => k.CredentialId).ToArrayAsync(ct);
        var options = fido.RequestNewCredential(new RequestNewCredentialParams
        {
            User = new Fido2User { Id = user.UserId.ToByteArray(), Name = user.Email, DisplayName = user.Nickname },
            ExcludeCredentials = ids.Select(id => new PublicKeyCredentialDescriptor(id)).ToArray(),
            AuthenticatorSelection = new AuthenticatorSelection
            {
                ResidentKey = ResidentKeyRequirement.Required,
                UserVerification = UserVerificationRequirement.Required
            },
            AttestationPreference = AttestationConveyancePreference.None
        });
        var challenge = await service.SaveAsync("REGISTER", options.ToJson(), origin, user, input.Label?.Trim(), ct);
        return Ok(new { ChallengeId = challenge.Id, Options = JsonSerializer.Deserialize<JsonElement>(options.ToJson()) });
    }

    [Authorize, HttpPost("register/finish")]
    public async Task<IActionResult> RegisterFinish(PasskeyRegistration input, CancellationToken ct)
    {
        var (fido, origin) = service.RelyingParty(Origin);
        var challenge = await service.ChallengeAsync(input.ChallengeId, "REGISTER", Owner, origin, ct);
        var user = await db.Users.SingleAsync(u => u.UserId == Owner, ct);
        if (user.IsDemo || user.Status != "ACTIVE" || challenge.SecurityStamp != user.SecurityStamp ||
            await db.Passkeys.CountAsync(k => k.UserId == Owner, ct) >= 10) return Forbid();
        var result = await fido.MakeNewCredentialAsync(new MakeNewCredentialParams
        {
            AttestationResponse = input.Credential,
            OriginalOptions = CredentialCreateOptions.FromJson(challenge.Options),
            IsCredentialIdUniqueToUserCallback = async (args, cancellation) =>
                !await db.Passkeys.AnyAsync(k => k.CredentialId == args.CredentialId, cancellation)
        }, ct);
        user.Touch();
        db.Passkeys.Add(new PasskeyCredential
        {
            UserId = Owner, CredentialId = result.Id, PublicKey = result.PublicKey,
            Label = string.IsNullOrWhiteSpace(challenge.Label) ? "Passkey" : challenge.Label,
            SignCount = result.SignCount
        });
        SecurityEvent(Owner, "PASSKEY_ADDED", "Добавлен passkey");
        await db.SaveChangesAsync(ct);
        return NoContent();
    }

    [HttpPost("login/options")]
    public async Task<IActionResult> LoginOptions(CancellationToken ct)
    {
        var (fido, origin) = service.RelyingParty(Origin);
        var options = fido.GetAssertionOptions(new GetAssertionOptionsParams
        {
            AllowedCredentials = [], UserVerification = UserVerificationRequirement.Required
        });
        var challenge = await service.SaveAsync("LOGIN", options.ToJson(), origin, null, null, ct);
        return Ok(new { ChallengeId = challenge.Id, Options = JsonSerializer.Deserialize<JsonElement>(options.ToJson()) });
    }

    [HttpPost("login/finish")]
    public async Task<IActionResult> LoginFinish(PasskeyAssertion input, CancellationToken ct)
    {
        var (fido, origin) = service.RelyingParty(Origin);
        var challenge = await service.ChallengeAsync(input.ChallengeId, "LOGIN", null, origin, ct);
        var key = await db.Passkeys.SingleOrDefaultAsync(k => k.CredentialId == input.Credential.RawId, ct);
        if (key is null) return Unauthorized();
        var user = await db.Users.SingleAsync(u => u.UserId == key.UserId, ct);
        if (user.IsDemo || user.Status != "ACTIVE" || user.LockedUntil > clock.GetUtcNow()) return Unauthorized();
        var result = await fido.MakeAssertionAsync(new MakeAssertionParams
        {
            AssertionResponse = input.Credential, OriginalOptions = AssertionOptions.FromJson(challenge.Options),
            StoredPublicKey = key.PublicKey, StoredSignatureCounter = key.SignCount,
            IsUserHandleOwnerOfCredentialIdCallback = (args, _) => Task.FromResult(
                args.UserHandle is not null && args.UserHandle.SequenceEqual(user.UserId.ToByteArray()) &&
                args.CredentialId.SequenceEqual(key.CredentialId))
        }, ct);
        if (!user.RecordLogin(true, clock.GetUtcNow())) return Unauthorized();
        key.SignCount = result.SignCount;
        key.LastUsedAt = clock.GetUtcNow();
        key.Version++;
        return Ok(await accounts.StartAsync(user, HttpContext.Connection.RemoteIpAddress ?? IPAddress.None, ct));
    }

    [Authorize, HttpPost("{id:guid}/delete")]
    public async Task<IActionResult> Delete(Guid id, PasskeyAuthorization input, CancellationToken ct)
    {
        var user = await service.ConfirmAsync(Owner, input.Password, input.Code, ct);
        var key = await db.Passkeys.SingleOrDefaultAsync(k => k.Id == id && k.UserId == Owner, ct);
        if (key is null) return NotFound();
        db.Passkeys.Remove(key);
        user.Touch(true);
        SecurityEvent(Owner, "PASSKEY_REMOVED", "Passkey удалён. Предыдущие сеансы завершены.");
        await db.SaveChangesAsync(ct);
        return NoContent();
    }

    private void SecurityEvent(Guid owner, string action, string title)
    {
        db.Audit.Add(new AuditLog { ActorId = owner, Action = action });
        db.Notifications.Add(new Notification { UserId = owner, Kind = "SECURITY", Title = title,
            Body = "Если это действие совершили не вы, проверьте безопасность аккаунта." });
    }
}

public sealed class PasskeyErrorsAttribute : ExceptionFilterAttribute
{
    public override void OnException(ExceptionContext context)
    {
        var (status, title) = context.Exception switch
        {
            PasskeyRejectedException ex => (ex.Status, ex.Message),
            Fido2NetLib.Fido2VerificationException => (400, "Проверка passkey не пройдена."),
            DbUpdateConcurrencyException => (409, "Запрос уже обработан или аккаунт изменился."),
            _ => (0, "")
        };
        if (status == 0) return;
        context.Result = new ObjectResult(new ProblemDetails { Status = status, Title = title }) { StatusCode = status };
        context.ExceptionHandled = true;
    }
}
