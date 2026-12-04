# Plan de desarrollo — Portal de cobros CoDi para vendedores informales (Pey API)

## 1. Contexto

Plataforma para que vendedores informales (tianguis, mercados, bazares, puestos) cobren con CoDi usando la API de Pey. El vendedor se registra, da de alta su cuenta bancaria, y cobra generando un QR (carrito o monto directo). El negocio cobra una **suscripción**: un plan gratuito con límites y un plan Pro de $199 al mes o $1,990 al año (IVA incluido), con 30 días de prueba, que se paga con el link de pago de Pey. *(Cambio 2026-11-18: reemplaza la comisión del 3 % por venta, agrupada en estados de cuenta semanales. Diseño en [actualizaciones/suscripciones_2026_11_18.md](actualizaciones/suscripciones_2026_11_18.md).)* *(Cambio 2026-11-26, pendiente de implementar en la 5.12–5.18: se quita el gratuito. Quedan Básico ($99, o $69 para fundadores) y Pro ($199, o $149 para fundadores), con una prueba de Pro de 15 días que empieza con el primer cobro pagado. Al vencer, el vendedor no genera cobros hasta que paga, y el pago es un checkout por pasos. Diseño en [actualizaciones/planes_basico_pro_2026_11_26.md](actualizaciones/planes_basico_pro_2026_11_26.md).)*

Repositorio vacío (`c:\personalprojects\local133`): proyecto desde cero.

