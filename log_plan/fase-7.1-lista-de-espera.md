# Fase 7.1 — Lista de espera y registro por invitación

**Fecha:** 2026-11-29 · **Diseño:** [actualizaciones/lista_de_espera_2026_11_28.md](../actualizaciones/lista_de_espera_2026_11_28.md)

Ya no hay registro abierto: la gente se anota en `/lista-de-espera` del portal y solo crea cuenta quien recibe una
invitación del admin (de un solo uso, 7 días, ligada al correo). La portada solo cambia el texto y el destino de sus
botones.

## Decisiones confirmadas (2026-11-29)

- D1–D8 del diseño, tal como están: `/r/{código}` con el registro cerrado guarda el código y manda a la lista sin
  saltar la fila; la cuenta nace confirmada con el correo de la invitación; sin correo de «te anotaste»; misma
  respuesta para correos repetidos o con cuenta; el admin puede invitar a alguien que no se anotó.
- «Giro» es texto libre (≤ 60).
- El aviso de privacidad promete borrar a los 12 meses las entradas no invitadas o descartadas; el job queda pendiente.
- Una sola subfase.

## Qué se hizo

- **Dominio** (`Domain/Waitlist`): `WaitlistEntry` (`Create`, `CreateByAdmin` sin aviso aceptado,
  `MarkInvited`, `ReturnToPending`, `MarkRegistered`, `Discard`; una descartada se puede volver a invitar),
  `Invitation` (token de 32 bytes en base64url, solo se guarda su SHA-256; `IsUsable`, `Revoke`, `HasTokenShape`),
  `WaitlistEmail` y 4 `AuditAction` nuevas. Sin `MerchantId` de tenant ni filtro.
- **Base**: migración `WaitlistAndInvitations` (correo único, hash único y un índice único filtrado
  `IX_Invitations_WaitlistEntryId_Open`: una sola invitación abierta por entrada, así dos admins no dejan dos ligas
  vivas).
- **Servicios**: `IWaitlistSignup` (alta silenciosa, D6; atrapa el alta simultánea) e `IAdminWaitlistActions`
  (invitar/reenviar, invitar nuevo, revocar, descartar). Las acciones toman `UPDLOCK` de la entrada antes de tocar sus
  invitaciones, en el mismo orden que el alta de la cuenta; la revisión de «ya tiene cuenta» va antes del candado para
  no cruzarse con el renglón de `AspNetUsers` que bloquea un registro en curso. El correo sale después de guardar; si
  falla, la pantalla dice «usa Reenviar». Correo en `Infrastructure/Email/InvitationEmails` (vigencia en hora de México).
- **Candado** (`Registration:Mode`, `InviteOnly` por defecto en el código y en `appsettings.json`):
  - `AccountRegistration.CreateMerchantAsync(..., invitationToken)`: sin token ⇒ `InvitationRequired`, no vigente ⇒
    `InvitationInvalid`, otro correo ⇒ `InvitationEmailMismatch`. Dentro de la transacción: candado de la entrada,
    `ExecuteUpdate` condicional de `UsedAt` (si afecta 0 filas, rollback) y `MarkRegistered`. Con `Open` una
    invitación vigente del mismo correo también se consume. Sin código en el formulario se usa el de la entrada (si ya
    no existe, se ignora sin error).
  - `/invitacion/{token}` (`InvitationLinksController`) escribe `InvitationCookie` (`l133_inv`, lo que le queda a la
    invitación) y manda a Register; si no sirve, la vista «Tu invitación venció o ya se usó»
    (`/invitacion/no-disponible`).
  - Register: sin invitación ⇒ `/lista-de-espera` (con `?codigo=`); con invitación, correo fijo (`readonly`, y el
    servidor lo vuelve a fijar), cuenta confirmada e inicio de sesión directo (persistente, como el alta con proveedor).
    Si la invitación vence mientras llena el formulario ⇒ `/invitacion/no-disponible`.
  - ExternalLogin: sin cuenta ligada y sin invitación ⇒ cierra la sesión del proveedor y Login muestra «Para crear tu
    cuenta necesitas una invitación» con la liga (TempData `InvitationMessages.LoginNoticeKey`). Con invitación, el
    correo es el de la invitación y la cuenta nace confirmada aunque el proveedor mande otro.
  - `/r/{código}` con `InviteOnly` ⇒ `/lista-de-espera?codigo=…`.
  - Ligas «Crear cuenta» (home, barra y Login) con el parcial `_SignUpLink`; en la barra el texto corto «Lista de
    espera» (a 320 px el completo no cabe junto a «Entrar»).
- **Lista de espera** (`WaitlistController`, `/lista-de-espera` y `/lista-de-espera/listo`): nombre con
  `data-letters-only`, correo, giro opcional, código oculto, casilla del aviso y campo trampa
  (`.waitlist-trap`). Límite por IP del POST (`WaitlistRateLimit`, 5 cada 600 s, ventana deslizante); el 429 se pinta con
  `Views/Home/TooManyRequests` por `/error/429`.
