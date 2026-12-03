# Fase 9.3 — Alertas críticas del admin (A1–A5)

**Fecha:** 2026-12-03 · **Diseño:** [actualizaciones/notificaciones_push_2026_12_02.md](../actualizaciones/notificaciones_push_2026_12_02.md) (A1–A5, P6, §5 `AdminAlert`, §6 Admin) · **Notas:** [docs/claude/notificaciones.md](../docs/claude/notificaciones.md) y [docs/claude/admin.md](../docs/claude/admin.md)

El admin ya se entera sin entrar al tablero: **Pey rechazó la API key** (A1), **webhooks con errores, sin llegar o con firmas
inválidas** (A2), **Pey no responde** (A3), **pago sin venta** (A4) y **job de Hangfire fallido** (A5). Cada alerta queda en
`/admin/alertas`, sale por push a los dispositivos de los admins y por correo a todos los admins. **Demostrable**: 10 webhooks
con firma inválida y un pago sin venta generan dos alertas, con correo y push, y se resuelven desde la pantalla.

**Decisiones confirmadas (2026-12-03):**
- **P6**: una alerta por tipo cada hora (bloque UTC `yyyyMMddHH` en la `DedupKey`); A4 una por transacción. Correo a todos
  los usuarios con rol `Admin` y correo confirmado.
- **Umbrales** en `appsettings.json` (sección `AdminAlerts`), cambiables por App Settings sin pantalla, con los valores del
  diseño: Pey no disponible 5 en 10 min, firmas inválidas 10 en 15 min, `Failed` 5 en 15 min, sin webhooks 3 h.

**Ajustes al diseño** (anotados en el diseño):
- A4 sale de los **llamadores** de `PaymentRecorder` (procesador del webhook y conciliación), no del recorder: así la URL lleva
  al webhook o a la venta conciliada. El reproceso del admin pasa por el mismo procesador.
- Las firmas inválidas se cuentan en memoria y las revisa el monitor de A1/A3 (mismo proceso que el contador); el job
  `vigilar-webhooks` solo revisa la base.
- «Sin webhooks y con pagos por conciliación» sin columna nueva: sin ningún `WebhookEvent` en la ventana, todo `Payment`
  creado en ella llegó por la conciliación. Falso positivo posible: el reproceso manual de un webhook viejo sin otros webhooks
  en 3 h.
- `IAdminAlerts` guarda en su propio scope, para no guardar de rebote cambios a medias del `DbContext` de quien la llama.

## Qué se hizo

### Dominio y datos
- `Domain/Alerts`: `AdminAlert` (`Raise`, `MarkEmailSent`, `Resolve` idempotente; topes 60/180/300 y URL relativa),
  `AdminAlertType`, `AdminAlertSeverity`, `AdminAlertKeys` (P6) y `SlidingWindowCounter`.
- Migración **`AdminAlerts`**: `DedupKey` único e índice `(ResolvedAt, CreatedAt)`.

### Envío y disparadores
- `Application/Admin/Alerts`: `IAdminAlerts`, `AdminAlertMessages` (textos, URL y llave) e `IOperationSignals`.
- `Infrastructure/Admin/Alerts/AdminAlerts`: guarda (carrera del índice ⇒ `AlreadyExists`), push a `PushAudience.Admins`
  (nueva, resuelta en `PushDelivery` por `UserRoles`) y correo `AdminEmails` por admin. Nunca lanza.
- A1/A3: `PeyClient` reporta 401/403 y «no disponible» a `OperationSignals` (singleton en `AddPeyGateway`).
  `OperationSignalsCheck` + `OperationSignalsMonitor` (`BackgroundService`, cada 60 s) levantan las alertas.
- A2: firmas inválidas desde `PeyWebhooksController`; `WebhookWatchJob` (`vigilar-webhooks`, cada 15 min) para `Failed` y
  «sin webhooks».
- A4: `PeyWebhookProcessor` (después de guardar el evento) y `PaymentReconciliation`.
- A5: `Web/Jobs/JobFailureAlertFilter`, filtro global de Hangfire en `AddAppJobs`.

### Web
- `/admin/alertas`: chips «Sin resolver» (por defecto), «Resueltas» y «Todas» con conteo, páginas de 20, «Ver» y
  «Marcar como resuelta» (toast).
- `/admin/notificaciones`: tarjeta del dispositivo (parcial nuevo `Views/Shared/_PushDeviceCard`, ahora también en
  `/app/notificaciones`) y «Qué te avisamos». `_AdminLayout` incluye `_PushSync`; menú con «Alertas» y «Notificaciones».
- Aviso de prueba del admin (`PushApiController.AdminTestMessage`) con URL `/admin/notificaciones`.
- Tablero: aviso «Hay N alertas sin resolver».

