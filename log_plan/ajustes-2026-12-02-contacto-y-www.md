# Ajustes 2026-12-02 — Correo de contacto y `www`

## Qué se hizo
- **Buzón de contacto**: `contacto@local133.com.mx` reenvía a un Gmail con ImprovMX (cuenta gratuita). En Akky: MX `mx1.improvmx.com` (10) y `mx2.improvmx.com` (20), y TXT `v=spf1 include:spf.improvmx.com ~all` en la raíz. Probado con un correo real: llegó en ~5 min (el primero de un remitente nuevo).
- **Incidente**: primero se activó el «redireccionamiento de correo» de Akky, que apagó los DNS personalizados y tiró portada, portal y registros de Resend. Soporte de Akky confirmó que no conviven. Se restauró la zona y se cambió a ImprovMX. Nota en `azure.md` para no repetirlo.
- **`www.local133.com.mx`**: no existía ni en el DNS ni en Azure. CNAME a `local133landing-dkhkewfbcxc4f7f9.westus3-01.azurewebsites.net` + TXT `asuid.www` en Akky; alta en el App Service `local133landing` con certificado administrado (SNI), con la CLI de Azure.
- **Redirección `www` ⇒ raíz** en la portada: `UseRewriter(new RewriteOptions().AddRedirectToNonWww(301))` en `Program.cs`, después de `UseForwardedHeaders()`. Conserva ruta y parámetros.
- **Contacto en la portada**: `LegalDocuments.ContactEmail` (Domain, enlazado en la portada) en la columna nueva «Contacto» del pie y en los 7 marcadores `[correo de contacto]` (4 del Aviso, 3 de los Términos), como `mailto:`. Sin WhatsApp (decisión del 2026-12-02). Términos y Aviso de privacidad suben a `2026-12-02`. `[razón social y domicilio]` sigue como marcador.

- **Responsable y borrador** (mismo día, misma versión `2026-12-02`, aún sin publicar): el Aviso de privacidad nombra al responsable, «Rogelio Pacheco Elorza, que opera Local133, con domicilio ubicado en G. Marconi 39D, El Oasis, 55728 San Francisco Coacalco, Estado de México, México», en lugar del marcador `[razón social y domicilio]`. Los Términos ya no muestran el cuadro «Borrador pendiente de revisión legal»; el Aviso lo conserva.

- **Sin borrador en el Aviso y sin el renglón del comprobante** (mismo día, misma versión): el Aviso de privacidad tampoco muestra el cuadro de borrador (se quitó). En los Términos (sección 6) se oculta, con un comentario Razor que no llega al navegador, el renglón «Cada pedido pagado tiene un comprobante, que no es una factura…»; los Términos quedan con 3 ligas `mailto:` visibles (había 4).

- **Preguntas y tabla de planes** (mismo día): la respuesta de «¿Qué diferencia hay entre Básico y Pro?» (`_Faq.cshtml`) agrega que con Pro se puede invitar hasta 3 vendedores adicionales, que cobran desde su celular con su propia cuenta y depositan a la cuenta bancaria del dueño. El comentario de `_Pricing.cshtml` suma `_Faq` a los lugares que cambian si se mueve `DefaultMaxAdditionalSellers`. Además se vuelve a ocultar la fila «Próximamente: QR impreso del puesto y reportes» de la tabla: el merge de `feature_vendedores_2` (ed1b032) la había regresado, aunque se ocultó el 2026-12-01 (`dcbc5a5`).

- **Herramientas** (mismo día): dos tarjetas nuevas en `_Tools.cshtml`, ambas de Pro: «Catálogo público» (liga personalizada con el nombre del negocio, ejemplo `local133.com.mx/tienda/tu-negocio`) y «Vendedores adicionales» (hasta 3, cobran desde su celular con su propia cuenta y depositan a la cuenta bancaria del dueño). Quedan 8 tarjetas.

- **Sombra de Pro en el carrusel** (mismo día): en celular y tablet la sombra de `.plan-card-featured` (`0 24px 48px`) llegaba a los puntos del carrusel y la pista (con `overflow-x`) la cortaba en seco. Debajo de lg ahora es `0 8px 16px` (cabe en los 28 px de relleno inferior de `.pricing-track`); la grande queda solo desde lg. También se corrigió «exportación aExcel» en la tarjeta Básico.

