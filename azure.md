# Publicación en Azure

Qué hay que considerar y hacer para publicar Local133 en Azure, según lo que agregó cada subfase. Se actualiza al terminar cada subfase. Si una subfase no cambia nada, se anota explícitamente. **Nunca** poner secretos reales aquí: van en App Settings o en Key Vault.

En App Settings los niveles de configuración se separan con `__` (p. ej. `Pey__ApiKey` equivale a `Pey:ApiKey`).

> Este archivo se creó en la Fase 2.8. Lo de las fases 0.1 a 3.2 se reconstruyó a partir de `CLAUDE.md` y de las bitácoras; conviene revisarlo antes del primer despliegue (Fase 7).

## Recursos

| Recurso | Para qué | Desde |
|---|---|---|
| App Service (.NET 10) | Sitio MVC, API `/api`, webhook de Pey, hub SignalR y jobs de Hangfire (en el mismo proceso) | Fase 0.1 / 1.1 |
| Azure SQL Database | Base `Local133` (EF Core) y el esquema `HangFire` (lo crea Hangfire, no EF). Tier: ver «Mantenimiento 2026-11-18» | Fase 0.2 / 2.3 |
| Key Vault (recomendado) | API key y secreto del webhook de Pey, secretos OAuth, contraseña del admin sembrado | Fase 1.3 / 1.5 / 2.1 |
| Blob Storage | Fotos de productos, y logo y foto del local del vendedor. Hoy es `LocalDiskFileStorage`; falta la implementación para blob (Fase 7) | Fase 3.1 / 4.1 |
| Azure SignalR Service (opcional) | Solo si hay más de una instancia | Fase 2.5 |
| App Service de la portada (.NET 10) | `Local133.LandingPage` en `local133.com.mx`: sin base, sin secretos, sin jobs. Puede compartir el App Service Plan del portal | Portada 2026-11-18 |

## Configuración (App Settings)

| Llave | Notas | Desde |
|---|---|---|
| `ConnectionStrings__Default` | Cadena de Azure SQL (de preferencia con identidad administrada) | Fase 0.2 |
| `Authentication__Google__ClientId` / `__ClientSecret` | Opcional: sin ellas no aparece el botón | Fase 1.3 |
| `Seed__Admin__Email` / `Seed__Admin__Password` | Siembra idempotente del admin al arrancar | Fase 1.5 |
| `Pey__ApiKey` | Referencia a Key Vault. Sin ella el sitio arranca, pero fallan las llamadas a Pey | Fase 2.1 |
| `Pey__WebhookSecret` | `whsec_…`. Sin él el webhook responde 500 | Fase 2.3 |
| `Jobs__Enabled` | `true` por defecto (sondeo de cuentas a las 9:00, 13:00 y 18:00, expiración de ventas y conciliación de pagos cada minuto, conciliación de links de la suscripción cada 10 min, recordatorios de la suscripción a diario a las 9:00) | Fase 2.3 / 2.5 / 2.9 / 5.6 / 5.7 |
| `ForwardedHeaders__KnownNetworks__0` / `__1` (o `KnownProxies__0`) | Red o IP del front-end de App Service o del proxy. En App Service: `0.0.0.0/0` y `::/0` (el proceso solo recibe tráfico del front-end de la plataforma; su IP interna no es fija). Sin esto el sitio no confía en `X-Forwarded-Proto`: la redirección a HTTPS puede ciclarse, el webhook recibe 307 y el login de Google falla con `redirect_uri_mismatch` (callback con `http://`) | Fase 2.5 (corrección 2026-11-13) |
| `Storage__LocalDirectory` | Mientras no exista el blob: carpeta persistente (`/home/...` en Linux). No sirve con varias instancias | Fase 3.1 |
| `App__PublicBaseUrl` | Dominio público **con HTTPS**, p. ej. `https://local133.mx`. Ver Fase 2.8. **Obligatoria** desde el correo de cuenta activa: sin ella ese correo no sale. Desde la 5.6 también arma las URLs de regreso de los links de Pey, que deben ser HTTPS. Desde la 5.7 el job diario la usa para las ligas de los recordatorios: sin ella, fuera de Development, los recordatorios no mandan correo | Fase 2.8 · Correo de cuenta activa 2026-11-18 · Fase 5.6 · Fase 5.7 |
| `App__LandingUrl` | Portada pública sin diagonal final. Por defecto `https://local133.com.mx`. «Cobrado con Local133» del recibo y el pie del catálogo público llevan a `{LandingUrl}/?codigo=…` | Fase 5.10 |
| `Resend__ApiKey` | Referencia a Key Vault. Llave de **solo envío** restringida al dominio de envío. Sin ella los correos se guardan en disco y **no salen** | Mantenimiento 2026-11-17 |
| `Email__From` | Opcional: `appsettings.json` ya trae `Local133 <hola@notificaciones.local133.com.mx>`. Si se cambia, debe ser de un dominio verificado en Resend | Mantenimiento 2026-11-17 |
| `WebPush__PublicKey` / `WebPush__PrivateKey` | Llaves VAPID **de producción** (P-256 en base64url; la privada como referencia a Key Vault). Distintas de las de desarrollo y **sin rotar** (cambiarlas invalida todas las suscripciones). Sin ellas el sitio arranca y no manda notificaciones push. Cómo generarlas: `docs/claude/notificaciones.md` | Fase 9.1 |
| `WebPush__Subject` | Opcional: `appsettings.json` ya trae `mailto:contacto@local133.com.mx` | Fase 9.1 |

## Por subfase

### Fase 0.1 / 0.2 — Solución y base de datos
- Crear la base en Azure SQL. Las migraciones las aplica el sitio al arrancar: ver «Mantenimiento 2026-11-18 — Migraciones al arrancar».
- Serilog escribe en consola y en `logs/`: en App Service conviene la consola (Log Stream / Application Insights).

### Fase 1.1 – 1.5 — MVC, Identity, login externo, admin
- HTTPS obligatorio (cookie segura).
- Registrar el callback de producción en Google: `https://<dominio>/signin-google`.
- Correo: ver «Mantenimiento 2026-11-17 — Correo con Resend».

### Fase 2.1 / 2.2 — PeyClient y cuenta bancaria
- `Pey__ApiKey` va en Key Vault. La API key es una sola para todos los vendedores.

### Fase 2.3 — Webhook y sondeo
- Registrar `https://<dominio>/api/webhooks/pey` y su secreto en portal.mipey.mx (un webhook por API key).
- Hangfire usa la misma base (esquema `HangFire`). Con varias instancias, Hangfire reparte los jobs por la base sin duplicarlos.
- **Esquema `HangFire`**: no es una migración de EF. Lo crea o actualiza Hangfire **al arrancar el sitio** (`PrepareSchemaIfNecessary`, por defecto `true`), siempre que `Jobs__Enabled` no sea `false`. Toma un candado (`sp_getapplock`), así que varias instancias que arrancan a la vez no chocan. En el Log Stream aparece `Start installing Hangfire SQL objects...` → `Hangfire SQL objects installed.`
  - El usuario de `ConnectionStrings__Default` necesita permisos de DDL (`db_ddladmin`, además de `db_datareader`/`db_datawriter`). Sin ellos el sitio **no arranca**.
  - Si el usuario de la app solo lee y escribe, hay que correr a mano, con un usuario admin, el script `Install.sql` de la versión de `Hangfire.SqlServer` que se despliega. Es un recurso incrustado en `Hangfire.SqlServer.dll` (`Hangfire.SqlServer.Install.sql`): se reemplaza `$(HangFireSchema)` por `HangFire` y se corre de una vez (es un solo bloque, sin `GO`, y se puede repetir). Con la 1.8.25 queda `HangFire.[Schema]` en la versión 9. **Al actualizar el paquete**, volver a correr el script de la versión nueva antes de desplegar.
  - Verificar: `SELECT * FROM HangFire.[Schema];` en la base. En SSMS o en el Query editor, las tablas salen en *Tables* como `HangFire.Job`, `HangFire.Server`… (dar *Refresh* si ya estaba conectado).

### Fase 2.4 – 2.6 — Cobro, tiempo real, cobro por celular
- SignalR (`/hubs/ventas`): activar **WebSockets** en App Service. Con más de una instancia, usar ARR affinity o Azure SignalR Service.
- La zona `America/Mexico_City` debe resolverse en el App Service (jobs, historial, resumen del día). En Linux es nativa. En Windows depende de ICU: verificar.
- Forwarded headers: ver `ForwardedHeaders__…` arriba.

### Fase 3.1 / 3.2 — Productos y carrito
- Fotos: el disco local de App Service no se comparte entre instancias. Implementar `IFileStorage` sobre Blob Storage antes de escalar (Fase 7).
- SkiaSharp necesita sus binarios nativos (paquete `SkiaSharp.NativeAssets.Linux` en Linux): verificar en el plan elegido.

### Fase 2.8 — Historial de ventas y recibo compartible
- **Migración `SaleReceiptToken`**: agrega `Sales.ReceiptToken` y rellena las ventas existentes con `CRYPT_GEN_RANDOM` (disponible en Azure SQL) antes de volver la columna obligatoria. Aplicarla con el resto de migraciones; en una base con muchas ventas el `UPDATE` tarda proporcionalmente.
- **`App__PublicBaseUrl`**: las ligas de recibo se comparten por WhatsApp y deben apuntar al dominio público y estable (dominio propio con certificado). Sin esta llave se arma la URL con el host de la petición, que en App Service puede ser `*.azurewebsites.net` (o un host interno detrás de un proxy, porque `X-Forwarded-Host` no se procesa). Una liga ya enviada deja de servir si cambia el dominio.
- Recibo `/recibo/{token}`: es anónimo. Responde con `X-Robots-Tag: noindex` y `Cache-Control: private, no-store`; si hay CDN o Front Door delante, no cachear `/recibo/*`.
- Sin recursos nuevos ni secretos nuevos.

