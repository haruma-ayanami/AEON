namespace AEON.Domain;

public sealed class Offer
{
    public Guid OfferId { get; init; } = Guid.CreateVersion7();
    public Guid OwnerId { get; init; }
    public int AssetId { get; init; } = Sepolia.EtherId;
    public string FiatCode { get; init; } = "RUB";
    public required string Side { get; init; }
    public required string Method { get; init; }
    public string Terms { get; init; } = "";
    public string? EncryptedDetails { get; init; }
    public decimal Price { get; init; }
    public decimal TotalAmount { get; init; }
    public decimal AvailableAmount { get; set; }
    public decimal MinOrderFiat { get; init; }
    public decimal MaxOrderFiat { get; init; }
    public int PaymentWindowMin { get; init; }
    public string Status { get; private set; } = "ACTIVE";
    public Guid RequestId { get; init; }
    public required string RequestHash { get; init; }
    public DateTimeOffset CreatedAt { get; init; } = DateTimeOffset.UtcNow;
    public DateTimeOffset UpdatedAt { get; private set; } = DateTimeOffset.UtcNow;
    public int Version { get; private set; }

    public decimal Reserve(decimal amount, DateTimeOffset now)
    {
        if (Status != "ACTIVE" || amount > AvailableAmount)
            throw new TradeException("Объявление недоступно или остаток изменился.", 409);
        var fiat = decimal.Round(amount * Price, 2, MidpointRounding.AwayFromZero);
        if (amount <= 0 || fiat < MinOrderFiat || fiat > MaxOrderFiat)
            throw new TradeException("Сумма вне лимитов объявления.");
        AvailableAmount -= amount;
        UpdatedAt = now;
        Version++;
        return fiat;
    }

    public void Restore(decimal amount, DateTimeOffset now)
    {
        AvailableAmount += amount;
        Version++;
        UpdatedAt = now;
    }

    public void ChangeStatus(string status, DateTimeOffset now)
    {
        if (Status == "CLOSED" || Status == "BLOCKED" && status != "PAUSED")
            throw new TradeException("Статус объявления изменить нельзя.", 409);
        Status = status;
        Version++;
        UpdatedAt = now;
    }
}

public sealed class Deal
{
    public Guid DealId { get; init; } = Guid.CreateVersion7();
    public long DealNumber { get; init; }
    public Guid OfferId { get; init; }
    public Guid BuyerId { get; init; }
    public Guid SellerId { get; init; }
    public Guid TakerId { get; init; }
    public Guid RequestId { get; init; }
    public required string RequestHash { get; init; }
    public decimal Amount { get; init; }
    public decimal FiatAmount { get; init; }
    public decimal Price { get; init; }
    public required string Method { get; init; }
    public required string EncryptedDetails { get; init; }
    public string Status { get; private set; } = "CREATED";
    public string? CancelReason { get; private set; }
    public DateTimeOffset CreatedAt { get; init; }
    public DateTimeOffset PaymentDeadlineAt { get; init; }
    public DateTimeOffset? PaidAt { get; private set; }
    public DateTimeOffset? CompletedAt { get; private set; }
    public DateTimeOffset? CancelledAt { get; private set; }
    public int Version { get; private set; }

    public bool Participates(Guid id) => id == BuyerId || id == SellerId;

    public void RecordMessage()
    {
        if (Status is "COMPLETED" or "CANCELLED")
            throw new TradeException("Чат закрытой сделки доступен только для чтения.", 409);
        Version++;
    }

    public DealStatusHistory Transition(string next, Guid? actor, DateTimeOffset now, string? reason = null)
    {
        bool allowed = (Status, next) switch
        {
            ("CREATED", "ESCROW_LOCKED") => actor == TakerId,
            ("ESCROW_LOCKED", "CANCELLED") => actor == BuyerId ||
                (actor is null && now >= PaymentDeadlineAt),
            ("ESCROW_LOCKED", "PAYMENT_SENT") => actor == BuyerId && now < PaymentDeadlineAt,
            ("ESCROW_LOCKED", "DISPUTE") => actor.HasValue && Participates(actor.Value) && now < PaymentDeadlineAt,
            ("PAYMENT_SENT", "COMPLETED") => actor == SellerId,
            ("PAYMENT_SENT", "DISPUTE") => actor.HasValue && Participates(actor.Value),
            ("DISPUTE", "COMPLETED" or "CANCELLED") => actor.HasValue && !Participates(actor.Value),
            _ => false
        };
        if (!allowed) throw new TradeException("Действие недоступно. Обновите сделку.", 409);
        var entry = new DealStatusHistory
        {
            DealId = DealId, ActorUserId = actor, FromStatus = Status,
            ToStatus = next, CreatedAt = now, Reason = reason
        };
        Status = next;
        Version++;
        if (next == "PAYMENT_SENT") PaidAt = now;
        if (next == "COMPLETED") CompletedAt = now;
        if (next == "CANCELLED")
        {
            CancelledAt = now;
            CancelReason = reason;
        }
        return entry;
    }
}

public sealed class Escrow
{
    public Guid EscrowId { get; init; } = Guid.CreateVersion7();
    public Guid DealId { get; init; }
    public Guid LockJournalId { get; init; }
    public Guid? SettleJournalId { get; set; }
    public decimal Amount { get; init; }
    public string Status { get; set; } = "LOCKED";
    public DateTimeOffset LockedAt { get; init; }
    public DateTimeOffset? SettledAt { get; set; }
}

public sealed class DealStatusHistory
{
    public long HistoryId { get; init; }
    public Guid DealId { get; init; }
    public string? FromStatus { get; init; }
    public required string ToStatus { get; init; }
    public Guid? ActorUserId { get; init; }
    public string? Reason { get; init; }
    public DateTimeOffset CreatedAt { get; init; }
}

public sealed class ChatMessage
{
    public Guid MessageId { get; init; } = Guid.CreateVersion7();
    public Guid DealId { get; init; }
    public Guid SenderId { get; init; }
    public Guid RequestId { get; init; }
    public required string Body { get; init; }
    public DateTimeOffset CreatedAt { get; init; } = DateTimeOffset.UtcNow;
}

public sealed class Dispute
{
    public Guid DisputeId { get; init; } = Guid.CreateVersion7();
    public Guid DealId { get; init; }
    public Guid OpenedBy { get; init; }
    public required string Description { get; init; }
    public string Status { get; set; } = "OPEN";
    public Guid? ArbiterId { get; set; }
    public string? Resolution { get; set; }
    public string? ResolutionComment { get; set; }
    public DateTimeOffset OpenedAt { get; init; }
    public DateTimeOffset? ResolvedAt { get; set; }
}

public sealed class DealFeedback
{
    public Guid FeedbackId { get; init; } = Guid.CreateVersion7();
    public Guid DealId { get; init; }
    public Guid AuthorId { get; init; }
    public Guid RecipientId { get; init; }
    public required string Rating { get; init; }
    public string Comment { get; init; } = "";
    public DateTimeOffset CreatedAt { get; init; } = DateTimeOffset.UtcNow;
}
