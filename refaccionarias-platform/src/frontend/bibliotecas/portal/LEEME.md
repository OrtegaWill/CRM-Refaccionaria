# Biblioteca `portal` (IT-616 e IT-644; SPEC-SYN-003 §6, §7.1, §8.2, §8.3 y §11)

Pantallas de acceso del portal central como biblioteca (alias `@portal`). La monta la aplicación aparte `portal/`
(IT-635; proyecto `portal` de `angular.json`, ver `portal/LEEME.md`). No usa la sesión de la sucursal.

## Montaje (`portal/src/portal.config.ts`)

- Proveedores: `provideHttpClient(withInterceptors([interceptorDelPortal]))` y `provideRouter(rutasDelPortal)` (o
  `loadChildren`). **No** agregar `interceptorSesion` de la sucursal: `/api/v1/portal` empieza con su `urlApi`.
- `URL_DEL_PORTAL` (por omisión `/api/v1/portal`) y `RELOJ_DEL_PORTAL` se pueden sustituir.

## Rutas (`rutasDelPortal`, relativas a donde se monte)

| Ruta             | Pantalla                                                                       | Nivel           |
| ---------------- | ------------------------------------------------------------------------------ | --------------- |
| `entrar`         | Correo y contraseña                                                            | sin sesión      |
| `invitacion`     | Código, nombre y contraseña; muestra una vez secreto y enlace `otpauth`        | sin sesión      |
| `segundo-factor` | Código de la aplicación o de recuperación                                      | solo contraseña |
| `sesiones`       | Mis sesiones: ver y cerrar las otras                                           | completa        |
| `codigos`        | Códigos de recuperación nuevos, una vez                                        | completa        |
| `empresas`       | Listar, crear y editar empresas (IT-644, carga diferida)                       | completa        |
| `sucursales`     | Filtrar por empresa, crear y editar; código, suspender y revocar enlace        | completa        |
| `invitar`        | Invitar administrador; el código se muestra una vez                            | completa        |
| `revisiones`     | Cola de revisión: filtrar, reintentar y descartar con nota (IT-665)            | completa        |
| `altas-urgentes` | Altas urgentes: lista paginada y detalle, solo lectura (IT-689)                | completa        |
| `pcs-y-ordenes`  | PCs de una sucursal (suspender, revocar) y órdenes (filtrar, cancelar)         | completa        |
| `emergencia`     | Estado de emergencia por sucursal: abrir, pedir cierre, detalle y credenciales | completa        |

`guardiaDelPortal(nivel)`: con otro nivel redirige a la hermana que corresponde (con solo la contraseña nunca se ve una
pantalla de sesión completa).

## Contratos que usa (servidor `Core.Api/Portal/RutasDelPortal.cs`)

`POST /sesiones`, `POST /sesiones/segundo-factor` → `{ marca, venceEn }`; `GET /sesiones/actual` → `{ marca, nivel, venceEn }`
(IT-645, `PortalServicio.restaurar`); `DELETE /sesiones/actual`; `GET /yo/sesiones`
→ `{ elementos }`; `DELETE /yo/sesiones/{id}`; `POST /yo/codigos-recuperacion` → `{ codigos }`;
`POST /invitaciones/aceptar` → 201 `{ usuarioId, correo, secreto, enlace }`. Códigos de error en `portal.mensajes.ts`.

`OrganizacionServicio` (IT-644; `Core.Api/Portal/RutasDeEmpresasDelPortal.cs`, `Sincronizacion.Api/RutasDelPortalDeSincronizacion.cs`):
`GET/POST /empresas`, `PUT /empresas/{id}` (empresa completa + `version`); `GET /sucursales?empresaId=`, `POST /sucursales`
`{ empresaId, codigo, nombre, zonaHoraria }`, `PUT /sucursales/{id}` `{ nombre, zonaHoraria, version }` (zona nula: hereda);
`POST /sucursales/{id}/codigo-enlace` `{ modo: adoptar|nueva }` → `{ enlaceId, codigo, modo, venceEn }`;
`POST …/suspender-enlace` y `…/revocar-enlace` `{}` → `{ enlaceId, sucursalId, estado, version }`; `POST /invitaciones`
`{ correo }` → 201 `{ id, codigo, venceEn }`. Revocar e invitar piden sesión reciente (el interceptor repite el segundo
factor). Estas rutas no leen `Idempotency-Key`: no se manda.

## Reglas y trampas

- La credencial de sesión es `HttpOnly` y la pone el servidor; el interceptor solo pide `withCredentials`.
- La marca (`X-Marca-Portal`) vive en memoria en `SesionDelPortal` (D1); cambia al entrar y al pasar el segundo factor.
  Solo va en escrituras a `/api/v1/portal`. Al recargar, `restaurar()` la pide a `GET /sesiones/actual` (IT-645): no rota
  la sesión. Sin sesión queda «fuera» y sin motivo (la primera visita no muestra «tu sesión terminó»).
- Secreto, contraseña, códigos y marca nunca van al almacenamiento ni a la dirección (D3). El secreto y los códigos son
  estado de su pantalla y se olvidan al salir de ella.
- `portal.sesion.confirmar` no es sesión perdida: el marco abre la repetición del segundo factor (la pantalla queda
  inerte, Escape cancela) y la petición se reintenta una vez, solo si se confirmó. `requerida` o marca rechazada →
  `entrar` con aviso.
- 429: `Retry-After` se respeta en `PortalServicio` (entrar, segundo factor y aceptar no se envían antes) y el botón
  queda deshabilitado.