### Fase 2.9 — Conciliación de pagos
- **Migración `SalePaymentCheck`**: agrega la columna nullable `Sales.PaymentCheckedAt`, sin relleno. Se aplica con el resto de migraciones.
- **Job `conciliar-pagos`** (Hangfire, cada minuto, en el mismo proceso): se programa solo al arrancar si `Jobs__Enabled` no es `false`. Sin ventas por consultar solo hace una consulta ligera a la base (usa el índice `(Status, ExpiresAt)`), así que cabe en el tier de la base (ver «Mantenimiento 2026-11-18»).
- **Llamadas a Pey**: unas 4 por venta que no se paga (a los 2, 5 y 8 min y una final 10 min después de vencer), y un máximo de 50 ventas por corrida. Las ventas pagadas por webhook no generan llamadas. Los límites de peticiones de Pey siguen por confirmar con soporte.
- Usa la misma `Pey__ApiKey`: sin llaves de configuración ni secretos nuevos. Sin la API key, el job registra un warning por venta y no sella la consulta.
- Si el sitio se detuvo, al volver el job alcanza a hacer la consulta final de las ventas que vencieron en las últimas 24 h.

### Mantenimiento 2026-11-16 — Migración a .NET 10
- **Antes del próximo despliegue**, cambiar la pila del App Service (Linux) a **.NET 10**: Portal → *Configuración* → *Pila* `.NET 10 (LTS)`, o `az webapp config set -g local133 -n local133 --linux-fx-version "DOTNETCORE|10.0"`. Un paquete `net10.0` sobre la pila .NET 9 no arranca.
- El perfil de publicación (`ZipDeploy`, `linux-x64`, dependiente del framework) no cambia. El publish local `dotnet publish src/Local133.Web -c Release -r linux-x64` incluye `libSkiaSharp.so` y `site.css`, y su `runtimeconfig` pide `Microsoft.AspNetCore.App` 10.0.
- No hay migraciones nuevas (EF Core 10 no detecta cambios de modelo), ni llaves de configuración o secretos nuevos. `ForwardedHeaders__KnownNetworks__*` sigue igual (en código ahora se carga en `KnownIPNetworks`).
- Si el pipeline usa `dotnet ef` o un *migration bundle*, usar las herramientas 10.0.x (`.config/dotnet-tools.json`) y el SDK de `global.json` (10.0.401).

### Ajustes de UI 2026-11-17 — Portada, header y pestañas de cobro
- **`Home__RotatingWords__0`, `Home__RotatingWords__1`, …** (opcional): las palabras que rotan en el título de la portada. Por defecto vienen en `appsettings.json` (`local, puesto, tienda, kiosko, negocio, consultorio`). No son secretos: van en App Settings, sin Key Vault. Se sobrescriben **por índice**; para acortar la lista, poner en vacío los índices sobrantes (las vacías se ignoran). Máximo 10 palabras de 15 caracteres.
- El resto (footer, header, placeholder, pestañas de `/app/cobrar`) es solo vista y estilos: sin recursos, migraciones ni secretos nuevos.

### Mantenimiento 2026-11-17 — Correo con Resend
- **Sin recursos de Azure nuevos**: el correo sale por la API de Resend (`https://api.resend.com`, HTTPS saliente desde el App Service; no usa SMTP).
- **Dominio de envío**: `notificaciones.local133.com.mx`, ya verificado en Resend. Su DNS está en Akky (`ns*.akkyservicios.mx`): DKIM `resend._domainkey.notificaciones`, return path `send.notificaciones` (CNAME con MX y SPF) y DMARC `p=none` en `local133.com.mx`. No borrar esos registros. Después del piloto, considerar endurecer DMARC (`p=quarantine`) con un `rua` para recibir los reportes.
- **Llave**: una de producción, de **solo envío** y restringida a `notificaciones.local133.com.mx`, en Key Vault (`Resend__ApiKey`). No reutilizar la de desarrollo ni una de acceso total.
- **`Email__From`**: no hace falta, el valor de `appsettings.json` ya usa el dominio.
- Las ligas de los correos de Identity se arman con el host de la petición: con dominio propio y `ForwardedHeaders__…` correctos salen con `https://<dominio>`.
- Sin migraciones ni jobs nuevos.

### Mantenimiento 2026-11-18 — Tier de Azure SQL
- **Medición** (24 h, sitio sin tráfico, Hangfire y jobs activos, plan Basic de 5 DTU): ~2.25 % de DTU en promedio, 3–4 % de máximo por hora y 1 % de los 2 GB. Picos de 27–80 % que duraron un minuto, por consultas manuales o reinicios.
- **Pruebas: Basic** (5 DTU, 2 GB). Sobra margen.
- **Piloto con vendedores reales: S0** (Standard, 10 DTU, 250 GB): más margen para el historial de ventas, el webhook y varios vendedores cobrando a la vez, y quita el límite de 2 GB (ventas, `WebhookEvents` e historial de Hangfire). Subir a **S1** (20 DTU) solo si el promedio pasa del 60–70 % por periodos largos.
- **No usar serverless ni la oferta gratuita de Azure SQL**: Hangfire consulta la base sin parar (heartbeat y jobs cada minuto), así que la base nunca se pausa, se paga el mínimo de vCores las 24 h (más caro que S0) y la cuota gratuita se acaba en días.
- Cambio de tier en línea (al final hay un corte de segundos): `az sql db update -g local133 -s local133server -n local133 --edition Standard --service-objective S0`.
- Alerta recomendada en la base: «DTU percentage, promedio > 70 % durante 15 min».
- Un `Execution Timeout Expired` aislado en el heartbeat de Hangfire durante un reinicio del contenedor (con la DTU < 5 %) no es saturación: Hangfire lo reintenta solo. Solo hay que revisarlo si se repite.
- Sin cambios de código, migraciones ni secretos.

### Mantenimiento 2026-11-18 — Migraciones al arrancar
- El sitio aplica las migraciones pendientes de EF Core **al arrancar** (`Web/Hosting/DatabaseMigrationSetup`), antes de sembrar el admin y de programar los jobs. El pipeline ya no necesita `dotnet ef database update` ni un *migration bundle*.
- **`Database__MigrateOnStartup`**: `true` por defecto. Ponerlo en `false` solo si las migraciones se vuelven a aplicar desde el pipeline.
- **Permisos**: el usuario de `ConnectionStrings__Default` necesita DDL (`db_ddladmin`, además de `db_datareader`/`db_datawriter`). Hangfire ya lo exige.
- **Varias instancias**: EF Core toma un candado de migración en SQL Server, así que solo una aplica los cambios y las demás esperan.
- **Migraciones largas**: cada comando espera hasta 5 min. Si una migración rellena una tabla grande, revisar el tiempo máximo de arranque del contenedor (`WEBSITES_CONTAINER_START_TIME_LIMIT`, 230 s por defecto en Linux).
- **Si una migración falla**, el sitio no arranca. El error aparece como `Fatal` («La aplicación terminó de forma inesperada») en el Log Stream. Al arrancar se registra «Aplicando N migraciones pendientes: …» o «Base de datos al día».
- Sin recursos ni secretos nuevos.

### PoC 2026-11-18 — Link de pago de Pey
- Sin cambios para Azure. La prueba de concepto se borró en la 5.6, que usa el link de pago para cobrar la suscripción (ver «Fase 5.6»).

### Fase 5.1 — Retiro del modelo de comisión
- **Migración `RemoveCommission` destructiva**: borra `Merchants.CommissionRateOverride`, `Payments.CommissionRate`, `Payments.CommissionAmount`, `Payments.StatementId` y `SystemSettings.CommissionRate` (con sus check constraints) y pone `SystemSettings.GraceDays` en 5. Se aplica sola al arrancar (ver «Migraciones al arrancar»). Antes de publicar, confirmar que hay un punto de restauración reciente de Azure SQL (la restauración a un punto en el tiempo viene activa en todos los tiers). Solo se pierde la comisión calculada de los pagos de prueba, que nunca se cobró.
- El `Down` de la migración regresa las columnas con valor 0, no con los datos originales: para volver atrás de verdad se restaura la base.
- Sin recursos, App Settings ni secretos nuevos.

### Portada 2026-11-18 — Proyecto `Local133.LandingPage`
- **Sitio aparte**: `dotnet publish src/Local133.LandingPage -c Release -o <carpeta>` a su propio App Service (puede ir en el mismo App Service Plan que el portal, sin costo extra). No usa base, Key Vault, Hangfire ni SignalR.
- **Dominios**: la portada en `local133.com.mx` (y `www`, redirigido a la raíz por la portada desde el 2026-12-02; ver «Mantenimiento 2026-12-02») y el portal en `app.local133.com.mx`. DNS en Akky: para la raíz, registro A + TXT `asuid` de verificación de App Service; para `www` y `app`, CNAME a `<app>.azurewebsites.net` + TXT `asuid.<sub>`. Certificado administrado gratuito de App Service en cada dominio.
- **Mover el portal a `app.local133.com.mx`** obliga a actualizar: `App__PublicBaseUrl` (ligas de recibos y correos), las URIs de redirección de Google (`https://app.local133.com.mx/signin-google`) y Facebook (`/signin-facebook`), y la URL del webhook en portal.mipey.mx (`https://app.local133.com.mx/api/webhooks/pey`).
- **App Settings de la portada** (no son secretos):

  | Llave | Notas |
  |---|---|
  | `Landing__AppUrl` | Destino del botón «Empieza a cobrar». `appsettings.json` ya trae `https://app.local133.com.mx` |
  | `Home__RotatingWords__0`… | Opcional: sobrescribe por índice las palabras que rotan (mismas reglas que el portal; `""` acorta la lista) |
  | `ASPNETCORE_FORWARDEDHEADERS_ENABLED` | ~~`true`~~ Ya no hace falta desde el 2026-11-27: `Program.cs` de la portada configura los forwarded headers en código (ver «Ajustes 2026-11-27 — Llave de la API pública…»). Si existe, es redundante e inofensivo |
