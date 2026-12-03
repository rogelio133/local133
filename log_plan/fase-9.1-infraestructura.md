# Fase 9.1 — Infraestructura de notificaciones push

**Fecha:** 2026-12-03 · **Diseño:** [actualizaciones/notificaciones_push_2026_12_02.md](../actualizaciones/notificaciones_push_2026_12_02.md) (§5 a §11) · **Notas:** [docs/claude/notificaciones.md](../docs/claude/notificaciones.md)

Primera subfase de la Fase 9. Deja lista la tubería de Web Push (VAPID) para que la 9.2 a la 9.7 solo agreguen
disparadores. Hasta ahora el sitio no mandaba nada al dispositivo: `sw.js` solo hacía el offline y no había suscripciones.
**Demostrable**: activar las notificaciones en «Notificaciones» y recibir el aviso de prueba (hecho en Edge con el servicio
de push real de Microsoft, ver «Revisión en navegador»).

**Decisiones confirmadas (2026-12-02):**
- **P1**: la suscripción va ligada al usuario **y a su sesión**; solo recibe la de la sesión vigente.
- **P8**: `Lib.Net.Http.WebPush` 3.3.1 (MIT). En net10 usa el destino `net6.0`: solo depende de
  `Lib.Net.Http.EncryptedContentEncoding`, sin BouncyCastle; `dotnet list package --vulnerable --include-transitive` sin
  hallazgos; compila en Release.
- Aviso de privacidad en una **versión nueva con fecha**: `2026-12-03`.

**Ajustes al diseño** (anotados en el diseño):
- `PushSubscription` va en **Domain** (`Domain/Notifications/Push`), como el resto de las entidades, y la FK a
  `AspNetUsers` se configura en Infrastructure.
- Con la sesión única hay a lo más un dispositivo vigente por usuario: la pantalla muestra «este dispositivo», no una lista.
- `pushsubscriptionchange` solo vuelve a suscribir (el service worker no tiene token antiforgery); `push.js` la manda al
  servidor en la siguiente página.
- Los endpoints usan la política nueva `PushSubscriber` (Merchant, Seller o Admin): la 9.3 solo agrega la pantalla del
  admin. Las audiencias `Owner`, `Member` y `Admins` llegan con la 9.2 y la 9.3.

## Qué se hizo

### Dominio, datos y envío
- `Domain/Notifications/Push`: `PushSubscription` (`Create`, `Reassign`, `MarkSuccess` y `MarkFailure` con 5 fallas
  seguidas) y `PushDeviceLabel.FromUserAgent` («Chrome en Android»).
- Migración **`PushSubscriptions`**: `Endpoint` es `varchar(1000)` y único, las llaves son `varchar`, hay un índice
  `(UserId, SessionId)` y la FK a `AspNetUsers` borra en cascada. La tabla no lleva filtro de tenant.
- `Application/Notifications/Push`:
  - `PushMessage`: valida tamaños y que la URL sea relativa, y arma el JSON `{title, body, url, tag}` (≤ 3 KB);
  - `PushAudience` (`User` y `Device`);
  - `IPushSender`;
  - `SavePushSubscriptionCommand` con su validador e `IPushSubscriptions`.
- `Infrastructure/Notifications/Push` (`AddWebPush`):
  - `WebPushOptions` (sección `WebPush`);
  - `QueuedPushSender` (sin llaves, una advertencia por proceso) → `PushQueue` (`Channel` acotado) → `PushDispatcher`
    (`BackgroundService`) → `PushDelivery`, que solo envía a la sesión vigente y aplica 404/410 ⇒ borrar y falla ⇒
    contar;
  - `LibWebPushTransport`: VAPID `vapid`, `aes128gcm`, sin reintentos y timeout de 10 s;
  - `PushSubscriptions`: upsert por `Endpoint` y baja solo de las propias.

  En el log van solo el `Id` y el host del endpoint.
- Sesión (P1):
  - `AppSignInManager.StartSessionAsync` borra todas las suscripciones del usuario (ahí se encolará M10 en la 9.5);
  - `SignOutAsync` borra las de esa sesión;
  - `SellerMemberActions.DeactivateAsync` borra las del vendedor adicional.

