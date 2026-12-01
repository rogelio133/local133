# Ajustes 2026-11-30: buscadores, chips de filtros, logo en Clientes, portada y pago antes del primer cobro

**Estado:** ✅ terminado 2026-11-30 · [← Plan](../PLAN_DESARROLLO.md)

Lo que se pidió:
1. En los buscadores (como el de la lista de espera), que el placeholder diga lo mismo que la etiqueta y quitar la etiqueta.
2. Chips de filtros: una fila con scroll en el celular y el borde derecho difuminado, áreas táctiles de 44 px, contadores discretos (los que están en 0, atenuados) y «Todas» al principio.
3. En `/lista-de-espera/listo`, la palomita verde al doble de tamaño.
4. Que una persona que se acaba de registrar pueda pagar su plan.
5. En `/Identity/Account/RegisterConfirmation`, el pie de Términos y Aviso no estaba centrado.
6. En el listado de clientes del admin, el logo en pequeño si lo tienen.
7. En la portada, el encabezado siempre visible y la opción del menú que cambie de color al pasar por su sección.
8. En «Cómo funciona», cambiar «Banxico revisa tu cuenta para CoDi» por un verbo que no asuste: Banxico habilita la cuenta.
9. Todas las ligas a Términos y Aviso de privacidad, en otra pestaña.

## Decisiones (confirmadas con el usuario)
- **Buscadores**: «Buscar por …» con lo que se busca (p. ej. «Buscar por nombre, negocio o correo»), no solo «Buscar». La etiqueta queda como `aria-label`.
- **Punto 4**: la prueba de 15 días **sigue empezando con el primer cobro** y lo pagado se encadena al terminarla. Ejemplo: paga Pro 1 mes el 1/dic y cobra por primera vez el 5/dic ⇒ prueba del 5 al 19 de dic, Pro pagado del 20 de dic al 19 de ene. Si nunca cobra, lo pagado no corre.
- Decisiones propias:
  - Antes del primer cobro se paga **una sola vez**: con un pago esperando la prueba, el checkout dice «Ya pagaste tu plan…» y no crea otro cargo.
  - Se conserva el invariante «sin suscripción hasta el primer cobro» (`TrialStartedAt` y `ProUntil` no admiten nulos): el cargo queda `Paid` sin periodo y `TrialStarter` lo aplica al empezar la prueba. El fundador se asigna en ese momento; si ya no quedan lugares, se abona sin número (el caso que ya existía). El referido califica al pagar, para que el descuento de bienvenida no se repita.
  - Chips: los tres grupos que hay (lista de espera, Ventas y categorías) usan un solo componente. Los contadores de Webhooks (fallidos/atorados) no son filtros y no se tocaron. En la lista de espera, «Todas» va primero pero sin estatus en la URL siguen saliendo las pendientes.
  - Punto 8: también la pregunta frecuente «¿Cuánto tarda…?» decía «Banxico revisa tu CLABE»; se cambió igual.
  - Punto 9: también las ligas cruzadas dentro de Términos y Aviso.
  - Términos `2026-11-30` (§4 y «Cuándo puedes comprar»): se puede comprar antes del primer cobro, una vez. Nadie reacepta: la versión nueva se guarda en registros y pedidos nuevos.

## Qué se hizo
- **Buscadores** (admin: Clientes, Transacciones, Pagos de suscripción, Webhooks y Lista de espera): sin `<label>` visible, `placeholder` = `aria-label`. Los del vendedor y la tienda ya no tenían etiqueta visible.
- **Chips** (`.filter-chips`/`.filter-chip`/`.filter-chip-count` en `Styles/site.scss`, en lugar de `.category-chips`): fila sin salto ni barra, 44 px de alto, `mask-image` al borde derecho con `.has-more`, contador al 75 % y al 45 % en 0. `wwwroot/js/filter-chips.js` (en `_Scripts`) pone `.has-more` mientras quedan chips a la derecha y centra el activo; `product-search.js` lo llama al cambiar el fragmento.
- **`/lista-de-espera/listo`**: `.waitlist-done-icon` de 5rem (antes `fs-1`, 2.5rem).
- **Pago antes del primer cobro**:
  - Dominio: `PurchaseWindow` abre en `Onboarding` (se borró `PurchaseAvailability.Closed`) y `SubscriptionOrderTimeline.AfterTrial`.
  - Application: `SubscriptionPaymentResult.Credited` con `PeriodId`/`ProUntil` opcionales (`AwaitingTrial`) y `SubscriptionPaymentCredited` con fechas opcionales.
  - Infraestructura: `SubscriptionCheckout` cotiza con una suscripción vacía y bloquea el segundo pedido (`AwaitingTrialMessage`; se borró `NotStartedMessage`). `SubscriptionCrediting.CreditAsync` difiere el abono sin suscripción y separa `ApplyAsync`. `TrialStarter` aplica los cargos pagados sin periodo antes de los premios pendientes. El correo, la bitácora del admin y el resultado del webhook tienen su variante.
  - Web: «Mi plan» en onboarding con «Adquirir plan» o `data-plan-awaiting-trial`; checkout con «Empieza al terminar tu prueba», la nota de la prueba y el resumen sin «Del … al …»; confirmación y comprobante con «Empieza cuando termine tu prueba…».
