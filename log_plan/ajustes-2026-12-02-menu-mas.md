# Ajustes 2026-12-02 — «Más» como lista agrupada

Diseño: `actualizaciones/menu_mas_2026_12_02.md` y el tablero «Propuesta 1 · Título y subtítulo» del lienzo «Local133 — Menú «Más» (propuestas)».

## Qué se hizo
- **Lista agrupada** en `/app/mas` (`Areas/Merchant/Views/Home/More.cshtml`) en lugar de las tarjetas `.more-card`: «Tu negocio» (Mi información, Productos, Catálogo en línea sin «Pro», Vendedores adicionales, QR de tu puesto apagado) y «Tu cuenta» (Mi plan, Cuenta bancaria, Contraseña y acceso, Instalar app). Cada renglón `.more-row` lleva ícono, título, subtítulo y flecha. Se conservan las rutas, todos los `data-more-*`, `data-pwa-install hidden` y el modal de iOS; `pwa.js` no cambió.
- **Parciales**: `Home/_MoreRow` (`MoreRowViewModel`; usa `<!a>` para quitar el tag helper de URL y poder pintar el `data-more-*` sin valor) y `Home/_MoreIcon` (los SVG del diseño por clave, más `sellers` con el mismo trazo). «QR de tu puesto», «Instalar app» y «Cerrar sesión» van a mano.
- **«Invita y gana»** sale de la lista: tarjeta oscura `.more-invite` con `position: sticky`, hija directa de `.more-page`. Flota sobre la barra inferior y al final se queda debajo de «Tu cuenta». Muestra `+{SystemSettings.ReferralRewardDays}` con `aria-label` («10 días de premio por invitado», «1 día…»); con 0 no hay número.
- **`MoreViewModel`** (`Areas/Merchant/Models/MoreViewModel.cs`): `HomeController.More` lo llena solo para el dueño (plan con `IPlanAccess.GetCurrentAsync` y el parámetro de premios); el vendedor adicional recibe `MoreViewModel.Seller` sin consultas. Etiqueta de «Mi plan»: «Prueba Pro», «Básico», «Pro», en la gracia el plan que pagó con `text-bg-warning`, «Vencido» con `text-bg-danger`, y nada en el onboarding. «Prueba Pro» no existía en el código: sale del ejemplo de la especificación. Lo de mostrar en la gracia el nombre del plan pagado (y no «Gracia», como el admin) fue decisión propia. Las dos están anotadas en el plan aprobado para confirmarlas.
- **Vendedor adicional**: solo «Tu cuenta» con Contraseña y acceso, Instalar app y Cerrar sesión (`<form class="more-form">`, mismo POST con `data-disable-on-submit`). Sin «Tu negocio» ni «Invita y gana».
- **Estilos**: `Styles/_more.scss` (importado al final de `Styles/site.scss`) con los tokens `$more-*` copiados de `_landing-variables.scss` de la portada y las medidas del lienzo en px. Todo cuelga de `.more-page`, sin `!important` ni reglas sobre clases de Bootstrap. Se borró el bloque `.more-card` / `$more-card-colors` (no lo usaba otra vista).
- **Fuentes solo en «Más»**: `_Head` agrega Baloo 2 (700, 800) + Nunito Sans (400–800) cuando la vista pone `ViewData["MoreFonts"] = true`.
- **`_ComingSoonBadge`** acepta `ViewData["ComingSoonClass"]`. «Más» lo usa con `more-soon` (la píldora del diseño); en «Mi plan» y el checkout sigue igual. No se pisa desde CSS porque los `text-bg-*` llevan `!important`.

- **Centrado en escritorio** (mismo día, a pedido): la primera versión limitaba `.more-page` a 40rem y la dejaba pegada a la izquierda. Ahora `.more-page` es la columna `col-md-10 col-lg-8` dentro de `row justify-content-center`, como «Invita y gana», Productos, «Mi plan» y Ventas, y se quitó el `max-width`. Revisado: a 1280 px mide 760 px con 252 px de margen a cada lado, igual que `/app/invita`; a 768 px, 600 px con 76 px a cada lado; a 375 px no cambia (la tarjeta sigue 12 px sobre la barra). En los tres tamaños, sin scroll horizontal y con la consola limpia. Capturas `.playwright-mcp/mas-1280-centrado.png` y `mas-768-centrado.png`.