### Web
- `PushApiController` (`/api/push`):
  - `GET clave-publica`;
  - `POST` y `DELETE suscripciones`;
  - `POST prueba`, con el límite por usuario `aviso-de-prueba` (`Hosting/PushTestRateLimit`, 5 por minuto).

  Antiforgery por el encabezado `RequestVerificationToken`. `UseRateLimiter` pasó **después** de `UseAuthentication`
  para que el límite vea al usuario (el de la lista de espera sigue por IP).
- `/app/notificaciones` (`NotificationsController`, política `MerchantArea`):
  - estados `unavailable`, `checking`, `unsupported`, `ios-install`, `denied`, `off` y `on`;
  - en `on`: la etiqueta del dispositivo, «Enviar aviso de prueba» y «Desactivar».
- Tarjeta **«Notificaciones»** en Más, para el dueño y el vendedor adicional. Usa `bi-bell`, el color ámbar de
  `$more-card-colors` y «Notifica&shy;ciones», que a 375 px no cabía en una línea.
- `Views/Shared/_PushSync.cshtml` en `_MerchantLayout` lleva el token y la huella de la sesión, y carga `push.js`.
- `wwwroot/js/push.js`:
  - resincroniza al cargar (marca en `localStorage` con la huella de la sesión);
  - Activar pide el permiso en el toque;
  - Desactivar y la prueba (con 404 vuelve a registrar el dispositivo y reintenta; con 429 avisa).
- `wwwroot/sw.js`: `push`, `notificationclick` (solo URLs relativas) y `pushsubscriptionchange`.
- Badge `img/push-badge-96.png`: el toldo blanco sobre transparente, generado por `tools/brand-assets.ps1` (`New-Badge`).
  Al correr el script, los demás íconos salieron idénticos.
- `appsettings.json`: `WebPush:Subject` y `RateLimiting:PushTest*`. Las llaves de desarrollo se generaron con `openssl`
  y quedaron en user-secrets (`WebPush:PublicKey` y `WebPush:PrivateKey`).

### Aviso de privacidad (portada)
- Versión **`2026-12-03`** (`LegalDocuments.CurrentPrivacyNoticeVersion`). Los Términos no cambian. El texto nuevo
  cubre:
  - el identificador del dispositivo y el tipo de navegador;
  - la finalidad «solo si las activas»;
  - los servicios de notificaciones del navegador (Google, Mozilla, Apple o Microsoft);
  - cómo desactivarlas;
  - cuándo se borra el identificador.

### Docs
- Nuevo `docs/claude/notificaciones.md`, con link en `CLAUDE.md` (también en el stack, el comando de user-secrets y los
  dobles de prueba).
- Se actualizaron `docs/claude/vendedor.md` (Más y PWA), `identity.md` (sesión), `infraestructura.md` (badge), `azure.md`
  y el diseño (P1 y P8 confirmadas, más los ajustes).

## Pruebas

**Nuevas, sin SQL Server (corren en CI):**
- `Push/WebPushTransportTests` (9 casos) usa WireMock como servicio de push:
  - el «navegador» de la prueba **descifra** el `aes128gcm` y lee el JSON exacto;
  - revisa VAPID (`vapid t=…, k=…`), `TTL` y `Urgency: high`;
  - sin urgencia no manda el encabezado (normal es el valor por defecto);
  - 404/410 ⇒ `Gone`; 400/403/429/500/503 ⇒ `Failed`, sin reintento.
- `Push/PushMessageTests` (22 casos): URLs relativas, tamaños, JSON, endpoint y llaves base64url.
- Unitarias: `Notifications/PushSubscriptionTests` (6) y `PushDeviceLabelTests` (11).
- `Identity/MerchantAuthorizationTests`: `NotificationsController` entra en la lista del vendedor adicional.

**Nuevas, de integración (SQL Server):**
- `Push/PushApiTests` (20 casos):
  - clave pública con y sin llaves;
  - anónimo ⇒ 401;
  - alta ligada a la sesión, sin duplicados y reasignada a otro usuario;
  - sin token ⇒ 400, suscripción inválida ⇒ 400 ProblemDetails, relleno `=` aceptado;
  - la baja solo borra la propia;
  - el aviso de prueba va solo a este dispositivo; uno ajeno da 404 y el límite responde 429;
  - el admin también se suscribe.
- `Push/PushSessionTests` (4): entrar en otro dispositivo, cerrar sesión y desactivar al vendedor adicional borran sus
  dispositivos; los de otro usuario quedan.
