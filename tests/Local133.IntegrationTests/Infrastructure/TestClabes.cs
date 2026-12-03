using System.Globalization;
using Local133.Domain.BankAccounts;

namespace Local133.IntegrationTests.Infrastructure;

/// <summary>
/// CLABEs válidas para sembrar cuentas (5.2: la CLABE es única entre vendedores, así que la de prueba de Pey solo
/// la puede tener uno). Formato: <c>0121800</c> + número a 10 dígitos + dígito verificador.
/// </summary>
public static class TestClabes
{
    /// <summary>CLABE válida y distinta por vendedor (determinista: las pruebas la pueden recalcular).</summary>
    public static string For(int merchantId)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(merchantId);
        var body = "0121800" + merchantId.ToString("D10", CultureInfo.InvariantCulture);
        return body + Clabe.CheckDigit(body).ToString(CultureInfo.InvariantCulture);
    }
}
