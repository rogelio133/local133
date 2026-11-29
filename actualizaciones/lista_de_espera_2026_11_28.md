# Lista de espera y registro por invitación (2026-11-28)

Diseño para dejar de aceptar registros abiertos: la gente se anota en una **lista de espera** y solo se registra quien
recibe una **invitación** del admin. Todavía no se implementa; al hacerlo, se agrega como subfase en
`PLAN_DESARROLLO.md` con su bitácora en `log_plan/`.

## 1. Idea general

- **La portada (`Local133.LandingPage`) casi no cambia**: tiene una opción de configuración que decide qué dicen los
  botones y a dónde llevan. En modo lista de espera, llevan a `{AppUrl}/lista-de-espera`. No tiene formulario, ni
  base, ni llamadas nuevas a la API.
- **El portal (`Local133.Web`) hace todo lo demás**: muestra el formulario de la lista de espera, guarda las personas
  anotadas, tiene la pantalla del admin para invitar, manda el correo de invitación y tiene el **candado real** del
  registro.
- Hay dos opciones de configuración, una en cada sitio:

  | Opción | Sitio | Valores | Qué decide |
  |---|---|---|---|
  | `Registration:Mode` | portal | `InviteOnly` (por defecto) · `Open` | Quién puede crear cuenta. **Es la que manda.** |
  | `Landing:SignUpMode` | portada | `Waitlist` (por defecto) · `Open` | Solo el texto y el destino de los botones. |

- **El portal se corrige solo** si las dos opciones quedan distintas:
  - Registro cerrado: `Register` y `/r/{código}` mandan a `/lista-de-espera`.
  - Registro abierto: `/lista-de-espera` manda a `Register`, conservando el `?codigo=`.

  Así la persona siempre termina en la pantalla correcta; lo único que puede quedar desfasado es el texto del botón de
  la portada.

## 2. Decisiones (propuestas; confirmar antes de empezar)

| # | Tema | Propuesta |
|---|---|---|
| D1 | `/r/{código}` con el registro cerrado | Guarda la cookie de referido como hoy y manda a `/lista-de-espera?codigo=…`. El referido se guarda con la persona anotada, pero **no la salta de la fila**. (Otra opción: que un código válido funcione como invitación automática.) |
| D2 | Vigencia de la invitación | 7 días. Un solo uso. |
| D3 | Invitación ligada al correo | Sí. Solo se puede registrar el correo que recibió la invitación. |
| D4 | Confirmación de correo | Si se registra con el correo de la invitación, la cuenta nace con `EmailConfirmed = true`: el correo ya se comprobó al abrir la liga. |
| D5 | Correo de «te anotaste» | No, por ahora: evita que el formulario sirva para mandar correos a terceros. Solo el correo de invitación. |
| D6 | Correo repetido en la lista, o de alguien que ya tiene cuenta | Misma respuesta que un alta nueva («¡Listo, te avisamos!»). No se revela qué correos existen. No se duplica la entrada. |
| D7 | Invitar sin que la persona se haya anotado | Sí: el admin escribe un correo y nombre, y se crea la entrada y la invitación juntas. |
| D8 | Vendedores que ya tienen cuenta y admin sembrado | No les afecta: el login (con contraseña, Google o Facebook ya ligados) sigue igual. `AdminSeeder` no pasa por el registro. |

## 3. Dominio (`Local133.Domain/Waitlist`)

No son entidades del vendedor: **no llevan `MerchantId` ni filtro de tenant** (como `SystemSettings`).

### `WaitlistEntry`

