# Fase 9.4 — Cuenta y plan del vendedor (M3–M6, M8, M13, M14 y A9)

**Fecha:** 2026-12-03 · **Diseño:** [actualizaciones/notificaciones_push_2026_12_02.md](../actualizaciones/notificaciones_push_2026_12_02.md) (§4 catálogo, §6 «Integración con lo que ya existe») · **Notas:** [docs/claude/notificaciones.md](../docs/claude/notificaciones.md)

Los avisos de la cuenta bancaria, del plan, de los resúmenes y de los premios ya llegan también por push al **dueño**.
Además hay tres avisos nuevos: la cuenta bancaria quedó activa (M3), la cuenta tiene un problema (M4, con correo y la alerta
A9 al admin) y recibimos el pago de la suscripción (M6). La preferencia «Resúmenes y premios» apaga el resumen mensual y los
premios; los avisos de cuenta y plan no se apagan. **Demostrable**: el admin regala días ⇒ aviso «Te regalamos 1 día de
Básico» con correo y push encolado al dueño.

**Decisiones** (sin propuestas P en esta subfase; anotadas en el diseño):
- Llaves de M3 y M4 por el **id de Pey** (`bank:active:{PeyBankAccountId}`, `bank:error:{PeyBankAccountId}:{yyyyMMdd}`): al
  reenviar la CLABE cambia el id y la nueva activación vuelve a avisar.
- M3 también sale cuando Pey activa la cuenta en el alta (como el correo de activación); M4 solo desde la consulta, el sondeo
  o el webhook.
- El correo de activación se queda igual (uno por vendedor); M3 no manda otro.
- A9 es de operación: solo push, urgencia normal, sin interruptor hasta la 9.6.
- `ProDaysGranted` y los premios de referidos van con «Resúmenes y premios» (como el diseño). `Welcome` y
  `PlanChangeAnnouncement` (M15, 9.7) no salen por push.

## Qué se hizo

### Dominio y datos
- `NotificationType`: `BankAccountActive`, `BankAccountError`, `SubscriptionPaid`.
- `NotificationPushPolicy` (`NoticePushCategory`: `None`, `Always`, `SummariesAndRewards`).
- `NotificationPreferences.SummariesAndRewards` (por defecto encendida); migración **`NotificationPreferencesSummaries`** con
  `defaultValue: true` para las filas que ya existían.
- `AdminAlertType.BankAccountError` (cae en `Operation`) y `AdminAlertKeys.BankAccountError`.

### Envío
- `NotificationService`: al crear un aviso, después del correo, encola el push al dueño según la política y sus preferencias
  (nunca lanza). Cubre M5, M8, M13, M14 y los días regalados sin tocar a quien llama.
- `NoticePush`: título y cuerpo del aviso recortados por oraciones, tag `notice-{id}`, urgencia normal.
- `BankAccountNotices` (`IBankAccountNotices`): M3, M4 (correo `MerchantEmails.BankAccountError`) y A9; lo llaman
  `BankAccountStatusSync` (transición de la cuenta) y `BankAccountRegistration` (activa en el alta).
- `SubscriptionPaymentNotifier` (antes `SubscriptionPaymentEmailNotifier`): correo de siempre + aviso M6.
- `AdminAlerts`: urgencia alta solo para las críticas.
- `INotificationPreferencesStore.SaveAsync` con `NotificationPreferenceChoices`.

### Web
- `/app/notificaciones`: «Resúmenes y premios» y la nota «Los avisos de tu cuenta bancaria y de tu plan siempre te llegan.»,
  solo para el dueño; si guarda el vendedor adicional, se conserva lo guardado.
- `/admin/notificaciones`: bloque «Avisos de operación»; `/admin/alertas`: etiqueta «Cuenta bancaria con error» (`bi-bank`).

## Pruebas

**Nuevas, sin SQL Server (CI):** `Notifications/NotificationPushPolicyTests` (18), A9 en `Alerts/AdminAlertKeysTests` (2),
`NotificationPreferencesTests` ajustada, `Push/NoticePushTests` (8).

**Nuevas, de integración:** `Push/AccountAndPlanPushTests` (13): push del plan al dueño una sola vez y nunca al vendedor
adicional; bienvenida sin push; resumen con la preferencia apagada solo en el sitio (el del plan sí sale); días regalados;
cuenta activa por consulta (una vez, sin segundo correo), por webhook y en el alta; cuenta con error ⇒ aviso, correo con la
CLABE enmascarada, push al dueño y A9 (operación, sin correo a admins, visible en `/admin/alertas`); reenvío de la CLABE ⇒
nueva activación; pago de la suscripción por webhook ⇒ aviso y push; la pantalla para el dueño y el vendedor adicional.

**Resultados:** unitarias 970/970, integración 1395/1395, portada 110/110. `has-pending-model-changes`: sin cambios.

## Revisión en navegador (Playwright)

**Arranque:** desde Bash con `ASPNETCORE_ENVIRONMENT=Development Jobs__Enabled=false Pey__ApiKey= Resend__ApiKey=`. No se llamó
a Pey. La migración se aplicó sola al arrancar.

- **`/app/notificaciones` del dueño** (`notif92@prueba.mx`; 375, 768 y 1280 px): sin scroll horizontal, «Más» activa,
  «Resúmenes y premios» encendida en la fila que ya existía (migración), la nota fija y el botón «Guardar» sin tapar por la
  barra inferior (706 px contra 740). Apagarla y guardar ⇒ toast y queda apagada; se volvió a encender.
- **`/app/notificaciones` del vendedor adicional** (`notif92.vendedor@prueba.mx`, 375 px): solo «Cobros» y «Ocultar montos».
- **`/admin/notificaciones`** (`admin1203@prueba.mx`; 375, 768 y 1280 px): bloque «Avisos de operación», «Notificaciones»
  activa en el menú, sin scroll horizontal; consola y recursos sin errores.
- **Demostración**: desde el admin, «Regalar días» (1 día) a `pago25@prueba.mx` ⇒ aviso 83 `ProDaysGranted`, correo en
  `App_Data/emails` y push `notice-83` resuelto por `PushDelivery` («no tiene suscripciones vigentes»: esa cuenta no tenía
  dispositivo). No se pudo suscribir el Edge con una cuenta con plan: las cuentas viejas con plan no usan la contraseña
  común, y `notif92@prueba.mx` no tiene suscripción (no se le pueden regalar días). La entrega por WNS ya se probó en la
  9.1 y la 9.3 por el mismo `PushDelivery`.
- Consola: sin errores ni advertencias.

**Usuarios de prueba:** no se crearon. Se usaron `notif92@prueba.mx` (dueña, 9.2; la suscripción push del Edge de Playwright
quedó reasignada a su vendedor adicional `notif92.vendedor@prueba.mx`), `admin1203@prueba.mx` (admin) y `pago25@prueba.mx`
(recibió **1 día de Básico** regalado, con su renglón de auditoría). Se intentó entrar con `pago25`, `plan56`, `pro59`,
`referido-58` e `historial28` con `Prueba1234!` y falló (sumó intentos fallidos sin bloquearlas).

**Al terminar:** se detuvo el sitio.

## Pendientes
- **Entrega real** de un aviso de cuenta o plan a un dispositivo suscrito (Android con Chrome y iPhone con la PWA).
- **M4 y A9 reales**: requieren una CLABE que Pey rechace (`ERROR`); no se provocó contra producción.