- Activar «HTTPS Only» en el App Service de la portada.

### Mantenimiento 2026-11-18 — Correo de cuenta activa y layout de correos
- **`App__PublicBaseUrl` pasa a ser obligatoria**: el correo «Tu cuenta ya está activa» sale del webhook y del job de sondeo, que no tienen petición HTTP, así que la liga del botón (`/app/cobrar`) y el logo salen de esa llave. Fuera de Development, sin ella el correo **no se manda** (queda un error en el log). Si el portal se muda a `app.local133.com.mx`, cambiarla también por esto.
- **Logo de los correos**: `wwwroot/img/email/local133-email-logo.png` debe servirse por HTTPS, público y sin autenticación (los archivos estáticos ya lo son). Gmail y Outlook lo descargan con su proxy desde `App__PublicBaseUrl`: un dominio interno o `localhost` no les sirve.
- **Migración `MerchantActivationEmail`** (agrega `Merchants.ActivationEmailSentAt`, nula, no destructiva). Se aplica sola al arrancar.
- Sin recursos ni secretos nuevos. El envío sigue por Resend (`Resend__ApiKey`).

### Fase 5.2 — CLABE única
- **Migración `UniqueClabe`** (no destructiva): crea el índice único filtrado `IX_BankAccounts_Clabe` (`WHERE [CodiStatus] <> 'Error'`). Antes revisa si hay CLABEs repetidas fuera de `Error`. Si las hay, se detiene con `THROW 50000` («UniqueClabe: hay CLABEs repetidas…»), y el portal **no arranca**, porque las migraciones se aplican al arrancar.
- **Antes de publicar**, correr en Azure SQL la consulta de repetidas y depurarlas a mano (con el vendedor y una aclaración, nunca a ciegas). Debe regresar 0 filas:
  `SELECT Clabe, COUNT(*) FROM BankAccounts WHERE CodiStatus <> 'Error' GROUP BY Clabe HAVING COUNT(*) > 1;`
  Según el usuario (2026-12-03), producción ya tiene CLABEs únicas. Aun así, conviene correrla justo antes de publicar.
- Desde aquí, la CLABE de prueba de Pey (`012180015826225713`) solo la puede tener un vendedor por base.
- Sin recursos, App Settings, secretos, jobs ni webhooks nuevos.

### Fase 5.3 — Planes y vigencia
- **Migración `Subscriptions`** (no destructiva). Hace tres cosas:
  - agrega 15 columnas a `SystemSettings`, con los precios, la prueba, los límites del gratuito y los referidos, y llena sus valores por defecto;
  - crea `Subscriptions` y `SubscriptionPeriods`;
  - da una **prueba de 30 días desde el momento en que se aplica** a los vendedores de la base que ya pasaron el onboarding (`Active`, `Suspended` y `Disabled`).

  Se aplica sola al arrancar. En la base de pruebas de Azure, la prueba de esos vendedores cuenta desde el día del despliegue.
- Los precios y parámetros viven en la base (`SystemSettings`), no en App Settings. Para cambiarlos antes de la Fase 6 (admin), se hace un `UPDATE` en la fila 1. Cada cargo guardará su propio monto (5.6).
- Sin recursos, App Settings, secretos ni jobs nuevos.

### Fase 5.5 — Límites del gratuito
- **Migración `SalesPaidAtIndex`** (no destructiva): crea el índice `IX_Sales_MerchantId_PaidAt` para contar los cobros concretados del mes. Se aplica sola al arrancar. En una tabla `Sales` grande puede tardar unos segundos: el arranque espera a que termine.
- Al desplegar, los vendedores cuya prueba ya terminó quedan en el plan gratuito con todos sus límites. Su prueba empezó el día que se aplicó la migración de la 5.3, así que en la base de pruebas de Azure hoy todos siguen en prueba.
- Los límites (100 cobros concretados, 300 generados, 30 días de historial, uso justo de 5,000) se leen de `SystemSettings`. Para cambiarlos antes de la Fase 6 se hace un `UPDATE` en la fila 1.
- Los avisos de 80 y 100 cobros y del uso justo de Pro solo se escriben en el log (Application Insights o Log stream) hasta la 5.4.
- Sin recursos, App Settings, secretos ni jobs nuevos.

### Ajuste 2026-11-20 — Sin cobros de cortesía en el gratuito
- **Migración `RemoveFreeCourtesyCharges`** (destructiva, solo un parámetro): quita la columna `SystemSettings.FreeCourtesyCharges` y vuelve a crear `CK_SystemSettings_Limits` sin ella. Se aplica sola al arrancar; no hay datos que rescatar.
- El gratuito bloquea al llegar a `FreeMonthlyPaidLimit` (100) cobros concretados.
- Sin recursos, App Settings, secretos ni jobs nuevos.

### Fase 5.6 — «Mi plan» y pago con link de Pey
- **Migración `SubscriptionCharges`** (no destructiva): crea `SubscriptionCharges` y `SubscriptionPayments` y agrega `SubscriptionPeriods.SubscriptionChargeId`. Se aplica sola al arrancar.
- **`App__PublicBaseUrl` con HTTPS es obligatoria para cobrar la suscripción**: de ella salen `successUrl` (`/app/plan/pago/{id}`) y `backUrl` (`/app/plan`) del link, y Pey rechaza URLs que no sean HTTPS. Sin ella se usa el host de la petición (detrás del front-end de App Service también es HTTPS si `ForwardedHeaders` está bien configurado). El correo «Recibimos tu pago» usa la misma base.
- **Webhook**: es el mismo `POST /api/webhooks/pey` registrado en portal.mipey.mx (Pey manda un solo webhook por API key). Desde la 5.6 procesa `payment_link.status_updated`, que antes se marcaba `Ignored`. No hay que registrar nada nuevo.
- **Job nuevo `conciliar-links`** (Hangfire, cada 10 min, hora de México): consulta `GET /payment-link/{id}` de los cargos sin abonar. Va con `Jobs__Enabled`. No hay barrido nocturno de `GET /transaction/api-key` (pospuesto).
- **El dinero de la suscripción cae en la cuenta de Pey de la plataforma** (la de la API key), no en la de un vendedor.
- **Prueba real en la base de pruebas de Azure**: poner `MonthlyPrice`/`FounderMonthlyPrice` en 0.01 con un `UPDATE` en la fila 1 de `SystemSettings`, pagar con CoDi y regresar los precios. Mientras el precio esté en 0.01, cualquier vendedor de esa base paga $0.01.
- Correo: cada pago abonado manda un correo con Resend. Revisar el plan de Resend antes del piloto (5.7 sumará recordatorios).
- Sin recursos ni secretos nuevos.
- Ajuste 5.6 (pagar en la prueba se ve como Pro): sin cambios para Azure.

### Fase 5.7 — Recordatorios, gracia y baja al gratuito
- **Migración `Notifications`** (no destructiva): crea la tabla `Notifications` (avisos en el sitio, únicos por vendedor y `DedupKey`) y el índice `IX_Subscriptions_ProUntil`. Se aplica sola al arrancar.
- **Job nuevo `suscripciones-diario`** (Hangfire, `0 9 * * *` en hora de México): manda los recordatorios (15 días antes del anual, 3 días antes, el día del vencimiento, día 3 de la gracia, fin de la prueba y baja al gratuito). **No llama a Pey**: el link de pago se genera solo cuando el vendedor elige un paquete en «Mi plan». El día 1 llama al resumen mensual (por ahora solo un log; contenido en la 5.10). Va con `Jobs__Enabled`. Es idempotente: si Hangfire lo repite, no duplica avisos ni correos.
- **`App__PublicBaseUrl` con HTTPS es obligatoria** también para las ligas de los recordatorios (ver la tabla de App Settings). El job no tiene petición HTTP de la cual sacar el host.
- **Resend**: más envíos (hasta 5 recordatorios por ciclo de cada vendedor). Revisar los límites diarios y mensuales del plan de Resend antes del piloto.
- Sin recursos ni secretos nuevos.

### Fase 4.0 — Nombre en el registro
- **Migración `MerchantOwnerName`** (no destructiva): agrega la columna nula `Merchants.OwnerName` (`nvarchar(100)`). Se aplica sola al arrancar; los vendedores existentes quedan sin nombre y conservan el saludo anterior.
- Sin recursos, App Settings ni secretos nuevos. Los correos de confirmación, cuenta activa, pago de Pro y recordatorios ahora saludan con el nombre (mismos envíos de Resend).