## Pruebas
- `Merchants/MoreTests`:
  - se ajustaron las regex del marcado nuevo (ligas, QR apagado con `aria-disabled`, «Instalar app» oculta);
  - `Las_tarjetas_van_en_dos_columnas…` pasó a `Los_renglones_van_en_su_grupo`;
  - nuevas: las fuentes de la portada solo en «Más», «Catálogo en línea» sin etiqueta, la etiqueta de «Mi plan» (prueba, Básico, Pro y vencido), ninguna en el onboarding, y los días de «Invita y gana» (15, 1 y 0) según `ReferralRewardDays`.
- `Merchants/SellerExperienceTests`: el vendedor adicional ve solo «Tu cuenta», con sus tres opciones en orden; la regex del formulario de «Cerrar sesión» pasó a `more-form`.
- `WithSettingsAsync` pasó de `SubscriptionPaymentTestBase` a `SaleFlowTestBase`, que es donde está `WithDbAsync`, para usarla también en `MoreTests`.
- `dotnet build` sin advertencias. `dotnet test`: 892 unitarias, 109 de la portada y 1242 de integración, todas pasan.

## Revisión con Playwright
El sitio corrió desde Bash con `Resend__ApiKey= Pey__ApiKey= Jobs__Enabled=false Registration__Mode=Open`. Se registró la dueña `mas1202@prueba.mx` y se confirmó con el correo de `App_Data/emails`. Después se le sembró con SQL una prueba de Pro, para ver la etiqueta. Por último se invitó al vendedor adicional `cajero1202@prueba.mx` con la liga real.
- **375 px, sin scroll**: «Invita y gana» se ve completa, 12 px encima de la barra inferior. **Al final**: queda 22 px debajo de «Tu cuenta» y 16 px encima de la barra, sin tapar renglones. Sin scroll horizontal; pestaña «Más» activa; el título usa Baloo 2 y los renglones Nunito Sans. Se comparó con el tablero «Propuesta 1»: mismos textos, íconos, colores, radios y tarjeta oscura. Diferencias: a 375 (el lienzo mide 390) algunos subtítulos ocupan dos renglones, y el fondo del portal es `--bs-tertiary-bg` en lugar de blanco.
- **768 y 1280 px** (sin barra inferior): la tarjeta flota a 16 px del borde. Sin scroll horizontal; «Más» activa en la barra superior.
- «Mi plan» muestra «Prueba Pro». Con `[data-pwa-install]` oculta, la última raya de «Tu cuenta» no queda colgando. El foco del teclado se ve: contorno de 3 px por dentro del renglón.
- **Inicio** solo pide Bungee + Atkinson Hyperlegible, y nunca Baloo 2 ni Nunito Sans (revisado en las peticiones de red).
- **Vendedor adicional** (375 px): solo «Tu cuenta» con sus tres opciones, sin «Invita y gana» ni ligas a pantallas del dueño. «Cerrar sesión» lo saca a la portada.
- Consola sin errores ni avisos. Recursos sin 404.
- Capturas: `.playwright-mcp/mas-375.png`, `mas-375-final.png` (al final, con la etiqueta), `mas-768.png`, `mas-1280.png` y `mas-375-vendedor.png`.

## Pendientes
- **Sin revisar en el navegador**:
  - las etiquetas de gracia y vencido (solo las cubren las pruebas de integración; vencido sí, gracia no);
  - «Instalar app» oculta en un navegador real que no puede instalar: Chromium la mostró, y el caso se simuló ocultando el `<li>`.
- Confirmar los textos de la etiqueta de «Mi plan» («Prueba Pro» y, en la gracia, el nombre del plan pagado).
- En la base de desarrollo quedaron la dueña `mas1202@prueba.mx` (con la prueba de Pro sembrada con SQL, sin cuenta bancaria) y su vendedor adicional `cajero1202@prueba.mx`.
