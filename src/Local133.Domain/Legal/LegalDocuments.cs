namespace Local133.Domain.Legal;

/// <summary>
/// Versión vigente de los documentos legales. Al cambiar el texto de una página se sube su versión; cada
/// usuario guarda la versión que aceptó al registrarse, y cada pedido de la suscripción la que aceptó al pagar (5.15).
/// </summary>
/// <remarks>
/// Aviso de privacidad <c>2026-12-03</c> (9.1): el identificador del dispositivo y el tipo de navegador al activar las
/// notificaciones push, su finalidad, los servicios de notificaciones del navegador que las entregan y cuándo se borran.
/// Términos y Aviso de privacidad <c>2026-12-02</c>: el correo de contacto (<see cref="ContactEmail"/>) en lugar del
/// marcador <c>[correo de contacto]</c>. Aviso de privacidad <c>2026-12-01</c> (8.3): datos del vendedor adicional (nombre y correo que escribe el dueño al
/// invitarlo), qué ve el dueño y la cookie <c>l133_inv</c> también para su invitación. <c>2026-11-29</c> (7.1): datos y finalidad de la lista de espera, cookie de la invitación y
/// borrado a los 12 meses de las entradas no invitadas o descartadas. Términos <c>2026-12-01</c> (8.6): Pro incluye hasta 3
/// vendedores adicionales (qué pueden hacer, la responsabilidad del dueño y qué pasa en Básico o vencido). Términos
/// <c>2026-11-30</c>: se puede comprar el plan
/// antes del primer cobro, una vez, y lo pagado empieza al terminar la prueba. <c>2026-11-28</c>: cuándo se puede comprar (3 días antes de vencer, 15 en el anual; en la prueba, la gracia y
/// vencido, siempre; Básico mensual sube a Pro cuando quiera) y la conversión de Básico a Pro 1 a 1. <c>2026-11-27</c>
/// (5.18): planes Básico y Pro sin gratuito, prueba de 15 días al primer cobro, vencimiento sin cobros, cambio de plan y
/// aceptación en cada pedido (el Aviso de privacidad sigue en esa versión). <c>2026-11-24</c>: la versión de la 5.11, con
/// el plan gratuito.
/// </remarks>
public static class LegalDocuments
{
    public const int VersionMaxLength = 20;

    public const string CurrentTermsVersion = "2026-12-02";
    public const string CurrentPrivacyNoticeVersion = "2026-12-03";

    /// <summary>
    /// Correo de contacto de los textos legales y del pie de la portada. Reenvío con ImprovMX a un buzón propio (ver
    /// <c>azure.md</c>, «Mantenimiento 2026-12-02»). Cambiarlo cambia el texto: subir las dos versiones.
    /// </summary>
    public const string ContactEmail = "contacto@local133.com.mx";
}
