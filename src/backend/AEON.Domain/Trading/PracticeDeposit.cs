namespace AEON.Domain;

// This request represents a simulated top-up, never an on-chain transfer.
public sealed class PracticeDeposit
{
    public const decimal Maximum = 10m;
    public Guid DepositId { get; init; } = Guid.CreateVersion7();
    public Guid UserId { get; init; }
    public Guid RequestId { get; init; }
    public decimal Amount { get; init; }
    public DateTimeOffset CreatedAt { get; init; }
    public string Status { get; private set; } = "PENDING";
    public Guid? JournalId { get; private set; }
    public Guid? ReviewedBy { get; private set; }
    public DateTimeOffset? ReviewedAt { get; private set; }
    public string? Reason { get; private set; }

    public void Finish(Guid actor, DateTimeOffset now, bool cancel, Guid? journalId, string? reason)
    {
        if (Status != "PENDING") throw new TradeException("Заявка уже закрыта.", 409);
        if (cancel != (UserId == actor)) throw new TradeException("Действие недоступно.", 403);
        if (cancel && journalId.HasValue) throw new InvalidOperationException("Cancellation cannot credit the user.");
        if (!cancel && !journalId.HasValue && string.IsNullOrWhiteSpace(reason))
            throw new TradeException("Укажите причину отказа.");
        Status = cancel ? "CANCELLED" : journalId.HasValue ? "APPROVED" : "REJECTED";
        JournalId = journalId;
        ReviewedBy = actor;
        ReviewedAt = now;
        Reason = reason;
    }
}
