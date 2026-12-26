# Biblioteca `portal` (IT-616 e IT-644; SPEC-SYN-003 §6, §7.1, §8.2, §8.3 y §11)

Pantallas de acceso del portal central como biblioteca (alias `@portal`). La monta la aplicación aparte `portal/`
(IT-635; proyecto `portal` de `angular.json`, ver `portal/LEEME.md`). No usa la sesión de la sucursal.

## Montaje (`portal/src/portal.config.ts`)

- Proveedores: `provideHttpClient(withInterceptors([interceptorDelPortal]))` y `provideRouter(rutasDelPortal)` (o
  `loadChildren`). **No** agregar `interceptorSesion` de la sucursal: `/api/v1/portal` empieza con su `urlApi`.
- `URL_DEL_PORTAL` (por omisión `/api/v1/portal`) y `RELOJ_DEL_PORTAL` se pueden sustituir.

## Rutas (`rutasDelPortal`, relativas a donde se monte)

| Ruta             | Pantalla                                                                                                  | Nivel           |
| ---------------- | --------------------------------------------------------------------------------------------------------- | --------------- |
| `entrar`         | Correo y contraseña                                                                                       | sin sesión      |
| `invitacion`     | Código, nombre y contraseña; muestra una vez secreto y enlace `otpauth`                                   | sin sesión      |
| `segundo-factor` | Código de la aplicación o de recuperación                                                                 | solo contraseña |
| `sesiones`       | Mis sesiones: ver y cerrar las otras                                                                      | completa        |
| `codigos`        | Códigos de recuperación nuevos, una vez                                                                   | completa        |
| `empresas`       | Listar, crear y editar empresas (IT-644, carga diferida)                                                  | completa        |
| `sucursales`     | Filtrar por empresa, crear y editar; código, suspender y revocar enlace                                   | completa        |
| `invitar`        | Invitar administrador; el código se muestra una vez                                                       | completa        |
| `revisiones`     | Cola de revisión: filtrar, reintentar y descartar con nota (IT-665)                                       | completa        |
| `altas-urgentes` | Altas urgentes: lista, detalle, adoptar y unir (IT-689, IT-815)                                           | completa        |
| `auditoria`      | Bitácora paginada (50) con filtros de empresa, sucursal, rango, usuario, acción y entidad (IT-742)        | completa        |
| `existencias`    | Existencia en red por concepto y sucursal, solo lectura (IT-744)                                          | completa        |
| `pcs-y-ordenes`  | PCs de una sucursal (alta, otro código, suspender, revocar, renombrar, reactivar, asignar caja) y órdenes | completa        |
| `emergencia`     | Estado de emergencia por sucursal: abrir, pedir cierre, detalle y credenciales                            | completa        |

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
- Existencia en red (IT-744; `ExistenciasServicio`; contrato fijado en IT-741): `GET /portal/existencias?q&empresaId&sucursalId&pagina&tamano`,
  solo lectura, `q` de 2 caracteres o más (si no, no hay petición y el campo se marca). Columnas = sucursales que trae la
  respuesta; ausente = «Sin dato»; `disponible` nulo = «Hay» o «No hay» según `hayExistencia`; cada celda con su `actualizadoEn`.
  Errores por `codigo` del cuerpo (403, 404, 422 con campo `q`); red = aviso con «Reintentar». Una respuesta tardía de una
  búsqueda anterior no se aplica. Sin tiempo de entrega, costos ni apartado.
