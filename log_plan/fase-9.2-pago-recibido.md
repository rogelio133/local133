# Fase 9.2 — Pago recibido (M1)

**Fecha:** 2026-12-03 · **Diseño:** [actualizaciones/notificaciones_push_2026_12_02.md](../actualizaciones/notificaciones_push_2026_12_02.md) (M1, P2, P3, §5 y §6) · **Notas:** [docs/claude/notificaciones.md](../docs/claude/notificaciones.md)

Primer aviso real sobre la tubería de la 9.1: **«Recibiste $150.00»** cuando una venta pasa a pagada, a quien cobró y,
si cobró un vendedor adicional, también al dueño («Venta 123 · Cobró Juan Pérez»). Con preferencias por usuario y la
tarjeta que ofrece activar las notificaciones en la venta pagada. **Demostrable**: cobrar y recibir el aviso en el
dispositivo (la entrega con el celular bloqueado queda pendiente; ver «Pendientes»).

Se pidió la 9.4, pero depende de la 9.2 (preferencias) y de la 9.3 (A9): el usuario decidió hacer **solo la 9.2**.

**Decisiones confirmadas (2026-12-03):**
- **P2**: el monto se ve en la pantalla bloqueada; «Ocultar montos» (apagado por defecto) lo cambia por «Recibiste un pago».
- **P3**: la tarjeta «¿Te avisamos cuando te paguen?» va en la venta pagada, nunca al entrar; si se acepta, se niega o se
  toca «Ahora no», ya no se ofrece ahí. Siempre queda «Notificaciones» en Más.

**Ajustes al diseño** (anotados en el diseño):
- Los destinatarios y sus preferencias se resuelven en `PaymentPushNotifier`, no en `PushDelivery`: el texto cambia por
  persona («Ocultar montos», «Cobró Juan»). Se encola un `PushAudience.User` por persona; no se agregaron `Owner` ni
  `Member` a `PushAudience`.
- «Cobros» y «Cobros de tus vendedores adicionales» son **independientes**: el dueño con «Cobros» apagado sigue
  recibiendo los de sus vendedores si ese interruptor está encendido.
- «Después del primer cobro» (P3) es por dispositivo y sin columna nueva: la tarjeta aparece en el estado pagado de
  cualquier venta mientras el dispositivo pueda recibirlas, el permiso esté sin pedir, no haya suscripción y no se haya
  descartado (`localStorage['l133-push-offer']`). Así sale por primera vez en el primer cobro pagado.
- `NotificationPreferences` solo lleva las columnas de la 9.2; cada subfase agrega las suyas.

## Qué se hizo

### Dominio y datos
- `Domain/Notifications/NotificationPreferences` (una fila por usuario, sin filtro de tenant; `Defaults(userId)` y
  `Update`): `Payments` (true), `PaymentsBySellers` (true), `HideAmounts` (false), `UpdatedAt`.
- `Domain/Notifications/PaymentPushRecipients.Resolve`: reglas de M1 (venta del dueño ⇒ dueño con «Cobros»; venta de un
  vendedor adicional ⇒ el vendedor si está activo y con «Cobros», y el dueño con «Cobros de tus vendedores adicionales»).
- Migración **`NotificationPreferences`**: `UserId` único con FK a `AspNetUsers` en cascada. Sin `HasDefaultValue` en los
  `bool`: EF omitiría el `false` al insertar y la base pondría `true`.

### Envío
- `Application/Notifications/Push/PaymentReceivedPush`: `IPaymentPushNotifier` y el texto (`C2` es-MX, «Venta {Folio}»,
  nombre del vendedor recortado a 60, URL `/app/ventas/{id}`, tag `sale-{id}`, urgencia alta, TTL 1 h).
- `Infrastructure/Notifications/Push/PaymentPushNotifier`: carga venta, dueño, miembro y preferencias sin filtro de tenant,
  aplica las reglas y encola; nunca lanza.
- `PaymentRecorder`: lo llama después de SignalR, **solo al pasar a pagada** (`previousStatus != Paid`), con su propio
  `try/catch`. Cubre webhook, conciliación y reproceso del admin. Duplicados, pagos adicionales, `Ignored` y `Unmatched`
  no avisan; una venta vencida o cancelada que recibe pago sí. El monto del aviso es el del pago.
- `Application/Notifications/INotificationPreferencesStore` + `Infrastructure/Notifications/NotificationPreferencesStore`
  (sin fila ⇒ valores por defecto; upsert con reintento por carrera).