### Fase 6.1 — Clientes en el admin
- Sin cambios para Azure: sin migraciones, recursos, App Settings ni secretos nuevos. Solo pantallas de lectura en `/admin/clientes` (rol `Admin`) y un JS estático (`wwwroot/js/admin-customer-search.js`) que se publica con el sitio.

### Fase 4.1 — Mi información
- **Migración `MerchantProfile`** (no destructiva): agrega a `Merchants` las columnas nulas `Address` (`nvarchar(200)`), `LogoKey` y `ShopPhotoKey` (`varchar(100)`). Se aplica sola al arrancar.
- **Archivos nuevos en `IFileStorage`**: el logo (`merchants/{id}/logo-{guid}.png`) y la foto del local (`merchants/{id}/local-{guid}.jpg`), en la misma carpeta `Storage__LocalDirectory` que las fotos de productos. En App Service el disco local no se comparte entre instancias ni sobrevive a todos los despliegues: igual que con los productos, en producción hace falta la implementación para Blob Storage (Fase 7).
- Subidas de hasta 12 MB por petición (`[RequestSizeLimit]` en el controlador): si se pone un proxy o Front Door delante, permitir ese tamaño de cuerpo.
- Sin recursos, App Settings ni secretos nuevos.

### Fase 5.8 — Afiliados
- **Migración `Referrals`** (no destructiva): agrega `Merchants.ReferralCode` (`char(6)`, único) y **le genera un código al azar a cada vendedor existente** dentro de la misma migración (T-SQL con `CRYPT_GEN_RANDOM`, repite si choca). Después crea la tabla `Referrals` y la columna `SubscriptionPeriods.ReferralId` (FK, única filtrada). Se aplica sola al arrancar. En la base local, 30 vendedores quedaron con 30 códigos distintos.
- **Liga de invitación** `/r/{código}`: se arma con `App__PublicBaseUrl` (o el host de la petición). Con un dominio propio, la liga queda `https://app.local133.com.mx/r/ABC234`.
- **Cookie** `l133_ref` (30 días, `HttpOnly`, `SameSite=Lax`, `Secure` con HTTPS). Detrás del proxy de App Service se marca `Secure` porque `UseForwardedHeaders` ya respeta `X-Forwarded-Proto`.
- **Correo**: un aviso más por cada referido que paga (al que invitó). Mismo Resend.
- Sin recursos, App Settings ni secretos nuevos. Los números (`ReferralRewardDays`, `ReferralRewardsPerYear`, `ReferralWelcomeDiscountRate`) ya estaban en `SystemSettings` desde la 5.3.

### Fase 5.9 — Pro de lanzamiento (búsqueda, Excel y corte de caja)
- Sin cambios para Azure: sin migraciones, recursos, App Settings ni secretos nuevos. Se agrega el paquete NuGet `DocumentFormat.OpenXml` (Microsoft, MIT), que se publica con el sitio.
- La exportación arma el `.xlsx` en memoria con hasta 50,000 ventas (unos pocos MB). Si se pone un proxy o Front Door delante, no debe recortar descargas de ese tamaño.

### Fase 5.10 — Valor visible (recibo con marca, catálogo público y resumen mensual)
- **Migración `PublicCatalog`** (no destructiva): agrega a `Merchants` `PublicSlug` (`varchar(40)`, nula, índice único filtrado `IX_Merchants_PublicSlug`) y `PublicCatalogEnabled` (`bit`, 0 por defecto). Se aplica sola al arrancar.
- **App Setting nuevo `App__LandingUrl`**: la portada pública (`Local133.LandingPage`), sin diagonal final, p. ej. `https://local133.com.mx`. Es el valor por defecto si no se configura. «Cobrado con Local133» del recibo gratuito y el pie del catálogo público llevan a `{LandingUrl}/?codigo={código}`. La portada usa `Landing__AppUrl` para mandar su botón a `{AppUrl}/r/{código}`. No es secreto.
- **Rutas públicas nuevas** (anónimas): `/tienda/{slug}` con sus imágenes (`/tienda/{slug}/logo`, `/foto`, `/productos/{id}/foto` y `/miniatura`, con `Cache-Control: public, max-age=3600`) y `/recibo/{token}/logo` (`private`). Si se pone un CDN o Front Door delante, respetar esos encabezados: un vendedor que deja de publicar deja de servir imágenes en una hora. Las imágenes salen de `IFileStorage`, así que en producción dependen de la implementación en Blob Storage (Fase 7), igual que las privadas.
- **Correo**: el día 1 sale un resumen mensual por cada vendedor que cobró en el mes, en el mismo job `suscripciones-diario`. Revisar los límites diarios y mensuales del plan de Resend antes del piloto.
- Sin recursos ni secretos nuevos.

### Fase 5.11 — Textos legales
- Sin cambios para Azure: solo cambia el texto de `/terminos` y `/aviso-de-privacidad`, la versión en `LegalDocuments` (código, sin migración) y un estilo en `site.scss`.
- El aviso de privacidad nombra a Microsoft Azure como hospedaje y a Resend como envío de correo. Si se cambia de proveedor, actualizar el aviso y subir su versión.
- La sección «Planes» de la portada quedó pendiente: no cambia el App Service de la portada.

### Portada 2026-11-25 — Landing completa
- Sin cambios para Azure: mismo App Service y los mismos App Settings (`Landing__AppUrl`, `Home__RotatingWords__N`). No hay recursos, configuración ni secretos nuevos.
- Los botones de registro, «Iniciar sesión» y las ligas a Términos y Aviso de privacidad se arman con `Landing__AppUrl`. En producción debe ser `https://app.local133.com.mx` (ya es el valor de `appsettings.json`).
- Los precios van escritos en la vista: si se cambian en la base de Azure desde `/admin/parametros`, hay que publicar la portada con los precios nuevos.
- Las fuentes vienen de Google Fonts (Baloo 2 y Nunito Sans), igual que antes: no hay CSP que ajustar.

### Portada 2026-11-25 — Textos legales en la portada
- `/terminos` y `/aviso-de-privacidad` los sirve ahora el App Service de la **portada** (`Local133.LandingPage`). No hay recursos, App Settings ni secretos nuevos.
- En el portal, `App__LandingUrl` ya no solo arma «Cobrado con Local133»: también es el destino de las ligas legales (pie y casilla del registro) y de los **301** de `/terminos` y `/aviso-de-privacidad`. En producción debe apuntar a la portada real (`https://local133.com.mx`, el valor por defecto). Si apunta a otro lado, el registro enlaza a unos Términos que no existen.
- Publicar en orden: primero la portada (para que existan las páginas) y después el portal (que empieza a redirigir).
- Cambiar el texto legal implica publicar la portada. Si además cambia la versión (`LegalDocuments`), hay que publicar también el portal, que la guarda al registrar.

### Portada 2026-11-25 — Aparecer al hacer scroll
- Sin cambios para Azure: solo CSS y JS de la portada, sin recursos, App Settings ni secretos nuevos.

### Fase 6.2 — Plan por cliente y parámetros globales (admin)
- **Migración `AdminPlanActions`** (no destructiva): crea la tabla `AuditLogs` (bitácora de cambios del admin, FK opcional a `Merchants`, índices `(MerchantId, OccurredAt)` y `(Action, OccurredAt)`) y agrega las columnas nulas `Referrals.RevokedAt` y `SubscriptionCharges.CreditedManuallyAt`. Se aplica sola al arrancar.
- **Parámetros desde el admin** (`/admin/parametros`): los precios, la prueba, la gracia, los límites del gratuito, los referidos, el IVA y la expiración del QR se editan en la base (`SystemSettings`), no en App Settings. En la base de Azure, un cambio ahí afecta a ese ambiente de inmediato (los cargos ya creados conservan su monto). Para la prueba real con $0.01 ya no hace falta tocar SQL: se cambia el precio desde esa pantalla y se regresa después.
- **Correo**: un aviso más cuando el admin regala días con la casilla «Avisar al vendedor». Mismo Resend.
- Sin recursos, App Settings ni secretos nuevos.

### Fase 6.4 — Tablero, transacciones globales y bitácora de webhooks (admin)
- **Migración `AdminDashboard`** (no destructiva): agrega la columna nula `AuditLogs.WebhookEventId` (índice filtrado) y cinco índices para las consultas globales del admin: `Payments(PaidAt)` con `INCLUDE (Amount, SaleId)`, `Sales(CreatedAt)`, `SubscriptionCharges(Status, PaidAt)`, `SubscriptionPayments(PaidAt)` y `WebhookEvents(ReceivedAt)`. Se aplica sola al arrancar. Crear índices bloquea esas tablas mientras se construyen (Azure SQL Basic/Standard no hace `ONLINE`): con pocas filas tarda segundos, pero con muchas conviene publicar en un horario tranquilo.
- **Reproceso de webhooks** (`/admin/webhooks/{id}`): vuelve a procesar el body guardado en `WebhookEvents`, sin llamar a Pey. Sirve, por ejemplo, para un pago que llegó antes de que existiera su venta o cuando Pey dejó de reintentar. No cambia la URL ni el secreto registrados en portal.mipey.mx.
- **Tablero en caché** 5 minutos en memoria del proceso: con varias instancias del App Service, cada una lo calcula aparte. No hace falta Redis. La entrada del admin (`/admin`) lleva a Clientes; el tablero está en `/admin/tablero`.
- La bitácora muestra el payload con la CLABE, el RFC y el celular enmascarados. En la base siguen crudos (como desde la 2.3): el acceso a Azure SQL y sus respaldos debe seguir restringido.
- Sin recursos, App Settings ni secretos nuevos.

