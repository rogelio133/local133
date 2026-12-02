# Vendedores adicionales y sesión única (2026-12-01)

Diseño para que un negocio tenga **vendedores adicionales**: personas que cobran con su propio celular y su propia
cuenta, dentro del negocio del dueño. Incluye la regla de **una sola sesión por usuario**, que aplica a todos.
Las subfases están en la Fase 8 de `PLAN_DESARROLLO.md` (todas, de la 8.1 a la 8.6, están hechas desde el 2026-12-01), y la bitácora de
cada una va en `log_plan/`.

## 1. Idea general

- Hoy cada cuenta `Merchant` es un negocio con una sola persona: el **dueño**. Desde esta fase, el dueño puede invitar
  a **vendedores adicionales** (rol `Seller`).
- El vendedor adicional es **otro usuario dentro del mismo tenant**: ve y crea datos del negocio del dueño, pero solo
  lo suyo (sus ventas) y solo lo que necesita para cobrar.
- **El dinero no cambia de camino**: todo cobro sale con el `bankAccountId` del negocio (`PeyRequestGuard`) y cae en
  la CLABE del dueño. Pey, la `metadata`, el webhook y la conciliación **no cambian**.
- Cada vendedor usa **su propio dispositivo** y entra con su cuenta (correo/contraseña o Google/Facebook), dada de
  alta por invitación del dueño.
- **Sesión única**: ningún usuario (dueño, vendedor adicional ni admin) puede tener sesión en dos dispositivos a la
  vez. Al iniciar sesión en uno nuevo, la sesión anterior se cierra.

### Glosario

| En la UI | En el código | Quién es |
|---|---|---|
| Tú / el negocio (el dueño) | `Merchant`, rol `Merchant` | Quien se registró, tiene la CLABE y paga el plan. |
| Vendedor adicional | `MerchantMember`, rol `Seller` | Persona invitada por el dueño; solo cobra y ve sus ventas. |

En `docs/claude/` el término «vendedor» sigue significando el dueño (`Merchant`). Para el rol nuevo se escribe
siempre «vendedor adicional».

## 2. Decisiones

### Confirmadas (2026-12-01)

| # | Tema | Decisión |
|---|---|---|
| D1 | Nombre en la UI | «Vendedores adicionales». |
| D2 | Acceso | Por invitación del dueño. La persona se registra con correo y contraseña, o con Google o Facebook. Cada quien en su propio dispositivo. |
| D3 | Qué ve | **Solo sus ventas**: historial, detalle, recibo y corte del día con lo suyo. Sin Excel. |
| D4 | Qué hace | Cobra por monto, por celular y **con carrito** (si el plan lo permite). Ve el catálogo para armar el carrito, pero no lo edita. |
| D5 | Límite y precio | Básico: 0. Prueba y Pro: **3**, sin costo extra (como ya anuncia la tabla de planes). Configurable en Parámetros (`SystemSettings.MaxAdditionalSellers`), con auditoría. |
| D6 | Sesión única | Aplica a **todos los usuarios** (dueño, vendedor adicional y admin). **La sesión nueva cierra la anterior**; el dispositivo viejo ve «Tu sesión se abrió en otro dispositivo». |
| P6 (confirmada 2026-12-01, 8.2) | El plan baja a Básico o vence | Los vendedores adicionales conservan su cuenta, entran y ven su historial, pero **no cobran** (aviso «El plan del negocio no incluye vendedores adicionales»). Al volver a Pro recuperan todo, sin volver a invitarlos. |
| P8 (confirmada 2026-12-01, 8.2) | Negocio suspendido o dado de baja | `MerchantStatus` manda sobre todo, como hoy: sus vendedores adicionales tampoco cobran. |
| P11 (confirmada 2026-12-01, 8.2) | Folio | Sigue consecutivo por negocio (compartido); `numRef` no cambia. |
| P1 (confirmada 2026-12-01, 8.3) | Vigencia de la invitación | 7 días, un solo uso. Reenviar revoca la anterior. |
| P2 (confirmada 2026-12-01, 8.3) | Invitación ligada al correo | El dueño escribe nombre y correo; solo ese correo puede aceptarla (también con Google/Facebook). La cuenta nace con `EmailConfirmed = true`. |
| P4 (confirmada 2026-12-01, 8.3) | Correo que ya tiene cuenta | No puede aceptar. Mensaje: «Ese correo ya tiene una cuenta en Local133. Pídele a quien te invitó que use otro correo.». |
| P3 (confirmada 2026-12-01, 8.4) | Cómo llega | Correo del sistema (Resend) **y**, solo justo después de invitar o reenviar, la liga en pantalla con «Copiar liga», «Mandar por WhatsApp» y «Compartir» (en la base queda el hash). La liga solo sirve para ese correo. |
| P5 (confirmada 2026-12-01, 8.4) | Invitaciones pendientes | Cuentan contra el límite (3 = activos + pendientes vigentes) al invitar, al reenviar una vencida y al reactivar. |
| P7 (confirmada 2026-12-01, 8.4) | Más vendedores que el límite | Ninguno se desactiva solo; el dueño no puede invitar ni reactivar hasta quedar dentro del límite. Los que ya existen siguen cobrando. |
| P9 (confirmada 2026-12-01, 8.6) | Recibo público | Sin «Te atendió» en esta versión. |
| P10 (confirmada 2026-12-01, 8.6) | Uso justo | Se sigue contando por negocio (`FairUse`) e incluye las ventas de los vendedores adicionales. |