| Campo | Notas |
|---|---|
| `Id` | |
| `Email` | Normalizado (minúsculas, sin espacios). **Índice único.** |
| `Name` | Mismas reglas que `PersonName` (solo letras y espacios, ≤ 100). |
| `Phone` | Opcional, 10 dígitos. |
| `BusinessType` | Opcional, texto corto (≤ 60) o lista fija (decidir). |
| `ReferralCode` | Opcional, el de `?codigo=` o la cookie `l133_ref`. Se valida la forma, no que exista. |
| `PrivacyNoticeVersion`, `PrivacyNoticeAcceptedAt` | Lo que aceptó al anotarse (`LegalDocuments`). |
| `Status` | `Pending` · `Invited` · `Registered` · `Discarded`. |
| `CreatedAt`, `InvitedAt`, `RegisteredAt` | |
| `MerchantId` | Nulo hasta que se registra (para el admin; no es filtro de tenant). |

Métodos: `Create(...)`, `MarkInvited(now)`, `MarkRegistered(merchantId, now)`, `Discard(now)`, con las transiciones
válidas (no se invita a alguien ya `Registered`, etc.). Pruebas unitarias de las transiciones.

### `Invitation`

| Campo | Notas |
|---|---|
| `Id` | |
| `WaitlistEntryId` | |
| `Email` | Copia del correo de la entrada (D3). |
| `TokenHash` | SHA-256 del token. **Índice único.** El token en claro solo existe en el correo. |
| `ExpiresAt` | `CreatedAt + 7 días` (D2). |
| `UsedAt`, `RevokedAt` | |
| `CreatedByUserId` | El admin que invitó. |
| `CreatedAt` | |

- El token sale de 32 bytes de `RandomNumberGenerator`, en base64url.
- `IsUsable(now)` = sin `UsedAt`, sin `RevokedAt` y `now < ExpiresAt`.
- Reenviar una invitación revoca la anterior y crea una nueva: solo hay una utilizable por entrada.

### Infrastructure

- Configuración de EF para las dos tablas en `AppDbContext` (índices únicos de `Email` y `TokenHash`), y la migración
  `WaitlistAndInvitations`. Se aplica sola al arrancar (`DatabaseMigrationSetup`).
- `dotnet ef migrations has-pending-model-changes` de CI debe pasar.

## 4. Portal: el candado del registro

### Opciones

- `Web/Hosting/RegistrationOptions` (sección `Registration`): `Mode` (`InviteOnly` | `Open`), con **`InviteOnly` por
  defecto en el código**, para fallar cerrado si falta la configuración.
- `Local133WebFactory` pone `Registration:Mode=Open`, para que las pruebas actuales que registran vendedores no cambien.
  Las pruebas del candado usan `WithWebHostBuilder` con `InviteOnly`.

### Cookie de la invitación

- `Web/Identity/InvitationCookie` (como `ReferralCookie`): guarda el token en claro, `HttpOnly`, `SameSite=Lax`,
  `Secure` con HTTPS, `MaxAge` igual a lo que le queda a la invitación. Se borra al crear la cuenta.
- La necesita el registro con Google o Facebook: la persona sale al proveedor y regresa, y la invitación tiene que
  sobrevivir el viaje.

### Liga de la invitación: `GET /invitacion/{token}`

`Web/Controllers/InvitationLinksController` (como `ReferralLinksController`), `[AllowAnonymous]`, con `noindex` y
`private, no-store`:

- Invitación utilizable: escribe `InvitationCookie` y redirige a `Register` con el correo ya escrito.
- Vencida, usada, revocada o inexistente: una vista con «Tu invitación venció o ya se usó» y la liga a la lista de
  espera.
- Con sesión iniciada: al inicio del usuario (`PostLoginRedirect.HomeUrlAsync`).

### `AccountRegistration.CreateMerchantAsync`

Es la única puerta de alta, así que la validación definitiva va aquí:

