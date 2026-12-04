# Notificaciones push (2026-12-02)

Diseño de las **notificaciones push** del vendedor (dueño y vendedores adicionales) y del admin, ordenadas por
impacto. Las subfases están en la Fase 9 de `PLAN_DESARROLLO.md` (de la 9.1 a la 9.4 hechas el 2026-12-03; la 9.6, el 2026-12-04), y la bitácora de cada
una va en `log_plan/`. Las notas de implementación están en `docs/claude/notificaciones.md`.

## 1. Idea general

- **Web Push estándar** (Push API + VAPID) sobre el service worker que ya tiene la PWA (`wwwroot/sw.js`). Sin
  Firebase SDK ni app nativa: el navegador elige su servicio de push (FCM en Chrome/Android, Mozilla en Firefox,
  Apple en Safari/iOS).
- **Tres canales por tipo de aviso**: push, aviso en el sitio (tabla `Notifications`, que ya existe) y correo
  (Resend). La sección 4 dice cuáles usa cada uno. El push **se suma** a lo que ya sale; no reemplaza el correo.
- **El push es esfuerzo extra**: nunca hace fallar el webhook, un job ni una petición. Si no sale, se registra en el
  log y ya. El pago, la venta y el aviso en el sitio quedan guardados aunque el push falle.
- **iPhone**: solo llega a la PWA **instalada** en la pantalla de inicio (iOS 16.4 o posterior), y el permiso solo se
  puede pedir con un toque del usuario. En Safari sin instalar se muestra «Instala la app para recibir avisos».
- **Payload mínimo**: título, texto corto, URL relativa y `tag`. Nunca la CLABE ni datos del pagador; el celular,
  siempre enmascarado (`PhoneNumber.Mask`). El monto sí puede ir (ver P2).
- **Lo que ya existe y se reutiliza**: `INotificationService` (idempotente por `DedupKey`, con correo),
  `ISaleNotifier` (SignalR, con los grupos `merchant-{id}` y `member-{id}`), `IEmailSender`/`EmailLayout`,
  `SiteUrlOptions`, la sesión única (`CurrentSessionId`) y la PWA (`pwa.js`, tarjeta «Instalar app» en Más).

### Estado actual (hallazgos 2026-12-02)

| Área | Hoy |
|---|---|
| Avisos en el sitio | `Notification` + `INotificationService` apuntan **al negocio**; el correo va al dueño. No hay campana ni `/app/avisos` (pendiente de la 5.4). |
| Service worker | `sw.js` solo maneja `install`, `activate` y `fetch` (offline). Sin `push` ni `notificationclick`. |
| Pago recibido | `PaymentRecorder.RecordCodiPaymentAsync` llama a `ISaleNotifier.PaymentReceivedAsync(merchantId, saleId, sellerMemberId)` (SignalR) y a `IChargeLimitAlerts`. |
| Uso justo | `ChargeLimitAlerts` detecta el cruce, pero `IChargeLimitNotifier` solo escribe en el log (`LoggingChargeLimitNotifier`). |
| Pago sin venta | `RecordPaymentResult.Unmatched` existe; nadie lo avisa. |
| Cuenta bancaria | La activación manda solo un correo (`BankAccountActivationEmailNotifier`). El ERROR del sondeo (`BankAccountStatusSync`) no avisa a nadie. |
| Pago de la suscripción | `SubscriptionCrediting` → `ISubscriptionPaymentNotifier` (`SubscriptionPaymentEmailNotifier`): solo correo. |
| Ventas vencidas | `SaleExpiration.ExpireDueAsync`: un `ExecuteUpdate` masivo; no regresa los IDs. |
| Sesión única | `AppSignInManager.StartSessionAsync` rota `CurrentSessionId` y manda `SessionEnded`; `SellerMemberActions` limpia la sesión al desactivar. |
| Alta del vendedor adicional | `AccountRegistration.CreateSellerAsync` escribe `SellerJoined`; el dueño no se entera. |
| Admin | Ninguna alerta. El tablero calcula `FailedWebhooks` y el uso justo al cargar. Hangfire solo con `AutomaticRetry(0)`. `PaymentGatewayAuthenticationException` no se atrapa aparte. `WaitlistSignup.JoinAsync` solo escribe en el log. |
| Librería | Ningún csproj trae un paquete de WebPush. Sin CSP que estorbe. |

## 2. Decisiones

### Confirmadas (2026-12-02)

