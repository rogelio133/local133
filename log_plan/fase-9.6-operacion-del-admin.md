# Fase 9.6 — Operación del admin (A7, A8, A11, A12)

**Fecha:** 2026-12-04 · **Diseño:** [actualizaciones/notificaciones_push_2026_12_02.md](../actualizaciones/notificaciones_push_2026_12_02.md) (§4 Admin, §5, §6) · **Notas:** [docs/claude/notificaciones.md](../docs/claude/notificaciones.md) y [docs/claude/admin.md](../docs/claude/admin.md)

El admin se entera del negocio sin abrir el tablero: **pago de una suscripción** (A7), **solicitud en la lista de espera** y
**vendedor nuevo registrado** (A8), **resumen del día** a las 21:00 (A11) y **vendedores que vencieron sin renovar** (A12).
Salen solo por push y quedan en `/admin/alertas` como **informativas**. El interruptor «Avisos de operación» de
`/admin/notificaciones` apaga su push (y el de A9). **Demostrable**: registrar un vendedor ⇒ «Nuevo vendedor registrado» en
el chip «Informativas», con push a los admins.

Se hizo **antes que la 9.5** (la 9.6 solo depende de la 9.3). Cuando llegue la 9.5, A10 quedará cubierta por el mismo
interruptor.

**Decisiones confirmadas (2026-12-04):**
- A7, A8, A11 y A12 son **informativas**: se guardan ya cerradas (sin quién las resolvió), con la insignia «Informativa» y su
  chip; no cuentan en «Sin resolver» ni en el aviso del tablero. A9 sigue igual (pide acción).
- A7 **solo** con pagos que llegan por webhook o conciliación; el abono manual del admin (6.2) no avisa.

**Ajustes al diseño** (anotados en el diseño):
- A7 liga a la pestaña «Plan» del cliente (`/admin/clientes/{id}/plan`).
- A12 cuenta lo que venció en las **últimas 24 h** (`(now − 24 h, now]`): un plan vence a cualquier hora y el job corre a las
  9:00, así que «vencieron hoy» no sirve. Una alerta por día de México, con los 3 primeros nombres y «y N más».
- A11 sale aunque no haya movimientos («Sin altas, cobros ni pagos de suscripción.»): así se sabe que el job corrió.
- Un solo interruptor `AdminOperations` para A7–A12 (y A9), por `PushAudience.Admins(Operations: true)`.

## Qué se hizo

### Dominio y datos
- `AdminAlertType`: `SubscriptionPaid`, `WaitlistJoined`, `MerchantSignedUp`, `DailySummary`, `PlansExpired` (severidad
  `Operation`). `AdminAlertTypes.Informational`/`IsInformational`; `AdminAlert.Raise` las crea cerradas; `IsInformational`.
- `AdminAlertKeys`: `sub-paid:{cargo}`, `waitlist:{id}`, `signup:{merchantId}`, `admin-summary:{yyyy-MM-dd}`,
  `expired-today:{yyyy-MM-dd}`.
- `PlanStatus.ExpiresAt` (fin de la gracia o del último periodo) y `ExpiredBetween(desde, hasta)`.
- `NotificationPreferences.AdminOperations` (encendida); migración **`NotificationPreferencesAdminOperations`** con
  `defaultValue: true`.

### Envío y disparadores
- `PushAudience.Admins(Operations = false)`: `PushDelivery` se salta a los admins con `AdminOperations = false` cuando es de
  operación; `AdminAlerts` la usa para toda alerta `Operation`.
- `AdminAlertMessages`: textos de A7, A8 (dos), A11 y A12, más `CustomerUrl`/`CustomerPlanUrl`.
- `IAdminOperationAlerts` → `AdminOperationAlerts` (nunca lanza; lee en su propio scope):
  - A7 desde `SubscriptionCrediting.NotifyAsync`, salvo con `SubscriptionCredit.Manual`.
  - A8 desde `WaitlistSignup.JoinAsync` (solo altas nuevas) y `AccountRegistration.CreateMerchantAsync` (después del commit).
- A11: job nuevo `AdminDailySummaryJob` (`resumen-admin`, `0 21 * * *` México), registrado en DI y en `JobsSetup`.
- A12: `SubscriptionDailyJob.AlertExpiredAsync` al final de la corrida (con `try/catch`); `SubscriptionDailyRunResult.PlansExpired`.

