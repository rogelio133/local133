# Notificaciones push

Notas de implementación de la Fase 9 (diseño: [notificaciones_push_2026_12_02.md](../../actualizaciones/notificaciones_push_2026_12_02.md)). Léelas antes de tocar el push, el service worker o «Notificaciones», y actualízalas aquí si cambias algo de lo que describen. Hasta ahora: **9.1 Infraestructura**, **9.2 Pago recibido**, **9.3 Alertas críticas del admin** y **9.4 Cuenta y plan del vendedor** (2026-12-03), y **9.6 Operación del admin** (2026-12-04; la 9.5 sigue pendiente).

## Envío

- **Web Push estándar** (Push API + VAPID) con `Lib.Net.Http.WebPush` 3.3.1 (MIT; en net10 sin BouncyCastle). Sin Firebase ni app nativa: el navegador elige su servicio (FCM, Mozilla, Apple, Microsoft).
- `Application/Notifications/Push`:
  - `IPushSender.EnqueueAsync(PushAudience, PushMessage)`: **solo encola y nunca lanza**. El push es esfuerzo extra: no puede tumbar el webhook, un job ni una petición.
  - `PushMessage(title, body, url, tag, urgency, timeToLive)`: valida tamaños (título 60, cuerpo 180, JSON ≤ 3 KB) y que la URL sea **relativa** (`/…`, nunca `//host`). El JSON que llega al service worker es `{title, body, url, tag}`; `urgency` (`High` ⇒ encabezado `Urgency: high`) y `timeToLive` (24 h por defecto) van al servicio de push. Payload mínimo: nunca CLABE ni datos del pagador; celular siempre con `PhoneNumber.Mask`.
  - `PushAudience`: `User(userId)`, `Device(userId, endpoint)` y `Admins(Operations = false)` (9.3: todos los usuarios con rol `Admin`, por `UserRoles` con `IdentityRoleConfiguration.AdminRoleId`; 9.6: con `Operations`, `PushDelivery` se salta a los admins con `NotificationPreferences.AdminOperations = false`, sin fila = encendido; `AdminAlerts` la usa para toda alerta `Operation`). Los avisos del negocio resuelven a sus usuarios (y sus preferencias) **antes** de encolar, porque el texto cambia por persona: no hay `Owner` ni `Member`.
- `Infrastructure/Notifications/Push` (`AddWebPush`, desde `AddInfrastructure`):
  - `QueuedPushSender` → `PushQueue` (`Channel` acotado, `WebPush:QueueCapacity` = 1000; si se llena, se descarta con log) → `PushDispatcher` (`BackgroundService`, un mensaje a la vez, cada uno en su scope). Lo encolado se pierde si el sitio se reinicia (aceptable: el pago y el aviso en el sitio ya están guardados).
  - `PushDelivery` (scoped, público para las pruebas): resuelve la audiencia **solo a las suscripciones de la sesión vigente** (`join Users` con `SessionId == CurrentSessionId`) y aplica la respuesta: aceptado ⇒ `MarkSuccess`; 404/410 ⇒ se borra; otra falla (429, 5xx, timeout, excepción) ⇒ `MarkFailure`, y a la 5.ª seguida (`PushSubscription.MaxConsecutiveFailures`) se borra.
  - `IWebPushTransport` → `LibWebPushTransport`: `PushServiceClient` sobre `AddHttpClient` (timeout `WebPush:Timeout`, 10 s), esquema VAPID `vapid` (RFC 8292), `aes128gcm`, **sin reintentos** (`AutoRetryAfter = false`, sin resiliencia): un POST repetido duplicaría la notificación.
  - Log: solo el `Id` de la suscripción y el **host** del endpoint (`PushLog.HostOf`); nunca la URL completa ni las llaves.
  - Diagnóstico (2026-12-03, iPhone sin aviso en producción): `LibWebPushTransport` registra cada aceptación (`Information`, host y tag) y cada rechazo con el **código y el cuerpo** del servicio (`Warning`, recortado a 300; Apple manda `{"reason":"BadJwtToken"}` y similares). `PushDelivery` avisa cuando la audiencia no tiene suscripciones vigentes. `WebPushTransportTests` revisa que el JWT de VAPID cumpla lo que pide Apple (ES256 con firma de 64 bytes, `aud` = origen del endpoint sin puerto, `sub`, `exp` dentro de 24 h).