| # | Tema | Decisión |
|---|---|---|
| D1 | Alcance | **Todas** las notificaciones del catálogo (sección 4), repartidas en subfases ordenadas por impacto. |
| D2 | Canal de las críticas del admin | **Push + correo** (Resend). Sin Telegram. |
| D3 | Cobros de los vendedores adicionales | El dueño recibe «pago recibido» de los cobros de sus vendedores adicionales («Cobró Juan»). **Encendido por defecto, apagable** en sus preferencias. |
| P1 | Suscripción y sesión única (2026-12-02, 9.1) | Confirmada como se propuso: usuario + sesión. |
| P8 | Librería (2026-12-02, 9.1) | Confirmada: `Lib.Net.Http.WebPush` 3.3.1 (MIT; en net10 no trae BouncyCastle ni vulnerabilidades conocidas). |
| P2 | Montos en la pantalla bloqueada (2026-12-03, 9.2) | Confirmada como se propuso: se ven; «Ocultar montos» apagado por defecto. |
| P6 | Agrupar alertas del admin (2026-12-03, 9.3) | Confirmada como se propuso: una por tipo cada hora (bloque UTC `yyyyMMddHH` en la `DedupKey`), A4 una por transacción, correo a todos los admins con correo confirmado. Umbrales de A2/A3 en `appsettings.json` (sección `AdminAlerts`), cambiables por App Settings sin pantalla. |
| P3 | Cuándo pedir el permiso (2026-12-03, 9.2) | Confirmada como se propuso. *(9.2: sin columna nueva; la tarjeta sale en la venta pagada mientras el dispositivo pueda recibirlas, el permiso esté sin pedir, no haya suscripción y no se haya descartado, recordado en `localStorage`.)* |

### Propuestas (confirmar antes de la subfase que las usa)

| # | Tema | Propuesta | Subfase |
|---|---|---|---|
| P1 | Suscripción y sesión única | La suscripción push va ligada al **usuario y a la sesión** (`SessionId`). Solo se envía a las de la sesión vigente (`CurrentSessionId`). Al abrir sesión en otro dispositivo, se avisa al viejo (M10) y luego se borran sus suscripciones. También se borran al cerrar sesión y al desactivar a un vendedor adicional. Así un dispositivo sin sesión nunca recibe montos. | 9.1 |
| P2 | Montos en la pantalla bloqueada | Se ven («Recibiste $150.00»). Interruptor «Ocultar montos» (apagado por defecto): «Recibiste un pago · Venta #123». | 9.2 |
| P3 | Cuándo pedir el permiso | Después del **primer cobro pagado**, en la pantalla de la venta («¿Te avisamos cuando te paguen?»), y siempre desde la tarjeta «Notificaciones» en Más. Nunca al entrar. Si lo niega, no se vuelve a ofrecer en la venta. | 9.2 |
| P4 | Corte del día | Opcional, **apagado** por defecto, a las 20:00 (hora configurable de 18:00 a 23:00). Solo con `HasDailyCashCut` y si hubo cobros ese día. | 9.7 |
| P5 | Novedades de Local133 | Opcionales, **apagadas** por defecto, y solo con el consentimiento de mercadotecnia (`ApplicationUser.MarketingEmailsAcceptedAt`). | 9.7 |
| P6 | Agrupar alertas del admin | A lo más **una por tipo cada 60 minutos** (la `DedupKey` lleva el bloque de la hora). El correo va a **todos los usuarios con rol `Admin`**. | 9.3 |
| P7 | Pagos al QR fijo | **Fuera de alcance** mientras el webhook los marque `Ignored` (`kind: static`). Si un día se registran, M1 los cubre. | — |
| P8 | Librería | `Lib.Net.Http.WebPush` (MIT, VAPID, `aes128gcm`, funciona con `HttpClientFactory`). Antes de agregarla: revisar vulnerabilidades conocidas, licencia y que compile en Release (lección de ImageSharp). Alternativa: `WebPush` (web-push-csharp). | 9.1 |

## 3. Glosario

| En la UI | En el código | Qué es |
|---|---|---|
| Notificación (push) | `PushMessage`, `IPushSender` | Lo que aparece en el celular aunque la app esté cerrada. |
| Aviso | `Notification` (tabla `Notifications`) | Lo que queda guardado en el sitio (campana de la 5.4) y, si aplica, se manda por correo. |
| Alerta (admin) | `AdminAlert` | Aviso de operación para el admin, con historial en `/admin/alertas`. |
| Este dispositivo | `PushSubscription` | Un navegador o PWA suscrito, ligado a un usuario y a su sesión. |

## 4. Catálogo

