# Ajustes 2026-11-28: ventana de compra, un botón en «Mi plan» y conversión 1 a 1

**Estado:** ✅ terminado 2026-11-28 · [← Plan](../PLAN_DESARROLLO.md)

Lo que se pidió:
1. Con plan Básico o Pro vigente no se puede renovar hasta estar dentro de los 3 días antes de vencer (mensual) o de los 15 días antes (anual).
2. Al subir de Básico a Pro, los días de Básico que quedan se vuelven días de Pro. Al bajar de Pro a Básico, se conservan los días de Pro y Básico empieza al terminar.
3. En `/app/plan`, un solo botón a la lista de planes:
   - dice «Adquirir plan» en la prueba y «Renovar plan» en los demás casos;
   - aparece siempre en la prueba, 3 días antes de vencer con plan mensual y 15 días antes con plan anual.
4. Ajustar los Términos para que estas reglas queden claras.

## Decisiones (confirmadas con el usuario)
- La conversión de Básico a Pro es **1 a 1**: cada día de Básico es un día de Pro. Se quitó la proporción por precio (99/199, o 69/149 de fundador).
- Con **Básico mensual** se puede subir a Pro **en cualquier momento**. Con Básico anual, solo dentro de su ventana de 15 días.
- Decisiones propias que no se preguntaron:
  - **«Anual»** es el paquete del último pago (`Subscription.LastPackage`). Los días de premio que se encadenan después de un anual no le quitan los 15 días. Así, nadie puede comprar Básico anual y convertir un año entero a Pro 1 a 1. Los días de transición o regalados sin pago cuentan como «mensual»: 3 días, y Pro cuando quiera.
  - Las ventanas usan las mismas constantes que el aviso de renovar (`SubscriptionReminders.UpcomingDays` = 3 y `AnnualNoticeDays` = 15), así que el botón aparece junto con el aviso.
  - **La gracia y el vencido** siempre pueden comprar («Renovar plan»).
  - **«Adquirir plan»** sale si el vendedor nunca ha pagado: en la prueba y también vencido después de la prueba.
  - La prueba con un pago ya hecho por delante sigue la ventana de lo que pagó.
  - Con la ventana cerrada, «Mi plan» no tiene botón. En su lugar dice «Podrás renovar tu plan a partir del …». Con Básico mensual agrega «Puedes cambiar a Pro cuando quieras…» con una **liga** (no un botón) «Conoce Pro». Los avisos «Conoce Pro» de Cobrar, Productos y Excel siguen llevando a la sección de Pro de la lista de planes.
  - **El abono no revisa la ventana**: un link pagado se abona siempre. Esto cubre un link creado dentro de la ventana y pagado después, el abono a mano del admin y la conciliación.

## Qué se hizo
- **Dominio**:
  - `Subscriptions/PurchaseWindow.For(suscripción, estado, ahora)` ⇒ `PurchaseAvailability(IsOpen, OpensOn, CanUpgradeToPro, IsFirstPurchase)` con `Allows(plan)`;
  - `Subscription.ConvertBasicToPro(now)` y `NextPeriodStartFor(plan, now, graceDays)` ya no reciben `ratio` (se borró `Scale`);
  - se borró `SubscriptionPricing.ConversionRatio`;
  - `SubscriptionOrder.For` da `ProDays = BasicDays`.
- **Application**: `PurchaseWindowMessages` («Podrás renovar tu plan a partir del 12 de diciembre.», `PlanOpensOn`, `UpgradeAnytime`). `SubscriptionOffersResult` trae `Availability` y `Allows(plan)`, y `CheckoutOrderResult` trae `PurchaseOpensOn`.
- **Infraestructura**:
  - `SubscriptionCheckout` aplica la ventana en el servidor. Fuera de ella, `GetOffersAsync` no arma paquetes de ese plan, `GetOrderAsync` regresa el mensaje sin pedido y `StartAsync` regresa `NotAllowed` antes de reutilizar o crear un cargo (sin Pey);
  - `SubscriptionCrediting` convierte 1 a 1.
- **Web**:
  - `MyPlanViewModel.ActionFor(availability)` (`acquire` / `renew`, a `/app/plan/checkout`) reemplaza a `ActionsFor` (se fueron `extend` y `upgrade`). `RenewOpensText` y `CanUpgradeToPro` alimentan `data-plan-renew-opens` y `data-plan-upgrade-anytime`;
  - en el paso 1 del checkout, un plan fuera de la ventana sale con su información, sin tarjetas y con `data-plan-window-closed`;
  - el resumen bloqueado muestra el aviso `data-checkout-not-allowed`, que ya existía para el onboarding;
  - textos de la conversión: «Tus 19 días de Básico se vuelven 19 días de Pro desde hoy» y «…se vuelven días de Pro, día por día…».