## Suscripción y sesión (P1)

- `Domain/Notifications/Push/PushSubscription` (tabla `PushSubscriptions`, migración `PushSubscriptions`): `UserId` (FK a `AspNetUsers`, cascade), `SessionId`, `Endpoint` (`varchar(1000)`, **único**), `P256dh` (87), `Auth` (22), `DeviceLabel` (`PushDeviceLabel.FromUserAgent`: «Chrome en Android»), `CreatedAt`, `LastSuccessAt`, `FailureCount`. **No** es entidad de negocio: sin filtro de tenant, siempre por `UserId`.
- Ligada a la sesión: solo recibe mientras `SessionId == ApplicationUser.CurrentSessionId`. Se borran:
  - al iniciar sesión (`AppSignInManager.StartSessionAsync`, **todas** las del usuario; la 9.5 encola ahí M10 antes de borrar);
  - al cerrar sesión (`AppSignInManager.SignOutAsync`, las de esa sesión);
  - al desactivar a un vendedor adicional (`SellerMemberActions.DeactivateAsync`, dentro de la transacción).
- El mismo navegador con otro usuario u otra sesión **se reasigna** (upsert por `Endpoint`; `Reassign` reinicia las fallas). Con la sesión única cada usuario tiene a lo más un dispositivo vigente.

## Pago recibido (M1, 9.2)

- Disparo: `PaymentRecorder.RecordCodiPaymentAsync`, después de `ISaleNotifier`, **solo cuando la venta pasa a pagada** (`previousStatus != Paid`), con su propio `try/catch`. Cubre webhook, conciliación y reproceso del admin. Duplicados (`AlreadyRecorded`), pagos adicionales, `Ignored` y `Unmatched` no avisan; una venta vencida o cancelada que recibe pago sí.
- `Infrastructure/Notifications/Push/PaymentPushNotifier` (`IPaymentPushNotifier`, nunca lanza): carga la venta, `Merchant.UserId`, el `MerchantMember` y las preferencias **sin filtro de tenant**, aplica `Domain/Notifications/PaymentPushRecipients.Resolve` y encola un `PushAudience.User` por destinatario:
  - venta del dueño ⇒ dueño si tiene «Cobros»;
  - venta de un vendedor adicional ⇒ el vendedor si está activo y tiene «Cobros», y el dueño si tiene «Cobros de tus vendedores adicionales» (D3). Los dos interruptores son **independientes**.
- Texto (`Application/Notifications/Push/PaymentReceivedPush`): «Recibiste $150.00» (monto **del pago**, `C2` es-MX) o «Recibiste un pago» con «Ocultar montos»; cuerpo «Venta {Folio}» y, solo para el dueño cuando cobró un vendedor adicional, « · Cobró {SellerName}» (recortado a 60). URL `/app/ventas/{id}` (el vendedor adicional ve el detalle de las suyas), tag `sale-{id}` (M7 usará el mismo), urgencia alta, TTL 1 h.
- Preferencias: `Domain/Notifications/NotificationPreferences` (tabla `NotificationPreferences`, una fila por usuario, `UserId` único, FK cascada, sin filtro de tenant). Sin fila valen `Defaults`: `Payments` y `PaymentsBySellers` encendidos, `HideAmounts` apagado. `INotificationPreferencesStore` (`GetAsync`, `SaveAsync` con upsert). Las subfases siguientes agregan sus columnas. No poner `HasDefaultValue(true)` en un `bool`: EF omite el `false` al insertar y la base pondría `true`.

## Alertas críticas del admin (A1–A5, 9.3)