Orden por impacto dentro de cada audiencia. Canales: **P** push, **S** aviso en el sitio (`Notifications`), **C**
correo. «Siempre» = no se puede apagar en las preferencias (sí con el permiso del sistema operativo).

### Vendedor

| # | Qué dice (ejemplo) | Quién lo recibe | Disparador | Canales | `tag` / `DedupKey` | Preferencia | URL | Subfase |
|---|---|---|---|---|---|---|---|---|
| M1 | «Recibiste $150.00» · «Venta #123 · Cobró Juan» | Quien cobró (dueño o vendedor adicional) y, si cobró un vendedor adicional, también el dueño (D3) | `PaymentRecorder`, cuando la venta pasa a `Paid` (resultado `Recorded`), junto a `ISaleNotifier` | P | `sale-{saleId}` | Cobros; el dueño además «Cobros de mis vendedores adicionales» | `/app/ventas/{id}` | 9.2 |
| M2 | Pago al QR fijo del puesto | — | Hoy `Ignored` | — | — | — | — | Fuera (P7) |
| M3 | «Tu cuenta bancaria ya está activa · Ya puedes cobrar» | Dueño | `BankAccountStatusSync` al pasar a `ACTIVE` (webhook o sondeo), junto a `IBankAccountActivationNotifier` | P S (C ya existe) | `bank:active:{bankAccountId}` | Siempre | `/app/cobrar` | 9.4 |
| M4 | «Tu cuenta bancaria tiene un problema · Revisa tu CLABE para seguir cobrando» | Dueño (y A9 al admin) | `BankAccountStatusSync` al pasar a `ERROR` | P S C | `bank:error:{bankAccountId}:{fecha}` | Siempre | `/app/cuenta-bancaria` | 9.4 |
| M5 | «Tu plan Pro vence hoy» / «Te quedan 2 días de gracia» / «Tu plan venció · Ya no puedes cobrar» | Dueño | `SubscriptionDailyJob` vía `INotificationService` (`SubscriptionDueToday`, `SubscriptionGrace`, `PlanExpired`, `PlanExpiredFollowUp`) | P (S C ya existen) | la `DedupKey` actual | Siempre | `SubscriptionPaths.ChoosePlanFor(...)` | 9.4 |
| M6 | «Recibimos tu pago · Tu plan Pro sigue hasta el 2 de enero» | Dueño | `SubscriptionCrediting` → `ISubscriptionPaymentNotifier` | P S (C ya existe) | `sub:paid:{subscriptionChargeId}` | Siempre | `/app/plan` | 9.4 |
| M7 | «El cobro por celular de $150.00 expiró sin pagarse» | Quien cobró (y el dueño si lo tiene encendido, como M1) | `SaleExpiration`, solo ventas con `Method = PushNotification` | P | `sale-{saleId}` | Cobros | `/app/ventas/{id}` | 9.5 |
| M8 | «Tu prueba termina en 3 días» / «Tus días de Pro terminan…» / «Tu plan vence en 3 días» | Dueño | `SubscriptionDailyJob` vía `INotificationService` (`TrialEnding`, `PlanDaysEnding`, `SubscriptionUpcoming`) | P (S C ya existen) | la `DedupKey` actual | Siempre | `SubscriptionPaths.ChoosePlanFor(...)` | 9.4 |
| M9 | «Llegaste al uso justo de tu plan este mes» | Dueño | `ChargeLimitAlerts` → `IChargeLimitNotifier.FairUseReachedAsync` (implementación real) | P S C | `fairuse:{yyyy-MM}` | Siempre | `/app/plan` | 9.5 |
| M10 | «Tu sesión se abrió en otro dispositivo · Si no fuiste tú, cambia tu contraseña» | El usuario, en el dispositivo **viejo** | `AppSignInManager.StartSessionAsync`, antes de borrar las suscripciones de la sesión anterior (P1) | P | `session-ended` | Siempre | `/Identity/Account/Login` | 9.5 |
| M11 | «Juan aceptó tu invitación y ya puede cobrar» / «La invitación de Juan vence mañana» | Dueño | `AccountRegistration.CreateSellerAsync` (después del commit); la de vencer, en el job diario | P S | `seller:joined:{memberId}` / `invite:expiring:{invitationId}` | Equipo | `/app/vendedores` | 9.5 |
| M12 | «Hoy cobraste $2,340.00 en 18 ventas» | Dueño (todo el negocio) y vendedor adicional (lo suyo), si lo encendieron | Job nuevo cada hora (`corte-del-dia`) | P | `cut:{yyyy-MM-dd}` | Corte del día (P4) | `/app/ventas/corte` | 9.7 |
| M13 | «Ganaste 30 días de Pro por invitar a María» | Dueño | `ReferralRewardNotifier` vía `INotificationService` (`ReferralRewardGranted`/`Pending`/`Skipped`) y `ProDaysGranted` del admin | P (S C ya existen) | la `DedupKey` actual | Resúmenes y premios | `/app/invita` | 9.4 |
| M14 | «Tu resumen de noviembre: cobraste $18,400.00» | Dueño | `MonthlySummaryNotifier` vía `INotificationService` (`MonthlySummary`) | P (S C ya existen) | `summary:{yyyy-MM}` | Resúmenes y premios | `/app/ventas` | 9.4 |
| M15 | Novedades del producto (`PlanChangeAnnouncement` y anuncios futuros) | Dueño con P5 | `INotificationService` | P (S C ya existen) | la `DedupKey` actual | Novedades (P5) | la del aviso | 9.7 |

