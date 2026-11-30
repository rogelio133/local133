using Local133.Web.Notifications;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.ViewFeatures;

namespace Local133.IntegrationTests.Hosting;

/// <summary>Avisos tipo toast en TempData (<c>TempData.NotifySuccess/NotifyError/…</c>). Sin base ni sitio: corre en CI.</summary>
public class NotificationExtensionsTests
{
    [Fact]
    public void Varios_avisos_se_acumulan_en_orden()
    {
        var tempData = NewTempData();

        tempData.NotifySuccess("Listo");
        tempData.NotifyError("Falló");
        tempData.NotifyWarning("Ojo");
        tempData.NotifyInfo("Dato");

        Assert.Equal(
            [
                new Notification(NotificationKind.Success, "Listo"),
                new Notification(NotificationKind.Error, "Falló"),
                new Notification(NotificationKind.Warning, "Ojo"),
                new Notification(NotificationKind.Info, "Dato"),
            ],
            tempData.TakeNotifications());
    }

    [Fact]
    public void Leerlos_los_consume()
    {
        var provider = new MemoryTempDataProvider();
        var first = NewTempData(provider);
        first.NotifySuccess("Listo");
        first.Save();

        var next = NewTempData(provider);
        Assert.Single(next.TakeNotifications());
        next.Save();

        Assert.Empty(NewTempData(provider).TakeNotifications());
    }

    [Fact]
    public void Un_valor_corrupto_no_rompe_la_pagina()
    {
        var tempData = NewTempData();
        tempData[NotificationExtensions.TempDataKey] = "{no es json";

        Assert.Empty(tempData.TakeNotifications());
    }

    [Fact]
    public void Un_mensaje_vacio_se_ignora()
    {
        var tempData = NewTempData();

        tempData.NotifySuccess("  ");

        Assert.Empty(tempData.TakeNotifications());
    }

    [Theory]
    [InlineData(NotificationKind.Success, true, "text-bg-success", "status")]
    [InlineData(NotificationKind.Info, true, "text-bg-info", "status")]
    [InlineData(NotificationKind.Warning, false, "text-bg-warning", "alert")]
    [InlineData(NotificationKind.Error, false, "text-bg-danger", "alert")]
    public void Exito_e_info_se_borran_solos_y_los_errores_se_quedan(NotificationKind kind, bool autoHide, string css, string role)
    {
        var notification = new Notification(kind, "Mensaje");

        Assert.Equal(autoHide, notification.AutoHide);
        Assert.Equal(css, notification.CssClass);
        Assert.Equal(role, notification.Role);
    }

    private static TempDataDictionary NewTempData(ITempDataProvider? provider = null) =>
        new(new DefaultHttpContext(), provider ?? new MemoryTempDataProvider());

    private sealed class MemoryTempDataProvider : ITempDataProvider
    {
        private IDictionary<string, object> _values = new Dictionary<string, object>();

        public IDictionary<string, object> LoadTempData(HttpContext context) => new Dictionary<string, object>(_values);

        public void SaveTempData(HttpContext context, IDictionary<string, object> values) => _values = new Dictionary<string, object>(values);
    }
}
