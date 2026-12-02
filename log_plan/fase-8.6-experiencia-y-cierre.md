# Fase 8.6 — Experiencia del vendedor adicional y cierre de la Fase 8

**Fecha:** 2026-12-01 · **Diseño:** [actualizaciones/vendedores_adicionales_2026_12_01.md](../actualizaciones/vendedores_adicionales_2026_12_01.md) (§9 y §10)

Hasta la 8.5 el vendedor adicional ya cobraba y solo veía sus ventas, pero sus pantallas eran las del dueño:
- la barra traía Inicio;
- «Más» tenía las tarjetas del dueño, que lo llevaban a «Acceso denegado»;
- Inicio mostraba el checklist, la tarjeta del plan y el nombre del dueño;
- los avisos de Cobrar ligaban a la cuenta bancaria o al plan;
- P6 solo salía como toast después de intentar cobrar.

Con la 8.6 tiene su propia experiencia, el admin ve a los vendedores adicionales de cada cliente, y la tabla de planes,
la portada y los Términos ya los anuncian. Con esto cierra la Fase 8.

**Decisiones confirmadas hoy:**
- Barra del vendedor adicional: **Cobrar · Ventas · Más**. Su Inicio sigue en `/app`, y se llega con el logo.
- **P9**: el recibo público no lleva «Te atendió».
- **P10**: el uso justo se cuenta por negocio e incluye las ventas de los vendedores adicionales. Ya funcionaba así; solo se documentó.
- **Términos**: Pro incluye hasta 3 vendedores adicionales; versión `2026-12-01`.

## Qué se hizo

### Vendedor adicional (área `Merchant`)

- **Barra** (`_MerchantLayout`): sin «Inicio» para el rol `Seller`, arriba (≥md) y abajo.
- **Inicio** (`HomeController.Index` ⇒ vista `SellerIndex`, `SellerHomeViewModel`):
  - «Hola, {primer nombre}» con el nombre de `MerchantMember.DisplayName`, y «Cobras para {negocio}»;
  - «Ya puedes cobrar» con el botón, o el aviso de Cobrar bloqueado;
  - su resumen del día, en el parcial `Home/_DaySummary`, que ahora comparte con el Inicio del dueño;
  - sin checklist, «Completa tu información», tarjeta del plan ni textos de la prueba.
- **Cobrar** (monto y carrito):
  - `BlockedNoticeFor(..., forSeller: true)`: avisos sin liga sobre «el negocio». Son «El negocio todavía no puede cobrar» (cuenta pendiente, en revisión, con error o inactiva), «…está suspendido» y «…está dado de baja». `ChargeBlockedNotice.LinkHref/LinkText` pasaron a ser opcionales, y el parcial nuevo `_ChargeBlocked` quita la duplicación de las dos vistas.
  - **P6 fijo**: `SellersNotIncluded` en los dos modelos pinta `_SellersNotIncluded` en lugar del formulario o del catálogo, con el mismo orden que `SaleCharging` (estatus > P6 > vencido > Pro requerido). El toast queda para un POST que llegue de todos modos.
  - Carrito con el catálogo vacío: «El negocio todavía no tiene productos» y «Cobrar por monto», sin «Agregar un producto».
- **Banner del plan** (`PlanBannerViewComponent`):
  - al vendedor adicional nunca le muestra los avisos de gracia o vencido del dueño, porque ligan a `/app/plan`;
  - sin `AllowsAdditionalSellers` muestra P6 (`Components/PlanBanner/SellersNotIncluded`) en Inicio, Ventas y Más. En Cobrar no, porque ahí ya va en lugar del formulario.
- **Corte con el plan vencido** (`CashCutLocked`): «El plan del negocio venció», sin «Elegir plan».
- **Más**:
  - las tarjetas del dueño (también «QR de tu puesto») solo se pintan con el rol `Merchant`;
  - el vendedor adicional ve «Contraseña y acceso», «Instalar app» y una tarjeta nueva, «Cerrar sesión» (`data-more-logout`, POST con antiforgery a `/Identity/Account/Logout`, color `logout` en `$more-card-colors`).