**El vendedor adicional** solo recibe M1, M7, M10 y M12 (lo suyo). Igual que en la 8.6, nunca recibe avisos del plan,
de la cuenta bancaria ni del equipo del dueño, y ninguna URL lo lleva a pantallas del dueño.

### Admin

| # | Qué dice (ejemplo) | Disparador | Canales | Agrupación (P6) | URL | Subfase |
|---|---|---|---|---|---|---|
| A1 | «Pey rechazó la API key · Nadie puede cobrar» | `PeyClient.SendAsync` con 401/403 (`PaymentGatewayAuthenticationException`) → señal `IPeyHealthSignals.AuthenticationFailed()` | P C | `pey-auth:{yyyyMMddHH}` | `/admin/alertas` | 9.3 |
| A2 | «Webhooks con errores: 5 fallidos en 15 min» / «Sin webhooks en 3 h y hubo pagos por conciliación» / «Firmas inválidas: 10 en 15 min» | Job nuevo `vigilar-webhooks` (cada 15 min): `WebhookEvents` en `Failed`, pagos registrados por la conciliación (`PaymentReconciliationJob`) sin `WebhookEvent`, y un contador de firmas inválidas del endpoint | P C | `webhooks:{motivo}:{yyyyMMddHH}` | `/admin/webhooks` | 9.3 |
| A3 | «Pey no responde: 5 fallas en 10 min» | `PeyClient` al lanzar `PaymentGatewayUnavailableException` → contador en memoria con ventana | P C | `pey-down:{yyyyMMddHH}` | `/admin/alertas` | 9.3 |
| A4 | «Pago de $150.00 sin venta que le corresponda» | `PaymentRecorder` con resultado `Unmatched` (webhook y conciliación) | P C | `unmatched:{peyTransactionId}` (sin agrupar: cada pago importa) | `/admin/webhooks/{id}` o `/admin/transacciones` | 9.3 |
| A5 | «Falló el job conciliar-pagos» | Filtro global de Hangfire (`IApplyStateFilter`) al entrar a `FailedState` | P C | `job:{nombre}:{yyyyMMddHH}` | `/admin/alertas` | 9.3 |
| A7 | «Pago de suscripción: $299.00 · Tacos Don Pepe (Pro, 1 mes)» | `SubscriptionCrediting` (después de abonar) | P | `sub-paid:{subscriptionChargeId}` | `/admin/clientes/{id}` | 9.6 |
| A8 | «Nueva solicitud en la lista de espera» / «Nuevo vendedor registrado» | `WaitlistSignup.JoinAsync` / `AccountRegistration` (alta del dueño) | P | `waitlist:{id}` / `signup:{merchantId}` | `/admin/lista-de-espera` / `/admin/clientes/{id}` | 9.6 |
| A9 | «La cuenta bancaria de Tacos Don Pepe pasó a ERROR» | `BankAccountStatusSync` (el mismo evento que M4) | P | `bank-error:{bankAccountId}:{fecha}` | `/admin/clientes/{id}` | 9.4 |
| A10 | «Tacos Don Pepe llegó al uso justo (500 cobros en noviembre)» | `IChargeLimitNotifier.FairUseReachedAsync` (el mismo evento que M9) | P | `fairuse:{merchantId}:{yyyy-MM}` | `/admin/clientes/{id}` | 9.5 |
| A11 | «Hoy: 3 altas, 214 cobros ($31,200.00), $897.00 de suscripciones» | Job nuevo `resumen-admin` (21:00 México) | P | `admin-summary:{yyyy-MM-dd}` | `/admin/tablero` | 9.6 |
| A12 | «4 vendedores vencieron hoy sin renovar» | `SubscriptionDailyJob` (al terminar) | P | `expired-today:{yyyy-MM-dd}` | `/admin/clientes` (con el filtro de vencimiento) | 9.6 |

