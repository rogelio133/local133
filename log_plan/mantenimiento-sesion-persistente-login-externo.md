# Mantenimiento: la sesión con Google no dura en la PWA de Android

**Estado:** ✅ hecho 2026-11-28 · [← Plan](../PLAN_DESARROLLO.md)

## Problema
En Android, con la PWA instalada, al entrar con Google la sesión no duraba ni un día: al volver a abrir la app pedía iniciar sesión otra vez.

## Causa
`ExternalLoginModel` entraba con `isPersistent: false`, en `ExternalLoginSignInAsync` (cuenta ya ligada) y en `SignInAsync` (alta nueva con el correo del proveedor). Así, la cookie `local133.auth` salía **sin `expires`**, como cookie de sesión. Los 14 días con `SlidingExpiration` de `IdentitySetup` solo valían dentro del ticket.

Chrome en Android descarta las cookies de sesión cuando se cierra la PWA desde recientes o cuando el sistema la saca de memoria, y eso pasa seguido. El login con contraseña no tenía el problema si se marcaba «Recordarme». Google y Facebook no tienen esa casilla, así que siempre entraban como «no recordar».

## Qué se hizo
- `ExternalLogin.cshtml.cs`: `isPersistent: true` en las dos llamadas. La cookie dura 14 días y se renueva con el uso.
- Contra: en un teléfono compartido la sesión ya no se cierra sola al cerrar el navegador. Para eso está «Cerrar sesión». Google sigue mostrando «Elige una cuenta» en cada login (`prompt=select_account`).
- Sin cambios en el login con contraseña: sigue dependiendo de «Recordarme».

## Pruebas
- `Identity/ExternalLoginTests` (integración, SQL Server):
  - `Alta_con_proveedor_deja_la_sesion_persistente`;
  - `Cuenta_ligada_entra_con_sesion_persistente`.
  - Las dos revisan que el `Set-Cookie` de `local133.auth` traiga `expires`. Se confirmó que **fallan** con `isPersistent: false` y pasan con el arreglo.
- `ExternalLoginTests` completo: 11/11.

## Revisión en navegador
No aplica Playwright: no cambian vistas, CSS ni JS. La revisión que importa es en un Android real con la PWA instalada (ver Pendientes).

## Pendientes
- Confirmar en un Android real que la sesión con Google sigue después de cerrar la PWA desde recientes y al día siguiente.
- Las llaves de Data Protection no se configuran en el código. En App Service con la pila integrada quedan en `/home` y sobreviven a los despliegues. Confirmar después del próximo despliegue que la sesión no se pierde. Si se pierde, guardarlas en la base o en Blob Storage (ver `azure.md`).
