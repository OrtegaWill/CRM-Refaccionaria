# Biblioteca `portal` (IT-616; SPEC-SYN-003 §6, §8.2, §8.3 y §11)

Pantallas de acceso del portal central como biblioteca (alias `@portal`). La monta la aplicación aparte `portal/`
(IT-635; proyecto `portal` de `angular.json`, ver `portal/LEEME.md`). No usa la sesión de la sucursal.

## Montaje (`portal/src/portal.config.ts`)

- Proveedores: `provideHttpClient(withInterceptors([interceptorDelPortal]))` y `provideRouter(rutasDelPortal)` (o
  `loadChildren`). **No** agregar `interceptorSesion` de la sucursal: `/api/v1/portal` empieza con su `urlApi`.
- `URL_DEL_PORTAL` (por omisión `/api/v1/portal`) y `RELOJ_DEL_PORTAL` se pueden sustituir.

## Rutas (`rutasDelPortal`, relativas a donde se monte)

| Ruta             | Pantalla                                                                | Nivel           |
| ---------------- | ----------------------------------------------------------------------- | --------------- |
| `entrar`         | Correo y contraseña                                                     | sin sesión      |
| `invitacion`     | Código, nombre y contraseña; muestra una vez secreto y enlace `otpauth` | sin sesión      |
| `segundo-factor` | Código de la aplicación o de recuperación                               | solo contraseña |
| `sesiones`       | Mis sesiones: ver y cerrar las otras                                    | completa        |
| `codigos`        | Códigos de recuperación nuevos, una vez                                 | completa        |

`guardiaDelPortal(nivel)`: con otro nivel redirige a la hermana que corresponde (con solo la contraseña nunca se ve una
pantalla de sesión completa).

## Contratos que usa (servidor `Core.Api/Portal/RutasDelPortal.cs`)

`POST /sesiones`, `POST /sesiones/segundo-factor` → `{ marca, venceEn }`; `DELETE /sesiones/actual`; `GET /yo/sesiones`
→ `{ elementos }`; `DELETE /yo/sesiones/{id}`; `POST /yo/codigos-recuperacion` → `{ codigos }`;
`POST /invitaciones/aceptar` → 201 `{ usuarioId, correo, secreto, enlace }`. Códigos de error en `portal.mensajes.ts`.

## Reglas y trampas

- La credencial de sesión es `HttpOnly` y la pone el servidor; el interceptor solo pide `withCredentials`.
- La marca (`X-Marca-Portal`) vive en memoria en `SesionDelPortal` (D1); cambia al entrar y al pasar el segundo factor.
  Solo va en escrituras a `/api/v1/portal`. Al recargar se entra de nuevo.
- Secreto, contraseña, códigos y marca nunca van al almacenamiento ni a la dirección (D3). El secreto y los códigos son
  estado de su pantalla y se olvidan al salir de ella.
- `portal.sesion.confirmar` no es sesión perdida: el marco abre la repetición del segundo factor (la pantalla queda
  inerte, Escape cancela) y la petición se reintenta una vez, solo si se confirmó. `requerida` o marca rechazada →
  `entrar` con aviso.
- 429: `Retry-After` se respeta en `PortalServicio` (entrar, segundo factor y aceptar no se envían antes) y el botón
  queda deshabilitado.
- La política de contraseña la valida el servidor (D4); las reglas `largo`, `comun` y `contiene-correo` se traducen sin
  copiar el mínimo. Sin código QR (D2). Sin WebAuthn, invitar, empresas ni sucursales (fuera de esta ficha).
- Pruebas: `ng test --no-watch --include "../../bibliotecas/portal/**/*.spec.ts"`.