*(8.6: ya no quedan propuestas sin confirmar. Términos `2026-12-01`: Pro incluye hasta 3 vendedores adicionales.)*

## 3. Dominio (`Local133.Domain/Merchants`)

### `MerchantMember`

Entidad de negocio: lleva `MerchantId` y **filtro global de tenant** (agregar en `AppDbContext.OnModelCreating`).

| Campo | Notas |
|---|---|
| `Id` | |
| `MerchantId` | Negocio al que pertenece. |
| `UserId` | `AspNetUsers.Id`. **Índice único**: un usuario, un negocio. |
| `DisplayName` | Nombre de la persona (`PersonName`), lo escribe el dueño al invitar. |
| `IsActive` | `false` = desactivado por el dueño (no entra, no cobra). |
| `CreatedAt`, `DeactivatedAt` | |
| `InvitedByUserId` | El dueño. |

Métodos: `Create(...)`, `Deactivate(now)`, `Reactivate(now)` (respetando el límite del plan).

`Merchant.UserId` **sigue siendo el dueño**. No se migra al dueño a `MerchantMember`: rompería el backfill, el
registro y `CurrentMerchant` sin ganar nada.

### `MerchantInvitation`

Mismo patrón que `Domain/Waitlist/Invitation.cs` (7.1). Para no duplicar la lógica del token, extraer a
`Domain/Common` un helper (`InvitationToken.New()`, `HashToken`), o copiar el patrón si queda más claro.

| Campo | Notas |
|---|---|
| `Id`, `MerchantId` | Lleva filtro de tenant (el dueño solo ve las suyas). La búsqueda por token, anónima, va sin alcance. |
| `Email` | Normalizado (`WaitlistEmail` o equivalente). |
| `DisplayName` | Nombre que escribió el dueño. |
| `TokenHash` | SHA-256 del token. **Índice único.** El token en claro solo existe en el correo y en la liga. |
| `CreatedAt`, `ExpiresAt` | `CreatedAt + 7 días` (P1). |
| `UsedAt`, `RevokedAt` | |
| `CreatedByUserId` | El dueño. |
| `MerchantMemberId` | Nulo hasta que se acepta. |

`IsUsable(now)`, `Revoke(now)`, `Issue(...)` como en 7.1.

*(8.3: el token se extrajo a `Domain/Common/InvitationToken` (`New`, `Hash`, `HasShape`) y `Invitation` delega en él.
Se agregó `MarkUsed(memberId, now)`, aunque el alta usa la actualización condicional equivalente en la base. Índice
único filtrado `(MerchantId, Email)` de las abiertas. `SystemSettings.MaxAdditionalSellers` llegó en la 8.3, sin
pantalla: el alta lo necesita como tope.)*

### Cambios a entidades que ya existen

- `Sale.SellerMemberId` (nullable): `null` = la cobró el dueño (y todas las ventas anteriores).
- `Sale.SellerName` (nullable): snapshot del nombre, igual que `SaleItems` copia nombre y precio. El historial no
  cambia si el vendedor se renombra o se desactiva.
