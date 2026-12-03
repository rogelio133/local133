# Ajustes 2026-12-03 — «Contraseña y email» dentro de cada portal

## Qué se hizo
- **Manage dentro del portal**: `Areas/Identity/Pages/Account/Manage/_Layout.cshtml` elige el layout por rol.
  - Dueño o vendedor adicional ⇒ `_MerchantLayout`. Conserva la barra inferior con «Más» activa: la Razor Page no tiene controlador y cae en `"More"`. Arriba van «‹ Más», el título «Contraseña y email», el subtítulo «Cambia tu contraseña y email» y las pills horizontales (`data-manage-merchant`).
  - Admin ⇒ `_AdminLayout`, con «Mi cuenta» activa en su menú (`RouteData["page"]` que empieza con `/Account/Manage`). Conserva el título «Mi cuenta» y el menú en columna.
  - Cualquier otro ⇒ el `_Layout` público, como antes.
- `_MerchantLayout` ya no invoca `PlanBanner` en Razor Pages. Sus vistas están en `Areas/Merchant/Views/Shared/Components` y una página de Identity no las encuentra: con el plan en gracia o vencido, la página habría fallado.
- **Menú interno** (`_ManageNav`): solo «Contraseña» y «Correo». Se quitaron «Perfil» y «Cuentas externas». Las páginas `Manage/Index` y `Manage/ExternalLogins` siguen por URL, por decisión del usuario.
- **Correo**: el resumen de validación pasó de `All` a `ModelOnly`. Con `All` se pintaba siempre un `alert-danger` vacío arriba del formulario.
- **«Más»**: el renglón dice «Contraseña y email», con el subtítulo «Cambia tu contraseña y email.». Lleva punto, como los demás subtítulos.
- **Login con Google**, cuando el correo ya tiene cuenta: el aviso ahora dice «Ya tienes una cuenta con ese correo. Entra con tu contraseña.». Ya no manda a «Mi cuenta → Cuentas externas».
- Documentación: `docs/claude/identity.md`, `vendedor.md` y `notificaciones.md`.

## Pruebas
- `Merchants/MoreTests` tiene pruebas nuevas:
  - título y subtítulo del renglón;
  - ChangePassword y Email dentro del portal, con «Más» activa y solo Contraseña y Correo;
  - Correo sin resumen de validación vacío;
  - ChangePassword con el plan vencido responde 200;
  - el vendedor adicional ve su barra (Cobrar · Ventas · Más).
- `Home/NavigationTests`: Manage del vendedor con la barra inferior, sin «Perfil» ni «Cuentas externas»; Manage del admin dentro de su layout con «Mi cuenta» activa.
- `dotnet build` termina sin advertencias. Las pruebas afectadas (More, Navigation, AdminMenu, ExternalLogin, Profile y SellerExperience) pasan: 104.

## Revisión con Playwright
El sitio corrió desde Bash con `Resend__ApiKey= Pey__ApiKey= Jobs__Enabled=false Registration__Mode=Open`.
- **Vendedor** (`cuenta1203@prueba.mx`), en `ChangePassword` y `Email` a 375, 768 y 1280 px:
  - sin scroll horizontal;
  - «Más» activa: en la barra inferior a 375 y en la superior a 768 y 1280;
  - el botón no queda tapado por la barra;
  - sin cuadro rojo vacío en Correo;
  - consola limpia y sin 404.
- Validación en cliente:
  - en Contraseña, el envío vacío marca los dos campos sin mandar el POST;
  - en Correo, un correo inválido se marca en el campo.
- Flujo de Contraseña:
  - la contraseña actual incorrecta muestra «La contraseña es incorrecta.»;
  - el cambio correcto muestra «Tu contraseña se cambió.».
- **Admin** (`admin1203@prueba.mx`), en `ChangePassword` a 375, 768 y 1280 px:
  - el layout del admin tiene «Mi cuenta» activa: en el offcanvas en móvil y tablet, y en el riel en escritorio;
  - las pills son Contraseña y Correo;
  - no hay barra inferior;
  - sin scroll horizontal; consola limpia.
- Capturas: `.playwright-mcp/cuenta-vendedor-375.png`, `cuenta-vendedor-768.png`, `cuenta-vendedor-1280.png`, `cuenta-admin-375.png`, `cuenta-admin-768.png` y `cuenta-admin-1280.png`.

## Usuarios de prueba creados (contraseña `Prueba1234!`)
- `cuenta1203@prueba.mx`: dueño (Merchant). Se registró en el sitio y se confirmó con el correo de `App_Data/emails`. Sirvió para revisar «Más» y Manage del vendedor.
- `admin1203@prueba.mx`: Admin. Se registró como vendedor y por SQL se marcó el correo como confirmado y se cambió el rol `Merchant` por `Admin`. Conserva su fila en `Merchants`. Sirvió para revisar «Mi cuenta» del admin.

## Pendientes
- Sin revisar en el navegador: Manage del vendedor adicional y del vendedor con el plan vencido. Solo los cubren las pruebas de integración.
