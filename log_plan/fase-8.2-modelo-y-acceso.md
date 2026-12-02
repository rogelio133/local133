# Fase 8.2 — Modelo y acceso de los vendedores adicionales

**Fecha:** 2026-12-01 · **Diseño:** [actualizaciones/vendedores_adicionales_2026_12_01.md](../actualizaciones/vendedores_adicionales_2026_12_01.md) (§3, §5, §6 y §8)

La base para que un negocio tenga **vendedores adicionales** (rol `Seller`): el modelo, el rol, los claims, el tenant y
la autorización por políticas. Todavía no hay forma de crear uno desde la app: la invitación llega en la 8.3 y la
pantalla del dueño en la 8.4. Por eso, hasta entonces, los vendedores adicionales solo existen en las pruebas.

**Decisiones confirmadas hoy** (pasaron de propuestas a confirmadas en el diseño):
- **P6**: con Básico o con el plan vencido, el vendedor adicional entra y lee, pero no cobra.
- **P8**: `MerchantStatus` manda también sobre él.
- **P11**: el folio sigue siendo del negocio.

## Qué se hizo

- **Dominio**:
  - `Merchants/MerchantMember`:
    - campos: `MerchantId`, `UserId`, `DisplayName` (reglas de `PersonName`), `IsActive`, `CreatedAt`, `DeactivatedAt` e `InvitedByUserId`;
    - métodos: `Create`, `Deactivate(now)` y `Reactivate()`, idempotentes y con resultado `bool`.
  - `Sale.SellerMemberId` y `Sale.SellerName` (copia del nombre). Los llenan `Sale.StartDirect/StartPush(..., seller)`; los dos nulos = el dueño.
  - `PlanEntitlements.AllowsAdditionalSellers`: Prueba, Pro, Onboarding y gracia de Pro sí; Básico, gracia de Básico y Vencido no.
- **Base** (migración `AdditionalSellersModel`):
  - tabla `MerchantMembers`, con índice único en `UserId` (un usuario, un negocio), índice `(MerchantId, IsActive)`, FK `Restrict` y filtro de tenant;
  - columnas en `Sales`, con FK a `MerchantMembers`;
  - rol `Seller` sembrado (`IdentityRoleConfiguration.SellerRoleId`).
- **Claims y tenant**:
  - Claims (`AppClaimsPrincipalFactory`): el vendedor adicional **activo** recibe el `merchant_id` de su negocio y `local133:member_id`; el desactivado, ningún claim de negocio.
  - `HttpTenantContext`: da alcance con `Merchant` o `Seller`, y `ITenantContext.MemberId` es nuevo.
  - `CurrentMerchant` resuelve el negocio por el claim, ya no por `Merchant.UserId`.
- **Políticas** (`Web/Identity/AuthorizationPolicies`):
  - `MerchantArea` (dueño o vendedor adicional): Cobrar, Ventas, Inicio, Más, la API de ventas y el hub.
  - `MerchantOwner` (solo el dueño): lo demás del área y la exportación a Excel.
  - Las dos exigen el claim del negocio.
  - Se reemplazaron los 13 `[Authorize(Roles = Roles.Merchant)]`.
- **Fotos del catálogo**: `/app/productos/{id}/foto` y `/foto/miniatura` pasaron a `ProductPhotosController` (`MerchantArea`), con las mismas rutas. Sin eso, el carrito del vendedor adicional saldría con imágenes rotas.
- **Cobro** (`SaleCharging`):
  - quién cobra se resuelve por el `UserId`, no por el claim: un vendedor adicional desactivado después de entrar ya no cobra;
  - sin `AllowsAdditionalSellers` ⇒ `CreateSaleResult.SellersNotIncluded`, que se muestra como toast con «El plan del negocio no incluye vendedores adicionales.». No guarda nada ni llama a Pey;
  - la venta guarda quién la cobró;
  - al cancelar, un vendedor adicional solo encuentra sus propias ventas;
  - Pey, la metadata y el webhook no cambian.
- **`PostLoginRedirect`**: el vendedor adicional va a `/app/cobrar`. Su `returnUrl` solo se respeta en:
  - `/app` y `/app/mas` exactos;
  - `/app/cobrar…` y `/app/ventas…`;
  - `/Identity/Account/Manage…`.

### Ajustes respecto al diseño (anotados en él)