A1 a A5 son **críticas** (push + correo, D2; siempre). A7 a A12 son de **operación** (solo push; apagables por
categoría en `/admin/notificaciones`). La antigua A6 («pago encontrado por conciliación y no por webhook») quedó dentro
de A2.

## 5. Modelo de datos

### `PushSubscription` (nueva, en Domain)

*(9.1: va en `Domain/Notifications/Push`, como el resto de las entidades; la FK a `AspNetUsers` se configura en
Infrastructure. Con la sesión única, cada usuario tiene a lo más un dispositivo vigente: «Notificaciones» muestra «este
dispositivo», no una lista.)*

**No** es entidad de negocio ni lleva filtro de tenant: pertenece a un usuario (dueño, vendedor adicional o admin) y
siempre se consulta por `UserId`.

| Campo | Notas |
|---|---|
| `Id` | |
| `UserId` | `AspNetUsers.Id`. |
| `SessionId` | El `CurrentSessionId` con el que se suscribió (P1). |
| `Endpoint` | URL del servicio de push. **Índice único** (si el mismo navegador se vuelve a suscribir con otro usuario, se reasigna). Máx. 1,000. |
| `P256dh`, `Auth` | Llaves del navegador (base64url). |
| `DeviceLabel` | «Chrome en Android», derivado del `User-Agent`; solo para mostrarlo en la pantalla de preferencias. |
| `CreatedAt`, `LastSuccessAt`, `FailureCount` | Un 404/410 borra la fila; 5 fallas seguidas de otro tipo también. |

### `NotificationPreferences` (nueva, una por usuario)

| Campo | Default | Quién lo ve |
|---|---|---|
| `Payments` (M1, M7) | `true` | Dueño y vendedor adicional |
| `PaymentsBySellers` (M1/M7 de sus vendedores adicionales) | `true` (D3) | Dueño |
| `Team` (M11) | `true` | Dueño |
| `SummariesAndRewards` (M13, M14) | `true` | Dueño |
| `DailyCut` + `DailyCutHour` (M12) | `false`, 20 (P4) | Dueño y vendedor adicional |
| `ProductNews` (M15) | `false` (P5) | Dueño |
| `HideAmounts` (P2) | `false` | Dueño y vendedor adicional |
| `AdminOperations` (A7–A12) | `true` | Admin |

Sin fila = valores por defecto. Cuenta y plan (M3–M6, M8, M9), M10 y las críticas del admin no tienen interruptor.

### `AdminAlert` (nueva)

`Id`, `Type` (`AdminAlertType`), `Severity` (`Critical` | `Operation`), `DedupKey` (**única**; lleva el bloque de
tiempo de P6), `Title`, `Body`, `Url`, `CreatedAt`, `EmailSentAt`, `ResolvedAt`, `ResolvedByUserId`. Historial en
`/admin/alertas` con «Marcar como resuelta».

### `NotificationType` nuevos

`BankAccountActive`, `BankAccountError`, `SubscriptionPaid`, `SellerJoined`, `SellerInvitationExpiring`,
`FairUseReached`. M1, M7, M10 y M12 **no** crean renglón en `Notifications` (serían cientos al día y ya están en Ventas).

## 6. Arquitectura

### Envío

- `Application/Notifications/Push`: `IPushSender.EnqueueAsync(PushAudience, PushMessage)` y los records
  `PushMessage(Title, Body, Url, Tag)` y `PushAudience` (`Owner(merchantId)`, `Member(memberId)`,
  `User(userId)`, `Admins`).
- `Infrastructure/Notifications/Push`:
  - `PushQueue`: `Channel<PushJob>` acotado + `PushDispatcher` (`BackgroundService`). El webhook solo encola y
    sigue: no espera a FCM ni a Apple. Si el sitio se reinicia con mensajes en la cola, se pierden (aceptable: el
    pago y el aviso ya están guardados).
  - `PushAudienceResolver`: convierte la audiencia en suscripciones vigentes (`SessionId == CurrentSessionId`),
    aplicando preferencias. Para el vendedor adicional exige `MerchantMember.IsActive`.
    *(9.2: las preferencias y el vendedor activo se resuelven en cada notificador antes de encolar, porque el texto
    cambia por persona; se encola un `PushAudience.User` por destinatario y no existen `Owner` ni `Member`.
    «Cobros» y «Cobros de tus vendedores adicionales» son independientes.)*
  - `WebPushClient` (P8) con `HttpClientFactory`; 404/410 ⇒ borrar la suscripción; TTL de 1 hora para M1/M7 (un aviso
    de pago viejo ya no sirve) y de 24 horas para el resto; urgencia `high` en M1, M10 y A1–A5.
  - Nunca loguear el `Endpoint` completo ni las llaves (solo el host del servicio y el `Id`).