### Admin

- **Detalle del cliente, pestaña General**: tarjeta de solo lectura «Vendedores adicionales» (`data-customer-sellers`, solo si hay alguno o alguna invitación), con:
  - cada vendedor: nombre, correo, Activo/Desactivado, alta y baja;
  - las invitaciones sin aceptar: pendiente con su vigencia, vencida o revocada (las 20 más recientes).
- **Transacciones**: «· Cobró: {nombre}» en la lista y «Vendedor adicional» en el detalle, con el nombre guardado en la venta.
- **Auditoría**:
  - `AuditAction.SellerJoined`, que escribe `AccountRegistration.CreateSellerAsync` en la transacción del alta, con el vendedor adicional como actor. Etiqueta «Vendedor adicional dado de alta».
  - El título «Historial de cambios del admin» de la pestaña Plan pasó a «Historial de cambios», porque ya trae acciones del dueño y del vendedor adicional.

### Plan, portada y Términos

- **«Mi plan» y la lista de planes del checkout**: `MyPlanViewModel.FeaturesFor(maxAdditionalSellers)`. La fila «Vendedores adicionales» ya no es «Próximamente» y Pro dice «Hasta {N}» con `SystemSettings.MaxAdditionalSellers`.
- **Portada**:
  - sin la cápsula «Vendedores adicionales» en Herramientas;
  - en la tabla, la fila «Vendedores adicionales con su propia cuenta» (— / «Hasta 3»), y «Próximamente: QR impreso del puesto y reportes»;
  - en la tarjeta Pro, «Hasta 3 vendedores adicionales».
- **Términos `2026-12-01`** (§3):
  - Pro incluye hasta 3 vendedores adicionales;
  - párrafo nuevo con qué pueden y qué no pueden hacer, que el dueño responde por el uso de su cuenta, y que en Básico o con el plan vencido conservan su cuenta pero no cobran.
  - Nadie vuelve a aceptar: la versión nueva se guarda en registros y pedidos nuevos.

### Docs

- `docs/claude/vendedor.md`: experiencia del vendedor adicional y «Más».
- `admin.md`: lista de `AuditAction`, la tarjeta del detalle y transacciones.
- `suscripciones.md`: `FeaturesFor(max)` y P10.
- `portada.md`: tabla y cápsulas.
- `identity.md`: auditoría del alta.
- El diseño, con P9 y P10 confirmadas y las notas de la 8.6, y `azure.md`.

## Pruebas

- **Integración nueva**:
  - `Merchants/SellerExperienceTests` (12 casos):
    - barra de 3 (y de 4 para el dueño);
    - «Más» y «Cerrar sesión», que lo saca;
    - Inicio con nombre, negocio y resumen, sin ligas del dueño;
    - negocio en revisión, suspendido o dado de baja: aviso sin liga en Inicio, Cobrar y carrito;
    - P6 con Básico y con el plan vencido: aviso fijo una sola vez y nunca el banner del dueño;
    - corte con el plan vencido;
    - gracia de Pro sin banner y cobrando;
    - catálogo vacío.
  - `Admin/AdminSellersTests` (3): la tarjeta con activo, desactivado e invitaciones pendiente, vencida y revocada; sin vendedores no se pinta; «Cobró» en la lista y el detalle.
- **Integración ampliada**:
  - `Merchants/SellerSignUpTests`: auditoría `SellerJoined` con contraseña y con proveedor; las altas revertidas no la dejan;
  - `Subscriptions/PlanAccessTests`: la fila sin «Próximamente», con «Hasta 3» y, tras cambiar el parámetro, «Hasta 5» en «Mi plan» y en el checkout.
- **Portada**:
  - `LandingPageTests`: 12 filas, la fila nueva con `SystemSettings.DefaultMaxAdditionalSellers` y las cápsulas;
  - `LegalPagesTests`: «hasta 3 vendedores adicionales» e «invitar hasta 3 personas».
