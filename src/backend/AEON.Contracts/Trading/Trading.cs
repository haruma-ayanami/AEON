using System.ComponentModel.DataAnnotations;

namespace AEON.Contracts;

public record PublishOffer(
    [Required, RegularExpression("BUY|SELL")] string Side,
    [Required, RegularExpression("SBP|BANK_CARD|CASH")] string Method,
    decimal Price, decimal TotalAmount, decimal MinOrderFiat, decimal MaxOrderFiat,
    [Range(15, 60)] int PaymentWindowMin, [MaxLength(2000)] string? Terms, [MaxLength(500)] string? Details,
    Guid RequestId);
public record OfferState([Required, RegularExpression("ACTIVE|PAUSED|CLOSED")] string Status);
public record OpenDeal(Guid OfferId, decimal Amount, [MaxLength(500)] string? Details, Guid RequestId);
public record RaiseDispute([Required, MaxLength(4000)] string Description);
public record ResolveDeal([Required, RegularExpression("RELEASE_TO_BUYER|REFUND_TO_SELLER")] string Resolution,
    [Required, MaxLength(2000)] string Comment);
public record ChatInput([Required, MaxLength(4000)] string Body, Guid RequestId);
public record SubmitFeedback([Required, RegularExpression("POSITIVE|NEGATIVE")] string Rating,
    [MaxLength(500)] string? Comment);
