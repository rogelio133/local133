# Fase 8.4 — Pantalla del dueño «Vendedores adicionales»

**Fecha:** 2026-12-01 · **Diseño:** [actualizaciones/vendedores_adicionales_2026_12_01.md](../actualizaciones/vendedores_adicionales_2026_12_01.md) (§7, §10 y §11)

El dueño ya invita a sus vendedores adicionales desde `/app/vendedores` (tarjeta nueva en «Más») y los administra:
reenviar, revocar, desactivar, reactivar y cambiar nombre. El admin ajusta el tope en Parámetros.

**Decisiones confirmadas hoy**:
- **P3**: correo y, solo justo después de invitar o reenviar, la liga en pantalla con «Mandar por WhatsApp», «Copiar liga» y «Compartir». En la base queda el hash: después solo se puede reenviar.
- **P5**: las invitaciones pendientes vigentes cuentan contra el límite (invitar, reenviar una vencida y reactivar).
- **P7**: bajar el parámetro no desactiva a nadie; el dueño no invita ni reactiva hasta quedar dentro.
- **Desactivado no entra**: el login (contraseña y Google/Facebook) lo rechaza con «Tu acceso a este negocio está desactivado. Pídele a quien te invitó que te reactive.». Desactivarlo cierra su sesión actual.
- **Sin el plan** (Básico o vencido): aviso «Disponible con Pro» y la lista; se puede desactivar, revocar y cambiar nombres, pero no invitar, reenviar ni reactivar. Dado de baja: solo desactivar y revocar.
- **Cambiar nombre** entra en la 8.4; las ventas ya cobradas conservan el nombre anterior.

## Qué se hizo

- **Dominio**:
  - `MerchantMember.Rename(name)` (valida con `PersonName`, regresa `false` si no cambia).
  - `AuditAction.SellerDeactivated`, `SellerReactivated` y `SellerRenamed`, con su etiqueta en el admin.
  - `SystemSettingsRules`: `MaxAdditionalSellers` en `Fields`, `CopyValues`, `ValueOf` y `Validate` (0 a `MaxAdditionalSellersLimit` = 20). No está en los Términos.
- **Servicios**:
  - `SellerInvitationResult` pasó a `SellerActionResult`; mensajes en `Application/Merchants/SellerMessages` (públicos, para el sitio y las pruebas).
  - `ISellerInvitationActions.ResendAsync`: reenvía una abierta (vigente o vencida) con su correo y nombre; una usada o revocada se rechaza.
  - `InviteAsync` rechaza con el negocio dado de baja (`LockedMerchant` ahora trae el `Status`).
  - `ISellerMemberActions` (`Infrastructure/Merchants/SellerMemberActions`): `DeactivateAsync` (limpia `CurrentSessionId`), `ReactivateAsync` (plan, baja y límite) y `RenameAsync`. Todas con `MerchantRowLock` y auditoría.
  - `Infrastructure/Merchants/SellerLimit`: el conteo de activos + pendientes vigentes, compartido por invitar y reactivar.
- **Login**: `AppSignInManager.CanSignInAsync` y `Web/Identity/SellerAccess`. Login muestra el aviso solo con la contraseña correcta (con la equivocada, «Correo o contraseña incorrectos»); ExternalLogin lo manda al login con el aviso.
- **Pantalla** `/app/vendedores` (`SellersController`, `MerchantOwner`):
  - contador «2 de 3», formulario «Invitar» (nombre y correo, validación en cliente), tarjeta de la liga recién creada, lista de vendedores y de invitaciones con menú `⋮`, modales de cambiar nombre, desactivar y revocar (`wwwroot/js/sellers.js`), «Cómo funciona»;
  - PRG con toasts; el formulario inválido o rechazado responde 400 con el error (también cuando el formulario ya no se muestra porque se llegó al tope);
  - reenviar una vigente no ocupa lugar nuevo (`SellersViewModel.CanResend`).
- **Más**: tarjeta «Vendedores adicionales» (`data-more-sellers`, color vino en `$more-card-colors`), solo para el rol `Merchant`.
- **Admin**: «Vendedores adicionales por negocio (Prueba y Pro)» en Parámetros (`data-settings-sellers`), con auditoría.
- **Pruebas**: `Local133WebFactory.ResetAsync` regresa `MaxAdditionalSellers` a 3 en cada prueba (Respawn no toca `SystemSettings` y las pruebas de la 8.3 lo bajaban sin regresarlo).
- **Docs**: `docs/claude/vendedor.md`, `identity.md` y `admin.md`; `azure.md`.

## Pruebas

- **Unitarias**: `AdminPlanRulesTests` (rango de `MaxAdditionalSellers`, copia, cambios y fuera de los Términos).
- **Integración** (`[SqlServer]`):
  - `Merchants/SellersScreenTests` (nueva, 18 pruebas y 19 casos):
    - pantalla y contador; 403 al vendedor adicional y login al anónimo;
    - invitar desde el formulario (correo, liga una sola vez, toast, auditoría), formulario inválido (400), correo con cuenta, tope con el formulario oculto;
    - reenviar (revoca la anterior; una vencida necesita lugar; una revocada se rechaza) y revocar;
    - desactivar: sesión cerrada, cookie fuera, login con contraseña con el aviso (y sin él con la contraseña equivocada), login externo con el aviso;
    - reactivar dentro del límite y rechazado en el tope tras bajar el parámetro (P7), y sin el plan (Básico y vencido, que sí desactivan);
    - cambiar nombre con auditoría; aislamiento entre dueños (404); negocio dado de baja.
  - `Sales/SellerChargeTests`: cambiar el nombre no toca las ventas ya cobradas.
  - `Admin/SettingsTests`: guardar y auditar el parámetro, y su rango.
  - `Merchants/MoreTests`: la tarjeta nueva.
  - `Merchants/SellerAccessTests`: el desactivado ya no inicia sesión (antes entraba y caía en «Acceso denegado»).