- **RegisterConfirmation**: la columna abría con `<b class="col-…">` y cerraba con `</div>`; el `<b>` abierto rompía el `<main>` y el navegador lo arrastraba al pie. Ahora es `<div>`.
- **Logo en Clientes**: `CustomerRow.LogoUrl` y `GET /admin/clientes/{id}/logo?v=` (rol Admin, `IFileStorage`, caché privada inmutable); imagen de 40 px junto al nombre.
- **Portada**: `.site-header` `sticky` (sin JS deja de serlo), `--site-header-height` medido por `landing.js` para `scroll-padding-top`, e `initScrollSpy` con `.is-current`/`aria-current="location"` (barra rosa debajo en escritorio, a la izquierda en el panel).
- **Textos**: «Banxico habilita tu cuenta para cobrar con CoDi®…» (Cómo funciona) y «Banxico habilita tu CLABE para cobrar con CoDi®…» (preguntas).
- **Ligas legales**: `target="_blank" rel="noopener"` en el pie del portal, el pie de la portada y las ligas cruzadas de las legales.
- Docs: `suscripciones.md` («Pago antes del primer cobro»), `vendedor.md` (chips), `admin.md` (logo y buscadores), `portada.md` (encabezado fijo y ligas); `azure.md`.

## Pruebas
- Nuevas: `Subscriptions/OnboardingPaymentTests` (paquetes y resumen en onboarding; pago que espera la prueba, correo, «Mi plan», comprobante y segundo pedido bloqueado; primer cobro que empieza la prueba y encadena Pro o Básico, con fundador), `CustomerPlanTests.Abonar_a_mano_antes_del_primer_cobro…`, `CustomersTests.El_listado_muestra_el_logo…`, `AdminWaitlistTests.Los_chips_de_estatus…`, `PurchaseWindowTests.En_el_onboarding_esta_abierta…` y `SubscriptionOrderTests.Antes_de_la_prueba…`.
- Ajustadas: las que esperaban el bloqueo del onboarding (`CheckoutTests`, `MyPlanTests`, `TrialTests`), las de las ligas legales (`LegalLinksTests`, `LegalPagesTests`, `LandingPageTests`: las legales son las únicas ligas con `_blank`) y la clase del chip en `ProductCategoryTests`. `StoreLogoAsync` y `SubscriptionOfAsync` pasaron a `SaleFlowTestBase`.
- Resultado: unitarias 846/846, portada 94/94, integración 1055/1055 (la única falla de la primera corrida era la comparación del correo con `HtmlEncode`; se corrigió y el bloque de suscripciones y admin, 89 pruebas, volvió a pasar). `dotnet build` sin advertencias; `has-pending-model-changes`: sin cambios (no hay migración).

## Revisión en el navegador (Playwright, 375 / 768 / 1280)
- Portada: encabezado fijo; «Cómo funciona», «Herramientas», «Precios» y «Preguntas» se marcan al llegar a su sección y ninguna en el hero ni en «Tu dinero»; las anclas se detienen debajo del encabezado; panel del celular con la sección actual; texto nuevo. Se corrigió: la barra con `box-shadow inset` se cambió por un `background` de 3 px. Términos `2026-11-30` a 768 con el texto nuevo y las ligas en otra pestaña.
- Admin: lista de espera (chips de 44 px, «Todas» primero, difuminado a 375 que no sale a 1280, contador en 0 al 45 %), buscadores sin etiqueta (lista de espera, Clientes, Transacciones, Pagos de suscripción, Webhooks), Clientes con el logo a 375 y 768.
- Vendedor recién registrado (invitado desde la lista de espera, correo en `App_Data/emails`): «Mi plan» con «Adquirir plan», paso 1 con «Empieza al terminar tu prueba» y resumen con la línea de la prueba (en local sale el aviso de HTTPS: no se llamó a Pey). Chips de categorías (difuminado que se quita al final; tras filtrar por AJAX el activo queda a la vista) y de Ventas a 375, 768 y 1280.
- `/lista-de-espera/listo`: palomita de 80 px. `RegisterConfirmation`: pie centrado y sin negritas a 375 y 1280. Pie del portal con `_blank`.
- Consola sin errores ni 404; sin scroll horizontal en ninguna pantalla revisada.

## Pendientes
- Revisión legal de los Términos `2026-11-30` (pago antes del primer cobro).
- Pago real de un link antes del primer cobro y primer cobro real que encadene lo pagado (requiere Pey real; las pruebas de integración lo cubren con el doble).
- A 375 los placeholders largos del admin («Buscar por correo o nombre») se cortan dentro del campo; es el comportamiento normal del campo y no se cambió.