- `SystemSettings.MaxAdditionalSellers` (por defecto 3), en Parámetros del admin y en `SystemSettingsRules`.
- `PlanEntitlements.MaxAdditionalSellers`: 0 en Básico y Vencido; el de `SystemSettings` en Prueba, Pro y Onboarding
  (en Gracia, lo del plan que pagó). Como el valor sale de la configuración, `PlanEntitlements.For` lo recibe como
  parámetro (o queda un `bool AllowsAdditionalSellers` y el número se lee aparte; decidir al implementar).
  *(8.2: se eligió `PlanEntitlements.AllowsAdditionalSellers` (bool); el número llega con `SystemSettings` en la 8.4.
  `MerchantMember.Reactivate()` no recibe la fecha: solo limpia `DeactivatedAt`.)*

### Pruebas unitarias

Transiciones de `MerchantInvitation` (usable, vencida en el instante exacto, usada, revocada) y de `MerchantMember`,
y `MaxAdditionalSellers` por cada estado del plan.

## 4. Sesión única (todos los usuarios)

### Por qué no basta con `SecurityStamp`

`UpdateSecurityStampAsync` al iniciar sesión cerraría las demás, pero también invalida las ligas de confirmación de
correo y de recuperación de contraseña pendientes, y solo surte efecto cuando corre el `SecurityStampValidator`
(30 min por defecto). Se usa un identificador de sesión propio.

### Diseño

- Columna `ApplicationUser.CurrentSessionId` (`Guid?`).
- `Web/Identity/AppSignInManager : SignInManager<ApplicationUser>`, registrado en `IdentitySetup`
  (`AddSignInManager<AppSignInManager>()`). Sobrescribe `SignInWithClaimsAsync`:
  - En un inicio de sesión nuevo: genera un `Guid`, lo guarda en `CurrentSessionId` y agrega el claim
    `local133:sid` (constante en `AppClaimTypes`).
  - Así cubre **todas** las entradas: contraseña, Google/Facebook (cuenta ligada o alta nueva), registro con o sin
    invitación, y el login automático después de confirmar el correo.
  - `RefreshSignInAsync` (después de cambiar datos de la cuenta) **conserva** el `sid` de la cookie actual: no rota.
- Validación en la cookie (`ConfigureApplicationCookie` → `Events.OnValidatePrincipal`), en **cada petición**
  autenticada:
  - Compara el claim `sid` con `CurrentSessionId` (consulta por llave primaria; si hace falta, caché de pocos
    segundos en memoria).
  - Distinto, nulo, o cookie sin claim (cookies anteriores a la 8.1) ⇒ `RejectPrincipal()` + `SignOutAsync`.
  - Vistas: redirige al login con «Tu sesión se abrió en otro dispositivo.». `/api`: 401 (como hoy
    `RedirectOrStatus`).
  - El `SecurityStampValidator` regenera el principal con la fábrica de claims; en `OnRefreshingPrincipal` hay que
    **copiar el claim `sid`** o la sesión se cerraría sola cada 30 min.
- Cerrar sesión (`Logout`) ⇒ `CurrentSessionId = null`.
- Desactivar a un vendedor adicional ⇒ `CurrentSessionId = null`: sale en su siguiente petición.
- Cookies previas al despliegue: no traen `sid`, así que todos vuelven a iniciar sesión una vez. Avisarlo en la
  bitácora de la 8.1.

### SignalR

- Al conectar al `SalesHub`, la conexión también entra al grupo `session-{sid}`. *(8.1: sin revisión extra en el
  hub; la cookie ya se valida en cada petición del hub: negociación, conexión y cada long poll.)*
- Al iniciar sesión en otro dispositivo se manda `SessionEnded` al grupo de la sesión anterior y la pantalla lleva al
  login con el aviso. El polling de respaldo (`GET /api/sales/{id}`) recibe 401 con `X-Session-Ended` y hace lo mismo.
  *(8.1: solo la pantalla del QR, `sale-qr.js`, tiene conexión viva; no se agregó una conexión al layout: las demás
  pantallas caen al login con el aviso en su siguiente petición.)*

### Comportamiento esperado y riesgos

- **PWA y «Recordarme»** siguen igual (cookie de 14 días con renovación); lo único nuevo es que un login en otro
  dispositivo la invalida.
- **«Ping-pong»**: si dos personas comparten una cuenta, cada login saca al otro. Es lo que se busca.
- Si alguien pierde el celular, basta con iniciar sesión en otro: el perdido queda fuera.
- Opcional (no en esta versión): correo «Iniciaste sesión en un dispositivo nuevo».