- **Resultados**:
  - unitarias: 892;
  - portada: 94;
  - integración: 1190 de 1193. Las 3 que fallan son las de `SubscriptionDailyJobTests` que fallan cualquier día 1 del mes (ver las bitácoras de la 8.1 a la 8.3); no tienen que ver con este cambio. Después de los últimos ajustes de texto se volvieron a correr las 109 de vendedores adicionales, «Más» y Parámetros: todas pasan;
  - `has-pending-model-changes`: sin cambios.

## Revisión en navegador (Playwright)

- **Arranque**: desde Bash con `Resend__ApiKey= Pey__ApiKey= Jobs__Enabled=false Registration__Mode=Open`; sin migraciones nuevas.
- **Datos**: dueña nueva `duena84@prueba.mx` (registrada y confirmada con el correo de `App_Data/emails`). Juan aceptó la invitación de verdad con la liga. El tope y el plan vencido se pusieron con SQL. Para Parámetros se usó un admin temporal (`admin84@prueba.mx`, rol puesto con SQL) en vez de leer la contraseña del admin sembrado.
- **`/app/vendedores`**:
  - vacía con el formulario; validación en cliente (nombre con número y correo inválido) sin POST;
  - invitar ⇒ toast, tarjeta con la liga, «Copiar liga» (muestra «Liga copiada»), WhatsApp y Compartir; al recargar, la liga ya no aparece (P3);
  - alta de Juan con la liga ⇒ `/app/cobrar`;
  - listas con un nombre y un correo largos (se parten, sin scroll horizontal);
  - cambiar nombre (modal con el nombre puesto, foco y validación en cliente), reenviar (liga nueva, contador igual), revocar (modal), desactivar (modal) y reactivar;
  - tope (2 de 2): aviso en lugar del formulario y «Reenviar» de la vigente disponible;
  - plan vencido: aviso de Pro con «conserva su cuenta», sin contador, formulario ni reenviar; revocar sí.
- **Login** de Juan desactivado ⇒ «Tu acceso a este negocio está desactivado…».
- **Más**: tarjeta «Vendedores adicionales» con su color.
- **Admin `/admin/parametros`**: tarjeta nueva, error de rango en cliente (21), guardar con auditoría («2 → 3»).
- **Correo** de invitación renderizado a 375 px (asunto, saludo, vigencia, botón, liga y pie). El MCP no abre `file:`, así que se cargó su HTML en la página.
- 375 (capturas de la pantalla, las listas, el modal de revocar, el vencido, el login y el correo), 768 y 1280 px (captura de la pantalla y revisión de Parámetros): sin scroll horizontal, «Más» activa y nada tapado por la barra inferior.
- Consola sin errores ni advertencias; log del sitio sin errores ni 404.
- **Corregido en la revisión**:
  - el estado de la invitación terminaba en «p. m..»;
  - el toast de reenviar decía «invitamos»; ahora dice «reenviamos la invitación… la anterior ya no sirve».
- **Al terminar**: se detuvo el sitio y se borraron con SQL las invitaciones, el vendedor adicional, la suscripción sembrada y el admin temporal. La dueña `duena84@prueba.mx` queda, como la de la 8.2. El parámetro quedó en 3.

## Ajuste 2026-12-01 — «Invitar» en modal

- El formulario «Invitar a alguien» pasó de tarjeta a modal (`#invite-seller`), como «Invitar» de la lista de espera del admin: botón «Invitar» junto al contador (`data-sellers-invite-open`, solo con `CanAdd`), nombre con `autofocus`, validación en cliente y `data-reset-on-close` (se limpia al cerrar).
- `SellersController.Invite` ya no responde 400 con la vista: siempre PRG; el primer error (validación, correo con cuenta, tope, plan o baja) sale como toast de error. `SellersViewModel.Input` queda solo para los nombres y la validación de los campos.
- **Pruebas**: `SellersScreenTests` actualizadas (botón y modal en la pantalla; formulario inválido, correo con cuenta y tope ⇒ 302 y toast de error). Las 42 de `SellersScreenTests`, `SellerInvitationTests` y `MoreTests` pasan.
- **Playwright** (dueña nueva `duenamodal@prueba.mx`, confirmada con el correo de `App_Data/emails`): botón y modal a 375, 768 y 1280 px sin scroll horizontal y con «Más» activa; validación en cliente sin POST (nombre con número, correo inválido); al cerrar y volver a abrir, campos y errores limpios y foco en Nombre; invitar ⇒ toast, tarjeta de la liga y contador «1 de 3»; correo con cuenta ⇒ toast de error. Consola y log del sitio sin errores ni 404. Al terminar se borró con SQL la invitación de prueba; la dueña queda.
- **Observación**: el toast de error (no se cierra solo) queda encima del botón «Invitar» a 768 px y más, hasta cerrarlo con la ×. Es el comportamiento general de los toasts; no se cambió.

## Pendientes

- **Publicar con la 8.5**: hasta la 8.5 el vendedor adicional ve todas las ventas del negocio, aunque la pantalla ya dice «cada quien solo ve sus ventas».
- El «Más» del vendedor adicional (que hoy ve las tarjetas del dueño, salvo esta) y la tabla de planes sin «Próximamente» son de la 8.6.
- Ver el correo de invitación en un buzón real (requiere confirmación para el envío real).
