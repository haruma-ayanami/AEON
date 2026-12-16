using AEON.Api;
using AEON.Application;
using AEON.Contracts;
using AEON.Domain;
using AEON.Infrastructure;
using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;

var connectionString = Environment.GetEnvironmentVariable("ConnectionStrings__Aeon")
    ?? throw new InvalidOperationException("Set ConnectionStrings__Aeon with scripts/local-db.ps1.");
if (new NpgsqlConnectionStringBuilder(connectionString).Database != "aeon_local")
    throw new InvalidOperationException("Regression checks require the isolated aeon_local database.");

await using var connection = new NpgsqlConnection(connectionString);
await connection.OpenAsync();
var options = new DbContextOptionsBuilder<AeonDb>().UseNpgsql(connection).UseSnakeCaseNamingConvention().Options;
await using var db = new AeonDb(options);
await using var transaction = await db.Database.BeginTransactionAsync();
using var services = new ServiceCollection().AddLogging().AddSignalR().Services
    .AddSingleton<IDataProtectionProvider>(new EphemeralDataProtectionProvider()).BuildServiceProvider();
var protection = services.GetRequiredService<IDataProtectionProvider>();
var hub = services.GetRequiredService<IHubContext<P2PHub>>();
TradingService Trading(AeonDb context) => new(context, protection, TimeProvider.System, new NoFactor(), hub,
    NullLogger<TradingService>.Instance);
var prefix = "reg_" + Guid.NewGuid().ToString("N")[..12];
AppUser User(string suffix)
{
    var u = new AppUser { Nickname = prefix + suffix, Email = prefix + suffix + "@example.org",
        PasswordHash = "regression-account-cannot-sign-in" };
    u.Confirm(DateTimeOffset.UtcNow);
    db.Users.Add(u);
    return u;
}
var seller = User("_s");
var buyer = User("_b");
var blocked = User("_x");
blocked.SetBlocked("Regression");
await db.SaveChangesAsync();
var sellerAccount = new LedgerAccount { OwnerUserId = seller.UserId };
db.AccountsLedger.Add(sellerAccount);
var custody = await db.AccountsLedger.SingleAsync(a => a.AccountType == "SYSTEM_CUSTODY");
var credit = new LedgerJournal { IdempotencyKey = prefix, Operation = "DEPOSIT", Description = "Rolled back regression" };
credit.Transfer(custody, sellerAccount, 10m);
db.Journals.Add(credit);
var offer = new Offer { OwnerId = seller.UserId, Side = "SELL", Method = "SBP", Price = 1000m,
    TotalAmount = 10m, AvailableAmount = 10m, MinOrderFiat = 1m, MaxOrderFiat = 10000m,
    PaymentWindowMin = 15, RequestId = Guid.NewGuid(), RequestHash = prefix,
    EncryptedDetails = protection.CreateProtector("AEON.P2P.TestPayment.v1").Protect("Regression") };
db.Offers.Add(offer);
await db.SaveChangesAsync();

try
{
    await Trading(db).OpenAsync(blocked.UserId, new OpenDeal(offer.OfferId, 1m, null, Guid.NewGuid()), default);
    throw new Exception("FAIL: blocked buyer opened escrow.");
}
catch (TradeException ex) when (ex.Status == 403) { }
Console.WriteLine("PASS: blocked actor cannot create escrow.");

var nativeAsset = await db.Assets.SingleAsync(a => a.AssetId == Sepolia.EtherId);
db.Entry(nativeAsset).Property(a => a.IsActive).CurrentValue = false;
await db.SaveChangesAsync();
var publisher = new OffersController(db, Trading(db), TimeProvider.System)
{
    ControllerContext = new ControllerContext
    {
        HttpContext = new DefaultHttpContext
        {
            User = new ClaimsPrincipal(new ClaimsIdentity([new Claim("sub", seller.UserId.ToString())], "regression"))
        }
    }
};
try
{
    await publisher.Publish(new PublishOffer("SELL", "SBP", 1000m, 1m, 1m, 1000m, 15,
        "Regression", "Test details", Guid.NewGuid()), default);
    throw new Exception("FAIL: hidden asset accepted a new offer.");
}
catch (TradeException ex) when (ex.Status == 409) { }
try
{
    await Trading(db).OpenAsync(buyer.UserId, new OpenDeal(offer.OfferId, 1m, null, Guid.NewGuid()), default);
    throw new Exception("FAIL: hidden asset accepted a new escrow.");
}
catch (TradeException ex) when (ex.Status == 409) { }
db.Entry(nativeAsset).Property(a => a.IsActive).CurrentValue = true;
await db.SaveChangesAsync();
Console.WriteLine("PASS: a hidden asset cannot publish offers or start new escrow.");