## Pruebas

**Nuevas, sin SQL Server (corren en CI):**
- Unitarias `Alerts/AdminAlertTests` (17), `AdminAlertKeysTests` (5) y `SlidingWindowCounterTests` (6).
- `Pey/PeyHealthSignalsTests` (7, WireMock): 401/403 ⇒ autenticación; 503 tras reintentos y tiempo agotado ⇒ no disponible
  (una vez); 400/404 y sin API key ⇒ nada.
- `Hosting/JobFailureAlertFilterTests` (4): nombre del job desde `RecurringJobId` o la clase.

**Nuevas, de integración (SQL Server):**
- `Admin/AdminAlertsTests` (16): alerta + push a admins + correo a cada admin (no a vendedores); misma llave ⇒ una sola; la
  hora siguiente ⇒ otra; sin admins o con el correo caído se guarda sin correo; A3 desde la 5.ª falla y una vez por hora;
  A1 con un solo rechazo; fallas viejas no cuentan; 10 firmas inválidas (POST real) ⇒ A2; `vigilar-webhooks` con 5/4
  fallidos, viejos, «sin webhooks» con y sin webhook reciente; webhook sin venta ⇒ A4 con liga al webhook, y reintento,
  otra entrega y reproceso ⇒ una sola; pago con venta ⇒ nada; job fallido ⇒ A5.
- `Admin/AlertsPageTests` (9): acceso, chips y conteos, «Ver», resolver (quién, cuándo, toast, `volver` solo de la pantalla),
  sin token ⇒ 400, inexistente ⇒ 404, `/admin/notificaciones` y el aviso del tablero.
- `Push/AdminPushTests` (3): solo dispositivos de admins en su sesión vigente; aviso de prueba del admin.
- Ajustadas: `AdminMenuTests` (entradas nuevas), `PaymentReconciliationJobTests` (A4 con liga a la venta),
  `PaymentPushTests.Pago_sin_venta_no_avisa_al_vendedor` (ahora solo sale el push a los admins).

**Resultados:** unitarias 950/950, integración 1374/1374, portada 110/110. `has-pending-model-changes`: sin cambios.

## Revisión en navegador (Playwright)

**Arranque:** desde Bash con `ASPNETCORE_ENVIRONMENT=Development Jobs__Enabled=false Pey__ApiKey= Resend__ApiKey=`,
`Pey__WebhookSecret` de prueba y `AdminAlerts__MonitorIntervalSeconds=10`. No se llamó a Pey. Alertas generadas con 10 POST
con firma inválida y un `codi.qr.payment_received` firmado a mano sin venta. La migración se aplicó sola al arrancar.

- **`/admin/alertas`** (375, 768 y 1280 px): sin scroll horizontal, «Alertas» activa en el menú, chips con conteo (en 375 se
  desplazan dentro de su fila, como en la lista de espera). Las dos alertas aparecieron solas (la de firmas, a los 10 s, por el
  monitor). «Marcar como resuelta» ⇒ toast y conteos 1/1/2; en «Todas» se ve «Resuelta por …». «Ver» del pago sin venta lleva
  a `/admin/webhooks/25`.
- **`/admin/notificaciones`** (375, 768 y 1280 px): estados «Apagadas» y, con el permiso concedido, «Activas · Edge en
  Windows». **Aviso de prueba** ⇒ 202 y el servicio real de Microsoft (`*.notify.windows.com`) lo aceptó; el service worker pidió
  el badge.
- **Tablero**: «Hay 1 alerta sin resolver. Ver alertas».
- **`/app/notificaciones` del vendedor** (375 px, `notif92@prueba.mx`) igual que antes con el parcial nuevo; pestaña «Más».
- Correos de las alertas en `App_Data/emails` (8 admins de la base de desarrollo).
- Consola: sin errores ni advertencias.

**Usuarios de prueba:** no se crearon. Se usaron `admin1203@prueba.mx` (admin, de los ajustes 2026-12-03) y
`notif92@prueba.mx` (dueña, 9.2). La suscripción push del Edge de Playwright quedó reasignada a `notif92@prueba.mx` (se usó
primero con el admin).

**Al terminar:** se detuvo el sitio.

## Pendientes
- **A1 real**: ver la alerta con Pey respondiendo 401 (p. ej. en un ambiente con una API key revocada); no se provocó contra
  producción.
- **Push de una alerta en un celular**: Android con Chrome e iPhone con la PWA, con un admin suscrito.
- **A5 con Hangfire real**: el filtro se probó en partes (nombre del job y `NotifyFailedAsync`); falta ver un job que termine
  en `FailedState` dentro de Hangfire.