- Altas urgentes (IT-689; `AltasUrgentesServicio`, `Catalogo.Api/RutasDeAltasUrgentesDelPortal.cs`, solo lectura):
  `GET /cat/altas-urgentes?empresaId&sucursalId&motivo&pagina&tamano` → `{ datos, pagina, tamano, total }` y
  `GET /cat/altas-urgentes/{id}`. Filtro vacío no se envía; filtrar vuelve a la página 1. Paginación propia (el portal no
  importa `aplicacion/`). `costoReferencia` solo si viene: si falta, no se pinta nada. 403 = sin permiso, nunca lista
  vacía; 404 del detalle «Ya no existe…». Detalle en panel de la misma pantalla.
  IT-815 (`pantallas/resolver-alta-urgente.ts`): `POST /cat/altas-urgentes/{id}/adoptar` `{codigo?, nombre?, categoriaId?,
precio?{listaPrecioId?, importe}, nota?}` (solo lo que cambió) y `/unir` `{sustitutoId, nota, codigo?}`; 200 con el concepto,
  sin `Idempotency-Key`. Solo con `revisionEstado = por_revisar`. El sustituto sale solo de `chocaCon`; sin él, «Unir» queda
  desactivado con su motivo (DEC-265). Unir pide confirmación y nota. 200, 409 y 422 releen el detalle sin vaciarlo: el
  formulario conserva lo capturado (409 y 422 lo dejan abierto con el aviso). Precio con punto decimal. Esc cierra el
  formulario y devuelve el foco al botón; Esc en el panel, a «Ver detalle». Listas y categorías: `PoliticaDePreciosServicio`.
  La moneda no viene en el DTO: MXN por omisión.
- PCs y órdenes (IT-678; `PcsYOrdenesServicio`, rutas de `Sincronizacion.Api/RutasDePcsYOrdenesDelPortal.cs`):
  `GET /sucursales/{id}/pcs`; `POST /pcs/{id}/suspender|revocar` `{}` → 202 con la orden pendiente (`{ id, sucursalId, tipo,
estado, venceEn }`): se avisa «pendiente de que la sucursal se conecte»; `GET /ordenes?sucursalId&estado`;
  `DELETE /ordenes/{id}`. Revocar pide confirmación en pantalla y luego el interceptor repite el segundo factor; cancelado,
  «no se revocó». Suspender no pide nada. «Cancelar» siempre visible (D1, decide el servidor: 409
  `syn.orden.transicion_invalida`). 403 por sección (D2). El aviso de cada acción recibe el foco y se relee. Sin reenviar.
- Alta de PC, F2 (IT-697; `AltaDePcServicio`, `pantallas/dialogo-alta-pc.ts` y `dialogo-codigo-pc.ts`; contrato de la
  ficha, no hay JSON): `POST /sucursales/{id}/pcs` `{ nombre, tipo }` con `Idempotency-Key` (una por apertura del
  diálogo, la misma en cada reintento; el interceptor reenvía la misma petición tras el segundo factor) y
  `POST /pcs/{id}/codigo` `{}` → 202 `{ dispositivoId, codigo, venceEn, orden }`. Tipos fijos en `alta-de-pc.tipos.ts`,
  con sus mensajes (no en `portal.mensajes.ts`). Antes de generar se lee `GET /sucursales/estado`: «Sin conexión» o sin
  dato → aviso con la hora (ahora + 15 min, §6) y se permite (O5); «Generar código» espera esa lectura. El código vive
  **solo** en la señal privada de `DialogoCodigoPc` (que también hace «Generar otro código»): Esc o «Cerrar» lo borran,
  no hay forma de volver a verlo, nunca va a almacenamiento, dirección ni consola. Cuenta atrás contra `venceEn`. Al
  cerrar se avisa «queda por crear» (nunca «PC creada») y se relee. 409 `syn.pc.alta_repetida` → aviso sin código y
  «Generar otro código» con su `dispositivoId`. «Generar otro código» también en la PC pendiente y en la `altaPc`
  vencida (con `cuerpo.dispositivoId`). Tarjetas de totales por estado y fila «por crear» (`GET /ordenes?sucursalId&
estado=pendiente`, tipo `altaPc`, `cuerpo.nombre` y `cuerpo.tipo`). Los rechazos de la sucursal en `detalle` se
  traducen por código.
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
- Historial de accesos de PC (IT-698; `HistorialPcServicio`, `pantallas/historial-pc.ts`, `historial-pc.tipos.ts`; ruta del
  servidor de IT-695): `GET /pcs/{id}/historial?tamano=50[&antesDe=<siguiente>]` → `{ elementos, siguiente }`. Panel en la
  misma pantalla (botón «Historial» por fila de PCs y órdenes), sin ruta hija; lo más reciente arriba; «Cargar más»
  mientras `siguiente` no sea nulo. El cursor es opaco (se devuelve tal cual; la primera página no manda `antesDe`);
  `tamano` ≤ 200. Cambiar de PC descarta lo cargado y solo vale la última lectura. 403/404 se dicen, nunca lista vacía.
  Usuario como `usuarioId` corto (O4). Foco al panel al abrir y a la fila al cerrar.