- Parámetro nuevo `invitationToken`.
- Con `Registration:Mode=InviteOnly`:
  - Sin token, o con un token que no está utilizable ⇒ `IdentityResult.Failed` con el código `InvitationRequired` o
    `InvitationInvalid`. No se crea nada.
  - Si el correo del usuario no coincide con el de la invitación ⇒ `InvitationEmailMismatch` (D3).
  - Dentro de la **misma transacción** que crea el usuario y el `Merchant`: `Invitation.UsedAt = now` y
    `WaitlistEntry.MarkRegistered(merchant.Id, now)`.
  - Para que dos registros simultáneos con el mismo token no pasen, la marca de uso se hace con una actualización
    condicional (`ExecuteUpdate … where UsedAt == null`) que debe afectar una fila; si afecta cero, se revierte la
    transacción.
- Con `Open`: se ignora el token (o se consume si viene, para que la entrada quede `Registered`).
- El referido: si la entrada tiene `ReferralCode` y el formulario no trae otro, se usa ese.
- Los mensajes, en una clase nueva `InvitationMessages`, como `ReferralCodeMessages`.

### `Register.cshtml.cs`

- `OnGetAsync`: con `InviteOnly` y sin una invitación utilizable en la cookie ⇒ redirige a `/lista-de-espera`
  (con `?codigo=` si lo trae). Con invitación: llena `Input.Email` con el de la invitación y lo deja de solo lectura.
- `OnPostAsync`: pasa el token de la cookie a `CreateMerchantAsync`. Si el correo coincide con el de la invitación,
  crea el usuario con `EmailConfirmed = true` (D4) e inicia sesión directo; si no, sigue el flujo de confirmación de
  hoy (o falla por D3).
- Borra `InvitationCookie` al terminar bien, como hoy hace con `ReferralCookie`.

### `ExternalLogin.cshtml.cs`

Es **el hueco más fácil de olvidar**: hoy, entrar con Google o Facebook sin cuenta lleva al formulario que la crea.

- `OnGetCallbackAsync`: si la cuenta externa ya está ligada, entra como hoy. Si no hay cuenta, con `InviteOnly` y sin
  invitación utilizable ⇒ cierra la sesión externa y manda a Login con «Para crear tu cuenta necesitas una
  invitación. Únete a la lista de espera.» y la liga.
- `OnPostConfirmationAsync`: pasa el token a `CreateMerchantAsync`. Si el correo que se elige no coincide con el de la
  invitación, falla (D3).

### `/r/{código}` (`ReferralLinksController`)

Con `InviteOnly`: escribe la cookie de referido como hoy y redirige a `/lista-de-espera?codigo=…` (D1).

### Ligas «Crear cuenta» del portal

Con `InviteOnly`, dicen «Únete a la lista de espera» y van a `/lista-de-espera`:

- `Views/Home/Index.cshtml:27`
- `Views/Shared/_LoginPartial.cshtml:31`
- `Areas/Identity/Pages/Account/Login.cshtml:30`

Para no repetir la condición en tres vistas: un parcial o view component `_SignUpLink` que lee `RegistrationOptions`.

## 5. Portal: la lista de espera

### `GET` y `POST /lista-de-espera`

`Web/Controllers/WaitlistController`, `[AllowAnonymous]`, vistas en `Views/Waitlist/`, con el `_Layout` público y
celular primero:

- Con `Registration:Mode=Open` ⇒ redirige a `Register` (con `?codigo=`).
- Con sesión iniciada ⇒ al inicio del usuario.
- El formulario:
  - Nombre (parcial `_OwnerNameField` o equivalente, con `data-letters-only`), correo, celular opcional y giro
    opcional.
  - El código de referido, oculto, de `?codigo=` o de `ReferralCookie.Proposed`.
  - La casilla del aviso de privacidad (liga a `PublicSiteOptions.PrivacyNoticeUrl`, en otra pestaña).
  - Un campo trampa contra bots: un input oculto con CSS que, si llega con valor, recibe la misma respuesta de éxito
    sin guardar nada.
  - Antiforgery, `data-disable-on-submit`, validación en cliente (jQuery Validation Unobtrusive) y mensajes en
    español.
