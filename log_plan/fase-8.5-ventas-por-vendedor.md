# Fase 8.5 — Ventas por vendedor

**Fecha:** 2026-12-01 · **Diseño:** [actualizaciones/vendedores_adicionales_2026_12_01.md](../actualizaciones/vendedores_adicionales_2026_12_01.md) (§8, D3)

Desde la 8.2 la venta guarda quién la cobró, pero el vendedor adicional seguía viendo todas las ventas del negocio. Con
la 8.5 ve **solo lo suyo**. El dueño ve todo y, si tiene vendedores adicionales, puede filtrar por cada uno y sabe quién
cobró cada venta. Pey, la metadata, el webhook y la conciliación no cambian. Tampoco hay migración: las columnas llegaron
en la 8.2.

**Decisiones confirmadas hoy:**
- **Corte del dueño**: el total del negocio con la sección «Por vendedor», más chips `?vendedor=` para ver el corte de
  una sola persona.
- **Historial del dueño**: los chips «Vendedor» y el nombre de quien cobró solo aparecen si el negocio tiene al menos un
  vendedor adicional (activo o desactivado). Las tarjetas «hoy» siguen siendo del negocio completo.

## Qué se hizo

- **Alcance** (`Areas/Merchant/Services/SaleSellerScope.cs`):
  - Es un filtro **explícito** en Web, no un filtro global de EF. La razón: en la petición del vendedor adicional
    también corren el folio consecutivo, el uso justo, `ChargeLimitAlerts` y `TrialStarter`, que tienen que ver todo el
    negocio.
  - `SellerFilter`: Todos · Dueño · Miembro(id).
  - `SellerFilters`: lee `?vendedor=todos|yo|{id}` (un id ajeno cuenta como «Todos») y da las etiquetas y las opciones.
  - `SalesViewer`: sale de `ITenantContext.MemberId`. Para el vendedor adicional, `Effective(...)` siempre devuelve lo
    suyo.
  - `VisibleTo(tenant)`: para buscar una sola venta.
  - `BySeller(...)`: en ventas y en pagos.
- **Vendedor adicional**:
  - historial, búsqueda, resumen del día (en Ventas y en Inicio) y corte solo con lo que él cobró; su `?vendedor=` se
    ignora;
  - en la venta de otro (incluida una del dueño) recibe 404: detalle, `/app/ventas/{id}/whatsapp`,
    `/app/cobrar/venta/{id}` y `/api/sales/{id}`;
  - ya no ve el botón «Exportar a Excel» (antes lo veía y le daba «Acceso denegado»);
  - su corte dice «Vendedor: Juan Pérez» en el encabezado y en el mensaje.
- **Dueño**:
  - segunda fila de chips con ícono de persona: Todos · Tú · cada vendedor adicional, con «(desactivado)» si aplica;
  - la búsqueda, las fechas, los chips de estatus y el Excel conservan el `?vendedor=`;
  - cada fila del historial muestra quién la cobró («Tú» o el nombre guardado en la venta) en un renglón propio;
  - el detalle de la venta de un vendedor adicional muestra «Cobró».
- **Corte del dueño**:
  - con el filtro «Todos», la sección «Por vendedor» (`data-cash-cut-by-seller`): «Tú» y cada activo, aunque esté en
    cero; un desactivado solo si cobró ese día;
  - en el mensaje de WhatsApp el dueño aparece con su nombre (`OwnerName`, o «Dueño»);
  - con el filtro, el corte de esa persona: «Vendedor: X», y las flechas, el día y las ligas «Ver» conservan el filtro.
- **Excel** (solo el dueño): columna «Vendedor» después de «Origen», con el nombre guardado en la venta o el del dueño.
  Respeta `?vendedor=`.
- **Tiempo real**:
  - `ISaleNotifier.PaymentReceivedAsync` recibe el `sellerMemberId`, que `PaymentRecorder` pasa desde la venta;
  - `SignalRSaleNotifier` avisa a `merchant-{id}` y, si la cobró un vendedor adicional, también a `member-{id}`;
  - en `SalesHub`, el rol `Seller` entra solo a `member-{id}` (sin el claim `local133:member_id`, `Abort`) y el dueño a
    `merchant-{id}`. Los dos siguen entrando a `session-{sid}`.

## Pruebas

