using System.Security.Claims;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;
using AEON.Domain;
using AEON.Infrastructure;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace AEON.Api;

public sealed class EvidenceFiles(IDataProtectionProvider provider)
{
    internal const string Prefix = "[AEON:attachment:v1]";
    internal const int Limit = 5 * 1024 * 1024;
    internal record Metadata(string Name, long Size, string Digest);

    // Every filename is generated from a server-side ID. Never reuse the submitted path.
    internal static string PathFor(Guid messageId)
    {
        var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        if (!Path.IsPathFullyQualified(local))
            throw new TradeException("Хранилище вложений недоступно.", 503);
        var directory = Directory.CreateDirectory(Path.Combine(local, "AEON", "evidence"));
        return Path.Combine(directory.FullName, $"{messageId:N}.aeon");
    }

    private IDataProtector Scope(Guid deal, Guid message, string kind) =>
        provider.CreateProtector("AEON.Evidence.v1", deal.ToString(), message.ToString(), kind);

    internal Metadata? Read(Guid deal, Guid message, string body)
    {
        if (!body.StartsWith(Prefix, StringComparison.Ordinal)) return null;
        return JsonSerializer.Deserialize<Metadata>(Scope(deal, message, "metadata").Unprotect(body[Prefix.Length..]));
    }

    internal string Encode(Guid deal, Guid message, Metadata metadata) =>
        Prefix + Scope(deal, message, "metadata").Protect(JsonSerializer.Serialize(metadata));

    internal byte[] Encrypt(Guid deal, Guid message, byte[] bytes) => Scope(deal, message, "file").Protect(bytes);
    internal byte[] Decrypt(Guid deal, Guid message, byte[] bytes) => Scope(deal, message, "file").Unprotect(bytes);

    internal static Metadata Inspect(string name, ReadOnlySpan<byte> bytes)
    {
        var ext = Path.GetExtension(name).ToLowerInvariant();
        var valid = ext switch
        {
            ".jpg" or ".jpeg" => bytes.StartsWith((ReadOnlySpan<byte>)[0xff, 0xd8, 0xff]) &&
                bytes.EndsWith((ReadOnlySpan<byte>)[0xff, 0xd9]),
            ".png" => bytes.StartsWith((ReadOnlySpan<byte>)[137, 80, 78, 71, 13, 10, 26, 10]) &&
                bytes.Length >= 45 && bytes[12..16].SequenceEqual("IHDR"u8) &&
                bytes[^8..^4].SequenceEqual("IEND"u8),
            ".pdf" => bytes.StartsWith("%PDF-"u8) && bytes[Math.Max(0, bytes.Length - 1024)..].IndexOf("%%EOF"u8) >= 0,
            _ => false
        };
        if (!valid) throw new TradeException("Допустимы только файлы PNG, JPEG и PDF.");
        var safe = Regex.Replace(Path.GetFileNameWithoutExtension(name), @"[^\p{L}\p{Nd} _-]", "_").Trim();
        if (safe.Length == 0) safe = "document";
        return new Metadata(safe[..Math.Min(100, safe.Length)] + ext, bytes.Length,
            Convert.ToHexString(SHA256.HashData(bytes)));
    }
}

public sealed record UploadEvidence(IFormFile File, Guid RequestId);

[ApiController, Authorize, TradeErrors]
[Route("api/v1/p2p/deals/{dealId:guid}/attachments")]
public sealed class AttachmentsController(AeonDb db, TradingService service, EvidenceFiles storage) : ControllerBase
{
    private Guid Owner => Guid.Parse(User.FindFirstValue("sub")!);
    private bool Arbiter => User.IsInRole("ADMIN") || User.IsInRole("ARBITER");

    [HttpPost, Consumes("multipart/form-data")]
    [RequestSizeLimit(EvidenceFiles.Limit + 16384)]
    [RequestFormLimits(MultipartBodyLengthLimit = EvidenceFiles.Limit + 1024,
        MemoryBufferThreshold = EvidenceFiles.Limit + 16384, ValueCountLimit = 5, ValueLengthLimit = 128)]
    public async Task<IActionResult> Upload(Guid dealId, [FromForm] UploadEvidence request, CancellationToken ct)
    {
        var owner = Owner;
        var deal = await service.FindAsync(dealId, owner, Arbiter, ct);
        if (request.RequestId == Guid.Empty || request.File is null || request.File.Length is < 1 or > EvidenceFiles.Limit)
            throw new TradeException("Укажите идентификатор запроса и один файл до 5 МиБ.");
        var bytes = new byte[checked((int)request.File.Length)];
        await using (var stream = request.File.OpenReadStream()) await stream.ReadExactlyAsync(bytes, ct);
        var metadata = EvidenceFiles.Inspect(request.File.FileName, bytes);

        var messages = db.ChatMessages.Where(m => m.DealId == dealId && m.SenderId == owner);
        var previous = await messages.SingleOrDefaultAsync(m => m.RequestId == request.RequestId, ct);
        if (previous is not null)
        {
            if (storage.Read(dealId, previous.MessageId, previous.Body) != metadata)
                throw new TradeException("Идентификатор сообщения уже занят.", 409);
            return NoContent();
        }
        if (await messages.CountAsync(m => m.Body.StartsWith(EvidenceFiles.Prefix), ct) >= 10)
            throw new TradeException("Лимит вложений одного участника на сделку — 10 файлов.", 409);
        deal.RecordMessage();
        var id = Guid.CreateVersion7();
        var message = new ChatMessage
        {
            MessageId = id, DealId = dealId, SenderId = owner, RequestId = request.RequestId,
            Body = storage.Encode(dealId, id, metadata)
        };
        db.ChatMessages.Add(message);
        var path = EvidenceFiles.PathFor(id);
        try
        {
            await using (var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None, 4096, true))
                await file.WriteAsync(storage.Encrypt(dealId, id, bytes), ct);
            await service.SaveAsync(deal, owner, "EVIDENCE", "Новое вложение в чате сделки.", ct);
        }
        catch
        {
            // A cancellation can arrive after PostgreSQL committed. Keep a file
            // referenced by a committed row, and keep it when the outcome cannot
            // be determined. An orphan is recoverable; missing evidence is not.
            var safeToDelete = false;
            try
            {
                using var inspect = new CancellationTokenSource(TimeSpan.FromSeconds(5));
                safeToDelete = !await db.ChatMessages.AsNoTracking().AnyAsync(m => m.MessageId == id, inspect.Token);
            }
            catch { /* Leave uncertain outcomes for a later storage sweep. */ }
            if (safeToDelete)
            {
                try { System.IO.File.Delete(path); }
                catch (IOException) { /* A later storage sweep may retry cleanup. */ }
                catch (UnauthorizedAccessException) { /* Preserve the original failure. */ }
            }
            throw;
        }
        return NoContent();
    }

    [HttpGet("{messageId:guid}")]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public async Task<IActionResult> Download(Guid dealId, Guid messageId, CancellationToken ct)
    {
        await service.FindAsync(dealId, Owner, Arbiter, ct);
        var message = await db.ChatMessages.SingleOrDefaultAsync(m => m.DealId == dealId && m.MessageId == messageId, ct);
        if (message is null || storage.Read(dealId, messageId, message.Body) is not { } metadata) return NotFound();
        var path = EvidenceFiles.PathFor(messageId);
        if (!System.IO.File.Exists(path)) return NotFound();
        var data = storage.Decrypt(dealId, messageId, await System.IO.File.ReadAllBytesAsync(path, ct));
        Response.Headers.XContentTypeOptions = "nosniff";
        return File(data, "application/octet-stream", metadata.Name);
    }
}