- **Resultados**:
  - unitarias: 892, en verde;
  - integración: 1216 de 1219. Las 3 que fallan son las de `SubscriptionDailyJobTests` que fallan cualquier día 1 del mes (ver las bitácoras de la 8.1 a la 8.5); no tienen que ver con este cambio. Después de los últimos ajustes de vistas se volvieron a correr las 92 de las clases tocadas: todas pasan;
  - portada: 95, en verde;
  - `has-pending-model-changes`: sin cambios.

## Revisión en navegador (Playwright)

- **Arranque**: desde Bash, con `Resend__ApiKey= Pey__ApiKey= Jobs__Enabled=false Registration__Mode=Open`. Sin migraciones nuevas.
- **Datos**:
  - dueña nueva `duena86@prueba.mx` (registrada y confirmada con el correo de `App_Data/emails`);
  - negocio «Tamales Doña Marta» con una cuenta bancaria **falsa** puesta con SQL («LOCAL-8-6-NO-PEY», nunca llegó a Pey);
  - Juan dado de alta con la liga real de la invitación;
  - plan vencido, una venta de Juan y dos invitaciones puestas con SQL;
  - admin temporal `admin86@prueba.mx`, con el rol puesto con SQL.
- **Vendedor adicional**:
  - 375 px: Cobrar con el negocio en revisión («El negocio todavía no puede cobrar», sin liga), Inicio en revisión y activo, «Más», carrito vacío, Cobrar con P6, Ventas con el banner P6, corte con el plan vencido y «Mi cuenta» (solo Perfil, Correo, Contraseña y Cuentas externas);
  - 768 px: «Más», Inicio con P6 y Cobrar con P6;
  - 1280 px: carrito con P6 y «Más»;
  - «Cerrar sesión» desde «Más» lleva a la portada sin sesión.
  - En todas: barra Cobrar · Ventas · Más con la pestaña correcta y ninguna liga a pantallas del dueño.
- **Dueña**: «Mi plan» con «Vendedores adicionales — Hasta 3» sin «Próximamente», sus 4 pestañas y su «Más» completo (375 px).
- **Admin**:
  - detalle del cliente a 375, 768 y 1280 px;
  - transacciones (fila y detalle) e historial con «Vendedor adicional dado de alta» a 375 px.
- Sin scroll horizontal. Consola sin errores ni advertencias. Log del sitio sin errores.
- **Corregido en la revisión**:
  - el aviso de P6 dejaba un margen de más dentro del panel de Cobrar: el margen pasó al banner;
  - «Sal de tu cuenta en este celular» pasó a «…en este dispositivo», porque también se ve en tablet y escritorio;
  - las insignias «Desactivado», «Vencida» y «Revocada» del admin salían azules (`secondary` es el azul lona): ahora son `text-bg-light border`, como los estados apagados del admin.
- **Al terminar**: se detuvo el sitio y se borraron con SQL el vendedor adicional, las invitaciones, la venta, el plan, la cuenta falsa, la auditoría del negocio de prueba y el admin temporal. La dueña `duena86@prueba.mx` queda sin cuenta bancaria, como las de la 8.2 y la 8.4.
- **Portada** (levantada aparte en `:5241`; el usuario detuvo la que corría en Visual Studio):
  - Herramientas: solo «QR impreso del puesto» y «Reportes» en «Próximamente» (375 px);
  - Precios:
    - la tabla con «Vendedores adicionales con su propia cuenta — Hasta 3» (375 y 768 px), sin scroll dentro de la tabla;
    - la tarjeta Pro con «Hasta 3 vendedores adicionales» (375 px);
    - a 1280 px las tres tarjetas siguen alineadas, con los botones a la misma altura;
  - Términos `2026-12-01` §3 con el párrafo nuevo (768 px), sin scroll horizontal a 375 y 1280 px.
  - Consola sin errores ni advertencias.

## Pendientes

- Ninguno propio de la 8.6.
- **Publicar junto con la 8.4 y la 8.5**, y la portada junto con el portal (Términos `2026-12-01`).
- Siguen los de la Fase 8 que requieren servicios reales:
  - el correo de invitación en un buzón real y el alta con Google/Facebook reales (8.4);
  - `SessionEnded` en la pantalla del QR (8.1).