- **Nuevas**:
  - `Sales/SellerSalesTests` (`SqlServer`), 7 pruebas:
    - el vendedor adicional solo ve lo suyo en lista, búsqueda, resumen, Inicio y corte, y no ve el Excel;
    - recibe 404 en las ventas ajenas (también la del dueño) en las cuatro rutas;
    - el dueño ve chips, etiquetas, «(desactivado)» y «Cobró»; el filtro `yo`/`{id}` funciona y un id ajeno cuenta
      como «Todos»;
    - el dueño sin vendedores adicionales ve Ventas como antes;
    - el corte del dueño: desglose, mensaje y filtro por persona (flechas y ligas);
    - el Excel lleva la columna y respeta el filtro.
  - `SellerFiltersTests`: sin base, corre en CI.
  - `SalesHubTests`: el pago de un vendedor adicional llega al dueño y a él, no a otro vendedor adicional; el vendedor
    adicional no recibe los pagos del dueño; el notificador registra el `SellerMemberId`.
- **Ajustadas**:
  - `RecordingSaleNotifier` guarda `(MerchantId, SaleId, SellerMemberId)`, y se actualizaron sus 4 usos;
  - `SalesWorkbookTests` y `SalesExportTests`: columna nueva;
  - `SellerAccessTests.Ve_las_ventas_que_cobro_y_no_las_de_otro_negocio`: antes esperaba que el vendedor adicional
    viera una venta del dueño;
  - `InsertSaleAsync` recibe `sellerMemberId`.
- **Resultados**:
  - unitarias 892 y portada 94 en verde;
  - integración 1200 de 1204. Las 4 que fallan son la de `SellerAccessTests`, ya corregida (las 93 de las clases
    afectadas pasan después), y las 3 de `SubscriptionDailyJobTests` que fallan cualquier día 1 del mes (ver la
    bitácora de la 8.1). Ninguna tiene que ver con este cambio;
  - `has-pending-model-changes`: sin cambios. Compilación sin advertencias.

## Revisión en navegador (Playwright)

- **Arranque**: el sitio corrió desde Bash con `Resend__ApiKey= Pey__ApiKey= Jobs__Enabled=false Registration__Mode=Open`.
- **Datos**:
  - Se registró la dueña `duena85@prueba.mx`, confirmada con el correo de `App_Data/emails`.
  - Quedó activa con una cuenta bancaria **falsa** («LOCAL-8-5-NO-PEY», nunca llegó a Pey).
  - Invitó a Juan desde `/app/vendedores`, y Juan se dio de alta con la liga.
  - Se insertaron 4 ventas y sus pagos por SQL: dos de la dueña (una pagada y una vencida) y dos de Juan (una pagada al
    celular y una pendiente).
- **Juan** (375, 768 y 1280 px):
  - Ventas con sus 2 ventas y su resumen ($45.50), sin chips de vendedor;
  - 404 en el detalle, el QR y la API de las ventas de la dueña;
  - corte con «Vendedor: Juan Pérez»;
  - la pantalla del QR de su venta pendiente carga y se conecta al hub sin errores.
- **Dueña** (375, 768 y 1280 px):
  - Ventas con las 4 ventas, chips «Todos · Tú · Juan Pérez» y quién cobró cada una;
  - el filtro por Juan conserva el vendedor en los chips de estatus, la búsqueda, las fechas y el Excel;
  - el detalle muestra «Cobró: Juan Pérez»;
  - el corte muestra «Por vendedor» y el mensaje lleva «Rosa Méndez: $120.00 (1)»;
  - el corte filtrado a Juan conserva el filtro en las flechas y en «Ver».
- En todas las pantallas: sin scroll horizontal y nada tapado por la barra inferior.
- La consola solo mostró los 404 que se provocaron a propósito; el log del sitio quedó sin errores.
- **Corregido en la revisión**:
  - el vendedor adicional veía «Exportar a Excel»;
  - a 375 px, las filas de chips «Todas» (estatus) y «Todos» (vendedor) se confundían: los chips de vendedor llevan
    ahora un ícono de persona;
  - el nombre de quien cobró se cortaba en el renglón de folio y hora («· Ju…»): pasó a su propio renglón.
- **Al terminar**: se detuvo el sitio y se borraron con SQL las ventas, los pagos, la cuenta falsa, la invitación y a
  Juan. La dueña quedó como `PendingBankAccount`, igual que las de la 8.2 y la 8.4.

## Pendientes

- Ninguno propio de la 8.5.
- P9 (recibo sin «Te atendió») y P10 (uso justo por negocio) no se usaron: siguen como propuestas.
- Lo que sigue es la 8.6: la barra y Más del vendedor adicional, el aviso de P6, el detalle en el admin y la columna
  «Vendedor» opcional en Transacciones.
