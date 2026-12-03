# Notificaciones push

Notas de implementación de la Fase 9 (diseño: [notificaciones_push_2026_12_02.md](../../actualizaciones/notificaciones_push_2026_12_02.md)). Léelas antes de tocar el push, el service worker o «Notificaciones», y actualízalas aquí si cambias algo de lo que describen. Hasta ahora: **9.1 Infraestructura** (2026-12-03).

## Envío

- **Web Push estándar** (Push API + VAPID) con `Lib.Net.Http.WebPush` 3.3.1 (MIT; en net10 sin BouncyCastle). Sin Firebase ni app nativa: el navegador elige su servicio (FCM, Mozilla, Apple, Microsoft).
- `Application/Notifications/Push`:
  - `IPushSender.EnqueueAsync(PushAudience, PushMessage)`: **solo encola y nunca lanza**. El push es esfuerzo extra: no puede tumbar el webhook, un job ni una petición.
  - `PushMessage(title, body, url, tag, urgency, timeToLive)`: valida tamaños (título 60, cuerpo 180, JSON ≤ 3 KB) y que la URL sea **relativa** (`/…`, nunca `//host`). El JSON que llega al service worker es `{title, body, url, tag}`; `urgency` (`High` ⇒ encabezado `Urgency: high`) y `timeToLive` (24 h por defecto) van al servicio de push. Payload mínimo: nunca CLABE ni datos del pagador; celular siempre con `PhoneNumber.Mask`.
  - `PushAudience`: `User(userId)` y `Device(userId, endpoint)`. Las de negocio y admin (`Owner`, `Member`, `Admins`) llegan con la 9.2 y la 9.3.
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

## API y pantalla

- `Controllers/PushApiController` (`/api/push`, política `PushSubscriber` = roles Merchant, Seller o Admin con el claim de sesión; antiforgery por el encabezado `RequestVerificationToken`, que es el nombre por defecto):
  - `GET clave-publica` → `{publicKey}`; 404 ProblemDetails sin llaves.
  - `POST suscripciones` (`{endpoint, keys:{p256dh, auth}}`, tope 4 KB) → `{deviceLabel}`; 400 si no pasa `SavePushSubscriptionCommandValidator` (https absoluto sin credenciales ≤ 1000; llaves base64url de largo exacto, se acepta y quita el relleno `=`).
  - `DELETE suscripciones` (`{endpoint}`) → 204 siempre; solo borra si es del usuario.
  - `POST prueba` (`{endpoint}`) → 202 y encola `Device` con `PushApiController.TestMessage`; 404 si el endpoint no es del usuario en su sesión vigente. Límite por usuario `aviso-de-prueba` (`Hosting/PushTestRateLimit`, `RateLimiting:PushTestPermitLimit`/`PushTestWindowSeconds`, 5 por minuto). Por eso `UseRateLimiter` va **después** de `UseAuthentication` en `Program.cs`.
- `/app/notificaciones` (`Areas/Merchant/Controllers/NotificationsController`, política `MerchantArea`: dueño y vendedor adicional) y su renglón «Notificaciones» en «Tu cuenta» de Más (`data-more-notifications`, ícono `notifications` de `Home/_MoreIcon`, después de «Contraseña y acceso»). Estados en el HTML con `[data-push-state]`, ocultos; `push.js` muestra uno: `unavailable` (sin llaves, lo decide el servidor), `checking`, `unsupported`, `ios-install` (iPhone/iPad sin instalar), `denied`, `off` (botón Activar), `on` (etiqueta, «Enviar aviso de prueba», «Desactivar»). La pantalla del admin llega en la 9.3.
- `Views/Shared/_PushSync.cshtml` (en `_MerchantLayout`): con llaves, un `<form hidden data-push-sync data-push-session>` con el token antiforgery y la huella de la sesión (16 hex del SHA-256 del id de sesión), y siempre `push.js`.

## JavaScript

- `wwwroot/js/push.js` (IIFE, sin npm):
  - **Resincroniza** en cada pantalla del vendedor: con permiso concedido y suscripción en el navegador, hace `POST suscripciones` solo si `localStorage['l133-push']` no es `huella|endpoint`. Así, al volver a entrar (sesión nueva, P1) el dispositivo se vuelve a registrar solo.
  - Activar: `Notification.requestPermission()` **directo en el toque** (Safari lo exige) → `GET clave-publica` → quita una suscripción vieja (otras llaves) → `pushManager.subscribe({userVisibleOnly: true, applicationServerKey})` → `POST`. Desactivar: `DELETE` y `unsubscribe()`. Prueba: `POST prueba`; con 404 se registra y reintenta una vez; con 429 avisa que espere.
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
- Integración (SQL Server): `Push/PushApiTests`, `PushSessionTests`, `PushDeliveryTests` (base `PushTestBase`: `NewBrowser()` y `SendAsync` con el token de `/app/notificaciones` en el encabezado).
- CI (sin SQL Server): `Push/WebPushTransportTests` (WireMock como servicio de push; descifra el `aes128gcm` como el navegador y revisa VAPID, `TTL` y `Urgency`), `Push/PushMessageTests`; unitarias `Notifications/PushSubscriptionTests` y `PushDeviceLabelTests`.