- La política de contraseña la valida el servidor (D4); las reglas `largo`, `comun` y `contiene-correo` se traducen sin
  copiar el mínimo. Sin código QR (D2). Sin WebAuthn.
- IT-644: un 403 de lista se muestra como falta de permiso, nunca como lista vacía (D1: sin ruta de permisos, las acciones
  se ofrecen y el servidor decide). Sin estado del enlace en `main` (D2): las tres acciones siempre, con el error del
  servidor. Un 409 relee la lista, conserva lo escrito y toma la versión nueva para el siguiente «Guardar». Revocar pide
  confirmación en pantalla; con el segundo factor cancelado no se reintenta ni se da por hecho. Los códigos de enlace e
  invitación son estado de su pantalla. Selectores nativos (`<select>` con `[selected]` por opción: `[value]` en el
  `select` llega antes que las opciones).
- Cola de revisión (IT-665; `RevisionesServicio`, rutas de `Sincronizacion.Api/RutasDeRevisionDelPortal.cs`):
  `GET /revisiones?sucursalId&motivo`, `POST /revisiones/{id}/reintentar` `{ nota }` y `…/resolver`
  `{ resolucion: 'descartar', nota }`. Un 200 de reintentar con la revisión aún abierta **no** es éxito. «Descartar» se
  ofrece siempre: decide el servidor. Los nombres salen de `GET /sucursales/estado`; sin permiso, el identificador.
  El servidor corta la lista en 500.
- Altas urgentes (IT-689; `AltasUrgentesServicio`, `Catalogo.Api/RutasDeAltasUrgentesDelPortal.cs`, solo lectura):
  `GET /cat/altas-urgentes?empresaId&sucursalId&motivo&pagina&tamano` → `{ datos, pagina, tamano, total }` y
  `GET /cat/altas-urgentes/{id}`. Filtro vacío no se envía; filtrar vuelve a la página 1. Paginación propia (el portal no
  importa `aplicacion/`). `costoReferencia` solo si viene: si falta, no se pinta nada. 403 = sin permiso, nunca lista
  vacía; 404 del detalle «Ya no existe…». Sin adoptar ni unir (no hay ruta). Detalle en panel de la misma pantalla.
  La moneda no viene en el DTO: MXN por omisión.
- PCs y órdenes (IT-678; `PcsYOrdenesServicio`, rutas de `Sincronizacion.Api/RutasDePcsYOrdenesDelPortal.cs`):
  `GET /sucursales/{id}/pcs`; `POST /pcs/{id}/suspender|revocar` `{}` → 202 con la orden pendiente (`{ id, sucursalId, tipo,
estado, venceEn }`): se avisa «pendiente de que la sucursal se conecte»; `GET /ordenes?sucursalId&estado`;
  `DELETE /ordenes/{id}`. Revocar pide confirmación en pantalla y luego el interceptor repite el segundo factor; cancelado,
  «no se revocó». Suspender no pide nada. «Cancelar» siempre visible (D1, decide el servidor: 409
  `syn.orden.transicion_invalida`). 403 por sección (D2). El aviso de cada acción recibe el foco y se relee. Sin reenviar.
- Emergencia (IT-679c; `EmergenciaServicio`, rutas de `Sincronizacion.Api/RutasDeEmergenciaDelPortal.cs` y
  `Core.Api/Emergencia/RutasDeCredencialDeEmergenciaDelPortal.cs`): `GET /emergencias`, `GET /emergencias/{id}`,
  `POST /sucursales/{id}/emergencia` `{ motivo }` → 201, `POST /emergencias/{id}/cerrar` `{ motivo? }` → 202,
  `GET /sucursales/{id}/credenciales-emergencia`, `PUT …/{usuarioId}` `{ contrasena }` y `DELETE …/{usuarioId}`. Abrir,
  pedir cierre y el alta repiten el segundo factor (el interceptor); cancelado, «No se abrió / no se pidió / no se guardó»,
  nunca el éxito. La baja no lo pide. Motivo obligatorio ≤ 500 al abrir, opcional al cerrar; se valida antes de enviar.
  Diálogos en línea (`role="dialog"`, foco atrapado, Esc y foco devuelto) porque el marco deja inerte el `main` al pedir
  el segundo factor. Pestañas propias, no `@ui/pesados` (la guarda del paquete inicial no lista el portal). La
  contraseña solo vive en el diálogo; el resumen nunca se pinta. Sin ruta de usuarios en el portal: el alta de otro
  usuario pide su identificador.
- Publicar y restaurar (IT-707; `PublicacionServicio`, rutas de `Sincronizacion.Api/RutasDeVersionesDelPortal.cs`):
  `POST /versiones?empresaId` `{ ambito, nota, huellaDelBorrador }` y `POST /versiones/{numero}/restaurar?empresaId&ambito`
  `{ nota }` → 201 (nueva) o 200 (ya estaba: nunca se anuncia como nueva). Sin `Idempotency-Key`. Componentes en
  `pantallas/publicar-version.ts`, montados en `versiones.ts` con la empresa, el ámbito, la huella, la base y los
  faltantes de la última carga de «qué cambia» (nunca valores por omisión). Publicar: deshabilitado sin huella o con
  faltantes, nota recortada de 1 a 500, confirmación con resumen y un solo envío; 409 `syn.version.borrador_cambio`
  avisa y relee, nunca reintenta; segundo factor cancelado no reintenta; sin respuesta, el envío queda congelado y solo
  se repite igual (el servidor responde 200 si ya quedó).
- Pruebas: `ng test --no-watch --include "../../bibliotecas/portal/**/*.spec.ts"`.