### Mantenimiento 2026-11-26 — Doble envío del login
- Sin cambios para Azure: atributo en los formularios de Identity, un filtro de Razor Pages y JS. Sin recursos, App Settings ni secretos nuevos.
- Diagnóstico: la referencia de «Algo salió mal» es el `TraceIdentifier`. No sale en el log, pero la hora y la ruta (`POST … responded 400` seguido de `POST /error/400`) la ubican en el log del contenedor: `az webapp log download -g local133 -n local133` → `LogFiles/<fecha>_<instancia>_default_docker.log`.

### Ajustes 2026-11-26 — Bloque 1: marca y navegación
- Sin recursos, App Settings ni secretos nuevos.
- **Publicar las dos apps juntas** (portal y portada): las dos cambian el logo, el `favicon.ico`, el `apple-touch-icon.png` y el `icon-192.png`, y se borraron `local133.svg` e `img/local133-invertido.svg`. Si se publica una sola, las dos marcas no coinciden mientras tanto.
- **Correo**: el logo nuevo se sirve desde el portal (`/img/email/local133-email-logo.png?v=2`). Los correos viejos piden `?v=1` y reciben el PNG nuevo (mismo archivo); Gmail tiene en caché el viejo por la URL vieja.
- Los navegadores guardan el favicon en caché por su cuenta: tras publicar, el ícono de la pestaña puede tardar en cambiar.

### Ajustes 2026-11-26 — Bloque 2: concepto del cobro y «Mi información»
- **Migración `MerchantDefaultConcept`** (columna `Merchants.DefaultConcept`, `nvarchar(100)` nula): se aplica sola al arrancar (`DatabaseMigrationSetup`). Es aditiva; no toca datos.
- Sin recursos, App Settings ni secretos nuevos. El concepto que va a Pey ya no lleva el nombre del negocio; la llamada y el webhook no cambian.

### Ajustes 2026-11-26 — Bloque 3: pantallas del vendedor
- Punto 9 (recibo tipo ticket): sin cambios para Azure. Solo vista y CSS; el folio del recibo se oculta sin sesión.
- Punto 10 (Ventas: resumen del día y paginación): sin cambios para Azure. Solo vistas y CSS (resumen del día en una fila y el parcial `_Pager` con botones).
- Punto 11 («Más» con tarjetas): sin cambios para Azure. Solo vista y CSS; la tarjeta «Contraseña y acceso» liga a una página de Identity que ya existía.

### Ajustes 2026-11-26 — Bloque 4: PWA instalable
- Sin recursos, App Settings ni secretos nuevos.
- **HTTPS obligatorio**: el service worker solo se registra en HTTPS (o `localhost`). App Service ya lo da en `app.local133.com.mx`; el `scope` es la raíz de ese dominio, así que la app debe seguir publicada en la raíz (sin subcarpeta).
- **Caché de `sw.js`**: `MapStaticAssets` lo sirve con `Cache-Control: no-cache`. Si algún día se pone un CDN o Front Door delante, **no** debe guardar `/sw.js` (ni `/manifest.webmanifest`), o los navegadores tardarán en recibir la versión nueva.
- `.webmanifest` lo sirve `MapStaticAssets` como `application/manifest+json`: no hace falta configurar tipos MIME en el App Service.
- Publicar las dos apps no es necesario aquí: la PWA es solo del portal.

### Ajustes 2026-11-26 — Bloque 5: menú del admin
- Punto 13 (menú del admin): sin cambios para Azure. Solo vista, CSS y `wwwroot/js/admin-menu.js`; el estado del menú (oculto o visible) se guarda en el navegador (`localStorage`), no en el servidor.

### Ajustes 2026-11-26 — Bloque 6: categorías de productos
- **Migración `ProductCategories`** (corre sola al arrancar con `DatabaseMigrationSetup`): tabla `ProductCategories` (nombre con intercalación explícita `Latin1_General_100_CI_AS`, válida en Azure SQL sin importar la intercalación de la base) y columna `Products.CategoryId` nula con FK `ON DELETE SET NULL`. Solo agrega: los productos existentes quedan sin categoría y el catálogo se sigue viendo por nombre hasta que el vendedor use categorías.
- **Portal y portada juntos**: el contrato de `/api/public/tiendas/{slug}` gana `grouped` y `category` (opcionales). Una portada vieja con un portal nuevo ignora los campos (catálogo sin encabezados); una portada nueva con un portal viejo los recibe vacíos. Ningún orden de publicación rompe, pero los encabezados solo salen con los dos publicados.
- SortableJS va en `wwwroot/lib/sortablejs` (versionado, sin CDN en ejecución). Sin recursos, App Settings, secretos, jobs ni webhooks nuevos.

### Fase 5.12 — Planes y vigencia v2 (Básico y Pro)
- **Se publica junto con la 5.13 a la 5.18** (rama aparte): publicar solo la 5.12 dejaría a los vendedores del gratuito con una transición de Básico sin el checkout para pagarlo.
- **Migración `BasicAndProPlans`** (corre al arrancar, como las demás):
  - renombra los precios de `SystemSettings` a `Pro*` y `ProFairUseMonthlyPaid` a `FairUseMonthlyPaid`; agrega los cuatro precios de Básico (99, 990, 69, 690) y pone `TrialDays = 15`;
  - agrega `Plan` a `SubscriptionPeriods` y `SubscriptionCharges` (lo existente queda en Pro), `LastPlan` y `LockedAnnualPlan` a `Subscriptions`, y `TermsVersion`/`TermsAcceptedAt` a `SubscriptionCharges`;
  - **crea la transición de los vendedores existentes con la hora del servidor** (`SYSUTCDATETIME()`): 15 días de Básico al gratuito desde ese momento, al que está en prueba al terminarla y al que está en gracia hasta 15 días después. Cada una deja un renglón en `AuditLogs` (`PlanTransition`, actor `sistema`). Por eso **la publicación va en un horario acordado** y se anuncia (el correo del anuncio es de la 5.16).
  - Corre una sola vez: si se aplicó a mano antes (`dotnet ef database update` o un script), al arrancar no se repite.
  - Antes de publicar, respaldar la base (o tener a mano un punto de restauración de Azure SQL): el `Down` quita la transición, pero no deshace las conversiones de Básico a Pro que haya después.
- Las columnas `Free*` de `SystemSettings` se quedan hasta la 5.14, que las borra con su propia migración (`RemoveFreePlanSettings`).
- Sin recursos, App Settings, secretos, jobs ni webhooks nuevos.

### Fase 5.13 — Prueba al primer cobro
- **Se publica junto con la 5.12 y la 5.14 a la 5.18.** Sin migración, recursos, App Settings, secretos ni webhooks nuevos.
- La prueba de Pro ya no empieza al activarse la cuenta: la empieza el webhook `codi.qr.payment_received` / `codi.pn.payment_received` (o la conciliación `conciliar-pagos`) con el primer cobro pagado. Nada que configurar: es el mismo webhook.
- `suscripciones-diario` (mismo job, misma hora) suma el respaldo: empieza la prueba de los vendedores activos que ya cobraron y no la tienen. No llama a Pey.
- Al publicar, los vendedores activos que todavía no tienen suscripción (sin prueba) quedan en «sin prueba» hasta su siguiente cobro; si ya tenían pagos de antes, la primera corrida del job les empieza la prueba con la fecha de su **primer** pago (podría ya haber terminado). En la base de producción no debería haber ninguno: hasta la 5.12 la prueba empezaba al activarse.

### Fase 5.14 — Acceso por plan y vencido
- **Se publica junto con la 5.12, la 5.13 y la 5.15 a la 5.18.** Desde aquí el vencido ya no genera cobros: publicarla sin el checkout dejaría a los vendedores sin forma de volver a cobrar.
- **Migración `RemoveFreePlanSettings`** (corre al arrancar, después de `BasicAndProPlans`): borra `FreeMonthlyPaidLimit`, `FreeMonthlyGeneratedLimit` y `FreeHistoryDays` de `SystemSettings` y rehace el check `CK_SystemSettings_Limits`. No toca datos de vendedores. El `Down` las vuelve a crear con 100, 300 y 30.
- Sin recursos, App Settings, secretos, jobs ni webhooks nuevos. El webhook de pagos sigue abonando las ventas generadas antes de vencer.

### Fase 5.15 — Checkout por pasos
- **Se publica junto con la 5.12 a la 5.14 y la 5.16 a la 5.18.** Sin migración: las columnas `Plan`, `TermsVersion` y `TermsAcceptedAt` de `SubscriptionCharges` ya las creó `BasicAndProPlans`.
- Sin recursos, App Settings, secretos, jobs ni webhooks nuevos.
- **URLs de regreso de Pey**: siguen saliendo de `App__PublicBaseUrl` (HTTPS obligatorio). `successUrl` no cambia (`/app/plan/pago/{id}`); `backUrl` ahora es el resumen del pedido (`/app/plan/checkout/{plan}/{paquete}`). Los links que ya existían conservan su `backUrl` viejo (`/app/plan`), que sigue funcionando.
- La casilla del resumen enlaza a `{App__LandingUrl}/terminos` y el cargo guarda `LegalDocuments.CurrentTermsVersion`. Cuando la 5.18 cambie la versión, la portada con los Términos nuevos se publica **antes o junto** con Web.
- Ya no existe `POST /app/plan/pagar`; ninguna liga externa lo usaba (solo el formulario de «Mi plan»).
- **Ajuste del 2026-11-27 (checkout simplificado: solo 1 mes y Anual, plan y duración en una página)**: sin cambios para Azure. Sin migración (`ThreeMonths`/`SixMonths` se quedan en el enum por los cargos que ya existen), recursos, App Settings, secretos, jobs ni webhooks nuevos. Un link pendiente de 3 o 6 meses que ya exista se puede seguir pagando y se abona; su «Regresar» (`/app/plan/checkout/{plan}/3-meses|6-meses`) redirige a la sección del plan.