- Al enviar:
  - Valida con FluentValidation o DataAnnotations, como el resto del sitio.
  - Si el correo no existe en la lista, crea la `WaitlistEntry`. Si ya existe, o es de un usuario con cuenta, no hace
    nada (D6).
  - Siempre: redirige (PRG) a `/lista-de-espera/listo` con «¡Listo! Te avisamos por correo cuando tengas tu lugar.».

### Límite por IP

El portal todavía no tiene límite por IP. Hay que agregar `AddRateLimiter` + `UseRateLimiter()` con una política para
el `POST /lista-de-espera`:

- Por ejemplo, `RateLimiting:WaitlistPermitLimit` = 5 por `RateLimiting:WaitlistWindowSeconds` = 600, con ventana
  deslizante y sin cola. Se puede tomar como modelo `PublicPagesRateLimit` de la portada.
- Al pasarse: 429 con `Retry-After`, en una vista amable (no texto plano: es un formulario de personas).
- La IP sale de `RemoteIpAddress`, ya corregida por `ForwardedHeadersSetup` del portal. Revisar que en Azure tome la IP
  del cliente y no la del front-end.
- Solo para el POST: el GET no lleva límite.

## 6. Portal: el admin

### `/admin/lista-de-espera`

`Areas/Admin/Controllers/WaitlistController`, con la entrada en `_AdminLayout` (ícono `bi-hourglass-split`):

- La lista, paginada (`_Pager`), con búsqueda por correo o nombre y filtro por estatus. La más antigua primero en
  `Pending`.
- Columnas: nombre, correo, celular, giro, código de referido, fecha y estatus. En `Invited`, cuándo vence la
  invitación; en `Registered`, la liga al cliente (`/admin/clientes/{id}`).
- Acciones (POST con antiforgery y confirmación):
  - **Invitar**: crea la `Invitation`, manda el correo y pasa la entrada a `Invited`.
  - **Reenviar**: revoca la invitación vigente, crea otra y la manda.
  - **Revocar**: revoca la invitación vigente. La entrada vuelve a `Pending`.
  - **Descartar**: pasa la entrada a `Discarded`.
  - **Invitar a alguien nuevo** (D7): un formulario con correo y nombre que crea la entrada y la invitación juntas.
  - Invitar a varios a la vez es opcional; se puede dejar para después.
- Todas las acciones quedan en `AuditLogs` (`AuditLog.Create`): quién, qué, a qué correo.

### Correo de invitación

- `Web/Identity/InvitationEmails` (como `AccountEmails`): asunto y cuerpo HTML con el saludo (`PersonName.FirstName`),
  la liga absoluta `{AppUrl}/invitacion/{token}` y la vigencia («Tu invitación vence el …», en
  `America/Mexico_City`).
- Se manda con el `IEmailSender` que ya existe (Resend; sin llave, a `App_Data/emails`).
- El token en claro solo se arma para el correo; no se guarda ni se loguea.

## 7. Portada (`Local133.LandingPage`)

Lo único que hace es cambiar el texto y la liga de los botones.

- **`Hosting/LandingOptions.cs`**: `SignUpMode` (`Waitlist` | `Open`), con **`Waitlist` por defecto**. En
  `appsettings.json` (no es secreto).
- **`Controllers/HomeController.cs`**:
  - Constante `WaitlistPath = "/lista-de-espera"`.
  - `SignUpUrl(appUrl, código, modo)`:
    - `Waitlist` ⇒ `{AppUrl}/lista-de-espera`, más `?codigo={código}` si el código tiene la forma válida.
    - `Open` ⇒ lo de hoy: `{AppUrl}` o `{AppUrl}/r/{código}`.
  - Un texto del botón según el modo.
- **`Models/LandingViewModel.cs` y `Models/SiteChromeViewModel.cs`**: llevan, además de la URL, el texto principal
  («Unirme a la lista de espera» o «Prueba 15 días gratis»). `SiteChromeViewModel.For` también lo usan las páginas
  legales (`LegalController`).
