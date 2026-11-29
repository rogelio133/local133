using System.Globalization;
using Local133.Domain.Subscriptions;

namespace Local133.Application.Subscriptions;

/// <summary>Textos de la ventana de compra (<see cref="PurchaseWindow"/>, 2026-11-28), iguales en el checkout y en «Mi plan».</summary>
public static class PurchaseWindowMessages
{
    private static readonly CultureInfo Mexico = CultureInfo.GetCultureInfo("es-MX");

    /// <summary>«Podrás renovar tu plan a partir del 12 de diciembre.» (con el año si no es el de hoy).</summary>
    public static string RenewOpensOn(DateOnly opensOn, DateOnly today) =>
        $"Podrás renovar tu plan a partir del {DateText(opensOn, today)}.";

    /// <summary>Sección de un plan en el checkout: «Podrás adquirir Básico a partir del 12 de diciembre.».</summary>
    public static string PlanOpensOn(SubscriptionPlan plan, DateOnly opensOn, DateOnly today) =>
        $"Podrás adquirir {plan.Label()} a partir del {DateText(opensOn, today)}.";

    /// <summary>Con Básico que no es anual, Pro se compra cuando quiera.</summary>
    public const string UpgradeAnytime = "Puedes cambiar a Pro cuando quieras: tus días de Básico se vuelven días de Pro.";

    /// <summary>«12 de diciembre», o «12 de diciembre de 2027» si no es el año de <paramref name="today"/>.</summary>
    public static string DateText(DateOnly day, DateOnly today) =>
        day.ToString(day.Year == today.Year ? "d 'de' MMMM" : "d 'de' MMMM 'de' yyyy", Mexico);
}
