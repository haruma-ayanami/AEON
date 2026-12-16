using AEON.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace AEON.Api;

internal sealed class NotificationSender(IServiceScopeFactory scopes, ILogger<NotificationSender> log) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(30));
        while (await timer.WaitForNextTickAsync(ct))
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                var db = scope.ServiceProvider.GetRequiredService<AeonDb>();
                var mail = scope.ServiceProvider.GetRequiredService<Confirmation>();
                var queue = await (from n in db.Notifications join u in db.Users on n.UserId equals u.UserId
                    where n.EmailedAt == null && n.Attempts < 3 && n.CreatedAt >= u.EmailAlertsSince &&
                        u.Status == "ACTIVE" && u.EmailVerifiedAt != null && !u.IsDemo
                    orderby n.CreatedAt select new { n, u.Email }).Take(20).ToArrayAsync(ct);
                foreach (var item in queue)
                {
                    item.n.Attempts++;
                    await db.SaveChangesAsync(ct);
                    try
                    {
                        await mail.SendMailAsync(item.Email, "уведомление",
                            $"{item.n.Title}\nПодробности доступны в разделе «Уведомления» вашего аккаунта.", ct);
                        item.n.EmailedAt = DateTimeOffset.UtcNow;
                        await db.SaveChangesAsync(ct);
                    }
                    catch (System.Net.Mail.SmtpException ex)
                    {
                        log.LogWarning("SMTP delivery failed: {Code}", ex.StatusCode);
                    }
                }
            }
            catch (Exception ex) when (!ct.IsCancellationRequested)
            {
                log.LogWarning("Notification dispatch interrupted: {Reason}", ex.GetType().Name);
            }
        }
    }
}