- **Vistas** que hoy tienen el texto escrito a mano:
  - `Views/Shared/_Header.cshtml` (líneas 26 y 42): «Prueba 15 días gratis».
  - `Views/Home/_Hero.cshtml:15` y `Views/Home/_Closing.cshtml:13`: «Crear mi cuenta gratis».
  - `Views/Home/_Pricing.cshtml` (líneas 48, 67 y 86): «Empezar mi prueba gratis» y «Empezar con 15 días gratis».
    En modo lista de espera, «Unirme a la lista de espera» en las tres tarjetas.
  - Revisar en el hero, «Cómo funciona», las preguntas y el cierre si algún texto promete «crea tu cuenta hoy». Con
    lista de espera puede bastar una nota corta («Estamos abriendo lugares poco a poco»).
- «Iniciar sesión» (`HomeController.PortalUrl` + `LoginPath`) no cambia.
- Lo de «Cobrado con Local133» del recibo y del catálogo (`/?codigo=…`) no cambia: el código llega a la portada y de
  ahí al botón.
- No hay CSS ni JS nuevos.

## 8. Textos legales

- **Aviso de privacidad** (`src/Local133.LandingPage/Views/Legal/PrivacyNotice.cshtml`): agregar los datos de la lista
  de espera (nombre, correo, celular, giro), para qué se usan (avisar e invitar), cuánto tiempo se guardan las
  entradas no invitadas o descartadas (proponer, p. ej., 12 meses) y cómo pedir la baja.
- Subir la versión en `Domain/Legal/LegalDocuments` (`CurrentPrivacyNoticeVersion`) y revisar `LegalPagesTests`.
- **Términos**: revisar si mencionan que cualquiera puede registrarse.
- Si se promete borrar entradas viejas, hace falta un job de Hangfire. Mientras no exista, anotarlo como pendiente,
  igual que el de las cuentas con 2 años sin actividad.

## 9. Pruebas

### Unitarias (`Local133.UnitTests`, corren en CI)

- Transiciones de `WaitlistEntry` (invitar, registrar, descartar, y las prohibidas).
- `Invitation.IsUsable`: vigente, vencida justo en el borde, usada y revocada.
- Normalización del correo.

### Integración (`Local133.IntegrationTests`, `[Trait("Category","SqlServer")]`)

- **Candado** (`InviteOnly`):
  - `GET Register` sin invitación ⇒ redirige a `/lista-de-espera`, conservando `?codigo=`.
  - `POST Register` sin invitación ⇒ no crea usuario ni `Merchant`.
  - Con invitación válida ⇒ crea la cuenta con `EmailConfirmed`, marca `UsedAt` y deja la entrada `Registered`.
  - Invitación vencida, usada o revocada ⇒ falla. Con otro correo ⇒ falla (D3).
  - Dos registros con el mismo token ⇒ solo uno pasa.
  - `ExternalLogin` (esquema `Fake`) sin cuenta y sin invitación ⇒ no crea nada y regresa a Login con el mensaje. Con
    invitación ⇒ crea la cuenta. Con la cuenta ya ligada ⇒ entra como hoy.
  - `/r/{código}` ⇒ escribe la cookie de referido y manda a la lista de espera.
- **Modo `Open`**: el flujo de hoy sin cambios, y `/lista-de-espera` redirige a Register.
- **Lista de espera**:
  - Alta válida ⇒ crea la entrada con el código de referido y la versión del aviso.
  - Correo repetido o de un usuario existente ⇒ misma respuesta y sin duplicar.
  - Campo trampa con valor ⇒ misma respuesta, sin guardar.
  - Sin antiforgery ⇒ 400.
  - Pasarse del límite ⇒ 429.
- **Admin**: solo el rol `Admin` entra (un vendedor ⇒ 403; anónimo ⇒ al Login). Invitar manda el correo (revisar con
  el `IEmailSender` de pruebas que la liga lleva el token y que el token no queda en la base en claro). Reenviar
  revoca la anterior. Todo queda en `AuditLogs`.