### Web
- `/app/notificaciones`: tarjeta «Qué te avisamos» (`data-push-preferences`) con `form-switch` de Bootstrap (primer uso en
  el sitio): «Cobros», «Cobros de tus vendedores adicionales» (solo el dueño con algún vendedor adicional, también
  desactivado) y «Ocultar montos». `POST /app/notificaciones/preferencias` con antiforgery y toast; si el interruptor de
  vendedores no se muestra, se conserva lo guardado. Se ve aunque el push esté apagado o sin llaves.
- Pantalla de la venta (`Charge/Sale.cshtml`): bloque `[data-paid-only]` con la tarjeta `[data-push-offer]` (solo con
  llaves VAPID).
- `push.js`: `enable()` ya no depende de la pantalla «Notificaciones»; maneja la tarjeta (elegibilidad, «Avisarme» ⇒ pide
  el permiso en el toque y suscribe; «Ahora no» o cualquier respuesta ⇒ `l133-push-offer = done`).

## Pruebas

**Nuevas, sin SQL Server (corren en CI):**
- Unitarias: `Notifications/NotificationPreferencesTests` (3) y `PaymentPushRecipientsTests` (10).
- `Push/PaymentReceivedPushTests` (4): monto `$1,234.50`, ocultar monto en todo el JSON, «Cobró» solo para el dueño,
  nombre largo recortado dentro de los topes.

**Nuevas, de integración (SQL Server):** `Push/PaymentPushTests` (16):
- webhook QR y por celular ⇒ un push con monto, venta, URL, tag, urgencia y TTL; el monto es el del pago;
- venta de un vendedor adicional ⇒ al vendedor y al dueño («Cobró Juan Pérez»), nada a otro negocio;
- «Cobros de tus vendedores adicionales» apagado, vendedor desactivado, «Cobros» apagado, «Ocultar montos»;
- webhook duplicado, misma transacción con otro id y pago adicional ⇒ un solo push; pago sin venta ⇒ ninguno;
- preferencias: dueño sin vendedores (sin el interruptor), dueño con vendedores guarda las tres, el vendedor adicional no
  cambia `PaymentsBySellers`, sin antiforgery ⇒ 400, anónimo ⇒ login;
- la venta pagada trae la tarjeta P3.
- `PaymentReconciliationJobTests`: la conciliación también encola «Recibiste $150.00».

**Resultados:** unitarias 922/922, integración 1335/1335, portada 110/110. `has-pending-model-changes`: sin cambios.

## Revisión en navegador (Playwright)

**Arranque:** desde Bash con `ASPNETCORE_ENVIRONMENT=Development Jobs__Enabled=false Pey__ApiKey= Resend__ApiKey=` (y
`Registration__Mode=Open` para registrar al dueño). No se llamó a Pey: la venta pagada es el cobro simulado
(`/app/cobrar/demo?segundos=1`, `Demo:SimulatedSale` de Development), que usa la misma vista.

- **`/app/notificaciones` del dueño** (375, 768 y 1280 px): sin scroll horizontal, pestaña «Más» activa, la tarjeta queda
  arriba de la barra inferior. Sin vendedores: «Cobros» y «Ocultar montos»; con un vendedor adicional aparece el tercer
  interruptor. Guardar ⇒ toast «Guardamos tus preferencias de notificaciones.» y los valores se conservan.
- **`/app/notificaciones` del vendedor adicional** (375 px): sin el interruptor de vendedores, barra Cobrar · Ventas · Más.
- **Tarjeta P3** (375, 768 y 1280 px): aparece al pasar a «Pago recibido», entre el recibo y «Nuevo cobro». «Ahora no» la
  oculta y no vuelve al recargar. «Avisarme» con el permiso concedido suscribió el dispositivo (toast «Listo: activamos…»)
  y la cerró.
- Consola: solo el error ya conocido de `sale-qr.js` (`navigator.vibrate` bloqueado por Chrome sin un toque previo, al
  simular el pago); nada de esta subfase.

**Usuarios de prueba creados** (contraseña `Prueba1234!`, quedan en la base de desarrollo):
- `notif92@prueba.mx` — dueña, registrada y confirmada con el correo de `App_Data/emails`; con una suscripción push del
  Chromium de Playwright (se borra en su siguiente inicio de sesión) y preferencias «Ocultar montos».
- `notif92.vendedor@prueba.mx` — vendedor adicional «Beto Cajero» de `notif92@prueba.mx`, dado de alta con la invitación.

**Nota:** `push.dueno@prueba.mx` (9.1) y `mas1202@prueba.mx` ya no entran con `Prueba1234!`; no se tocaron.

**Al terminar:** se detuvo el sitio.

## Pendientes
- **Entrega real de «pago recibido»** con un cobro real ($0.01, con confirmación) y el celular bloqueado: Android con
  Chrome y un iPhone con la PWA instalada. Revisar el texto con y sin «Ocultar montos» y que el clic abra el detalle de la
  venta (también para el vendedor adicional).