## 5. Identity, claims y tenant

| Pieza | Cambio |
|---|---|
| `Application/Auth/Roles` | `Roles.Seller = "Seller"`. |
| `IdentityRoleConfiguration` | Siembra el rol `Seller` (migración). |
| `AppClaimsPrincipalFactory` | Si el usuario no es dueño, busca su `MerchantMember` **activo** y emite el mismo claim `local133:merchant_id` más `local133:member_id`. Miembro inactivo ⇒ sin claims de negocio (falla cerrada). |
| `HttpTenantContext` | `IsMerchantScoped` = rol `Merchant` **o** `Seller`. El filtro de EF ya aísla al vendedor adicional dentro de su negocio. Agregar `MemberId` a `ITenantContext` (nulo para dueño, admin y jobs). |
| `Areas/Merchant/CurrentMerchant` | Hoy busca `Merchant.UserId == userId` y lanza excepción para un `Seller`. Resolver por el claim `merchant_id`. |
| `PostLoginRedirect` | `Seller` ⇒ `/app/cobrar`. `returnUrl` solo dentro de las rutas del vendedor adicional (`/app/cobrar`, `/app/ventas`, `/app`, `/app/mas`, `/Identity/Account/Manage`). `HomeUrlFor` y `_LoginPartial` lo reconocen. |

## 6. Autorización

Hoy hay unos 20 `[Authorize(Roles = Roles.Merchant)]` en 13 archivos. Se reemplazan por dos políticas
(`AddAuthorization` en `Program`/`IdentitySetup`):

| Política | Roles | Dónde |
|---|---|---|
| `MerchantArea` | `Merchant` o `Seller` | `ChargeController`, `SalesController` (historial, detalle, corte), `SalesApiController`, `SalesHub`, `HomeController` (Inicio y Más). |
| `MerchantOwner` | solo `Merchant` | `BankAccountController`, `PlanController`, `ProfileController`, `StorefrontSettingsController`, `ProductsController`, `ProductCategoriesController`, `InviteController` (referidos), `SubscriptionChargesApiController`, la exportación a Excel de `SalesController` y el nuevo `SellersController`. |

- La política va en el controlador o en la acción; **nunca** basta con esconder el botón.
- En el cobro (`ChargeController` y los casos de uso `CreateDirectSale` / `CreateCartSale`), para un `Seller` se
  revisa además, en el servidor, que el plan tenga `MaxAdditionalSellers > 0` (P6) y que el miembro esté activo.
- El catálogo de solo lectura del carrito (`_CartCatalogResults`) ya está en `ChargeController`, así que el
  vendedor adicional lo ve sin entrar a Productos. *(8.2: las fotos `/app/productos/{id}/foto` y `/foto/miniatura`
  vivían en `ProductsController`; se movieron a `ProductPhotosController` con `MerchantArea`, mismas rutas.)*
- *(8.2: la revisión del cobro usa `AllowsAdditionalSellers` y resuelve al miembro por el `UserId`, no por el claim:
  desactivado ⇒ no cobra aunque su cookie siga viva. Resultado `CreateSaleResult.SellersNotIncluded`, con un toast;
  el aviso fijo en la pantalla queda para la 8.6. Las dos políticas exigen además el claim `merchant_id`.)*

## 7. Invitación y alta

### Pantalla del dueño: «Vendedores adicionales» (`/app/vendedores`)

`Areas/Merchant/Controllers/SellersController`, política `MerchantOwner`:

- Lista: nombre, correo, estado (activo · desactivado · invitación pendiente · invitación vencida) y contador
  «2 de 3».
- Invitar: nombre (`_OwnerNameField` o equivalente) y correo. Validación en cliente y servidor. Respeta el límite
  (P5). Manda el correo y muestra «Copiar liga» (P3).
- Por invitación: reenviar (revoca la anterior y crea otra) y revocar.
- Por miembro: desactivar / reactivar (con confirmación; reactivar respeta el límite), renombrar.
- Sin el plan (Básico o vencido): `_ProRequired`.
- Cada acción queda en `AuditLogs`. Avisos con `TempData.NotifySuccess/NotifyError`.