### Fase 5.16 — Recordatorios, referidos y avisos
- **Se publica junto con la 5.12 a la 5.15, la 5.17 y la 5.18.**
- **Migración `PlanChangeAnnouncement`** (corre al arrancar, después de `BasicAndProPlans` y `RemoveFreePlanSettings`). Solo cambia datos:
  - renombra en `Notifications` los tipos `DowngradedToFree` → `PlanExpired` y `ProDaysEnding` → `PlanDaysEnding`;
  - inserta un renglón global `PlanChange` en `AuditLogs` (actor `sistema`) con `SYSUTCDATETIME()`. **Esa hora es el corte del anuncio**: el `suscripciones-diario` siguiente manda el aviso y el correo «Nuevos planes: Básico y Pro» a los vendedores registrados antes, no dados de baja. Lo sigue intentando durante 30 días y se manda una sola vez por vendedor (llave `planes-2026-12`).
- Como `BasicAndProPlans`, se publica en el horario acordado: el anuncio sale a las 9:00 (México) del día siguiente a la publicación. Con Resend configurado, esos correos **salen de verdad** a todos los vendedores existentes.
- El job es el mismo (`suscripciones-diario`, 9:00 México) y sigue sin crear links de Pey. Los botones de los recordatorios llevan al checkout (`{App__PublicBaseUrl}/app/plan/checkout…`), así que `App__PublicBaseUrl` debe ser la URL pública con HTTPS, como ya se exige.
- Sin recursos, App Settings, secretos ni webhooks nuevos.

### Ajustes 2026-11-27 — Recibo y catálogo en la portada; concepto del link de la suscripción
- **Recibo** (`/recibo/{token}`) y **catálogo** (`/tienda/{slug}`) públicos ahora los sirve el App Service de la **portada** (`Local133.LandingPage`). La portada sigue **sin base de datos ni Blob**: pide los datos al portal por HTTPS (`GET {Landing__AppUrl}/api/public/recibos/{token}` y `/api/public/tiendas/{slug}`).
  - App Settings de la portada: `Landing__AppUrl` = URL pública del portal (`https://app.local133.com.mx`). La portada debe poder salir a internet hacia el portal (sin restricciones de red de salida que lo impidan).
  - App Settings del portal: `App__LandingUrl` = URL pública de la portada (`https://local133.com.mx`); con ella se arman las ligas del recibo (WhatsApp, «Ver recibo») y del catálogo («Catálogo en línea»). `App__PublicBaseUrl` sigue siendo la URL pública del portal: con ella salen las URLs absolutas de las imágenes (logo del recibo, foto, logo y miniaturas del catálogo), que se siguen sirviendo desde el portal y el Blob.
  - Las rutas viejas del portal (`/recibo/{token}`, `/tienda/{slug}`) responden **301** a la portada: publicar la portada **antes o junto** con el portal, o las ligas ya compartidas redirigirán a una página que aún no existe.
  - `/api/public/*` es anónima y de solo lectura (expone lo mismo que las páginas públicas). Si se pone un WAF o restricciones de acceso al portal, dejar pasar esas rutas.
- **Link de pago de la suscripción**: la metadata lleva una llave nueva `concept` («Local133 plan Pro 12 meses»). Sin migración, recursos, secretos, jobs ni webhooks nuevos.

### Ajustes 2026-11-27 — Llave de la API pública y límite por IP en la portada
- **Secreto nuevo `PublicApi__Key`**, con **el mismo valor** en el App Service del portal y en el de la portada (App Settings o referencia a Key Vault; generar uno aleatorio de al menos 32 caracteres, p. ej. `openssl rand -base64 32`). La portada lo manda en `X-Local133-Key` a `/api/public`; el portal responde 401 sin él y **500 si al portal le falta** (la API no queda abierta por olvido). Configurarlo en los dos antes o junto con la publicación; si no, el recibo y el catálogo públicos dirán «No pudimos cargar…». Para rotarlo: cambiar el valor en los dos sitios (unos segundos de 503 mientras reinician).
- **Límite por IP en la portada** (sin recursos nuevos): `RateLimiting__ReceiptPermitLimit` (30), `RateLimiting__StorefrontPermitLimit` (60) y `RateLimiting__WindowSeconds` (60) tienen valores por defecto en `appsettings.json`; solo se configuran para cambiarlos. La IP del cliente sale de `X-Forwarded-For` (último valor, el del front-end de App Service): la portada configura los forwarded headers en `Program.cs`, así que ya **no** se necesita el App Setting `ASPNETCORE_FORWARDEDHEADERS_ENABLED` (si está, es redundante: el encabezado ya procesado no se vuelve a aplicar). El contador vive en memoria de cada instancia: con escalado a varias instancias el límite efectivo se multiplica (aceptable; un límite compartido requeriría Redis o Front Door).
### Fase 5.17 — Admin
- **Se publica junto con la 5.12 a la 5.16 y la 5.18.**
- Sin cambios para Azure: sin migración (los precios de Básico y el `Plan` de periodos y cargos ya los creó `BasicAndProPlans`), recursos, App Settings, secretos, jobs ni webhooks nuevos.
- Antes de publicar, revisar los precios en `/admin/parametros`: la regla nueva exige Básico < Pro (también entre los de fundador). Si en producción quedó algún precio de prueba (p. ej. Pro fundador en $0.01), la pantalla no dejará guardar hasta corregirlo.

### Fase 5.18 — Portada y textos legales
- **Se publica junto con la 5.12 a la 5.17**, y la portada (`Local133.LandingPage`) **antes o junto con** Web:
  - la casilla del checkout enlaza a `{App__LandingUrl}/terminos`;
  - el cargo guarda `LegalDocuments.CurrentTermsVersion`, que ahora es `2026-11-27`;
  - si Web sale primero, los pedidos guardarían la versión nueva mientras la portada todavía muestra la `2026-11-24`, con el plan gratuito.
- Las dos apps comparten `LegalDocuments.cs` (enlazado): se publican desde el mismo commit.
- El Aviso de privacidad también pasa a la `2026-11-27`. Los vendedores que se registren desde la publicación guardan las dos versiones nuevas; a los existentes no se les pide reaceptar (pendiente con el abogado, §13 del diseño).
- Sin migración, recursos, App Settings, secretos, jobs ni webhooks nuevos. La portada sigue sin base: si en producción se cambia un precio o los días de prueba desde `/admin/parametros`, hay que cambiar a mano `_Pricing.cshtml` y los Términos, y publicar la portada.

### Ajustes 2026-11-28 — Ventana de compra, un botón en «Mi plan» y conversión 1 a 1
- Sin cambios para Azure: sin migración, recursos, App Settings, secretos, jobs ni webhooks nuevos.
- Los Términos pasan a la versión `2026-11-28` (`LegalDocuments.CurrentTermsVersion`, compartido por las dos apps): publicar la **portada y Web desde el mismo commit**, la portada antes o junto con Web, como en la 5.18. Si Web sale primero, los pedidos guardarían la `2026-11-28` mientras la portada todavía muestra la `2026-11-27`.

### Ajuste 2026-11-28 — Días de prueba en la tarjeta del plan
- Sin cambios para Azure: solo cambia el título «Prueba: te quedan N días» (`PlanStatus.TrialDaysLeft`). Al publicar, los vendedores en prueba con días encadenados (la transición de Básico de `BasicAndProPlans` o un Básico pagado) ven los días de la prueba en vez del total de la cadena.

### Ajuste 2026-11-28 — Sesión persistente con Google y Facebook
- Sin migración, recursos, App Settings, secretos, jobs ni webhooks nuevos. La cookie `local133.auth` del login externo ahora sale con `expires` (14 días, renovables).
- **Llaves de Data Protection**: el código no las configura (`AddDataProtection` no existe). En App Service con la pila integrada, ASP.NET Core las guarda solo en `/home/ASP.NET/DataProtection-Keys`, que se conserva entre reinicios y despliegues. Si se cambia a un contenedor propio sin `WEBSITES_ENABLE_APP_SERVICE_STORAGE=true`, o a varias instancias con almacenamiento separado, **cada despliegue cerraría la sesión de todos**: guardar las llaves en la base o en Blob Storage (`PersistKeysToDbContext` / `PersistKeysToAzureBlobStorage`). Verificar después del próximo despliegue que un vendedor con sesión no tiene que volver a entrar.

### Fase 7.1 — Lista de espera y registro por invitación
- **Migración** `WaitlistAndInvitations` (tablas `WaitlistEntries` e `Invitations`): se aplica sola al arrancar (`DatabaseMigrationSetup`).
- **App Settings** (no son secretos):
  - portal: `Registration__Mode` = `InviteOnly` (el valor por defecto en el código) u `Open`;
  - portada: `Landing__SignUpMode` = `Waitlist` (por defecto en el código) u `Open`;
  - desde el 2026-12-04 los `appsettings.json` de los dos traen `Open`: sin App Setting, el portal y la portada publicados quedan con el registro abierto. Para cerrarlo hay que poner `Registration__Mode=InviteOnly` y `Landing__SignUpMode=Waitlist` en los App Services;
  - opcionales en el portal: `RateLimiting__WaitlistPermitLimit` (5) y `RateLimiting__WaitlistWindowSeconds` (600).