- **Helper**: en la base de las pruebas, algo como `InviteAsync(email)` que crea la entrada y la invitación y regresa el
  token, para las pruebas nuevas.

### Portada (`Local133.LandingPage.Tests`, corren en CI)

- `Waitlist`: todos los botones de registro llevan a `{AppUrl}/lista-de-espera` y dicen «Unirme a la lista de
  espera». Con `?codigo=` válido, el botón lo lleva; con uno inválido, no.
- `Open`: lo de hoy (`{AppUrl}` y `/r/{código}`).
- Revisar las pruebas que buscan textos («Prueba 15 días gratis»), porque dependen del modo.

### Playwright (obligatorio por `CLAUDE.md`)

En 375, 768 y 1280 px, consola sin errores y sin scroll horizontal:

- La portada en los dos modos (encabezado, menú del celular, hero, precios y cierre).
- `/lista-de-espera`: validación en cliente, alta y la página de «listo».
- `/invitacion/{token}` válida y vencida.
- Register con el correo bloqueado.
- Login con el mensaje de «necesitas una invitación».
- La pantalla del admin y sus confirmaciones.

Siempre con `Resend__ApiKey=` vacío: la invitación debe caer en `App_Data/emails`.

## 10. Orden de implementación y de publicación

1. **Dominio + migración** (sección 3) y sus pruebas unitarias.
2. **Lista de espera del portal** (sección 5), con `Registration:Mode=Open` todavía: se puede publicar sin afectar a
   nadie.
3. **Admin + correo de invitación** (sección 6).
4. **Candado** (sección 4): Register, ExternalLogin, `AccountRegistration`, `/invitacion/{token}`, `/r/{código}` y las
   ligas del portal.
5. **Portada** (sección 7) y **aviso de privacidad** (sección 8).
6. Documentación (sección 11).

Para publicar:

1. Publicar el portal con `Registration__Mode=Open`, para revisar la lista de espera y el admin en producción.
2. Cambiar `Registration__Mode=InviteOnly` en el portal. Desde este momento nadie se registra sin invitación, aunque la
   portada todavía diga «Prueba 15 días gratis»: el portal redirige a la lista de espera.
3. Publicar la portada con `Landing__SignUpMode=Waitlist` (y el aviso de privacidad nuevo).

Para reabrir el registro, en orden inverso: `Registration__Mode=Open` en el portal y después
`Landing__SignUpMode=Open` en la portada. No hace falta publicar código, solo reiniciar los App Services.

## 11. Documentación a actualizar al terminar

- `PLAN_DESARROLLO.md`: la subfase, con ✅, la fecha y la liga a su bitácora en `log_plan/`; los pendientes en
  «Verificaciones pendientes».
- `docs/claude/identity.md`: el candado, la invitación, `InvitationCookie`, el cambio en ExternalLogin y en
  `AccountRegistration`.
- `docs/claude/portada.md`: `Landing:SignUpMode` y el destino de los botones (sección «Ligas»).
- `docs/claude/admin.md`: la pantalla de la lista de espera.
- `azure.md`:
  - `Registration__Mode` en el portal y `Landing__SignUpMode` en la portada (no son secretos).
  - Opcionales: `RateLimiting__WaitlistPermitLimit` y `RateLimiting__WaitlistWindowSeconds`.
  - La migración `WaitlistAndInvitations` se aplica sola al arrancar.
  - El límite por IP vive en memoria de cada instancia (como el de la portada).
  - Revisar que `ForwardedHeaders` del portal dé la IP del cliente detrás del front-end de App Service.
  - El correo de invitación usa la liga absoluta del portal: revisar que el portal arme sus URLs con el dominio
    público (`app.local133.com.mx`) y `https`.
- `CLAUDE.md`: solo si cambia algo que ahí se describe (por ejemplo, que `Local133WebFactory` pone
  `Registration:Mode=Open`).
