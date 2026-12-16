namespace AEON.Domain;
public sealed class PasskeyCredential
{
    public Guid Id { get; init; } = Guid.CreateVersion7();
    public Guid UserId { get; init; }
    public required byte[] CredentialId { get; init; }
    public required byte[] PublicKey { get; init; }
    public required string Label { get; init; }
    public uint SignCount { get; set; }
    public int Version { get; set; }
    public DateTimeOffset CreatedAt { get; init; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? LastUsedAt { get; set; }
}
public sealed class PasskeyChallenge
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public Guid? UserId { get; init; }
    public required string Kind { get; init; }
    public required string Options { get; init; }
    public required string Origin { get; init; }
    public Guid? SecurityStamp { get; init; }
    public string? Label { get; init; }
    public DateTimeOffset ExpiresAt { get; init; }
    public DateTimeOffset? UsedAt { get; set; }
}