- **Admin** (`/admin/lista-de-espera`, entrada «Lista de espera» con `bi-hourglass-split`): pestañas por estatus con
  conteo (pendientes por defecto, la más antigua primero), búsqueda, «Invitar a alguien nuevo», un solo modal de
  confirmación (`wwwroot/js/admin-confirm.js`) y PRG con TempData.
- **Portada**: `Landing:SignUpMode` (`Waitlist` por defecto). Los 7 botones dicen «Unirme a la lista de espera» y van a
  `{AppUrl}/lista-de-espera` (con `?codigo=` válido); en la barra de escritorio, «Unirme a la lista» (el completo se
  partía en dos renglones entre 992 y ~1100 px). Hero, «Cómo funciona» y cierre con «Estamos abriendo lugares poco a
  poco». Las páginas legales también siguen el modo.
- **Aviso de privacidad** `2026-11-29`: datos y finalidad de la lista, cookie `l133_inv` y borrado a los 12 meses. Los
  Términos no prometen registro abierto: no cambian.

- **Sin celular** (2026-11-30, a pedido del usuario): la lista de espera solo pide nombre, correo y giro opcional; se
  quitó `Phone` del dominio, del formulario, del admin y del aviso de privacidad, antes de publicar (la migración
  `WaitlistAndInvitations` se regeneró sin la columna).

## Pruebas

- Unitarias: `Waitlist/WaitlistEntryTests` e `InvitationTests` (24).
- Integración (`[SqlServer]`): `Waitlist/RegistrationLockTests`, `Waitlist/WaitlistSignupTests`,
  `Admin/AdminWaitlistTests` (39). `Local133WebFactory` pone `Registration:Mode=Open` y un límite por IP alto;
  `Factory.InviteOnly` es el mismo sitio con el registro cerrado y `Factory.WithSettings` arma otros. Helpers en
  `WebTestBase.Waitlist.cs` (`InviteAsync`, `TokenFromEmail`, `FollowInvitationAsync`).
- Portada: `LandingPageTests` y `LegalPagesTests` en los dos modos.
- Suite completa en verde: unitarias 844, portada 94, integración 1040 (con el ajuste de `AdminMenuTests`).
  `dotnet ef migrations has-pending-model-changes`: sin cambios.

## Revisión en navegador (Playwright)

- Portada (`Waitlist`) a 375, 768 (menú del celular), 992 y 1280 px: 7 botones a la lista con el código, sin scroll
  horizontal y consola limpia. Se corrigió el botón de la barra que se partía a 992 px.
- `/lista-de-espera` a 375 y 768 px: validación en cliente (nombre, correo y aviso), alta y «¡Listo!».
- `/invitacion/{token}` inexistente, `/invitacion/no-disponible`, Login y home con «Lista de espera» a 375 y 1280 px.
  Se acortó el botón de la barra del portal.

## Ajuste 2026-11-30 — «Invitar a alguien» en modal y avisos tipo toast

- `/admin/lista-de-espera`: la tarjeta «Invitar a alguien nuevo» pasa a un botón «Invitar a alguien» que abre el modal
  `#waitlist-new`, y el buscador ocupa todo el ancho.
- Los avisos de las acciones (éxito y error) salen como toast de Bootstrap. La mecánica es reutilizable en cualquier controlador
  (`TempData.NotifySuccess/NotifyError`, `Web/Notifications`, parcial `_Notifications` en `_Scripts`, `notifications.js`).
  El éxito se borra solo a los 5 s; los errores se quedan hasta cerrarlos.
- Pruebas: `AdminWaitlistTests` comprueba el toast (tipo, autohide y texto) y que se muestre una sola vez;
  `Hosting/NotificationExtensionsTests` cubre acumulación, consumo, valor corrupto y estilos (sin SQL Server, corre en CI).
- Playwright con el admin sembrado: modal, foco en Correo, validación en cliente sin POST, limpieza al reabrir,
  toast de éxito y de error, en 375, 768 y 1280 px. Esto cierra la parte de la lista de espera del pendiente
  «Revisión en navegador del admin».

## Pendientes

- **Revisión en navegador del admin y del alta con invitación**: no se pudo entrar con el admin sembrado (la
  contraseña está en user-secrets y no se leyó). Falta ver `/admin/lista-de-espera` (pestañas, modales, invitar a
  alguien nuevo) en los 3 tamaños, abrir la liga del `.html` de `App_Data/emails`, Register con el correo fijo y la
  sesión iniciada. Cubierto por las pruebas de integración.
- El aviso de Login «necesitas una invitación» solo aparece tras Google/Facebook: verlo en navegador requiere
  credenciales reales (pendiente de la 1.3). Cubierto por pruebas.
- La portada en modo `Open` no se revisó en navegador (el marcado es el de antes; cubierta por pruebas).
- Job de Hangfire que borre las entradas no invitadas o descartadas con más de 12 meses (lo promete el aviso).
- Producción: `ForwardedHeaders` debe dar la IP del cliente para el límite por IP, y `App:PublicBaseUrl` el dominio
  público para la liga del correo (ver `azure.md`).