- `Domain/Alerts`: `AdminAlert` (tabla `AdminAlerts`, migración `AdminAlerts`; sin filtro de tenant): `Type` (`AdminAlertType`), `Severity` (`Critical` en A1–A5; `Operation` para la 9.6), `DedupKey` **única**, `Title` (60), `Body` (180, recorta con «…»), `Url` relativa, `CreatedAt`, `EmailSentAt`, `ResolvedAt`, `ResolvedByUserId`. `AdminAlertKeys` (P6): bloque de la hora UTC `yyyyMMddHH` en cada llave (`pey-auth:`, `pey-down:`, `webhooks:failed:`, `webhooks:missing:`, `webhooks:signatures:`, `job:{nombre}:`); A4 `unmatched:{transactionId}` sin hora. `SlidingWindowCounter` (ventana de las señales).
- `Application/Admin/Alerts`: `IAdminAlerts.RaiseAsync(AdminAlertRequest)` (nunca lanza; `Created`/`AlreadyExists`/`Failed`), `AdminAlertMessages` (textos, URL y llave de cada una) e `IOperationSignals`.
- `Infrastructure/Admin/Alerts/AdminAlerts`: **su propio scope** (no toca el `DbContext` del llamador), insert con la carrera 2601/2627 ⇒ `AlreadyExists`, push `PushAudience.Admins` (tag `alert-{id}`, urgencia alta, TTL 24 h) y, si es crítica, un correo por admin con correo confirmado (`AdminEmails.Alert*`, asunto «Alerta de Local133: …», botón «Ver alerta» a `{base}{url}`); sella `EmailSentAt` si salió alguno.
- Disparadores:
  - **A1/A3**: `PeyClient.SendAsync` reporta a `IOperationSignals` (singleton `OperationSignals`, registrado en `AddPeyGateway`) los 401/403 y las fallas «no disponible» (red, tiempo agotado, 5xx/429 después de los reintentos). Sin API key no cuenta. Nunca toca la base.
  - **A2 firmas**: `PeyWebhooksController` reporta cada 401 de firma.
  - `OperationSignalsCheck` (scoped) compara con los umbrales y levanta A1 (≥ 1 en `PeyAuthWindowMinutes`), A3 y firmas; lo corre `OperationSignalsMonitor` (`BackgroundService`, cada `MonitorIntervalSeconds`; `AdminAlerts:MonitorEnabled`, las pruebas lo apagan).
  - **A2 en la base**: job `vigilar-webhooks` (`WebhookWatchJob`): `Failed` recibidos en la ventana ≥ umbral; y ningún `WebhookEvent` en `MissingWebhooksHours` con algún `Payment` creado en ese tiempo (por fuerza de la conciliación).
  - **A4**: `PeyWebhookProcessor` (después de guardar el evento; también en reintentos y reproceso, la llave lo deja en una) y `PaymentReconciliation` (liga a la venta).
  - **A5**: `Web/Jobs/JobFailureAlertFilter` (filtro global de Hangfire, `FailedState`; nombre = `RecurringJobId` de los parámetros o la clase del job; `NotifyFailedAsync` es lo que se prueba).
- Umbrales (`AdminAlertOptions`, sección `AdminAlerts` de `appsettings.json`): Pey no disponible 5 en 10 min, firmas 10 en 15 min, `Failed` 5 en 15 min, sin webhooks 3 h, monitor cada 60 s.
- Pantallas: `/admin/alertas` y `/admin/notificaciones` (ver [admin.md](admin.md)).

## Cuenta y plan del vendedor (M3–M6, M8, M13, M14 y A9, 9.4)

- **Push desde `NotificationService`**: al **crear** un aviso (con `AlreadyExists` nada), después del correo, `EnqueueOwnerPushAsync` encola `PushAudience.User(Merchant.UserId)` (solo el dueño, nunca el vendedor adicional) si `Domain/Notifications/NotificationPushPolicy.ShouldPush(tipo, preferencias del dueño)`. Con su propio `try/catch`: el push nunca rompe el aviso. Así salen los recordatorios del plan (`SubscriptionDailyJob`), el resumen mensual, los premios de referidos y los días regalados del admin **sin tocar** a quien los llama.
  - Categorías (`NoticePushCategory`): `Always` = `BankAccountActive`, `BankAccountError`, `SubscriptionPaid`, `SubscriptionUpcoming`, `TrialEnding`, `PlanDaysEnding`, `SubscriptionDueToday`, `SubscriptionGrace`, `PlanExpired`, `PlanExpiredFollowUp`; `SummariesAndRewards` = `ReferralReward*`, `MonthlySummary`, `ProDaysGranted`; `None` = `Welcome` y `PlanChangeAnnouncement` (M15, 9.7). Un tipo nuevo cae en `None`: `NotificationPushPolicyTests` obliga a decidirlo.
  - Texto: `Application/Notifications/Push/NoticePush` usa el título y el cuerpo del aviso, recortados a 60/180 hasta la última oración completa que quepa (si ninguna cabe, con «…»); URL la del aviso (si no es relativa, `/app`), tag `notice-{id}`, urgencia normal, TTL 24 h.