*(8.4, confirmado: sin el plan (Básico o vencido) se muestra `_ProRequired` **y la lista**: el dueño puede desactivar,
revocar y cambiar nombres, pero no invitar, reenviar ni reactivar; dado de baja, solo desactivar y revocar. Un
desactivado **no inicia sesión** (`AppSignInManager.CanSignInAsync`, mensaje «Tu acceso a este negocio está
desactivado…» en Login y ExternalLogin) y desactivarlo limpia su `CurrentSessionId`. Reenviar una invitación vigente no
ocupa lugar nuevo; una vencida sí. El resultado de los servicios pasó a `SellerActionResult` (invitaciones y miembros),
con `ISellerMemberActions` para desactivar, reactivar y renombrar; mensajes en `SellerMessages`. «Renombrar» no cambia
las ventas ya cobradas.)*

### Liga: `GET /equipo/invitacion/{token}`

Controlador anónimo como `InvitationLinksController` (7.1), con `noindex` y `private, no-store`:

- Invitación utilizable: guarda el token en una cookie (la de 7.1 con un tipo, o una aparte, `SellerInvitationCookie`)
  y redirige a `Register` con el correo ya escrito y de solo lectura, y el texto «{Negocio} te invitó a cobrar con
  Local133». *(8.3: se reusa `l133_inv` (`InvitationCookie`) sin tipo; el token se busca en las dos tablas
  (`Web/Identity/SellerInvitations`). El aviso de privacidad pasó a la versión `2026-12-01`.)*
- Vencida, usada, revocada o inexistente: vista «Tu invitación venció o ya se usó. Pídele una nueva a quien te
  invitó.».
- Con sesión iniciada: al inicio de su rol (no se mezcla una cuenta existente con la invitación).

### Alta: `AccountRegistration.CreateSellerAsync`

Puerta única del alta del vendedor adicional (no crea `Merchant`):

1. Valida que la invitación esté utilizable y que el correo coincida (P2). Si el correo ya tiene cuenta, falla (P4).
2. En **una transacción**: crea el usuario (`EmailConfirmed = true`), le da el rol `Seller`, acepta términos y aviso
   de privacidad (`AcceptLegalDocuments`), crea el `MerchantMember` y marca la invitación como usada con
   `ExecuteUpdate … where UsedAt == null` que debe afectar una fila (si afecta cero, revierte: evita dos altas con
   la misma liga).
3. Revisa el límite del plan dentro de la transacción.
4. Errores con mensajes en una clase como `InvitationMessages`.

*(8.3, confirmado: el límite en el alta es un **tope duro** sobre los activos (`SystemSettings.MaxAdditionalSellers`),
con el renglón del negocio bloqueado (`MerchantRowLock`, mismo orden que el servicio de invitar). El plan no se revisa
al aceptar: con Básico o vencido la cuenta se crea y no cobra (P6). El nombre llega prellenado con el del dueño y la
persona puede corregirlo; se guarda en `MerchantMember.DisplayName`. Mensajes en `SellerInvitationMessages`.)*

### `Register.cshtml.cs` y `ExternalLogin.cshtml.cs`

- Con una invitación de vendedor adicional: llaman a `CreateSellerAsync` en vez de `CreateMerchantAsync`, y **brincan
  el candado** de `Registration:Mode=InviteOnly` y la lista de espera.
- El formulario no pide nombre del negocio ni código de referido; sí pide aceptar términos.
- Google/Facebook: la cookie de la invitación sobrevive el viaje al proveedor (igual que en 7.1). Si el correo del
  proveedor no coincide con el de la invitación, falla con el mensaje de P2. *(8.3: sin correo del proveedor también
  falla, porque la liga se puede copiar y abrirla no prueba el correo. Regresa a Register con el aviso; P4 igual.)*
- Al terminar: borra la cookie de la invitación e inicia sesión (sesión única: genera `sid`).

### Correo de invitación

`AccountEmails` (Resend; en desarrollo a `App_Data/emails`), plantilla como la de 7.1: «{Negocio} te invitó a cobrar
con Local133», botón a la liga y vigencia.

## 8. Ventas, tiempo real y API

- `CreateDirectSale` / `CreateCartSale`: llenan `SellerMemberId` y `SellerName` desde `ITenantContext.MemberId`.
  Nada más cambia en la petición a Pey. *(Adelantado a la 8.2: `SaleCharging` resuelve al miembro por el `UserId`
  y lo pasa a `Sale.StartDirect/StartPush(..., seller)`. También en la 8.2, al cancelar, un vendedor adicional solo
  encuentra sus propias ventas.)*
