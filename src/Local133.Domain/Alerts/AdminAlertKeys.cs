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

    private static string Cap(string key) =>
        key.Length <= AdminAlert.DedupKeyMaxLength ? key : key[..AdminAlert.DedupKeyMaxLength];
}