- **Cuenta bancaria** (`Infrastructure/BankAccounts/BankAccountNotices`, `IBankAccountNotices`, nunca lanza). Llaves por el **id de Pey**, que cambia al reenviar la CLABE (`Resubmit`): una activación nueva vuelve a avisar.
  - M3 `ActivatedAsync`: aviso `BankAccountActive` «Tu cuenta bancaria ya está activa» (`bank:active:{PeyBankAccountId}`, `/app/cobrar`), **sin correo** (el de activación sigue en `BankAccountActivationEmailNotifier`, uno por vendedor). Lo llaman `BankAccountStatusSync.ApplyAsync` (consulta, sondeo o webhook) cuando la cuenta pasa a `ACTIVE`, y `BankAccountRegistration` cuando Pey la activa en el alta.
  - M4 `FailedAsync`: aviso `BankAccountError` «Tu cuenta bancaria tiene un problema» (`bank:error:{PeyBankAccountId}:{yyyyMMdd México}`, `/app/cuenta-bancaria`) con correo `MerchantEmails.BankAccountError` (CLABE enmascarada, sin el motivo de Pey, botón «Revisar mi cuenta»); solo desde `BankAccountStatusSync` (en el alta el vendedor ve el error en pantalla). Si el aviso se creó, **A9**: `AdminAlertType.BankAccountError` (severidad `Operation`: solo push, sin correo, urgencia normal; llave `bank-error:{bankAccountId}:{yyyyMMdd}`; URL `/admin/clientes/{id}/cuenta`). Desde la 9.6 se apaga con «Avisos de operación» (`AdminOperations`).
- **Pago de la suscripción** (M6): `Subscriptions/SubscriptionPaymentNotifier` (antes `SubscriptionPaymentEmailNotifier`) manda el correo de siempre y luego el aviso `SubscriptionPaid` sin correo (`sub:paid:{cargo}`, `/app/plan`): «Recibimos tu pago» · «Tu plan Pro sigue hasta el {último día del periodo pagado}.» o, si pagó antes de su primer cobro, «… empieza cuando termine tu prueba.» (`MerchantEmails.SubscriptionPaidNotice`).
- `AdminAlerts`: urgencia `High` solo para las críticas; las de operación, `Normal`.
- Preferencia **«Resúmenes y premios»** (`NotificationPreferences.SummariesAndRewards`, migración `NotificationPreferencesSummaries` con `defaultValue: true` para las filas que ya existían): solo el dueño la ve, con la nota fija «Los avisos de tu cuenta bancaria y de tu plan siempre te llegan.» (`data-pref-always`). `INotificationPreferencesStore.SaveAsync` recibe `NotificationPreferenceChoices`.

## Operación del admin (A7, A8, A11, A12, 9.6)

- Avisos **informativos** (`AdminAlertTypes.Informational`: `SubscriptionPaid`, `WaitlistJoined`, `MerchantSignedUp`, `DailySummary`, `PlansExpired`), severidad `Operation`: `AdminAlert.Raise` los crea **ya cerrados** (`ResolvedAt = CreatedAt`, sin `ResolvedByUserId`), así que no cuentan como pendientes ni en el tablero. Solo push (urgencia normal, `Admins(Operations: true)`), sin correo. Textos, URL y llaves en `AdminAlertMessages`/`AdminAlertKeys`; nunca el correo del vendedor, la CLABE ni datos del pagador.
- `Application/Admin/Alerts/IAdminOperationAlerts` → `Infrastructure/Admin/Alerts/AdminOperationAlerts` (scoped, **nunca lanza**, lee nombres en su propio scope sin filtro de tenant: negocio, si no la persona, si no «un vendedor»):
  - **A7** `SubscriptionPaidAsync`: desde `SubscriptionCrediting.NotifyAsync` (después del correo y del referido), **solo** si el abono no fue manual (`SubscriptionCredit.Manual`; el del admin, 6.2, no avisa). «Pago de suscripción: $299.00» · «Tacos Don Pepe · Pro, 1 mes[ · empieza al terminar su prueba]» → `/admin/clientes/{id}/plan`, llave `sub-paid:{cargo}`.
  - **A8** `WaitlistJoinedAsync`: desde `WaitlistSignup.JoinAsync` solo con un alta nueva (repetida, con cuenta, campo trampa o carrera no avisan). «Nueva solicitud en la lista de espera» · «{nombre}[ · {giro}]. N esperando invitación.» → `/admin/lista-de-espera`, `waitlist:{id}`.
  - **A8** `MerchantSignedUpAsync`: desde `AccountRegistration.CreateMerchantAsync` después del commit (el vendedor adicional no avisa). «Nuevo vendedor registrado» · «{nombre} se registró; falta que dé de alta su cuenta bancaria.» → `/admin/clientes/{id}`, `signup:{merchantId}`.
