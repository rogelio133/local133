# Fase 8.3 — Invitación y alta del vendedor adicional

**Fecha:** 2026-12-01 · **Diseño:** [actualizaciones/vendedores_adicionales_2026_12_01.md](../actualizaciones/vendedores_adicionales_2026_12_01.md) (§3, §7 y §11)

El dueño ya puede invitar a un vendedor adicional y esa persona crea su cuenta con la liga, con contraseña o con
Google/Facebook. Todavía no hay pantalla para invitar (llega en la 8.4): la invitación se emite con un servicio, que
usan las pruebas y que usará esa pantalla.

**Decisiones confirmadas hoy**:
- **P1, P2 y P4**, tal como estaban en el diseño.
- **Tope duro en el alta**: `SystemSettings.MaxAdditionalSellers` (3) se adelantó a la 8.3 sin pantalla (Parámetros
  en la 8.4). El alta falla si los activos ya llegaron al tope. El plan no se revisa al aceptar: con Básico o vencido
  la cuenta se crea y no cobra (P6).
- **Cookie**: se reusa `l133_inv`; el token se busca en las dos tablas. Por eso el aviso de privacidad pasó a la
  versión `2026-12-01`.
- **Emisión**: solo el servicio en la 8.3.

## Qué se hizo

- **Dominio**:
  - `Common/InvitationToken` (`New`, `Hash`, `HasShape`), compartido con `Waitlist/Invitation`, que ahora delega en él
    sin cambiar su API.
  - `Merchants/MerchantInvitation`:
    - campos: `MerchantId`, `Email` normalizado, `DisplayName`, `TokenHash`, 7 días, `UsedAt`, `RevokedAt`, `CreatedByUserId` y `MerchantMemberId`;
    - métodos: `Issue`, `IsUsable`, `IsOpen`, `MarkUsed` y `Revoke`.
  - `SystemSettings.MaxAdditionalSellers`.
  - `AuditAction.SellerInvited`, `SellerInvitationResent` y `SellerInvitationRevoked`, con su etiqueta en el admin.
- **Base**: migración `SellerInvitations`.
  - Tabla `MerchantInvitations`: hash único, una sola invitación abierta por `(MerchantId, Email)` (índice filtrado), FK `Restrict` y filtro de tenant.
  - Columna `SystemSettings.MaxAdditionalSellers` (3), con un check `>= 0`.
- **Emisión** (`Application/Merchants/ISellerInvitationActions`, `Infrastructure/Merchants/SellerInvitationActions`):
  - `InviteAsync` rechaza en estos casos:
    - nombre o correo inválidos;
    - correo que ya tiene cuenta;
    - plan sin vendedores adicionales;
    - activos + abiertas ≥ tope (P5, provisional hasta la 8.4).
  - Reenviar revoca la abierta del mismo correo.
  - Deja auditoría y manda el correo después del commit. Si el correo no sale, regresa la liga para «Copiar liga».
  - `RevokeAsync`.
  - Las dos toman `MerchantRowLock`, el candado del renglón del negocio, antes de contar.
- **Correo**: `Infrastructure/Email/SellerInvitationEmails`.
  - Asunto: «{Negocio} te invitó a cobrar con Local133».
  - Botón «Crear mi cuenta», vigencia en hora de México y pie «Si no conoces a {Negocio}…».
  - El negocio es `BusinessName`; si no hay, el nombre del dueño; si tampoco, «Un negocio».
- **Liga**: `/equipo/invitacion/{token}` (`InvitationLinksController.FollowSeller`).
  - Vigente ⇒ cookie `l133_inv` y Register.
  - Si no ⇒ vista `SellerUnusable`, también en `/equipo/invitacion/no-disponible`. No lleva a la lista de espera.
  - Con sesión ⇒ su inicio.
  - `noindex` y `no-store`.
  - La búsqueda está en `Web/Identity/SellerInvitations`, sin filtro de tenant.