// Two contexts deliberately retain the same original versions. The first
// transaction wins, and the stale writer must not reserve another six ETH.
await using var stale = new AeonDb(options);
await stale.Database.UseTransactionAsync(transaction.GetDbTransaction());
await stale.Users.LoadAsync();
await stale.Offers.LoadAsync();
await stale.AccountsLedger.LoadAsync();
await Trading(db).OpenAsync(buyer.UserId, new OpenDeal(offer.OfferId, 6m, null, Guid.NewGuid()), default);
try
{
    await Trading(stale).OpenAsync(buyer.UserId, new OpenDeal(offer.OfferId, 6m, null, Guid.NewGuid()), default);
    throw new Exception("FAIL: stale writer double-spent escrow.");
}
catch (DbUpdateConcurrencyException) { }
catch (TradeException ex) when (ex.Status == 409) { }
Console.WriteLine("PASS: overlapping escrow reservation cannot overspend.");

db.ChangeTracker.Clear();
var balance = await db.AccountsLedger.Where(a => a.OwnerUserId == seller.UserId).Select(a => a.Balance).SingleAsync();
var locked = await db.Escrows.Join(db.Deals, e => e.DealId, d => d.DealId, (e, d) => new { e, d })
    .Where(x => x.d.SellerId == seller.UserId && x.e.Status == "LOCKED").SumAsync(x => x.e.Amount);
if (balance != 4m || locked != 6m) throw new Exception("FAIL: escrow/account delta is incorrect.");
Console.WriteLine("PASS: available + escrow equals initial ten ETH.");

// A user blocked after the request loaded its identity changes Version. The
// pending financial write must roll back, even though its tracked status is old.
await using var oldIdentity = new AeonDb(options);
await oldIdentity.Database.UseTransactionAsync(transaction.GetDbTransaction());
await oldIdentity.Users.SingleAsync(u => u.UserId == buyer.UserId);
var target = await db.Users.SingleAsync(u => u.UserId == buyer.UserId);
target.SetBlocked("Concurrent block regression");
await db.SaveChangesAsync();
try
{
    await Trading(oldIdentity).OpenAsync(buyer.UserId, new OpenDeal(offer.OfferId, 1m, null, Guid.NewGuid()), default);
    throw new Exception("FAIL: concurrent block was ignored at commit.");
}
catch (DbUpdateConcurrencyException) { }
Console.WriteLine("PASS: concurrent security change invalidates financial commit.");
await db.Database.ExecuteSqlRawAsync("SET CONSTRAINTS ALL IMMEDIATE");
Console.WriteLine("PASS: deferred journal and account integrity checks.");
await transaction.CreateSavepointAsync("invalid_balance");
try
{
    await db.Database.ExecuteSqlInterpolatedAsync(
        $"UPDATE funds.ledger_account SET balance = balance + 1 WHERE account_id = {sellerAccount.AccountId}");
    throw new Exception("FAIL: direct balance alteration was accepted.");
}
catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.CheckViolation)
{
    await transaction.RollbackToSavepointAsync("invalid_balance");
}
Console.WriteLine("PASS: database rejects an account balance without matching postings.");
await transaction.CreateSavepointAsync("unposted_entries");
await db.Database.ExecuteSqlRawAsync("SET CONSTRAINTS ALL DEFERRED");
await using (var bad = new AeonDb(options))
{
    await bad.Database.UseTransactionAsync(transaction.GetDbTransaction());
    var journal = new LedgerJournal { IdempotencyKey = prefix + "_invalid", Operation = "TRANSFER",
        Description = "Balanced entries without updating their accounts" };
    journal.Entries.Add(new LedgerEntry { JournalId = journal.JournalId, AccountId = sellerAccount.AccountId,
        Amount = 1m, BalanceAfter = 5m });
    journal.Entries.Add(new LedgerEntry { JournalId = journal.JournalId, AccountId = custody.AccountId,
        Amount = -1m, BalanceAfter = custody.Balance - 1m });
    bad.Journals.Add(journal);
    await bad.SaveChangesAsync();
    try
    {
        await bad.Database.ExecuteSqlRawAsync("SET CONSTRAINTS ALL IMMEDIATE");
        throw new Exception("FAIL: balanced postings without account updates were accepted.");
    }
    catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.CheckViolation)
    {
        await transaction.RollbackToSavepointAsync("unposted_entries");
    }
}
Console.WriteLine("PASS: database rejects balanced entries without matching account updates.");
await transaction.RollbackAsync();
Console.WriteLine("All regression data rolled back.");

internal sealed class NoFactor : ISecondFactor
{
    public bool Verify(AppUser user, string? code) => !user.TwoFactorEnabled;
}
