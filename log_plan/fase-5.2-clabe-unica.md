# Fase 5.2 — CLABE única

**Fecha:** 2026-12-03 · **Diseño:** [actualizaciones/suscripciones_2026_11_18.md §5.2](../actualizaciones/suscripciones_2026_11_18.md#52-clabe-única) · **Notas:** [docs/claude/vendedor.md](../docs/claude/vendedor.md) (cuenta bancaria)

Dos vendedores ya no pueden tener la misma CLABE. Así se cierra el abuso de referidos de la 5.8 (abrir cuentas con la propia CLABE e invitarse) y el de la prueba de Pro. Una cuenta rechazada (`Error`) no aparta la CLABE; la de un vendedor suspendido o dado de baja sí.

**Demostrable**: un vendedor sin cuenta captura una CLABE que ya tiene otro. Ve «Esta CLABE ya está registrada en otra cuenta de Local133. Si es tuya, contáctanos para aclararlo.» bajo el campo, y no se llama a Pey.

## Qué se hizo
- **Alta** (`Infrastructure/BankAccounts/BankAccountRegistration`):
  - después de `CanSubmitBankAccount` y **antes de llamar a Pey**, `ClabeTakenByOtherAsync` busca, sin filtro de tenant, otra cuenta con la CLABE, de otro vendedor y fuera de `Error`. Si la encuentra, regresa `Invalid` en `Clabe` con `ClabeMessages.AlreadyRegistered` (Application) y deja un log `Warning` con la CLABE enmascarada;
  - si el guardado choca con `IX_BankAccounts_Clabe` (dos altas simultáneas que pasaron la revisión), regresa el mismo error del campo y un log `Error`: la cuenta de Pey de esa alta queda huérfana. Cualquier otra violación única sigue como antes (`NotAllowed`, doble envío del mismo vendedor).
- **Cambio de estatus** (`BankAccountStatusSync.ApplyAsync`): si una cuenta pasa de `Error` a otro estatus (webhook o consulta) y otro vendedor ya registró esa CLABE, no se aplica el cambio. Queda un log `Error` y regresa `Synced(Error, Error, …, Changed: false)`. Así el índice no hace fallar el webhook en cada reintento. Es un caso raro: Pey solo manda `bank.account.updated` al pasar a `ACTIVE`, y el sondeo solo consulta cuentas en revisión.
- **Índice** (`BankAccountConfiguration`): `IX_BankAccounts_Clabe`, único, con `HasFilter("[CodiStatus] <> 'Error'")`. El nombre y la guarda de la migración son constantes de la misma clase (`ClabeIndexName`, `DuplicateClabeGuardSql`).
- **Migración `UniqueClabe`**: primero la guarda (`THROW 50000` con «UniqueClabe: hay CLABEs repetidas en BankAccounts (fuera de Error)…») y luego el índice. `Down` borra el índice.
- **Sin vistas nuevas**: el controlador ya pintaba `Invalid` en `Input.Clabe`.

## Base de desarrollo
Había 14 cuentas `Active` con la CLABE de prueba `012180015826225713`. Por indicación del usuario, solo la conserva **`haterz133@gmail.com`** (cuenta 1, vendedor 4).
- A las otras 13 se les cambió la CLABE por una válida ficticia: `0121800` + `MerchantId` a 10 dígitos + dígito verificador. Se hizo con un script SQL en una transacción, fuera del repositorio. No se tocaron `PeyBankAccountId` ni el estatus: esos usuarios siguen cobrando con su cuenta de Pey, y solo cambia la CLABE que se ve enmascarada.

| Cuenta | Correo | CLABE nueva |
|---|---|---|
| 7 | pago25@prueba.mx | •••• 0154 |
| 8 | identidad-visual@prueba.mx | •••• 0167 |
| 9 | celular26@prueba.mx | •••• 0170 |
| 10 | carrito32@prueba.mx | •••• 0206 |
| 11 | historial28@prueba.mx | •••• 0219 |
| 13 | plan55@prueba.mx | •••• 0332 |
| 14 | gracia57@prueba.mx | •••• 0358 |
| 15 | pro59@prueba.mx | •••• 0439 |
| 16 | free59@prueba.mx | •••• 0442 |
| 17 | tienda510@prueba.mx | •••• 0455 |
| 18 | bloque2.playwright@prueba.test | •••• 0497 |
| 19 | prueba1@mail.com | •••• 0549 |
| 27 | luis@miguel.com | •••• 0840 |

- Después, la consulta de repetidas regresó 0 filas, `dotnet ef database update` aplicó `UniqueClabe`, y `sys.indexes` muestra `IX_BankAccounts_Clabe` único con el filtro `([CodiStatus]<>'Error')`.
- Producción: según el usuario, ya tiene CLABEs únicas. `azure.md` pide correr la consulta antes de publicar.

## Pruebas
- **Nuevas** en `Merchants/BankAccountTests` (12 casos con las teorías):
  - otro vendedor con la misma CLABE (también escrita con espacios): error en el campo, sin llamada a Pey y sin guardar nada;
  - una cuenta en revisión (`Pending` o `Processing`) también aparta la CLABE;
  - la de un vendedor suspendido o dado de baja sigue apartada;
  - una cuenta rechazada no la aparta;
  - el mismo vendedor reintenta su CLABE tras un rechazo;
  - **dos altas simultáneas**: con `FakePaymentGateway.RegisterGate`, las dos pasan la revisión; una se guarda y la otra ve el error, sin 500;
  - el sondeo no revive una cuenta en `Error` cuya CLABE ya tiene otro;
  - la **guarda de la migración**: pasa sin repetidas. En una transacción que se deshace (sin el índice y con la CLABE repetida) lanza el error 50000, y el índice existe con su filtro.
- **Ajustes a las pruebas existentes**:
  - las siembras que repetían la CLABE de prueba entre vendedores usan `Infrastructure/TestClabes.For(merchantId)`: `SaleFlowTestBase`, `DirectSaleTests`, `PeyWebhookTests`, `TrialTests` y `BankAccountPollingJobTests`;
  - las pruebas de enmascarado comparan contra la CLABE real del vendedor (`SaleFlowTestBase.ClabeOfAsync` o la cuenta cargada) y ya no contra la constante, para no volverse vacías: `CustomersTests`, `TransactionsTests`, `StorefrontTests`, `ReceiptTests`, `PeyWebhookTests` y `AccountAndPlanPushTests`.
- **Resultados:** unitarias 970/970, integración 1405/1405, portada 110/110. `has-pending-model-changes`: sin cambios.

## Revisión en navegador (Playwright)
Ninguna vista cambió, pero se revisó cómo se pinta el error nuevo.
- **Arranque**: desde Bash con `ASPNETCORE_ENVIRONMENT=Development Jobs__Enabled=false Pey__ApiKey= Resend__ApiKey=`.
- **`/app/cuenta-bancaria`** con `cuenta1203@prueba.mx` (sin cuenta bancaria), mandando la CLABE de prueba que ya es de `haterz133@gmail.com`, en 375, 768 y 1280 px:
  - el mensaje sale bajo «CLABE interbancaria» y el formulario conserva lo capturado;
  - sin scroll horizontal, el botón no queda tapado por la barra inferior y «Más» está activa;
  - la consola no tiene errores ni advertencias.
- **Log del sitio**: `WRN La CLABE •••• 5713 que capturó el vendedor 81 ya es de otra cuenta; no se llamó a Pey`. La consulta usa un parámetro `AnsiStringFixedLength(18)`, así que aprovecha el índice. No hubo llamada a Pey.
- **Usuarios de prueba:** no se crearon. Se usó `cuenta1203@prueba.mx`, que sigue sin cuenta bancaria.
- **Al terminar:** se detuvo el sitio.

## Pendientes
- **Admin (6.3)**: ver qué vendedor tiene una CLABE y liberarla tras una aclaración. Mientras tanto, se hace a mano en la base: pasar a `Error` la cuenta que la aparta.
- **4.2 (cambio de cuenta)**: cuando se construya, debe pasar por la misma revisión (`ClabeTakenByOtherAsync`) y por el índice.
- Las cuentas de Pey que queden huérfanas por un alta simultánea no se limpian solas: solo quedan en el log.