- **Orden de publicación**: (1) publicar el portal con `Registration__Mode=Open` para revisar la lista y el admin en producción; (2) cambiar a `InviteOnly` (desde ahí nadie se registra sin invitación aunque la portada diga «Prueba 15 días gratis»: el portal redirige a la lista); (3) publicar la portada con `Landing__SignUpMode=Waitlist`. Para reabrir: `Registration__Mode=Open` en el portal y luego `Landing__SignUpMode=Open` en la portada; basta reiniciar los App Services.
- **Textos legales**: el Aviso de privacidad pasa a `2026-11-29` (`LegalDocuments`, compartido): publicar la portada y el portal desde el mismo commit, la portada antes o junto con el portal.
- **Límite por IP** del `POST /lista-de-espera`: en memoria de cada instancia (con varias instancias, el límite efectivo se multiplica). Usa `RemoteIpAddress`: declarar la red del front-end de App Service en `ForwardedHeaders__KnownNetworks__0` (o `KnownProxies`), o todas las peticiones compartirán la IP del proxy y el límite se agotará para todos.
- **Liga del correo de invitación**: sale de `App__PublicBaseUrl` (o del host de la petición del admin): fijarla en `https://app.local133.com.mx`.
- Sin jobs, webhooks ni secretos nuevos. El borrado a los 12 meses que promete el aviso todavía no tiene job.

### Ajustes 2026-11-30 — Modal «Invitar a alguien» y avisos tipo toast
- Sin cambios para Azure: sin migración, App Settings, secretos, jobs ni webhooks. Los avisos viajan en la cookie de TempData que ya existía.

### Ajustes 2026-11-30 — Buscadores, chips de filtros, logo en Clientes, portada y pago antes del primer cobro
- Sin cambios de recursos, App Settings, secretos, jobs ni webhooks; sin migración.
- **Términos `2026-11-30`** (`LegalDocuments.CurrentTermsVersion`, compartido): publicar la portada y el portal desde el mismo commit, la portada antes o junto con el portal (los pedidos nuevos guardan la versión nueva).
- El logo del listado de Clientes se lee de `IFileStorage` (el mismo Blob Storage de «Mi información»); no requiere configuración nueva.

### Ajuste 2026-12-01 — Horario del sondeo de cuentas bancarias
- `sondeo-cuentas-bancarias` pasa de cada 30 min a las 9:00, 13:00 y 18:00 (`0 9,13,18 * * *`, `America/Mexico_City`). Sin cambios de recursos, App Settings, secretos ni webhooks; sin migración. El sitio actualiza el cron del job al arrancar (`AddOrUpdate`), no hay que tocar Hangfire a mano.

### Ajuste 2026-12-01 — «Invitar» de vendedores adicionales en modal
- Sin cambios para Azure: solo vista y controlador; sin migración, App Settings, secretos, jobs ni webhooks.

### Fase 8.1 — Sesión única
- **Migración** `SingleSession` (columna `AspNetUsers.CurrentSessionId`): se aplica sola al arrancar (`DatabaseMigrationSetup`). Sin recursos, App Settings, secretos, jobs ni webhooks nuevos.
- **Al desplegar, todos vuelven a iniciar sesión una vez**: las cookies anteriores no traen el claim `local133:sid` y se rechazan. Avisarlo a los vendedores del piloto si ya hay.
- **Varias instancias**: la validación de la sesión es por petición contra la base, así que funciona igual; el aviso en vivo `SessionEnded` (SignalR) solo llega si la sesión vieja está conectada a la misma instancia que atendió el login nuevo. Con más de una instancia, usar Azure SignalR Service (o un backplane) para el hub; sin él, la pantalla del QR se entera en su siguiente consulta (401).
- **Data Protection**: igual que antes (ver «Sesión persistente con Google y Facebook»): si se pierden las llaves, todos salen; no cambia nada para la sesión única.
- Una consulta extra por petición autenticada (`AspNetUsers` por llave primaria): sin impacto esperado en Azure SQL con el tráfico del piloto.

### Fase 8.2 — Modelo y acceso de los vendedores adicionales
- **Migración** `AdditionalSellersModel`: tabla `MerchantMembers`, columnas `Sales.SellerMemberId` y `Sales.SellerName`, y el rol `Seller` sembrado en `AspNetRoles`. Se aplica sola al arrancar (`DatabaseMigrationSetup`). Sin recursos, App Settings, secretos, jobs ni webhooks nuevos.
- Las sesiones abiertas siguen sirviendo: los claims del dueño no cambian (el vendedor adicional solo existe desde la 8.3/8.4, con su invitación).
- Pey, la metadata del cobro y el webhook no cambian: el cobro de un vendedor adicional va con el `bankAccountId` del negocio.

### Fase 8.3 — Invitación y alta del vendedor adicional
- **Migración** `SellerInvitations`: tabla `MerchantInvitations` y columna `SystemSettings.MaxAdditionalSellers` (3). Se aplica sola al arrancar (`DatabaseMigrationSetup`). Sin recursos, secretos, jobs ni webhooks nuevos.
- **Liga del correo** `/equipo/invitacion/{token}`: se arma con `App:PublicBaseUrl` (`App__PublicBaseUrl`) como la de la lista de espera; en producción tiene que ser el dominio público del portal o el correo llevará `localhost`. El correo sale por Resend (`Resend__ApiKey`), como los demás.
- **Aviso de privacidad `2026-12-01`** (`LegalDocuments.CurrentPrivacyNoticeVersion`, compartido): publicar la portada y el portal desde el mismo commit, la portada antes o junto con el portal.
- El alta del vendedor adicional no depende de `Registration__Mode`: con `InviteOnly` entra igual con la invitación del dueño.
- Mientras no haya pantalla del dueño (8.4) no se emiten invitaciones en producción: publicar la 8.3 no cambia nada visible para los vendedores.

### Fase 8.4 — Pantalla del dueño «Vendedores adicionales»
- Sin cambios para Azure: sin migración (la columna `SystemSettings.MaxAdditionalSellers` llegó en la 8.3 y las acciones nuevas de `AuditLogs` se guardan como texto), sin recursos, App Settings, secretos, jobs ni webhooks.
- Desde esta subfase los dueños **sí emiten invitaciones** en producción (`/app/vendedores`): la liga del correo se arma con `App:PublicBaseUrl` (`App__PublicBaseUrl`), que tiene que ser el dominio público del portal, y el correo sale por Resend (`Resend__ApiKey`).
- Publicar la 8.5 antes o junto con la 8.4 (ver la 8.2): hasta la 8.5 el vendedor adicional ve todas las ventas del negocio.
- Desactivar a un vendedor adicional limpia su `CurrentSessionId`: su cookie deja de servir en la siguiente petición en cualquier instancia (la validación es contra la base).

### Fase 8.5 — Ventas por vendedor
- Sin cambios para Azure: sin migración (las columnas `Sales.SellerMemberId`/`SellerName` llegaron en la 8.2), sin recursos, App Settings, secretos, jobs ni webhooks.
- **Publicarla junto con la 8.4** (o antes): con ella el vendedor adicional deja de ver las ventas de los demás.
- SignalR: grupo nuevo `member-{id}` para el vendedor adicional. Con varias instancias aplica lo mismo que en la 8.1: los avisos `PaymentReceived` necesitan Azure SignalR Service (o un backplane) para llegar a una conexión de otra instancia; sin él, la pantalla del QR se entera por su polling de `/api/sales/{id}`.