- `SalesHistoryQuery` y `CashCutQuery` (`Areas/Merchant/Services`):
  - `Seller`: filtran por `SellerMemberId` (D3). El corte muestra solo lo suyo.
  - Dueño: ve todo, con filtro «Vendedor» (Todos · Yo · cada vendedor adicional) y la columna o etiqueta en cada
    venta. Cumple el pendiente «por vendedor» de la 5.9.
- `SalesWorkbook` (Excel, solo dueño): columna «Vendedor».
- Detalle de venta (`/app/ventas/{id}`) y `GET /api/sales/{id}`: un `Seller` solo ve las suyas; las demás dan 404.
- `ISaleNotifier.PaymentReceivedAsync` recibe también `sellerMemberId`. `SignalRSaleNotifier` avisa a
  `merchant-{id}` (el dueño) y a `member-{id}` (el vendedor que cobró).
- `SalesHub`: el dueño entra a `merchant-{id}`; el vendedor adicional solo a `member-{id}` (no ve cobros de sus
  compañeros). Los dos entran a `session-{sid}` (sección 4).
- Pruebas: `RecordingSaleNotifier` registra el `sellerMemberId`.

*(8.5, confirmado: el alcance es un **filtro explícito** en Web (`Areas/Merchant/Services/SaleSellerScope`), no un
filtro global de EF, porque el folio, el uso justo, las alertas y la prueba al primer cobro corren en la petición del
vendedor adicional y deben ver todo el negocio. La pantalla del QR (`/app/cobrar/venta/{id}`) y `/whatsapp` también dan
404 en una venta ajena, y el vendedor adicional no ve el botón de Excel. Dueño: los chips «Vendedor» (`?vendedor=todos|yo|{id}`)
y el nombre de quien cobró solo aparecen si el negocio tiene vendedores adicionales (activos o desactivados), y las
tarjetas «hoy» siguen siendo del negocio. Corte del dueño: total del negocio con «Por vendedor» y el mismo filtro para el
corte de una persona («Vendedor: X» en el encabezado y el mensaje). Excel: columna «Vendedor» después de «Origen», con
el nombre del dueño en sus ventas. El hub manda al vendedor adicional solo a `member-{id}`.)*

## 9. Experiencia del vendedor adicional

- Barra inferior: **Cobrar · Ventas · Más**.
- Más: «Contraseña y acceso», «Instalar app» y cerrar sesión. Sin cuenta bancaria, plan, Mi información, catálogo
  editable, catálogo en línea, invitar (referidos) ni Excel.
- Inicio (`/app`): saludo con su nombre, su resumen del día y el botón de cobrar. Sin checklist de onboarding ni
  avisos del plan del dueño, salvo el de P6.
- Mientras el negocio no tiene la cuenta bancaria activa, Cobrar le muestra «El negocio todavía no puede cobrar.».
- Revisión con Playwright en 375, 768 y 1280 px de cada pantalla tocada.

*(8.6, confirmado: barra Cobrar · Ventas · Más; su Inicio sigue en `/app` (el logo lleva ahí) con «Cobras para {negocio}».
El aviso de P6 es fijo: en Cobrar (monto y carrito) en lugar del formulario y, por el banner del plan, en Inicio, Ventas y
Más; nunca ve los avisos de gracia o vencido del dueño. Los avisos de Cobrar (cuenta del negocio, suspendido, dado de baja)
van sin liga. También el carrito vacío («El negocio todavía no tiene productos») y el corte con el plan vencido van sin
ligas a pantallas del dueño. «Cerrar sesión» es una tarjeta solo suya en «Más».)*

## 10. Plan, portada y admin

- `PlanViewModels`: la fila «Vendedores adicionales» deja de ser `ComingSoon` («—» / «3», con el número de
  `SystemSettings`).
- Portada (`Local133.LandingPage/Views/Home/_Tools.cshtml`): quitar «Vendedores adicionales» de las cápsulas
  «Próximamente» y moverlo a lo que incluye Pro (ver `docs/claude/portada.md`).
- Admin:
  - Detalle del cliente: sección con sus vendedores adicionales (nombre, correo, estado, alta) y sus invitaciones.
    Solo lectura.
  - Parámetros: `MaxAdditionalSellers`, con auditoría como los demás. *(8.4: de 0 a 20, fuera de los Términos.)*
  - Transacciones: columna «Vendedor» opcional.