- **A11** job `resumen-admin` (`Infrastructure/Jobs/AdminDailySummaryJob`, `0 21 * * *` México): altas (`Merchants.CreatedAt`), cobros (ventas distintas con `Payments.PaidAt` en el día y su suma, como el tablero) y cargos de la suscripción `Paid` por `PaidAt`, del día de México. Sale aunque todo sea cero («Sin altas, cobros ni pagos de suscripción.»). «Resumen del 4 de diciembre» → `/admin/tablero`, `admin-summary:{yyyy-MM-dd}`.
- **A12** al final de `SubscriptionDailyJob.RunAsync` (`AlertExpiredAsync`, con su `try/catch`): vendedores no dados de baja cuyo plan venció en `(now − 24 h, now]` (`PlanStatus.ExpiresAt` = fin de la gracia si lo último fue pagado, si no fin del último periodo; `ExpiredBetween`). Nombra a los 3 primeros y «y N más». «2 vendedores vencieron sin renovar» → `/admin/clientes?plan=vencido`, `expired-today:{yyyy-MM-dd}`. `SubscriptionDailyRunResult.PlansExpired`.
- Preferencia **«Avisos de operación»** (`NotificationPreferences.AdminOperations`, migración `NotificationPreferencesAdminOperations` con `defaultValue: true`), solo en `/admin/notificaciones`. `NotificationPreferenceChoices` lleva `AdminOperations` y cada pantalla conserva los interruptores que no muestra (`/app/notificaciones` guarda el `AdminOperations` que ya había; `/admin/notificaciones` usa `NotificationPreferenceChoices.From(saved) with { AdminOperations = … }`). También apaga A9 (9.4) y apagará A10 (9.5).
- Pruebas: el helper `CreateMerchantAsync` de las pruebas pasa por `AccountRegistration`, así que **cada vendedor creado deja una alerta A8** (y un push a `Admins(Operations: true)`): las pruebas que cuentan pushes usan `Factory.Push.SentWithoutSignups` (sin ese push) y las que cuentan alertas filtran las informativas (`AdminAlert.IsInformational`).

## API y pantalla

- `Controllers/PushApiController` (`/api/push`, política `PushSubscriber` = roles Merchant, Seller o Admin con el claim de sesión; antiforgery por el encabezado `RequestVerificationToken`, que es el nombre por defecto):
  - `GET clave-publica` → `{publicKey}`; 404 ProblemDetails sin llaves.
  - `POST suscripciones` (`{endpoint, keys:{p256dh, auth}}`, tope 4 KB) → `{deviceLabel}`; 400 si no pasa `SavePushSubscriptionCommandValidator` (https absoluto sin credenciales ≤ 1000; llaves base64url de largo exacto, se acepta y quita el relleno `=`).
  - `DELETE suscripciones` (`{endpoint}`) → 204 siempre; solo borra si es del usuario.
  - `POST prueba` (`{endpoint}`) → 202 y encola `Device` con `PushApiController.TestMessage`; 404 si el endpoint no es del usuario en su sesión vigente. Límite por usuario `aviso-de-prueba` (`Hosting/PushTestRateLimit`, `RateLimiting:PushTestPermitLimit`/`PushTestWindowSeconds`, 5 por minuto). Por eso `UseRateLimiter` va **después** de `UseAuthentication` en `Program.cs`.