**Decisiones confirmadas**
- **ASP.NET Core 10 MVC** (vistas Razor + Bootstrap 5, móvil primero) en un solo proyecto web que también expone la API REST interna, el webhook y el hub SignalR; portal cliente y admin como áreas MVC. *(Cambio 2026-11-09: reemplaza la SPA React original. Cambio 2026-11-16: de .NET 9 a .NET 10 LTS, [bitácora](log_plan/mantenimiento-net10.md).)*
- **SQL Server** con EF Core 10.
- **Correo con Resend** (SDK oficial .NET, HTML armado en el código, llave de solo envío). Sin `Resend:ApiKey` los correos se guardan en disco. *(Cambio 2026-11-17, [bitácora](log_plan/mantenimiento-resend.md).)*
- **Correo «Tu cuenta ya está activa»** al pasar el vendedor a activo (alta, webhook, sondeo o botón), uno por vendedor, y layout de marca para todos los correos. *(Cambio 2026-11-18, [bitácora](log_plan/mantenimiento-correo-cuenta-activa.md).)*
- **Formularios de Identity a prueba de doble envío** (botón deshabilitado al enviar y, si el login llega dos veces con la sesión ya iniciada, redirección en vez del 400). *(Corrección 2026-11-26 por un error en producción, [bitácora](log_plan/mantenimiento-doble-envio-login.md).)*
- **Sesión persistente con Google y Facebook** (la PWA en Android pedía entrar otra vez en menos de un día). *(Corrección 2026-11-28, [bitácora](log_plan/mantenimiento-sesion-persistente-login-externo.md).)*
- **Sin login con Facebook**: solo correo y contraseña, y Google. *(Cambio 2026-12-01, [bitácora](log_plan/mantenimiento-quitar-login-facebook.md).)*
- **Ajustes 2026-11-26** (marca, navegación con sesión, concepto del cobro, «Mi información», recibo, Ventas, «Más», PWA, menú del admin y categorías), por bloques según el [documento de los ajustes](actualizaciones/ajustes_2026_11_26.md#implementación):
  - ✅ Bloque 1, marca y navegación (logo `01.png` en Web y en la portada, «Local133» junto al logo, la barra según el rol, `returnUrl` solo del área del rol, `/` con sesión redirige y home sin barra), 2026-11-26, [bitácora](log_plan/ajustes-2026-11-26-marca-y-navegacion.md);
  - ✅ Bloque 2, concepto y «Mi información» (el concepto a Pey ya no lleva el nombre del negocio, concepto por defecto que precarga Cobrar › Monto, nombre de la persona solo con letras), 2026-11-26, [bitácora](log_plan/ajustes-2026-11-26-concepto-y-mi-informacion.md);
  - ✅ Bloque 3, pantallas del vendedor: ✅ 9 recibo tipo ticket (dientes con máscara CSS, folio solo con sesión, ícono más grande), 2026-11-26; ✅ 10 Ventas (resumen del día en una fila y paginador con botones de 44 px en todas las pantallas), 2026-11-26; ✅ 11 «Más» con tarjetas (2 y 3 por fila, ícono de color, nueva «Contraseña y acceso»), 2026-11-26. [Bitácora](log_plan/ajustes-2026-11-26-pantallas-del-vendedor.md);
  - ✅ Bloque 4, PWA instalable (manifest, service worker que no guarda datos, página «Sin conexión» y tarjeta «Instalar app» en «Más», con instrucciones para iOS; solo en las pantallas de la app, nunca en el recibo ni en la tienda), 2026-11-26, [bitácora](log_plan/ajustes-2026-11-26-pwa.md);
  - ✅ Bloque 5, menú del admin (ancho fijo de 15rem, ícono en su columna y etiqueta que se parte a su lado, y en escritorio se oculta a un riel de íconos con tooltip, recordado en el navegador), 2026-11-26, [bitácora](log_plan/ajustes-2026-11-26-menu-del-admin.md);
  - ✅ Bloque 6, categorías de productos (elegir o crear una al dar de alta o editar un producto, pantalla «Categorías» para agregar, renombrar, borrar y ordenar arrastrando o con ↑/↓, filtros en Productos y en el carrito, y catálogo público agrupado con «Otros» al final), 2026-11-27, [bitácora](log_plan/ajustes-2026-11-26-categorias.md).
- ✅ **Ajustes 2026-11-27**: recibo público (sin encabezado ni pie, con aviso de que no es comprobante oficial) y catálogo público (barra rosa con el logo, sin pie) **movidos a la portada**, que pide los datos a la API pública de solo lectura del portal (`/api/public`); las ligas viejas redirigen (301). Concepto «Local133 plan {plan} {N} mes/meses» en la metadata del link de la suscripción. 2026-11-27, [bitácora](log_plan/ajustes-2026-11-27-recibo-tienda-portada.md).
- ✅ **Ajustes 2026-11-28**: **ventana de compra** de la suscripción (con plan vigente se compra desde 3 días antes de vencer, o 15 si el último pago fue anual; en la prueba, la gracia y vencido, siempre; con Básico que no es anual se sube a Pro cuando quiera; lo aplica el servidor), **un solo botón** en «Mi plan» («Adquirir plan» / «Renovar plan», a la lista de planes), conversión de Básico a Pro **1 a 1** y Términos `2026-11-28`. 2026-11-28, [bitácora](log_plan/ajustes-2026-11-28-ventana-de-renovacion.md).
- ✅ **Ajustes 2026-11-30**: buscadores del admin sin etiqueta («Buscar por …» en el placeholder), **chips de filtros** en un solo componente (fila con scroll y borde difuminado, 44 px, contadores discretos y «Todas» primero), logo en el listado de Clientes, palomita al doble en «¡Listo!», pie centrado en «Revisa tu correo», portada con **encabezado fijo** y la sección actual marcada en el menú, «Banxico habilita tu cuenta», ligas legales en otra pestaña y **pago del plan antes del primer cobro** (la prueba sigue empezando con el primer cobro y lo pagado va después; Términos `2026-11-30`). 2026-11-30, [bitácora](log_plan/ajustes-2026-11-30-filtros-portada-y-pago-antes-del-cobro.md).
- ✅ **Ajustes 2026-12-02**: correo de contacto `contacto@local133.com.mx` (reenvío con ImprovMX) en el pie de la portada y en Términos y Aviso de privacidad (versión `2026-12-02` de los dos, sin WhatsApp), y `www.local133.com.mx` dado de alta en Azure con certificado y redirigido con 301 a la raíz desde la portada. 2026-12-02, [bitácora](log_plan/ajustes-2026-12-02-contacto-y-www.md).
- ✅ **Bienvenida al vendedor nuevo**: correo con los primeros pasos (CLABE, «Mi información», productos e instalar la app desde Más) cuando la cuenta ya sirve (alta confirmada o al confirmar el correo, nunca junto con el de confirmación) y la misma lista en una ventana de Inicio que sale una sola vez; ninguna de las dos para el vendedor adicional. 2026-12-02, [bitácora](log_plan/ajustes-2026-12-02-bienvenida.md).
- ✅ **«Más» como lista agrupada**: renglones «Tu negocio» / «Tu cuenta» con los íconos, fuentes y colores de la portada (solo en esa pantalla), etiqueta del plan en «Mi plan» e «Invita y gana» como tarjeta flotante con los días de premio; el vendedor adicional ve solo «Tu cuenta». 2026-12-02, [bitácora](log_plan/ajustes-2026-12-02-menu-mas.md).
- ✅ **«Contraseña y email» dentro de cada portal**: las páginas de contraseña y correo se ven con la barra del vendedor («Más» activa, título «Contraseña y email») o dentro del layout del admin («Mi cuenta» activa); el menú solo trae Contraseña y Correo (sin «Perfil» ni «Cuentas externas») y Correo ya no muestra un cuadro rojo vacío. 2026-12-03, [bitácora](log_plan/ajustes-2026-12-03-contrasena-y-email.md).
- La suscripción se paga con **link de pago de Pey** (cae en la cuenta de la plataforma) y se concilia por webhook. Tiene 5 días de gracia; si no paga, el vendedor **baja solo al plan gratuito**, sin suspensión. *(Cambio 2026-11-18: antes, estado de cuenta semanal pagado con QR CoDi y suspensión por falta de pago.)* *(Cambio 2026-11-26, desde la 5.12: sin gratuito. Al terminar la gracia, la prueba, un premio o un regalo, el vendedor queda **vencido**: no genera cobros, pero conserva el acceso de lectura y puede pagar. Sigue sin haber suspensión por falta de pago. El pago es un **checkout por pasos** (plan, duración, resumen del pedido, Pey y confirmación con comprobante). [Diseño](actualizaciones/planes_basico_pro_2026_11_26.md).)*
- **CLABE única** entre vendedores y **programa de afiliados**: un código por vendedor; 10 días de Pro por cada referido que pague y 30 % de un mes para el referido. *(2026-11-18)*
- Además del QR dinámico: **QR fijo del puesto**, **cobro por número celular** y **recibo compartible**.

---

## 2. Hallazgos de la API de Pey (afectan el diseño)

Base URL `https://api.pey.mx` · Auth `Authorization: Bearer <api-key>` · Sin sandbox (se prueba en producción con $0.01).

| # | Hallazgo | Consecuencia |
|---|---|---|
| 1 | Pey deposita **directo a la CLABE del vendedor**; no hay split de pagos | La plataforma nunca toca el dinero del vendedor. Su ingreso es la suscripción, que se paga aparte con link de pago. *(Antes: comisión del 3 % facturada en estados de cuenta; cambio 2026-11-18.)* |
| 2 | Una sola API key de la plataforma registra N cuentas (`POST /bank-account`) y cada cobro elige destino con `bankAccountId` | Modelo multi-vendedor con **una API key y un webhook** (Pey permite 1 webhook por API key). |
| 3 | Alta de cuenta tarda **hasta 5 días hábiles** (Banxico) | Pantalla de "cuenta en revisión" + notificación al activarse. El vendedor puede cargar productos mientras tanto. |
| 4 | Webhook `bank.account.updated` **solo se envía al pasar a `ACTIVE`** | `ERROR` (y `errorMessage`) solo se detecta con **polling** a `GET /bank-account/{id}` ⇒ job en segundo plano. |
| 5 | `amount: 0` en `POST /codi/qr` = el pagador escribe el monto; `expiration: 0` = no expira | Habilita el **QR fijo imprimible**. |
| 6 | `expiration` en segundos: `0` o **mínimo 360** | QR dinámico de venta con 600 s; no se puede menos de 6 min. |
| 7 | `numRef` máx. 7 dígitos; `metadata` hasta 50 pares escalares (vuelven como string en `metadata.externalMetadata`) | `numRef` = folio corto de venta; `metadata` = `{kind, merchantId, saleId}` para conciliar. El link de la suscripción lleva `{kind: "subscription", merchantId, subscriptionChargeId}`. |
| 8 | Webhooks firmados con **Standard Webhooks** (`webhook-id`, `webhook-timestamp`, `webhook-signature`; se valida el body crudo) | Verificar firma + idempotencia por `webhook-id` y por `transactionId`. |
| 9 | CLABE de prueba que activa de inmediato: `012180015826225713` (Ramón Orraca Lascurain); pagos no se devuelven | Usarla en desarrollo con montos de $0.01. |
| 10 | `POST /bank-account` exige `alias`, `name`, `clabe`, `entity`; no acepta `taxId` | El formulario necesita **tipo de titular (persona/empresa)**, que no estaba en la idea original. |
| 11 | No está documentado webhook de rechazo/expiración de push ni si un QR puede pagarse más de una vez | Modelar **Pagos separados de Ventas** (un QR ⇒ 0..N pagos) y expirar ventas por tiempo. Confirmar con soporte de Pey. |
| 12 | **Link de pago** (`POST /payment-link/create`): no acepta `bankAccountId` ni concepto, así que el dinero cae en la cuenta de la plataforma. Acepta CoDi y tarjeta. `successUrl`/`backUrl` deben ser HTTPS. **No expira ni se cancela**; `POST /payment-link/update` solo cambia el monto en `pending` | Sirve para cobrar la suscripción, no para las ventas del vendedor. Un link por cargo; todo link pagado se abona, aunque sea viejo. |
| 13 | Webhook `payment_link.status_updated` (`pending`/`processing`/`paid`; `paymentLinkId`, `clientReferenceId`, `transactions[]` con `amountBreakdown {base, tip, fee}` y `applicationFee`). `GET /payment-link/{id}` también puede dar `partial`, sin documentar. Con tarjeta el `fee` parece sumarse a lo que paga el cliente | Abonar solo con `paid` y una suma de `base` que cubra el monto; `partial` ⇒ revisión manual. Respaldo con `GET /payment-link/{id}`. Confirmar con Pey quién paga `fee` y `applicationFee`. |

### Enumeradores de Pey (para `Domain/Pey`)

```csharp
enum PeyCodiStatus        { PENDING, PROCESSING, ACTIVE, ERROR }   // estatus cuenta bancaria
enum PeyEntity            { BUSINESS, PERSON }
enum PeyTransactionStatus { PENDING, PAID }
enum PeyPaymentMethod     { CARD, CODI }
enum PeyPayableType       { PAYMENT_LINK, API_CODI_QR, API_CODI_PN }
enum PeyPaymentLinkStatus { pending, processing, paid, partial }   // suscripciones (link de pago)
enum PeyOwnerType         { API_KEY }
// webhook "type"
"codi.qr.payment_received" | "codi.pn.payment_received" | "bank.account.updated" | "payment_link.status_updated"
// error.type  → { "error": { "message", "type", "requestId" } }
INVALID_REQUEST, INVALID_AMOUNT, INVALID_PARAMETER, INCOMPLETE_PARAMETERS, INVALID_CLABE, INVALID_STATE,
INVALID_PARAMETERS (plural, en listados), BANK_ACCOUNT_NOT_FOUND, NOT_FOUND, FORBIDDEN, AUTH_ERROR, BAD_REQUEST, REQUEST_PARSING_ERROR,
PEY_CONSISTENCY_ERROR, CONCURRENT_UPDATE, SERVICE_UNAVAILABLE, FLAGS_UNAVAILABLE, INTERNAL_SERVER_ERROR
```

`codiStatus`: `PENDING` recibida, aún no enviada a Banxico · `PROCESSING` en trámite · `ACTIVE` puede cobrar · `ERROR` falló (ver `errorMessage`).

### Enumeradores propios

```csharp
enum MerchantStatus  { PendingBankAccount, BankAccountInReview, Active, Suspended, Disabled }
enum ChargeMethod    { DynamicQr, StaticQr, PushNotification }
enum SaleSource      { Cart, DirectAmount, OpenAmount }      // OpenAmount = QR fijo
enum SaleStatus      { Pending, Paid, Expired, Cancelled }
enum SuspensionReason{ Admin, BankAccountError }             // la falta de pago ya no suspende (2026-11-18)
enum PlanTier        { Onboarding, Trial, Basic, Pro, Grace, Expired } // calculado, no se guarda (5.12; antes Free)
enum SubscriptionPlan         { Basic, Pro }                 // 5.12, en periodos y cargos
enum SubscriptionPackage      { OneMonth, ThreeMonths, SixMonths, Annual }
enum SubscriptionPeriodKind   { Trial, Paid, ReferralReward, AdminGrant, Conversion, Transition } // los dos últimos desde la 5.12
enum SubscriptionChargeStatus { Pending, Processing, Paid, Partial, Failed }
```

### Dónde se invoca cada API

| Paso del flujo | Llamada / evento |
|---|---|
| Vendedor guarda cuenta bancaria | `POST /bank-account` → guardar `id` + `codiStatus` ⇒ `BankAccountInReview` |
| Activación | Webhook `bank.account.updated` ⇒ `Active` + email al vendedor |
| Detectar rechazo / respaldo | Job a las 9:00, 13:00 y 18:00 (CDMX): `GET /bank-account/{id}` para cuentas `PENDING/PROCESSING` |
| Cobrar venta (carrito o monto) | `POST /codi/qr` `{amount, concept, expiration:600, numRef, generateImage:false, bankAccountId, metadata}` → la vista Razor dibuja `qrString` en el navegador con **QRCode.js** (Pey no genera la imagen: con ella responde más lento) |
| QR fijo del puesto | `POST /codi/qr` `{amount:0, expiration:0, bankAccountId, metadata:{kind:"static"}}` (una vez por vendedor) |
| Cobro por celular | `POST /codi/pn` `{amount, phoneNumber(10), concept, expiration≥360, bankAccountId, metadata}` → `transactionId` |
| Confirmar pago | Webhooks `codi.qr.payment_received` (match por `codiQrId`) y `codi.pn.payment_received` (sin `codiQrId`: match por el `transactionId` que devolvió `POST /codi/pn`, guardado en `Sales.PeyTransactionId`) |
| Respaldo si se pierde webhook | `GET /transaction/codi/qr/{idc}` para ventas pendientes; nocturno `GET /transaction/bank-account/{id}` |
| Pago de la suscripción | `POST /payment-link/create` `{amount, successUrl, backUrl, hasTip:false, clientReferenceId:"sub-{id}", metadata:{kind:"subscription", merchantId, subscriptionChargeId}}` (sin `bankAccountId`: cae en la cuenta de la plataforma) |
| Confirmar pago de la suscripción | Webhook `payment_link.status_updated` (`paid`) ⇒ periodo Pro. Respaldo: `GET /payment-link/{id}` de los cargos pendientes (job `conciliar-links` y la pantalla de confirmación). El barrido nocturno de `GET /transaction/api-key` (`payableType` `PAYMENT_LINK`) se pospuso (2026-11-20) |
| Detalle / soporte en admin | `GET /transaction/{id}`, `GET /transaction/api-key` |

---

## 3. Evaluación de los módulos

**Los módulos propuestos son correctos.** Ajustes y faltantes:

**Ajustes a lo propuesto**
- *Cuenta bancaria*: agregar **tipo de titular (Persona/Empresa)**; `nombre del negocio` se envía como `alias`. Mostrar estatus y mensaje de error; permitir reintento/cambio de CLABE. Validar dígito verificador de la CLABE antes de enviar.
- *Estados de cuenta* y *comisión*: se reemplazan por la **suscripción** (cambio 2026-11-18, [diseño](actualizaciones/suscripciones_2026_11_18.md)). Se conserva la idea de guardar el monto en cada cargo: cambiar un precio no altera lo ya cobrado.
- *Registro*: sumar verificación de correo, recuperación de contraseña y aceptación de términos/aviso de privacidad.

**Módulos que faltan (necesarios para el MVP)**
1. **Historial de ventas / inicio** (cliente): ventas del día, lista con filtros, detalle, estado del pago. Sin esto el vendedor no puede verificar cobros.
2. **Onboarding / estatus de activación**: checklist visible (perfil → cuenta bancaria → en revisión → activo).
3. **Notificaciones** (correo y avisos en el sitio; WhatsApp después): cuenta activada/rechazada, pago de la suscripción por vencer, gracia, baja al gratuito, 80 % del límite de cobros.
4. **Suscripciones y cobranza** (job + admin): recordatorios, gracia y baja automática al gratuito; en el admin, registrar un pago manual, regalar días y suspender/reactivar.
5. **Admin – transacciones y monitoreo**: ventas globales, bitácora de webhooks, reintento de conciliación, tablero (GMV, ingresos por suscripción, vendedores por plan y por estatus).
6. **Admin – usuarios y auditoría**: roles admin, registro de quién cambió precios, planes o estatus.

**Módulos para después (fuera del MVP)**
Categorías e inventario · CFDI de la suscripción · PWA instalable con modo offline para catálogo. *(2026-12-01: los vendedores adicionales entran como [Fase 8](#fase-8--vendedores-adicionales-y-sesión-única-3-semanas).)* *(2026-11-18: la exportación a Excel entra en Pro (5.9). Se descartan los links de pago con tarjeta para las ventas del vendedor: el link de Pey no acepta `bankAccountId` y el dinero caería en la plataforma.)*

---

## 4. Arquitectura

```
Local133.sln
src/
  Local133.Domain          entidades, enums (propios y Pey), reglas (CLABE, vigencia y precios de la suscripción)
  Local133.Application     casos de uso, DTOs, validadores (FluentValidation), interfaces
  Local133.Infrastructure  EF Core (SQL Server), PeyClient, webhooks, storage, email, jobs
  Local133.Web             MVC: áreas Merchant/Admin (vistas Razor + Bootstrap), Identity scaffoldeado
                           (Areas/Identity), endpoints /api (webhook, consulta de venta), hub SignalR
tests/
  Local133.UnitTests · Local133.IntegrationTests (WebApplicationFactory<Program> sobre Local133.Web + base de pruebas `Local133_Tests` en el SQL Server local, recreada con migraciones y limpiada entre pruebas con Respawn)
```

- **Auth**: ASP.NET Core Identity con la **UI scaffoldeada** (Razor Pages en `Areas/Identity`, personalizada en español y adaptada al layout), cookie segura, roles `Merchant` / `Admin`, login externo Google (Facebook se retiró el 2026-12-01). *(Fase 8, 2026-12-01: rol `Seller` para los vendedores adicionales, dentro del tenant del dueño, y una sola sesión por usuario: la nueva cierra la anterior.)*
- **Frontend**: MVC con vistas Razor; `_Layout` Bootstrap 5 móvil primero (barra inferior en el área del vendedor, sidebar/Offcanvas en admin). Bootstrap, cliente JS de SignalR y demás librerías cliente vía **LibMan** en `wwwroot/lib` (sin npm ni build de JS). Validación con jQuery Validation Unobtrusive en cliente + FluentValidation en servidor; antiforgery en todos los formularios. JS ligero solo donde hace falta (campo de monto, carrito, QR CoDi con QRCode.js y su cuenta regresiva).
- **Identidad visual**: Bootstrap 5.3.8 compilado desde SCSS con variables propias (rosa mexicano `#E4007C`, azul lona, cempasúchil, verde nopal, tinta ciruela; Bungee en títulos, Atkinson Hyperlegible en texto; botones y campos más altos; sombras duras) con `AspNetCore.SassCompiler` (dart-sass empacado, sin Node). Fuente en `src/Local133.Web/Styles` (`_custom.scss` variables, `site.scss` import + estilos propios); el SCSS de Bootstrap llega por LibMan (`twbs/bootstrap@v5.3.8` en `Styles/vendor`, versionado, no se edita). `wwwroot/css/site.css` es generado (build/publish, y watcher en Debug) y está en `.gitignore`. Personalizar solo con variables Sass antes del import; texto tenue con `text-body-secondary` (`secondary` es el azul). *(Cambio 2026-11-12: antes `bootstrap.min.css` precompilado + `site.css` a mano. Verificado en Edge a 375/768/1280: inicio, registro, `/app`, cobrar, QR, venta pagada, cuenta bancaria, admin con offcanvas, modal de cancelar; consola sin errores, sin 404 ni scroll horizontal; el watcher recompila al guardar `_custom.scss`.)*
- **Multi-tenant**: toda entidad de negocio lleva `MerchantId`; filtro global de EF Core + política de autorización.
- **PeyClient**: `HttpClient` tipado + Polly (timeout por intento y total, circuit breaker; reintentos: GET en 5xx/408/429/red/timeout, POST **solo en 503/429** porque Pey no tiene idempotencia), mapeo de `error.type` a excepciones de dominio, logging con `requestId`.
- **Webhook** `POST /api/webhooks/pey`: leer body crudo → verificar firma Standard Webhooks → guardar en `WebhookEvents` (único por `webhook-id`) → procesar en la misma petición → 200. Si falla algo transitorio (base de datos) responde 500 y el evento queda sin procesar: el reintento de Pey con el mismo `webhook-id` lo reprocesa. Errores permanentes (venta no encontrada, payload inválido) quedan `Failed` con 200. Procesamiento idempotente por `transactionId`. *(Cambio 2026-11-12: antes «responder 200 → procesar»; en la misma petición el vendedor ve el pago al instante sin depender de la cola de Hangfire.)*
- **Tiempo real**: SignalR, grupo por vendedor; el webhook publica `PaymentReceived` y la vista del QR lo escucha con el cliente JS de SignalR. Respaldo: polling desde la vista a `GET /api/sales/{id}` cada 3 s.
- **Jobs (Hangfire, almacenamiento SQL Server)**: sondeo de cuentas bancarias · expirar ventas · conciliación de pagos · suscripciones (diario a las 9:00 `America/Mexico_City`: recordatorios, fin de prueba, baja al gratuito y resumen mensual; sin crear links, 2026-11-21; contenido del resumen mensual en la 5.10) · conciliación de links de pago (`conciliar-links`, cada 10 min, 5.6). *(Cambio 2026-11-18: antes, corte semanal y suspensión por falta de pago.)*
- **Archivos**: `IFileStorage` (disco local en dev, blob en prod), redimensionado con SkiaSharp. *(Cambio 2026-11-14: antes ImageSharp; ver 3.1.)*
- **Secretos**: API key y secreto de webhook de Pey en user-secrets / variables de entorno. CLABE enmascarada en UI.

### Modelo de datos (tablas principales)

`Merchants` (perfil, estatus, `ReferralCode`, `PublicSlug`) · `BankAccounts` (titular, CLABE única, alias, entity, `PeyBankAccountId`, `CodiStatus`, `ErrorMessage`) · `Products` (nombre, descripción, precio, foto, `IsDeleted`) · `Sales` (folio, método, origen, monto, estatus, `PeyQrId`, `QrString`, `PeyTransactionId`, expiración, token público de recibo) · `SaleItems` (snapshot de nombre/precio/cantidad) · `Payments` (`PeyTransactionId` único, `SaleId`, monto, `PaidAt`, `TrackingKey`) · `StaticQrs` · `Subscriptions` · `SubscriptionPeriods` · `SubscriptionCharges` (un link de pago por cargo) · `SubscriptionPayments` · `Referrals` · `Notifications` · `SystemSettings` (precios, prueba, gracia, límites del gratuito, IVA, expiración del QR) · `WebhookEvents` · `AuditLogs` · tablas de Identity · `MerchantMembers` y `MerchantInvitations` (Fase 8; `Sales` suma `SellerMemberId` y `SellerName`). *(Cambio 2026-11-18: sin comisión ni `Statements`. Campos en el [diseño](actualizaciones/suscripciones_2026_11_18.md#9-modelo-de-datos).)*

---

## 5. Fases de desarrollo

Cada fase termina con algo demostrable. Ventas va inmediatamente después del registro; lo mínimo de cuenta bancaria se construye dentro de la fase de ventas porque es prerrequisito para generar un QR.

La bitácora de cada subfase terminada (qué se hizo, pruebas, revisión en navegador, pendientes) está en [log_plan/](log_plan/). Al terminar una subfase: crear `log_plan/fase-<F>.<N>-<slug>.md`, dejar aquí solo ✅, fecha y link, y pasar sus pendientes a [Verificaciones pendientes](#verificaciones-pendientes).

### Fase 0 — Cimientos (≈3 días)
1. ✅ Solución .NET 9 con los 4 proyectos, EF Core + migración inicial, Serilog, ProblemDetails, Swagger. *(hecho 2026-11-09)* — [bitácora](log_plan/fase-0.1-solucion-base.md)
2. ✅ Base de datos en el **SQL Server local del equipo** (sin Docker): crear la base `Local133`, cadena de conexión en user-secrets (`ConnectionStrings:Default`, p. ej. `Server=localhost\SQLEXPRESS;Database=Local133;Trusted_Connection=True;TrustServerCertificate=True`) y aplicar migraciones con `dotnet ef database update`; `README` con arranque local y requisitos (instancia de SQL Server instalada); CI (build + tests). *(hecho 2026-11-09)* — [bitácora](log_plan/fase-0.2-base-de-datos-y-ci.md)

> Nota (2026-11-09): el antiguo punto 0.2 (SPA React) se construyó y quedó **descartado** al cambiar el frontend a MVC Razor; detalle en la [bitácora de la 0.2](log_plan/fase-0.2-base-de-datos-y-ci.md#nota-spa-descartada-2026-11-09).

### Fase 1 — Registro y autenticación (≈1 semana)
1. **Limpieza y paso a MVC**: eliminar `src/Local133.CustomerPortal` (y su `.esproj` de la solución), el target `BuildSpaForPublish` / `SkipSpaBuild` del `.csproj`, el job `spa` de `.github/workflows/ci.yml` y el `MapFallbackToFile("index.html")`. Renombrar `Local133.Api` → `Local133.Web` (carpeta, `.csproj`, namespaces, `.sln`, CI, README). `AddControllersWithViews` + `MapRazorPages`; `_Layout` Bootstrap 5 (LibMan) móvil primero; áreas `Merchant` y `Admin`; rutas `/api/*` desconocidas siguen respondiendo 404 ProblemDetails. ✅ *(hecho 2026-11-09)* — [bitácora](log_plan/fase-1.1-paso-a-mvc.md)
2. **Scaffold de Identity** (`dotnet aspnet-codegenerator identity`) sobre `AppDbContext` + roles, solo con las páginas necesarias (Register, Login, Logout, ConfirmEmail, ForgotPassword, ResetPassword, ExternalLogin, Manage); traducir al español y adaptarlas al layout. Registro con correo/contraseña, verificación de correo, login, logout, recuperación. ✅ *(hecho 2026-11-09)* — [bitácora](log_plan/fase-1.2-identity.md)
3. Login externo Google y Facebook. ✅ *(hecho 2026-11-10; Facebook retirado 2026-12-01)* — [bitácora](log_plan/fase-1.3-login-externo.md)
4. Al registrarse se crea `Merchant` en `PendingBankAccount`; casillas de aceptación de términos y aviso de privacidad en la página Register scaffoldeada. ✅ *(hecho 2026-11-10)* — [bitácora](log_plan/fase-1.4-merchant-y-terminos.md)
5. Inicio del portal cliente (área `Merchant`) con checklist de onboarding; seed del usuario admin. ✅ *(hecho 2026-11-11)* — [bitácora](log_plan/fase-1.5-inicio-y-admin.md)

### Fase 2 — Ventas (núcleo) (≈2.5 semanas)
1. **PeyClient** completo (`bank-account`, `codi/qr`, `codi/pn`, `transaction/*`) con enums y manejo de errores. ✅ *(hecho 2026-11-10)* — [bitácora](log_plan/fase-2.1-peyclient.md)
2. **Cuenta bancaria mínima**: formulario (titular, CLABE con validación, alias, tipo de titular) → `POST /bank-account`; pantalla de estatus. ✅ *(hecho 2026-11-11; «Verificar estatus» agregado el mismo día)* — [bitácora](log_plan/fase-2.2-cuenta-bancaria.md)
3. **Endpoint de webhook** con verificación de firma, `WebhookEvents`, manejo de `bank.account.updated` ⇒ `Active`. Job de sondeo de estatus. ✅ *(hecho 2026-11-12, junto con la 2.5)* — [bitácora](log_plan/fase-2.3-webhook-y-sondeo.md)
4. **Venta por monto directo**: campo de monto → crea `Sale` → `POST /codi/qr` (`generateImage: false`) → vista con el QR (dibujado en el navegador con QRCode.js a partir de `qrString`) y cuenta regresiva en JS. ✅ *(hecho 2026-11-11; campo Concepto obligatorio el 2026-11-12)* — [bitácora](log_plan/fase-2.4-venta-monto-directo.md)
5. **Confirmación en tiempo real**: `codi.qr.payment_received` → crea `Payment` (con comisión calculada; se retira en la [5.1](#fase-5--suscripciones-56-semanas)) → `Sale.Paid` → SignalR → pantalla de "Pago recibido". Expiración y cancelación de venta. ✅ *(hecho 2026-11-12; corrección de forwarded headers el 2026-11-13)* — [bitácora](log_plan/fase-2.5-tiempo-real.md)
6. **Cobro por celular**: `POST /codi/pn` + webhook `codi.pn.payment_received`. ✅ *(hecho 2026-11-13)* — [bitácora](log_plan/fase-2.6-cobro-por-celular.md)
7. **QR fijo del puesto**: generación única, vista imprimible (PDF/imagen con logo); cada pago recibido crea venta `OpenAmount`. Es función de Pro y no hace falta para lanzar las suscripciones: mientras no exista se muestra como «Próximamente». Si el vendedor baja al gratuito, el QR impreso sigue cobrando (Pey no lo anula): esos pagos se registran y cuentan para el límite. *(2026-11-18)*
8. **Historial de ventas** + resumen del día; **recibo compartible** (URL pública por token, botón WhatsApp). ✅ *(hecho 2026-11-14, junto con la 3.3)* — [bitácora](log_plan/fase-2.8-historial-y-recibo.md)
9. Job de conciliación (`GET /transaction/codi/qr/{idc}`) para ventas pendientes. ✅ *(hecho 2026-11-18; también cobros por celular con `GET /transaction/{id}`)* — [bitácora](log_plan/fase-2.9-conciliacion.md)
10. Bloqueo: solo vendedores `Active` pueden generar cobros. ✅ *(hecho con la 2.4: `Merchant.CanCharge`; la 5.5 suma los límites del plan)* — [bitácora](log_plan/fase-2.4-venta-monto-directo.md)

### Fase 3 — Productos y carrito (≈1.5 semanas)
1. CRUD de productos con baja lógica, foto. ✅ *(hecho 2026-11-14; búsqueda asíncrona el mismo día)* — [bitácora](log_plan/fase-3.1-productos.md)
2. Pantalla de venta con catálogo: búsqueda, agregar/quitar, cantidades, total → mismo flujo de QR. `SaleItems` guarda snapshot de precio. ✅ *(hecho 2026-11-14)* — [bitácora](log_plan/fase-3.2-carrito.md)
3. Detalle de venta con productos en historial y recibo. ✅ *(hecho 2026-11-14, dentro de la 2.8)* — [bitácora](log_plan/fase-2.8-historial-y-recibo.md)

### Fase 4 — Mi información (≈4 días)
0. **Nombre en el registro** (obligatorio en las dos altas, en `Merchant.OwnerName`; saludo con el primer nombre en Inicio y en los correos). ✅ *(hecho 2026-11-23)* — [bitácora](log_plan/fase-4.0-nombre-en-registro.md)
1. Datos generales: nombre (el capturado en la 4.0), nombre del negocio, dirección, teléfono, email, logo y foto del local. El logo y la foto se usan en el recibo con marca y en el catálogo público (5.10). ✅ *(hecho 2026-11-23; el teléfono es el celular de la cuenta de Identity, que sale de «Mi cuenta»; logo PNG con transparencia; paso opcional en Inicio)* — [bitácora](log_plan/fase-4.1-mi-informacion.md)
2. Cuenta bancaria completa: historial de estatus, mensaje de error, reintento/cambio de cuenta (invalida y regenera el QR fijo). El cambio respeta la CLABE única (5.2: la revisión ya está en `BankAccountRegistration`).

### Fase 5 — Suscripciones (≈5–6 semanas)
*(Cambio 2026-11-18: reemplaza «Estados de cuenta y cobranza», que no se llegó a construir. Planes, reglas, datos y detalle de cada subfase en [actualizaciones/suscripciones_2026_11_18.md](actualizaciones/suscripciones_2026_11_18.md).)* La 5.1 y la 5.2 no dependen de la 2.7 ni de la Fase 4, así que se pueden adelantar.

1. **Retirar el modelo de comisión**: dominio, base (migración `RemoveCommission`), detalle de venta, textos legales, pruebas y docs; `bankAccountId` obligatorio en QR y push. ✅ *(hecho 2026-11-18)* — [bitácora](log_plan/fase-5.1-retiro-comision.md)
2. **CLABE única**: se revisa antes de llamar a Pey, con índice único filtrado (`CodiStatus <> 'Error'`) y un mensaje para aclaraciones. La migración se detiene si hay CLABEs repetidas, y la de prueba lo está en las bases de desarrollo. ✅ *(hecho 2026-12-03; en desarrollo solo `haterz133@gmail.com` conserva la CLABE de prueba; el sondeo y el webhook no reviven una cuenta en `Error` cuya CLABE ya tiene otro; ver y liberar una CLABE desde el admin sigue en la 6.3)* — [bitácora](log_plan/fase-5.2-clabe-unica.md) · [detalle](actualizaciones/suscripciones_2026_11_18.md#52-clabe-única)
3. **Planes y vigencia**: estados `Onboarding`, `Trial`, `Pro`, `Grace` y `Free`, calculados con la historia de periodos; prueba de 30 días al activarse la cuenta; precios y parámetros en `SystemSettings`. La migración les da la prueba a los vendedores activos. ✅ *(hecho 2026-11-19; periodos al instante, en hora de México)* — [bitácora](log_plan/fase-5.3-planes-y-vigencia.md)
4. **Avisos en el sitio y correos**: campana, lista y banner, idempotentes por `DedupKey`, con correo opcional por tipo. La base (tabla `Notifications` e `INotificationService` con correo) ya existe desde la 5.7; falta la campana, `/app/avisos`, el banner genérico y conectar los avisos de 80/100 y del pago abonado. — [detalle](actualizaciones/suscripciones_2026_11_18.md#54-avisos-en-el-sitio-y-correos)
5. **Límites del gratuito**, validados en el servidor:
   - catálogo de solo lectura, carrito bloqueado, recibo sin WhatsApp e historial de 30 días;
   - 100 cobros concretados al mes, sin cortesía, con contador visible y avisos al 80 % y al 100 %;
   - tope de cobros generados.

   ✅ *(hecho 2026-11-19; los 5 cobros de cortesía se quitaron el 2026-11-20; los avisos de 80 y 100 solo van al log hasta la 5.4, y «Mi plan» es provisional hasta la 5.6)* — [bitácora](log_plan/fase-5.5-limites-del-gratuito.md)
6. **Mi plan y pago con link de Pey**:
   - paquetes de 1, 3 y 6 meses y anual, con precio de fundador y anual congelado;
   - un link por cargo;
   - se abona solo con el webhook `payment_link.status_updated` o con una consulta a Pey, y hay conciliación;
   - reutiliza el backend de la [PoC](log_plan/poc-link-de-pago.md) y borra su pantalla.

   ✅ *(hecho 2026-11-20; sin el barrido nocturno de links, que se pospuso)* — [bitácora](log_plan/fase-5.6-mi-plan-y-pago.md)
7. **Recordatorios, gracia y baja al gratuito**: job diario (sin crear links: el link nace cuando el vendedor elige paquete) con avisos 15 (anual) y 3 días antes, el día del vencimiento y el día 3 de la gracia, fin de prueba y baja al gratuito. ✅ *(hecho 2026-11-21; con la base de los avisos de la 5.4 y el resumen del día 1 solo en el log hasta la 5.10)* — [bitácora](log_plan/fase-5.7-recordatorios-y-gracia.md)
8. **Afiliados**:
   - código y liga por vendedor, capturados en el registro;
   - 30 % de un mes para el referido en su primer pago;
   - 10 días para el que refiere cuando el referido paga, hasta 12 en 12 meses.

   ✅ *(hecho 2026-11-23; sin la CLABE única de la 5.2; premio pendiente si quien invita sigue en el onboarding)* — [bitácora](log_plan/fase-5.8-afiliados.md)
9. **Pro de lanzamiento**: historial completo con búsqueda y exportación a Excel, y corte de caja diario. ✅ *(hecho 2026-11-23; Excel con DocumentFormat.OpenXml)* — [bitácora](log_plan/fase-5.9-pro-de-lanzamiento.md)
10. **Valor visible**:
    - recibo con marca: logo en Pro, y en el gratuito «Cobrado con Local133» con el código del vendedor;
    - catálogo público con liga;
    - «lo que te pierdes» y resumen mensual.

    ✅ *(hecho 2026-11-24; la marca del recibo sigue el plan al abrir la liga, «Cobrado con Local133» lleva a la portada con el código y el resumen va solo a quien cobró en el mes)* — [bitácora](log_plan/fase-5.10-valor-visible.md)
11. **Precios y textos legales**: planes en la portada, con «Próximamente» y lugares de fundador; términos con uso justo, referidos, fundador y cancelación; aviso de privacidad; revisión legal. ✅ *(textos legales hechos el 2026-11-24, versión `2026-11-24`, con marcadores para el responsable y el contacto y pendientes de revisión legal; la sección «Planes» de la portada quedó pendiente y se hizo el 2026-11-25 con la portada nueva, con los precios escritos en la vista)* — [bitácora](log_plan/fase-5.11-textos-legales.md) · [portada nueva](log_plan/portada-nueva.md) · el 2026-11-25 los textos legales se movieron a la portada (el portal redirige con 301), ver [portada nueva](log_plan/portada-nueva.md#textos-legales-en-la-portada-2026-11-25)

*(Cambio 2026-11-26: planes Básico y Pro, y checkout. Reglas, datos y detalle en [actualizaciones/planes_basico_pro_2026_11_26.md](actualizaciones/planes_basico_pro_2026_11_26.md). Las subfases 5.12 a 5.18 se trabajan en una rama y **se publican juntas**.)*

12. **Planes y vigencia v2**:
    - `SubscriptionPlan` en periodos y cargos, y estados `Basic` y `Expired` en lugar de `Free`;
    - funciones por estado, precios por plan, fundador y anual congelado por plan;
    - conversión de Básico a Pro al subir de plan;
    - migración con la transición de los vendedores existentes.

    ✅ *(hecho 2026-11-27, sin publicar: sale con la 5.13 a la 5.18; las columnas y banderas del gratuito se quedan hasta la 5.14)* — [bitácora](log_plan/fase-5.12-planes-y-vigencia-v2.md) · [detalle](actualizaciones/planes_basico_pro_2026_11_26.md#512-planes-y-vigencia-v2)
13. **Prueba al primer cobro**: 15 días de Pro desde el primer pago, disparada por `PaymentRecorder`, con respaldo en el job diario. Antes de la prueba no se publica el catálogo en línea.

    ✅ *(hecho 2026-11-27, sin publicar: sale con la 5.12 y la 5.14 a la 5.18)* — [bitácora](log_plan/fase-5.13-prueba-al-primer-cobro.md) · [detalle](actualizaciones/planes_basico_pro_2026_11_26.md#513-prueba-al-primer-cobro)
14. **Acceso por plan y vencido**:
    - el vencido no genera cobros (se valida en el servidor) y ve el banner y la tarjeta para elegir plan;
    - Básico no tiene carrito, catálogo editable, Excel ni catálogo en línea;
    - se retira todo lo del gratuito (límite mensual, historial de 30 días y recibo limitado).

    ✅ *(hecho 2026-11-27, sin publicar: sale con la 5.12, la 5.13 y la 5.15 a la 5.18)* — [bitácora](log_plan/fase-5.14-acceso-por-plan-y-vencido.md) · [detalle](actualizaciones/planes_basico_pro_2026_11_26.md#514-acceso-por-plan-y-vencido)
15. **Checkout por pasos**:
    - plan, duración y resumen del pedido (total, IVA y casilla de términos), sin llamar a Pey hasta «Pagar»;
    - confirmación con número de pedido, comprobante imprimible y «Tus pedidos» en «Mi plan»;
    - abono por plan, con conversión y encadenado.

    ✅ *(hecho 2026-11-27, sin publicar: sale con la 5.12 a la 5.14 y la 5.16 a la 5.18; ajuste del 2026-11-27: checkout simplificado, solo 1 mes y Anual, plan y duración en una página y botones «Renovar mi plan …» / «Adquirir más días de …»)* — [bitácora](log_plan/fase-5.15-checkout-por-pasos.md) · [detalle](actualizaciones/planes_basico_pro_2026_11_26.md#515-checkout-por-pasos)
16. **Recordatorios, referidos y avisos**:
    - etapas de vencido y seguimiento del día 7;
    - premio con el plan de quien invita y descuento por plan;
    - resumen mensual por plan y anuncio del cambio.

    ✅ *(hecho 2026-11-27, sin publicar: sale con la 5.12 a la 5.15, la 5.17 y la 5.18)* — [bitácora](log_plan/fase-5.16-recordatorios-referidos-y-avisos.md) · [detalle](actualizaciones/planes_basico_pro_2026_11_26.md#516-recordatorios-referidos-y-avisos)
17. **Admin**: parámetros de Básico, filtro y pestaña Plan con el plan, regalar días por plan y tablero por plan.

    ✅ *(hecho 2026-11-27, sin publicar: sale con la 5.12 a la 5.16 y la 5.18; Básico < Pro también en los precios de fundador)* — [bitácora](log_plan/fase-5.17-admin.md) · [detalle](actualizaciones/planes_basico_pro_2026_11_26.md#517-admin)
18. **Portada y textos legales**: precios de Prueba, Básico y Pro; textos con 15 días y sin gratuito; Términos y versión nueva.

    ✅ *(hecho 2026-11-27, sin publicar: sale con la 5.12 a la 5.17; Términos y Aviso de privacidad en la versión `2026-11-27`; la portada se publica antes o junto con Web)* — [bitácora](log_plan/fase-5.18-portada-y-textos-legales.md) · [detalle](actualizaciones/planes_basico_pro_2026_11_26.md#518-portada-y-textos-legales)

### Fase 6 — Portal administrador (≈1.5 semanas)
1. Listado de clientes con búsqueda y filtros (estatus, plan, fecha, vencimiento); detalle con pestañas General / Cuenta / Ventas / Plan. ✅ *(hecho 2026-11-23; solo lectura, la pestaña Plan con el resumen)* — [bitácora](log_plan/fase-6.1-clientes.md)
2. **Plan por cliente**: periodos, cargos y pagos de la suscripción, y referidos. Acciones: regalar días, registrar un pago manual y anular un premio. **Parámetros globales**: precios y fundador, días de prueba y de gracia, límites del gratuito, uso justo, premios de referidos, IVA y expiración del QR. Todo con auditoría. ✅ *(hecho 2026-11-24; el pago manual solo abona cargos que ya existen y cuenta igual que uno de Pey; anular un premio quita los días que no se han usado y recorre lo que sigue; revisado en navegador)* — [bitácora](log_plan/fase-6.2-plan-y-parametros.md)
3. Cobranza: cargos `partial` o con monto menor, links pagados sin abonar, CLABE en disputa (ver quién la tiene y liberarla), suspender/reactivar.
4. Tablero (GMV, ingresos por suscripción, vendedores por plan, conversión de prueba a pago, lugares de fundador), transacciones globales, bitácora de webhooks con reproceso. ✅ *(hecho 2026-11-25, antes que la 6.3; transacciones = ventas + pagos de la suscripción; payload enmascarado; el reproceso no llama a Pey; también la alerta de uso justo de la 5.5; el tablero va en caché 5 min en `/admin/tablero` y la entrada del admin es Clientes)* — [bitácora](log_plan/fase-6.4-tablero-y-webhooks.md)

*(Cambio 2026-11-18: antes, comisión por cliente, estados de cuenta y condonación.)*

### Fase 7 — Endurecimiento y salida (≈1 semana)
Rate limiting en generación de cobros y de links de pago · pruebas de carga del webhook · respaldos · monitoreo y alertas (fallos de webhook, errores Pey) · despliegue a producción (HTTPS público para el webhook, registrar URL y secreto en portal.mipey.mx; declarar la IP o red del proxy en `ForwardedHeaders:KnownProxies`/`KnownNetworks`, o el sitio redirigirá con 307 lo que el proxy le entregue por HTTP) · prueba piloto con 3–5 vendedores.

1. **Lista de espera y registro por invitación**: la portada y el portal llevan a `/lista-de-espera`; solo crea cuenta quien recibe una invitación del admin (`/admin/lista-de-espera`, liga de un solo uso de 7 días ligada al correo), también con Google. `Registration:Mode` (portal, manda) y `Landing:SignUpMode` (portada, solo los botones). ✅ *(hecho 2026-11-29; aviso de privacidad `2026-11-29`; el job que borra las entradas de más de 12 meses queda pendiente)* — [bitácora](log_plan/fase-7.1-lista-de-espera.md) · [diseño](actualizaciones/lista_de_espera_2026_11_28.md)

### Fase 8 — Vendedores adicionales y sesión única (≈3 semanas)
El dueño invita hasta 3 vendedores adicionales (Pro y prueba; Básico 0; `SystemSettings.MaxAdditionalSellers`). Cada uno entra con su cuenta y su dispositivo (correo/contraseña o Google), cobra por monto, celular y carrito, y solo ve sus ventas. El dinero sigue cayendo en la CLABE del negocio: Pey y el webhook no cambian. Además, ningún usuario puede tener sesión en dos dispositivos a la vez. Diseño: [vendedores_adicionales_2026_12_01.md](actualizaciones/vendedores_adicionales_2026_12_01.md) (las decisiones P1–P11 se confirman antes de la subfase que las usa).

1. **Sesión única** (todos los usuarios): `ApplicationUser.CurrentSessionId`, claim `local133:sid` desde un `AppSignInManager`, validación en cada petición, aviso «Tu sesión se abrió en otro dispositivo» y `SessionEnded` por SignalR. ✅ *(hecho 2026-12-01; `SessionEnded` solo en la pantalla del QR, las demás caen al login con el aviso en su siguiente petición; al publicar, todos vuelven a entrar una vez)* — [bitácora](log_plan/fase-8.1-sesion-unica.md)
2. **Modelo y acceso**: `MerchantMember`, `Sale.SellerMemberId`/`SellerName`, rol `Seller`, claims y tenant, políticas `MerchantArea`/`MerchantOwner`, `CurrentMerchant` por claim, `PostLoginRedirect`. ✅ *(hecho 2026-12-01; P6, P8 y P11 confirmadas; la venta ya guarda quién la cobró y el vendedor adicional no cobra sin `AllowsAdditionalSellers`; fotos del catálogo en `ProductPhotosController`; hasta la 8.5 ve todas las ventas del negocio, así que publicar la 8.5 antes o junto con la 8.4)* — [bitácora](log_plan/fase-8.2-modelo-y-acceso.md)
3. **Invitación y alta**: `MerchantInvitation` (7 días, un uso, ligada al correo), liga `/equipo/invitacion/{token}`, correo, `AccountRegistration.CreateSellerAsync`, `Register` y `ExternalLogin` (brinca el candado de `InviteOnly`). ✅ *(hecho 2026-12-01; P1, P2 y P4 confirmadas; se reusa la cookie `l133_inv`; tope duro de activos en el alta con `SystemSettings.MaxAdditionalSellers`, adelantado sin pantalla; con Google el correo del proveedor debe coincidir; emisión solo por servicio hasta la 8.4; aviso de privacidad `2026-12-01`)* — [bitácora](log_plan/fase-8.3-invitacion-y-alta.md)
4. **Pantalla del dueño** «Vendedores adicionales» (`/app/vendedores`): invitar, reenviar, revocar, desactivar y reactivar; límite por plan; parámetro en el admin. ✅ *(hecho 2026-12-01; P3, P5 y P7 confirmadas; también «Cambiar nombre»; la liga se ve una sola vez, después de invitar o reenviar; el desactivado ya no inicia sesión; sin el plan se ve la lista y solo se desactiva, revoca o renombra; `MaxAdditionalSellers` de 0 a 20 en Parámetros; publicar con la 8.5)* — [bitácora](log_plan/fase-8.4-pantalla-del-dueno.md)
5. **Ventas por vendedor**: atribución, historial, corte, detalle y `/api/sales/{id}` filtrados para el vendedor adicional; filtro y columna «Vendedor» para el dueño; Excel; grupos `merchant-{id}` y `member-{id}` del hub. ✅ *(hecho 2026-12-01; filtro explícito en Web, no global de EF; también la pantalla del QR y `/whatsapp` dan 404 en una venta ajena; chips «Vendedor» y etiqueta solo si el negocio tiene vendedores adicionales; corte del dueño con «Por vendedor» y filtro por persona; el vendedor adicional ya no ve el botón de Excel)* — [bitácora](log_plan/fase-8.5-ventas-por-vendedor.md)
6. **Experiencia y cierre**: barra y Más del vendedor adicional, aviso cuando el plan no lo incluye, detalle en el admin, auditoría, tabla de planes y portada sin «Próximamente», `docs/claude/`. ✅ *(hecho 2026-12-01; P9 y P10 confirmadas; barra Cobrar · Ventas · Más y su propio Inicio; P6 fijo en Cobrar y por el banner; ningún aviso liga a pantallas del dueño; auditoría `SellerJoined`; Términos `2026-12-01` con los vendedores adicionales en Pro; publicar con la 8.4 y la 8.5, portada y portal juntos)* — [bitácora](log_plan/fase-8.6-experiencia-y-cierre.md)

### Fase 9 — Notificaciones push (≈5–6 semanas)
Web Push (VAPID) sobre el service worker de la PWA, para el vendedor (dueño y vendedores adicionales) y el admin, ordenado por impacto: primero «pago recibido» y las alertas críticas de operación, al final los resúmenes y novedades. El push se suma al aviso en el sitio y al correo que ya existen, y nunca hace fallar el webhook ni un job. Las críticas del admin salen por push y correo; el dueño recibe los cobros de sus vendedores adicionales (apagable). En iPhone solo con la PWA instalada. Diseño y catálogo (M1–M15, A1–A12): [notificaciones_push_2026_12_02.md](actualizaciones/notificaciones_push_2026_12_02.md) (las propuestas P1–P8 se confirman antes de la subfase que las usa).

1. **Infraestructura**: llaves VAPID, `PushSubscription` ligada al usuario y a su sesión, `IPushSender` con cola en memoria, endpoints `/api/push`, `sw.js` (`push`, `notificationclick`) y `push.js`, `/app/notificaciones` con «Enviar aviso de prueba», tarjeta en Más, `FakePushSender` y Aviso de privacidad nuevo. ✅ *(hecho 2026-12-03; P1 y P8 confirmadas; `Lib.Net.Http.WebPush` 3.3.1; aviso de prueba entregado por el servicio real de Microsoft a Edge; «este dispositivo» en lugar de una lista por la sesión única; Aviso de privacidad `2026-12-03`)* — [bitácora](log_plan/fase-9.1-infraestructura.md)
2. **Pago recibido** (M1): a quien cobró y al dueño; preferencias de cobros, «Ocultar montos» y el permiso después del primer cobro. ✅ *(hecho 2026-12-03; P2 y P3 confirmadas; solo al pasar a pagada, por webhook o conciliación; destinatarios y preferencias se resuelven en el notificador; «Cobros» y «Cobros de tus vendedores adicionales» son independientes; la tarjeta de la venta pagada se recuerda por dispositivo)* — [bitácora](log_plan/fase-9.2-pago-recibido.md)
3. **Alertas críticas del admin** (A1–A5, push + correo): Pey rechaza la API key, webhooks fallando o sin llegar, Pey sin responder, pago sin venta, job de Hangfire fallido; `AdminAlert`, `/admin/alertas` y `/admin/notificaciones`. ✅ *(hecho 2026-12-03; P6 confirmada; umbrales en `appsettings` (`AdminAlerts`); señales en memoria de `PeyClient` y del webhook revisadas por un monitor, job `vigilar-webhooks` y filtro global de Hangfire; A4 desde el webhook y la conciliación con liga al webhook o a la venta; aviso de prueba del admin entregado por el servicio real de Microsoft a Edge)* — [bitácora](log_plan/fase-9.3-alertas-criticas-del-admin.md)
4. **Cuenta y plan del vendedor** (M3–M6, M8, M13, M14, A9): cuenta bancaria activa o con error, avisos del plan y pago de la suscripción, con push desde `NotificationService`. ✅ *(hecho 2026-12-03; sin propuestas P; push al dueño desde `NotificationService` según el tipo (`NotificationPushPolicy`); llaves de la cuenta por el id de Pey (reenviar la CLABE vuelve a avisar); M3 también en el alta; A9 solo push; «Resúmenes y premios» solo para el dueño)* — [bitácora](log_plan/fase-9.4-cuenta-y-plan-del-vendedor.md)
5. **Cobro, seguridad y equipo** (M7, M9, M10, M11, A10): cobro por celular vencido, uso justo, sesión abierta en otro dispositivo, vendedor adicional que aceptó o invitación por vencer.
6. **Operación del admin** (A7, A8, A11, A12): pagos de suscripción, lista de espera y registros, resumen diario y vencidos del día. ✅ *(hecho 2026-12-04, antes que la 9.5; avisos **informativos**: nacen cerrados, chip «Informativas» en `/admin/alertas` y no cuentan en el tablero; A7 no sale con el abono manual; A12 = vencidos en las últimas 24 h; job `resumen-admin` a las 21:00; interruptor «Avisos de operación» en `/admin/notificaciones`, también para A9)* — [bitácora](log_plan/fase-9.6-operacion-del-admin.md)
7. **Resúmenes y novedades del vendedor** (M12, M15): corte del día opcional y novedades con consentimiento; `docs/claude/notificaciones.md`.

**Total estimado:** ≈22–24 semanas para una persona. *(2026-12-02: +≈5–6 semanas por la Fase 9.)* *(2026-12-01: +≈3 semanas por la Fase 8.)* *(2026-11-18: la Fase 5 pasó de ≈1.5 a ≈5–6 semanas con las suscripciones.)*

---

## Verificaciones pendientes

Pendientes abiertos de las subfases terminadas (el detalle sigue en cada bitácora). Al cerrar uno: quitarlo de aquí y anotar el resultado en su bitácora.

**Pruebas reales contra Pey** (producción, $0.01 y CLABE de prueba `012180015826225713`; requieren confirmación):
- [2.2](log_plan/fase-2.2-cuenta-bancaria.md): alta real de la cuenta bancaria y una consulta real de «Verificar estatus».
- [2.3](log_plan/fase-2.3-webhook-y-sondeo.md): registrar la URL pública y el secreto en portal.mipey.mx; recibir un `bank.account.updated` real.
- [2.4](log_plan/fase-2.4-venta-monto-directo.md): cobro real por QR escaneado con app bancaria; ver cómo muestra la app un concepto largo y si los acentos llegan al `qrString` (BOM de QRCode.js).
- [2.5](log_plan/fase-2.5-tiempo-real.md): pago real con el webhook por el túnel HTTPS. La venta 24 ya se concilió en la [2.9](log_plan/fase-2.9-conciliacion.md#conciliación-real-contra-pey-2026-11-18-confirmada-por-el-usuario).
- [2.6](log_plan/fase-2.6-cobro-por-celular.md): cobro real por push a un celular con CoDi activo y su webhook.
- [3.2](log_plan/fase-3.2-carrito.md): cobro real con carrito (QR y celular) y su webhook.
- [5.8](log_plan/fase-5.8-afiliados.md): un referido paga un link real ⇒ 10 días al que lo invitó (con $0.01 el descuento redondea a $0.00).
- [5.13](log_plan/fase-5.13-prueba-al-primer-cobro.md): el primer cobro real de $0.01 empieza la prueba de 15 días de Pro (punto 1 de la verificación de extremo a extremo de los planes Básico y Pro).
- [5.17](log_plan/fase-5.17-admin.md): para la verificación de extremo a extremo con $0.01, la regla «Básico < Pro» no deja poner los dos en $0.01 desde Parámetros: usar Básico $0.01 y Pro $0.02 (también los de fundador).
- [5.15](log_plan/fase-5.15-checkout-por-pasos.md): pagar Básico durante la prueba y subir a Pro con links reales ⇒ webhook ⇒ conversión de los días; «Regresar» de Pey vuelve al resumen del pedido (puntos 2 y 3 de la verificación de extremo a extremo).
- [5.6](log_plan/fase-5.6-mi-plan-y-pago.md): ~~pagar un link real con $0.01~~ hecho el 2026-11-20 (se abonó por la consulta de la página de regreso; cubre el pendiente de la [PoC](log_plan/poc-link-de-pago.md)). Falta ver llegar el webhook `payment_link.status_updated` real con túnel + `App:PublicBaseUrl`.

**Confirmar con soporte de Pey** (ver también §6):
- [Ajustes 2026-11-27](log_plan/ajustes-2026-11-27-recibo-tienda-portada.md): si la página del link de pago muestra al pagador `metadata.concept` («Local133 plan Pro 12 meses»); Pey no acepta concepto en `POST /payment-link/create`.
- [2.4](log_plan/fase-2.4-venta-monto-directo.md): límite del `concept` y que `qrString` sea solo ASCII.
- [Ajustes 2026-11-26, bloque 2](log_plan/ajustes-2026-11-26-concepto-y-mi-informacion.md): si el pagador ve el nombre del titular de la cuenta en su app, ahora que el concepto ya no lleva el nombre del negocio.
- [2.5](log_plan/fase-2.5-tiempo-real.md): tolerancia del timestamp del webhook, política de reintentos y si un QR con monto acepta varios pagos.
- [2.6](log_plan/fase-2.6-cobro-por-celular.md): qué responde si el celular no tiene CoDi (¿400 o 200 sin que llegue nada?) y si hay aviso de rechazo del pagador.
- [2.9](log_plan/fase-2.9-conciliacion.md): límites de peticiones (la conciliación hace unas 4 consultas por venta no pagada).
- [PoC link de pago](log_plan/poc-link-de-pago.md): cómo dirigir el dinero del link a la CLABE del vendedor (no acepta `bankAccountId`); si el pagador ve algún concepto; el monto mínimo con tarjeta; el payload de `payment_link.status_updated`. *(2026-11-18: para la suscripción el dinero debe caer en la cuenta de la plataforma, así que dirigirlo al vendedor ya no hace falta. El payload del webhook está documentado en docs.pey.mx; ver el [hallazgo 13](#2-hallazgos-de-la-api-de-pey-afectan-el-diseño).)*

- [9.1](log_plan/fase-9.1-infraestructura.md): entrega real de notificaciones push en Android con Chrome (FCM) y en un iPhone con la PWA instalada (iOS 16.4+): pantalla bloqueada, badge y clic. En escritorio ya llegó a Edge (WNS). Revisión legal del Aviso de privacidad `2026-12-03`. En producción, llaves VAPID propias (`azure.md`).
- [9.3](log_plan/fase-9.3-alertas-criticas-del-admin.md): alerta A1 real (Pey respondiendo 401) y entrega del push de una alerta al celular de un admin (Android o iPhone con la PWA); A5 con un job que falle de verdad en Hangfire (el enlace con `FailedState` solo se probó en partes).
- [9.4](log_plan/fase-9.4-cuenta-y-plan-del-vendedor.md): entrega real de un aviso de cuenta o plan (p. ej. días regalados desde el admin) a un dispositivo suscrito, en Android con Chrome y en un iPhone con la PWA; M4 y A9 con una CLABE que Pey rechace de verdad.
- [9.6](log_plan/fase-9.6-operacion-del-admin.md): entrega real del push de un aviso de operación (p. ej. el resumen de las 21:00) al celular de un admin, y el job `resumen-admin` corriendo en Hangfire real.
- [9.2](log_plan/fase-9.2-pago-recibido.md): entrega real de «pago recibido» con un cobro de $0.01 (con confirmación) y el celular bloqueado, en Android con Chrome y en un iPhone con la PWA instalada: texto con y sin «Ocultar montos» y el clic al detalle de la venta (también del vendedor adicional).

**Revisión en navegador sin hacer** (no hay evidencia de una revisión posterior que la cubra):
- [1.4](log_plan/fase-1.4-merchant-y-terminos.md): la validación en cliente bloquea el registro con la casilla de términos sin marcar.
- [1.5](log_plan/fase-1.5-inicio-y-admin.md): Inicio del vendedor (`/app`) a 375 px.
- [2.2](log_plan/fase-2.2-cuenta-bancaria.md): formulario de cuenta bancaria (validación de CLABE en cliente) y «Verificar estatus», a 375, 768 y 1280 px con el MCP de Playwright.
- [8.1](log_plan/fase-8.1-sesion-unica.md): pantalla del QR abierta cuando el mismo usuario entra en otro dispositivo ⇒ `SessionEnded` lleva al login con el aviso (requiere una venta, es decir, Pey).

**Otros**:
- [7.1](log_plan/fase-7.1-lista-de-espera.md): revisión en navegador de `/admin/lista-de-espera` (pestañas, modales, invitar a alguien nuevo) y del alta con la liga del correo (Register con el correo fijo y sesión iniciada) en 375, 768 y 1280 px: no se pudo entrar con el admin sembrado. El aviso de Login «necesitas una invitación» requiere Google real (ver 1.3). Job de Hangfire que borre a los 12 meses las entradas no invitadas o descartadas (lo promete el aviso de privacidad).
- [Ajustes 2026-11-26, bloque 6 (categorías)](log_plan/ajustes-2026-11-26-categorias.md): ver en el navegador el catálogo agrupado en la página de la portada (`/tienda/{slug}`), con el portal y la portada levantados con la misma `PublicApi:Key`.
- [Ajustes 2026-11-26, bloque 4 (PWA)](log_plan/ajustes-2026-11-26-pwa.md): en un dispositivo real, instalar en Android (Chrome) y en iOS (Safari) y probar el diálogo de «Instalar app», el login dentro de la app (en iOS no comparte cookies con Safari), Google en modo standalone, un cobro y el regreso del link de pago de la suscripción.
- [1.3](log_plan/fase-1.3-login-externo.md): prueba real con credenciales de Google (crear el cliente OAuth y registrar el callback `https://localhost:7180/signin-google`). Con la [4.0](log_plan/fase-4.0-nombre-en-registro.md): ver en el navegador qué nombre propone Google en el alta.
- [8.4](log_plan/fase-8.4-pantalla-del-dueno.md): ver el correo de invitación de vendedor adicional en un buzón real (requiere confirmación para el envío real). Alta del vendedor adicional con Google real (ver 1.3).
- [2.3](log_plan/fase-2.3-webhook-y-sondeo.md): correo de cuenta **rechazada** (Notificaciones). El de cuenta activada ya está hecho ([bitácora](log_plan/mantenimiento-correo-cuenta-activa.md)).
- [Correo de cuenta activa](log_plan/mantenimiento-correo-cuenta-activa.md) (con el logo nuevo de los [ajustes 2026-11-26](log_plan/ajustes-2026-11-26-marca-y-navegacion.md), `LogoVersion` 2): verlo en buzones reales (Gmail en Android y en web, Outlook, modo oscuro), con túnel + `App:PublicBaseUrl` o desde producción, porque el logo no carga desde `localhost`. Requiere confirmación para el envío real.
- [3.1](log_plan/fase-3.1-productos.md): «Tomar foto» en un celular real (Android e iPhone), también la foto del local de la [4.1](log_plan/fase-4.1-mi-informacion.md); confirmar que CI (Ubuntu) carga los binarios nativos de SkiaSharp; en producción, `LocalDiskFileStorage` ⇒ blob (Fase 7).
- [2.8](log_plan/fase-2.8-historial-y-recibo.md): confirmar en Windows que los botones de WhatsApp abren la app de escritorio (`whatsapp://`); abrir el recibo y los botones de WhatsApp («al cliente» y «a otro contacto») y «Compartir» en un celular real (Android e iPhone); cómo previsualiza WhatsApp la liga. En producción fijar `App:PublicBaseUrl` (ver `azure.md`).
- [Correo con Resend](log_plan/mantenimiento-resend.md): restringir la llave a `notificaciones.local133.com.mx` en el panel de Resend (la API no cambia permisos), crear la de producción para Key Vault (ver `azure.md`) y repetir el correo real en un buzón propio con remitente `hola@` y liga que no sea `localhost` (túnel o producción); el primero llegó a spam. Decidir el buzón de las respuestas a `hola@` (`notificaciones` no tiene MX; la raíz sí desde el 2026-12-02, con ImprovMX para `contacto@`).
- [2.9](log_plan/fase-2.9-conciliacion.md): barrido nocturno con `GET /transaction/bank-account/{id}` (pagos sin venta pendiente: adicionales, push sin transacción confirmada, ventas de más de 24 h). Pospuesto. El reproceso de webhooks del admin ya existe ([6.4](log_plan/fase-6.4-tablero-y-webhooks.md)), pero solo cubre lo que sí llegó.
- [5.5](log_plan/fase-5.5-limites-del-gratuito.md): avisos en el sitio y correos de 80 y 100 cobros (los conecta la 5.4 reemplazando `LoggingChargeLimitNotifier`). La alerta del uso justo de Pro ya está en el tablero ([6.4](log_plan/fase-6.4-tablero-y-webhooks.md)).
- [5.6](log_plan/fase-5.6-mi-plan-y-pago.md): barrido nocturno de links con `GET /transaction/api-key` (pospuesto; cubriría links de más de 60 días pagados con el webhook perdido); lista de cobranza con los cargos `Partial` y los pagos extra (6.3; el abono a mano de un cargo ya está en la 6.2); aviso en el sitio del pago abonado (5.4); confirmar con Pey el `fee` con tarjeta, `applicationFee`, `partial`, si un link puede ofrecer solo CoDi y si `externalMetadata` siempre viaja en el webhook.
- [5.8](log_plan/fase-5.8-afiliados.md): revisar en el navegador el aviso pendiente y el premio al activarse. (La CLABE única ya está desde la [5.2](log_plan/fase-5.2-clabe-unica.md).)
- [5.7](log_plan/fase-5.7-recordatorios-y-gracia.md): ver correr `suscripciones-diario` en Hangfire a las 9:00 y un recordatorio real en un buzón (requiere confirmación). La campana y `/app/avisos` que muestran sus avisos llegan con la 5.4 (el contenido del resumen mensual ya llegó con la 5.10).
- [5.9](log_plan/fase-5.9-pro-de-lanzamiento.md): abrir el `.xlsx` exportado en Excel de escritorio, en el celular (Excel o Google Sheets) y en Numbers; imprimir el corte de caja en papel o PDF (Android, iPhone, Windows) y mandarlo por WhatsApp real.
- [5.10](log_plan/fase-5.10-valor-visible.md): resumen mensual enviado a Outlook el 2026-11-24 (falta revisar cómo se ve, Gmail, modo oscuro y el envío del job el día 1); catálogo y recibo con marca en un celular real y la vista previa de WhatsApp de la liga del catálogo; el aviso del resumen en la campana (5.4).
- [5.11](log_plan/fase-5.11-textos-legales.md):
  - ~~sección «Planes» de la portada~~: hecha con la [portada nueva](log_plan/portada-nueva.md); sus pendientes van abajo;
  - revisión legal de Términos y Aviso de privacidad (el correo de contacto, el responsable y su domicilio ya están desde el 2026-12-02: [ajustes](log_plan/ajustes-2026-12-02-contacto-y-www.md); los Términos ya no muestran el cuadro de borrador, el Aviso sí);
  - eliminación de cuentas tras 2 años sin actividad: el aviso lo promete y no hay job;
  - cambiar desde el admin un parámetro que aparece en los Términos exige publicar una versión nueva: la pantalla de la 6.2 lo advierte, pero no lo impide;
  - decidir si se pide reaceptar a quien tenga la versión `2026-11-18`.
- [5.15, ajuste del checkout simplificado](log_plan/fase-5.15-checkout-por-pasos.md#ajuste-2026-11-27-checkout-simplificado): `dotnet build` en Debug y `has-pending-model-changes` con Visual Studio detenido (las pruebas corrieron en Release). La portada y los Términos ya no mencionan los paquetes de 3 y 6 meses ([5.18](log_plan/fase-5.18-portada-y-textos-legales.md)); los recordatorios con «Pro» se corrigieron en la 5.16.
- [5.16](log_plan/fase-5.16-recordatorios-referidos-y-avisos.md): el anuncio del cambio de planes sale a las 9:00 del día siguiente a la publicación, como correo real a todos los vendedores existentes (publicar en el horario acordado). `/app/avisos` y la campana siguen pendientes (5.4).
- [Ajustes 2026-12-03, «Contraseña y email»](log_plan/ajustes-2026-12-03-contrasena-y-email.md): ver en el navegador Manage del vendedor adicional y del vendedor con el plan vencido (solo los cubren las pruebas de integración).
- [Ajustes 2026-12-02, menú «Más»](log_plan/ajustes-2026-12-02-menu-mas.md): ver en el navegador la etiqueta de «Mi plan» en la gracia y en el vencido, y «Instalar app» oculta en un navegador real que no puede instalar (solo se simuló); confirmar los textos de la etiqueta («Prueba Pro» y, en la gracia, el nombre del plan pagado).
- [Ajustes 2026-12-02](log_plan/ajustes-2026-12-02-contacto-y-www.md): publicar la portada y el portal desde el mismo commit (versión legal compartida) y comprobar en producción que `https://www.local133.com.mx/...` responde 301 a la raíz; revisión legal de Términos y Aviso `2026-12-02`.
- [Ajustes 2026-11-30](log_plan/ajustes-2026-11-30-filtros-portada-y-pago-antes-del-cobro.md): revisión legal de los Términos `2026-11-30` (pago antes del primer cobro) y un pago real de un link antes del primer cobro seguido del primer cobro real (requiere confirmación para llamar a Pey).
- [Ajustes 2026-11-28](log_plan/ajustes-2026-11-28-ventana-de-renovacion.md): revisión legal de los Términos `2026-11-28` (ventana de compra y conversión 1 a 1); los vendedores que aceptaron la `2026-11-27` en un pedido no la reaceptan.
- [5.18](log_plan/fase-5.18-portada-y-textos-legales.md):
  - revisión legal de los Términos `2026-11-27`, sobre todo el cambio de plan con conversión de días, la aceptación en cada pedido y los vendedores que aceptaron la `2026-11-24` (§13 del diseño: ¿basta aceptar al pagar o hay que pedir reaceptación?, ¿15 días al primer cobro o se respetan los 30?);
  - confirmar con Pey si el pagador con tarjeta paga comisión encima (los Términos lo dicen así; el resumen del pedido no lo muestra).
- [6.2](log_plan/fase-6.2-plan-y-parametros.md): anular un premio y «Dar premios pendientes» en el navegador (la base de desarrollo no tiene premios; los cubren las pruebas de integración).
- [Portada nueva](log_plan/portada-nueva.md):
  - «Quedan N lugares» de fundador está oculto: falta de dónde saca el dato la portada, que no tiene base;
  - los precios están escritos a mano en `_Pricing.cshtml`: si se cambian desde el admin (6.2), hay que cambiar la vista;
  - columna «Contacto» del pie: falta un correo que reciba y un WhatsApp;
  - confirmar con Pey o con el abogado «con CoDi® o tarjeta» (posible comisión con tarjeta) y «Precio congelado si renuevas a tiempo»;
  - el video del hero: reemplazar `_HeroPhone.cshtml`;
  - revisar en un celular real los carruseles, el menú y las fuentes.
- [6.4](log_plan/fase-6.4-tablero-y-webhooks.md): la búsqueda dentro del payload de la bitácora no tiene índice (columnas propias para los ids de Pey si se vuelve lenta).
- [Sesión persistente del login externo](log_plan/mantenimiento-sesion-persistente-login-externo.md): confirmar en un Android real (PWA instalada) que la sesión con Google sigue después de cerrar la app desde recientes y al día siguiente, y que sobrevive a un despliegue (llaves de Data Protection en `/home`, ver `azure.md`).
- [Migración a .NET 10](log_plan/mantenimiento-net10.md): cambiar la pila del App Service a .NET 10 antes del próximo despliegue (ver `azure.md`) y confirmar que CI (GitHub Actions, Ubuntu) pasa con el SDK 10.0.401.

---

## 6. Riesgos y pendientes por confirmar

- **Con soporte de Pey**: ¿un QR con monto puede pagarse más de una vez?, ¿hay webhook de rechazo/expiración de push?, política de reintentos de webhooks, límites de cuentas por API key y de peticiones, fecha del sandbox. Del link de pago de la suscripción: quién paga el `fee` con tarjeta y qué es `applicationFee`; si un link puede ofrecer solo CoDi; qué es `partial` y si un link pagado acepta otro pago; si los links expiran o se pueden desactivar; reintentos de `payment_link.status_updated`; si Pey acepta la misma CLABE dos veces ([detalle](actualizaciones/suscripciones_2026_11_18.md#11-por-confirmar)).
- **Espera de 5 días hábiles** para activar: principal fricción de adopción; mitigar con comunicación clara y notificación inmediata. La prueba de 30 días empieza al activarse la cuenta, así que la espera no le quita días.
- **Cobranza**: la palanca es la baja al gratuito, que no le quita el cobro básico. Riesgo: que el gratuito alcance y nadie pague; en el piloto, medir la conversión de prueba a pago y cuánto se usa el límite. Los links de Pey no expiran ni se cancelan: un pago tardío siempre se abona. *(Cambio 2026-11-18: antes, la palanca era la suspensión.)* *(Cambio 2026-11-26: el riesgo se confirmó en el análisis y se quita el gratuito. La palanca pasa a ser el vencimiento: sin pago no se generan cobros. Riesgo nuevo: menos vendedores entran sin pagar y se pierde publicidad de boca en boca. Se mitiga con la prueba de 15 días al primer cobro, Básico a $99 y el pie «Cobrado con Local133» en el recibo de Básico. En el piloto, medir la conversión de prueba a pago y de Básico a Pro.)*
- **Fiscal/legal** (validar con contador/abogado): CFDI de la suscripción (fuera de esta implementación; mientras tanto, factura global), precio con IVA incluido, términos (uso justo, referidos, fundador, cancelación y reembolsos), aviso de privacidad (referidos y retención de cuentas inactivas); resguardo de CLABE y datos personales.
- **Abuso del gratuito** con varias cuentas: CLABE única, y premios de referidos solo cuando el referido paga.
- **Tarjeta en el link de pago**: si Pey le cobra la comisión al pagador, con tarjeta se paga más que el precio «IVA incluido». Avisarlo en «Mi plan» o pedir que el link ofrezca solo CoDi.
- **Dependencia de un solo proveedor**: aislar Pey tras `IPaymentGateway` para poder cambiar o agregar otro.
- **Notificaciones push** (Fase 9): en iPhone solo llegan con la PWA instalada (iOS 16.4+), y la entrega depende de servicios de terceros (FCM, Mozilla, Apple) sin garantía. Por eso el push nunca es el único canal de lo crítico: el aviso en el sitio y el correo se quedan, y el vendedor sigue viendo el pago en la pantalla de la venta (SignalR y polling).

---

## 7. Verificación

- **Unitarias**: dígito verificador de CLABE; vigencia de la suscripción (prueba, gracia, periodos encadenados, bordes de mes y zona horaria); precios (paquetes, fundador, descuento de bienvenida); límite mensual del gratuito; tope de premios de referidos; transiciones de estatus. *(2026-11-18: sin comisión ni corte semanal.)*
- **Integración**: webhook con firma válida/ inválida/duplicada; webhook `payment_link.status_updated` (`paid`, `processing`, `partial`, repetido, link viejo); bloqueos del gratuito en el servidor; CLABE única; `PeyClient` contra servidor simulado (WireMock) con cada `error.type`; aislamiento entre vendedores; páginas de Identity y áreas `Merchant`/`Admin` accesibles solo con el rol correcto (redirección a login / 403).
- **Extremo a extremo (producción Pey, $0.01)**:
  1. Registrarse → capturar CLABE de prueba `012180015826225713` → recibir `bank.account.updated` → estatus `Active`.
  2. Venta por monto directo → escanear QR con app bancaria → pantalla cambia a "Pago recibido" sin recargar → aparece en el historial.
  3. Venta con carrito, cobro por celular y QR fijo.
  4. Con el precio de prueba en $0.01, pagar un link de suscripción con CoDi → webhook → Pro. Simular el vencimiento → gracia → baja al gratuito (catálogo de solo lectura, carrito bloqueado) → pago → Pro desde el día del pago. *(Desde la 5.12:)*
     - el primer cobro pagado inicia la prueba;
     - un pedido de Básico por el checkout → webhook → «Básico empieza el …»;
     - subir a Pro → conversión de los días;
     - vencimiento → Cobrar bloqueado → pago → vuelve a cobrar ([detalle](actualizaciones/planes_basico_pro_2026_11_26.md#16-verificación)).
  5. Afiliados: registrarse con el código de otro vendedor → primer pago con 30 % de descuento → 10 días más para el que refirió. Admin: cambiar un precio → solo afecta los links nuevos.
- Exponer el webhook en local con un túnel HTTPS (ngrok / dev tunnels) y revisar "Webhook Logs" en el portal de Pey.
