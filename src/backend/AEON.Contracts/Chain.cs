using System.ComponentModel.DataAnnotations;

namespace AEON.Contracts;

public record AddressRequest([Required, RegularExpression("0x[0-9a-fA-F]{40}")] string Address);
public record AddressChallenge(string Message, string Token, DateTimeOffset ExpiresAt);
public record AddressProof([Required, MaxLength(4096)] string Token,
    [Required, RegularExpression("0x[0-9a-fA-F]{130}")] string Signature);
public record AddressInfo(Guid AddressId, string Address, DateTimeOffset VerifiedAt, BalanceInfo? Balance,
    AssetBalanceInfo[]? Balances = null);
public record AssetBalanceInfo(int AssetId, string Symbol, string? Amount, long? FirstBlock,
    long? BlockNumber, DateTimeOffset? UpdatedAt);
public record BalanceInfo(string Symbol, string Amount, long FirstBlock, long BlockNumber, DateTimeOffset UpdatedAt);
public record TransferInfo(string TxHash, long BlockNumber, DateTimeOffset BlockTime,
    string From, string To, string Direction, string Amount, string Symbol, int AssetId = 1, short Decimals = 18, int Position = -1);
