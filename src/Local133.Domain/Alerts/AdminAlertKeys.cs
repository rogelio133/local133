using System.Globalization;

namespace Local133.Domain.Alerts;

/// <summary>
/// Llaves de <see cref="AdminAlert.DedupKey"/> (P6): llevan el bloque de la hora (UTC), así que de cada tipo sale a lo
/// más una alerta por hora. El pago sin venta (A4) no se agrupa: cada pago importa, una por transacción.
/// </summary>
public static class AdminAlertKeys
{
    /// <summary>«2026120318»: la hora UTC del instante.</summary>
    public static string HourBlock(DateTimeOffset now) =>
        now.UtcDateTime.ToString("yyyyMMddHH", CultureInfo.InvariantCulture);

    public static string PeyAuthentication(DateTimeOffset now) => $"pey-auth:{HourBlock(now)}";

    public static string PeyUnavailable(DateTimeOffset now) => $"pey-down:{HourBlock(now)}";

    public static string WebhooksFailing(DateTimeOffset now) => $"webhooks:failed:{HourBlock(now)}";

    public static string WebhooksMissing(DateTimeOffset now) => $"webhooks:missing:{HourBlock(now)}";

    public static string WebhookSignatures(DateTimeOffset now) => $"webhooks:signatures:{HourBlock(now)}";

    public static string UnmatchedPayment(string peyTransactionId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(peyTransactionId);
        return Cap($"unmatched:{peyTransactionId.Trim()}");
    }

    public static string JobFailed(string jobName, DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(jobName);
        var block = HourBlock(now);
        var name = jobName.Trim();
        var room = AdminAlert.DedupKeyMaxLength - "job:".Length - block.Length - 1;
        return $"job:{(name.Length <= room ? name : name[..room])}:{block}";
    }

    /// <summary>A9: una por cuenta y por día (en México) en que pasó a ERROR.</summary>
    public static string BankAccountError(int bankAccountId, DateOnly day) =>
        string.Create(CultureInfo.InvariantCulture, $"bank-error:{bankAccountId}:{day:yyyyMMdd}");

    /// <summary>A7: una por cargo pagado.</summary>
    public static string SubscriptionPaid(int subscriptionChargeId) =>
        string.Create(CultureInfo.InvariantCulture, $"sub-paid:{subscriptionChargeId}");

    /// <summary>A8: una por entrada de la lista de espera.</summary>
    public static string WaitlistJoined(int waitlistEntryId) =>
        string.Create(CultureInfo.InvariantCulture, $"waitlist:{waitlistEntryId}");

    /// <summary>A8: una por vendedor registrado.</summary>
    public static string MerchantSignedUp(int merchantId) =>
        string.Create(CultureInfo.InvariantCulture, $"signup:{merchantId}");

    /// <summary>A11: uno por día (en México).</summary>
    public static string DailySummary(DateOnly day) =>
        string.Create(CultureInfo.InvariantCulture, $"admin-summary:{day:yyyy-MM-dd}");

    /// <summary>A12: una por día (en México) en que corre el job de la suscripción.</summary>
    public static string PlansExpired(DateOnly day) =>
        string.Create(CultureInfo.InvariantCulture, $"expired-today:{day:yyyy-MM-dd}");

    private static string Cap(string key) =>
        key.Length <= AdminAlert.DedupKeyMaxLength ? key : key[..AdminAlert.DedupKeyMaxLength];
}