- **Términos `2026-11-28`** (`LegalDocuments.CurrentTermsVersion`; el Aviso de privacidad no cambia):
  - §4: en la prueba se compra en cualquier momento;
  - §6: viñeta «Cuándo puedes comprar»;
  - §7: Básico → Pro (mensual cuando quiera, anual en su ventana; 1 a 1 con ejemplo) y Pro → Básico (conserva los días de Pro);
  - se quitó el ejemplo de 20 × 99 ÷ 199.
- FAQ de la portada: la renovación desde 3 días antes (15 en el anual) y la conversión 1 a 1.
- Documentación: [suscripciones.md](../docs/claude/suscripciones.md), nota en §3 de [planes_basico_pro_2026_11_26.md](../actualizaciones/planes_basico_pro_2026_11_26.md) y [azure.md](../azure.md) (sin cambios para Azure; portada y Web se publican juntas por la versión de los Términos).

## Pruebas
- Unitarias: se agregó `PurchaseWindowTests` (11 casos: onboarding, prueba sola o con Básico pagado por delante, Pro mensual a 4 y 3 días, anual a 16 y 15 días, Básico mensual y anual, premio después del anual, transición, gracia, vencido y vencido sin pago). `ConvertBasicToProTests`, `SubscriptionOrderTests` y `PlanStatusPlansTests` se pasaron a 1 a 1, y se quitaron los casos de `ConversionRatio`.
- Integración:
  - se agregó `PurchaseWindowCheckoutTests` (8 casos):
    - la prueba muestra «Adquirir plan»;
    - fuera de la ventana no hay botón ni paquetes, y el POST no crea cargo ni llama a Pey;
    - a 3 días se puede renovar y bajar a Básico;
    - el anual abre a 15 días;
    - Básico mensual sube a Pro con conversión 1 a 1, pero no renueva Básico;
    - Básico anual no sube a Pro;
    - un link creado dentro de la ventana se abona aunque se pague después;
  - se ajustaron `PlanBannerTests`, `MyPlanTests`, `CheckoutTests`, `SubscriptionWebhookTests` y `ReferralTests`. Las pruebas que pagan dos veces usan `SubscriptionPaymentTestBase.ShiftIntoPurchaseWindowAsync`, que recorre los periodos hacia atrás. No se mueve el reloj porque la cookie de la sesión vencería.
- Portada: `LegalPagesTests.Los_terminos_explican_cuando_se_puede_comprar_y_la_conversion_1_a_1` (compara los números con las constantes del dominio).
- Resultado: `dotnet test` con 819 unitarias, 88 de la portada y 998 de integración, todas en verde. `dotnet ef migrations has-pending-model-changes` no reporta cambios (no hay migración).

## Revisión con Playwright
Sitios en Debug, arrancados desde Bash con `Jobs__Enabled=false Pey__ApiKey= Resend__ApiKey=`: portal en `:5231` y portada en `:5241`. Se usó el vendedor nuevo `ventana1128@prueba.mx` (Id 58, confirmado con el correo de `App_Data/emails`) y se armaron sus escenarios por SQL. No se llamó a Pey.
- `/app/plan`:
  - en la prueba sale un solo «Adquirir plan» (375 px);
  - con Básico mensual a 20 días no hay botón, sale «Podrás renovar tu plan a partir del 15 de diciembre» y «Puedes cambiar a Pro cuando quieras… Conoce Pro» (375 px);
  - con Pro a 2 días salen el aviso y «Renovar plan» (768 px);
  - vencido sale «Renovar plan» (1280 px).
- `/app/plan/checkout`:
  - con Básico mensual, Básico cerrado («Podrás adquirir Básico a partir del 15 de diciembre») y Pro con sus dos paquetes y la nota día por día (375 px);
  - con Básico anual, los dos cerrados hasta el 1 de junio de 2027 (768 px);
  - con Pro a 10 días, los dos cerrados hasta el 5 de diciembre (1280 px).
- Resumen:
  - `/basico/1-mes` bloqueado, con el aviso y sin formulario (375 px);
  - `/pro/1-mes` con Básico mensual, con formulario y «Tus 19 días de Básico se vuelven 19 días de Pro desde hoy».
- Las tres pantallas en 375, 768 y 1280 px no tienen scroll horizontal.
- `/terminos` en la portada muestra la versión 2026-11-28, con §6 y §7 nuevas (375 y 1280 px) y la FAQ sin scroll horizontal.
- La consola de las dos apps queda sin errores ni advertencias.
- Capturas en `.playwright-mcp/ventana-*.png`, que no se versionan.
- Corregido durante la revisión: nada en las vistas. Se corrigió el helper de una prueba nueva, cuyo periodo empezaba en el futuro.

## Pendientes
- Revisión legal de los Términos `2026-11-28`. Quien aceptó la `2026-11-27` en un pedido no la reacepta (mismo criterio que en la 5.18). Anotado en «Verificaciones pendientes».
- En la base de desarrollo quedó el vendedor `ventana1128@prueba.mx` (Id 58, sin cuenta bancaria), con un Pro de prueba que vence en 10 días. Borrarlo si estorba.
