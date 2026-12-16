using System.ComponentModel.DataAnnotations;
using System.Net.Mail;

namespace AEON.Contracts;

public sealed class SingleEmailAttribute : ValidationAttribute
{
    public override bool IsValid(object? value) =>
        value is string email && MailAddress.TryCreate(email, out var address)
        && address.Address == email && !email.Any(char.IsControl);
}

public record RegisterRequest(
    [Required, EmailAddress, SingleEmail, MaxLength(254)] string Email,
    [Required, RegularExpression(@"[a-zA-Z0-9_]{3,32}")] string Nickname,
    [Required, StringLength(128, MinimumLength = 12)] string Password,
    bool AcceptedTerms);

public record LoginRequest(
    [Required, EmailAddress, SingleEmail, MaxLength(254)] string Email,
    [Required, MaxLength(128)] string Password, [MaxLength(24)] string? Code = null);

public record ConfirmRequest([Required, MaxLength(1024)] string Token);
public record RefreshRequest([Required, StringLength(64, MinimumLength = 64)] string RefreshToken);
public record CreateWalletRequest([Range(1, 32767)] short NetworkId, [Required, MaxLength(100)] string Label);

public record Profile(Guid UserId, string Email, string Nickname, DateTimeOffset CreatedAt,
    string Role, bool TwoFactorEnabled, short KycLevel, int Unread, bool IsDemo);
public record TokenPair(string AccessToken, DateTimeOffset ExpiresAt, string RefreshToken, DateTimeOffset RefreshExpiresAt);
public record AssetInfo(int AssetId, short NetworkId, string Network, string Symbol, string Name, short Decimals,
    bool IsTestnet, string AssetType, string? ContractAddress, string NetworkName, long? ChainId,
    string NativeSymbol, string? ExplorerTxUrl);
public record WalletInfo(Guid WalletId, short NetworkId, string Label, string CustodyType, string Status, DateTimeOffset CreatedAt);