- `/app/notificaciones` (`Areas/Merchant/Controllers/NotificationsController`, política `MerchantArea`: dueño y vendedor adicional) y su renglón «Notificaciones» en «Tu cuenta» de Más (`data-more-notifications`, ícono `notifications` de `Home/_MoreIcon`, después de «Contraseña y email»). Estados en el HTML con `[data-push-state]`, ocultos; `push.js` muestra uno: `unavailable` (sin llaves, lo decide el servidor), `checking`, `unsupported`, `ios-install` (iPhone/iPad sin instalar), `denied`, `off` (botón Activar), `on` (etiqueta, «Enviar aviso de prueba», «Desactivar»). La tarjeta del dispositivo es el parcial compartido `Views/Shared/_PushDeviceCard` (`PushDeviceCardViewModel`), que también usa `/admin/notificaciones` (9.3).
- «Qué te avisamos» (9.2) en `/app/notificaciones`: `<form data-push-preferences>` con `form-switch` de Bootstrap (`data-pref-payments`, `data-pref-sellers`, `data-pref-hide-amounts` y, solo el dueño, `data-pref-summaries`, 9.4) y `POST /app/notificaciones/preferencias` (antiforgery, `TempData.NotifySuccess(NotificationsController.SavedMessage)`). «Cobros de tus vendedores adicionales» solo lo ve el dueño con algún `MerchantMember` (también desactivado), y «Resúmenes y premios», solo el dueño; el interruptor que no se muestra conserva lo guardado en el POST. Se ve aunque el push esté apagado o sin llaves.
- Tarjeta P3 en la venta pagada (`Charge/Sale.cshtml`, solo con llaves VAPID): bloque `[data-paid-only]` con `[data-push-offer]` oculto, «Avisarme» (`data-push-offer-enable`) y «Ahora no» (`data-push-offer-dismiss`). La muestra `push.js` (ver abajo).
- `POST prueba` del admin manda `PushApiController.AdminTestMessage` (URL `/admin/notificaciones`).
- `Views/Shared/_PushSync.cshtml` (en `_MerchantLayout` y, desde la 9.3, `_AdminLayout`): con llaves, un `<form hidden data-push-sync data-push-session>` con el token antiforgery y la huella de la sesión (16 hex del SHA-256 del id de sesión), y siempre `push.js`.

## JavaScript

- `wwwroot/js/push.js` (IIFE, sin npm):
  - **Resincroniza** en cada pantalla del vendedor: con permiso concedido y suscripción en el navegador, hace `POST suscripciones` solo si `localStorage['l133-push']` no es `huella|endpoint`. Así, al volver a entrar (sesión nueva, P1) el dispositivo se vuelve a registrar solo.
  - Activar: `Notification.requestPermission()` **directo en el toque** (Safari lo exige) → `GET clave-publica` → quita una suscripción vieja (otras llaves) → `pushManager.subscribe({userVisibleOnly: true, applicationServerKey})` → `POST`. Desactivar: `DELETE` y `unsubscribe()`. Prueba: `POST prueba`; con 404 se registra y reintenta una vez; con 429 avisa que espere.
  - Tarjeta P3 (`[data-push-offer]`, 9.2): se muestra solo con `data-push-sync`, soporte, sin ser iPhone sin instalar, `Notification.permission === 'default'`, sin suscripción y sin `localStorage['l133-push-offer'] === 'done'`. «Avisarme» usa el mismo `enable()` (permiso en el toque); «Ahora no» o cualquier respuesta al permiso guardan `done` y la ocultan. `enable()` y `showState` ya no dependen de que exista `[data-push-page]`.
- `wwwroot/sw.js` (al final): `push` (siempre `showNotification`; payload ilegible ⇒ «Tienes un aviso nuevo.»; `icon` `/icon-192.png`, `badge` `/img/push-badge-96.png`, `tag` con `renotify`), `notificationclick` (solo URLs relativas, si no `/app`; enfoca una ventana del sitio y navega, o abre una) y `pushsubscriptionchange` (vuelve a suscribir con las mismas opciones; el SW no tiene token, así que el servidor la recibe en la siguiente página con `push.js`). `PwaTests` exige que `sw.js` no tenga `.put(`.
- Badge: `img/push-badge-96.png`, toldo blanco sobre transparente, generado por `tools/brand-assets.ps1` (`New-Badge`). Solo Web.

