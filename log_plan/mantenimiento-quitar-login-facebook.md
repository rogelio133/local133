# Mantenimiento 2026-12-01 — Sin login con Facebook

## Qué se pidió
Quitar el login con Facebook: ya no se va a usar. Se queda el login con correo y contraseña, y el de Google.

## Qué se hizo
- **Proveedor**: `IdentitySetup.AddExternalLogins` solo registra Google. Las llaves `Authentication:Facebook:*` ya no se leen.
- **Paquete**: se quitó `Microsoft.AspNetCore.Authentication.Facebook` de `Local133.Web.csproj` y de `Directory.Packages.props`.
- **Vistas y textos**:
  - `_ExternalProviderButton` ya no tiene el ícono `bi-facebook`;
  - el mensaje `MerchantSignUpInput.EmailMismatch` dice «Entra con la cuenta de Google de ese correo…»;
  - la tarjeta «Cómo funciona» de `/app/vendedores` dice «con contraseña o con Google»;
  - en la portada, el hero y «Cómo funciona» dicen «con tu correo o Google».
- **Aviso de privacidad** (portada): ya no nombra a Facebook entre los datos que se recaban ni entre los terceros. Se queda en la versión `2026-12-01` (la de la 8.3, todavía sin publicar).
- **Comentarios** de Identity, cookies y pruebas: «Google» en vez de «Google/Facebook».
- **Documentación vigente**: `CLAUDE.md`, `docs/claude/identity.md`, `docs/claude/vendedor.md`, `README.md`, `azure.md` y `PLAN_DESARROLLO.md`. Las bitácoras anteriores y los diseños de `actualizaciones/` no se tocaron: son históricos.

## Cuentas que ya usaban Facebook
- Las filas `LoginProvider = 'Facebook'` de `AspNetUserLogins` **no se borran**. Quedan inertes: Manage › «Inicios de sesión externos» las sigue listando y deja quitarlas.
- Quien solo entraba con Facebook recupera el acceso con «¿Olvidaste tu contraseña?», que le define una.
- Para revisarlo en producción: `SELECT COUNT(*) FROM AspNetUserLogins WHERE LoginProvider = 'Facebook'`.

## Pruebas
- `ExternalProvidersRegistrationTests` (sin base, corre en CI):
  - con credenciales solo se registra Google;
  - prueba nueva `Las_credenciales_de_Facebook_ya_no_registran_nada`.
- Se renombraron las pruebas de referidos y del candado que decían «Google_o_Facebook». Siguen usando el esquema falso "Fake".
- `dotnet build`: 0 advertencias. `dotnet test`: unitarias 892/892, portada 94/94, integración 1202/1205.
- Las 3 que fallan son de `SubscriptionDailyJobTests` y no tienen que ver con este cambio: `El_anual_15_dias_antes_avisa_una_sola_vez_sin_crear_links`, `No_avisa_a_dados_de_baja_ni_en_el_onboarding` y `Fuera_de_las_ventanas_no_avisa`. Dependen del reloj real: el 1 de diciembre el job manda el resumen mensual (`MonthlySummarySent = True`) y las pruebas esperan `False`.

## Revisión en navegador (Playwright, 375, 768 y 1280 px)
Sin scroll horizontal, consola sin errores y sin «facebook» en el HTML en ninguna de las pantallas:
- **Portada**: «Cómo funciona» en modo lista de espera («…crea tu cuenta con tu correo o Google.»). La variante de registro abierto (hero y paso 1) solo cambia el texto y no se vio en el navegador.
- **Aviso de privacidad**: las dos viñetas solo mencionan a Google.
- **Login**: solo aparece «Entrar con Google», también con las llaves de Facebook que pudieran seguir en los user-secrets.
- **`/app/vendedores`**: dueño en prueba registrado con `Registration__Mode=Open`. La tarjeta dice «…con contraseña o con Google…». En 375 px el último punto queda arriba de la barra inferior.

## Fuera del repo (lo hace el usuario)
- `dotnet user-secrets remove "Authentication:Facebook:AppId" --project src/Local133.Web` (y `AppSecret`).
- Azure: borrar las App Settings `Authentication__Facebook__*` y la URI de redirección de la app de Meta (ver `azure.md`, «Ajuste 2026-12-01 — Sin login con Facebook»).