### Fase 8.6 — Experiencia del vendedor adicional y cierre
- Sin cambios para Azure: sin migración (la acción nueva `SellerJoined` de `AuditLogs` se guarda como texto), sin recursos, App Settings, secretos, jobs ni webhooks.
- **Términos `2026-12-01`**: viven en la portada y su versión (`LegalDocuments.CurrentTermsVersion`) la usa el portal al registrar y en cada pedido. Publicar la portada y el portal juntos, como en cada cambio de versión. Nadie tiene que volver a aceptar.
- Publicar con la 8.4 y la 8.5: la portada y la tabla de planes ya anuncian los vendedores adicionales (sin «Próximamente»).
### Ajuste 2026-12-01 — Sin login con Facebook
- **App Settings**: borrar `Authentication__Facebook__AppId` y `Authentication__Facebook__AppSecret` si existen (ya no se leen; dejarlas no registra el proveedor).
- **Meta for Developers**: quitar la URI `https://<dominio>/signin-facebook` de la app o desactivarla. En Google no cambia nada.
- **Cuentas que solo entraban con Facebook**: sus filas en `AspNetUserLogins` quedan inertes (no se borran). Para saber si hay: `SELECT COUNT(*) FROM AspNetUserLogins WHERE LoginProvider = 'Facebook'`. Recuperan el acceso con «¿Olvidaste tu contraseña?», que les define una.
- **Aviso de privacidad**: el texto deja de mencionar a Facebook dentro de la misma versión `2026-12-01` (de la 8.3, aún sin publicar): publicar la portada y el portal desde el mismo commit, como en la 8.3.
- Sin migración, recursos, secretos, jobs ni webhooks nuevos.
### Mantenimiento 2026-12-02 — Correo de contacto y `www`
- **DNS (Akky)**: nunca activar el «redireccionamiento de correo» de Akky. Apaga los DNS personalizados y el 2026-12-02 tiró la portada, el portal y los registros de Resend; soporte confirmó que no conviven. Antes de cualquier cambio en Akky, guardar una captura de la zona.
- **`contacto@local133.com.mx`**: reenvío con ImprovMX (cuenta gratuita, alias a un Gmail). En la raíz: MX `mx1.improvmx.com` (10) y `mx2.improvmx.com` (20), y TXT `v=spf1 include:spf.improvmx.com ~all`. Es el único SPF de la raíz; el de Resend está en `send.notificaciones` y no cambia.
- **A de la raíz**: `20.118.138.143` y `20.118.138.156`, las *posibles IPs de entrada* del App Service de la portada (`local133landing`). Si la portada se recrea o cambia de plan o región, revisarlas.
- **`www.local133.com.mx`**: CNAME a `local133landing-dkhkewfbcxc4f7f9.westus3-01.azurewebsites.net` + TXT `asuid.www`, dado de alta en `local133landing` con certificado administrado (SNI). La redirección 301 a la raíz la hace la portada en código (`UseRewriter` + `AddRedirectToNonWww`, `Program.cs`): hasta publicarla, `www` sirve la portada sin redirigir.
- Sin App Settings, secretos, migraciones ni jobs nuevos.
- **Términos y Aviso de privacidad `2026-12-02`** (correo de contacto, responsable y domicilio en lugar de los marcadores; los Términos sin el cuadro de borrador): `LegalDocuments` es compartido, así que publicar la portada y el portal desde el mismo commit, la portada antes o junto con el portal.
- **Migración `MarketingEmailsConsent`** (casilla opcional de correos de novedades y promociones en el alta): agrega `AspNetUsers.MarketingEmailsAcceptedAt` (nullable). Se aplica sola al arrancar el portal (`Database:MigrateOnStartup`). Sin App Settings ni secretos nuevos.
### Ajuste 2026-12-02 — Cobro simulado para videos
- `/app/cobrar/demo` responde 404 salvo con `Demo__SimulatedSale=true`. **En producción dejarlo sin definir (o `false`)**: si se prende para grabar un video, apagarlo al terminar (cualquier vendedor con sesión podría mostrar un QR que no cobra).
- Sin migración, secretos, jobs ni webhooks nuevos.
### Ajuste 2026-12-02 — Bienvenida al vendedor nuevo
- **Migración `MerchantWelcome`**: agrega `Merchants.WelcomeShownAt` (nullable) y la llena con `CreatedAt` para los vendedores que ya existen (no ven la ventana de bienvenida). Se aplica sola al arrancar el portal (`Database:MigrateOnStartup`).
- **Correo de bienvenida**: sale por Resend (`Resend__ApiKey`) al crear una cuenta confirmada o al confirmar el correo; la liga del botón se arma con `App:PublicBaseUrl` (`App__PublicBaseUrl`), como los demás avisos. Sin ella, el aviso se guarda y el correo no sale (queda en el log).
- Sin recursos, secretos, jobs ni webhooks nuevos.
### Ajustes 2026-12-02 (menú «Más»)
- Sin cambios para Azure: solo vista, SCSS (compilado en el publish) y una segunda hoja de Google Fonts que pide el navegador en «Más». Sin migraciones, configuración, secretos, jobs ni webhooks nuevos.

### Ajustes 2026-12-03 («Contraseña y email»)
- Sin cambios para Azure: solo vistas de Identity y layouts. Sin migraciones, configuración, secretos, jobs ni webhooks nuevos.

### Fase 9.1 — Infraestructura de notificaciones push
- **Migración `PushSubscriptions`**: tabla `PushSubscriptions` (dispositivos suscritos, ligados al usuario y a su sesión). Se aplica sola al arrancar el portal (`Database:MigrateOnStartup`).
- **Llaves VAPID** en App Settings / Key Vault: `WebPush__PublicKey` y `WebPush__PrivateKey` (ver la tabla de arriba). Generar un par **solo para producción**; nunca reutilizar el de desarrollo. No se rotan sin un plan: los navegadores rechazan las suscripciones hechas con la llave vieja.
- **Salida HTTPS** a los servicios de push (`fcm.googleapis.com`, `updates.push.services.mozilla.com`, `*.push.apple.com`, `*.notify.windows.com`). App Service la permite por defecto; revisarlo si se agrega VNet, NAT o reglas de salida.
- **Cola en memoria** por instancia (`PushDispatcher`, un `BackgroundService` dentro del mismo App Service): sin recursos nuevos. Lo encolado se pierde si la instancia se reinicia; con varias instancias cada una manda lo suyo.
- `sw.js` sigue sin huella y con `no-cache`: si se pone un CDN o Front Door delante, no cachearlo (los navegadores toman la versión nueva solos).
- **Aviso de privacidad `2026-12-03`** (`LegalDocuments.CurrentPrivacyNoticeVersion`, compartido): publicar la portada y el portal desde el mismo commit, la portada antes o junto con el portal.
- Sin jobs de Hangfire ni webhooks nuevos.

### Fase 9.2 — Pago recibido
- **Migración `NotificationPreferences`** (preferencias de notificaciones, una fila por usuario). Se aplica sola al arrancar el portal.
- Sin configuración, secretos, jobs ni webhooks nuevos: el push de «pago recibido» sale del mismo webhook y de la conciliación, por la cola en memoria de la 9.1.

### Fase 9.3 — Alertas críticas del admin
- **Migración `AdminAlerts`** (historial de alertas del admin, `DedupKey` único). Se aplica sola al arrancar el portal.
- **Job nuevo de Hangfire `vigilar-webhooks`** (`*/15 * * * *`, hora de México): lo programa el sitio al arrancar con `Jobs:Enabled`. También un **filtro global** de Hangfire que avisa cuando un job falla (A5): sin configuración.
- **Monitor en segundo plano** (`OperationSignalsMonitor`, `BackgroundService` dentro del App Service) que revisa cada minuto los contadores en memoria de A1, A3 y firmas inválidas. Los contadores son **por instancia**: con varias instancias, cada una cuenta lo suyo y la alerta puede tardar más en dispararse (aceptable). Requiere «Always On» para que corra sin tráfico (ya necesario para Hangfire).
- **Umbrales opcionales** en App Settings (si no, los de `appsettings.json`): `AdminAlerts__PeyUnavailableThreshold`, `AdminAlerts__PeyUnavailableWindowMinutes`, `AdminAlerts__InvalidSignatureThreshold`, `AdminAlerts__InvalidSignatureWindowMinutes`, `AdminAlerts__FailedWebhookThreshold`, `AdminAlerts__FailedWebhookWindowMinutes`, `AdminAlerts__MissingWebhooksHours`, `AdminAlerts__PeyAuthWindowMinutes`, `AdminAlerts__MonitorIntervalSeconds`, `AdminAlerts__MonitorEnabled`.
- **Correo a los admins**: sale a todos los usuarios con rol `Admin` y correo confirmado, con la llave de Resend (`Resend__ApiKey`) y la liga armada con `App__PublicBaseUrl` (sin ella, fuera de Development, la alerta se guarda y sale el push, pero no el correo). Revisar que el admin de producción tenga el correo confirmado.
- Sin secretos ni webhooks nuevos. Para recibir el push, cada admin lo activa en `/admin/notificaciones` desde su dispositivo.

### Fase 9.4 — Cuenta y plan del vendedor
- **Migración `NotificationPreferencesSummaries`**: columna `NotificationPreferences.SummariesAndRewards` (encendida en las filas que ya existen). Se aplica sola al arrancar el portal.
- Sin configuración, secretos, jobs ni webhooks nuevos: los push de la cuenta, del plan y de los resúmenes salen de los mismos jobs, webhooks y acciones del admin, por la cola en memoria de la 9.1. El correo nuevo de la cuenta con error usa Resend y `App__PublicBaseUrl`, como los demás avisos.

### Fase 9.6 — Operación del admin
- **Migración `NotificationPreferencesAdminOperations`**: columna `NotificationPreferences.AdminOperations` (encendida en las filas que ya existen). Se aplica sola al arrancar el portal.
- **Job nuevo de Hangfire `resumen-admin`** (`0 21 * * *`, hora de México, A11): lo programa el sitio al arrancar con `Jobs:Enabled`. Requiere «Always On» (ya necesario para Hangfire).
- A7 (pago de suscripción), A8 (lista de espera y registro) y A12 (vencidos, al terminar `suscripciones-diario`) salen del webhook, del registro, del formulario público y del job que ya existían, por la cola en memoria de la 9.1. Solo push: sin correo, configuración, secretos ni webhooks nuevos.

### Mantenimiento 2026-12-04 — Sondeo de la cola de Hangfire
- `QueuePollInterval` de Hangfire pasa de `TimeSpan.Zero` a **15 s** (`Web/Jobs/JobsSetup`). Con `Zero`, Hangfire.SqlServer 1.8 consulta `HangFire.JobQueue` cada ~200 ms, aunque no haya tráfico y por cada instancia.
- **Medición local** (Extended Events, 60 s, sitio sin tráfico, jobs activos): antes, 293 consultas a la cola y 389 comandos SQL por minuto, más 312 `sp_reset_connection`; después, 16 consultas a la cola y 182 comandos, más 46 `sp_reset_connection`. Lo que queda son los programadores de Hangfire y los jobs de cada minuto (`expirar-ventas`, `conciliar-pagos`).
- Sin cambios de recursos, App Settings, secretos, webhooks ni migraciones. Para confirmarlo en Azure: en Application Insights, las dependencias SQL por minuto con el sitio sin uso deben bajar a unas pocas decenas.