*(8.6: el detalle va en la pestaña General como tarjeta de solo lectura, con las invitaciones sin aceptar (pendiente,
vencida, revocada); transacciones con «Cobró: X» en la lista y «Vendedor adicional» en el detalle. Auditoría nueva
`SellerJoined` al darse de alta, con el vendedor adicional como actor. Tabla de planes: «Hasta {N}» con el parámetro;
portada: «Hasta 3» en la tabla y en la tarjeta Pro, sin la cápsula «Próximamente». Términos `2026-12-01`.)*

## 11. Pruebas exigidas

Unitarias (corren en CI): sección 3.

Integración (`[Trait("Category","SqlServer")]`, con `Local133WebFactory`):

- **Aislamiento**: un `Seller` del negocio A no ve nada de B (EF, `/api/sales/{id}`, detalle, hub).
- **Rol**: `Seller` recibe 403 en cada endpoint `MerchantOwner`; no ve ventas de otro vendedor adicional del mismo
  negocio; el dueño ve todas.
- **Invitación**: vencida, usada, revocada, correo distinto, correo que ya tiene cuenta, dos aceptaciones
  simultáneas con el mismo token, límite del plan, alta con Google/Facebook, alta con `Registration:Mode=InviteOnly`
  (`Factory.InviteOnly`).
- **Plan**: con Básico o vencido el `Seller` no cobra (servidor) y ve el aviso de P6; al volver a Pro cobra.
- **Desactivar**: el miembro desactivado queda fuera en su siguiente petición y no cobra.
- **Sesión única**:
  - un login en B invalida la cookie de A (vistas ⇒ login con aviso; `/api` ⇒ 401);
  - con contraseña y con proveedor externo;
  - `RefreshSignInAsync` no rota el `sid`;
  - el `SecurityStampValidator` conserva el `sid` al refrescar;
  - logout limpia `CurrentSessionId`;
  - cookie sin `sid` queda fuera;
  - `SessionEnded` llega al hub de la sesión vieja.
- **Ventas**: `SellerMemberId` y `SellerName` se guardan; historial, corte y Excel filtran bien;
  `SalesHubTests` con avisos a `merchant-{id}` y `member-{id}`.
- Webhook y conciliación: las pruebas actuales deben seguir pasando sin cambios.

## 12. Azure

- Sin recursos nuevos. Las migraciones se aplican al arrancar (`DatabaseMigrationSetup`).
- Si App Service escala a más de una instancia, el aviso `SessionEnded` por SignalR necesita backplane (Azure
  SignalR Service). La validación de la sesión por petición funciona igual con varias instancias.
- Data Protection: las cookies con el claim `sid` dependen de las mismas llaves (ver el pendiente de la sesión
  persistente en `azure.md`).

## 13. Subfases (Fase 8 de `PLAN_DESARROLLO.md`)

| Subfase | Contenido | Depende de |
|---|---|---|
| 8.1 Sesión única | Sección 4: `CurrentSessionId`, `AppSignInManager`, validación por petición, aviso en el login, `SessionEnded`. Aplica a todos. | — |
| 8.2 Modelo y acceso | `MerchantMember`, `Sale.SellerMemberId`/`SellerName`, rol `Seller`, claims, tenant, políticas `MerchantArea`/`MerchantOwner`, `CurrentMerchant`, `PostLoginRedirect`. | 8.1 |
| 8.3 Invitación y alta ✅ | `MerchantInvitation`, liga, correo, `CreateSellerAsync`, `Register` y `ExternalLogin`. Servicio `ISellerInvitationActions` sin pantalla. | 8.2 |
| 8.4 Pantalla del dueño ✅ | «Vendedores adicionales»: invitar, reenviar, revocar, desactivar, reactivar; límite por plan; `MaxAdditionalSellers` en Parámetros. | 8.3 |
| 8.5 Ventas por vendedor ✅ | Atribución, historial, corte, detalle y API filtrados; filtro y columna del dueño; Excel; grupos del hub. | 8.2 |
| 8.6 Experiencia y cierre ✅ | Barra y Más del vendedor adicional, aviso de P6, admin, auditoría, tabla de planes y portada sin «Próximamente», docs de `docs/claude/`. | 8.4, 8.5 |

Al terminar cada subfase: bitácora en `log_plan/fase-8.<N>-<slug>.md`, ✅ en el plan, `azure.md` actualizado y
revisión con Playwright de lo que toque vistas.