- `Push/PushDeliveryTests` (6): solo la sesión vigente, `Device` solo del usuario, `Gone` borra, 5 fallas borran (un
  éxito reinicia la cuenta) y una excepción cuenta como falla sin propagarse.
- `Home/PwaTests`: `sw.js` trae los tres handlers y el badge responde 200.
- `MoreTests` y `SellerExperienceTests`: la tarjeta «Notificaciones» aparece para el dueño y para el vendedor adicional.

**Portada:** `LegalPagesTests.El_aviso_de_privacidad_explica_las_notificaciones_en_el_dispositivo`.

**Resultados:**
- Unitarias: 909/909. Integración: 1301/1301. Portada: 110/110.
- `dotnet build -c Release` sin advertencias.
- `has-pending-model-changes`: sin cambios.
- En la primera corrida falló una vez `SalesExportTests.Respeta_los_filtros_de_la_lista` y en la segunda pasó. No toca
  nada de esta subfase (parece sensible a la hora, ~00:00 de México).

## Revisión en navegador (Playwright)

**Arranque:** `ASPNETCORE_ENVIRONMENT=Development Jobs__Enabled=false Pey__ApiKey= Resend__ApiKey= Registration__Mode=Open`,
desde Bash, con las llaves VAPID de desarrollo en user-secrets. Se usó Edge del MCP con un dueño nuevo,
`push.dueno@prueba.mx`, confirmado con el correo de `App_Data/emails`. No se llamó a Pey.

- **Más** (375, 768 y 1280 px): sin scroll horizontal. «Notificaciones» se salía 20 px a 375 px; se corrigió con
  `&shy;` y ya ningún título se desborda.
- **`/app/notificaciones`** (375, 768 y 1280 px): pestaña «Más» activa, sin scroll horizontal y la tarjeta queda arriba
  de la barra inferior.
  - «Activar» con el permiso concedido: `GET clave-publica` 200 y `POST suscripciones` 200, «Edge en Windows», toast.
  - «Enviar aviso de prueba»: 202. **El servicio de push real de Microsoft (WNS) aceptó el mensaje** (`LastSuccessAt`
    se guardó), y el service worker **mostró** «Local133 · Así te avisaremos cuando te paguen.» con `tag` `prueba`.
  - «Desactivar»: `DELETE` 204, la suscripción del navegador quitada y el estado `off`.
  - Estados emulados con un script antes de la carga: `denied`, `unsupported` (sin `PushManager`) e `ios-install` (UA de
    iPhone). Se tomó captura de `denied` e `ios-install`.
- **Resincronización (P1):** al cerrar sesión y volver a entrar, el servidor ya no tenía el dispositivo. La primera
  pantalla lo volvió a registrar con un solo `POST`, y la siguiente no repitió.
- **`push` del service worker** (evento sintético): un payload válido se muestra; uno ilegible sale como «Tienes un aviso
  nuevo.»; una URL `//otro.example` termina en `/app`. Lleva el ícono y el badge.
- Consola sin errores ni advertencias en todo el recorrido.

**Corregido en la revisión:**
1. **`sw.js` no evaluaba**: el heredoc con que se agregó el código se comió una diagonal invertida (`'\'` en lugar de
   `'\\'`). El navegador se quedaba con el service worker anterior, sin push. Se corrigió, se verificó con
   `node --check` (también `push.js`) y se agregó la prueba de los handlers en `PwaTests`.
2. El título de la tarjeta de Más.

**No revisado en navegador:** la tarjeta de Más con la sesión de un vendedor adicional (en dev hace falta una invitación;
la cubren `SellerExperienceTests`) y el estado `unavailable` sin llaves (lo cubre `PushApiTests`).

**Al terminar:** se detuvo el sitio. Quedan en la base de desarrollo el usuario `push.dueno@prueba.mx` y su negocio, sin
suscripción.

## Pendientes
- **Entrega real en dispositivos**: Android con Chrome (FCM) y un iPhone con la PWA instalada (iOS 16.4+, Apple). Revisar
  la pantalla bloqueada, el badge y el clic que abre `/app/notificaciones`. En escritorio ya se probó con Edge (WNS).
- **Revisión legal** del Aviso de privacidad `2026-12-03`.
- **Producción**: generar llaves VAPID propias (`WebPush__PublicKey` y `WebPush__PrivateKey`, ver `azure.md`) y publicar
  la portada y el portal desde el mismo commit (versión legal compartida).