- **Alta**: `AccountRegistration.CreateSellerAsync`, en una transacción.
  - Crea el usuario con el rol `Seller` y el login externo, revisa el tope con el negocio bloqueado, crea el `MerchantMember` y marca `UsedAt` y `MerchantMemberId` con un `ExecuteUpdate` condicional.
  - Si dos altas llegan con la misma liga (también con la violación del índice de usuario), solo pasa una y la otra recibe «Tu invitación venció o ya se usó», sin 500.
  - Mensajes en `SellerInvitationMessages`.
- **Register** (brinca el candado `InviteOnly`):
  - `_SellerInvitationNotice`;
  - nombre propuesto por el dueño, que la persona puede corregir;
  - correo de solo lectura (el servidor lo vuelve a fijar);
  - sin código de referido;
  - al terminar: sesión persistente y `/app/cobrar`.
  - Con una cookie de vendedor que ya no sirve: la borra y lleva a la página de no disponible.
- **ExternalLogin**:
  - el correo del proveedor debe ser el de la invitación. Sin correo también falla, porque la liga se puede copiar por WhatsApp;
  - si no coincide, o el correo ya tiene cuenta (P4), regresa a Register con el aviso;
  - una cuenta ya ligada entra como siempre.
- **Aviso de privacidad `2026-12-01`** (portada):
  - datos del vendedor adicional y la finalidad de su invitación;
  - el dueño ve su nombre, su correo y sus ventas;
  - `l133_inv` también guarda la invitación de un negocio.

## Pruebas

- **Unitarias**:
  - `Merchants/MerchantInvitationTests`;
  - `Common/InvitationTokenTests`;
  - las de `Waitlist/InvitationTests` pasan sin cambios.
- **Integración** (`[SqlServer]`):
  - `Merchants/SellerInvitationTests`:
    - correo, liga y auditoría;
    - reenviar y revocar;
    - Básico y vencido;
    - correo con cuenta;
    - P5;
    - correo caído;
    - liga vigente, vencida o inexistente y con sesión;
    - página de no disponible.
  - `Merchants/SellerSignUpTests`, con `Factory.InviteOnly`:
    - formulario;
    - alta completa;
    - correo alterado;
    - vencida al enviar;
    - usada;
    - tres altas simultáneas;
    - P4;
    - tope;
    - Básico;
    - proveedor con el mismo correo, con otro o sin correo;
    - P4 con proveedor.
  - Helpers nuevos en `WebTestBase.Sellers.cs`.
- **Resultados**:
  - unitarias: 890;
  - portada: 94;
  - integración: 1166 de 1169. Las 3 que fallan son las de `SubscriptionDailyJobTests` que fallan cualquier día 1 del mes (ver las bitácoras de la 8.1 y la 8.2); no tienen que ver con este cambio;
  - `has-pending-model-changes`: sin cambios.

## Revisión en navegador (Playwright)

- **Arranque**: el sitio corrió desde Bash con `Resend__ApiKey= Pey__ApiKey= Jobs__Enabled=false` y el registro en `InviteOnly` (el de `appsettings.json`). La migración se aplicó al arrancar.
- **Datos**:
  - Dos invitaciones sembradas con SQL para la dueña de prueba de la 8.2 («Tacos Playwright»), con tokens conocidos y su SHA-256: una vigente y una revocada.
  - Al terminar se borraron las invitaciones y el usuario del vendedor adicional.
- **Register del vendedor adicional** a 375, 768 y 1280 px:
  - aviso con el negocio, nombre propuesto y correo `readonly`;
  - sin código de referido y con el botón de Google;
  - sin scroll horizontal;
  - validación en cliente (nombre, contraseña y casilla) sin POST.
- El alta llevó a `/app/cobrar`.
- **Liga** ya usada y liga revocada ⇒ «Tu invitación venció o ya se usó» sin botón de lista de espera, a 375, 768 y 1280 px.
- **Con sesión**, la liga lleva a `/app/cobrar`.
- Consola sin errores ni advertencias (solo el aviso informativo de la PWA en «Más»), y log del sitio sin errores.

## Pendientes

- **El correo de invitación renderizado**: cubierto por las pruebas. Verlo en un buzón queda para la 8.4, cuando se emita desde la pantalla.
- **Alta con Google/Facebook reales**: requiere credenciales (pendiente de la 1.3). Cubierta con el proveedor falso.
- **P5 y P7**: se confirman en la 8.4.
