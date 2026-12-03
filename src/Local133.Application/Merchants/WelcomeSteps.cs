namespace Local133.Application.Merchants;

/// <summary>Un primer paso del vendedor nuevo: título, explicación y ruta del sitio a la que lleva.</summary>
public sealed record WelcomeStep(string Title, string Description, string Path);

/// <summary>
/// Primeros pasos del vendedor nuevo (ajustes 2026-12-02): los mismos en el correo de bienvenida y en la ventana de
/// bienvenida de Inicio, que sale una sola vez. El catálogo es de Pro (en Básico queda de solo lectura): el texto lo dice.
/// Los dos últimos mandan a «Más»: instalar la PWA y activar las notificaciones push (9.1).
/// </summary>
public static class WelcomeSteps
{
    public const string BankAccountPath = "/app/cuenta-bancaria";
    public const string ProfilePath = "/app/mi-informacion";
    public const string ProductsPath = "/app/productos";

    /// <summary>«Más», donde está la tarjeta «Instalar app» (PWA; solo aparece donde se puede instalar).</summary>
    public const string MorePath = "/app/mas";

    /// <summary>«Notificaciones» (9.1), el renglón de «Más» para activar las notificaciones push en el dispositivo.</summary>
    public const string NotificationsPath = "/app/notificaciones";

    /// <summary>Texto del botón principal (correo y ventana): el primer paso.</summary>
    public const string PrimaryAction = "Registrar mi CLABE";

    public static readonly IReadOnlyList<WelcomeStep> All =
    [
        new("Registra tu CLABE",
            "Con ella empieza la revisión de Banxico; en cuanto quede activa, puedes cobrar.",
            BankAccountPath),
        new("Completa tu información",
            "Nombre del negocio, concepto por defecto, logo, foto del local y teléfono: salen en tus recibos y en tu catálogo.",
            ProfilePath),
        new("Carga tus productos",
            "Arma tu catálogo para cobrar con carrito. Está incluido en Pro y en tu prueba.",
            ProductsPath),
        new("Instala la app",
            "Para una mejor experiencia, entra a Más › Instalar app y tenla a la mano en tu celular como cualquier otra app.",
            MorePath),
        new("Activa las notificaciones",
            "Entra a Más › Notificaciones y actívalas para recibir avisos en tu celular, aunque la app esté cerrada.",
            NotificationsPath),
    ];

    /// <summary>Número (base 1) del paso de instalar la app: la ventana lo oculta si ya corre instalada.</summary>
    public const int InstallStepNumber = 4;
}