- Auditoría (IT-742; `AuditoriaServicio`, `auditoria.tipos.ts`, `pantallas/auditoria.ts`; contrato de IT-740): `GET /auditoria?empresaId&desde&hasta&sucursalId&usuarioId&entidad&entidadId&accion&pagina&tamano` →
  `{ datos, pagina, tamano, total }`, solo lectura. La consulta se arma a mano con `encodeURIComponent` y un filtro vacío no se
  envía. Fechas `AAAA-MM-DD` del equipo: `desde` a las 00:00 y `hasta` a las 23:59:59.999; más de 31 días (inclusivos),
  `hasta` < `desde` o un usuario que no es GUID se marcan en el campo sin llamar al servidor. Con varias empresas no se
  consulta hasta elegir una (el servidor tomaría una sola, DEC-265). 403 y 404 se dicen en la sección; el 422 va a cada campo
  (`detalle[].campo`). `"[oculto]"` se pinta «Oculto (sin permiso)»; los valores se pintan como texto, sin `innerHTML`.
- Invitaciones y Mis factores (IT-915; `InvitacionesServicio`, `FactoresServicio`, `pantallas/invitaciones.ts`, `pantallas/mis-factores.ts`; contratos de IT-804 e IT-805, que deben estar en `main` antes de fusionar): rutas `invitaciones` y `factores` (carga diferida, sesión completa).
  `GET /invitaciones?estado&pagina&tamano` → `{ datos, pagina, tamano, total }`; `DELETE /invitaciones/{id}` (solo `pendiente`, tras confirmar en pantalla; 409 `portal.invitacion.usada`). `GET`/`POST /yo/factores`, `POST /yo/factores/{id}/confirmar`,
  `DELETE /yo/factores/{id}` (la lista es un arreglo plano). Trampas: el secreto y el enlace `otpauth://` viven solo en una señal de la pantalla (se borran al confirmar, descartar o salir; nunca en almacenamiento ni URL); «Quitar» no sale en el último
  confirmado; el 403 `portal.sesion.confirmar` lo resuelve el interceptor y, si se cancela, la pantalla dice que no se hizo el cambio. Un factor sin confirmar solo se puede quitar (el secreto no se recupera). Entradas de menú y enlace desde «Mis sesiones».
- Pruebas: `ng test --no-watch --include "../../bibliotecas/portal/**/*.spec.ts"`.

## Administración de PCs, F1 (IT-696)

`AdministracionDePcsServicio` (`administracion-de-pcs.servicio.ts`, tipos en `administracion-de-pcs.tipos.ts`):
`GET /sucursales/{id}/cajas` → `{ elementos: [{ id, clave, nombre, dispositivoId|null, activa, turnoAbierto }] }`;
`POST /pcs/{id}/renombrar` `{ nombre }`, `…/reactivar` `{}` (segundo factor por el interceptor) y `…/reasignar`
`{ cajaId|null }` → 202 `OrdenEmitida`. Sin `Idempotency-Key`. La pantalla `acciones-de-pc.ts` (`app-portal-acciones-de-pc`,
entradas `pc` y `cajas`, salida `hecho`) ofrece cada acción solo en su estado: renombrar (pendiente, activa, suspendida),
reactivar (suspendida) y asignar caja (activa). Trampas:

- `reasignar` manda siempre `cajaId` (`null` = sin caja); nunca se omite.
- Solo se ofrecen cajas activas, sin turno abierto y libres (o ya de esa PC). Con turno abierto en su caja actual, el botón
  queda `aria-disabled` y el motivo va en texto.
- Los errores se deciden por `codigo`, nunca por estado HTTP; `syn.datos_invalidos` y `syn.dispositivo.nombre_repetido`
  se quedan en el campo `nombre` del diálogo. Red o 5xx dicen «No se confirmó si se hizo». Cada 202 avisa pendiente y relee
  PCs, cajas y órdenes. Si no se repite el segundo factor al reactivar: «No se reactivó la PC…».
- El diálogo es en línea (`role="dialog"`/`alertdialog`, foco atrapado, Esc), no `@ui/superposicion`.
