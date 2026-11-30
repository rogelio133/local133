using System.Text.Json;
using Microsoft.AspNetCore.Mvc.ViewFeatures;

namespace Local133.Web.Notifications;

/// <summary>
/// Avisos tipo toast después de un POST (PRG): cualquier controlador o Razor Page llama
/// <c>TempData.NotifySuccess("…")</c> (o <c>NotifyError</c>, etc.) antes de redirigir, y <c>Views/Shared/_Notifications</c>
/// (incluido en <c>_Scripts</c>, o sea en todos los layouts) los pinta en la siguiente página.
/// </summary>
public static class NotificationExtensions
{
    public const string TempDataKey = "local133:notifications";

    public static void Notify(this ITempDataDictionary tempData, NotificationKind kind, string message)
    {
        ArgumentNullException.ThrowIfNull(tempData);
        if (string.IsNullOrWhiteSpace(message))
        {
            return;
        }

        var list = Read(tempData.Peek(TempDataKey));
        list.Add(new Notification(kind, message));
        tempData[TempDataKey] = JsonSerializer.Serialize(list);
    }

    public static void NotifySuccess(this ITempDataDictionary tempData, string message) => tempData.Notify(NotificationKind.Success, message);

    public static void NotifyInfo(this ITempDataDictionary tempData, string message) => tempData.Notify(NotificationKind.Info, message);

    public static void NotifyWarning(this ITempDataDictionary tempData, string message) => tempData.Notify(NotificationKind.Warning, message);

    public static void NotifyError(this ITempDataDictionary tempData, string message) => tempData.Notify(NotificationKind.Error, message);

    /// <summary>Lee y consume los avisos pendientes (no se vuelven a mostrar).</summary>
    public static IReadOnlyList<Notification> TakeNotifications(this ITempDataDictionary tempData)
    {
        ArgumentNullException.ThrowIfNull(tempData);
        return Read(tempData[TempDataKey]);
    }

    private static List<Notification> Read(object? value)
    {
        if (value is not string json || json.Length == 0)
        {
            return [];
        }

        try
        {
            return JsonSerializer.Deserialize<List<Notification>>(json)?
                .Where(n => n is not null && !string.IsNullOrWhiteSpace(n.Message) && Enum.IsDefined(n.Kind))
                .ToList() ?? [];
        }
        catch (JsonException)
        {
            return [];
        }
    }
}