- `FakePushSender` en `Local133WebFactory` (`Factory.Push`: registra lo encolado, se limpia entre pruebas), igual que
  `FakePaymentGateway`. Ninguna prueba llama a un servicio de push real.

### Integración con lo que ya existe

- `NotificationService.NotifyAsync`: después de guardar (y del correo), si el tipo tiene push (tabla de la sección
  4), encola al dueño. Así M5, M8, M13, M14 y M15 salen **sin tocar** `SubscriptionDailyJob`, `MonthlySummaryNotifier`
  ni `ReferralRewarder`. Con `AlreadyExists` no se encola nada (idempotente).
- `PaymentRecorder`: junto a `ISaleNotifier.PaymentReceivedAsync`, un `IPaymentPushNotifier` con el mismo
  `try/catch` (nunca lanza). Con `Unmatched`, `IAdminAlerts` (A4).
- `BankAccountStatusSync.ApplyAsync`: en la transición a `ACTIVE` (M3) y a `ERROR` (M4 + A9).
- `SaleExpiration.ExpireDueAsync`: antes del `ExecuteUpdate`, leer los IDs de las ventas por celular que van a
  vencer (mismo filtro) y avisar después (M7). Las de QR no avisan.
- `AppSignInManager.StartSessionAsync`: con la sesión vieja, encolar M10 a sus suscripciones y luego borrarlas (P1).
  `SignOutAsync` y `SellerMemberActions` (desactivar) borran las de esa sesión.
- `ChargeLimitAlerts`: reemplazar `LoggingChargeLimitNotifier` por uno real (M9 + A10).

### Admin

- `IAdminAlerts.RaiseAsync(AdminAlertType, title, body, url, dedupKey)`: guarda `AdminAlert` (idempotente por la llave),
  encola push a `PushAudience.Admins` y, si es crítica, manda el correo a todos los usuarios con rol `Admin`.
- `IPeyHealthSignals` (singleton, en memoria): `PeyClient` reporta 401/403 y «no disponible» **sin tocar la base
  dentro del `HttpClient`**; un `BackgroundService` revisa los contadores y llama a `IAdminAlerts` (A1, A3).
- Hangfire: `JobFailureAlertFilter : IApplyStateFilter` registrado global en `JobsSetup` (A5).
- *(9.4, ajustes)*: las llaves de M3 y M4 van por el **id de Pey** de la cuenta (`bank:active:{PeyBankAccountId}`, `bank:error:{PeyBankAccountId}:{fecha}`), que cambia al reenviar la CLABE: la nueva activación vuelve a avisar. M3 también sale cuando Pey activa la cuenta en el alta (como el correo); M4 no, porque el vendedor ya ve el error. A9 (`Operation`) va solo por push con urgencia normal y sin interruptor hasta `AdminOperations` (9.6). El texto del push es el del aviso, recortado por oraciones (`NoticePush`), con tag `notice-{id}`.
- *(9.6, ajustes confirmados 2026-12-04)*: A7, A8, A11 y A12 son **informativas**: se guardan ya cerradas (sin quién las
  resolvió), con su chip «Informativas» en `/admin/alertas`, y no cuentan en «Sin resolver» ni en el tablero. A7 **no** sale
  con el abono manual del admin (6.2), y liga a la pestaña «Plan» del cliente. A12 cuenta lo que venció en las **últimas 24 h**
  (el plan puede vencer a cualquier hora y el job corre a las 9:00). A11 sale aunque no haya movimientos. Un solo interruptor
  `AdminOperations` para A7–A12 (y A9), en `PushAudience.Admins(Operations: true)`.
- *(9.3, ajustes)*: A4 sale de los **llamadores** de `PaymentRecorder` (el procesador del webhook, después de guardar el evento, y la
  conciliación), para que la URL lleve al webhook (`/admin/webhooks/{id}`) o a la venta (`/admin/transacciones/ventas/{id}`).
  Las firmas inválidas de A2 se cuentan en memoria (`IOperationSignals`, junto con A1 y A3) y las revisa el monitor, no
  `vigilar-webhooks`. «Sin webhooks y con pagos por conciliación» no necesita columna: sin ningún `WebhookEvent` en la ventana,
  todo `Payment` creado en ella llegó por la conciliación. `IAdminAlerts` guarda en su propio scope.