## Configuración

| Clave | Dónde | Notas |
|---|---|---|
| `WebPush:PublicKey` | user-secrets / App Settings | P-256 sin comprimir en base64url (87 caracteres). |
| `WebPush:PrivateKey` | **user-secrets** / Key Vault | 32 bytes en base64url (43). Nunca en appsettings. |
| `WebPush:Subject` | `appsettings.json` | `mailto:contacto@local133.com.mx`. |

- Sin cualquiera de las tres el sitio arranca: `/app/notificaciones` dice «no disponibles», `clave-publica` da 404 y `QueuedPushSender` descarta con **una** advertencia por proceso.
- Llaves **distintas por ambiente**. Cambiarlas invalida todas las suscripciones del ambiente (los navegadores las rechazan): no rotarlas sin un plan.
- Generarlas (Git Bash, en una carpeta temporal; borrar el `.pem` al terminar):

  ```bash
  openssl ecparam -name prime256v1 -genkey -noout -out vapid.pem
  PRIV=$(openssl ec -in vapid.pem -outform DER | tail -c +8 | head -c 32 | base64 | tr '+/' '-_' | tr -d '=\n')
  PUB=$(openssl ec -in vapid.pem -pubout -outform DER | tail -c 65 | base64 | tr '+/' '-_' | tr -d '=\n')
  dotnet user-secrets set "WebPush:PublicKey" "$PUB" --project src/Local133.Web
  dotnet user-secrets set "WebPush:PrivateKey" "$PRIV" --project src/Local133.Web
  ```

## Pruebas

- `Local133WebFactory`: `Factory.Push` (`FakePushSender`, registra lo encolado) y `Factory.PushTransport` (`FakeWebPushTransport`, resultado configurable), los dos se limpian en `ResetAsync`; llaves de prueba (`PushPublicKey`) para que la pantalla se vea disponible. Ninguna prueba llama a un servicio de push real.
- Integración (SQL Server): `Push/PushApiTests`, `PushSessionTests`, `PushDeliveryTests` (base `PushTestBase`: `NewBrowser()` y `SendAsync` con el token de `/app/notificaciones` en el encabezado). 9.2: `Push/PaymentPushTests` (base `SaleFlowTestBase`: webhooks firmados, vendedores adicionales, preferencias y la tarjeta P3; revisa `Factory.Push.Sent`) y la conciliación en `PaymentReconciliationJobTests`.
- 9.3: `Admin/AdminAlertsTests` (servicio, A1–A5 con jobs y monitor llamados directo y el reloj congelado), `Admin/AlertsPageTests`, `Push/AdminPushTests`; CI: `Pey/PeyHealthSignalsTests`, `Hosting/JobFailureAlertFilterTests` y unitarias `Alerts/*`. `Factory.ResetAsync` limpia `OperationSignals`.
- 9.6: `Admin/AdminOperationAlertsTests` (A7 por webhook, repetido y abono manual; A8 lista de espera y registro; A11 con el reloj congelado; A12 con vencidos, en prueba, viejos y dados de baja), `AlertsPageTests` (chip «Informativas», interruptor y sin token) y `Push/AdminPushTests` (el interruptor en `PushDelivery`); unitarias `Alerts/AdminAlertKeysTests`, `AdminAlertTests` (informativas), `Subscriptions/PlanStatusExpiredTests` y `NotificationPreferencesTests`.
- 9.4: `Push/AccountAndPlanPushTests` (push desde `NotificationService`, preferencia, cuenta activa por consulta, webhook y alta, cuenta con error con correo y A9, reenvío de la CLABE, pago de la suscripción por webhook y la pantalla); CI: `Push/NoticePushTests` y unitarias `Notifications/NotificationPushPolicyTests` y `Alerts/AdminAlertKeysTests` (A9).
- CI (sin SQL Server): `Push/WebPushTransportTests` (WireMock como servicio de push; descifra el `aes128gcm` como el navegador y revisa VAPID, `TTL` y `Urgency`), `Push/PushMessageTests`, `Push/PaymentReceivedPushTests`; unitarias `Notifications/PushSubscriptionTests`, `PushDeviceLabelTests`, `NotificationPreferencesTests` y `PaymentPushRecipientsTests`.
