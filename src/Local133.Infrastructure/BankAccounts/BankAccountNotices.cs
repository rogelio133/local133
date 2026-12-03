using System.Globalization;
using Local133.Application.Admin.Alerts;
using Local133.Application.BankAccounts;
using Local133.Application.Notifications;
using Local133.Domain.BankAccounts;
using Local133.Domain.Common;
using Local133.Domain.Merchants;
using Local133.Domain.Notifications;
using Local133.Infrastructure.Email;
using Local133.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Local133.Infrastructure.BankAccounts;

/// <summary>
/// <see cref="IBankAccountNotices"/> (9.4): avisos de la cuenta en el sitio y por push al dueño, por
/// <see cref="INotificationService"/> (que decide el push con <see cref="NotificationPushPolicy"/>). Las llaves van por
/// el id de la cuenta en Pey, que cambia al reenviar la CLABE: una activación nueva vuelve a avisar. Sin filtro
/// multi-tenant (webhook y job). Nunca lanza.
/// </summary>
internal sealed class BankAccountNotices(
    AppDbContext db,
    INotificationService notifications,
    IAdminAlerts adminAlerts,
    TimeProvider clock,
    ILogger<BankAccountNotices> logger) : IBankAccountNotices
{
    public async Task ActivatedAsync(int bankAccountId, CancellationToken cancellationToken = default)
    {
        try
        {
            var account = await AccountAsync(bankAccountId, cancellationToken);
            if (account is null)
            {
                return;
            }

            var (title, body) = MerchantEmails.BankAccountActiveNotice();
            await notifications.NotifyAsync(new NotificationRequest(
                account.MerchantId, NotificationType.BankAccountActive, title, body, MerchantEmails.ChargePath,
                ActiveKey(account.PeyBankAccountId)), CancellationToken.None);
        }
        catch (Exception ex)
        {
            // El cambio de estatus ya se guardó: el aviso no tumba el webhook ni el job.
            logger.LogError(ex, "No se pudo avisar que la cuenta bancaria {BankAccountId} quedó activa", bankAccountId);
        }
    }

    public async Task FailedAsync(int bankAccountId, CancellationToken cancellationToken = default)
    {
        try
        {
            var account = await AccountAsync(bankAccountId, cancellationToken);
            if (account is null)
            {
                return;
            }

            var day = MexicoTime.Today(clock.GetUtcNow());
            var masked = Clabe.Mask(account.Clabe);
            var message = MerchantEmails.BankAccountError(
                Merchant.GreetingNameFor(account.OwnerName, account.BusinessName), masked);
            var result = await notifications.NotifyAsync(new NotificationRequest(
                account.MerchantId, NotificationType.BankAccountError, message.Title, message.Body,
                MerchantEmails.BankAccountPath, ErrorKey(account.PeyBankAccountId, day), message.Email), CancellationToken.None);

            // A9: la misma transición, al admin (solo push). Tiene su propia llave por cuenta y día.
            if (result is NotificationResult.Created)
            {
                await adminAlerts.RaiseAsync(
                    AdminAlertMessages.BankAccountError(account.MerchantId, account.BusinessName, account.Id, masked, day),
                    CancellationToken.None);
            }
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "No se pudo avisar que la cuenta bancaria {BankAccountId} pasó a ERROR", bankAccountId);
        }
    }

    /// <summary><c>bank:active:{id de Pey}</c>.</summary>
    public static string ActiveKey(string peyBankAccountId) => $"bank:active:{peyBankAccountId}";

    /// <summary><c>bank:error:{id de Pey}:{yyyyMMdd}</c> (día en México).</summary>
    public static string ErrorKey(string peyBankAccountId, DateOnly day) =>
        string.Create(CultureInfo.InvariantCulture, $"bank:error:{peyBankAccountId}:{day:yyyyMMdd}");

    private Task<AccountInfo?> AccountAsync(int bankAccountId, CancellationToken cancellationToken) =>
        db.BankAccounts.IgnoreQueryFilters().AsNoTracking()
            .Where(b => b.Id == bankAccountId)
            .Join(db.Merchants.IgnoreQueryFilters(), b => b.MerchantId, m => m.Id, (b, m) => new AccountInfo(
                b.Id, b.MerchantId, b.PeyBankAccountId, b.Clabe, m.OwnerName, m.BusinessName))
            .SingleOrDefaultAsync(cancellationToken);

    private sealed record AccountInfo(
        int Id, int MerchantId, string PeyBankAccountId, string Clabe, string? OwnerName, string? BusinessName);
}