- El número máximo de vendedores adicionales no va en `PlanEntitlements`, sino en `SystemSettings` (8.4). Aquí solo se agregó el `bool`.
- **Adelantado a la 8.2**:
  - la atribución de la venta (estaba en la 8.5);
  - la regla de cancelar solo las ventas propias.
- `ProductPhotosController` no estaba en el diseño.

### Lo que sigue igual hasta la 8.5/8.6

El vendedor adicional ve, como el dueño:
- todas las ventas del negocio (historial, detalle, corte, `/api/sales/{id}`);
- el grupo `merchant-{id}` del hub;
- la barra y «Más» completas. Las tarjetas del dueño lo llevan a «Acceso denegado».

Esto no es un riesgo en producción mientras no existan vendedores adicionales, es decir, hasta la 8.4. Conviene publicar la 8.5 antes o junto con la 8.4.

## Pruebas

- **Unitarias**:
  - `Merchants/MerchantMemberTests`;
  - `Sales/SaleSellerTests`;
  - `AllowsAdditionalSellers` por estado del plan en `PlanEntitlementsTests`.
- **Integración**:
  - `Merchants/SellerAccessTests`:
    - login y `returnUrl`;
    - 200 en las pantallas de `MerchantArea` y «Acceso denegado» en las del dueño y del admin; 403 en la API de cargos;
    - POST a Productos rechazado;
    - desactivado fuera;
    - aislamiento entre negocios (vista y API);
    - fotos del carrito;
    - `HttpTenantContext` con un `Seller`.
  - `Sales/SellerChargeTests`:
    - cobro por QR y por celular con la cuenta del negocio y el folio compartido;
    - Básico y vencido no cobran, y al volver a Pro sí;
    - suspendido o dado de baja no cobra;
    - desactivado después de entrar no cobra;
    - cancelación.
  - `Identity/MerchantAuthorizationTests` (por reflexión, corre en CI): cada controlador del área lleva su política, ninguno usa `Roles = Merchant` y el Excel es solo del dueño.
  - Casos del vendedor adicional en `PostLoginRedirectRulesTests`.
  - Helpers en `WebTestBase.Sellers.cs`: `CreateSellerAsync`, `SetSellerActiveAsync` y `SellerClientAsync`.
  - `FixedTenant` de tres pruebas con `MemberId`.
- **Resultados**:
  - las pruebas nuevas, 113 de integración y 30 unitarias filtradas, pasan;
  - suite completa: unitarias 867 y portada 94 en verde; integración 1142 de 1145. Las 3 que fallan son las de `SubscriptionDailyJobTests` que fallan cualquier día 1 del mes (ver la bitácora de la 8.1) y no tienen que ver con este cambio;
  - `has-pending-model-changes`: sin cambios.

## Revisión en navegador (Playwright)

- **Arranque**: el sitio corrió desde Bash con `Resend__ApiKey= Pey__ApiKey= Jobs__Enabled=false Registration__Mode=Open`.
- **Datos**:
  - Se registró una dueña de prueba, se confirmó con el correo de `App_Data/emails` y creó un producto con foto.
  - El vendedor adicional se sembró con SQL en la base local: usuario, rol `Seller` y `MerchantMember`.
  - El negocio quedó activo con una cuenta bancaria **falsa** («LOCAL-8-2-NO-PEY», nunca llegó a Pey).
  - Al terminar se borraron el vendedor adicional y la cuenta falsa.
- **Vendedor adicional**:
  - el login con `ReturnUrl=/app/productos` cayó en `/app/cobrar`;
  - el carrito muestra la miniatura del producto a 375, 768 y 1280 px, sin scroll horizontal y con «Cobrar» como pestaña activa;
  - `/app`, `/app/ventas`, `/app/ventas/corte` y `/app/mas` responden 200;
  - `/app/productos`, `/app/plan` y `/app/mi-informacion` llevan a «Acceso denegado» (captura a 1280 px).
- **Dueña**: sigue entrando a todo (13 rutas en 200, también la miniatura).
- Consola sin errores ni advertencias; log del sitio sin errores.

## Pendientes

- Ninguno propio de la 8.2.
- El aviso fijo de P6 en Cobrar y la experiencia del vendedor adicional (barra, Más, Inicio) son de la 8.6.
- Los filtros por vendedor son de la 8.5.