### Web
- `/admin/alertas`: chip «Informativas» (`estado=informativas`); «Resueltas» ahora son solo las que cerró un admin; insignia
  «Informativa», ícono en `text-primary`, sin «Marcar como resuelta»; etiquetas e íconos de los tipos nuevos; texto de la
  cabecera.
- `/admin/notificaciones`: `AdminNotificationsViewModel`, formulario «Avisos de operación» (`data-admin-preferences`,
  `data-pref-admin-operations`) con la lista de lo que avisa y `POST /admin/notificaciones/preferencias` (antiforgery, toast).
- `/app/notificaciones` conserva `AdminOperations` al guardar.

## Pruebas

**Nuevas, sin SQL Server (CI):** `Subscriptions/PlanStatusExpiredTests` (7), llaves de la 9.6 en `Alerts/AdminAlertKeysTests`,
informativas y abiertas en `Alerts/AdminAlertTests` (7), `NotificationPreferencesTests` ajustada.

**Nuevas, de integración:** `Admin/AdminOperationAlertsTests` (9): A7 por webhook (texto, URL, sin correo, cerrada, push a
`Admins(Operations: true)`), repetido ⇒ una, abono manual ⇒ nada; A8 lista de espera (repetida no avisa, sin el correo en el
texto) y registro; A11 con el reloj congelado (excluye ayer y cargos sin pagar; segunda corrida ⇒ una) y sin movimientos; A12
con vencidos en 2 y 20 h (no los de hace 3 días, los dados de baja ni los vigentes) y sin vencidos. `AlertsPageTests` (+3):
chip «Informativas» y tablero, interruptor con toast y sin token ⇒ 400. `Push/AdminPushTests` (+1): el interruptor en
`PushDelivery` (operación no llega, críticas sí).

**Ajustadas:** como el helper `CreateMerchantAsync` pasa por `AccountRegistration`, cada vendedor creado en la preparación deja
su A8. `FakePushSender.SentWithoutSignups` quita ese push en `PushApiTests`, `PaymentPushTests`, `AccountAndPlanPushTests` y
`PaymentReconciliationJobTests`; `AdminAlertsTests` filtra informativas y pushes de operación. `AccountAndPlanPushTests`
ahora también espera el A7 del pago de la suscripción. Además se corrigió una prueba de la 9.3 que fallaba de :40 a :59
(`Con_la_misma_llave_no_se_repite…`: «+20 min» cruzaba de hora; ahora parte del inicio de la hora).

**Resultados:** unitarias 985/985, integración 1418/1418, portada 110/110. `has-pending-model-changes`: sin cambios.

## Revisión en navegador (Playwright)

**Arranque:** desde Bash con `ASPNETCORE_ENVIRONMENT=Development Jobs__Enabled=false Pey__ApiKey= Resend__ApiKey=`. No se llamó
a Pey. La migración `NotificationPreferencesAdminOperations` se aplicó sola al arrancar.

- **A8 real**: registro de `ops96@prueba.mx` en `/Identity/Account/Register` ⇒ «Nuevo vendedor registrado · Prueba Operación se
  registró; falta que dé de alta su cuenta bancaria.» con «Ver» a `/admin/clientes/87`.
- Para ver textos largos se sembraron en la base de desarrollo (sqlcmd) un **A11** («Resumen del 3 de diciembre») y un **A12**
  («4 vendedores vencieron sin renovar»), porque los jobs estaban apagados.
- **`/admin/alertas?estado=informativas`** (375, 768 y 1280 px): sin scroll horizontal, «Alertas» activa, chips «Sin resolver 0 ·
  Resueltas 2 · Informativas 3 · Todas 5» (en 375 se desplazan en su fila), insignia «Informativa», sin «Marcar como resuelta».
- **`/admin/notificaciones`** (375, 768 y 1280 px): interruptor encendido por defecto; apagarlo y guardar ⇒ toast «Guardamos tus
  preferencias de notificaciones.» y queda apagado; se volvió a encender. «Notificaciones» activa, sin scroll horizontal.
- Consola: sin errores ni advertencias.

**Usuarios de prueba:** se creó `ops96@prueba.mx` (dueño, contraseña `Prueba1234!`, sin confirmar el correo) para generar A8.
Se usó `admin1203@prueba.mx` (admin); su «Avisos de operación» quedó encendido.

**Al terminar:** se detuvo el sitio.

## Pendientes
- **Entrega real** del push de un aviso de operación (p. ej. el resumen de las 21:00) al celular de un admin.
- **`resumen-admin` en Hangfire real**: el job se probó llamándolo directo; falta verlo programado y corriendo a las 21:00.
