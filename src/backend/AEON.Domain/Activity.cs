namespace AEON.Domain;

public sealed class Notification
{
    public Guid NotificationId { get; init; } = Guid.CreateVersion7();
    public Guid UserId { get; init; }
    public required string Kind { get; init; }
    public required string Title { get; init; }
    public required string Body { get; init; }
    public Guid? ResourceId { get; init; }
    public DateTimeOffset CreatedAt { get; init; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? ReadAt { get; set; }
    public DateTimeOffset? EmailedAt { get; set; }
    public int Attempts { get; set; }
}

public sealed class PaymentDetail
{
    public Guid Id { get; init; } = Guid.CreateVersion7();
    public Guid UserId { get; init; }
    public required string Label { get; init; }
    public required string Method { get; init; }
    public required string ProtectedData { get; init; }
}

public sealed class AuditLog
{
    public long AuditId { get; init; }
    public Guid ActorId { get; init; }
    public required string Action { get; init; }
    public Guid? ResourceId { get; init; }
    public DateTimeOffset CreatedAt { get; init; } = DateTimeOffset.UtcNow;
}

public sealed class KycVerification
{
    public Guid VerificationId { get; init; } = Guid.CreateVersion7();
    public Guid UserId { get; init; }
    public required string NameProtected { get; init; }
    public required string Country { get; init; }
    public string Status { get; set; } = "PENDING";
    public DateTimeOffset CreatedAt { get; init; } = DateTimeOffset.UtcNow;
    public Guid? ReviewerId { get; set; }
    public string? Reason { get; set; }
    public DateTimeOffset? ReviewedAt { get; set; }
}

public sealed class RiskLabel
{
    public required string Address { get; init; }
    public required string Reason { get; set; }
    public DateTimeOffset CreatedAt { get; init; } = DateTimeOffset.UtcNow;
}
