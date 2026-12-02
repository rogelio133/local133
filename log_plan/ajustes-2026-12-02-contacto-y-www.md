# Ajustes 2026-12-02 — Correo de contacto y `www`

## Qué se hizo
- **Buzón de contacto**: `contacto@local133.com.mx` reenvía a un Gmail con ImprovMX (cuenta gratuita). En Akky: MX `mx1.improvmx.com` (10) y `mx2.improvmx.com` (20), y TXT `v=spf1 include:spf.improvmx.com ~all` en la raíz. Probado con un correo real: llegó en ~5 min (el primero de un remitente nuevo).
- **Incidente**: primero se activó el «redireccionamiento de correo» de Akky, que apagó los DNS personalizados y tiró portada, portal y registros de Resend. Soporte de Akky confirmó que no conviven. Se restauró la zona y se cambió a ImprovMX. Nota en `azure.md` para no repetirlo.
- **`www.local133.com.mx`**: no existía ni en el DNS ni en Azure. CNAME a `local133landing-dkhkewfbcxc4f7f9.westus3-01.azurewebsites.net` + TXT `asuid.www` en Akky; alta en el App Service `local133landing` con certificado administrado (SNI), con la CLI de Azure.
- **Redirección `www` ⇒ raíz** en la portada: `UseRewriter(new RewriteOptions().AddRedirectToNonWww(301))` en `Program.cs`, después de `UseForwardedHeaders()`. Conserva ruta y parámetros.
- **Contacto en la portada**: `LegalDocuments.ContactEmail` (Domain, enlazado en la portada) en la columna nueva «Contacto» del pie y en los 7 marcadores `[correo de contacto]` (4 del Aviso, 3 de los Términos), como `mailto:`. Sin WhatsApp (decisión del 2026-12-02). Términos y Aviso de privacidad suben a `2026-12-02`. `[razón social y domicilio]` sigue como marcador.

## Pruebas
- `CanonicalHostTests` (nueva): `www` con `/`, `?codigo=`, `/terminos`, `/tienda/…?pagina=` y un `.css` ⇒ 301 a la raíz con la misma ruta; la raíz responde 200.
- `LandingPageTests.El_pie_lleva_el_correo_de_contacto` (nueva); `No_muestra_datos_pendientes` ahora revisa que no haya ligas `wa.me`.
- `LegalPagesTests.El_correo_de_contacto_ya_no_es_marcador_y_la_razon_social_si` (antes `Los_datos_del_responsable_siguen_marcados_como_pendientes`).
- `Local133.LandingPage.Tests`: 101 de 101. `dotnet build src/Local133.Web` sin errores.
- DNS revisado con `nslookup` contra `ns1.akkyservicios.mx` y 8.8.8.8; `https://www.local133.com.mx` responde 200 con certificado válido (sin la redirección, que llega al publicar).

## Revisión con Playwright
- Pie de la portada en 375, 768 y 1280 px: «Contacto» baja a su propio renglón en 375 y queda como tercera columna en 768 y 1280; sin scroll horizontal; liga de 44 px de alto.
- Aviso de privacidad (1280) y Términos (375 y 768): versión `2026-12-02`, 4 y 3 ligas `mailto:` con el estilo de las demás ligas, solo queda la marca de la razón social; sin scroll horizontal.
- Consola sin errores ni avisos; recursos sin 404.

## Pendientes
- Publicar la portada y el portal desde el mismo commit (la versión legal es compartida) y comprobar en producción la redirección 301 de `www`.
- Revisión legal de Términos y Aviso `2026-12-02`.