- Job `vigilar-webhooks` (`*/15 * * * *`, A2) y `resumen-admin` (`0 21 * * *`, A11), en `America/Mexico_City`.

### Endpoints y pantallas

- `GET /api/push/clave-publica` (clave VAPID pública), `POST /api/push/suscripciones` (alta o reasignación) y
  `DELETE /api/push/suscripciones` (por `Endpoint`, solo las propias). Autenticados por cookie, con antiforgery por
  encabezado. FluentValidation: `Endpoint` https y dentro del tamaño, llaves base64url.
- `POST /api/push/prueba`: «Enviar aviso de prueba» a este dispositivo (con rate limiting).
- `/app/notificaciones` (política `MerchantArea`, tarjeta «Notificaciones» en Más para dueño y vendedor adicional):
  estado del permiso, «Activar en este dispositivo», la lista de dispositivos suscritos, interruptores según el rol y
  «Enviar aviso de prueba».
- `/admin/notificaciones` (lo mismo para el admin) y `/admin/alertas` (historial).
- Pantalla de la venta: tarjeta de P3 después del primer cobro pagado.

### JavaScript

- `sw.js` (sigue en `/sw.js`, sin huella):
  - `push`: `showNotification(title, { body, icon, badge, tag, data: { url } })`. Siempre muestra algo
    (`userVisibleOnly`).
  - `notificationclick`: enfoca una ventana del sitio y navega a `data.url`, o abre una nueva. Solo URLs relativas.
  - `pushsubscriptionchange`: vuelve a suscribir. *(9.1: sin `POST`, porque el service worker no tiene token
    antiforgery; `push.js` la manda al servidor en la siguiente página.)*
- `wwwroot/js/push.js`: detecta soporte (`PushManager`), iOS sin instalar (`navigator.standalone`), pide el permiso con
  el toque, suscribe con la clave pública y sincroniza con el servidor. Mismo estilo que `pwa.js` (sin npm).
- Ícono `badge` monocromático de 96 px (nuevo, junto a los del bloque 1 de la PWA).

## 7. Configuración y secretos

| Clave | Dónde | Notas |
|---|---|---|
| `WebPush:PublicKey` | appsettings o user-secrets | Clave VAPID pública (se manda al navegador). |
| `WebPush:PrivateKey` | **user-secrets** / Key Vault | Nunca en appsettings. |
| `WebPush:Subject` | appsettings | `mailto:contacto@local133.com.mx`. |

- Llaves **distintas por ambiente**. Cambiarlas invalida todas las suscripciones: no se rotan sin un plan para volver a
  suscribir.
- Sin la llave privada el sitio arranca y solo deja de mandar push (se registra en el log una vez), como la API key de
  Pey.
- Las pruebas usan `FakePushSender` y no necesitan llaves.

## 8. Legal

- **Aviso de privacidad**: versión nueva en la 9.1. Se guarda un identificador del dispositivo (el `Endpoint` del
  servicio de push) y el tipo de navegador, para mandar avisos; se borra al cerrar sesión o desactivar las
  notificaciones.
- Términos: sin cambios (las notificaciones no cambian el servicio). M15 depende del consentimiento de mercadotecnia
  que ya existe.

## 9. Pruebas exigidas

Unitarias (corren en CI):

- Audiencia por rol y preferencia: el vendedor adicional nunca recibe M3–M6, M8, M9, M11 ni M13–M15; el dueño recibe M1
  de su vendedor adicional solo con `PaymentsBySellers`; `HideAmounts` quita el monto.
- Payload sin CLABE, sin celular completo, con URL relativa y dentro del tamaño.
- Agrupación de alertas (P6): la llave con el bloque de la hora.
- Ventana del contador de Pey (A3) y de webhooks (A2).

Integración (`[Trait("Category","SqlServer")]`, con `Local133WebFactory` y `FakePushSender`):

- Suscribir, reasignar y borrar; un usuario no borra la suscripción de otro; anónimo ⇒ 401.
- Webhook firmado de pago ⇒ push al vendedor adicional que cobró y al dueño; **nada a otro negocio**; webhook duplicado ⇒
  un solo push.
- `Unmatched` ⇒ `AdminAlert` + push a admins + correo.
- Login en otro dispositivo ⇒ M10 a la sesión vieja y sus suscripciones borradas; logout y desactivar las borran.
- `NotificationService` con un tipo con push encola al dueño; con `AlreadyExists` no.
- Cuenta bancaria a `ACTIVE` y a `ERROR`; cobro por celular vencido; uso justo.
- Filtro de Hangfire ⇒ A5.

