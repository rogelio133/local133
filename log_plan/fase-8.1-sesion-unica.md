# Fase 8.1 — Sesión única

**Fecha:** 2026-12-01 · **Diseño:** [actualizaciones/vendedores_adicionales_2026_12_01.md](../actualizaciones/vendedores_adicionales_2026_12_01.md#4-sesión-única-todos-los-usuarios) (§4, decisión D6)

Ningún usuario (vendedor, admin y, desde la 8.2, vendedor adicional) puede tener sesión en dos dispositivos a la vez:
**la sesión nueva cierra la anterior**, y el dispositivo viejo ve «Tu sesión se abrió en otro dispositivo.». No se usa
el `SecurityStamp`, que invalidaría las ligas de confirmación y de recuperación pendientes y solo surte efecto cada
30 min. En su lugar, un id de sesión propio se valida en cada petición.

## Qué se hizo

- **Dato**: `ApplicationUser.CurrentSessionId` (`Guid?`, migración `SingleSession`, sin índice: se consulta por PK) y
  el claim `local133:sid` (`AppClaimTypes.SessionId`).
- **`Web/Identity/AppSignInManager`** (`AddSignInManager<AppSignInManager>()`):
  - `SignInWithClaimsAsync` es el embudo de todos los inicios de sesión: contraseña, Google/Facebook, alta y
    confirmación de correo. Genera un `Guid`, lo guarda con `ExecuteUpdate` (sin `UserManager.UpdateAsync`, que rotaría
    el `ConcurrencyStamp`), agrega el claim y manda `SessionEnded` al grupo SignalR de la sesión anterior. Si SignalR
    falla, solo queda en el log.
  - `RefreshSignInAsync` conserva el `sid` de la cookie (cambio de contraseña o de correo, «Mi información»).
  - `SignOutAsync` limpia `CurrentSessionId` solo si sigue siendo el de la cookie.
- **Validación por petición** (`Web/Identity/SingleSession.ValidateAsync`, encadenada en `ConfigureApplicationCookie`
  antes del `SecurityStampValidator`): sin claim, sin sesión vigente o con otra sesión ⇒ `RejectPrincipal` +
  `SignOutAsync`. Solo el caso «hay otra sesión» marca la petición para el aviso:
  - en las vistas, `RedirectOrStatus` agrega `?sesion=otro-dispositivo` a la liga del login;
  - en `/api` y `/hubs`, el 401 lleva `X-Session-Ended: 1`.
- `SecurityStampValidatorOptions.OnRefreshingPrincipal = SingleSession.KeepSessionId`: copia el `sid` al principal que
  regenera el validador.
- **Login**: alerta `#session-ended` (`alert-info`, ícono de teléfono) con `?sesion=otro-dispositivo`.
- **SignalR**: `SalesHub` mete cada conexión también en `session-{sid:N}`, y `SessionEnded` llega a ese grupo.
  `sale-qr.js` lleva al login con el aviso (`data-session-ended-url`, con `returnUrl` a la venta). El polling hace lo
  mismo con un 401 que traiga `X-Session-Ended`.

### Ajustes respecto al diseño (anotados en §4)

- El hub no vuelve a consultar el `sid` al conectar, porque la cookie ya se valida en cada petición del hub
  (negociación, conexión y cada long poll).
- No se agregó una conexión SignalR al layout del vendedor. La única pantalla con conexión viva es la del QR, y las
  demás caen al login con el aviso en su siguiente petición.
- La validación consulta la base sin caché: es una consulta por PK en cada petición autenticada.

## Aviso para el despliegue

Las cookies emitidas antes de la 8.1 no traen `local133:sid`, así que **todos los usuarios vuelven a iniciar sesión una
vez** después de publicar (sin el aviso de «otro dispositivo»). Detalle en `azure.md` (Fase 8.1).

## Pruebas

- Integración nueva: `Identity/SingleSessionTests` (7):
  - un login en otro cliente saca al primero (vistas al login con el aviso, `/api` con 401 + header, y la sesión
    nueva sigue);
  - lo mismo con el admin;
  - logout limpia `CurrentSessionId` y la cookie copiada queda fuera sin aviso;
  - cambiar la contraseña conserva el `sid`;
  - con `ValidationInterval = 0`, la revalidación del security stamp conserva el `sid`. Se comprobó que la prueba falla
    si se quita `KeepSessionId`;
  - una cookie sin `sid` queda fuera;
  - el aviso del login solo sale con el parámetro.
- `ExternalLoginTests`: entrar con el proveedor en otro cliente cierra la sesión anterior.
  `Manage_permite_ligar_y_quitar_la_cuenta_externa` ahora vuelve a iniciar sesión en el primer cliente después de
  entrar con el proveedor en el otro, porque ese login lo sacaba.
- `SalesHubTests`: la conexión de la sesión vieja recibe `SessionEnded`.
- Suite completa: unitarias 846 y portada 94 en verde. Integración: 1061 de 1064 en verde. Las 3 que fallan son de
  `Subscriptions/SubscriptionDailyJobTests` (`El_anual_15_dias_antes…`, `No_avisa_a_dados_de_baja…`,
  `Fuera_de_las_ventanas…`) y no tienen que ver con la 8.1. `FreezeAtMexicoNine()` congela el reloj a las 9:00 **de
  hoy**, y como se corrieron el 1 de diciembre el job manda el resumen mensual (`MonthlySummarySent = true`). Fallan
  cualquier día 1 del mes, con o sin este cambio.
- `dotnet ef migrations has-pending-model-changes`: sin cambios.

## Revisión en navegador (Playwright)

El sitio corrió desde Bash con `Resend__ApiKey= Pey__ApiKey= Jobs__Enabled=false Registration__Mode=Open`. Se registró
un vendedor de prueba y se confirmó con el correo de `App_Data/emails`.
- Con sesión en el navegador, se inició sesión con el mismo usuario desde curl. Al ir a `/app/ventas`, el navegador
  llegó a `Login?ReturnUrl=%2Fapp%2Fventas&prompt=select_account&sesion=otro-dispositivo` con el aviso.
- Al volver a entrar, regresó a `/app/ventas`, y la sesión de curl quedó fuera: `/app` responde 302 con el aviso y
  `/api/sales/1` responde 401 con `X-Session-Ended: 1`.
- Login con el aviso a 375, 768 y 1280 px: sin scroll horizontal, consola sin errores ni advertencias. Sin errores en
  el log del sitio.

## Pendientes

- **Revisión en navegador de la pantalla del QR con `SessionEnded`**: no se puede abrir sin llamar a Pey. La cubre
  `SalesHubTests` (el evento llega), pero no se vio la redirección de `sale-qr.js` en el navegador. Revisarla con el
  primer cobro real de $0.01, o cuando haya una forma de crear la venta sin Pey.
- Con varias instancias en Azure, `SessionEnded` necesita backplane (ver `azure.md`).