## Pruebas
- Preguntas y tabla: `LandingPageTests.La_tabla_de_planes_compara_Basico_con_Pro` vuelve a pasar (11 renglones) y ahora revisa que la pregunta mencione «invitar hasta 3 vendedores adicionales». `Local133.LandingPage.Tests`: 106 de 106.
- `CanonicalHostTests` (nueva): `www` con `/`, `?codigo=`, `/terminos`, `/tienda/…?pagina=` y un `.css` ⇒ 301 a la raíz con la misma ruta; la raíz responde 200.
- `LandingPageTests.El_pie_lleva_el_correo_de_contacto` (nueva); `No_muestra_datos_pendientes` ahora revisa que no haya ligas `wa.me`.
- `LegalPagesTests.El_correo_de_contacto_ya_no_es_marcador_y_la_razon_social_si` (antes `Los_datos_del_responsable_siguen_marcados_como_pendientes`).
- Responsable y borrador: `LegalPagesTests.El_correo_de_contacto_y_la_razon_social_ya_no_son_marcadores` (sin `<mark>` en ninguna de las dos páginas), `El_aviso_de_privacidad_nombra_al_responsable_y_su_domicilio` y `Solo_el_aviso_de_privacidad_muestra_el_aviso_de_borrador` (nuevas). 103 de 104: falla `LandingPageTests.La_tabla_de_planes_compara_Basico_con_Pro` (espera 11 renglones, hay 12), que ya fallaba en `main` antes de este ajuste.
- Sin borrador y sin comprobante: `Solo_el_aviso_de_privacidad_muestra_el_aviso_de_borrador` pasa a `Ningun_documento_legal_muestra_el_aviso_de_borrador`; nueva `Los_terminos_no_muestran_el_renglon_del_comprobante_del_pedido`. `Local133.LandingPage.Tests`: 107 de 107.
- `Local133.LandingPage.Tests`: 101 de 101. `dotnet build src/Local133.Web` sin errores.
- DNS revisado con `nslookup` contra `ns1.akkyservicios.mx` y 8.8.8.8; `https://www.local133.com.mx` responde 200 con certificado válido (sin la redirección, que llega al publicar).

## Revisión con Playwright
- Pie de la portada en 375, 768 y 1280 px: «Contacto» baja a su propio renglón en 375 y queda como tercera columna en 768 y 1280; sin scroll horizontal; liga de 44 px de alto.
- Aviso de privacidad (1280) y Términos (375 y 768): versión `2026-12-02`, 4 y 3 ligas `mailto:` con el estilo de las demás ligas, solo queda la marca de la razón social; sin scroll horizontal.
- Consola sin errores ni avisos; recursos sin 404.
- Responsable y borrador: Términos (375 y 1280) sin el cuadro de borrador (0 `.alert`); Aviso de privacidad (375 y 768) con el responsable y su domicilio, sin `<mark>` y con el cuadro de borrador; sin scroll horizontal; consola sin errores ni avisos.
- Sin borrador y sin comprobante: Aviso de privacidad y Términos en 375, 768 y 1280 px sin cuadro de borrador (0 `.alert`); la sección 6 de los Términos con 10 renglones, el último «Podemos cambiar los precios…», sin «Cada pedido pagado»; sin scroll horizontal; consola sin errores ni avisos.
- Sombra de Pro: con el carrusel en la tarjeta Pro, en 375 y 768 px la sombra ya no toca los puntos ni se corta; en 1280 px (sin puntos) conserva la sombra grande. Sin scroll horizontal; en consola solo el aviso de Browser Link de Visual Studio. Revisado sobre la portada que corría desde Visual Studio (el watcher de Sass recompiló el CSS); falta correr `Local133.LandingPage.Tests` con el sitio detenido en Visual Studio.
- Herramientas: 8 tarjetas en 375 (1 columna), 768 (2) y 1280 px (3, la última fila con 2); sin scroll horizontal ni texto desbordado. En 375 la liga de ejemplo se partía en el guion de «tu-negocio»: se envolvió en `text-nowrap` para que corte después de «tienda/». Ese cambio y «a Excel» no llegaron por recarga en caliente: falta verlos tras recompilar.
- Preguntas: «¿Qué diferencia hay entre Básico y Pro?» abierta en 375, 768 y 1280 px con el texto nuevo; tabla de planes con 11 renglones y sin «Próximamente»; sin scroll horizontal; consola sin errores ni avisos.

## Pendientes
- Publicar la portada y el portal desde el mismo commit (la versión legal es compartida) y comprobar en producción la redirección 301 de `www`.
- Revisión legal de Términos y Aviso `2026-12-02`.