Sin SQL Server (corren en CI): `WebPushClient` contra **WireMock** como servicio de push (201 ⇒ éxito, 410 ⇒ borrar,
429/5xx ⇒ falla contada).

Navegador (Playwright, 375/768/1280 px): `/app/notificaciones`, `/admin/notificaciones`, `/admin/alertas`, la tarjeta de
Más y la de P3; estados «sin soporte», «iOS sin instalar», «permiso negado», «activo». La entrega **real** (Android
Chrome y un iPhone con la PWA instalada) queda como verificación pendiente hasta probarla en un dispositivo.

## 10. Azure

- Llaves VAPID en Key Vault o App Settings: `WebPush__PublicKey`, `WebPush__PrivateKey`, `WebPush__Subject`.
- Salida HTTPS a los servicios de push (`fcm.googleapis.com`, `updates.push.services.mozilla.com`,
  `*.push.apple.com`). App Service la permite por defecto; revisarlo si se agrega VNet o NAT.
- La cola en memoria funciona con varias instancias (cada una manda lo suyo). Los contadores de A1/A3 son por
  instancia: con varias, la alerta tarda un poco más en dispararse (aceptable).
- `sw.js` sin caché de CDN (ya anotado para la PWA); al cambiar `sw.js` los navegadores toman la versión nueva solos.
- Jobs nuevos de Hangfire: `vigilar-webhooks`, `resumen-admin` y `corte-del-dia`.

## 11. Subfases (Fase 9 de `PLAN_DESARROLLO.md`)

Ordenadas por impacto. Cada una termina en algo demostrable.

| Subfase | Contenido | Depende de | Estimado |
|---|---|---|---|
| 9.1 Infraestructura | P1, P8. VAPID y configuración, `PushSubscription` + migración, `IPushSender` con cola y `WebPushClient`, endpoints, `sw.js` y `push.js`, `/app/notificaciones` con «Enviar aviso de prueba», tarjeta en Más, limpieza por sesión, `FakePushSender`, Aviso de privacidad. **Demostrable**: aviso de prueba en el celular. | — | ≈1 sem |
| 9.2 Pago recibido | M1. `NotificationPreferences` (Cobros, «de mis vendedores adicionales», Ocultar montos), P2 y P3. **Demostrable**: cobrar y recibir el aviso con el celular bloqueado. | 9.1 | ≈4 días |
| 9.3 Alertas críticas del admin | P6. `AdminAlert`, `IAdminAlerts`, `/admin/alertas`, `/admin/notificaciones`, correo a admins; A1, A2, A3, A4, A5 (`IPeyHealthSignals`, `vigilar-webhooks`, filtro de Hangfire). | 9.1 | ≈1.5 sem |
| 9.4 Cuenta y plan del vendedor | M3, M4 (+ A9), M5, M6, M8, M13, M14 y `ProDaysGranted`: push desde `NotificationService`, tipos nuevos, preferencia «Resúmenes y premios». | 9.2 (preferencias), 9.3 (A9) | ≈1 sem |
| 9.5 Cobro, seguridad y equipo | M7 (`SaleExpiration` con IDs), M9 + A10 (`IChargeLimitNotifier` real), M10, M11 (alta y por vencer). | 9.2, 9.3 | ≈4 días |
| 9.6 Operación del admin | A7, A8, A11 (`resumen-admin`), A12; preferencia `AdminOperations`. | 9.3 | ≈3 días |
| 9.7 Resúmenes y novedades del vendedor | P4, P5. M12 (`corte-del-dia`), M15. Cierre: `docs/claude/notificaciones.md` y link en `CLAUDE.md`. | 9.4 | ≈3 días |

Al terminar cada subfase: bitácora en `log_plan/fase-9.<N>-<slug>.md`, ✅ en el plan, `azure.md` actualizado y las
notas del área en `docs/claude/notificaciones.md` (nuevo desde la 9.1).

## 12. Por confirmar

- P1 a P8 (sección 2), antes de la subfase que las usa.
- Con soporte de Pey (ya en «Riesgos»): si hay webhook de rechazo o expiración del cobro por celular. Si existe, M7
  sale de ahí en lugar de esperar a `expirar-ventas`.
- La campana y `/app/avisos` (5.4) siguen pendientes: la Fase 9 no depende de ellas, pero M3, M4, M6, M9 y M11 dejan
  su renglón en `Notifications` para cuando existan.
