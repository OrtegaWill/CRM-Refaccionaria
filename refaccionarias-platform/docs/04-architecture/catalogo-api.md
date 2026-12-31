# Catálogo de API

Fase 3 — 2026-11-29; puesto al día el 2026-12-02 (SC-015, SC-016, DEC-131 a DEC-133) y el 2026-12-04 (IT-188: rutas y códigos de error comparados con el código en `f8b90896`); el 2026-12-05, textos pendientes de IT-356, IT-357, IT-360, IT-362 y DEC-219 H-34 A (IT-374) — Estado: PROPUESTO. Los contratos detallados de cada operación se cierran en la especificación de su funcionalidad (`08-specifications`); aquí están las convenciones, los recursos y los contratos de las operaciones críticas.

**De dónde sale cada tabla de rutas.** Puesto al día contra el código el 2026-12-03 (`main` en `2d184c6`). Las rutas de CORE, SYN, TER, CAT, AUT, INV, COM, VEN, POS, FIN y REP **existen en el código**; su lista completa, con permiso e idempotencia, está en §10, y los códigos de error en §11. Las de FIS y las 13 de CRM (contrato SPEC-CRM-001) están en `main` y en §10, igual que `/ven/anticipos` y la exportación de reportes (revisado el 2026-12-04, IT-188). Las de TAL que no están en §10 (hasta IT-557) y el central son contrato **planeado**; `/core/avisos` existe desde IT-418. Si una ruta construida difiere de su contrato, manda el contrato y se reporta; este catálogo no lo corrige a favor del código sin aviso.

## 1. Convenciones

| Tema | Convención |
|---|---|
| Estilo | REST sobre HTTPS, JSON en UTF-8 |
| Ruta base | `/api/v1/{modulo}/{recurso}`; módulo en minúsculas: `core`, `syn`, `ter`, `cat`, `inv`, `com`, `ven`, `pos`, `fin`, `crm`, `rep`, `fis`, `aut`, `tal` |
| Versionamiento | Versión mayor en la ruta. Agregar campos opcionales no cambia la versión; quitar o cambiar significado sí |
| Nombres | Recursos en plural y en español; campos en `camelCase` |
| Identificadores | Identificador global (UUID) en `id`; el folio legible va en `folio` |
| Fechas | ISO 8601 con zona; las fija el servidor |
| Importes | Número decimal con dos decimales; moneda en campo aparte |
| Autenticación | Encabezado `Authorization: Bearer <token de usuario>` y encabezado `X-Dispositivo: <dispositivoId>` (identificador de la PC, no secreto). La PC demuestra su identidad con un desafío firmado al iniciar y al renovar la sesión (ADR-016). En Development y Pruebas se admite además el token de terminal de desarrollo |
| Contexto | Empresa y sucursal salen del token; no se aceptan en el cuerpo ni en la ruta |
| Idempotencia | Encabezado `Idempotency-Key` aceptado en las rutas que lo marcan (§10, columna Idem.); sin él la petición pasa. Misma clave y mismo cuerpo: misma respuesta. Misma clave y cuerpo distinto: 422 `core.idempotencia.cuerpo_distinto`. El identificador repetido de un documento: §5 |
| Concurrencia | Cada recurso modificable devuelve `version`; las modificaciones la envían. Versión vieja: 409 |
| Paginación | `?pagina=1&tamano=50` (máximo 200); respuesta con `datos`, `pagina`, `tamano`, `total` |
| Filtros y orden | Parámetros de consulta por campo (`?estado=abierta&desde=2026-12-01`); `?orden=-fecha` |
| Búsqueda | `?q=` sobre los campos de búsqueda del recurso |
| Acciones de negocio | Subrecurso con verbo en infinitivo y `POST`: `/ven/documentos/{id}/cancelar` |
| Correlación | Encabezado `X-Correlacion` de ida y vuelta |

### Códigos de respuesta

| Código | Uso |
|---|---|
| 200 | Consulta o acción correcta |
| 201 | Recurso creado; encabezado `Location` |
| 204 | Acción correcta sin contenido |
| 400 | Petición mal formada |
| 401 | Sin sesión válida |
| 403 | Terminal no autorizada, módulo deshabilitado o sin permiso |
| 404 | No existe en el contexto del usuario |
| 409 | Conflicto de versión o de estado (transición no permitida) |
| 422 | Regla de negocio incumplida o validación de datos |
| 429 | Demasiadas peticiones sin contestar desde el origen (solo `/syn/desafios`, DEC-212) |
| 428 | Se requiere autorización de excepción; el cuerpo trae la solicitud |
| 503 | Dependencia externa no disponible (solo en operaciones que la requieren en línea) |

### Formato de error

```json
{
  "tipo": "regla-negocio",
  "codigo": "BR-TAL-008",
  "mensaje": "La entrega supera la cantidad autorizada de la línea.",
  "detalle": [{ "campo": "cantidad", "mensaje": "Máximo permitido: 0" }],
  "correlacion": "c1f0…"
}
```

`codigo` es el identificador de la regla de negocio cuando aplica; así la respuesta es trazable a `reglas-negocio.md`.

Valores de `tipo` (SC-002; `autenticacion`, `acceso-denegado` y `peticion-mal-formada`, IT-005 y DEC-083; `no-encontrado`, `metodo-no-permitido` y `conflicto`, IT-011):

| `tipo` | Cuándo | `codigo` |
|---|---|---|
| `regla-negocio` | 422 por una regla incumplida | El de la regla (`BR-…`). En CORE (IT-011): `core.datos_invalidos`, `core.asignacion.repetida`, `core.asignacion.fuera_de_la_empresa`, `core.empresa.identificador_fiscal_repetido`, `core.empresa.ultimo_administrador`, `core.organizacion.nombre_repetido`, `core.rol.escalada_de_permisos`, `core.rol.nombre_repetido`, `core.rol.permiso_desconocido`, `core.sucursal.codigo_repetido`, `core.sucursal.es_la_de_la_sesion`, `core.sucursal.suspension_impedida`, `core.usuario.nombre_acceso_repetido`, `core.usuario.contrasena_actual_incorrecta`, `core.usuario.bloqueo_temporal`, `core.usuario.contrasena_no_cumple_politica` (IT-015), `core.asignacion.alcance_excede_el_propio` (IT-015), `syn.dispositivo.es_el_de_la_sesion`, `syn.dispositivo.nombre_repetido`, `syn.dispositivo.tipo_no_valido`, `syn.datos_invalidos`, `syn.activacion.no_valida` (IT-018) |
| `requiere-autorizacion` | 428 | Ver la sección siguiente |
| `error-interno` | 500: falla no controlada del servidor | `ERR-INTERNO` |
| `autenticacion` | 401: credenciales o acceso no válidos, o sesión no válida. Es la misma respuesta para un usuario inexistente, una contraseña mala, una cuenta bloqueada o sin asignación, para no revelar quién existe | `core.sesion.credenciales_o_acceso_no_validos`, `core.sesion.no_valida` |
| `acceso-denegado` | 403: terminal ausente, no reconocida o no activa; sin el permiso de la ruta (sin nombrarlo); contraseña pendiente de cambio; módulo deshabilitado | `core.sesion.dispositivo_no_autorizado` (con `motivo`), `core.permiso.denegado`, `core.sesion.debe_cambiar_contrasena`, `core.modulo.deshabilitado` |
| `peticion-mal-formada` | 400: cuerpo o parámetros ilegibles | `core.peticion_mal_formada`, `syn.peticion_mal_formada` (IT-018) |
| `limite-excedido` | 429: demasiadas peticiones desde el origen | `syn.desafio.demasiados_intentos` (DEC-212) |
| `no-encontrado` | 404: el recurso no existe o es de otra empresa u organización (misma respuesta, para no revelar existencia); ruta inexistente | `core.no_existe`, `core.ruta.no_existe` |
| `metodo-no-permitido` | 405: la ruta existe con otro método; lleva el encabezado `Allow` | `core.ruta.metodo_no_permitido` |
| `conflicto` | 409: versión obsoleta o transición de estado no válida | `core.version_obsoleta`, `syn.dato.lo_administra_el_central` (IT-511), `core.sucursal.transicion_invalida`, `core.usuario.transicion_invalida`, `core.rol.semilla_no_editable`, `syn.dispositivo.transicion_invalida` (IT-018); `core.operacion.reintentable` (la base estaba ocupada: ver abajo) |

**Bloqueo mutuo o espera agotada (IT-338).** Si MySQL revierte la transacción por un bloqueo mutuo (1213) o una espera agotada (1205) y ya no quedan reintentos del servidor, la respuesta es 409 `conflicto`, nunca 500, lleve o no la petición `Idempotency-Key`. La transacción revertida no confirma nada y la petición se puede volver a enviar (con clave, la misma). El código es `core.operacion.reintentable`; donde Inventarios o Compras son dueños de la transacción es `inv.operacion.reintentable` o `com.operacion.reintentable`.

Un `error-interno` lleva un mensaje genérico y la correlación; nunca trazas, consultas, cadenas de conexión ni versiones. El detalle queda en el registro técnico, localizable por la correlación.

### Respuesta que exige autorización (428)

```json
{
  "tipo": "requiere-autorizacion",
  "solicitudId": "0d9c…",
  "accion": "ven.descuento.autorizar",
  "motivoRequerido": true,
  "valorSolicitado": 10.0,
  "limiteUsuario": 5.0
}
```

La terminal presenta la solicitud; el autorizador la aprueba con `POST /core/autorizaciones/{solicitudId}/aprobar`; la operación original se reenvía con el campo `autorizacionId`.

### Escrituras cerradas en la sucursal enlazada (IT-511, IT-527)

Con un enlace vigente de la empresa de la sesión (`syn_enlace.vigente = 1`), estas 43 escrituras responden 409 `syn.dato.lo_administra_el_central` (`conflicto`) después de la sesión y del permiso, sin ejecutarse y sin guardarse bajo la clave de idempotencia (IT-527). Lo administra el central; las lecturas no cambian.

- CORE (20): `/core/parametros/{codigo}` PUT, solo con `nivel` `organizacion` o `empresa` (el de sucursal no se cierra); `/core/catalogos/{nombre}` POST y PUT `/{id}`; `/core/empresas` POST y PUT `/{id}`; `/core/sucursales` POST, PUT `/{id}`, POST `/{id}/suspender`, `/reactivar` y `/baja`; `/core/roles` POST, PUT `/{id}` y POST `/{id}/copiar`; `/core/usuarios` POST, PUT `/{id}`, POST `/{id}/bloquear`, `/desactivar`, `/reactivar` y `/{id}/asignaciones`, DELETE `/{id}/asignaciones/{asignacionId}`.
- CAT (22): `/cat/importaciones` POST; `/cat/categorias`, `/cat/marcas`, `/cat/unidades` y `/cat/impuestos` POST y PUT `/{id}`; `/cat/conceptos` POST, PUT `/{id}`, POST `/{id}/desactivar`, `/reactivar` y `/{id}/equivalencias`, PUT `/{id}/equivalencias/{equivalenciaId}`; PUT `/cat/margenes-minimos` y `/cat/politicas-precio-sucursal`; `/cat/listas-precio` POST y PUT `/{id}`; `/cat/precios` POST, `/cambio-masivo` y `/{id}/cancelar`.
- VEN (2): `/ven/reglas-descuento` POST y PUT `/{id}`.

Abierta a propósito (SPEC-CAT-003, DEC-140): `POST /cat/conceptos/alta-urgente`, que solo crea un producto «por revisar» con su precio. Pendientes: habilitar o deshabilitar módulos (SPEC-SYN-004) no aparece en §5.

## 2. Núcleo y dispositivos

| Recurso | Operaciones | Permiso |
|---|---|---|
| `/core/sesiones` | `POST` iniciar y `POST /renovar`, con cuerpo `dispositivo: { id, desafio, firma }` (prueba de posesión, SPEC-SYN-001 §5); `DELETE` cerrar; `POST /verificar`, `{ "contrasena" }`: 204, o 401 `core.sesion.credenciales_o_acceso_no_validos` con `intentosRestantes` (no abre sesión nueva; el inicio no trae `intentosRestantes`). Encabezados: `X-Dispositivo` = `dispositivoId` (identificador de la PC, no es secreto; el canal exige que sea la PC de la sesión y que esté activa) y `Authorization: Bearer` (token de acceso, en `DELETE`). Un 403 `core.sesion.dispositivo_no_autorizado` lleva `motivo` (`suspendida`, `revocada` o `no-reconocida`). El acceso dura 15 minutos y `renovacionVenceEn` marca el tope fijo de 10 horas. Con certificado de equipo reconocido (ADR-018, IT-843) no hacen falta `dispositivo` ni `X-Dispositivo`: la huella del certificado TLS identifica la PC, la prueba de posesión y el token no se miran, y el 403 `motivo` sale del estado de la PC. Las respuestas con tokens llevan `Cache-Control: no-store`. Los tokens son opacos y se guardan solo como resumen (IT-005). `GET /permisos`: permisos de la sesión, `{ "permisos": [ { "permiso", "limite" } ] }`. `POST /contrasena`: `{ "contrasenaActual", "contrasenaNueva" }`, responde 204 y cierra las demás sesiones. `POST /contrasena` responde 422 `core.usuario.contrasena_no_cumple_politica` con `detalle` si la nueva no cumple la política. `DELETE`, `GET /permisos`, `POST /contrasena` y `POST /verificar` exigen sesión y `X-Dispositivo`, y siguen disponibles con la contraseña pendiente (IT-011) | Iniciar y renovar, sin sesión; las demás, sesión |
| `/core/organizacion` | `GET` (sin edición) | `core.sucursal.administrar` |
| `/core/empresas` | `GET` (solo la de la sesión), `POST`; `GET`, `PUT /{id}`. Sin suspender ni dar de baja (DEC-075, DEC-099) | `core.sucursal.administrar` |
| `/core/sucursales` | `GET` (paginado), `POST`; `GET`, `PUT /{id}`; `POST /{id}/suspender`, `/reactivar`, `/baja` (definitiva, DEC-075). No se suspende ni se da de baja la de la sesión (DEC-091) | `core.sucursal.administrar` `POST` y `PUT /{id}` aceptan `zonaHoraria` opcional (IANA; en el `PUT`, ausente o `null` la quita y la sucursal hereda la de la empresa, IT-476); la respuesta trae `zonaHoraria` (la propia) y `zonaEfectiva`. 422 `core.sucursal.zona_con_operacion` si cambiaría la zona efectiva con operación fechada en la empresa; 422 `core.sucursal.zona_invalida` si no es IANA. |
| `/core/instalacion` | `GET` | Solo requiere sesión (sin permiso nuevo) | Responde `{ tipo: productiva\|demo, catalogos: no_solicitados\|cargados\|pendientes }`: la marca de la instalación (IT-489, DEC-257, DEC-258). Solo lectura, sin `Idempotency-Key`. La escribe el instalador con el comando `marca-instalacion` y `cargar-catalogos-fiscales`, no una ruta |
| `/core/licencia` | `GET` | `core.parametro.editar` | `{ estado: activa\|sin_licencia, numero, organizacion, derechos: [ { tipo, codigo, alcance: { nivel, id }, valor, usado, modalidad, desde, hasta, graciaDias, estado: por_iniciar\|vigente\|por_vencer\|en_gracia\|vencido } ], avisos: [ { codigo, mensaje } ], reloj: { lectura, fechaEfectiva, ultimaHoraConfiable, mayorHoraVista, diasOperados, dudoso }, contacto }` (SPEC-SYN-004 §8, IT-599). Lee el reloj y guarda el tiempo; los derechos salen del archivo firmado verificado otra vez (si no verifica, la anterior válida con aviso `licencia.no_verifica`). `usado`: `pcs` (SYN, `activa` y `pendiente`), `sucursales` (activas), `usuarios` (no desactivados con algún rol) |
| `/core/licencia` | `POST` | `core.modulo.habilitar` | Cuerpo: el archivo de licencia (texto) o formulario con `archivo`. Instala y responde 200 con lo de `GET`. 422 `core.licencia.no_valida` (firma, formato, cadena de llaves, otra organización, sin llaves raíz configuradas; motivo en `detalle`); 409 `core.licencia.numero_anterior` (número menor, o el mismo con otro contenido). El mismo archivo otra vez: 200 sin cambios. Sin `Idempotency-Key` ni cierre por el central |
| `/core/licencia/comprobar` | `POST` | `core.modulo.habilitar` | Mismo cuerpo y errores que instalar, sin escribir: `{ numero, organizacion, emitidaEn, derechos, contacto }` |
| `/core/sesiones/contexto` | `GET` | Solo requiere sesión (sin permiso nuevo); se permite con cambio de contraseña pendiente | Responde `{ empresa: { id, nombre }, sucursal: { id, codigo, nombre, zonaHoraria } }` de la empresa y la sucursal de la sesión (nunca de lo que envía el cliente; BR-CORE-001/002). `empresa.nombre` es la `razon_social` (DEC-258, IT-492). `sucursal.zonaHoraria` es la zona IANA efectiva: la de la sucursal o, si no tiene, la de su empresa (IT-562). Sin datos fiscales ni de otras empresas. Solo lectura, sin `Idempotency-Key`. Error: 404 `core.sesion.sin_contexto` |
| `/core/usuarios` | `GET ?estado&pagina&tamano`; `POST` alta con `{ nombreAcceso, nombre }`, que responde 201 con `contrasenaTemporal` y `venceEn` (si el cuerpo trae `contrasena`, 422); `GET`, `PUT /{id}`; `POST /{id}/bloquear`, `/desbloquear` (también libera el bloqueo por 3 bloqueos en un día), `/desactivar`, `/reactivar` (reinicia el contador de intentos); `POST /{id}/restablecer-contrasena`, que responde 200 `{ contrasenaTemporal, venceEn }`, se muestra una sola vez, cierra las sesiones del usuario, desbloquea la cuenta y levanta solo los bloqueos por intentos; `GET`, `POST /{id}/asignaciones`; `DELETE /{id}/asignaciones/{asignacionId}`. `GET /{id}/accesos?pagina&tamano`: historial de accesos `{ datos, pagina, tamano, total }`, solo los de sucursales de la empresa, `Cache-Control: no-store`; 400, 401, 403 y 404 `core.no_existe` (IT-357). Solo usuarios de la empresa de la sesión (DEC-091); un usuario sin asignaciones solo es visible para su `empresa_origen_id`; las asignaciones listadas se acotan a esa empresa. Los 422 de política (`core.usuario.contrasena_no_cumple_politica`, en alta, cambio y restablecimiento) llevan `detalle: [{ campo: "contrasenaNueva", mensaje }]`, con `mensaje` `largo`, `contiene-usuario`, `comun` o `repetida` | `core.usuario.administrar`, con alcance de toda la empresa (DEC-099) |
| `/core/roles` | `GET` (los de la empresa y los semilla), `POST`; `GET`, `PUT /{id}`; `POST /{id}/copiar`. El semilla no se edita; nadie concede lo que no tiene (DEC-091) | `core.rol.administrar` |
| `/core/permisos` | `GET` | `core.rol.administrar` |
| `/core/autorizaciones` | `GET` pendientes; `GET /{id}`; `POST /{id}/aprobar`, `/rechazar` | El de la acción |
| `/core/bitacora` | `GET` con filtros. Solo las sucursales donde se tiene `core.bitacora.consultar` y las entradas sin sucursal (DEC-220, IT-357; hoy ese permiso exige alcance de empresa, DEC-099). Sin `cat.costo.consultar`, los campos de costo declarados (hoy `costoReferencia`) se entregan como `"[oculto]"` (DEC-195, IT-158); el permiso se evalúa en la sucursal de cada registro y, en los registros sin sucursal, en la de la sesión | `core.bitacora.consultar` |
| `/core/parametros` | `GET`; `PUT /{codigo}` | `core.parametro.editar` |
| `/core/catalogos/{nombre}` | `GET`, `POST`; `PUT /{id}`. Los de `motivos` (con `tipo`) y `formas-pago` (con `tipo` y `requiereReferencia`, SC-015) | `core.parametro.editar` |
| `/core/series` | `GET`, `POST`; `PUT /{id}` | `core.folio.administrar` |
| `/core/modulos` | `GET`; `POST /{codigo}/habilitar`, `/deshabilitar` | `core.modulo.habilitar` |
| `/core/archivos` | `POST` (multiparte), `GET /{id}`, `GET ?entidad=&entidadId=` | El de la entidad |
| `/core/avisos` | `GET ?leido&severidad&pagina&tamano` (los propios y los de mis roles en mi sucursal, `creadoEn` descendente; elemento `{ id, tipo, titulo, mensaje, severidad, creadoEn, leido, enlace: { tipo, id } \| null }`); `GET /resumen` → `{ noLeidos, criticosNoLeidos }`; `POST /{id}/leer` (204, idempotente) y `POST /leer-todos` (204, no marca los `critica`). Aviso ajeno o inexistente: 404 `core.no_existe`. No hay ruta para publicar: solo los módulos, por `IAvisos` (IT-418, SPEC-CORE-003) | Sesión |
| `/core/salud` | `GET` | Sin sesión; sin datos de negocio. Responde 200 siempre que el servidor atiende, con `estado` (`ok` o `degradado`), `servidor` y `baseDatos` (`ok` o `no-disponible`). Con la base caída el código sigue siendo 200 y `estado` es `degradado`: quien consulta debe leer el cuerpo (SC-002) |
| `/core/respaldos/estado` | `GET` → `{ ultimoRespaldoEn, resultado, semaforo, discoUsoPorcentaje, tareasFallidas: [ { tarea, falloEn, detalle } ], certificado }`. `certificado` (DEC-214) es nulo sin certificado propio; si no, `{ venceEn, diasRestantes, semaforo: verde|amarillo|rojo }` (amarillo con 30 días o menos, rojo vencido). `tareasFallidas` (IT-147): tareas programadas, sin contar el respaldo, cuya última ejecución falló, en orden de nombre; `detalle` puede ser nulo; vacía si ninguna | `core.respaldo.consultar`. Estado del respaldo (IT-021) |
| `/syn/dispositivos` | `GET ?pagina&tamano&estado&tipo` (paginado); `POST` `{ nombre, tipo }` → 201 en estado `pendiente`; `GET /{id}`; `PATCH /{id}` `{ nombre?, tipo?, version? }` → 200 con la PC (IT-845; una revocada no se edita: 409 `syn.dispositivo.transicion_invalida`); `POST /{id}/codigo` → 201 `{ codigo, venceEn }`, válido sobre `pendiente`, `activa` y `revocada` (una revocada vuelve a activarse con ese código; en `revocada` se revisan el nombre y la licencia; sobre `suspendida`, 409 `syn.dispositivo.transicion_invalida`); `DELETE /{id}/codigo` → 204 (anula el código vigente; sin código vigente responde igual); `POST /{id}/suspender`, `/reactivar`, `/revocar` → 200, con cuerpo opcional `{ version }`. `/revocar` cierra en la misma transacción las sesiones de la PC (IT-846; si el cierre falla, no revoca) y una PC revocada no se revoca otra vez (409). Una PC: `{ id, nombre, tipo, estado, sucursalId, descripcion: { navegador, sistema }, activadaEn, ultimaActividadEn, version, proteccion, metodo, codigoVenceEn }`; `estado` vale `pendiente`, `activa`, `suspendida` o `revocada`; `proteccion` vale `tpm`, `software` o nulo; `metodo` vale `equipo` si la PC tiene huella y `navegador` si no; `codigoVenceEn` es el del código vigente o nulo. Nunca viajan la huella, el código ni su resumen. No se suspende ni se revoca la PC de la sesión (422 `syn.dispositivo.es_el_de_la_sesion`) | `syn.dispositivo.administrar`, con alcance de toda la empresa (DEC-099) |
| `/syn/activacion` | `POST` `{ codigo, clavePublica (JWK EC P-256: kty, crv, x, y), descripcion: { nombre?, navegador, sistema } }` → 201 `{ dispositivoId, sucursal: { id, codigo, nombre }, tipo }`. Código inválido, vencido, usado o con demasiados intentos: el mismo 422 `syn.activacion.no_valida`. Sustituye a `/syn/enrolamiento` | Sin sesión |
| `/syn/activacion/equipo` | `POST` `{ codigo, descripcion: { nombre?, sistema? }, proteccion: "tpm" \| "software" }` → 201 `{ dispositivoId, sucursal: { id, codigo, nombre }, tipo }` (IT-844). La PC se identifica por la huella SHA-256 del certificado de cliente de la conexión TLS (ADR-018): no hay clave pública ni campo de huella en el cuerpo, y si llega uno se ignora. Sin certificado, código inválido, vencido o usado, o `proteccion` fuera de la lista: el mismo 422 `syn.activacion.no_valida`. Usa el mismo control de intentos por código que `/syn/activacion`. `Cache-Control: no-store` | Sin sesión |
| `/syn/activacion/movil` | `POST` `{ codigo (8 dígitos), plataforma: "ios" \| "android" }` → 201 `{ dispositivoId, contrasena, descarga }` (IT-854, fase 2; SPEC-SYN-001 §5). El servidor crea la llave RSA 2048 y su certificado; guarda solo la huella y deja el archivo en la memoria del proceso, sin disco ni base. `contrasena` (16 caracteres) solo viaja en esta respuesta; `descarga` apunta a `GET /syn/activacion/movil/{ficha}`. Código inválido, vencido o usado, `plataforma` distinta de `ios` o `android`, o demasiados intentos: el mismo 422 `syn.activacion.no_valida` (un `plataforma` inválido cuenta como intento fallido). Cuerpo que no es JSON: 400 `syn.peticion_mal_formada`. Mismo control de intentos que `/syn/activacion`. `Cache-Control: no-store` | Sin sesión |
| `/syn/activacion/movil/{ficha}` | `GET` → 200 el archivo, una sola vez y dentro de 5 minutos: `equipo.mobileconfig` (`application/x-apple-aspen-config`) para `ios`, o `equipo.p12` (`application/x-pkcs12`) para `android`. Ficha desconocida, ya usada o vencida: 404 `core.no_existe`, el mismo para los tres casos. `Cache-Control: no-store` | Sin sesión |
| `/syn/equipo` | `GET` → 200 `{ autorizado: true, dispositivoId, nombre, tipo, sucursal }`, o `{ autorizado: false, motivo }` con `sin-certificado` o el motivo de la PC (`no-reconocida`, `suspendida`, `revocada`). Identifica la PC por la huella del certificado de la conexión; sin sesión ni desafío. `Cache-Control: no-store` (IT-844) | Sin sesión |
| `/syn/desafios` | `POST` `{ dispositivoId }` → 200 `{ desafio, venceEn }`. El desafío son 32 bytes aleatorios en base64url, de un solo uso, con vida de 60 segundos. PC desconocida, suspendida o revocada: 403 `core.sesion.dispositivo_no_autorizado`. Origen con 5 desafíos sin contestar con firma válida en 15 minutos: 429 `syn.desafio.demasiados_intentos`, `tipo` `limite-excedido`, durante 15 minutos (DEC-212) | Sin sesión |
| `/syn/estado` | `GET` → `{ internet, central }`. `internet` llega como cadena (la ficha de IT-018 reporta `desconocido`); `central` vale `no-configurado`, `enlazado`, `sin-conexion`, `suspendido` o `revocado` (SC-034; IT-411: `no-configurado` sin enlace, `sin-conexion` si la última llamada al central falló, `revocado` si el último enlace se revocó) | Sesión |
| `/syn/versiones` (sucursal) | IT-704 (política de precios E7; SPEC-SYN-002 §8.5 «Aplicar o diferir»; DEC-284 N3, DEC-286). `GET /versiones/en-espera` → 200 `{ umbralPct\|null, elementos: [ { ambito, numero, proporcionPct, preciosQueCambian, preciosComparados, enEsperaDesde } ] }` (`umbralPct` es el parámetro de sucursal `syn.version.confirmar_si_cambian_pct`; nulo = sin capturar y nada espera). `POST /versiones/{ambito}/{numero}/confirmar` `{}` → 200 `{ ambito, numero, estado: "activa" }`: activa la versión en una transacción (todas las secciones, estado y bitácora `version_confirmada` con el usuario); si una sección falla, 422 `syn.version.activacion_fallida` y sigue en espera. `POST /versiones/{ambito}/{numero}/rechazar` `{ motivo }` (1 a 500; si no, 422 `syn.datos_invalidos`) → 200 `{ ambito, numero, estado: "rechazada", motivo }` (bitácora `version_rechazada_en_sucursal`). Ya no en espera: 409 `syn.version.transicion_invalida` (código nuevo de IT-704, constante en `VersionesEnLaSucursal.cs` hasta que se libere `ErroresSincronizacion.cs`); no existe en la sucursal: 404 `core.no_existe`. Escrituras con `Idempotency-Key` | `syn.version.confirmar` (local, sin alcance de empresa; Administrador de empresa y Gerente de sucursal) |
| `/syn/saltos-de-folios` (sucursal) | IT-1324 (DEC-346 y DEC-348; SPEC-SYN-002 §8.9). `GET /saltos-de-folios` → 200 `{ elementos: [ { id, estado: "pendiente"\|"firmado"\|"usado"\|"sustituido", creadoEn, totalFolios, series: [ { tipoDocumento, desde, hasta } ], solicitadoPor\|null, firmadoPor\|null, firmadoEn\|null, usadoEn\|null, operador\|null } ] }`. `POST /saltos-de-folios/{id}/firma` con `{ motivo, autorizacionId? }` (idempotente; motivo de 1 a 300) → 200 con el elemento; 428 `requiere-autorizacion` (la da otra persona con `syn.salto_folios.firmar`); 404 `core.no_existe`; 409 `syn.salto_folios.transicion_invalida` si no está `pendiente`; 422 `core.datos_invalidos` o `core.autorizacion.no_valida`. Sin ruta en el portal. Firmar no mueve la serie: la salta el comando `aplicar-recuperacion`. |
| `/syn/enlace/alta` | Lo sirve el central (IT-406). `POST { codigo, clavePublica: { kty, crv, x, y } (JWK P-256), version, identidad: { organizacionId, empresaId, sucursalId } \| null }` → 201 `{ enlaceId, organizacionId, empresaId, sucursalId, modo: "adoptar"\|"nueva", epoca }`. Código usado, vencido, inexistente o mal formado, clave que no es P-256, enlace suspendido o revocado, o 5 fallos en 15 min por origen o por código: 422 `syn.enlace.alta_no_valida`, siempre el mismo cuerpo. `identidad` es la de la base local (nula si no tiene organización; ausente = nula): con código `adoptar` debe ser igual a la del enlace; con `nueva`, nula, igual, o parcial (`organizacionId` y `empresaId` nulos, solo `sucursalId`: la fila de su sucursal aún no llegó) con la misma sucursal del enlace. Si no, 422 `syn.enlace.identidad_no_coincide` (solo con el código ya validado: no consume el código, cuenta el intento y queda en bitácora; DEC-293, IT-727a) | Código de enlace |
| `/syn/enlace/desafios` | Central. `POST { enlaceId }` → 200 `{ desafio, venceEn }` (32 bytes base64url, 60 s, un solo uso). 403 `syn.enlace.no_valido` (desconocido o sin alta), `syn.enlace.suspendido`, `syn.enlace.revocado`; 429 `syn.enlace.demasiados_desafios` (5 sin contestar en 15 min por origen) | Ninguna |
| `/syn/enlace/accesos` | Central. `POST { enlaceId, desafio, firma }` (ECDSA P-256, SHA-256, P1363, base64url) → 200 `{ token, venceEn, enlaceId, organizacionId, empresaId, sucursalId, epoca }` (token opaco, 1 h; la identidad sale del enlace, nunca del cuerpo). 403 `syn.enlace.no_valido`, `.suspendido`, `.revocado` | Desafío firmado |
| `/syn/enlace/eventos` | Central (IT-411). Cabecera `Authorization: Bearer <token>`; cuerpo JSON (gzip admitido) `{ epoca, desde, eventos: [ sobre ] }` → 200 `{ recibidoHasta, aplicadoHasta, purgableHasta }` (un lote repetido se confirma sin cambios). 401 token vencido o desconocido; 403 `syn.enlace.suspendido`, `.revocado`, `syn.enlace.identidad_distinta` (un evento de otra organización, empresa o sucursal: no se guarda ninguno); 409 `syn.lote.hueco` con `recibidoHasta`, `syn.lote.epoca` con `epocaVigente` (época menor o salto de dos o más; la vigente más uno se adopta: se cierra la anterior y lo recibido vuelve a 0, IT-618, §8.9), `syn.lote.secuencia_usada` (un evento con el mismo `id` y contenido ya recibido en otra época o secuencia se confirma sin guardarlo otra vez, IT-618); 400 `syn.peticion_mal_formada` (JSON mal formado o gzip dañado, IT-1251); 413 `syn.peticion_mal_formada` con motivo `lote_excede_el_tope`: cuerpo descomprimido mayor que `BytesPorLote` (1 MB por omisión, que es también el tope fijo de la ruta: con un valor mayor no arrancan ni el central ni la sucursal, IT-1251); 422 `syn.lote.no_valido` (vacío o secuencias no consecutivas). 422 `syn.version.no_soportada` con `versionMinima` si se configuró una versión mínima y la del último latido es menor (D-411-2; vacía por omisión); 429 `syn.enlace.demasiadas_llamadas` con `Retry-After` por encima de `LlamadasPorMinutoPorEnlace` (D-411-3). El central aplica después lo recibido: los `inv.*` (IT-507, IT-522) y `ven.documento.confirmado`, `.saldo_actualizado`, `.pagado` y `.cancelado` (IT-541): copia sin recalcular, la versión solo avanza y espera la referencia que aún no llega; `ven.devolucion.*`, `ven.cotizacion.*` y `ven.anticipo.*` todavía no se aplican | Token del enlace |
| `/syn/enlace/latido` | Central (IT-411). `Bearer`; `{ epoca, version, secuenciaActual, pendientes, versiones, rechazadas?, enEspera?, reloj, disco, respaldo }` (`enEspera: [ { ambito, numero } ]`, IT-705: opcional, sin subir la versión del contrato; la sucursal lo repite en cada latido mientras la versión espere confirmación, 20 como máximo; el central lo guarda como `en_espera` en `syn_version_sucursal` solo si es de la empresa del enlace, está publicada y la fila no existe o ya espera: nunca pisa `activa` ni `rechazada`; lo demás se ignora) → 200 `{ horaCentral, recibidoHasta, aplicadoHasta, purgableHasta, versionesDisponibles: [ { ambito, numero } ], hayCambios, ordenes: [ { id, tipo, cuerpo, solicitadaPor, venceEn, emitidaEn } ], licencia: null }`. `emitidaEn` (IT-691) es la hora de emisión de la orden: la sucursal ejecuta por `COALESCE(emitida_en, recibida_en), id`. `hayCambios`: hay cambios de la sucursal con cursor mayor que el último `desde` que pidió (IT-584); `ordenes`: las pendientes y vigentes de la sucursal y la empresa del token (a lo más `OrdenesPorLatido`, 20); las vencidas pasan a `vencida` y no viajan; las que viajan quedan con `entregada_en` en la misma transacción (aunque la respuesta se pierda) y desde entonces el portal ya no las cancela; una `cancelada` no viaja (IT-656). `purgableHasta` vale 0 hasta que el central declare respaldo verificado (SC-034 T-c). `epoca` igual a la vigente más uno la adopta (IT-618, §8.9); menor o con salto: 409 `syn.lote.epoca` con `epocaVigente`, sin guardar nada ni entregar órdenes ni cambios. 422 `syn.version.no_soportada` con `versionMinima` si se configuró una versión mínima y la del latido es menor (D-411-2); 429 `syn.enlace.demasiadas_llamadas` con `Retry-After` por encima de `LlamadasPorMinutoPorEnlace` (D-411-3) | Token del enlace |
| `/syn/enlace/linea-base` | Central (IT-430). `Bearer`; `POST { id, epoca, corte, partes, totales: [ { modulo, totales } ] }` → 200 `{ id, recibidas: [ n ] }` (idempotente por `id`: devuelve las partes ya guardadas; abrir otra abandona la abierta). 409 `syn.lote.epoca`, `syn.linea_base.ya_hay_envio` (el central ya recibió eventos de la sucursal; para la sucursal es un fin: abandona la línea base local y el envío sigue), `syn.linea_base.cerrada` (la línea base de ese `id` ya está aceptada, rechazada o abandonada). 400 `syn.peticion_mal_formada` (JSON mal formado o gzip dañado); 413 con el mismo código y motivo `lote_excede_el_tope` si el cuerpo descomprimido pasa de 1 MiB (IT-1251) | Token del enlace |
| `/syn/enlace/linea-base/{id}/partes/{n}` | Central (IT-430). `PUT { modulo, numero, resumen (SHA-256 hex del contenido UTF-8), contenido }` → 200. 422 `syn.linea_base.resumen_distinto` (no se guarda); 409 `syn.linea_base.parte_distinta` (ya había otra con otro resumen; la igual se confirma), `syn.linea_base.cerrada`; 404 `syn.linea_base.no_existe`. 400 y 413 como en `/syn/enlace/linea-base`, con tope de 64 MiB descomprimido (IT-1251) | Token del enlace |
| `/syn/enlace/linea-base/{id}/cerrar` | Central (IT-430). `POST {}` → 200 `{ aceptada: true, corte }`: carga las partes con `CargarAsync` y compara `TotalesAsync` por módulo en una transacción; deja `recibido_hasta = aplicado_hasta = corte`. 422 `syn.linea_base.no_cuadra` con `diferencias: [ { modulo, total, sucursal, central } ]` (no queda nada cargado; la línea base queda `rechazada` y se repite con otra); 409 `syn.linea_base.incompleta`, `.cerrada`, `.ocupada` | Token del enlace |
| `/syn/enlace/conciliaciones` | Central (IT-430). `POST { dia: "yyyy-MM-dd", modulos: [ { modulo, totales } ] }` → 200 `{ dia, diferencias: [ { modulo, total, sucursal, central } ], estado: "cuadra"\|"alerta"\|"repetir", repetir }`. Diferencia con eventos pendientes de aplicar: `repetir`, sin alerta; sin pendientes: `alerta` (bitácora `alerta_conciliacion` y marca en el estado de la sucursal). 400 y 413 como en `/syn/enlace/linea-base`, con tope de 1 MiB (IT-1251) | Token del enlace |
| `/syn/enlace/versiones/{ambito}/{numero}` | Central (IT-503, SPEC-SYN-002 §8.5). `GET`; `Bearer`. `ambito` es `empresa` o `automotriz`. → 200 `{ ambito, numero, indice, firma }`: `indice` es el texto exacto que se firmó (ECDSA P-256) y la sucursal verifica la firma sobre esos bytes. Solo sirve versiones de la empresa del enlace; otra empresa o inexistente: 404 `syn.version.no_existe` | Token del enlace |
| `/syn/enlace/recuperacion` | Central (IT-643, SPEC-SYN-002 §8.9). `GET ?epoca&secuencia&limite`; `Bearer`. → 200 `{ eventos: [ sobre ], siguiente: { epoca, secuencia } \| null }`: lo de la sucursal del token posterior a esa posición y de épocas menores que la vigente, en orden (época, secuencia) y con cualquier estado; solo lee. 422 si la consulta no es válida (`epoca` ≥ 1 y menor que la vigente, `secuencia` ≥ 0, `limite` dentro del tope de eventos por lote) | Token del enlace |
| `/syn/enlace/versiones/{ambito}/{numero}/partes/{n}` | Central (IT-503). `GET`; `Bearer`. → 200 `{ numero, contenido }`. Parte inexistente o de otra empresa: 404 `syn.version.no_existe`. La sucursal reanuda la descarga por parte | Token del enlace |
| `/syn/enlace/cambios` | Central (IT-584, SPEC-SYN-002 §8.8). `GET ?desde&limite`; `Bearer`. `desde` (obligatorio, ≥ 0) es el último cursor que la sucursal aplicó; `limite` de 1 a `CambiosPorPaginaMaximo` (1000; por omisión 200) → 200 `{ cambios: [ { id, tipo, version, organizacionId, empresaId, sucursalId, cursor, ocurrio, datos } ], siguiente }` (`siguiente`: el `desde` de la página que sigue, o `null`). Solo los cambios de la sucursal y la empresa del token, en orden de cursor. 422 `syn.cambios.consulta_no_valida`; 429 como en `/eventos` | Token del enlace |
| `/syn/enlace/ordenes/{id}/resultado` | Central (IT-584, SPEC-SYN-002 §7.1, §10). `POST { estado: "ejecutada"\|"rechazada"\|"vencida", detalle }` (`cancelada` no es un resultado de la sucursal: 422, IT-656); `Bearer` → 200 `{ id, estado }` (el mismo resultado repetido se confirma sin cambios). 404 `syn.orden.no_existe` (inexistente o de otra sucursal); 409 `syn.orden.ya_resuelta` (ya tiene otro resultado); 422 `syn.orden.resultado_no_valido`. Bitácora del central `orden`/`resultado` | Token del enlace |
| `/syn/emergencia` (sin ruta aún) | Central (IT-597, SPEC-SYN-005 §5; la ruta del portal, su permiso `syn.emergencia.activar` y el segundo factor llegan con la ficha del portal, D5). Caso de uso `AbrirEmergencia(sesionDelPortal, sucursalId, motivo)`: 422 `syn.datos_invalidos` (motivo obligatorio, ≤ 500); 404 `core.no_existe` (sucursal sin enlace con la empresa de la sesión); **422 `syn.emergencia.no_configurada`** (sin valor de `syn.emergencia.minutos_sin_latido`, DV2-04; código nuevo de IT-597 D4); 409 `syn.emergencia.activa` (ya hay una abierta); 409 `syn.emergencia.sucursal_en_linea` (latido más reciente que el plazo). Crea `syn_emergencia`, la orden `suspenderVenta` y la bitácora `emergencia`/`abrir` en una transacción. Consultas `ConsultarEmergencias.PorSucursalAsync` y `UnaAsync` (ajena: 404); en el portal, `GET /api/v1/portal/emergencias` y `/emergencias/{id}` (IT-679a, sección del portal). Abrir desde el portal: `POST /api/v1/portal/sucursales/{id}/emergencia` (IT-679b). `PedirCierreDeEmergencia(sesionDelPortal, sucursalId, emergenciaId, motivo?)` (IT-679b): `syn_emergencia` `FOR UPDATE`; `emergencia` → `conciliando` con `cerrada_por` = el usuario del portal (firma después la `reanudarVenta`) y bitácora `emergencia`/`pedirCierre` `{ estadoAnterior, motivo }` en una transacción; ya `conciliando`, el mismo resultado sin otra transición ni bitácora; desde otro estado, **409 `syn.emergencia.transicion_invalida`** (código nuevo de IT-679b, constante en `EmergenciaEnElCentral.cs` hasta que IT-684 libere `ErroresSincronizacion.cs`); no escribe `cerrada_en` ni `resultado_verificacion` (paso 5 de la conciliación) | Portal (consultas, IT-679a; abrir y cerrar, IT-679b) |
| `/syn/emergencia/sesion/desafio`, `/syn/emergencia/sesion` | Central (IT-609, SPEC-SYN-005 §5, §7 y §9; rutas de IT-650, solo en el central; CORS pendiente). **Rutas (IT-650):** `POST /sesion/desafio` `{ dispositivoId }` → 200 `{ desafio, venceEn }`; PC desconocida, no activa, con orden de PC pendiente o sin emergencia abierta: el mismo 403 `core.sesion.dispositivo_no_autorizado` con `motivo` `no-reconocida`; 429 `syn.desafio.demasiados_intentos`. `POST /sesion` `{ dispositivo: { id, desafio, firma }, usuario, credencial }` → 200 `{ token, venceEn }`; todo rechazo, 401 `syn.emergencia.acceso_no_valido` (`autenticacion`, el mismo cuerpo); en espera, 429 `portal.acceso.espera` (`limite-excedido`) con `Retry-After`; cuerpo ilegible, 400 `peticion-mal-formada` sin contar intento. Ambas: `Cache-Control: no-store`, cuerpo de 4 KB como máximo, origen de los límites = la conexión o el proxy de confianza (nunca el cuerpo). La firma se pide al abrir; cada uso del token lo revisa `LeerSesionDeEmergencia` (D1). `EmitirDesafioDeEmergencia(dispositivoId, origen)`: solo si la PC está activa en el central y su sucursal tiene la emergencia en `emergencia`; si no, la respuesta de PC no reconocida; lo demás es el desafío de SYN-001 (60 s, un uso, límite por origen) sobre `syn_desafio` del central. `AbrirSesionDeEmergencia({ dispositivo: { id, desafio, firma }, usuario, credencial })`: exige emergencia abierta, PC activa de esa sucursal, firma válida (el desafío se consume aunque falle), usuario activo de la organización, credencial de emergencia activa y correcta y `syn.emergencia.operar` en esa sucursal; un solo rechazo para todo (sin revertir intento ni bitácora `core_sesion_emergencia`/`rechazar` con motivo interno); en espera por los límites del portal con cuenta propia. Aceptada: token opaco de 32 bytes, 10 h, atado a la PC; bitácora `abrir`. `LeerSesionDeEmergencia(token, dispositivoId)`: en cada uso comprueba vigencia, PC, emergencia abierta, usuario, credencial y permiso (D6). Credencial (rutas del portal en IT-679a, `/api/v1/portal/sucursales/{id}/credenciales-emergencia`): `AdministrarCredencialDeEmergencia.DarDeAltaAsync(sesionDePortal, sucursalId, usuarioId, contrasena)` y `DarDeBajaAsync` (403 `core.permiso.denegado` sin `syn.emergencia.activar` en la sucursal, D4; 404 `core.no_existe`; 422 `core.datos_invalidos` con la regla del portal, D5; la baja cierra las sesiones) | Prueba de posesión y credencial; portal para la credencial |
| `POST /pos/ventas`, `POST /ven/documentos` (guardia) | Sucursal (IT-597, ADR-015 punto 1; AC-V2-35). Con la venta suspendida por `suspenderVenta` (`syn_emergencia_local` activa de la sucursal de la sesión) responden 409 `syn.emergencia.activa` sin ejecutar nada; corre después del permiso (403 primero). El 409 no se guarda bajo la clave de idempotencia | Las de cada ruta |

Notas de IT-011: las listas responden `{ datos, pagina, tamano, total }` con tamaño máximo 200; `PUT` exige `version`; los valores enumerados viajan como texto en camelCase (por ejemplo, `tipoAlcance: "sucursal"`); la idempotencia (`Idempotency-Key`) llega con SPEC-CORE-002.

Notas de IT-021: el 428 lleva el campo `unidad` (`porcentaje`, `importe` o `cantidad`, según `UnidadDeValor`), junto a `valorSolicitado` y `limiteUsuario`. Un 428 no se guarda bajo la clave de idempotencia: el reenvío con `autorizacionId` es una petición nueva. Una respuesta repetida con la misma clave lleva el encabezado `Idempotency-Replayed: true`. `GET /core/archivos?entidad=&entidadId=` lista los archivos de la entidad, filtrados por empresa y, si la entidad es de sucursal, también por sucursal; los de una entidad de empresa (`cat_concepto`, `ter_tercero`) se ven y se descargan desde cualquier sucursal de la empresa (DEC-212, N-11, IT-287). `/core/bitacora` solo tiene lectura: cualquier otro método responde 405, con el encabezado `Allow`. Sin `cat.costo.consultar`, `GET /core/bitacora` entrega `"[oculto]"` en lugar de los costos (`costoReferencia`) en `valoresAnteriores` y `valoresNuevos` (DEC-195, IT-158; SPEC-CORE-002 §9).
## 3. Terceros, catálogo y automotriz

TER, CAT y AUT: rutas construidas (§10). Las listas son paginadas (§1). Un `PUT` exige `version`.

| Recurso | Operaciones | Permiso |
|---|---|---|
| `/ter/terceros` | `GET` (búsqueda `?q&rol`), `POST`; `GET`, `PUT /{id}`; `POST /{id}/roles`; `DELETE /{id}/roles/{rol}`; `POST /{id}/inactivar`, `/reactivar`, `/bloquear` | `ter.tercero.consultar` (lecturas), `.crear`, `.editar`, `.inactivar`, `.bloquear` |
| `/ter/terceros/buscar-duplicados`, `/ter/terceros/{id}/duplicados` | `POST`; `GET` | `ter.tercero.crear` |
| `/ter/terceros/{id}/historial` | `GET` (vista única; cada sección exige además su permiso) | `ter.tercero.consultar` |
| `/ter/terceros/{id}/condiciones` | `GET`, `PUT`. `cliente.exigeUnidad` (IT-598, SPEC-VEN-004): ausente o nulo en el `PUT` conserva la marca; `true` o `false` la cambian | `ter.tercero.condiciones` |
| `/ter/terceros/{id}/contactos`, `/direcciones` | `GET`; `POST`; `PUT`, `DELETE` lógico `/{contactoId}` o `/{direccionId}` | `ter.tercero.consultar`; escritura `ter.tercero.editar_contacto` o `ter.tercero.editar` (SPEC-TER-001 §5.2, provisional) |
| `/ter/clasificaciones` | `GET`, `POST`, `PUT /{id}` | `ter.tercero.consultar`; escritura `ter.tercero.editar` |
| `/ter/unidades` | `GET` (`?identificador&clienteId`), `POST`; `GET`, `PUT /{id}`; `GET /{id}/propietarios`; `POST /{id}/cambiar-propietario` | `ter.tercero.consultar`; escritura `ter.unidad.administrar` |
| `/ter/tipos-unidad` | `GET`, `POST`, `PUT /{id}` | `ter.tercero.consultar`; escritura `ter.unidad.administrar` |
| `/ter/importaciones` | `POST` (multiparte `archivo`, `simular`, `huella?`, `id?`; idempotente; 201, o 202 en cola); `GET`; `GET /{id}?pagina&tamano`; `GET /plantilla` (SPEC-TER-001 §14) | `ter.tercero.importar` (alcance de empresa); enviar exige además `.crear`, `.editar` y, con columnas de condiciones, `.condiciones` |
| `/cat/conceptos` | `GET` (búsqueda; `?revision=por_revisar|adoptado|unido`), `POST`; `GET`, `PUT /{id}`; `POST /{id}/desactivar`, `/reactivar`; `GET /{id}/historial` | `cat.producto.consultar`; escritura `cat.producto.administrar` |
| `/cat/conceptos/{id}/equivalencias` | `GET`, `POST`; `PUT /{equivalenciaId}` | `cat.producto.consultar`; escritura `cat.producto.administrar` |
| `/cat/conceptos/alta-urgente` | `POST` (SPEC-CAT-003: `codigo, nombre, unidadMedidaId, categoriaId, marcaId?, impuestoIds, codigos?, precio: {listaPrecioId?, importe}, costoReferencia?, nota, autorizacionId?`; 201 con el concepto, `revisionEstado` y `precio`; 409 con `existente.id` o `cat.alta_urgente.sin_central`; 428 bajo el costo) | `cat.producto.alta_urgente` |
| `/cat/categorias`, `/marcas`, `/unidades`, `/impuestos` | `GET`, `POST`; `GET`, `PUT /{id}` | `cat.producto.consultar`; escritura `cat.producto.administrar` |
| `/cat/listas-precio` | `GET`, `POST`; `GET`, `PUT /{id}` | `cat.precio.consultar`; escritura `cat.precio.administrar` |
| `/cat/precios` | `GET`, `POST`; `POST /cambio-masivo`; `POST /{id}/cancelar` (no hay `PUT`: un precio no se edita, se cancela y se crea otro) | `cat.precio.consultar`; escritura `cat.precio.administrar` |
| `/cat/politicas-precio-sucursal` | `GET ?listaPrecioId`; `PUT` `{ listaPrecioId, categoriaId?, variacionMinPct, variacionMaxPct, activa?, vigenteDesde?, version? }` (crea o cambia la de esa lista y categoría; `version` obligatoria al cambiar; 409 `core.version_obsoleta`; 409 `syn.dato.lo_administra_el_central` con enlace; 422 `core.datos_invalidos` en `vigenteDesde` si se programa a futuro una política que ya rige, IT-603 D3) (SPEC-CAT-002 §5, IT-596) | `cat.precio.administrar` con alcance de empresa |
| `/cat/precios-sucursal` | `GET ?conceptoId&listaPrecioId&vigenteEn` (solo la sucursal de la sesión); `POST` `{ conceptoId, listaPrecioId, importe, vigenteDesde?, motivo, autorizacionId? }` → 201 como `POST /cat/precios` más `{ precioEmpresa, rango: { minimo, maximo } }`; `POST /{id}/cancelar`. Sin `sucursalId` en el cuerpo. 422 `cat.precio_sucursal.sin_politica`, 422 `cat.precio_sucursal.fuera_de_politica` (con `rango`), los `cat.precio.*`, 428 bajo el costo, 409 `core.version_obsoleta` (dos a la vez). Desde IT-603, `IPrecios` usa el precio de la sucursal de la sesión si está dentro de la política aplicable en la fecha (si no, el de la empresa) y la venta copia su origen | `cat.precio.consultar`; escritura `cat.precio_sucursal.administrar` (alcance sucursal) |
| `/cat/precios-sucursal/fuera-de-politica` | `GET ?pagina&tamano` (solo la sucursal de la sesión): precios activos abiertos o programados que hoy (o en su inicio, si es futuro) no se aplicarían; cada uno `{ id, conceptoId, listaPrecioId, importe, vigenteDesde, vigenteHasta, evaluadoEn, precioEmpresa?, rango?: { minimo, maximo }, motivo: "sinPolitica"\|"sinPrecioEmpresa"\|"fueraDeRango", concepto: { codigo, nombre } }`; sin costo (SPEC-CAT-002 §5 y §6, IT-607) | `cat.precio_sucursal.administrar` |
| `/cat/margenes-minimos` | `GET`, `PUT` (por concepto o categoría) | `cat.costo.consultar`; `PUT` exige además `cat.precio.administrar` con alcance de empresa (DEC-209, IT-215) |
| `/cat/importaciones` | `POST` (archivo, `simular`); `GET`; `GET /{id}`; `GET /plantilla` | `cat.producto.administrar` |
| `/aut/vehiculos/marcas`, `/modelos`, `/configuraciones` | `GET` en cascada | `cat.producto.consultar` |
| `/aut/tipos-parte`, `/aut/partes-referencia` | `GET` | `cat.producto.consultar` |
| `/aut/configuraciones/{id}/partes` | `GET` | `cat.producto.consultar` |
| `/aut/busqueda` | `GET ?q&configuracionId&tipoParteId&marcaId&listaPrecioId&amplia` | `cat.producto.consultar` |
| `/aut/partes/{conceptoId}/ficha` | `GET` | `cat.producto.consultar`; el precio solo con `cat.precio.consultar`; `existenciaEnRed` (hay o no hay en otras sucursales, con el corte; IT-458) solo con `inv.existencia.consultar`, y su `disponible` solo con `inv.existencia.consultar_red_cantidad`; nunca precio ni costo de otra sucursal; se omite si no se conoce |
| `/aut/aplicaciones` | `GET`, `POST`; `PUT /{id}`; `POST /{id}/revisar` | `aut.compatibilidad.revisar` |
| `/aut/referencias-cruzadas`, `/aut/vinculos`, `/aut/numeros-alternos` | `GET`, `POST`, `PUT /{id}` | `aut.compatibilidad.revisar` |
| `/aut/versiones` | `POST` (paquete, multiparte); `GET`; `GET /{id}`; `POST /{id}/activar`, `/descartar` | `aut.catalogo.importar` |
| `/aut/unidades/{unidadId}/vehiculo` | `GET`, `PUT` | `ter.unidad.administrar` |

## 4. Inventarios y compras

INV y COM: rutas construidas (§10).

| Recurso | Operaciones | Permiso |
|---|---|---|
| `/inv/almacenes`, `/inv/ubicaciones` | `GET`, `POST`; `GET /{id}` (almacenes); `PUT /{id}`. Sin `DELETE`: se desactivan; un almacén con negativos pendientes no (422 `inv.almacen.con_negativos_pendientes`, con `total` y `negativos`) | Lectura `inv.existencia.consultar`; escritura `core.sucursal.administrar` (lo comprueba el caso de uso; la ruta exige sesión) |
| `/inv/saldos` | `GET ?conceptoId&almacenId` | `inv.existencia.consultar` |
| `/inv/movimientos` | `GET` (kardex); `GET /{id}`; `POST` manual | `inv.existencia.consultar`; `inv.movimiento.registrar` |
| `/inv/aperturas` | `POST` (archivo o líneas); `GET /plantilla` | `inv.movimiento.registrar` |
| `/inv/reservas` | `GET`; `GET /{id}`; `POST /{id}/liberar` | `inv.existencia.consultar`; `inv.reserva.liberar` |
| `/inv/negativos` | `GET` | `inv.existencia.consultar` |
| `/inv/verificaciones` | `GET /ultima`; `POST` (sin cuerpo, 201); `POST /recalcular` | `inv.existencia.consultar`; `inv.saldo.recalcular` |
| `/inv/valuacion` | `GET ?almacenId&fecha` | `cat.costo.consultar` (lo comprueba el caso de uso) |
| `/inv/ajustes` | `GET`, `GET /{id}`, `POST`; `POST /{id}/autorizar`, `/rechazar` | `inv.ajuste.solicitar`; `inv.ajuste.autorizar` |
| `/inv/conteos` | `GET`, `GET /{id}`, `POST`; `POST /{id}/capturar`, `/cerrar`, `/cancelar`, `/autorizar` | `inv.conteo.ejecutar`; `/autorizar` con `inv.ajuste.autorizar` |
| `/inv/traspasos` | `GET`, `GET /{id}`, `POST`; `POST /{id}/autorizar`, `/rechazar`, `/enviar`, `/recibir`, `/cerrar` | `inv.traspaso.solicitar` (también `/enviar`), `inv.traspaso.autorizar` (también `/cerrar` de un traspaso a otra sucursal), `inv.traspaso.recibir` (`/cerrar` entre almacenes; la ruta pide sesión y el caso de uso el permiso) |
| `/inv/productos-almacen` | `GET`, `PUT` (mínimos y máximos) | `inv.movimiento.registrar` |
| `/inv/resurtido`, `/inv/sin-movimiento` | `GET` | `inv.existencia.consultar` |
| `/inv/existencia-red` | `GET ?conceptoId&q&sucursalId` (IT-452, SPEC-INV-003 §5.3): `{ conceptoId, codigo, nombre, disponibleEnRed, sucursales: [ { sucursalId, nombre, hayExistencia, disponible?, fechaCorte, antiguedadMin, estadoDato } ] }` de las demás sucursales de la empresa; con `q`, página de ese objeto. Sin costos ni la sucursal propia; `disponible` solo con `inv.existencia.consultar_red_cantidad`; `estadoDato` `vigente` o `atrasado` (`inv.red.minutos_atraso`, sin valor: siempre `vigente`); sin `conceptoId` ni `q`, 400 | `inv.existencia.consultar` |
| `/inv/sucursales-red` | `GET` (IT-463, SPEC-INV-003 §5.1): `[ { id, nombre } ]`, las sucursales activas de la empresa de la sesión sin la propia, ordenadas por nombre; sin paginación; solo id y nombre (sin datos fiscales, contacto ni estado) | `inv.traspaso.solicitar` o `inv.traspaso.autorizar` (con cualquiera; sin ninguno, 403) |
| `/inv/solicitudes-red` | `GET ?direccion=enviadas\|recibidas&estado&desde&hasta` (IT-455, SPEC-INV-003 §5.1; por omisión `enviadas`; cualquiera de los tres permisos de traspaso); `POST` `{ solicitudId?, sucursalOrigenId, almacenDestinoId, motivo?, lineas: [ { conceptoId, cantidad } ] }` → 201 con folio de la serie `inv.solicitud_red`; `POST /{id}/cancelar` (el destino sobre su original) y `/rechazar` (el origen sobre su copia recibida) `{ motivo, version }`. Errores: 422 `inv.traspaso.sucursal_no_valida`, 409 `inv.traspaso.ya_registrado`, 409 `inv.traspaso.transicion_invalida`, 409 `core.version_obsoleta`, 404 `core.no_existe`. No mueve existencias | `inv.traspaso.solicitar` (crear y cancelar), `inv.traspaso.autorizar` (rechazar) |
| `/inv/traspasos-entrantes` | `GET ?estado`, `GET /{id}` (IT-456, SPEC-INV-003 §5.1; solo lectura: lo que otras sucursales enviaron y esta ya conoce por evento; `lineas[].enTransito` derivado = enviado − recibido − dañado, 0 al cerrar; `costoEnvio` solo con `cat.costo.consultar`; otra sucursal o empresa: 404) | `inv.traspaso.recibir` |
| `/inv/traspasos-entrantes/{id}/recibir` | `POST` `{ recepcionId?, almacenId?, lineas: [ { lineaId, cantidadRecibida, cantidadDanada? } ], version }` (IT-459, SPEC-INV-003 §5.1, §6.5; idempotente; recibe total, parcial en varias entregas o con daño: una `entrada_traspaso` por línea por lo recibido en buen estado **al `costoEnvio` del origen**, lo dañado no entra; `almacenId` solo la primera vez si el entrante no trae almacén; publica `inv.traspaso.recibido`; 200 con el entrante; 409 `inv.traspaso.aun_no_llega` si el envío no ha llegado a la sucursal, 409 `inv.recepcion.ya_registrada`, 409 `inv.traspaso.transicion_invalida`, 409 `core.version_obsoleta`, 422 `inv.traspaso.recibido_mayor_enviado`, 404 almacén ajeno) | `inv.traspaso.recibir` |
| `/com/productos-proveedor` | `GET`, `POST`; `GET`, `PUT /{id}` | `com.compra.registrar` |
| `/com/compras` | `POST` (con `recepcionInmediata` opcional), `GET`; `GET /{id}`; `PUT /{id}` solo `registrada` y sin recepciones; `POST /{id}/cancelar`, `/cerrar` (compra parcial que ya no llegará; motivo, sin movimientos) | `com.compra.registrar`; escribir costos exige además `cat.costo.consultar` |
| `/com/compras/{id}/recepciones` | `POST`, `GET` | `com.recepcion.registrar`; recibir de más, 428 `com.recepcion.autorizar` |
| `/com/recepciones/{id}` | `GET`; `POST /{id}/corregir` (solo hacia menos; recepción correctiva) | `com.recepcion.registrar`; corregir, además la autorización `com.recepcion.autorizar` |
| `/com/devoluciones` | `POST`, `GET`; `GET /{id}` | `com.devolucion.registrar` |
| `/com/documentos-proveedor` | `POST` (factura o nota de crédito; liga recepciones o devoluciones; 428 `com.documento_proveedor.autorizar_diferencia` si excede la tolerancia); `GET` (`proveedorId, tipo, estado, desde, hasta`); `GET /{id}`; `POST /{id}/cancelar` `{motivoId, version}` | `com.documento_proveedor.registrar` (alta y cancelar); lecturas también con `fin.cxp.administrar`; importes de referencia y diferencia solo con `cat.costo.consultar` |
| `/com/recepciones` | `GET ?proveedorId&sinDocumento=true` (sin `sinDocumento`, 400) | como las lecturas de documentos del proveedor |
| `/com/costos-historial` | `GET ?proveedorId&conceptoId&desde&hasta` | `cat.costo.consultar` |
| `/com/sugerencia-compra` | `GET ?almacenId&categoriaId` (resurtido de INV menos lo pendiente de recibir) | `com.compra.registrar` |

**Compras (IT-241).** Sin rutas ni códigos nuevos; casos nuevos, todos 422:

- `POST /com/compras` y `PUT /com/compras/{id}`: un `almacenId` (al crear, o distinto del guardado al cambiar) que no existe, no es de la sucursal o está inactivo: 422 `com.almacen.no_valido`. Cambiar `proveedorId` sin `lineas` cuando alguna conservada trae `productoProveedorId` de otro proveedor: 422 `core.datos_invalidos`.
- `lineaId`, `recepcionLineaId` o `devolucionLineaId` ya usado en otro registro: 422 `core.datos_invalidos` en `lineas[i].…`; no se guarda nada.

**Compras: lo dañado y el último costo (C-02 y C-04, DEC-213, IT-259).** Sin rutas ni códigos nuevos.

- Recepciones con `com.danados_destino = noVendible`: buenas más dañadas por encima de lo pendiente, o dañadas acumuladas por encima de lo comprado, piden la misma autorización que recibir de más (428 `com.recepcion.autorizar`, con la tolerancia); `exceso` de la línea incluye ese sobrante.
- `GET`, `POST` y `PUT /com/productos-proveedor`: `ultimoCosto` es el de la sucursal de la sesión; sin recepciones en ella se omite.
- `GET /com/compras/{id}` (DEC-216, IT-271): agrega `danadosDestino`, `soloDiferencia` (también sin valor) o `noVendible`, el de `com.danados_destino` en la sucursal de la sesión, para el aviso previo de exceso. La lista y las demás respuestas no lo mandan.
- Con COM apagado (DEC-212, IT-271) responden, con su permiso de siempre, los `GET` de `/com/productos-proveedor`, `/com/compras`, `/com/compras/{id}/recepciones`, `/com/recepciones/{id}`, `/com/devoluciones` (lista y detalle donde aplica) y `/com/costos-historial`; la sugerencia de compra y las escrituras, 403 `core.modulo.deshabilitado`.

**Reservas y conteos (DEC-195 y DEC-196, IT-160).** Sin rutas nuevas; errores nuevos, todos 422:

- `POST /com/recepciones/{id}/corregir`: si la corrección dejaría la existencia por debajo de lo reservado, `com.recepcion.correccion_afecta_reservas`, con `existencia`, `reservado`, `disponible`, `faltante`, `reservas` (`reservaId`, `origen` { `tipo`, `id`, `lineaId` }, `pendiente`) y `recepcionLineaId`. Primero se liberan o reducen las reservas. El contrato interno de compensación de INV responde `inv.compensacion.afecta_reservas`, que COM traduce al código anterior.
- `POST /inv/conteos`: un producto en otro conteo del mismo almacén sin terminar, incluido el pendiente de autorizar (`cerrado`), responde `inv.conteo.producto_en_otro_conteo`, con `conteoId` y `estado`.
- `POST /inv/conteos/{id}/autorizar` (`lineaIds?`, `motivo?`, `autorizacionId?`, `version`): si otro conteo ya ajustó, después de la apertura, un producto de las líneas elegidas, `inv.conteo.ajuste_posterior`, con `lineas` (`lineaId`, `conceptoId`, `codigo`, `conteoId`, `folio`). Se puede autorizar sin esas líneas (`lineaIds`) o cancelar y volver a contar. Un ajuste manual posterior no bloquea.

**Verificación y recálculo de saldos (H-40, DEC-232, IT-371).** `GET /inv/verificaciones/ultima`; `POST /inv/verificaciones` (sin cuerpo, 201); `POST /inv/verificaciones/recalcular` `{ lineas: [ { conceptoId, almacenId } ] (1 a 100), motivo (hasta 200) }`. Los dos `POST` aceptan `Idempotency-Key`. Formas de respuesta: SPEC-INV-001 §5.1. Errores nuevos, 422: `inv.verificacion.producto_en_conteo`, con `conteoId`, `folio` y `estado`, e `inv.verificacion.origen_inconsistente`.

**Corte del conteo en la captura (H-46, DEC-226, IT-356).** Sin rutas nuevas. `movimientosDurante` es la suma con signo de los movimientos del concepto en el almacén entre la apertura y la captura vigente de la línea; mientras el conteo está `abierto` no se entrega. `POST /inv/conteos/{id}/cerrar`: 422 `inv.conteo.recaptura_requerida`, con `lineas` (`lineaId`, `conceptoId`, `codigo`), si alguna línea capturada no tiene corte; no cierra: se recapturan o se cancela el conteo.

**Consulta de ajustes y traspasos (IT-162).** `GET /inv/ajustes?estado&clase&almacenId&conceptoId&desde&hasta` y `GET /inv/traspasos?estado&almacenOrigenId&almacenDestinoId&desde&hasta`, paginadas. IT-162 no cambió el servidor. Desde el 2026-12-23, `GET /inv/traspasos` acepta además `destino=almacen` (solo entre almacenes de la sucursal) o `destino=sucursal` (solo a otra sucursal, IT-456); otro valor: 422 `core.datos_invalidos`. El total cuenta lo mismo que se lista: «Traspasos» pide `almacen`; «Traspasos a sucursal» y su seguimiento, `sucursal`.

**Traspaso a otra sucursal (IT-456, SPEC-INV-003 §5.1).** `POST /inv/traspasos` acepta `sucursalDestinoId` o `solicitudId` en vez de `almacenDestinoId` (juntos: 422 `core.datos_invalidos`); con `solicitudId` no se envían `lineas` (salen de la solicitud recibida, que debe estar `solicitada`: cancelada, rechazada o ya atendida da 409 `inv.traspaso.transicion_invalida`, y queda `atendida`). Sucursal destino propia, de otra empresa, inactiva o inexistente: 422 `inv.traspaso.sucursal_no_valida`. Autorizar no aparta; enviar saca del origen al costo promedio y publica `inv.traspaso.enviado` con la carga de red; `recibir` del origen sobre estos traspasos da 409 `inv.traspaso.transicion_invalida` (lo hace el destino, IT-459). `TraspasoDto` agrega `sucursalDestinoId` y `solicitudId`, y `almacenDestinoId` puede ser nulo.

**Cierre de un traspaso a otra sucursal (IT-461, SPEC-INV-003 §5.1, §6.6-6.7).** `POST /inv/traspasos/{id}/cerrar` `{ motivo?, version }` (idempotente) lo hace el **origen** con `inv.traspaso.autorizar` (403 sin él; entre almacenes sigue `inv.traspaso.recibir`). Se cierra un traspaso `recibidoParcial`, `recibido` o `enviado` sin recibir nada (diferencia total); otros estados: 409 `inv.traspaso.transicion_invalida`. La diferencia por línea es enviado − recibido (incluye lo dañado). Con diferencia el `motivo` es obligatorio (422 `inv.traspaso.motivo_requerido`, sin ajuste ni evento) y nace un ajuste `merma` en `solicitado` (folio `inv.ajuste`, almacén de origen, `traspasoId`) que no se aplica solo ni genera movimientos (DEC-122 punto 3; se autoriza con `/inv/ajustes/{id}/autorizar`); sin diferencia no hay motivo, ni ajuste (`ajusteId` nulo). Publica `inv.traspaso.cerrado` (carga `CargaTraspasoCerradoRed`: `traspasoId`, `sucursalDestinoId`, `solicitudId`, `estado: cerrado`, `ajusteId`, `cerradoEn`, `lineas[]` con `lineaId`, `conceptoId`, `cantidadEnviada`, `cantidadRecibida`, `cantidadDanada`, `diferencia`) y, con diferencia, `inv.ajuste.solicitado`. El destino cierra su copia al aplicarlo (`enTransito` 0).

**Envíos sin respuesta (H2, DEC-205, IT-167).** `POST /inv/ajustes` acepta `ajusteId` y `POST /inv/traspasos` acepta `traspasoId`, opcionales: UUID v7 generado por la terminal, que pasa a ser el identificador del documento. Sin él, nada cambia. La terminal pregunta si quedó registrado con `GET /inv/ajustes/{id}` o `GET /inv/traspasos/{id}`: 200 si quedó; 404 `core.no_existe` si no, o si es de otra empresa o sucursal (con solo `inv.ajuste.solicitar` se ven los ajustes propios, como siempre). Errores del envío:

- 409 `inv.ajuste.ya_registrado` o `inv.traspaso.ya_registrado`: ese identificador ya existe en la empresa y sucursal de la sesión y la clave de idempotencia es otra (o no viene). No crea nada, no gasta folio, no mueve inventario ni publica evento. También entre dos envíos simultáneos: uno se crea y el otro recibe el 409. Con la misma clave y cuerpo, la repetición idempotente de siempre.
- 422 `core.datos_invalidos` en `ajusteId` o `traspasoId`: identificador vacío, o tomado fuera de la sucursal de la sesión; no dice nada de ese documento y la terminal genera otro.

La pantalla que lo usa es IT-167b.

Las operaciones de reserva, salida por consumo y entrada por devolución que usan ventas y taller **no** son rutas HTTP: son contratos internos entre módulos. Desde fuera solo se llega a ellas a través de la operación de negocio (confirmar venta, entregar refacción). Lo mismo vale para las operaciones de dinero: ver §5.

## 5. Ventas, caja, finanzas y fiscal

VEN, POS y FIN: rutas construidas (§10), incluidas las de `/ven/anticipos`. FIS: rutas construidas (§10).

**Todo dinero entra y sale por POS (SC-016, DEC-132).** VEN y FIN no pueden llamar a la caja (VEN nunca llama a POS; FIN nunca llama a VEN ni a POS). Por eso un anticipo se recibe y un abono se registra con `POST /pos/cobros`, y todo reembolso (cancelación o devolución con dinero, devolución de anticipo, reversa de abono) con `POST /pos/reembolsos`. `POST /ven/anticipos` y `POST /fin/abonos` no se construyen: responden 405 `core.ruta.metodo_no_permitido`. Las rutas de VEN y FIN que no mueven dinero de caja (cancelar, devolver a saldo a favor, aplicar un anticipo o un saldo) siguen siendo de su módulo; si la operación sí tiene dinero que devolver, responden 422 `ven.operacion.requiere_caja` con `importeAReembolsar`.

| Recurso | Operaciones | Permiso |
|---|---|---|
| `/ven/precios/calcular` | `POST` (cliente, líneas) → precio, descuento elegido, impuestos, faltantes y excepciones por autorizar. Cada línea trae `origenPrecio` (`empresa`, `sucursal` o `null`; SPEC-CAT-002 §5, IT-603), igual que las líneas del detalle de documento y de cotización y de los eventos `ven.documento.*` y `ven.cotizacion.*` (campo opcional, sin subir versión). Solo lectura: sin idempotencia ni 428 | `ven.venta.crear` o `ven.cotizacion.crear` |
| `/ven/cotizaciones` | `POST`, `GET`; `GET`, `PUT /{id}` (solo abierta); `POST /{id}/convertir` (preparación sin efecto), `/perder`; `GET /{id}/pdf`. Sin `DELETE`. `POST` y `PUT` aceptan `contextoDeBusqueda: { tipo, id, texto }` opcional (en `PUT`, ausente no cambia y `null` lo borra); el objeto `Cotizacion` y los eventos `ven.cotizacion.creada` y `.actualizada` lo devuelven (SPEC-VEN-002 §14). Unidad del cliente (SPEC-VEN-004, IT-608): `unidadId?`; cliente con «exige unidad» sin ella, 422 `ven.unidad.requerida` (al crear y al editar; las abiertas anteriores se conservan); unidad inexistente, inactiva o de otro, 422 `ven.cotizacion.unidad_no_valida`. El objeto suma `unidad: { id, identificador, descripcion }` o nulo (la copia; sin copia en las anteriores, identificador y descripción nulos), convertir devuelve `venta.unidadId` y los eventos `creada` y `.actualizada` llevan `unidadIdentificador` y `unidadDescripcion` opcionales, sin subir versión. En `GET`, `desde` y `hasta` con solo fecha (`AAAA-MM-DD`) son el día completo en la zona de la sucursal, incluidos; con hora, el instante | `ven.cotizacion.crear`; convertir, `ven.venta.crear` |
| `/ven/consumos-por-unidad` | `GET ?clienteId&unidadId?&desde&hasta&pagina&tamano` (SPEC-VEN-004 §5, IT-608): documentos confirmados con unidad de la sucursal de la sesión; `desde` y `hasta` obligatorios, días locales `AAAA-MM-DD` incluidos (con hora, 400); orden (fecha, id). → `{ datos: [ { documentoId, folio, fecha, unidad: { id, identificador, descripcion }, total, importeDevuelto, importe, aCredito, saldoPorPagar, saldoACredito } ], pagina, tamano, total, totales: { documentos, importe } }`; `importe` = total − devuelto; `saldoACredito` de FIN, nulo sin crédito o sin FIN; sin costo. 422 `core.datos_invalidos` | `rep.ventas.consultar` |
| `/ven/documentos` | `POST` confirmar sin cobro inmediato (a crédito o pendiente de cobro), con `unidadId?` (SPEC-VEN-004; 422 `ven.unidad.requerida`, `ven.unidad.inactiva`, `ven.unidad.no_es_del_cliente`); `GET` con filtro `unidadId?` (IT-829; unidad de otra empresa, lista vacía) y cada elemento con `unidad` `{ id, identificador, descripcion }` o nulo (copia guardada al vender); `GET /{id}`; `POST /{id}/cancelar` (sin dinero de caja); `POST /{id}/aplicar-saldo-favor`. `PUT`, `PATCH` y `DELETE`: 405. En `GET`, `desde` y `hasta` con solo fecha (`AAAA-MM-DD`) son el día completo en la zona de la sucursal, incluidos; con hora, el instante | `ven.venta.crear` o `rep.ventas.consultar` (lecturas); cancelar, `ven.venta.cancelar` más la autorización `ven.cancelacion.autorizar` |
| `/ven/reglas-descuento` | `GET`, `POST`; `GET`, `PUT /{id}` (POST y PUT: 409 `syn.dato.lo_administra_el_central` con enlace vigente, IT-527) | `cat.precio.administrar` |
| `/ven/devoluciones` | `POST` (sin dinero de caja); `POST /calcular` (solo lectura); `GET ?documentoId&folio&clienteId&desde&hasta` (una fecha `AAAA-MM-DD` es el día completo en la zona de la sucursal, ambos extremos incluidos; con hora, el instante); `GET /{id}`. Cada línea de las consultas trae `descripcion`, copiada de la línea vendida (BR-VEN-007), sin costo (IT-501) | `ven.devolucion.registrar` más la autorización `ven.devolucion.autorizar` y, fuera de plazo, `ven.devolucion.autorizar_fuera_de_plazo` |
| `/ven/anticipos` | `GET ?clienteId&conSaldo`; `GET /{id}`; `POST /{id}/aplicar`; `POST /{id}/devolver` (solo a saldo a favor). Recibirlo es `POST /pos/cobros` | `ven.anticipo.recibir`; devolver, además la autorización `ven.anticipo.autorizar` |
| `/pos/cajas` | `GET`, `GET /{id}`, `POST`, `PUT /{id}` | `core.sucursal.administrar`; la lectura también con `pos.turno.abrir` |
| `/pos/turnos` | `POST` abrir; `GET`; `GET /actual`, `GET /{id}`; `POST /{id}/movimientos`, `GET /{id}/movimientos`; `POST /{id}/arqueo`, `/corte`, `/reabrir` | `pos.turno.abrir`, `pos.movimiento.registrar` (retiros y salidas, además, `pos.movimiento.autorizar_retiro`: 403 `core.permiso.denegado` con `permiso`; provisional, DEC-234, CP-POS-59), `pos.corte.realizar` (428 `pos.corte.autorizar_diferencia`), `pos.turno.reabrir` |
| `/pos/ventas-espera` | `POST`, `GET`; `GET /{id}`; `DELETE /{id}` (recupera y elimina) | `ven.venta.crear` |
| `/pos/pendientes-cobro` | `GET`. `desde` y `hasta` con solo fecha (`AAAA-MM-DD`) son el día completo en la zona de la sucursal, incluidos; con hora, el instante | `pos.cobro.registrar` |
| `/pos/ventas` | `POST` venta de mostrador con cobro (acepta `unidadId?` como `POST /ven/documentos`); POS orquesta la confirmación de VEN y el pago en una transacción | `ven.venta.crear` y `pos.cobro.registrar` |
| `/pos/cobros` | `POST` cobro de un documento ya confirmado: `documentoTipo` `ven.documento`, `fin.abono` (abono) o `ven.anticipo`. El abono que liquida todo el adeudo incluido admite `abono.descuento: { tipo: porcentaje\|monto, valor }` y `autorizacionId` al nivel del cuerpo (SPEC-FIN-001 §15; ver la nota) | `pos.cobro.registrar`; abono, además `fin.abono.registrar`; con descuento, siempre la autorización `fin.abono.autorizar_descuento`; anticipo, además `ven.anticipo.recibir` |
| `/pos/reembolsos` | `POST` con `tipo` `cancelacion`, `devolucion`, `anticipo` o `abono`; `GET /pagos-reembolsables`. POS orquesta a VEN o a FIN | `pos.cobro.registrar`, el permiso de la operación (`ven.venta.cancelar`, `ven.devolucion.registrar`, `ven.anticipo.recibir`, `fin.abono.registrar`) y su autorización (`fin.abono.autorizar_reversa` para el abono). `version` es obligatoria en todos los tipos, también en el abono (la del abono; IT-285) |
| `/pos/pagos/{pagoId}` | `GET` (recuperar una respuesta perdida; solo pagos del propio turno) | `pos.cobro.registrar` |
| `/pos/comprobantes/{documentoId}` | `GET ?copia&formato`. `documento.unidad?` `{ identificador, descripcion }` es la copia guardada y se omite sin unidad (IT-754). `leyendas` lleva `DOCUMENTO DE PRUEBA` mientras el negocio no entregue los datos del comprobante (provisional; H-06, DEC-224, IT-360) | `pos.cobro.registrar` |
| `/fin/creditos/{terceroId}` | `GET`, `PUT` (la primera vez crea) | `fin.credito.administrar` |
| `/fin/por-cobrar` | `GET`; `GET /{id}`; `GET /estado-cuenta/{terceroId}` | `fin.credito.administrar` o `fin.abono.registrar` (con `terceroId` obligatorio) |
| `/fin/abonos` | `GET`; `GET /{id}`. Registrarlo es `POST /pos/cobros`; `POST`: 405 | `fin.abono.registrar` |
| `/fin/saldos-favor` | `GET ?terceroId&conSaldo` (`terceroId` obligatorio). Sin ruta de escritura | `fin.abono.registrar` |
| `/fin/saldos-iniciales` | `GET /plantilla`; `POST` (multiparte; simular y aplicar), `GET`; `GET /{id}`; `POST /{id}/revertir` y `/partidas/{partidaId}/revertir`. `PUT`, `PATCH` y `DELETE`: 405 (SPEC-FIN-001 §14.4). Con FIN apagado responden los tres `GET` (plantilla, lista y detalle), con el mismo permiso (DEC-224 H-23 A, IT-362); los `POST`, 403 `core.modulo.deshabilitado`, aunque lista y detalle puedan traer `acciones: ["revertir"]` | `fin.saldo_inicial.cargar`; revertir, además la autorización `fin.saldo_inicial.autorizar_reversa` |
| `/fis/receptores/{terceroId}` | `GET`, `PUT` | `fis.factura.emitir` |
| `/fis/comprobantes` | `POST` (documentoId); `GET`; `GET /{id}`, `/{id}/pdf`, `/{id}/xml`; `POST /revisar`, `/{id}/descartar`, `/{id}/reintentar`; `POST /{id}/cancelar`, `/{id}/sustituir`, `/{id}/verificar`, `/{id}/resolver` | emitir, revisar, descartar y reintentar, `fis.factura.emitir`; consultar, `fis.comprobante.consultar`; cancelar, sustituir, verificar y resolver, `fis.factura.cancelar` |
| `/fis/globales` | `GET /propuesta`; `POST` (periodo; `formasElegidas` en un empate de forma de pago), `GET`. Además `GET /fis/documentos-sin-comprobante` | `fis.global.emitir`; `formasElegidas` exige además `fis.global.elegir_forma_pago` (DEC-354) |
| `/fis/cola` | `GET`; `POST /reanudar` | `fis.comprobante.consultar`; reanudar, `fis.emisor.administrar` |
| `/fis/emisor`, `/fis/sucursal`, certificados, claves y catálogos | Lista completa en §10 | Ver §10 |

Descuento por liquidación (SPEC-FIN-001 §15, DEC-339; IT-1245): `POST /pos/cobros` con `abono.descuento` cobra `C` = saldo total − descuento; con `aplicaciones`, cada `importe` es el saldo completo del documento. 428 `fin.abono.autorizar_descuento` (`valorSolicitado` = descuento, `unidad` `importe`, `limiteUsuario` 0). 201: `abono.descuento` `{ tipo, valor, importe, saldoTotal, autorizacionId }` y `descuento` en cada aplicación; `aplicado` e `importe` son solo dinero. Errores 422: `fin.abono.descuento_no_liquida` (`saldoTotal`, `descuento`, `aCobrar`), `core.datos_invalidos` en `abono.descuento.tipo`, `abono.descuento.valor` o `abono.excedente` (con descuento solo `cambio`) y `core.autorizacion.no_valida`. `GET /fin/abonos` y `/fin/abonos/{id}` agregan `descuento` y el `tipo` (`abono` o `descuento`) de cada aplicación, una por renglón del libro; el estado de cuenta, el movimiento `descuento`; el comprobante, `abono.descuento`. Devolver a saldo a favor más que lo abonado en dinero: 422 `fin.abono.descuento_no_convertible` (`importe`). `fin.abono.registrado` lleva las filas `descuento` y `descuento` `{ tipo, valor, importe, autorizacionId }`. Sin efecto fiscal.

**Público en general sin datos fiscales (A-P3, DEC-209, IT-214).** `PUT /fis/receptores/{id}` sobre el público en general responde 422 `fis.receptor.publico_en_general`; revisar, facturar y sustituir lo tratan como sin datos aunque exista una fila anterior. Antes de encender `fis`: buscar comprobantes del público con RFC no genérico en `pendiente` (se descartan) o `porConfirmar` (los decide una persona).

**Factura a quien la pide (D-06, IT-183; SPEC-FIS-001 §6.1).** `POST /fis/comprobantes`, `/revisar` y `/{id}/sustituir` admiten `receptorTerceroId` solo cuando el cliente de la venta es el público en general; en venta nominal, 422 `fis.receptor.no_es_el_cliente`; tercero ajeno o inexistente, 404. Sustituir sin receptor conserva el del original. El mismo `comprobanteId` con otro receptor responde 409 (`BR-FIS-002`, o `ya_registrado` si ese comprobante ya no ampara).

**Reintento de una nota de crédito (DEC-195, IT-161; SPEC-FIS-001).** `POST /fis/comprobantes/{id}/reintentar` con `{ comprobanteId, motivo, version }` (motivo de hasta 300 caracteres). Crea un egreso nuevo en `pendiente`, sin llamar al proveedor; el fallido no cambia y no hay repetición automática. Solo admite egresos `rechazado`, `descartado` o `cancelado`.

| HTTP | Respuesta |
|---|---|
| 201 | El egreso nuevo |
| 200 | `{ yaExistia: true, comprobante }`: mismo `comprobanteId` para el mismo fallido |
| 403 / 404 | `core.permiso.denegado`, `core.modulo.deshabilitado` / `core.no_existe` (ajeno o inexistente) |
| 409 | `core.version_obsoleta`, `fis.comprobante.transicion_no_valida`, `fis.comprobante.ya_registrado`, `fis.nota_credito.ya_reintentada` (con `reintento`), `fis.nota_credito.ya_viva` (con `comprobante`) |
| 422 | `core.datos_invalidos`; `fis.nota_credito.en_espera`, con `motivo` (`facturaNoTimbrada`, `cancelacionEnCurso`, `sustitucionEnCurso`, `configuracionIncompleta`, `formaNoDefinida`, `topeExcedido`, `importeCero`, `clavesIncompletas` o `preparacion`, este con `faltantes`); nada se guarda |

Si falla la preparación (emisor, proveedor, certificado, catálogo) o el folio, el armado o el sellado, puede responder el 422 propio de esa causa en lugar de `en_espera`. El detalle del comprobante agrega `reintentoDe` y `reintentadoPor` (`{ id, folio, estado }`), `acciones` incluye `reintentar` y `GET /fis/comprobantes` admite `reintentable=true`.

Toda escritura de VEN, POS, FIN y COM acepta `Idempotency-Key` y, además, lleva un identificador que genera la terminal (UUID versión 7: `documentoId`, `lineaId`, `pagoId`, `cancelacionId`, `devolucionId`, `anticipoId`, `aplicacionId`, `abonoId`, `compraId`, `recepcionId`…), que es la llave primaria de su fila. La respuesta guardada por la clave dura 24 horas; la protección por identificador no caduca (SC-015).

**Identificador repetido (DEC-219 H-34 A).** Nunca duplica. En `POST /ven/documentos`, `/pos/ventas`, `/com/compras`, `/com/compras/{id}/recepciones`, `/com/recepciones/{id}/corregir` y `/com/devoluciones`, repetir el identificador del documento con el mismo contenido, con otra clave o sin ella, devuelve lo guardado; con otro contenido, 409 (`ven.documento.ya_confirmado`, `com.compra.ya_registrada`, `com.recepcion.ya_registrada` o `com.devolucion.ya_registrada`). En `/pos/ventas` los pagos son parte del contenido: otros `pagoId` para un documento ya cobrado, 409 `ven.documento.ya_confirmado`; un `pagoId` registrado en otro documento, 409 `pos.pago.ya_registrado`. `POST /ven/cotizaciones` hace lo mismo con `cotizacionId` (409 `ven.cotizacion.ya_creada`). `POST /ven/documentos/{id}/cancelar` devuelve lo guardado al repetir el `cancelacionId` de un documento ya cancelado; con otro, 422 `ven.documento.cancelado`. En cobros, abonos, reembolsos, anticipos (recibir, aplicar y devolver), devoluciones de venta, saldo a favor aplicado, movimientos de caja, arqueos y cortes, el identificador ya usado responde 409 aunque el contenido sea igual.

**Contrato en proceso C8, formas de pago de un abono (DEC-356 punto 4; aprobado como criterio, borrador del contrato; sin construir: IT-1363, no lanzar).** No es HTTP. Se declara en `Finanzas.Contratos` y lo implementa POS.

```csharp
public sealed record FormaDePagoDeAbono(Guid PagoId, string FormaClave, decimal ImporteNeto);
public interface IFormasDePagoDeAbonos
{ Task<IReadOnlyList<FormaDePagoDeAbono>> PorPagosAsync(Guid empresaId, Guid sucursalId, IReadOnlyCollection<Guid> pagoIds, CancellationToken c); }
```

- **Errores:** ninguno hacia el llamador. Un `PagoId` desconocido, ajeno o compensado se omite; FIS lo trata como forma sin resolver.
- **Idempotencia:** solo lectura, sin bloqueos; la misma entrada da el mismo resultado. Corre en la conexión del llamador (ADR-005).
- **Quién llama:** FIS, con los `PagoIds` que FIN le entrega en la operación 3 de C7 (SPEC-FIS-004 §5.1 y §5.2). FIN no lee `pos_pago` ni importa de POS.
- **Orden actual de POS:** el abono se registra en FIN antes de escribir `pos_pago` (`Caja/Caja.Aplicacion/Abonos.cs:209-226`), así que las formas se resuelven al armar la global o el complemento.

### Contrato: venta de mostrador con cobro — `POST /api/v1/pos/ventas`

El cuerpo es el de `POST /api/v1/ven/documentos` más `pagos`. **La terminal nunca manda precio ni descuento:** el servidor calcula siempre (SPEC-VEN-001 §5 y §10); la terminal manda `totalEsperado`, el total que vio el cliente. Si no coincide con el calculado, 422 `ven.calculo.desactualizado` con el cálculo, y la terminal vuelve a pedir confirmación con otra clave (SC-015, DEC-131). La terminal genera `documentoId` y un `lineaId` por línea (UUID versión 7) y los guarda en su diario antes de enviar.

```json
{
  "documentoId": "0193…",
  "clienteId": "8a1f…",
  "cotizacionId": null,
  "lineas": [
    {
      "lineaId": "0193…",
      "conceptoId": "c0de…",
      "cantidad": 2,
      "almacenId": null,
      "faltante": null,
      "autorizacionIds": []
    }
  ],
  "totalEsperado": 1814.24,
  "pagos": [
    { "pagoId": "0193…", "formaPagoId": "efectivo", "importe": 2000.00 }
  ],
  "aCredito": false
}
```

Una línea trae `precioManual` o `descuentoManual` (nunca los dos, BR-VEN-004) solo si el vendedor los cambió a mano, con su permiso y, si pasan de su límite, con la `autorizacionId` de cada excepción (descuento, precio y margen). `faltante` vale `venderDisponible`, `quitar` o `autorizarNegativo`. `formaPagoId` es la clave de la forma en el catálogo `formas-pago`. Un pago en efectivo puede ser mayor que lo que falta (el cambio sale solo del efectivo); uno electrónico lleva `referencia` (por ejemplo `{ "pagoId": "0193…", "formaPagoId": "tarjeta", "importe": 500.00, "referencia": "A12345" }`) y nunca genera cambio.

Validaciones: turno abierto del usuario de la sesión (BR-POS-001); cliente activo, con rol de cliente y no bloqueado (`ven.cliente.bloqueado`); conceptos activos; el total calculado por el servidor igual a `totalEsperado`; existencia disponible por línea o decisión de faltante (BR-VEN-003); referencia en los pagos electrónicos (BR-POS-002); la suma de los pagos cubre el total salvo crédito (`ven.documento.pagos_distintos_del_total`).

Respuesta 201, con `Location: /api/v1/ven/documentos/{id}`:

```json
{
  "id": "5b7e…",
  "folio": "A-000123",
  "estado": "confirmado",
  "moneda": "MXN",
  "preciosConImpuesto": false,
  "subtotal": 1564.00,
  "descuentoTotal": 0.00,
  "impuestos": 250.24,
  "total": 1814.24,
  "aCredito": false,
  "importeACredito": 0.00,
  "importePagado": 1814.24,
  "cambio": 185.76,
  "saldoPorPagar": 0.00,
  "lineas": [{ "lineaId": "0193…", "cantidad": 2, "importe": 1814.24 }],
  "pagos": [{ "pagoId": "0193…", "formaPagoId": "efectivo", "importe": 2000.00, "cambio": 185.76 }],
  "turnoId": "7d2c…",
  "version": 1
}
```

Errores: 409 `ven.documento.ya_confirmado` (mismo `documentoId` con otro contenido u otros pagos; con `documentoId` y `folio`); 409 `pos.pago.ya_registrado`; 422 `ven.calculo.desactualizado`; 422 `BR-VEN-003` (faltante sin decidir, con las líneas afectadas y, solo como información, `enRed`: `consultada` y, por concepto, `hayEnOtraSucursal` con sucursal, fecha de corte y la cantidad solo con `inv.existencia.consultar_red_cantidad`; nunca precio, costo ni fecha prometida; con tope de 500 ms y solo con `inv.existencia.consultar`;  `hayEnOtraSucursal: false` no es definitivo (mostrar «según la última réplica»), y `consultada: false` si INV falta, falla o tarda; no cambia el código ni las líneas; falta en el 422 de la última pieza «al momento»); 422 `BR-INV-006`; 422 `BR-POS-001`, `BR-POS-002`; 428 (requiere autorización, de una en una); 422 `core.autorizacion.no_valida`. Si se pierde la respuesta: la misma clave y el mismo cuerpo devuelven el mismo 201, y con otra clave el mismo `documentoId`, contenido y pagos devuelven la misma venta sin cobrar otra vez (§5, identificador repetido); para solo consultar, `GET /api/v1/ven/documentos/{documentoId}` (200: se confirmó; 404: no).

## 6. CRM y taller

CRM: rutas construidas (§10), contrato en SPEC-CRM-001 §6.1 punto 5. TAL: el módulo `tal` existe desde IT-388 (OC-06, DEC-235) con sus permisos, eventos, tablas y máquina de estados; **las rutas construidas están en §10** (hasta IT-557, con el cierre técnico de IT-538, el cobro complementario de IT-539 y la entrega de IT-553) y el resto de las de abajo son contrato **planeado**, que construyen las siguientes iteraciones de la ola T1.

| Recurso | Operaciones | Permiso |
|---|---|---|
| `/crm/interacciones` | `POST`; `GET ?terceroId&tipo&relacionadoId&desde&hasta` (`terceroId` obligatorio); `GET /{id}`. Sin `PUT` ni `DELETE` | escribir, `crm.actividad.registrar`; leer, ese o `crm.actividad.consultar_todas` |
| `/crm/tareas` | `POST`; `GET ?alcance&responsableId&sinResponsable&estado&vencimiento&terceroId`; `GET`, `PUT /{id}`; `POST /{id}/reasignar`, `/cerrar`. Sin `DELETE` | escribir, `crm.actividad.registrar`; leer, ese o `crm.actividad.consultar_todas` |
| `/crm/responsables` | `GET ?q` | `crm.actividad.registrar` |
| `/crm/pendientes` | `GET` («Mis pendientes») | `crm.actividad.registrar` o `crm.actividad.consultar_todas` |
| `/crm/seguimiento` | `GET ?tipo&vista&responsableId&terceroId` | `crm.actividad.registrar` o `crm.actividad.consultar_todas`; cada fuente exige además su permiso |
| `/crm/indicadores` | `GET ?desde&hasta` | `crm.actividad.consultar_todas` |

### Taller (módulo registrado, rutas en construcción)

SC-024. Las rutas construidas hasta IT-557 (órdenes, recepción, listas y campos, borradores, técnicos y bahías, asignaciones, hallazgos, líneas, presupuesto, autorización, surtido, entregas, sustitución y actividades, cancelación, clasificación de consumo, control de calidad, líneas de la orden sin importes, cierre técnico, cobro complementario, entrega y pasar a crédito) están en §10; las demás de esta sección siguen **planeadas** (IT-388; DEC-182 levantada por DEC-235) y cada una llega con la iteración de la ola T1 que la construye. Resume el §6.1 de SPEC-TAL-001 a 004, que tiene cuerpos, validaciones y errores y manda sobre esta tabla. Base `/api/v1/tal`. Toda escritura es idempotente, salvo `calcular`, que no tiene efecto. Sin `tal.importe.consultar` no viaja ningún importe. Sin `tal.orden.consultar_todas`, solo existen las órdenes con asignación vigente.

| Recurso (bajo `/tal`) | Operaciones | Permiso |
|---|---|---|
| `/citas` | `GET ?desde&hasta`, `POST`, `PUT /{id}`; `POST /{id}/cancelar`, `/no-asistio`, `/recibir` (OC-21) | `tal.cita.administrar` |
| `/recepciones-borrador` | `GET`; `PUT`, `DELETE /{id}` | `tal.orden.abrir` |
| `/ordenes` | `POST` (abrir) | `tal.orden.abrir` |
| `/ordenes` | `GET`, `GET /{id}`, `/{id}/bitacora` | `tal.orden.consultar` |
| `/ordenes/{id}` | `PUT` (encabezado) | `tal.orden.abrir` |
| `/ordenes/{id}/recepcion` | `GET`, `GET /pdf` | `tal.orden.consultar` |
| `/ordenes/{id}/recepcion` | `PUT`; `POST /aceptacion` | `tal.orden.abrir` |
| `/ordenes/{id}/cancelar` | `POST` `{ motivo` (de 5 a 300 caracteres), `version`, `autorizacionId?` `}` → 200 con el detalle de la orden (`OrdenDetalle`). Suelta lo reservado; no mueve existencia (IT-531, OC-16). Errores: 422 `core.datos_invalidos` (`motivo`, `version`); 422 `BR-TAL-017` con `lineas` (`lineaId`, `codigo`, `consumida`, `sinClasificar`: refacción entregada sin devolver ni clasificar); 422 `tal.orden.anticipo_pendiente` con `folios` (anticipos con saldo: se devuelven en caja antes); 409 `core.version_obsoleta` y `tal.orden.transicion_invalida` (estado que no admite cancelar, o actividad de trabajo o retrabajo iniciada y no cancelada); 404 `core.no_existe`; 428 `tal.orden.cancelacion.autorizar` solo si `tal.orden.cancelar` tiene límite 0 | `tal.orden.cancelar` |
| `/tablero`, `/unidades/{unidadId}/expediente` | `GET` | `tal.orden.consultar_todas` |
| `/listas-verificacion`, `/campos-recepcion/{tipoUnidadId}` | `GET` | `tal.orden.consultar` |
| `/listas-verificacion`, `/campos-recepcion/{tipoUnidadId}` | `POST`, `PUT /{id}` en listas; `PUT` en campos | `tal.asignacion.administrar` |
| `/ordenes/{id}/hallazgos` | `GET` | `tal.orden.consultar` |
| `/ordenes/{id}/hallazgos` | `POST`, `PUT /{hallazgoId}`, `POST /{hallazgoId}/descartar` | `tal.diagnostico.registrar` |
| `/hallazgos/{hallazgoId}/atender` | `POST` | `tal.presupuesto.elaborar` |
| `/ordenes/{id}/presupuestos` | `POST` (nueva versión); `POST /{version}/enviar`, `/descartar` | `tal.presupuesto.elaborar` |
| `/ordenes/{id}/presupuestos` | `GET`, `GET /{version}`, `/{version}/pdf`; `POST /{version}/calcular` (no lleva idempotencia: solo calcula) | `tal.importe.consultar` |
| `/ordenes/{id}/lineas` | `GET` (sin importes, IT-557); `POST`; `PUT`, `DELETE /{lineaId}` (solo borrador); `POST /{lineaId}/cancelar`, `/ajustar-requerido`, `/sustituir` | `GET`: `tal.orden.consultar`; el resto: `tal.presupuesto.elaborar` |
| `/ordenes/{id}/autorizaciones` | `GET` | `tal.orden.consultar` |
| `/ordenes/{id}/autorizaciones` | `POST` (registrar y corregir) | `tal.presupuesto.registrar_autorizacion` |
| `/tecnicos`, `/bahias` | `GET`, `POST`, `PUT /{id}` | `tal.asignacion.administrar` |
| `/ordenes/{id}/asignaciones` | `GET` | `tal.orden.consultar` |
| `/ordenes/{id}/asignaciones` | `POST`; `POST /{asignacionId}/retirar` | `tal.asignacion.administrar` |
| `/ordenes/{id}/solicitudes-surtido`, `/ordenes/{id}/completar-reservas` | `POST` | `tal.refaccion.solicitar` |
| `/surtido-pendiente` | `GET` (vista del almacén) | `tal.refaccion.entregar` |
| `/ordenes/{id}/lineas/{lineaId}/entregas` | `GET` | `tal.orden.consultar` |
| `/ordenes/{id}/lineas/{lineaId}/entregas` | `POST` | `tal.refaccion.entregar` |
| `/ordenes/{id}/lineas/{lineaId}/devoluciones` | `POST` | `tal.refaccion.devolver` |
| `/ordenes/{id}/actividades`, `/mis-actividades` | `GET` | `tal.orden.consultar` en la orden; `tal.actividad.registrar` en las propias |
| `/ordenes/{id}/actividades` | `POST`; `POST /{actId}/iniciar`, `/pausar`, `/terminar`, `/cancelar` | `tal.actividad.registrar`; crear trabajo y retrabajo, además `tal.asignacion.administrar` |
| `/ordenes/{id}/actividades/{actId}/tramos/{tramoId}/corregir` | `POST` | `tal.asignacion.administrar` |
| `/ordenes/{id}/incidencias`, `/ordenes/{id}/terminar-trabajo` | `POST` | `tal.actividad.registrar` |
| `/ordenes/{id}/calidad` | `GET` → `{ elementos: [ { controlId, ronda, resultado, listaId?, motivo?, observaciones?, reviso, revisionIndependiente, momento, respuestas, pruebas, retrabajos } ] }`; 404 (IT-536, OC-17) | `tal.orden.consultar` |
| `/ordenes/{id}/calidad` | `POST` `{ controlId, resultado: pasa\|noPasa, listaId?, respuestas, pruebas: [ { descripcion, resultado: correcta\|incorrecta\|noAplica, medicion?, nota? } ], motivo?, observaciones?, retrabajos: [ { actividadId, descripcion, tecnicoId, lineaId? } ], version }` → 201 `{ controlId, ronda, resultado, estadoOrden, acciones, version }`. Errores: 409 `tal.orden.estado_no_admitido`, `core.version_obsoleta`, `tal.calidad.ya_registrada`, `tal.calidad.ya_aprobada`, `tal.actividad.ya_registrada`; 422 `core.datos_invalidos`, `BR-TAL-018` (quien revisa trabajó en la orden), `BR-TAL-020`, `BR-TAL-003`, `tal.calidad.sin_contenido`, `tal.calidad.prueba_incorrecta`, `tal.calidad.retrabajo_requerido`, `tal.lista.no_vigente`, `tal.tecnico.inactivo`, `tal.tecnico.no_asignado`; 404. `noPasa` regresa la orden a `enProceso`. Fotografías: entidad de archivo `tal_orden_terminado` (carga `tal.calidad.liberar`, lee `tal.orden.consultar`) | `tal.calidad.liberar` |
| `/ordenes/{id}/condiciones-cierre` | `GET` | `tal.orden.consultar` |
| `/ordenes/{id}/cerrar` (IT-538); `/cobro-complementario` (IT-539) | `POST` | `tal.orden.cerrar` |
| `/ordenes/{id}/clasificar-consumo` | `POST` `{ consumos: [ { lineaId, cantidad` (mayor que cero, 4 decimales como máximo), `clasificacion: garantia\|cortesia\|cargoInterno`, `motivo` (hasta 300) } ], `autorizacionId?`, `version` }` → 200 `{ consumos: [ { id, ordenId, lineaId, cantidad, clasificacion, motivo, autorizacionId, creadoEn } ], estadoOrden, version }` (la especificación no fija la respuesta). Solo en `autorizada`, `en_espera_refaccion` o `en_proceso`. Errores: 422 `core.datos_invalidos` (`consumos[i].lineaId`, `.cantidad`, `.clasificacion`, `.motivo`, `version`; línea que no es refacción autorizada de la orden); 422 `BR-TAL-021` con `lineas` (`lineaId`, `consumida`, `disponible`, `pedida`); 404 `core.no_existe`; 409 `core.version_obsoleta`, `tal.orden.estado_no_admitido` y `tal.orden.transicion_invalida` (actividad de trabajo iniciada); 428 `tal.consumo_no_cobrado.autorizar` (las tres clasificaciones lo piden; valor = Σ precio aplicado × cantidad) | `tal.orden.cancelar` |
| `/ordenes/{id}/pasar-a-credito`, `/entregar` (IT-553) | `POST` | `tal.orden.entregar` |
| `/ordenes/{id}/entrega/pdf` | `GET` | `tal.orden.consultar` |
| `/garantias` | `GET ?unidadId&clienteId&activas` | `tal.orden.consultar_todas` |

### Contrato (vigente desde IT-519; corrección desde IT-526): registrar la autorización — `POST /api/v1/tal/ordenes/{id}/autorizaciones`

```json
{
  "autorizacionId": "r1…",
  "presupuestoVersion": 2,
  "presupuestoHuella": "…",
  "resultado": "parcial",
  "lineasAutorizadas": ["l1…", "l2…"],
  "lineasRechazadas": ["l3…"],
  "autorizo": "Nombre de quien autoriza",
  "medio": "telefono",
  "evidenciaArchivoId": null,
  "observaciones": "Autoriza por llamada; pide revisar la línea 3 en la próxima visita.",
  "corrigeId": null,
  "motivoCorreccion": null,
  "version": 7
}
```

Validaciones: la versión está enviada, es la vigente, coincide la huella y no está vencida (la corrección no exige vigencia); toda línea de la versión aparece en una sola de las dos listas; `medio` está en el parámetro; evidencia según el medio (SPEC-TAL-002 §6.1, punto 4).

Efectos en la misma transacción: se guarda la autorización (BR-TAL-004); las líneas pasan a autorizadas o rechazadas; se aplica la sustitución; se reservan las refacciones autorizadas (BR-TAL-006), sin salida; cada rechazo deja su recomendación; la orden cambia de estado; se publican los eventos.

Respuesta 201: `{ autorizacion, ordenEstado, totalAutorizado?, lineas: [ { lineaId, estado, autorizada, noRequerida, reservada, porSurtir } ], advertencias, version }`. `autorizacion` = `{ id, presupuestoId, presupuestoVersion, presupuestoHuella, resultado, autorizoNombre, medio, evidenciaArchivoId, observaciones, totalAutorizado?, corrigeId, motivoCorreccion, registroId, autorizadaEn, lineas: [ { lineaId, presupuestoLineaId, decision, cantidadAutorizada } ] }`. `totalAutorizado` solo viaja con `tal.importe.consultar`; en un rechazo vale 0.00 (nulo significa «sin permiso»). `GET` responde `{ elementos: [autorizacion] }`. `corrigeId` y `motivoCorreccion` (1 a 300 caracteres) corrigen una autorización previa.

Errores: 409 `tal.presupuesto.version_no_vigente` (`versionVigente`), 409 `tal.autorizacion.ya_registrada` (`autorizacion`); 422 `tal.presupuesto.vencido`, `BR-TAL-004` (cobertura, resultado, autorizó, medio, evidencia), `tal.archivo.no_valido`, `tal.autorizacion.linea_con_trabajo` (`lineas: [id]`), `tal.autorizacion.sin_lineas`. Advertencia `tal.diagnostico.cargo_no_configurado`.

Cálculo previo: `POST /api/v1/tal/ordenes/{id}/presupuestos/{version}/calcular` con `{ lineas: [id] }` → `{ version, lineas, moneda, preciosConImpuesto, subtotal, descuentoTotal, impuestos, total }`.

### Contrato (vigente desde IT-523): entregar una refacción al técnico — `POST /api/v1/tal/ordenes/{id}/lineas/{lineaId}/entregas`

```json
{ "entregaId": "e3…", "cantidad": 2, "tecnicoId": "t9…", "almacenId": null, "nota": null }
```

`almacenId` es opcional y solo confirma el de la línea. Validaciones: línea de refacción autorizada (BR-TAL-003); no pasa de lo pendiente (BR-TAL-008); técnico con asignación vigente; existencia suficiente.

Efectos: salida por consumo referida a `("tal.entrega_refaccion", ordenId, entregaId)`; reserva consumida; cantidad consumida de la línea actualizada.

Respuesta 201: `{ entregaId, movimientoId, autorizada, consumida, noRequerida, pendiente, reservada, porSurtir, estadoOrden, version }`.

Errores: 422 `BR-TAL-003`, `BR-TAL-008` (`pendiente`), `BR-TAL-009` (`devolvible`, en devoluciones), `BR-INV-006` (`disponible`), `tal.tecnico.no_asignado`, `tal.refaccion.almacen_distinto`, `tal.refaccion.nada_pendiente`, `tal.refaccion.no_requerida_excede` (`maximo`), `tal.devolucion.entrega_no_valida`, `tal.almacen.no_definido`; 409 `tal.entrega_refaccion.ya_registrada` (`entrega`); 428 `inv.negativo.autorizar`.

### Contrato (vigente desde IT-523 a IT-530): surtido, sustitución y actividades

- **Surtido (IT-523).** `GET /ordenes/{id}/lineas/{lineaId}/entregas` → `{ elementos: [ { id, ordenId, lineaId, sentido, cantidad, almacenId, tecnicoId, almacenistaId, movimientoId, entregaOriginalId, motivo, condicion, reponer, nota, creadoEn } ] }`. `POST /ordenes/{id}/solicitudes-surtido` (200) → `{ lineas: [ { lineaId, estado, autorizada, consumida, noRequerida, pendiente, reservada, porSurtir, solicitadaEn, solicitadaPor, nota } ], estadoOrden, version }`. `POST …/lineas/{lineaId}/ajustar-requerido` (200) → `{ linea, estadoOrden, version }`. `GET /surtido-pendiente` → página `{ datos: [...] }` con los campos de SPEC-TAL-003 §6.1 punto 4 (`unidad: { identificador, descripcion }`, `tecnicoResponsable: { id, nombre }`).
- **Sustitución (IT-528).** `POST /ordenes/{id}/lineas/{lineaId}/sustituir` (`tal.presupuesto.elaborar`) → 201 `{ sustitucionId, lineaOriginal: { lineaId, estado, autorizada, consumida, noRequerida, pendiente, reservada, porSurtir }, lineaNueva: { id, numero, estado, conceptoId, codigo, descripcion, cantidad, autorizada, presupuestoId, sustituyeAId, almacenId, precioAplicado?, importe? }, heredaAutorizacion, reservada, porSurtir, estadoOrden, version }`. `POST /ordenes/{id}/completar-reservas` (`tal.refaccion.solicitar`) → 200 `{ lineas: [{ lineaId, reservada, porSurtir }], estadoOrden, version }`. Errores: 422 `tal.sustitucion.mismo_concepto`, `BR-CAT-005`, `tal.sustitucion.excede_pendiente` (`lineaId`, `pendiente`), `ven.precio.sin_precio`; 409 `tal.sustitucion.ya_registrada` (`sustitucion`), 409 `tal.presupuesto.version_abierta` (`version`). `POST …/autorizaciones` puede responder 422 `tal.sustitucion.excede_pendiente`; su evento llena `lineasSustituidas`. El evento `tal.linea.sustituida` no lleva `precioAplicado` ni `importe`.
- **Actividades (IT-530).** `POST /ordenes/{id}/actividades` y las acciones `iniciar`, `pausar`, `terminar`, `cancelar` y `tramos/{tramoId}/corregir` devuelven `{ actividad, estadoOrden, version }`; actividad = `{ id, ordenId, lineaId, clase, descripcion, tecnico: { id, nombre }, estado, tiempoEstimadoMin, inicio, fin, minutosReales, tramoAbiertoDesde, observaciones, archivoIds, motivoCancelacion, tramos: [{ id, inicio, fin, motivoPausa, corregido, version }], version }`. `POST /ordenes/{id}/terminar-trabajo` → `{ lineas: [{ lineaId, estado }], estadoOrden, version }`; `POST /ordenes/{id}/lineas/{lineaId}/cancelar` → `{ lineaId, estado, motivoCancelacion, estadoOrden, version }`. `GET /mis-actividades?estado` acepta `pendiente`, `enCurso`, `pausada`, `terminada` o `cancelada`; otro valor (también `en_curso`) es 422 `core.datos_invalidos`. Errores: 409 `tal.actividad.ya_registrada`, `tal.actividad.transicion_invalida` (`estado`), `tal.tecnico.con_actividad_en_curso` (`actividadId`, `folio`, `descripcion`), `tal.asignacion.actividad_abierta` (`actividades`); 422 `tal.asignacion.requerida`, `tal.actividad.tramo_traslapado`, `tal.orden.trabajo_incompleto` (`detalle: [{ condicion, lineas, actividades }]`), `tal.linea.con_trabajo_hecho`. Crear trabajo o retrabajo exige además `tal.asignacion.administrar`.

### Contrato (construido en IT-538): cierre técnico — `POST /api/v1/tal/ordenes/{id}/cerrar`

```json
{ "cierreId": "c1…", "consumosNoCobrados": [{ "lineaId": "l5…", "cantidad": 1, "clasificacion": "cortesia", "motivo": "Atención al cliente" }], "totalEsperado": 0, "autorizacionId": null, "version": 14 }
```

Respuesta 200: `{ cierreId, estado: "listaEntrega", documento: { id, folio, total, saldoPorPagar } | null, anticiposAplicados, version }`. Repetir sobre una orden ya cerrada devuelve el cierre existente. Errores: 422 `BR-TAL-011`, `BR-TAL-021`, `ven.calculo.desactualizado`; 428 `tal.consumo_no_cobrado.autorizar`. Si no cumple:

```json
{
  "tipo": "regla-negocio",
  "codigo": "BR-TAL-011",
  "mensaje": "La orden no cumple las condiciones de cierre.",
  "detalle": [
    { "condicion": "reservas-vivas", "cumple": false },
    { "condicion": "actividades-abiertas", "cumple": false, "actividades": ["a4…"] }
  ]
}
```

## 7. Eventos publicados

Los eventos tienen el mismo sobre y un cuerpo por tipo.

**PCs hacia el central (IT-609).** `syn.pc.actualizada` v1 lo publica SYN al registrar, activar, renombrar, suspender, reactivar o revocar una PC: `{ id, empresaId, sucursalId, nombre, tipo, estado, clavePublica, activadaEn, version }` (solo la clave pública; nada del equipo). El central lo aplica en su `syn_dispositivo` por id y `version` (uno viejo o repetido no cambia nada; cuerpo de otra sucursal que su sobre: revisión como ajeno). La línea base de SYN (módulo `syn`, un bloque) lleva las PCs no pendientes. Las suspendidas o revocadas por una orden del central aún no publican (pendiente).

**Rechazos de PC hacia el central (IT-695).** `syn.pc.rechazada` v1 `{ dispositivoId, motivo: suspendida|revocada, primera, ultima, cuantas }`: los desafíos rechazados de una PC suspendida o revocada, sumados por PC, hora UTC y motivo (no cuentan como intento); sale una vez por hora CERRADA (tarea de la sucursal cada 5 min). El central lo guarda en `syn_pc_rechazo_recibido` (solo inserción, uno por id de evento; empresa y sucursal del sobre; PC de otra sucursal: revisión como ajeno; PC aún no recibida: espera).

**Salto de folios de una restauración (IT-1324, regla dura 11).** `syn.salto_folios.propuesto|firmado|usado|sustituido` v1: uno por cada cambio de `syn_salto_folios`, en la misma transacción que la cambió, con la foto de la fila `{ id, empresaId, sucursalId, enlaceId, epoca, series: [{ tipoDocumento, desde, hasta }], totalFolios, estado, solicitanteId|null, autorizacionId|null, firmadoEn|null, usadoEn|null, operador|null, motivoDelOperador|null, creadoEn, version }`. El central los da por aplicados sin guardar copia (sobre de otra sucursal: revisión como ajeno) y `aplicar-recuperacion` no los restaura.

**Accesos de PC hacia el central (IT-690).** `core.sesion.registrada` v1 `{ sesionId, sucursalId, dispositivoId, usuarioId|null, resultado: iniciada|cerrada|rechazada, motivo, ocurrio }` (`motivo` es nulo solo en `iniciada`; máximo 60 caracteres). Lo publica la sucursal en la misma transacción que escribe `core_sesion`: al iniciar sesión, en cada rechazo con sucursal y PC conocidas (incluidos los bloqueos) y en cada cierre. No se publican las renovaciones, los rechazos sin sucursal ni un cierre de una sesión que ya no estaba activa. Nunca lleva el nombre tecleado, IP, navegador ni tokens. El central lo guarda, sin republicar, en `core_acceso_de_sucursal` (solo inserción, llave = id del evento; sucursal del cuerpo distinta de la del sobre o de otra empresa: `OtraEmpresa`; sucursal que el central no tiene: `Falta`; repetido: sin efecto) y lo lee `GET /portal/pcs/{id}/historial`.

**Cambios de traspasos y solicitudes en red (IT-686, SPEC-SYN-002 §8.8).** Además de la existencia en red, el central baja a la otra sucursal, por `GET /syn/enlace/cambios`, un cambio del mismo tipo y versión que el evento recibido: `inv.traspaso.enviado` y `inv.traspaso.cerrado`, al destino; `inv.traspaso.recibido`, al origen; `inv.solicitud_red.registrada` y `.cancelada`, al origen; `inv.solicitud_red.rechazada`, al destino. Solo si esa sucursal tiene enlace no revocado y la copia del central quedó aplicada; un traspaso entre almacenes de una sola sucursal nunca baja. El `datos` del cambio es el cuerpo del evento más `sucursalEmisoraId`, la sucursal que lo publicó (los cuerpos de envío, recepción y cierre no la traen; la sucursal que aplica la necesita como emisor del sobre). La sucursal los aplica con los mismos casos de uso que usa el central para su copia (idempotentes); una referencia que aún no tiene (concepto, solicitud o traspaso) es `Falta`: el flujo se detiene y se reintenta, no se salta. **Pendiente (decisión del negocio, no resuelta):** tras revocar y rehabilitar un enlace, los cambios de traspaso del intervalo no se registran (D2) y puede llegar un `cancelada` o `cerrado` sin su `registrada` o `enviado`: la sucursal responde `Falta` siempre y detiene el flujo (también existencia y terceros); hace falta definir si la sucursal vuelve a pedir el traspaso o se documenta la intervención.

**Reglas de todo evento** (DEC-139; SPEC-SYN-002 §7.3)
- **En qué transacción:** siempre en la de la operación que produce el hecho, la abra quien la abra. El módulo lo publica en cuanto guardó sus filas; la operación los acumula y los escribe, en ese orden, justo antes de confirmar. Si la operación se revierte, no hay evento. Una repetición idempotente no publica nada.
- **Un solo `operacionId`** para todos los eventos de la transacción. Lo pone la operación, no el módulo.
- **Evento completo:** lleva todas las filas que el hecho insertó o cambió, con sus valores de copia. Quien lo recibe no consulta nada más.
- **Cada fila nueva o versión nueva viaja en un evento, y solo en uno.** El cuerpo es la foto de la fila al publicarlo.
- **Quién y desde dónde** van en el sobre (`usuarioId`, `dispositivoId`): equivalen a `creado_por` y `dispositivo_id`. `creadoEn` va en el cuerpo y es el valor guardado en la fila.
- **Folios:** `folio` es el texto que se imprime; `folioSerie` y `folioNumero` son las columnas guardadas. `folioSerie` es el **prefijo asignado** (`FolioAsignado.Prefijo`, por ejemplo `S1V-`), no el tipo de documento (`ven.venta`): así el folio no cambia si después se edita la serie.
- **Formatos:** importes con dos decimales, costos, precios y cantidades con cuatro, enumerados en camelCase, fechas y horas en tiempo universal, y las fechas sin hora (`vence`, `vigenteHasta`) como `AAAA-MM-DD`. Un dato opcional sin valor viaja en `null`, no se omite.
- **El costo sí viaja** en el evento. El permiso `cat.costo.consultar` protege las respuestas HTTP, y ningún evento se expone por HTTP.
- **Nunca** llevan contraseñas, tokens, llaves ni números de tarjeta.

```json
{
  "id": "f00d…",
  "tipo": "ven.documento.confirmado",
  "version": 1,
  "organizacionId": "…", "empresaId": "…", "sucursalId": "…",
  "dispositivoId": "…", "usuarioId": "…",
  "operacionId": "…",
  "ocurrio": "2026-12-15T16:32:07.123Z",
  "secuencia": 48213,
  "datos": { }
}
```

Tipos de E1 y E2: `ter.tercero.creado|actualizado`, `ter.unidad.propietario_cambiado`, `cat.concepto.creado|actualizado`, `cat.precio.cambiado`, `inv.movimiento.registrado`, `inv.reserva.creada|consumida|liberada`, `inv.saldo.bajo_minimo`, `inv.conteo.cerrado|autorizado`, `inv.ajuste.autorizado`, `inv.traspaso.enviado|recibido|cerrado`, `inv.almacen.registrado|actualizado`, `inv.ubicacion.registrada|actualizada`, `inv.producto_almacen.actualizado`, `inv.saldo.recalculado`, `com.compra.registrada|actualizada|cancelada|cerrada`, `com.recepcion.registrada|corregida`, `com.devolucion.registrada`, `ven.cotizacion.creada|actualizada|convertida|vencida|perdida`, `ven.documento.confirmado|saldo_actualizado|pagado|cancelado`, `ven.devolucion.registrada`, `ven.anticipo.recibido|aplicado|regresado|devuelto`, `pos.caja.registrada|actualizada`, `pos.turno.abierto|cerrado|reabierto`, `pos.movimiento.registrado`, `pos.arqueo.registrado`, `pos.pago.registrado|devuelto`, `fin.linea_credito.actualizada`, `fin.documento_cobrar.registrado`, `fin.aplicacion.registrada`, `fin.saldo_favor.movido`, `fin.abono.registrado|revertido`, `fin.credito.bloqueado`, `core.autorizacion.resuelta`, `core.aviso.publicado` (versión 1: `avisoId, tipo, titulo, mensaje, severidad, usuarioId, rolId, enlaceTipo, enlaceId, claveUnica, venceEn, creadoEn`; IT-418), `fis.comprobante.timbrado|cancelado`, `tal.orden.abierta|presupuestada|autorizada|rechazada|terminada|entregada|cancelada`, `tal.recomendacion.registrada`.

**Lotes de conteos y ajustes grandes (IT-876, DEC-318, Q-011).** Si el evento de un conteo o de un ajuste (`inv.conteo.cerrado|autorizado|cancelado`, `inv.ajuste.solicitado|autorizado|rechazado`) pasa del tope de 1 MiB o de 5,000 filas, sale en lotes dentro de la misma transacción del hecho: el evento principal (su propio tipo) con la cabecera y las primeras líneas (`lineas` y `filas` solo de ese lote) y, después, un evento complementario por lote de tipo `inv.conteo.cerrado.lote|autorizado.lote|cancelado.lote` e `inv.ajuste.solicitado.lote|autorizado.lote|rechazado.lote`: `{ conteoId|ajusteId, version, lote, lotes, lineasTotales, lineas: [{ lineaId, conceptoId }], filas: { inv_conteo_linea|inv_ajuste_linea: [...] } }`. Todos llevan `lote` (1 a N), `lotes` (N) y `lineasTotales`; hasta 1,500 líneas y unos 700 KiB por lote, con el tope por lote. El central aplica cada línea por su identificador (un lote repetido no duplica; uno que llega antes que el principal espera; uno de una versión anterior del documento no cambia nada). El hecho está completo cuando las líneas del central alcanzan `lineasTotales`; mientras tanto el documento no se restaura. Una sola línea que no cabe lanza `inv.evento.filas_excede_el_tope`. Un evento sin lotes no lleva `lote`, `lotes` ni `lineasTotales`.

**`inv.saldo.recalculado` (H-40, IT-371).** Uno por saldo cambiado: `{ saldoId, conceptoId, almacenId, antes: { existencia, reservado, enTransito }, despues: { existencia, reservado, enTransito }, ultimoMovimientoId, motivo, recalculadoEn }`, cantidades con cuatro decimales. No es un movimiento.

**Taller (declarados en IT-388, publicados por la iteración que los usa; SC-024).** `EventosDeTaller` declara los `tal.*` de la lista anterior y los de este párrafo, que coinciden con SPEC-TAL-001 a 004 §6.1 (revisado en IT-388). Además de los `tal.*` de la lista anterior, SPEC-TAL-001 a 004 definen: `tal.orden.actualizada`, `tal.cita.guardada`, `tal.hallazgo.guardado`, `tal.presupuesto.descartado`, `tal.tecnico.registrado|actualizado`, `tal.bahia.registrada|actualizada`, `tal.asignacion.registrada|cerrada`, `tal.refaccion.entregada|devuelta`, `tal.surtido.actualizado`, `tal.linea.sustituida`, `tal.actividad.registrada|actualizada`, `tal.calidad.registrada`, `tal.cobro_complementario.generado`, `tal.consumo.clasificado` y `tal.garantia.otorgada`. **No viajan:** los borradores de recepción (`tal_recepcion_borrador`) ni los borradores de presupuesto, cuyas líneas viajan completas al enviar; es excepción a «cada versión viaja». Las listas de verificación y los campos obligatorios se distribuyen con la configuración de empresa (V1). Cuerpos: §6.1 de cada especificación.

Cuerpos de los eventos de dinero y de documentos: en `§5.1` de SPEC-VEN-001 a 003, SPEC-POS-001, SPEC-FIN-001 y SPEC-COM-001. No tienen evento la venta en espera, las reglas de descuento ni los productos por proveedor: los dos últimos son datos de la empresa, que con el central viajan como versión (SPEC-SYN-002 §5).

## 8. Reportes

`GET /api/v1/rep` lista los reportes y `GET /api/v1/rep/{reporte}?…filtros` devuelve datos paginados (construido; ver §10). `?formato=xlsx|pdf` devuelve el archivo o, si es pesado, 202 con `{ exportacionId, estado }` y `Location: /api/v1/rep/exportaciones/{id}`; el estado y el archivo se consultan en `/rep/exportaciones` (§10), solo por quien la pidió. Descargar antes de que esté lista es 409 `rep.exportacion.no_lista`; caducada, 410 `rep.exportacion.caducada`. Cada reporte exige su permiso; las columnas de costo y margen se omiten sin `cat.costo.consultar`.

## 9. Documentación viva

En la construcción, cada módulo publica su descripción OpenAPI generada desde el código; las pruebas de contrato verifican que coincida con las especificaciones aprobadas. Este catálogo queda como índice.

## 10. Rutas registradas en el código

Lista generada de los `Map(Get|Post|Put|Delete)` de `src/backend/Modulos/*/*.Api` el 2026-12-03 (`main` en `2d184c6`) y comparada de nuevo el 2026-12-04 (`f8b90896`, IT-188; comparación por texto de método, ruta, permiso declarado e idempotencia, sin ejecutar): **296 rutas**, sin contar CRM ni FIS (IT-371 agrega después tres de INV: 299). IT-564 (2026-12-12, `main` en `b374b894`) agrega las que faltaban de CORE, SYN, INV, COM, FIN, CRM y TAL; el total vigente es la suma de las secciones. Es la fuente de verdad de lo construido; las tablas de §2 a §6 describen el contrato y, si difieren, manda el código en lo construido y la diferencia se reporta, no se corrige aquí. Ruta completa: `/api/v1/{módulo}` + la ruta. **Permiso**: el que la ruta exige con `ConPermiso`; «sesión» es `ConSesion` (cualquier sesión válida; el caso de uso puede pedir más, como se indica); «sin sesión» es `SinSesion`. **Idem.**: la ruta acepta `Idempotency-Key` (`Idempotente()`).

**Cuenta de rutas (IT-982).** La cifra vigente es **534**: la suma de `Rutas:` en `Pruebas/Arquitectura/Cuentas/CuentasDe*.cs` (14 módulos; SYN cuenta 13). La suma de los encabezados de abajo es 550; la diferencia de 16 son las 14 rutas del enlace y las 2 de emergencia, que solo mapea el central (`CuentasDeSincronizacion.cs` las excluye). El 533 del reporte de IT-956 no sale de los archivos: la suma es 534.

### CORE — `/api/v1/core` (69 rutas)

| Método | Ruta | Permiso | Idem. |
|---|---|---|---|
| GET | `/salud` | sin sesión | No |
| GET | `/organizacion` | `core.sucursal.administrar` | No |
| GET | `/empresas` | `core.sucursal.administrar` | No |
| GET | `/empresas/{id}` | `core.sucursal.administrar` | No |
| POST | `/empresas` | `core.sucursal.administrar` | No |
| PUT | `/empresas/{id}` | `core.sucursal.administrar` | No |
| GET | `/sucursales` | `core.sucursal.administrar` | No |
| GET | `/sucursales/{id}` | `core.sucursal.administrar` | No |
| POST | `/sucursales` | `core.sucursal.administrar` | No |
| PUT | `/sucursales/{id}` | `core.sucursal.administrar` | No |
| POST | `/sucursales/{id}/suspender` | `core.sucursal.administrar` | No |
| POST | `/sucursales/{id}/reactivar` | `core.sucursal.administrar` | No |
| POST | `/sucursales/{id}/baja` | `core.sucursal.administrar` | No |
| GET | `/roles` | `core.rol.administrar` | No |
| GET | `/roles/{id}` | `core.rol.administrar` | No |
| POST | `/roles` | `core.rol.administrar` | No |
| PUT | `/roles/{id}` | `core.rol.administrar` | No |
| POST | `/roles/{id}/copiar` | `core.rol.administrar` | No |
| GET | `/permisos` | `core.rol.administrar` | No |
| POST | `/sesiones` | sin sesión | No |
| POST | `/sesiones/renovar` | sin sesión | No |
| DELETE | `/sesiones` | sesión | No |
| GET | `/sesiones/permisos` | sesión | No |
| POST | `/sesiones/verificar` | sesión | No |
| POST | `/sesiones/contrasena` | sesión | No |
| GET | `/usuarios` | `core.usuario.administrar` | No |
| GET | `/usuarios/{id}` | `core.usuario.administrar` | No |
| POST | `/usuarios` | `core.usuario.administrar` | No |
| PUT | `/usuarios/{id}` | `core.usuario.administrar` | No |
| POST | `/usuarios/{id}/bloquear` | `core.usuario.administrar` | No |
| POST | `/usuarios/{id}/desbloquear` | `core.usuario.administrar` | No |
| POST | `/usuarios/{id}/desactivar` | `core.usuario.administrar` | No |
| POST | `/usuarios/{id}/restablecer-contrasena` | `core.usuario.administrar` | No |
| POST | `/usuarios/{id}/reactivar` | `core.usuario.administrar` | No |
| GET | `/usuarios/{id}/accesos` | `core.usuario.administrar` | No |
| GET | `/usuarios/{id}/asignaciones` | `core.usuario.administrar` | No |
| POST | `/usuarios/{id}/asignaciones` | `core.usuario.administrar` | No |
| DELETE | `/usuarios/{id}/asignaciones/{asignacionId}` | `core.usuario.administrar` | No |
| GET | `/autorizaciones` | sesión; el permiso es el de la acción que se autoriza | No |
| GET | `/autorizaciones/{id}` | sesión; el permiso es el de la acción que se autoriza | No |
| POST | `/autorizaciones/{id}/aprobar` | sesión; el permiso es el de la acción que se autoriza | No |
| POST | `/autorizaciones/{id}/rechazar` | sesión; el permiso es el de la acción que se autoriza | No |
| GET | `/bitacora` | `core.bitacora.consultar` | No |
| GET | `/parametros` | `core.parametro.editar` | No |
| PUT | `/parametros/{codigo}` | `core.parametro.editar` | Sí |
| GET | `/parametros/{codigo}/opciones` | `core.parametro.editar` | No |
| GET | `/tipos-de-motivo` | sesión | No |
| GET | `/catalogos/{nombre}` | sesión | No |
| POST | `/catalogos/{nombre}` | `core.parametro.editar` | Sí |
| PUT | `/catalogos/{nombre}/{id}` | `core.parametro.editar` | Sí |
| GET | `/series` | `core.folio.administrar` | No |
| POST | `/series` | `core.folio.administrar` | Sí |
| PUT | `/series/{id}` | `core.folio.administrar` | Sí |
| GET | `/modulos` | `core.modulo.habilitar` | No |
| POST | `/modulos/{codigo}/habilitar` | `core.modulo.habilitar` | Sí |
| POST | `/modulos/{codigo}/deshabilitar` | `core.modulo.habilitar` | Sí |
| POST | `/archivos` | sesión | No |
| GET | `/archivos/{id}` | sesión | No |
| GET | `/archivos` | sesión | No |
| GET | `/respaldos/estado` | `core.respaldo.consultar` | No |
| GET | `/avisos` | sesión | No |
| GET | `/avisos/resumen` | sesión | No |
| POST | `/avisos/{id}/leer` | sesión | Sí |
| POST | `/avisos/leer-todos` | sesión | Sí |
| GET | `/sesiones/contexto` | sesión (también con cambio de contraseña pendiente) | No |
| GET | `/instalacion` | sesión | No |
| GET | `/licencia` | `core.parametro.editar` | No |
| POST | `/licencia` | `core.modulo.habilitar` | No |
| POST | `/licencia/comprobar` | `core.modulo.habilitar` | No |

`GET /usuarios/{id}/accesos` (IT-357) se agregó en IT-374; no entra en el total de 296 de arriba.

### SYN — `/api/v1/syn` (29 rutas: 13 de la sucursal, 14 del enlace y 2 de la emergencia en el central)

| Método | Ruta | Permiso | Idem. |
|---|---|---|---|
| POST | `/activacion` | sin sesión | No |
| POST | `/desafios` | sin sesión | No |
| GET | `/estado` | sesión | No |
| GET | `/dispositivos` | `syn.dispositivo.administrar` | No |
| POST | `/dispositivos` | `syn.dispositivo.administrar` | No |
| GET | `/dispositivos/{id}` | `syn.dispositivo.administrar` | No |
| POST | `/dispositivos/{id}/codigo` | `syn.dispositivo.administrar` | No |
| POST | `/dispositivos/{id}/suspender` | `syn.dispositivo.administrar` | No |
| POST | `/dispositivos/{id}/reactivar` | `syn.dispositivo.administrar` | No |
| POST | `/dispositivos/{id}/revocar` | `syn.dispositivo.administrar` | No |
| POST | `/enlace/alta` | código de enlace | No |
| POST | `/enlace/desafios` | sin sesión | No |
| POST | `/enlace/accesos` | desafío firmado | No |
| POST | `/enlace/eventos` | token del enlace (`Bearer`) | No |
| POST | `/enlace/latido` | token del enlace (`Bearer`) | No |
| POST | `/enlace/linea-base` | token del enlace (`Bearer`) | No |
| PUT | `/enlace/linea-base/{id}/partes/{n}` | token del enlace (`Bearer`) | No |
| POST | `/enlace/linea-base/{id}/cerrar` | token del enlace (`Bearer`) | No |
| POST | `/enlace/conciliaciones` | token del enlace (`Bearer`) | No |
| GET | `/enlace/versiones/{ambito}/{numero}` | token del enlace (`Bearer`) | No |
| GET | `/enlace/versiones/{ambito}/{numero}/partes/{n}` | token del enlace (`Bearer`) | No |
| GET | `/versiones/en-espera` | `syn.version.confirmar` | No |
| POST | `/versiones/{ambito}/{numero}/confirmar` | `syn.version.confirmar` | Sí |
| POST | `/versiones/{ambito}/{numero}/rechazar` | `syn.version.confirmar` | Sí |
| GET | `/saltos-de-folios` | `syn.salto_folios.solicitar` | No |
| POST | `/saltos-de-folios/{id}/firma` | `syn.salto_folios.solicitar` | Sí |
| GET | `/enlace/cambios` | token del enlace (`Bearer`) | No |
| GET | `/enlace/recuperacion` | token del enlace (`Bearer`) | No |
| POST | `/enlace/ordenes/{id}/resultado` | token del enlace (`Bearer`) | No |
| POST | `/emergencia/sesion/desafio` | sin sesión (solo en el central, IT-650) | No |
| POST | `/emergencia/sesion` | sin sesión (solo en el central, IT-650) | No |

Las rutas `/enlace/*` solo las mapea el central (`Anfitrion.Central`, `RutasDelEnlace.cs`); contrato en §2.

### TER — `/api/v1/ter` (38 rutas)

| Método | Ruta | Permiso | Idem. |
|---|---|---|---|
| GET | `/terceros` | `ter.tercero.consultar` | No |
| GET | `/terceros/{id}` | `ter.tercero.consultar` | No |
| POST | `/terceros` | `ter.tercero.crear` | Sí |
| PUT | `/terceros/{id}` | `ter.tercero.editar` | Sí |
| POST | `/terceros/{id}/roles` | sesión; el caso de uso pide `ter.tercero.editar` (o `ter.tercero.crear` si el rol es `cliente`). **DISCREPANCIA D1 (IT-982):** la ruta no tiene `ConPermiso` (`ConSesion`); la columna decía permiso de ruta | Sí |
| DELETE | `/terceros/{id}/roles/{rol}` | `ter.tercero.editar` | Sí |
| POST | `/terceros/{id}/inactivar` | `ter.tercero.inactivar` | Sí |
| POST | `/terceros/{id}/reactivar` | `ter.tercero.inactivar` | Sí |
| POST | `/terceros/{id}/bloquear` | `ter.tercero.bloquear` | Sí |
| POST | `/terceros/buscar-duplicados` | `ter.tercero.crear` | No |
| GET | `/terceros/{id}/duplicados` | `ter.tercero.crear` | No |
| GET | `/terceros/{id}/condiciones` | `ter.tercero.condiciones` | No |
| PUT | `/terceros/{id}/condiciones` | `ter.tercero.condiciones` | Sí |
| GET | `/terceros/{id}/historial` | `ter.tercero.consultar` | No |
| GET | `/clasificaciones` | `ter.tercero.consultar` | No |
| POST | `/clasificaciones` | `ter.tercero.editar` | Sí |
| PUT | `/clasificaciones/{id}` | `ter.tercero.editar` | Sí |
| GET | `/terceros/{id}/contactos` | `ter.tercero.consultar` | No |
| POST | `/terceros/{id}/contactos` | `ter.tercero.editar_contacto` o `ter.tercero.editar` | Sí |
| PUT | `/terceros/{id}/contactos/{contactoId}` | `ter.tercero.editar_contacto` o `ter.tercero.editar` | Sí |
| DELETE | `/terceros/{id}/contactos/{contactoId}` | `ter.tercero.editar_contacto` o `ter.tercero.editar` | Sí |
| GET | `/terceros/{id}/direcciones` | `ter.tercero.consultar` | No |
| POST | `/terceros/{id}/direcciones` | `ter.tercero.editar_contacto` o `ter.tercero.editar` | Sí |
| PUT | `/terceros/{id}/direcciones/{direccionId}` | `ter.tercero.editar_contacto` o `ter.tercero.editar` | Sí |
| DELETE | `/terceros/{id}/direcciones/{direccionId}` | `ter.tercero.editar_contacto` o `ter.tercero.editar` | Sí |
| GET | `/unidades` | `ter.tercero.consultar` | No |
| GET | `/unidades/{id}` | `ter.tercero.consultar` | No |
| GET | `/unidades/{id}/propietarios` | `ter.tercero.consultar` | No |
| POST | `/unidades` | `ter.unidad.administrar` | Sí |
| PUT | `/unidades/{id}` | `ter.unidad.administrar` | Sí |
| POST | `/unidades/{id}/cambiar-propietario` | `ter.unidad.administrar` | Sí |
| GET | `/tipos-unidad` | `ter.tercero.consultar` | No |
| POST | `/tipos-unidad` | `ter.unidad.administrar` | Sí |
| PUT | `/tipos-unidad/{id}` | `ter.unidad.administrar` | Sí |
| POST | `/importaciones` | `ter.tercero.importar` | Sí |
| GET | `/importaciones/plantilla` | `ter.tercero.importar` | No |
| GET | `/importaciones` | `ter.tercero.importar` | No |
| GET | `/importaciones/{id}` | `ter.tercero.importar` | No |

Importación (IT-200, agregada en IT-229 contra `742dacf6`; no entra en el total de 296 de arriba): `simular` es obligatorio; aplicar exige la `huella` de una simulación de la empresa. `errores`, `advertencias` y `totalErrores` no viajan en la lista; `huella` sale en las cargas de simulación. El `POST` trae hasta 100 errores y 100 advertencias; `GET /{id}` pagina ambas y responde mientras el `POST` de aplicar sigue abierto (404 mientras aún valida). `ter.tercero.crear`, `.editar` y `.condiciones` los comprueba el caso de uso (SPEC-TER-001 §14.3).

### CAT — `/api/v1/cat` (47 rutas)

| Método | Ruta | Permiso | Idem. |
|---|---|---|---|
| GET | `/categorias` | `cat.producto.consultar` | No |
| GET | `/categorias/{id}` | `cat.producto.consultar` | No |
| POST | `/categorias` | `cat.producto.administrar` | Sí |
| PUT | `/categorias/{id}` | `cat.producto.administrar` | Sí |
| GET | `/marcas` | `cat.producto.consultar` | No |
| GET | `/marcas/{id}` | `cat.producto.consultar` | No |
| POST | `/marcas` | `cat.producto.administrar` | Sí |
| PUT | `/marcas/{id}` | `cat.producto.administrar` | Sí |
| GET | `/unidades` | `cat.producto.consultar` | No |
| GET | `/unidades/{id}` | `cat.producto.consultar` | No |
| POST | `/unidades` | `cat.producto.administrar` | Sí |
| PUT | `/unidades/{id}` | `cat.producto.administrar` | Sí |
| GET | `/impuestos` | `cat.producto.consultar` | No |
| GET | `/impuestos/{id}` | `cat.producto.consultar` | No |
| POST | `/impuestos` | `cat.producto.administrar` | Sí |
| PUT | `/impuestos/{id}` | `cat.producto.administrar` | Sí |
| GET | `/conceptos` | `cat.producto.consultar` | No |
| GET | `/conceptos/{id}` | `cat.producto.consultar` | No |
| POST | `/conceptos` | `cat.producto.administrar` | Sí |
| POST | `/conceptos/alta-urgente` | `cat.producto.alta_urgente` | Sí |
| PUT | `/conceptos/{id}` | `cat.producto.administrar` | Sí |
| POST | `/conceptos/{id}/desactivar` | `cat.producto.administrar` | Sí |
| POST | `/conceptos/{id}/reactivar` | `cat.producto.administrar` | Sí |
| GET | `/conceptos/{id}/historial` | `cat.producto.consultar` | No |
| GET | `/conceptos/{id}/equivalencias` | `cat.producto.consultar` | No |
| POST | `/conceptos/{id}/equivalencias` | `cat.producto.administrar` | Sí |
| PUT | `/conceptos/{id}/equivalencias/{equivalenciaId}` | `cat.producto.administrar` | Sí |
| GET | `/margenes-minimos` | `cat.costo.consultar` | No |
| PUT | `/margenes-minimos` | `cat.costo.consultar` y `cat.precio.administrar` (empresa) | Sí |
| POST | `/importaciones` | `cat.producto.administrar` | Sí |
| GET | `/importaciones/plantilla` | `cat.producto.administrar` | No |
| GET | `/importaciones` | `cat.producto.administrar` | No |
| GET | `/importaciones/{id}` | `cat.producto.administrar` | No |
| GET | `/listas-precio` | `cat.precio.consultar` | No |
| GET | `/listas-precio/{id}` | `cat.precio.consultar` | No |
| POST | `/listas-precio` | `cat.precio.administrar` | Sí |
| PUT | `/listas-precio/{id}` | `cat.precio.administrar` | Sí |
| GET | `/precios` | `cat.precio.consultar` | No |
| POST | `/precios` | `cat.precio.administrar` | Sí |
| POST | `/precios/cambio-masivo` | `cat.precio.administrar` | Sí |
| POST | `/precios/{id}/cancelar` | `cat.precio.administrar` | Sí |
| GET | `/politicas-precio-sucursal` | `cat.precio.administrar` | No |
| PUT | `/politicas-precio-sucursal` | `cat.precio.administrar` | Sí |
| GET | `/precios-sucursal` | `cat.precio.consultar` | No |
| POST | `/precios-sucursal` | `cat.precio_sucursal.administrar` | Sí |
| POST | `/precios-sucursal/{id}/cancelar` | `cat.precio_sucursal.administrar` | Sí |
| GET | `/precios-sucursal/fuera-de-politica` | `cat.precio_sucursal.administrar` | No |

### AUT — `/api/v1/aut` (29 rutas)

| Método | Ruta | Permiso | Idem. |
|---|---|---|---|
| GET | `/aplicaciones` | `aut.compatibilidad.revisar` | No |
| GET | `/aplicaciones/{id}` | `aut.compatibilidad.revisar` | No |
| POST | `/aplicaciones` | `aut.compatibilidad.revisar` | Sí |
| PUT | `/aplicaciones/{id}` | `aut.compatibilidad.revisar` | Sí |
| POST | `/aplicaciones/{id}/revisar` | `aut.compatibilidad.revisar` | Sí |
| GET | `/busqueda` | `cat.producto.consultar` | No |
| GET | `/configuraciones/{id}/partes` | `cat.producto.consultar` | No |
| GET | `/partes/{conceptoId}/ficha` | `cat.producto.consultar` | No |
| GET | `/vehiculos/marcas` | `cat.producto.consultar` | No |
| GET | `/vehiculos/modelos` | `cat.producto.consultar` | No |
| GET | `/vehiculos/configuraciones` | `cat.producto.consultar` | No |
| GET | `/tipos-parte` | `cat.producto.consultar` | No |
| GET | `/partes-referencia` | `cat.producto.consultar` | No |
| GET | `/referencias-cruzadas` | `aut.compatibilidad.revisar` | No |
| POST | `/referencias-cruzadas` | `aut.compatibilidad.revisar` | Sí |
| PUT | `/referencias-cruzadas/{id}` | `aut.compatibilidad.revisar` | Sí |
| GET | `/vinculos` | `aut.compatibilidad.revisar` | No |
| POST | `/vinculos` | `aut.compatibilidad.revisar` | Sí |
| PUT | `/vinculos/{id}` | `aut.compatibilidad.revisar` | Sí |
| GET | `/numeros-alternos` | `aut.compatibilidad.revisar` | No |
| POST | `/numeros-alternos` | `aut.compatibilidad.revisar` | Sí |
| PUT | `/numeros-alternos/{id}` | `aut.compatibilidad.revisar` | Sí |
| GET | `/unidades/{unidadId}/vehiculo` | `ter.unidad.administrar` | No |
| PUT | `/unidades/{unidadId}/vehiculo` | `ter.unidad.administrar` | Sí |
| POST | `/versiones` | `aut.catalogo.importar` | Sí |
| GET | `/versiones` | `aut.catalogo.importar` | No |
| GET | `/versiones/{id}` | `aut.catalogo.importar` | No |
| POST | `/versiones/{id}/activar` | `aut.catalogo.importar` | Sí |
| POST | `/versiones/{id}/descartar` | `aut.catalogo.importar` | Sí |

### INV — `/api/v1/inv` (54 rutas)

| Método | Ruta | Permiso | Idem. |
|---|---|---|---|
| GET | `/almacenes` | `inv.existencia.consultar` | No |
| GET | `/almacenes/{id}` | `inv.existencia.consultar` | No |
| POST | `/almacenes` | sesión; el caso de uso pide `core.sucursal.administrar` | Sí |
| PUT | `/almacenes/{id}` | sesión; el caso de uso pide `core.sucursal.administrar` | Sí |
| GET | `/ubicaciones` | `inv.existencia.consultar` | No |
| POST | `/ubicaciones` | sesión; el caso de uso pide `core.sucursal.administrar` | Sí |
| PUT | `/ubicaciones/{id}` | sesión; el caso de uso pide `core.sucursal.administrar` | Sí |
| POST | `/aperturas` | `inv.movimiento.registrar` | Sí |
| GET | `/aperturas/plantilla` | `inv.movimiento.registrar` | No |
| GET | `/conteos` | sesión; el caso de uso pide `inv.conteo.ejecutar` o `inv.ajuste.autorizar` | No |
| GET | `/conteos/{id}` | sesión; el caso de uso pide `inv.conteo.ejecutar` o `inv.ajuste.autorizar` | No |
| POST | `/conteos` | `inv.conteo.ejecutar` | Sí |
| POST | `/conteos/{id}/capturar` | `inv.conteo.ejecutar` | Sí |
| POST | `/conteos/{id}/cerrar` | `inv.conteo.ejecutar` | Sí |
| POST | `/conteos/{id}/cancelar` | `inv.conteo.ejecutar` | Sí |
| POST | `/conteos/{id}/autorizar` | `inv.ajuste.autorizar` | Sí |
| GET | `/ajustes` | sesión; el caso de uso pide `inv.ajuste.autorizar` o `inv.ajuste.solicitar` | No |
| GET | `/ajustes/{id}` | sesión; el caso de uso pide `inv.ajuste.autorizar` o `inv.ajuste.solicitar` | No |
| POST | `/ajustes` | `inv.ajuste.solicitar` | Sí |
| POST | `/ajustes/{id}/autorizar` | `inv.ajuste.autorizar` | Sí |
| POST | `/ajustes/{id}/rechazar` | `inv.ajuste.autorizar` | Sí |
| GET | `/saldos` | `inv.existencia.consultar` | No |
| GET | `/movimientos` | `inv.existencia.consultar` | No |
| GET | `/movimientos/{id}` | `inv.existencia.consultar` | No |
| POST | `/movimientos` | `inv.movimiento.registrar` | Sí |
| GET | `/reservas` | `inv.existencia.consultar` | No |
| GET | `/reservas/{id}` | `inv.existencia.consultar` | No |
| POST | `/reservas/{id}/liberar` | `inv.reserva.liberar` | Sí |
| GET | `/negativos` | `inv.existencia.consultar` | No |
| GET | `/valuacion` | sesión | No |
| GET | `/verificaciones/ultima` | `inv.existencia.consultar` | No |
| POST | `/verificaciones` | `inv.saldo.recalcular` | Sí |
| POST | `/verificaciones/recalcular` | `inv.saldo.recalcular` | Sí |
| GET | `/traspasos` | sesión; el caso de uso pide `inv.traspaso.solicitar`, `.autorizar` o `.recibir` | No |
| GET | `/traspasos/{id}` | sesión; el caso de uso pide `inv.traspaso.solicitar`, `.autorizar` o `.recibir` | No |
| POST | `/traspasos` | `inv.traspaso.solicitar` | Sí |
| POST | `/traspasos/{id}/autorizar` | `inv.traspaso.autorizar` | Sí |
| POST | `/traspasos/{id}/rechazar` | `inv.traspaso.autorizar` | Sí |
| POST | `/traspasos/{id}/enviar` | `inv.traspaso.solicitar` | Sí |
| POST | `/traspasos/{id}/recibir` | `inv.traspaso.recibir` | Sí |
| POST | `/traspasos/{id}/cerrar` | `inv.traspaso.recibir` | Sí |
| GET | `/productos-almacen` | `inv.movimiento.registrar` | No |
| PUT | `/productos-almacen` | `inv.movimiento.registrar` | Sí |
| GET | `/resurtido` | `inv.existencia.consultar` | No |
| GET | `/sin-movimiento` | `inv.existencia.consultar` | No |
| GET | `/existencia-red` | `inv.existencia.consultar` | No |
| GET | `/sucursales-red` | sesión; el caso de uso pide `inv.traspaso.solicitar` o `.autorizar` | No |
| GET | `/traspasos-entrantes` | `inv.traspaso.recibir` | No |
| GET | `/traspasos-entrantes/{id}` | `inv.traspaso.recibir` | No |
| POST | `/traspasos-entrantes/{id}/recibir` | `inv.traspaso.recibir` | Sí |
| GET | `/solicitudes-red` | sesión; el caso de uso pide `inv.traspaso.solicitar`, `.autorizar` o `.recibir` | No |
| POST | `/solicitudes-red` | `inv.traspaso.solicitar` | Sí |
| POST | `/solicitudes-red/{id}/cancelar` | `inv.traspaso.solicitar` | Sí |
| POST | `/solicitudes-red/{id}/rechazar` | `inv.traspaso.autorizar` | Sí |

### COM — `/api/v1/com` (43 rutas)

| Método | Ruta | Permiso | Idem. |
|---|---|---|---|
| GET | `/productos-proveedor` | `com.compra.registrar` | No |
| GET | `/productos-proveedor/{id}` | `com.compra.registrar` | No |
| POST | `/productos-proveedor` | `com.compra.registrar` | Sí |
| PUT | `/productos-proveedor/{id}` | `com.compra.registrar` | Sí |
| GET | `/compras` | sesión; el caso de uso pide `com.compra.registrar` o `com.recepcion.registrar` | No |
| GET | `/compras/{id}` | sesión; el caso de uso pide `com.compra.registrar` o `com.recepcion.registrar` | No |
| POST | `/compras` | `com.compra.registrar` | Sí |
| PUT | `/compras/{id}` | `com.compra.registrar` | Sí |
| POST | `/compras/{id}/cancelar` | `com.compra.registrar` | Sí |
| POST | `/compras/{id}/cerrar` | `com.compra.registrar` | Sí |
| POST | `/compras/{id}/recepciones` | `com.recepcion.registrar` | Sí |
| GET | `/compras/{id}/recepciones` | `com.recepcion.registrar` | No |
| GET | `/recepciones/{id}` | `com.recepcion.registrar` | No |
| POST | `/recepciones/{id}/corregir` | `com.recepcion.registrar` | Sí |
| POST | `/devoluciones` | `com.devolucion.registrar` | Sí |
| GET | `/devoluciones` | `com.devolucion.registrar` | No |
| GET | `/devoluciones/{id}` | `com.devolucion.registrar` | No |
| GET | `/costos-historial` | sesión; el caso de uso pide `cat.costo.consultar` | No |
| GET | `/sugerencia-compra` | `com.compra.registrar` | No |
| GET | `/cotizaciones-proveedor` | `com.compra.registrar` | No |
| GET | `/cotizaciones-proveedor/comparacion` | `com.compra.registrar` | No |
| GET | `/cotizaciones-proveedor/{id}` | `com.compra.registrar` | No |
| POST | `/cotizaciones-proveedor` | `com.compra.registrar` | Sí |
| POST | `/cotizaciones-proveedor/{id}/descartar` | `com.compra.registrar` | Sí |
| GET | `/requisiciones` | sesión; el caso de uso pide `com.requisicion.registrar` o `com.compra.registrar` | No |
| GET | `/requisiciones/{id}` | sesión; el caso de uso pide `com.requisicion.registrar` o `com.compra.registrar` | No |
| POST | `/requisiciones` | `com.requisicion.registrar` | Sí |
| PUT | `/requisiciones/{id}` | `com.requisicion.registrar` | Sí |
| POST | `/requisiciones/{id}/cancelar` | `com.requisicion.registrar` | Sí |
| POST | `/requisiciones/{id}/rechazar` | `com.compra.registrar` | Sí |
| GET | `/documentos-proveedor` | sesión; el caso de uso pide `com.documento_proveedor.registrar` o `fin.cxp.administrar` | No |
| GET | `/documentos-proveedor/{id}` | sesión; el caso de uso pide `com.documento_proveedor.registrar` o `fin.cxp.administrar` | No |
| POST | `/documentos-proveedor` | `com.documento_proveedor.registrar` | Sí |
| POST | `/documentos-proveedor/{id}/cancelar` | `com.documento_proveedor.registrar` | Sí |
| GET | `/recepciones?sinDocumento=true&proveedorId` | sesión; el caso de uso pide `com.documento_proveedor.registrar` o `fin.cxp.administrar` | No |
| GET | `/ordenes` | `com.compra.registrar` | No |
| GET | `/ordenes/{id}` | `com.compra.registrar` | No |
| POST | `/ordenes` | `com.compra.registrar` | Sí |
| PUT | `/ordenes/{id}` | `com.compra.registrar` | Sí |
| POST | `/ordenes/{id}/confirmar` | `com.compra.registrar` | Sí |
| POST | `/ordenes/{id}/enviar` | `com.compra.registrar` | Sí |
| POST | `/ordenes/{id}/cancelar` | `com.compra.registrar` | Sí |
| POST | `/ordenes/{id}/cerrar` | `com.compra.registrar` | Sí |

### VEN — `/api/v1/ven` (26 rutas)

| Método | Ruta | Permiso | Idem. |
|---|---|---|---|
| POST | `/documentos/{id}/cancelar` | `ven.venta.cancelar` | Sí |
| POST | `/documentos/{id}/aplicar-saldo-favor` | `ven.venta.crear` | Sí |
| POST | `/devoluciones/calcular` | `ven.devolucion.registrar` | No |
| POST | `/devoluciones` | `ven.devolucion.registrar` | Sí |
| GET | `/devoluciones` | sesión | No |
| GET | `/devoluciones/{id}` | sesión | No |
| POST | `/cotizaciones` | `ven.cotizacion.crear` | Sí |
| GET | `/cotizaciones` | `ven.cotizacion.crear` | No |
| GET | `/cotizaciones/{id}` | `ven.cotizacion.crear` | No |
| GET | `/cotizaciones/{id}/pdf` | `ven.cotizacion.crear` | No |
| PUT | `/cotizaciones/{id}` | `ven.cotizacion.crear` | Sí |
| POST | `/cotizaciones/{id}/convertir` | `ven.venta.crear` | No |
| POST | `/cotizaciones/{id}/perder` | `ven.cotizacion.crear` | Sí |
| POST | `/precios/calcular` | sesión | No |
| POST | `/documentos` | `ven.venta.crear` | Sí |
| GET | `/documentos` | sesión | No |
| GET | `/documentos/{id}` | sesión | No |
| GET | `/reglas-descuento` | sesión; la clase de rutas declara `cat.precio.administrar` (`RutasDeVentas.cs:220`) y la ruta no lo exige | No |
| GET | `/reglas-descuento/{id}` | sesión; la clase de rutas declara `cat.precio.administrar` (`RutasDeVentas.cs:220`) y la ruta no lo exige | No |
| POST | `/reglas-descuento` | sesión; la clase de rutas declara `cat.precio.administrar` (`RutasDeVentas.cs:220`) y la ruta no lo exige; 409 `syn.dato.lo_administra_el_central` con enlace vigente | Sí |
| PUT | `/reglas-descuento/{id}` | sesión; la clase de rutas declara `cat.precio.administrar` (`RutasDeVentas.cs:220`) y la ruta no lo exige; 409 `syn.dato.lo_administra_el_central` con enlace vigente | Sí |
| GET | `/anticipos` | `ven.anticipo.recibir` | No |
| GET | `/anticipos/{id}` | `ven.anticipo.recibir` | No |
| POST | `/anticipos/{id}/aplicar` | `ven.anticipo.recibir` | Sí |
| POST | `/anticipos/{id}/devolver` | `ven.anticipo.recibir`; el caso de uso pide además la autorización `ven.anticipo.autorizar` | Sí |
| GET | `/consumos-por-unidad` | `rep.ventas.consultar` (IT-608 D2) | No |

### POS — `/api/v1/pos` (24 rutas)

| Método | Ruta | Permiso | Idem. |
|---|---|---|---|
| GET | `/cajas` | sesión; el caso de uso pide `core.sucursal.administrar` (escribir) o ese o `pos.turno.abrir` (leer) | No |
| GET | `/cajas/{id}` | sesión; el caso de uso pide `core.sucursal.administrar` (escribir) o ese o `pos.turno.abrir` (leer) | No |
| POST | `/cajas` | sesión; el caso de uso pide `core.sucursal.administrar` (escribir) o ese o `pos.turno.abrir` (leer) | Sí |
| PUT | `/cajas/{id}` | sesión; el caso de uso pide `core.sucursal.administrar` (escribir) o ese o `pos.turno.abrir` (leer) | Sí |
| POST | `/ventas` | `pos.cobro.registrar` | Sí |
| POST | `/cobros` | `pos.cobro.registrar` | Sí |
| GET | `/pagos/{pagoId}` | `pos.cobro.registrar` | No |
| GET | `/pendientes-cobro` | `pos.cobro.registrar` | No |
| GET | `/comprobantes/{documentoId}` | `pos.cobro.registrar` | No |
| GET | `/reembolsos/pagos-reembolsables` (`documentoTipo`: `ven.documento`, `ven.anticipo` o `fin.abono`; IT-283) | `pos.cobro.registrar` | No |
| POST | `/reembolsos` | `pos.cobro.registrar` | Sí |
| POST | `/turnos` | `pos.turno.abrir` | Sí |
| GET | `/turnos/actual` | sesión | No |
| GET | `/turnos/{id}` | sesión | No |
| GET | `/turnos` | sesión | No |
| POST | `/turnos/{id}/movimientos` | `pos.movimiento.registrar` | Sí |
| GET | `/turnos/{id}/movimientos` | sesión | No |
| POST | `/turnos/{id}/arqueo` | `pos.corte.realizar` | Sí |
| POST | `/turnos/{id}/corte` | `pos.corte.realizar` | Sí |
| POST | `/turnos/{id}/reabrir` | `pos.turno.reabrir` | Sí |
| POST | `/ventas-espera` | `ven.venta.crear`. **DISCREPANCIA D2 (IT-982):** la columna decía sesión; el código exige `ven.venta.crear` (`RutasDeVentasEnEspera.cs`) | Sí |
| GET | `/ventas-espera` | sesión | No |
| GET | `/ventas-espera/{id}` | sesión | No |
| DELETE | `/ventas-espera/{id}` | `ven.venta.crear`. **DISCREPANCIA D3 (IT-982):** la columna decía sesión; el código exige `ven.venta.crear` (`RutasDeVentasEnEspera.cs`) | Sí |

### FIN — `/api/v1/fin` (26 rutas)

| Método | Ruta | Permiso | Idem. |
|---|---|---|---|
| GET | `/por-cobrar` | sesión; el caso de uso pide `fin.credito.administrar` o `fin.abono.registrar` | No |
| GET | `/por-cobrar/estado-cuenta/{terceroId}` | sesión; el caso de uso pide `fin.credito.administrar` o `fin.abono.registrar` | No |
| GET | `/por-cobrar/{id}` | sesión; el caso de uso pide `fin.credito.administrar` o `fin.abono.registrar` | No |
| GET | `/abonos` | sesión; el caso de uso pide `fin.abono.registrar` | No |
| GET | `/abonos/{id}` | sesión; el caso de uso pide `fin.abono.registrar` | No |
| GET | `/saldos-favor` | sesión; el caso de uso pide `fin.abono.registrar` | No |
| GET | `/creditos/{terceroId}` | `fin.credito.administrar` | No |
| PUT | `/creditos/{terceroId}` | `fin.credito.administrar` | Sí |
| GET | `/saldos-iniciales/plantilla` | `fin.saldo_inicial.cargar` | No |
| POST | `/saldos-iniciales` | `fin.saldo_inicial.cargar` | Sí |
| GET | `/saldos-iniciales` | `fin.saldo_inicial.cargar` | No |
| GET | `/saldos-iniciales/{id}` | `fin.saldo_inicial.cargar` | No |
| POST | `/saldos-iniciales/{id}/revertir` | `fin.saldo_inicial.cargar` | Sí |
| POST | `/saldos-iniciales/partidas/{partidaId}/revertir` | `fin.saldo_inicial.cargar` | Sí |
| GET | `/pagos-proveedor` | `fin.cxp.administrar` | No |
| GET | `/pagos-proveedor/{id}` | `fin.cxp.administrar` | No |
| POST | `/pagos-proveedor` | `fin.cxp.administrar` | Sí |
| POST | `/pagos-proveedor/{id}/revertir` | `fin.cxp.administrar` (la reversa pide autorización `fin.cxp.autorizar_reversa`) | Sí |
| GET | `/por-pagar` | sesión; el caso de uso pide `fin.cxp.administrar` o `fin.cxp.consultar` | No |
| GET | `/por-pagar/{id}` | sesión; el caso de uso pide `fin.cxp.administrar` o `fin.cxp.consultar` | No |
| GET | `/por-pagar/estado-cuenta/{proveedorId}` | sesión; el caso de uso pide `fin.cxp.administrar` o `fin.cxp.consultar` | No |
| PUT | `/por-pagar/{id}/programacion` | `fin.cxp.administrar` | Sí |
| GET | `/saldos-favor-proveedor` | sesión; el caso de uso pide `fin.cxp.administrar` o `fin.cxp.consultar` | No |
| GET | `/saldos-favor-proveedor/{id}` | sesión; el caso de uso pide `fin.cxp.administrar` o `fin.cxp.consultar` | No |
| POST | `/saldos-favor-proveedor/aplicar` | `fin.cxp.administrar` | Sí |
| POST | `/saldos-favor-proveedor/aplicaciones/{id}/revertir` | `fin.cxp.administrar` (la reversa pide autorización `fin.cxp.autorizar_reversa`) | Sí |

### REP — `/api/v1/rep` (8 rutas)

| Método | Ruta | Permiso | Idem. |
|---|---|---|---|
| GET | `(raíz)` | sesión; lista los reportes que el usuario puede ver | No |
| GET | `/{reporte}` | sesión; cada reporte declara su permiso `rep.*.consultar` | No |
| GET | `/{reporte}/opciones/{filtro}` | sesión; opciones de un filtro del reporte | No |
| GET | `/taller` | `rep.taller.consultar`; indicadores del taller (módulo `tal`); importes solo con `tal.importe.consultar` | No |
| GET | `/exportaciones` | sesión; las del solicitante | No |
| GET | `/exportaciones/{id}` | sesión; las del solicitante | No |
| GET | `/exportaciones/{id}/archivo` | sesión; se revisan permiso, alcance y módulo vigentes | No |
| GET | `/administracion/exportaciones` | sesión; `rep.exportaciones.administrar` (sin él en ninguna sucursal, 403 `core.permiso.denegado`; `sucursal` fuera de las permitidas, 403 `rep.alcance.no_permitido`). Solo ver, sin descarga; paginada, `pagina`, `tamano`, `desde`, `hasta`, `usuario`, `sucursal`, `estado`, `reporte` (IT-892, SPEC-REP-001 §6.1) | No |

### CRM — `/api/v1/crm` (34 rutas)

De `Crm.Api/RutasDeCrm.cs` en `main` (revisado el 2026-12-04); no entran en el total de arriba. Contrato: SPEC-CRM-001 §6.1 punto 5; etapas y oportunidades, SPEC-CRM-002 §5 (IT-417). Todas responden `Cache-Control: no-store` y no existe `DELETE`.

| Método | Ruta | Permiso | Idem. |
|---|---|---|---|
| POST | `/interacciones` | `crm.actividad.registrar` | Sí |
| GET | `/interacciones` | sesión; el caso de uso pide `crm.actividad.registrar` o `crm.actividad.consultar_todas` | No |
| GET | `/interacciones/{id}` | sesión; el caso de uso pide `crm.actividad.registrar` o `crm.actividad.consultar_todas` | No |
| POST | `/tareas` | `crm.actividad.registrar` | Sí |
| GET | `/tareas` | sesión; el caso de uso pide `crm.actividad.registrar` o `crm.actividad.consultar_todas` | No |
| GET | `/tareas/{id}` | sesión; el caso de uso pide `crm.actividad.registrar` o `crm.actividad.consultar_todas` | No |
| PUT | `/tareas/{id}` | `crm.actividad.registrar` | Sí |
| POST | `/tareas/{id}/reasignar` | `crm.actividad.registrar` | Sí |
| POST | `/tareas/{id}/cerrar` | `crm.actividad.registrar` | Sí |
| GET | `/responsables` | `crm.actividad.registrar` | No |
| GET | `/pendientes` | sesión; el caso de uso pide `crm.actividad.registrar` o `crm.actividad.consultar_todas` | No |
| GET | `/seguimiento` | sesión; el caso de uso pide `crm.actividad.registrar` o `crm.actividad.consultar_todas` | No |
| GET | `/indicadores` | `crm.actividad.consultar_todas` | No |
| GET | `/etapas` | sesión; el caso de uso pide `crm.oportunidad.administrar`, `crm.actividad.consultar_todas` o `crm.etapa.administrar`. `?activa&tipo` | No |
| POST | `/etapas` | `crm.etapa.administrar` | Sí |
| PUT | `/etapas/{id}` | `crm.etapa.administrar` (con `version`) | Sí |
| POST | `/oportunidades` | `crm.oportunidad.administrar` | Sí |
| GET | `/oportunidades` | sesión; el caso de uso pide `crm.oportunidad.administrar` o `crm.actividad.consultar_todas`. `?estado&etapaId&terceroId`; solo lo que se tiene a cargo, o la sucursal con `consultar_todas`. Con CRM apagado responde (DEC-212) | No |
| GET | `/oportunidades/{id}` | igual; con historial de etapas. Con CRM apagado responde (DEC-212) | No |
| PUT | `/oportunidades/{id}` | `crm.oportunidad.administrar` (con `version`) | Sí |
| POST | `/oportunidades/{id}/avanzar` | `crm.oportunidad.administrar` (`etapaId`, `version`, `probabilidad?`) | Sí |
| POST | `/oportunidades/{id}/ganar` | `crm.oportunidad.administrar` (`version`, `relacionado?`) | Sí |
| POST | `/oportunidades/{id}/perder` | `crm.oportunidad.administrar` (`motivoId`, `version`) | Sí |
| POST | `/prospectos` | `crm.oportunidad.administrar` (`nombre`, `telefono` o `correo`, `origen?`, `interes?`, `calificacion?`). Alta por `IRolesDeTercero`; duplicado → 409 `crm.prospecto.posible_duplicado` con `existente` (IT-425) | Sí |
| GET | `/prospectos` | sesión; `crm.oportunidad.administrar`, `crm.actividad.registrar` o `consultar_todas`. `?convertido`; lo registrado o a cargo, o la sucursal con `consultar_todas` | No |
| GET | `/prospectos/{id}` | igual; `id` es el del tercero | No |
| PUT | `/prospectos/{id}` | `crm.oportunidad.administrar` (`origen`, `interes`, `calificacion`, `version`) | Sí |
| POST | `/prospectos/{id}/convertir` | `crm.oportunidad.administrar`; agrega el rol `cliente`; 422 `crm.prospecto.ya_es_cliente` | Sí |
| GET | `/embudo` | sesión; el caso de uso pide `crm.oportunidad.administrar` o `crm.actividad.consultar_todas` | No |
| GET | `/segmentos` | `crm.oportunidad.administrar` | No |
| GET | `/segmentos/{id}` | `crm.oportunidad.administrar` | No |
| POST | `/segmentos` | `crm.oportunidad.administrar` | Sí |
| PUT | `/segmentos/{id}` | `crm.oportunidad.administrar` | Sí |
| GET | `/segmentos/{id}/terceros?diasSinCompra` | `crm.oportunidad.administrar` | No |

### FIS — `/api/v1/fis` (43 rutas)

De `Fiscal.Api/RutasDeFiscal.cs` en `main` (`3108e309`, 2026-12-04); no entran en el total de arriba. Todas responden `Cache-Control: no-store` y no existe `DELETE`.

| Método | Ruta | Permiso | Idem. |
|---|---|---|---|
| POST | `/comprobantes` | `fis.factura.emitir` | Sí |
| POST | `/comprobantes/revisar` | `fis.factura.emitir` | No |
| POST | `/comprobantes/consolidado` | `fis.factura.emitir` | Sí |
| POST | `/comprobantes/{id}/descartar` | `fis.factura.emitir` | Sí |
| POST | `/comprobantes/{id}/reintentar` | `fis.factura.emitir` | Sí |
| POST | `/comprobantes/{id}/verificar` | `fis.factura.cancelar` | Sí |
| POST | `/comprobantes/{id}/cancelar` | `fis.factura.cancelar` | Sí |
| POST | `/comprobantes/{id}/sustituir` | `fis.factura.cancelar` | Sí |
| POST | `/comprobantes/{id}/resolver` | `fis.factura.cancelar` | Sí |
| GET | `/comprobantes` | `fis.comprobante.consultar` | No |
| GET | `/comprobantes/{id}` | `fis.comprobante.consultar` | No |
| GET | `/comprobantes/{id}/xml` | `fis.comprobante.consultar` | No |
| GET | `/comprobantes/{id}/pdf` | `fis.comprobante.consultar` | No |
| GET | `/documentos/{documentoId}` | `fis.comprobante.consultar` | No |
| GET | `/globales/propuesta` (con `formasPorParte`: `formaPago`, `formaPagoPendiente`, `opcionesFormaPago`; DEC-354) | `fis.global.emitir` | No |
| POST | `/globales` (`formasElegidas: [{ parte, formaPago }]`; 422 `fis.forma_pago.empate_sin_seleccion`, `fis.forma_pago.seleccion_no_valida`, `fis.global.sin_cobros`; DEC-354) | `fis.global.emitir` (y `fis.global.elegir_forma_pago` para elegir) | Sí |
| GET | `/globales` | `fis.global.emitir` | No |
| GET | `/documentos-sin-comprobante` | `fis.global.emitir` | No |
| POST | `/cola/reanudar` | `fis.emisor.administrar` | Sí |
| GET | `/cola` | `fis.comprobante.consultar` | No |
| GET | `/emisor` | `fis.emisor.administrar` | No |
| PUT | `/emisor` | `fis.emisor.administrar` | Sí |
| GET | `/sucursal` | `fis.emisor.administrar` | No |
| PUT | `/sucursal` | `fis.emisor.administrar` | Sí |
| GET | `/emisor/certificados` | `fis.emisor.administrar` | No |
| POST | `/emisor/certificados` | `fis.emisor.administrar` | Sí |
| POST | `/emisor/certificados/{id}/retirar` | `fis.emisor.administrar` | Sí |
| PUT | `/emisor/proveedor` | `fis.emisor.administrar` | Sí |
| POST | `/emisor/proveedor/probar` | `fis.emisor.administrar` | No (lectura sin efecto; una repetición prueba de nuevo) |
| GET | `/preparacion` | sesión; el caso de uso exige cualquiera de los permisos de `PermisosDeFiscal.Todos` (`ExigirAlgunoAsync`, `Fiscal.Aplicacion/Apoyo.cs`) | No |
| GET | `/catalogos` | sesión | No |
| GET | `/catalogos/{catalogo}` | sesión | No |
| GET | `/claves-concepto` | `fis.clave.administrar` | No |
| PUT | `/claves-concepto` | `fis.clave.administrar` | Sí |
| GET | `/claves-concepto/faltantes` | `fis.clave.administrar` | No |
| GET | `/unidades` | `fis.clave.administrar` | No |
| PUT | `/unidades` | `fis.clave.administrar` | Sí |
| GET | `/impuestos` | `fis.clave.administrar` | No |
| PUT | `/impuestos` | `fis.clave.administrar` | Sí |
| GET | `/formas-pago` | `fis.clave.administrar` | No |
| PUT | `/formas-pago` | `fis.clave.administrar` | Sí |
| GET | `/receptores/{terceroId}` | `fis.factura.emitir` | No |
| PUT | `/receptores/{terceroId}` | `fis.factura.emitir` | Sí |

`POST /comprobantes/consolidado` (IT-613, SPEC-VEN-004 §5) `{ comprobanteId, clienteId, documentoIds[], usoCfdi, formaPago? }`: un `ingreso` con las líneas de todos los documentos (máximo 100) y una fila `ampara` por documento. 201; 200 `yaExistia` con el mismo `comprobanteId` y los mismos documentos; 409 `BR-FIS-002` (documento ya facturado, D3; es el único código que existe: el nombre `fis.documento.ya_facturado` que todavía aparece en SPEC-VEN-004 no se usa) y `fis.comprobante.ya_registrado`; 422 `fis.documento.otro_cliente`, `fis.documento.en_factura_global`, `BR-FIS-001` (receptor sin datos), `fis.forma_pago.distinta` (D1) y los de la factura individual; 404 documento inexistente. Un consolidado no se sustituye (409 `fis.comprobante.transicion_no_valida`, D2).

### TAL — `/api/v1/tal` (80 rutas)

De `Taller.Api/RutasDe*.cs` en `main` (revisado el 2026-12-13, hasta IT-557); no entran en el total de arriba. Contrato: SPEC-TAL-001 a 002 §6.1. Los permisos `tal.*` son los de §6. Sin `tal.importe.consultar` no viaja ningún importe (IT-498).

| Método | Ruta | Permiso | Idem. |
|---|---|---|---|
| POST | `/ordenes` | `tal.orden.abrir` | Sí |
| GET | `/ordenes` | `tal.orden.consultar` | No |
| GET | `/ordenes/{id}` | `tal.orden.consultar` | No |
| GET | `/ordenes/{id}/bitacora` | `tal.orden.consultar` | No |
| PUT | `/ordenes/{id}` | `tal.orden.abrir` | Sí |
| GET | `/ordenes/{id}/recepcion` | `tal.orden.consultar` | No |
| PUT | `/ordenes/{id}/recepcion` | `tal.orden.abrir` | Sí |
| POST | `/ordenes/{id}/recepcion/aceptacion` | `tal.orden.abrir` | Sí |
| GET | `/ordenes/{id}/recepcion/pdf` | `tal.orden.consultar` | No |
| GET | `/listas-verificacion` | `tal.orden.consultar` | No |
| GET | `/listas-verificacion/{id}` | `tal.orden.consultar` | No |
| POST | `/listas-verificacion` | `tal.asignacion.administrar` | Sí |
| PUT | `/listas-verificacion/{id}` | `tal.asignacion.administrar` | Sí |
| GET | `/campos-recepcion/{tipoUnidadId}` | `tal.orden.consultar` | No |
| PUT | `/campos-recepcion/{tipoUnidadId}` | `tal.asignacion.administrar` | Sí |
| GET | `/recepciones-borrador` | `tal.orden.abrir` | No |
| PUT | `/recepciones-borrador/{id}` | `tal.orden.abrir` | Sí |
| DELETE | `/recepciones-borrador/{id}` | `tal.orden.abrir` | Sí |
| GET | `/tecnicos` | `tal.asignacion.administrar` | No |
| POST | `/tecnicos` | `tal.asignacion.administrar` | Sí |
| PUT | `/tecnicos/{id}` | `tal.asignacion.administrar` | Sí |
| GET | `/bahias` | `tal.asignacion.administrar` | No |
| POST | `/bahias` | `tal.asignacion.administrar` | Sí |
| PUT | `/bahias/{id}` | `tal.asignacion.administrar` | Sí |
| GET | `/ordenes/{id}/asignaciones` | `tal.orden.consultar` | No |
| POST | `/ordenes/{id}/asignaciones` | `tal.asignacion.administrar` | Sí |
| POST | `/ordenes/{id}/asignaciones/{asignacionId}/retirar` | `tal.asignacion.administrar` | Sí |
| GET | `/ordenes/{id}/hallazgos` | `tal.orden.consultar` | No |
| POST | `/ordenes/{id}/hallazgos` | `tal.diagnostico.registrar` | Sí |
| PUT | `/ordenes/{id}/hallazgos/{hallazgoId}` | `tal.diagnostico.registrar` | Sí |
| POST | `/ordenes/{id}/hallazgos/{hallazgoId}/descartar` | `tal.diagnostico.registrar` | Sí |
| POST | `/hallazgos/{hallazgoId}/atender` | `tal.presupuesto.elaborar` | Sí |
| POST | `/ordenes/{id}/presupuestos` | `tal.presupuesto.elaborar` (nueva versión; IT-498, IT-508) | Sí |
| GET | `/ordenes/{id}/lineas` | `tal.orden.consultar` (sin importes, IT-557) | No |
| POST | `/ordenes/{id}/lineas` | `tal.presupuesto.elaborar` | Sí |
| PUT | `/ordenes/{id}/lineas/{lineaId}` | `tal.presupuesto.elaborar` | Sí |
| DELETE | `/ordenes/{id}/lineas/{lineaId}` | `tal.presupuesto.elaborar`; la versión va en `?version=` | Sí |
| POST | `/ordenes/{id}/presupuestos/{version}/enviar` | `tal.presupuesto.elaborar` (IT-508) | Sí |
| POST | `/ordenes/{id}/presupuestos/{version}/descartar` | `tal.presupuesto.elaborar` (IT-508) | Sí |
| GET | `/ordenes/{id}/presupuestos` | `tal.importe.consultar` (IT-508) | No |
| GET | `/ordenes/{id}/presupuestos/{version}` | `tal.importe.consultar` (IT-508) | No |
| GET | `/ordenes/{id}/presupuestos/{version}/pdf` | `tal.importe.consultar` (IT-508) | No |
| GET | `/ordenes/{id}/autorizaciones` | `tal.orden.consultar` | No |
| POST | `/ordenes/{id}/autorizaciones` | `tal.presupuesto.registrar_autorizacion` | Sí |
| POST | `/ordenes/{id}/presupuestos/{version}/calcular` | `tal.importe.consultar` | No |
| POST | `/ordenes/{id}/solicitudes-surtido` | `tal.refaccion.solicitar` | Sí |
| POST | `/ordenes/{id}/completar-reservas` | `tal.refaccion.solicitar` | Sí |
| GET | `/surtido-pendiente` | `tal.refaccion.entregar` | No |
| GET | `/ordenes/{id}/lineas/{lineaId}/entregas` | `tal.orden.consultar` | No |
| POST | `/ordenes/{id}/lineas/{lineaId}/entregas` | `tal.refaccion.entregar` | Sí |
| POST | `/ordenes/{id}/lineas/{lineaId}/devoluciones` | `tal.refaccion.devolver` | Sí |
| POST | `/ordenes/{id}/lineas/{lineaId}/ajustar-requerido` | `tal.presupuesto.elaborar` | Sí |
| POST | `/ordenes/{id}/lineas/{lineaId}/sustituir` | `tal.presupuesto.elaborar` | Sí |
| POST | `/ordenes/{id}/lineas/{lineaId}/cancelar` | `tal.presupuesto.elaborar` | Sí |
| POST | `/ordenes/{id}/cancelar` | `tal.orden.cancelar` | Sí |
| POST | `/ordenes/{id}/clasificar-consumo` | `tal.orden.cancelar` | Sí |
| GET | `/ordenes/{id}/actividades` | `tal.orden.consultar` | No |
| GET | `/mis-actividades?estado` | `tal.actividad.registrar` | No |
| POST | `/ordenes/{id}/actividades` | `tal.actividad.registrar` (trabajo y retrabajo, además `tal.asignacion.administrar`) | Sí |
| POST | `/ordenes/{id}/actividades/{actId}/iniciar` | `tal.actividad.registrar` | Sí |
| POST | `/ordenes/{id}/actividades/{actId}/pausar` | `tal.actividad.registrar` | Sí |
| POST | `/ordenes/{id}/actividades/{actId}/terminar` | `tal.actividad.registrar` | Sí |
| POST | `/ordenes/{id}/actividades/{actId}/cancelar` | `tal.actividad.registrar` | Sí |
| POST | `/ordenes/{id}/actividades/{actId}/tramos/{tramoId}/corregir` | `tal.asignacion.administrar` | Sí |
| POST | `/ordenes/{id}/incidencias` | `tal.actividad.registrar` | Sí |
| POST | `/ordenes/{id}/terminar-trabajo` | `tal.actividad.registrar` | Sí |
| GET | `/ordenes/{id}/calidad` | `tal.orden.consultar` | No |
| POST | `/ordenes/{id}/calidad` | `tal.calidad.liberar` | Sí |
| GET | `/ordenes/{id}/condiciones-cierre` | `tal.orden.consultar` | No |
| POST | `/ordenes/{id}/cerrar` | `tal.orden.cerrar` (IT-538) | Sí |
| POST | `/ordenes/{id}/cobro-complementario` | `tal.orden.cerrar` (IT-539) | Sí |
| GET | `/ordenes/{id}/entrega` | `tal.orden.consultar` (IT-553) | No |
| POST | `/ordenes/{id}/pasar-a-credito` | `tal.orden.entregar` (IT-553) | Sí |
| POST | `/ordenes/{id}/entregar` | `tal.orden.entregar` (IT-553) | Sí |
| GET | `/garantias` | `tal.orden.consultar_todas` | No |
| GET | `/ordenes/{id}/entrega/pdf` | `tal.orden.consultar` | No |
| GET | `/tablero` | `tal.orden.consultar_todas` | No |
| GET | `/tecnicos/usuarios-asignables` | `tal.asignacion.administrar` | No |
| GET | `/unidades/{unidadId}/expediente` | `tal.orden.consultar_todas` | No |
| POST | `/ordenes/{id}/reingresos` | `tal.refaccion.devolver` | Sí |

Notas de IT-498 e IT-508 (de sus reportes; los códigos, de `ErroresTaller.cs`): cada cambio de línea recalcula el borrador con VEN y guarda copia y totales. Crear versión parte de `recibida` o `en_diagnostico`, y desde `presupuestada` o `rechazada` copia las líneas (IT-508). `POST` de hallazgo y «descartar» comparan `version` solo si viene. Enviar recalcula y exige `totalEsperado`: otro total, 422 `tal.presupuesto.desactualizado` con el cálculo. Estado que no admite la acción: 409 `tal.presupuesto.estado_no_valido`; hallazgo ya presupuestado: 409 `tal.hallazgo.ya_presupuestado`. Descartar: borrador o complementario enviado sin respuesta; el principal enviado, 409.

### Portal central — `/api/v1/portal` (62 filas; solo en el anfitrión central, IT-586, IT-614, IT-645, IT-654, IT-656, IT-679a, IT-679b, IT-687, IT-688, IT-702, IT-703 e IT-727c)

Sesión por cookie `__Host-portal` (`Secure`, `HttpOnly`, `SameSite=Strict`); toda escritura con sesión exige la marca en `X-Marca-Portal` (403 `portal.marca.no_valida`). Respuestas con `Cache-Control: no-store`. «contraseña»: basta haber pasado la contraseña; «sesión»: con segundo factor; «reciente»: segundo factor repetido hace poco (403 `portal.sesion.confirmar`). Sin `Idempotency-Key`: ninguna crea un documento de negocio; la invitación es de un solo uso.

| Método | Ruta | Permiso | Idem. |
|---|---|---|---|
| POST | `/sesiones` | sin sesión (límites por cuenta y origen, 429 `portal.acceso.espera` con `Retry-After`) | No |
| POST | `/sesiones/segundo-factor` | contraseña (`codigo` TOTP o `codigoRecuperacion`) | No |
| GET | `/sesiones/actual` | contraseña. 200 `{ marca, nivel, venceEn }`, `nivel` ∈ `contrasena`, `completa`. La marca es HMAC del identificador de sesión (llave HKDF de `ClaveAdicional`): no rota la sesión ni invalida otras pestañas; sesión abierta antes de IT-645, 401 `portal.sesion.requerida` (IT-645) | No |
| DELETE | `/sesiones/actual` | contraseña | No |
| GET | `/yo/sesiones` | reciente | No |
| DELETE | `/yo/sesiones/{id}` | reciente | No |
| POST | `/yo/codigos-recuperacion` | reciente | No |
| POST | `/invitaciones/aceptar` | sin sesión (código de un solo uso; 404 `portal.invitacion.no_valida`) | No |
| POST | `/invitaciones` `{ correo }` | reciente; `core.usuario.administrar` de la organización (solo su administrador). Invitación `organizacion`; 201 `{ id, codigo, venceEn }` | No |
| GET | `/invitaciones?estado&pagina&tamano` | sesión completa; `core.usuario.administrar` de la organización de la sesión (403 `core.permiso.denegado`). Solo las de esa organización; 200 página de `{ id, correo, tipo, estado, venceEn, invitadoPor, usadaEn, creadoEn }`, `estado` ∈ `pendiente`, `usada`, `vencida` (derivado); nunca el código. `estado` inválido, 422 `core.datos_invalidos` (IT-804, SPEC-SYN-003 §6) | No |
| DELETE | `/invitaciones/{id}` | reciente; `core.usuario.administrar` (403 `core.permiso.denegado`). Pendiente → 204 (queda vencida; bitácora `cancelar`); ya vencida → 204 sin bitácora nueva; usada → 409 `portal.invitacion.usada`; de otra organización o inexistente → 404 `core.no_existe` (IT-804) | No |
| GET | `/empresas` | sesión; las de la organización donde tiene `core.sucursal.administrar` con alcance de empresa. 200 `{ elementos }`; cada uno lleva `lineaBasePendiente` (`true` solo en la adoptada cuya línea base no se ha aceptado; IT-727c) | No |
| POST | `/empresas` | sesión; solo el administrador de la organización (403 `core.permiso.denegado`) | No |
| PUT | `/empresas/{id}` | sesión; `core.sucursal.administrar` en esa empresa. Empresa adoptada sin línea base aceptada: 409 `core.adopcion.linea_base_pendiente` (IT-727c) | No |
| GET | `/sucursales?empresaId` | sesión; las de su alcance con `core.sucursal.administrar`; `empresaId` filtra (ajena: 404). 200 `{ elementos }`; cada uno lleva `lineaBasePendiente`, como `/empresas` (IT-727c) | No |
| POST | `/sucursales` `{ empresaId, codigo, nombre, zonaHoraria }` | sesión; `core.sucursal.administrar` en esa empresa. En una empresa adoptada sin línea base aceptada: 409 `core.adopcion.linea_base_pendiente` (sin las series de la adoptada se repetirían prefijos; IT-727c) | No |
| PUT | `/sucursales/{id}` `{ nombre, zonaHoraria, version }` | sesión; `core.sucursal.administrar`. Sucursal adoptada sin línea base aceptada: 409 `core.adopcion.linea_base_pendiente` (IT-727c) | No |
| POST | `/sucursales/adoptar` `{ ficha }` | sesión; `core.sucursal.administrar` con alcance de organización, como `POST /empresas` (403 `core.permiso.denegado`). Adopta la sucursal que ya opera (IT-727c, SC-041; SPEC-SYN-002 §8.6 y SPEC-SYN-003 §7.1). `ficha` es el objeto JSON que emite el comando `ficha-de-adopcion` de la sucursal (`formato` 1, `organizacion`, `empresa`, `sucursal`, `resumen`), no su texto; cuerpo de 8 KB como máximo. 201 `{ empresa, sucursal }` con `Location`: en una transacción, con la organización bloqueada, crea las dos con los identificadores de la ficha, sin series de folio (llegan con la línea base), y deja la marca `core_adopcion` y la bitácora `core_adopcion`/`adoptar` (identificadores y resumen). 200 con lo mismo, sin escribir, si la misma ficha (empresa, sucursal y resumen) ya se adoptó. Cuerpo que no es JSON o sin `ficha`: 400 `core.peticion_mal_formada`. Ficha incompleta, de otro formato o alterada, o con datos no válidos: 422 `core.datos_invalidos`. Ficha de otra organización: 404 `core.no_existe`, sin consultar nada más. Identificador de empresa o de sucursal ya usado (con otros datos o por otra organización; no dice de quién es): 409 `core.adopcion.identificador_en_uso`. La organización ya tiene empresa o adopción: 409 `core.adopcion.organizacion_con_datos`. Sin lugar en la licencia: 422 `core.licencia.tope_alcanzado`. La ficha no caduca; su resumen detecta una copia dañada, no prueba quién la emitió | No (misma ficha) |
| POST | `/sucursales/{id}/codigo-enlace` `{ modo }` | sesión; `syn.enlace.administrar` (SYN). 200 `{ enlaceId, codigo, modo, venceEn }`, el código se muestra una vez. Sucursal adoptada sin línea base aceptada: solo `modo` `adoptar`; `nueva`, 409 `core.adopcion.linea_base_pendiente` sin emitir código (IT-727c) | No |
| POST | `/sucursales/{id}/suspender-enlace` | sesión; `syn.enlace.administrar` | No |
| POST | `/sucursales/{id}/revocar-enlace` | reciente; `syn.enlace.administrar` | No |
| GET | `/sucursales/estado` | sesión; `syn.estado.consultar` (SYN, alcance de empresa). 200 `{ elementos: [estado] }`: solo las sucursales del alcance con el permiso (IT-623); cada estado lleva además `nombre`, el de la sucursal (IT-652) | No |
| GET | `/sucursales/{id}/estado` | sesión; `syn.estado.consultar`. 200 `{ sucursalId, estado, enlace, ultimaLlamada, version, pendientes, disco, respaldo, desfaseSegundos, desfaseMarcado, alerta, alertaEn, recibidoHasta, aplicadoHasta, revisionesAbiertas }`; `estado` ∈ `sinEnlace`, `conError`, `actualizacionNecesaria`, `sinConexion`, `atrasada`, `alDia` (uno, en ese orden de prioridad); lo no informado va `null`, nunca 0 (IT-623) | No |
| GET | `/auditoria?empresaId&desde&hasta&sucursalId&usuarioId&entidad&entidadId&accion&pagina&tamano` | sesión; `core.bitacora.consultar` (CORE; IT-740). `desde` y `hasta` obligatorios, `hasta ≥ desde`, rango ≤ 31 días: si no, 422 `core.datos_invalidos` con `campos`. `empresaId` omitido: la única empresa de la sesión (varias: 422 `empresaId`); ajena o inexistente, 404 `core.no_existe`. Sin `sucursalId`: solo las sucursales con el permiso, y las entradas sin sucursal solo con alcance de empresa; sin permiso en ninguna, 403 `core.permiso.denegado`. `sucursalId` ajena o de otra empresa: 404; visible sin permiso: 403. 200 `{ datos: [{ id, creadoEn, usuario: { id, nombre }, dispositivoId, sucursalId, entidad, entidadId, accion, valoresAnteriores, valoresNuevos, autorizacionId, correlacion }], pagina, tamano, total }`, lo más reciente primero; campos reservados (DEC-220) como `"[oculto]"` según el permiso en la sucursal del registro. Solo lectura, `no-store`. Fuera: entradas de nivel organización | No |
| GET | `/revisiones?sucursalId&motivo` | sesión; `syn.revision.resolver` (SYN, alcance de empresa). 200 `{ elementos: [{ id, sucursalId, operacionId, primeraSecuencia, ultimaSecuencia, estado, motivo, referenciaTipo, referenciaId, detalle, intentos, detenidaEn, resolucion, resueltoPor, resueltoEn, nota, version }] }`: las abiertas primero y por `detenidaEn`, tope de 500. Sin `sucursalId`, las de todas las sucursales del alcance con el permiso; `sucursalId` ajena o inexistente, 404; visibles sin el permiso, 403. `motivo` solo filtra (IT-654) | No |
| POST | `/revisiones/{id}/reintentar` `{ nota }` | sesión; `syn.revision.resolver`. 200 con la revisión (cerrada si se aplicó; abierta con un intento más si vuelve a fallar). La empresa es la de la sucursal de la revisión, nunca la de la petición. 404 `core.no_existe` (ajena, fuera del alcance o inexistente); 403; 422 `syn.revision.nota_obligatoria` (1 a 500); 409 `syn.revision.ya_resuelta` o `syn.revision.ocupada`; cuerpo de 4 KB como máximo. Bitácora `revision`/`reintentar` con la nota (IT-654) | No |
| POST | `/revisiones/{id}/resolver` `{ resolucion, nota }` | sesión; `syn.revision.resolver`. Hoy `resolucion` solo es `descartar` (otro valor: 422 `syn.revision.accion_no_valida`): solo eventos informativos, nunca dinero, inventario ni documentos (422 `syn.revision.no_descartable`). Mismos 404, 403, 409, nota y tope que `reintentar`; bitácora `revision`/`descartar` (IT-654) | No |
| GET | `/sucursales/{id}/pcs` | sesión; `syn.dispositivo.administrar` (alcance de empresa). 200 `{ elementos: [{ id, sucursalId, nombre, tipo, estado, activadaEn }] }` de la copia del central, por nombre; nunca la clave. Ajena o inexistente: 404 `core.no_existe`; visible sin el permiso: 403 (IT-656) | No |
| POST | `/pcs/{id}/suspender` | sesión; `syn.dispositivo.administrar`. 202 `{ id, sucursalId, tipo, estado, venceEn }` con la orden `suspenderPc` («pendiente de que la sucursal se conecte»); la sucursal sale de la PC. Se devuelve la pendiente vigente solo si es la ÚLTIMA pendiente de esa PC y del mismo tipo; si no, se emite otra (IT-691). Bitácora `orden`/`emitir` (solo `tipo`, `dispositivoId`, `venceEn`). Enlace suspendido: 409 `syn.enlace.suspendido` sin orden (IT-691). Enlace `porEnlazar` (aún sin alta): 409 `syn.enlace.no_activo` sin orden ni bitácora (IT-825, SPEC-SYN-003 §6). 404 y 403 como arriba (IT-656) | No |
| POST | `/pcs/{id}/revocar` | Igual, con la orden `revocarPc`; pide repetir el segundo factor (403 `portal.sesion.confirmar`) (IT-656) | No |
| POST | `/pcs/{id}/renombrar` | Cuerpo `{ nombre }` (≤ 1 KB), sin segundo factor. 202 como arriba con la orden `renombrarPc`; reemplaza (cancela, bitácora `cancelar`) el renombre anterior no entregado de la PC. Previa sobre la copia: revocada, 409 `syn.dispositivo.transicion_invalida`; nombre en uso (PCs no revocadas y órdenes `altaPc`/`renombrarPc` pendientes de la sucursal), 422 `syn.dispositivo.nombre_repetido`; vacío o de más de 100, 422 `syn.datos_invalidos` con `detalle[campo=nombre]`. La sucursal comprueba otra vez y publica `syn.pc.actualizada` (IT-692) | No |
| POST | `/pcs/{id}/reactivar` | Igual, con la orden `reactivarPc` (DEC-280); pide repetir el segundo factor. Solo una PC `suspendida` en la copia: otro estado, 409 `syn.dispositivo.transicion_invalida`. La sucursal pide la licencia (`ILicencias`): tope lleno, orden `rechazada` con `core.licencia.tope_alcanzado` (IT-691) | No |
| GET | `/sucursales/{id}/cajas` | sesión; `syn.dispositivo.administrar`. 200 `{ elementos: [{ id, clave, nombre, dispositivoId, activa, turnoAbierto }] }` (`dispositivoId` nulo si la caja no tiene PC) de la copia de POS en el central, por clave; SYN la lee por `ICajasDelPortal` (POS), nunca por sus tablas. 404 y 403 como `/pcs` (IT-694) | No |
| POST | `/pcs/{id}/reasignar` | sesión; `syn.dispositivo.administrar`; sin segundo factor. `{ "cajaId": string\|null }` (obligatorio; `null` quita la PC de su caja; ausente o mal formado: 400) → 202 `{ id, sucursalId, tipo: "reasignarPc", estado, venceEn }`. Política `Reemplazar`: cancela las `reasignarPc` de la PC aún no entregadas. Previa sobre la copia: PC no `activa`, 409 `syn.dispositivo.transicion_invalida`; caja inexistente o de otra sucursal, 404 `core.no_existe`; turno abierto en la caja actual o la destino, 422 `pos.caja.con_turno_abierto`; destino con otra PC, 422 `pos.caja.dispositivo_ya_asignado` (no se intercambian); destino inactiva, 422 `pos.caja.inactiva`. La sucursal comprueba todo otra vez al ejecutar (orden `rechazada` con el mismo código) y la copia cambia por `pos.caja.actualizada` (IT-694) | No |
| POST | `/pcs/{id}/reasignar-sucursal` | sesión; `syn.dispositivo.administrar` en el origen y en el destino; sin segundo factor (IT-858, DEC-338; SPEC-SYN-001 §6.6). `{ "sucursalDestinoId": string, "motivo": string }` (≤ 1 KB; motivo obligatorio, 1 a 200) → 202 `{ id, sucursalId, tipo: "moverPc", estado, venceEn }`. PC, origen o destino fuera de la empresa de la sesión: 404 `core.no_existe` uniforme. PC no suspendida o sin huella: 409 `syn.dispositivo.transicion_invalida`; origen no al corriente (`pendientes = 0`, `aplicado_hasta >= secuencia_actual` y cambios confirmados): 409 `syn.pc.reasignacion.sucursal_no_al_corriente`; destino suspendido o por enlazar: 409. Antes de emitir, lo que se sabe del destino: nombre usado allí por una PC no revocada, 422 `syn.dispositivo.nombre_repetido`; teléfono o tableta, 422 `syn.dispositivo.tipo_no_valido`; sin lugar en la licencia del destino, 422 `core.licencia.tope_alcanzado` (no se emite nada). `Idempotency-Key` opcional (UUID; otra forma, 422 `syn.datos_invalidos`): la misma clave devuelve la misma orden en su estado actual; con otro destino, 422. El origen ejecuta `moverPc` (suspendida, sin turno de caja abierto, si no `syn.pc.reasignacion.turno_abierto`; cierra sesiones y revoca); al recibir `ejecutada`, el central emite `recibirPc` al destino con id nuevo y la misma huella. Si `ejecutada` llega con la orden ya vencida: orden `ejecutada` con detalle `detenida: resultado tardío`, PC revocada en la copia, sin `recibirPc` (alta en el destino con código). La misma petición devuelve la orden pendiente; bitácora `pc`/`reasignar_sucursal` con quién, destino y motivo | No |
| GET | `/pcs/{id}/historial?antesDe&tamano` | sesión; `syn.dispositivo.administrar` (IT-695). 200 `{ elementos: [{ id, ocurrio, clase: "sesion"\|"rechazo"\|"orden", resultado, motivo\|null, usuarioId\|null, tipoDeOrden\|null, cuantas\|null, hasta\|null }], siguiente: string\|null }`, del más reciente al más antiguo por (`ocurrio`, `id`). `sesion`: accesos de CORE por `IAccesosDeSucursal` (resultado `iniciada\|cerrada\|rechazada`). `rechazo`: `syn.pc.rechazada` (resultado `rechazada`, motivo `suspendida\|revocada`, `ocurrio` = primera, `hasta` = última, `cuantas`). `orden`: `syn_orden` de la PC (resultado = estado visible, `usuarioId` = quien la pidió, `motivo` = detalle). `antesDe` = `siguiente` (opaco); `tamano` 1–200, 50 por omisión. `Cache-Control: no-store`. 422 `syn.datos_invalidos` (`tamano` fuera de 1–200 o no entero, `antesDe` ilegible); 404 y 403 como arriba | No |
| POST | `/sucursales/{id}/pcs` | sesión; `syn.dispositivo.administrar`; pide repetir el segundo factor (403 `portal.sesion.confirmar`) y `Idempotency-Key` UUID obligatoria (falta o no es UUID: 422 `syn.datos_invalidos`). `{ nombre, tipo }` → 202 `{ dispositivoId, codigo (8 dígitos), venceEn, orden: { id, sucursalId, tipo: "altaPc", estado, venceEn } }` con `Cache-Control: no-store`: el código se muestra una sola vez y no se guarda (la orden lleva solo su SHA-256 en hex, que `GET /ordenes` nunca muestra); orden y código vencen a los 15 minutos. La respuesta no se guarda: la misma clave otra vez → 409 `syn.pc.alta_repetida` `{ codigo, mensaje, dispositivoId }`, sin el código (syn/0026). 422 `syn.dispositivo.nombre_repetido` (cuenta altas y renombres pendientes), `syn.dispositivo.tipo_no_valido`, `syn.datos_invalidos`; 404 `core.no_existe`; enlace suspendido 409 `syn.enlace.suspendido`; enlace `porEnlazar` 409 `syn.enlace.no_activo`, sin clave, orden ni bitácora (IT-825). La sucursal pide la licencia antes de crear la PC con ese id (tope lleno: orden `rechazada` con `core.licencia.tope_alcanzado`) (IT-693) | No |
| POST | `/pcs/{id}/codigo` | Igual (segundo factor, `no-store`), `{}` → 202 con la misma forma: «otro código» para una PC `pendiente` en la copia o «por crear» (su `altaPc` pendiente). Cancela las `altaPc` de esa PC aún no entregadas y emite otra; la sucursal anula los códigos vigentes al ejecutarla. Otro estado: 409 `syn.dispositivo.transicion_invalida` (IT-693) | No |
| GET | `/ordenes?sucursalId&estado` | sesión; `syn.enlace.administrar`. 200 `{ elementos: [{ id, sucursalId, tipo, estado, cuerpo, solicitadaPor, creadaEn, venceEn, entregadaEn, resueltaEn, detalle }] }`, las más recientes primero, tope de 500. `cuerpo` trae solo `dispositivoId`, `nombre`, `tipo` y `cajaId` (lista blanca; nunca `resumen`, IT-691). Una pendiente con `venceEn` pasado se muestra `vencida` (salvo `suspenderVenta` con su emergencia abierta). `estado` ∈ `pendiente`, `ejecutada`, `rechazada`, `vencida`, `cancelada` (otro: 422 `syn.orden.estado_no_valido`). `sucursalId` como en `/revisiones` (IT-656) | No |
| DELETE | `/ordenes/{id}` | sesión; `syn.enlace.administrar`. 200 con la orden en `cancelada` (no se borra) y bitácora `orden`/`cancelar`. Solo pendiente, vigente y sin entregar (`entregadaEn` nulo: ningún latido la incluyó); entregada, resuelta, vencida o `suspenderVenta`: 409 `syn.orden.transicion_invalida`. 404 y 403 como arriba (IT-656) | No |
| GET | `/emergencias` | sesión; `syn.emergencia.activar` (único, duda N6; `syn.estado.consultar` no basta). 200 `{ elementos: [{ sucursalId, nombre, estado, emergenciaId, epoca, abiertaEn, ultimoLatidoEn, ordenSuspender: { estado, entregadaEn } \| null }] }`: una fila por sucursal enlazada (no revocada) de `sucursalesPermitidas` con el permiso; `estado` ∈ `normal`, `emergencia`, `conciliando` (IT-679a) | No |
| GET | `/emergencias/{id}` | sesión; `syn.emergencia.activar`. 200 `{ id, sucursalId, nombre, estado, epoca, motivo, abiertaPor, abiertaEn, ultimoLatidoVisto, cerradaPor, cerradaEn, resultadoVerificacion, ordenSuspender: { id, estado, entregadaEn }, pasos: [] }`. De otra organización, fuera del alcance o inexistente: 404 `core.no_existe`; visible sin el permiso: 403 (IT-679a) | No |
| POST | `/sucursales/{id}/emergencia` `{ motivo }` | reciente (403 `portal.sesion.confirmar`, sin crear fila); `syn.emergencia.activar` en la sucursal. 201 `{ id, sucursalId, estado: "emergencia", epoca, motivo, abiertaPor, abiertaEn, ultimoLatidoVisto, ordenSuspender: { id } }` con `Location`; la sucursal sale de la ruta y la empresa del alcance, nunca del cuerpo; fuera del alcance, de otra organización o inexistente, 404 `core.no_existe`; visible sin el permiso, 403; 422 `syn.datos_invalidos` (motivo obligatorio, ≤ 500); 422 `syn.emergencia.no_configurada`; 409 `syn.emergencia.activa`; 409 `syn.emergencia.sucursal_en_linea`. Crea la orden `suspenderVenta` pendiente y la bitácora `emergencia`/`abrir` con el usuario del portal (IT-679b; CP-SYN-120 a 122) | No |
| POST | `/emergencias/{id}/cerrar` `{ motivo? }` | reciente (403 `portal.sesion.confirmar`); `syn.emergencia.activar` en la sucursal de la emergencia. 202 `{ id, sucursalId, estado: "conciliando", cerradaPor }`; cuerpo opcional (motivo ≤ 500). Idempotente por estado: ya `conciliando`, el mismo 202 sin otra transición ni bitácora (también a la vez, por el `FOR UPDATE`); desde `cerrada`, 409 `syn.emergencia.transicion_invalida`. Ajena, de otra organización o fuera del alcance, 404; visible sin el permiso, 403. Después, el desafío de emergencia responde 403 y el token vigente deja de valer (IT-679b; CP-SYN-124 a 126) | No |
| GET | `/sucursales/{id}/credenciales-emergencia` | sesión; `syn.emergencia.activar` en la sucursal. 200 `{ elementos: [{ usuarioId, nombreAcceso, estado, altaEn, altaPor, actualizadaEn, actualizadaPor }] }` (activas y de baja); nunca el resumen (IT-679a) | No |
| PUT | `/sucursales/{id}/credenciales-emergencia/{usuarioId}` `{ contrasena }` | reciente (403 `portal.sesion.confirmar`); `syn.emergencia.activar`. 200 `{ usuarioId, sucursalId, estado, version }`; la sucursal y la empresa salen de la ruta y del alcance, nunca del cuerpo; 422 `core.datos_invalidos` con la regla del portal; usuario de otra organización: 404. Bitácora `core_credencial_central`/`alta` con el usuario del portal, sin el resumen (IT-679a) | No |
| DELETE | `/sucursales/{id}/credenciales-emergencia/{usuarioId}` | sesión; `syn.emergencia.activar`. 200 `{ usuarioId, sucursalId, estado: "baja", version }`; cierra la sesión de emergencia abierta; repetida, 200 sin cambio ni otra bitácora; credencial de otra sucursal: 404 (IT-679a) | No |
| GET | `/cat/altas-urgentes?empresaId&sucursalId&motivo&pagina&tamano` | sesión; `syn.revision.resolver` (alcance de empresa) en la sucursal de alta (CAT, IT-687). 200 `{ datos: [{ id, empresaId, sucursalId, codigo, nombre, categoriaId, categoriaNombre, estado, revisionEstado, revisionMotivo, precio: { id, listaPrecioId, importe, vigenteDesde } \| null, nota, chocaCon: [{ conceptoId, codigo, nombre, por, valor }], creadoEn, version, costoReferencia? }], pagina, tamano, total }`: solo `por_revisar` de las sucursales del alcance con el permiso, por alta. `por` ∈ `codigo`, `codigoBarras`; `nota` es el motivo del precio abierto; `motivo` solo `codigo_repetido` (otro: 422 `core.datos_invalidos`). `empresaId` y `sucursalId` filtran: fuera del alcance o de otra organización, 404 `core.no_existe`; visible sin el permiso, 403. `costoReferencia` solo con `cat.costo.consultar` en esa sucursal | No |
| GET | `/cat/altas-urgentes/{id}` | sesión; `syn.revision.resolver` en la sucursal de alta. 200 con el mismo elemento, en cualquier estado de revisión (`por_revisar`, `adoptado`, `unido`); un concepto que no es alta urgente, ajeno, de otra organización o fuera del alcance: 404 `core.no_existe`; visible sin el permiso: 403 (IT-687) | No |
| GET | `/cat/politicas-precio-sucursal?empresaId&listaPrecioId&pagina&tamano` | sesión; `cat.precio.consultar` con alcance de empresa o en alguna sucursal de esa empresa dentro del alcance (CAT, IT-702, SPEC-CAT-002 §5). `empresaId` solo filtra y se cruza con el alcance; sin él, la única empresa de la sesión (con varias: 422 `core.datos_invalidos`, detalle `empresaId`). Empresa ajena o inexistente: 404 `core.no_existe`; visible sin el permiso: 403 | No |
| PUT | `/cat/politicas-precio-sucursal?empresaId` | sesión (sin segundo factor repetido, DEC-284); `cat.precio.administrar` con alcance de TODA la empresa (una asignación de sucursal da 403). Mismo cuerpo y errores que `PUT /cat/politicas-precio-sucursal` de la sucursal (§3); la empresa sale del alcance, nunca del cuerpo. Sin evento: la política viaja en la versión de la empresa (IT-702) | No |
| GET | `/cat/precios-sucursal?sucursalId&empresaId&conceptoId&listaPrecioId&fueraDePolitica&pagina&tamano` | sesión; `cat.precio.consultar` en esa sucursal (CAT, IT-703). `sucursalId` obligatoria (422 `core.datos_invalidos`); `empresaId`, si viene, debe ser la de la sucursal. Lee la copia del central, armada por el evento `cat.precio_sucursal.cambiado`; con `fueraDePolitica=true` responde los precios que hoy no se aplicarían, como la ruta de la sucursal. Nunca devuelve costo. Sucursal ajena, inexistente o de otra empresa: 404 `core.no_existe`; visible sin el permiso: 403 | No |
| GET | `/cat/listas-precio?empresaId` | sesión; `cat.precio.consultar` con alcance de empresa o en alguna sucursal visible de esa empresa (el gerente de sucursal consulta los nombres de su empresa; CAT, IT-703). 200 `{ datos: [{ id, nombre, activa }] }` (sin moneda, impuesto ni costo), para los filtros del portal. 404 `core.no_existe` (empresa ajena o inexistente) y 403 como arriba | No |
| GET | `/cat/categorias?empresaId` | Igual que `/cat/listas-precio`: 200 `{ datos: [{ id, nombre, padreId }] }` (CAT, IT-703) | No |
| GET | `/existencias?empresaId&q&conceptoId&sucursalId&pagina&tamano` | sesión; `inv.existencia.consultar` por sucursal (INV, IT-741; SPEC-SYN-003 §6 y §7.4). Pide `conceptoId` o `q` (2 caracteres o más; texto de `IConceptos.BuscarIdsPorTextoAsync`, 50 como máximo): si no, 422 `core.datos_invalidos` campo `q`. `empresaId` como en `/auditoria` (única de la sesión si falta; varias, 422; ajena, 404); `sucursalId` ajena 404, visible sin el permiso 403. Incluye solo las sucursales con el permiso; ninguna, 403. 200 `{ datos: [{ conceptoId, codigo, nombre, sucursales: [{ sucursalId, nombre, disponible, hayExistencia, actualizadoEn }] }], pagina, tamano, total, frescura: [{ sucursalId, aplicadoHasta, ultimaConexion, estado }] }`. `frescura` (IT-761, NFR-SIN-03) trae cada sucursal visible, también con la página vacía; `estado` es el de SYN (`alDia`, `atrasada`, `sinConexion`, `conError`, `actualizacionNecesaria`, `sinEnlace`); sin enlace, `aplicadoHasta` y `ultimaConexion` van `null`. `disponible` = `GREATEST(SUM(existencia - reservado), 0)` de los almacenes vendibles y activos, sin tránsito (BR-INV-007), solo con `inv.existencia.consultar_red_cantidad` de alcance de empresa (DEC-243); sin él, `null` y `hayExistencia`. `actualizadoEn` = el `actualizado_en` más reciente de los saldos sumados. Una sucursal sin saldo para el concepto no aparece. Sin costos | No |
| GET | `/versiones?ambito&empresaId&pagina&tamano` | sesión; `syn.version.publicar` o `syn.estado.consultar` (ambos de alcance de empresa: una asignación de sucursal da 403). 200 `{ datos: [{ numero, nota, tamano, restauradaDe, publicadaEn, publicadaPor }], pagina, tamano, total }`, de la más nueva a la más vieja. `empresaId` ausente: la única de la sesión (si alcanza varias, 422 `syn.datos_invalidos`); de otra organización o inexistente, 404 `core.no_existe`; `ambito` distinto de `empresa`/`automotriz`, 422 `syn.datos_invalidos`. Solo lee (IT-688, enmienda de la política de precios E5 y E9) | No |
| GET | `/versiones/borrador/diferencias?ambito&empresaId&pagina&tamano` | sesión; `syn.version.publicar` con alcance de empresa (403 visible sin él; 404 ajena). 200 `{ ambito, empresaId, huellaDelBorrador, base: { numero, publicadaEn } \| null, secciones: [{ seccion, resumen: { altas, cambios, bajas } }], faltantes: [DetalleError], cat: { conceptosNuevos, conceptosDesactivados, precios: [{ conceptoId, concepto: { codigo, nombre }, listaPrecioId, anterior, nuevo, variacionPct, vigenteDesde }], politicas: [{ listaPrecioId, categoriaId, antes, despues, vigenteDesde }], proporcionDePreciosQueCambian, pagina: { pagina, tamano, totalConceptosNuevos, totalConceptosDesactivados, totalPrecios } } }`. Base = la última publicada del ámbito; huella = SHA-256 de `ambito\n` + `ambitoDelBloque:resumenHex\n` por bloque, sin número, autor ni fecha (nula si hay faltantes, que son los de 422 `syn.version.no_publicable`). Las listas de `cat` se paginan (tope 200); `proporcionDePreciosQueCambian` es una fracción de 0 a 1. Sin `cat.costo.consultar` no sale `costoReferencia` ni cuenta un cambio solo de costo. Las secciones sin comparador usan el respaldo genérico por `id`. No escribe ni consume número (IT-688, E3, E4 y E9) | No |
| GET | `/versiones/{numero}/sucursales?ambito&empresaId` | sesión; `syn.version.publicar` o `syn.estado.consultar`, como `/versiones`. 200 `{ ambito, numero, elementos: [{ sucursalId, nombre, estado, motivo, actualizadoEn }] }` por cada sucursal visible de la empresa; `estado` ∈ `activa`, `rechazada` (con `motivo`) o nulo si aún no informa. Versión inexistente o de otra empresa, 404 `core.no_existe` (IT-688, E5) | No |
| POST | `/versiones?empresaId` | sesión con segundo factor reciente (`portal.sesion.confirmar`); `syn.version.publicar` con alcance de empresa (403 visible sin él, incluida la asignación de sucursal; 404 `core.no_existe` ajena). Cuerpo `{ ambito, nota, huellaDelBorrador }` (huella de 64 hexadecimales del GET de diferencias; nota de 1 a 500, recortada). 201 `{ numero, nota, tamano, restauradaDe, publicadaEn, publicadaPor }` (la forma de un elemento de `/versiones`); si la huella es la de la ÚLTIMA publicada del ámbito, 200 con esa versión sin número. Faltantes, 422 `syn.version.no_publicable`; el borrador cambió desde el GET, 409 `syn.version.borrador_cambio` sin consumir número; datos inválidos, 422 `syn.datos_invalidos`. Una transacción: bloquea el contador, compara, exporta, calcula la huella sobre esa exportación, numera, firma y guarda `huella_borrador` y bitácora `version`/`publicar`. Sin `Idempotency-Key`: la huella hace la repetición segura (IT-701, enmienda de la política de precios E3 y E5) | No (huella) |
| POST | `/versiones/{numero}/restaurar?empresaId&ambito` | como `POST /versiones`. Cuerpo `{ nota }`. 201, mismo cuerpo, con `restauradaDe = numero`: número nuevo con las partes de `numero` y la huella de esas partes; no cambia el borrador, así que las diferencias siguientes muestran lo que se deshizo. Si la última ya tiene ese contenido, 200 con ella sin número. Número inexistente o de otra empresa, 404 `core.no_existe` (IT-701, E5) | No (huella) |
| POST | `/cat/altas-urgentes/{id}/adoptar` | sesión de portal; `syn.revision.resolver` (constante `Permiso` de `RutasDeAltasUrgentesDelPortal.cs`; el mapeo no usa `ConPermiso`, según `Catalogo/LEEME.md` lo exige el caso de uso `RevisarAltasUrgentes`, sin cotejar línea a línea) | No |
| POST | `/cat/altas-urgentes/{id}/unir` | sesión de portal; `syn.revision.resolver` (mismo caso que `adoptar`) | No |

**Alcance (IT-614, §8.5):** la organización sale de la sesión; las sucursales y la empresa, de las asignaciones de rol de la persona (todas las de su organización si administra la organización). `empresaId` y los identificadores de la ruta son filtros: ajeno o inexistente responde 404 `core.no_existe`; visible sin el permiso, 403 `core.permiso.denegado`. Los permisos que exigen alcance de empresa (DEC-099) no los da una asignación de sucursal. El operador de la plataforma no ve datos del negocio. Una prueba recorre todas las rutas con dos organizaciones (`PortalAlcancePruebas`): una ruta nueva sin su caso la hace fallar.

La primera invitación la emite el comando del central `crear-operador --correo C --organizacion ID`; la del primer administrador de una organización, `invitar-administrador --correo C (--organizacion ID | --nombre N | --ficha -)` (con `--nombre`, crea la organización si no hay otra con ese nombre; con `--ficha -`, IT-727c, lee la ficha de adopción de la entrada estándar y crea la organización con su identificador; si ya existe con ese identificador y nombre, solo invita y lo avisa).

### Planeado, sin rutas en el código

Las rutas de `/tal/*` de §6 que no están en la tabla de TAL de arriba (citas, tablero, expediente de unidad y garantías); de la sincronización (`/syn/*` de SPEC-SYN-002 a 004), lo que no está en la tabla de SYN. Lo descrito para esos recursos en §3 a §6 es contrato **planeado**, no existente.

### Reportes construidos (`GET /api/v1/rep/{reporte}`)

29 reportes (26 más los 3 de CRM de IT-509): 18 de ventas, inventario, caja, cartera, margen y excepciones, 3 de compras, 2 de por pagar y 3 de traspasos. Ventas (`ventas`, `descuentos`, `descuentos-autorizados`, `devoluciones`, `mas-vendidos`, `vendedores`; permiso `rep.ventas.consultar`, o `rep.ventas.consultar_propias` con alcance propio), inventario (`existencias`, `por-agotarse`, `sin-movimiento`, `kardex-resumido`, `negativos`, `reservas`; `rep.inventario.consultar`), caja y cartera (`cortes`, `cobros`, `cartera`; `rep.caja.consultar`, o `rep.caja.consultar_propios` en los de caja). Además, `margenes` y `ventas-bajo-margen` (`rep.margen.consultar`; sin `cat.costo.consultar` no viajan costo ni margen) y `excepciones` (`core.bitacora.consultar`). Exportación: `?formato=xlsx|pdf` (§8). Indicadores de CRM (IT-509, SPEC-REP-002 §5.4; módulo `crm`, permiso `rep.crm.consultar`, al momento): `crm-oportunidades`, `crm-sin-compra?dias=N` y `crm-por-vencer?dias=N`; `crm-sin-compra` sin el módulo de compras habilitado responde 403 `core.modulo.deshabilitado`. `cartera` trae además `saldoDeSaldosIniciales` (columna y total): la parte de `saldo` que viene de saldos iniciales (SPEC-FIN-001 T-SI-4).
IT-466 (REP-002 §5.1, parte de compras; 3 reportes, módulo `com`, permiso `rep.compras.consultar`): `compras-proveedor` (periodo), `pendientes-recibir` y `ordenes-abiertas` (al momento; `tipo=requisicion|orden`, otro valor da 422). Los importes llevan `cat.costo.consultar`. IT-469 (REP-002 §5.1, módulo `fin`, permiso `rep.pagar.consultar`, al momento): `GET /rep/por-pagar` (`proveedorId`, `soloVencidos`) devuelve proveedor, documentos, saldo, porVencer, vencido, diasMaximo y saldoAFavor. `GET /rep/antiguedad` (`tipo=pagar|cobrar`, `corte=yyyy-MM-dd` no futuro) devuelve tercero, porVencer, `rango1..N`, fueraDeRango y saldo; `cobrar` exige también `rep.caja.consultar` (403). Sin rangos válidos (contiguos: sin huecos ni traslapes, el último puede ser abierto) en el parámetro `rep.antiguedad.rangos`: 422 `rep.antiguedad.sin_rangos`. `tipo` inválido o `corte` futuro: 422.
IT-475 (REP-002 §5.2, módulo `inv`, permiso `rep.inventario.consultar`): `GET /rep/traspasos` (periodo por `enviado_en`; filtros `estado`, `sucursalDestinoId`, `conceptoId`), `GET /rep/en-transito` (al momento) y `GET /rep/diferencias-traspaso` (periodo por `cerrado_en`). Las columnas `costoEnvio`, `valorFaltante` y `valorDanado` y sus totales llevan `cat.costo.consultar`. `sucursalDestinoId` inexistente o de otra empresa: 404 `core.no_existe`; `estado` inválido: 422 `rep.datos.invalidos`. «Existencia en red» no es de este bloque (permiso `inv.existencia.consultar`).
IT-581 (SPEC-TAL-005 §5.2; módulo `tal`, permiso `rep.taller.consultar`): `GET /rep/taller?desde&hasta` (sin periodo, del día 1 del mes a hoy; con uno solo de los dos, 422 `rep.periodo.requerido`). Respuesta: `hoy`, `periodo`, `moneda`, `abiertas[{estado,total}]`, `terminadas`, `pendientes{numero,importe,elementos[{presupuestoId,ordenId,folio,cliente,importe,moneda,enviadoEn,dias}]}`, `cumplimiento{numerador,denominador,razon}` y `avisos`. `abiertas` y `pendientes` son al momento. `razon` es nula sin denominador. Sin `tal.importe.consultar` no viaja ningún `importe` ni `moneda` de línea. `pendientes.importe` suma solo la moneda de la empresa; las demás dan el aviso `rep.taller.otras_monedas`. Sin el módulo `tal`, 403 `core.modulo.deshabilitado`. Sin exportación.

IT-803 (SPEC-REP-002 §5.3, indicadores 7 y 8; módulo `tal`, permiso `rep.taller.consultar`, periodo): `GET /rep/taller-7` (ingresos por mano de obra, líneas de servicio) y `GET /rep/taller-8` (ingresos por refacciones, líneas de producto), de los documentos nacidos de órdenes, con la venta neta del reporte `ventas` (DEC-160, DEC-161). Filtros `desde` y `hasta` obligatorios. Columnas `importe` (moneda) y `documentos`; sin `tal.importe.consultar` se omite `importe`. Sin el módulo `tal`, 403 `core.modulo.deshabilitado`. Fórmulas propuestas, pendientes de validación de negocio (CP-REP-54).

## 11. Códigos de error construidos, por módulo

Tomados de `Errores*.cs` de cada módulo (`*.Dominio`; FIS, de `Fiscal.Aplicacion`), comparados el 2026-12-04 (IT-188). Los `core.*` comunes (`core.datos_invalidos`, `core.no_existe`, `core.permiso.denegado`, `core.version_obsoleta`, `core.peticion_mal_formada`) los comparten todos los módulos y no se repiten. Los `BR-…` son reglas de negocio citadas como código.

| Módulo | Códigos |
|---|---|
| Portal (CORE, solo central) | `portal.acceso.espera`, `portal.acceso.no_valido`, `portal.contrasena.no_cumple_politica`, `portal.invitacion.no_valida`, `portal.invitacion.usada` (IT-804), `portal.marca.no_valida`, `portal.segundo_factor.codigo_no_valido`, `portal.segundo_factor.requerido`, `portal.sesion.confirmar`, `portal.sesion.requerida` (IT-586) |
| Automotriz | `aut.aplicacion.posicion_o_lado_no_valido`, `aut.aplicacion.referencia_no_valida`, `aut.aplicacion.repetida`, `aut.aplicacion.transicion_invalida`, `aut.busqueda.sin_criterio`, `aut.catalogo.de_plataforma`, `aut.configuracion.motor_requerido`, `aut.numero.repetido`, `aut.numero.vacio`, `aut.paquete.columna_faltante`, `aut.paquete.concepto_no_existe`, `aut.paquete.fila_repetida`, `aut.paquete.referencia_no_valida`, `aut.paquete.valor_no_valido`, `aut.referencia.ciclo_de_sustitucion`, `aut.referencia.consigo_misma`, `aut.referencia.repetida`, `aut.unidad.configuracion_no_valida`, `aut.unidad.numero_serie_repetido`, `aut.unidad.serie_no_estandar`, `aut.unidad.unidad_en_baja`, `aut.version.archivo_demasiado_grande`, `aut.version.archivo_no_valido`, `aut.version.con_errores`, `aut.version.en_proceso`, `aut.version.incompleta`, `aut.version.motivo_requerido`, `aut.version.numero_con_otro_contenido`, `aut.version.numero_no_valido`, `aut.version.pendiente`, `aut.version.transicion_invalida`, `aut.vinculo.concepto_no_valido`, `aut.vinculo.parte_no_valida`, `aut.vinculo.repetido` |
| Caja | `BR-POS-001`, `BR-POS-002`, `BR-POS-005`, `pos.arqueo.ya_registrado`, `pos.caja.clave_repetida`, `pos.caja.con_turno_abierto`, `pos.caja.dispositivo_ya_asignado`, `pos.caja.inactiva`, `pos.caja.no_corresponde_a_la_terminal`, `pos.cobro.documento_tipo_no_valido`, `pos.cobro.excede_saldo`, `pos.corte.ya_registrado`, `pos.movimiento.excede_efectivo`, `pos.movimiento.motivo_requerido`, `pos.movimiento.ya_registrado`, `pos.pago.forma_no_valida`, `pos.pago.referencia_no_valida`, `pos.pago.ya_registrado`, `pos.reembolso.excede_efectivo`, `pos.reembolso.excede_pagado`, `pos.reembolso.forma_no_permitida`, `pos.reembolso.orden_no_valido`, `pos.turno.de_dia_anterior`, `pos.turno.motivo_requerido`, `pos.turno.no_abierto`, `pos.turno.no_es_el_ultimo`, `pos.turno.transicion_invalida`, `pos.turno.usuario_con_turno_abierto`, `ven.documento.cambio_mayor_al_efectivo`, `ven.documento.ya_confirmado`, `pos.caja.dispositivo_invalido` |
| Catalogo | `cat.alta_urgente.sin_central`, `cat.categoria.ciclo`, `cat.categoria.clave_repetida`, `cat.clasificacion.en_uso`, `cat.codigo.repetido`, `cat.concepto.cambio_unidad_con_operaciones`, `cat.concepto.codigo_repetido`, `cat.concepto.motivo_requerido`, `cat.concepto.referencia_no_valida`, `cat.concepto.sin_existencias`, `cat.concepto.sustituto_no_valido`, `cat.concepto.sustituto_requerido`, `cat.concepto.transicion_invalida`, `cat.equivalencia.repetida`, `cat.importacion.archivo_demasiado_grande`, `cat.importacion.archivo_no_valido`, `cat.importacion.con_errores`, `cat.importacion.fila_repetida`, `cat.importacion.simulacion_obsoleta`, `cat.importacion.simulacion_requerida`, `cat.impuesto.clave_repetida`, `cat.lista.clave_repetida`, `cat.lista.impuesto_no_modificable`, `cat.lista.inactiva`, `cat.lista.moneda_no_valida`, `cat.marca.clave_repetida`, `cat.margen.alcance_no_valido`, `cat.precio.cambio_masivo_vacio`, `cat.precio.concepto_no_valido`, `cat.precio.negativo`, `cat.precio.no_cancelable`, `cat.precio.simulacion_obsoleta`, `cat.precio.simulacion_requerida`, `cat.precio.sin_cambio`, `cat.precio.vigencia_en_el_pasado`, `cat.precio.vigencia_traslape`, `cat.unidad.clave_repetida`, `cat.unidad.conversion_invalida` |
| Compras | `BR-CAT-005`, `BR-COM-003`, `com.almacen.no_definido`, `com.almacen.no_valido`, `com.compra.cancelada`, `com.compra.cerrada`, `com.compra.con_recepciones`, `com.compra.documento_repetido`, `com.compra.linea_no_es_de_la_compra`, `com.compra.recibida`, `com.compra.sin_lineas`, `com.compra.transicion_invalida`, `com.compra.ya_registrada`, `com.concepto.inactivo`, `com.devolucion.recepcion_no_valida`, `com.devolucion.sin_existencia`, `com.devolucion.sin_lineas`, `com.devolucion.ya_registrada`, `com.inventarios.modulo_no_disponible`, `com.producto_proveedor.codigo_repetido`, `com.producto_proveedor.repetido`, `com.proveedor.bloqueado`, `com.proveedor.no_valido`, `com.recepcion.correccion_afecta_reservas`, `com.recepcion.correccion_sin_existencia`, `com.recepcion.no_corregible`, `com.recepcion.sin_lineas`, `com.recepcion.ya_registrada`, `com.compra.de_orden`, `com.cotizacion_proveedor.estado_no_valido`, `com.cotizacion_proveedor.ya_registrada`, `com.documento_proveedor.con_pagos`, `com.documento_proveedor.estado_no_valido`, `com.documento_proveedor.fin_no_disponible`, `com.documento_proveedor.origen_no_valido`, `com.documento_proveedor.origen_ya_documentado`, `com.documento_proveedor.repetido`, `com.documento_proveedor.ya_registrada`, `com.orden.con_recepciones`, `com.orden.estado_no_valido`, `com.orden.linea_no_valida`, `com.orden.sin_lineas`, `com.orden.ya_registrada`, `com.requisicion.estado_no_valido`, `com.requisicion.sin_lineas`, `com.requisicion.ya_registrada` (IT-564) |
| Core | `core.asignacion.alcance_excede_el_propio`, `core.asignacion.fuera_de_la_empresa`, `core.asignacion.permiso_exige_alcance_de_empresa`, `core.asignacion.repetida`, `core.empresa.identificador_fiscal_repetido`, `core.empresa.ultimo_administrador`, `core.organizacion.nombre_repetido`, `core.rol.escalada_de_permisos`, `core.rol.nombre_repetido`, `core.rol.permiso_desconocido`, `core.rol.semilla_no_editable`, `core.sesion.credenciales_o_acceso_no_validos`, `core.sesion.no_valida`, `core.sucursal.codigo_repetido`, `core.sucursal.es_la_de_la_sesion`, `core.sucursal.suspension_impedida`, `core.sucursal.transicion_invalida`, `core.usuario.bloqueo_puesto_por_administrador`, `core.usuario.contrasena_no_cumple_politica`, `core.usuario.no_bloqueado`, `core.usuario.nombre_acceso_ambiguo`, `core.usuario.nombre_acceso_repetido`, `core.usuario.transicion_invalida`, `core.empresa.zona_con_operacion`, `core.identidad.no_es_unica`, `core.identidad.sucursal_local_distinta` (IT-727a; solo comando de la sucursal, sin ruta), `core.adopcion.identificador_en_uso`, `core.adopcion.linea_base_pendiente`, `core.adopcion.organizacion_con_datos` (IT-727c) |
| Core (transversales) | `core.archivo.demasiado_grande`, `core.archivo.disco_lleno`, `core.archivo.entidad_no_permitida`, `core.archivo.tipo_no_permitido`, `core.autorizacion.autoautorizacion_no_permitida`, `core.autorizacion.limite_insuficiente`, `core.autorizacion.motivo_requerido`, `core.autorizacion.no_valida`, `core.autorizacion.transicion_invalida`, `core.catalogo.clave_repetida`, `core.catalogo.en_uso`, `core.idempotencia.cuerpo_distinto`, `core.modulo.dependencia_faltante`, `core.modulo.obligatorio`, `core.modulo.procesos_abiertos`, `core.modulo.requerido_por`, `core.parametro.fuera_de_rango`, `core.parametro.nivel_no_permitido`, `core.parametro.tipo_invalido`, `core.serie.con_folios`, `core.serie.no_disponible`, `core.serie.prefijo_repetido`, `core.serie.repetida`, `core.serie.retroceso_no_permitido`, `core.catalogo.efectivo_con_turnos_abiertos`, `core.catalogo.tipo_no_declarado`, `core.parametro.referencia_invalida` |
| CRM | `crm.contacto.no_valido`, `crm.etapa.en_uso`, `crm.oportunidad.motivo_requerido`, `crm.oportunidad.transicion_invalida`, `crm.relacionado.no_valido`, `crm.tarea.fecha_pasada`, `crm.tarea.responsable_no_valido`, `crm.tarea.resultado_requerido`, `crm.tarea.transicion_invalida`, `crm.tercero.no_valido`, `crm.tercero.publico_general`, `crm.segmento.criterio_no_valido`, `crm.segmento.demasiado_grande` (IT-564) |
| Finanzas | `fin.abono.cambio_excede_efectivo`, `fin.abono.cliente_no_valido`, `fin.abono.descuento_no_convertible`, `fin.abono.descuento_no_liquida`, `fin.abono.devuelto_a_saldo_favor`, `fin.abono.documento_no_es_del_cliente`, `fin.abono.excede_adeudo`, `fin.abono.excede_saldo`, `fin.abono.saldo_favor_usado`, `fin.abono.sin_adeudo`, `fin.abono.ya_registrado`, `fin.abono.ya_revertido`, `fin.credito.cancelada`, `fin.credito.cliente_no_valido`, `fin.credito.motivo_requerido`, `fin.credito.sin_linea`, `fin.documento_cobrar.no_existe`, `fin.documento_cobrar.ya_registrado`, `fin.saldo_favor.cliente_no_valido`, `fin.saldo_favor.destino_con_datos_distintos`, `fin.saldo_favor.insuficiente`, `fin.saldo_favor.ya_registrado`, `fin.saldo_inicial.archivo_demasiado_grande`, `fin.saldo_inicial.archivo_no_valido`, `fin.saldo_inicial.cliente_no_encontrado`, `fin.saldo_inicial.con_aplicaciones`, `fin.saldo_inicial.con_errores`, `fin.saldo_inicial.fecha_corte_no_valida`, `fin.saldo_inicial.fecha_posterior_al_corte`, `fin.saldo_inicial.operacion_repetida`, `fin.saldo_inicial.referencia_repetida`, `fin.saldo_inicial.simulacion_obsoleta`, `fin.saldo_inicial.simulacion_requerida`, `fin.saldo_inicial.totales_no_cuadran`, `fin.saldo_inicial.totales_requeridos`, `fin.saldo_inicial.transicion_invalida`, `fin.saldo_inicial.vence_anterior`, `fin.saldo_inicial.ya_cargado`, `fin.pago_proveedor.documento_no_es_del_proveedor`, `fin.pago_proveedor.excede_adeudo`, `fin.pago_proveedor.excede_saldo`, `fin.pago_proveedor.forma_no_valida`, `fin.pago_proveedor.proveedor_no_valido`, `fin.pago_proveedor.sin_adeudo`, `fin.pago_proveedor.ya_registrado`, `fin.pago_proveedor.ya_revertido`, `fin.por_pagar.con_aplicaciones`, `fin.por_pagar.excede_saldo`, `fin.por_pagar.no_abierto`, `fin.por_pagar.origen_con_datos_distintos`, `fin.por_pagar.proveedor_no_valido`, `fin.saldo_favor_proveedor.insuficiente`, `fin.saldo_favor_proveedor.no_coincide`, `fin.saldo_favor_proveedor.ya_registrado`, `fin.saldo_favor_proveedor.ya_revertido` (IT-564) |
| Fiscal | `BR-CAT-006`, `BR-FIS-001`, `BR-FIS-002`, `BR-FIS-005`, `fis.cancelacion.motivo_no_valido`, `fis.catalogo.archivo_no_valido`, `fis.catalogo.no_cargado`, `fis.certificado.contrasena_incorrecta`, `fis.certificado.de_otro_rfc`, `fis.certificado.no_corresponde`, `fis.certificado.no_disponible`, `fis.certificado.no_es_de_sello`, `fis.certificado.transicion_invalida`, `fis.certificado.vencido`, `fis.certificado.ya_registrado`, `fis.comprobante.con_relacionados`, `fis.comprobante.no_descargado`, `fis.comprobante.sin_timbrar`, `fis.comprobante.sustitucion_en_curso`, `fis.comprobante.transicion_no_valida`, `fis.comprobante.ya_enviado`, `fis.comprobante.ya_registrado`, `fis.documento.cancelado`, `fis.documento.credito_no_habilitado`, `fis.documento.devuelto_por_completo`, `fis.documento.moneda_no_admitida`, `fis.documento.pendiente_de_cobro`, `fis.emisor.incompleto`, `fis.forma_pago.requerida`, `fis.global.a_credito`, `fis.global.con_comprobante`, `fis.global.periodo_abierto`, `fis.global.periodo_no_valido`, `fis.global.periodo_ya_emitido`, `fis.global.propuesta_desactualizada`, `fis.global.sin_documentos`, `fis.global.sin_periodicidad`, `fis.global.total_en_cero`, `fis.nota_credito.en_espera`, `fis.nota_credito.ya_reintentada`, `fis.nota_credito.ya_viva`, `fis.proveedor.credencial_incompleta`, `fis.proveedor.no_admitido`, `fis.proveedor.no_configurado`, `fis.receptor.no_es_el_cliente`, `fis.receptor.publico_en_general` |
| Inventarios | `BR-CAT-005`, `BR-INV-003`, `BR-INV-004`, `BR-INV-006`, `inv.ajuste.autoautorizacion_no_permitida`, `inv.ajuste.motivo_requerido`, `inv.ajuste.sin_lineas`, `inv.ajuste.transicion_invalida`, `inv.ajuste.ya_registrado`, `inv.almacen.clave_repetida`, `inv.almacen.con_existencia`, `inv.almacen.con_negativos_pendientes`, `inv.almacen.no_vendible`, `inv.apertura.archivo_no_valido`, `inv.apertura.con_errores`, `inv.apertura.concepto_con_movimientos`, `inv.apertura.simulacion_obsoleta`, `inv.apertura.simulacion_requerida`, `inv.compensacion.afecta_reservas`, `inv.compensacion.excede_original`, `inv.conteo.ajuste_posterior`, `inv.conteo.alcance_vacio`, `inv.conteo.autorizacion_del_contador`, `inv.conteo.motivo_requerido`, `inv.conteo.producto_en_otro_conteo`, `inv.conteo.recaptura_requerida`, `inv.conteo.sin_capturas`, `inv.conteo.transicion_invalida`, `inv.movimiento.costo_requerido`, `inv.movimiento.no_existe`, `inv.movimiento.origen_con_datos_distintos`, `inv.producto_almacen.rango_invalido`, `inv.reserva.excede_pendiente`, `inv.reserva.motivo_requerido`, `inv.reserva.no_existe`, `inv.reserva.transicion_invalida`, `inv.traspaso.cantidad_mayor_disponible`, `inv.traspaso.cantidad_mayor_solicitada`, `inv.traspaso.concepto_repetido`, `inv.traspaso.motivo_requerido`, `inv.traspaso.origen_igual_destino`, `inv.traspaso.recibido_mayor_enviado`, `inv.traspaso.sin_lineas`, `inv.traspaso.transicion_invalida`, `inv.traspaso.ya_registrado`, `inv.ubicacion.ciclo`, `inv.ubicacion.clave_repetida`, `inv.ubicacion.nivel_no_valido`, `inv.verificacion.origen_inconsistente`, `inv.verificacion.producto_en_conteo`, `inv.ajuste.recepcion_posterior_sin_conciliar` (IT-564) |
| Reportes | `core.modulo.deshabilitado`, `rep.alcance.no_permitido`, `rep.consulta.demasiado_amplia`, `rep.moneda.mezclada`, `rep.periodo.excede_maximo`, `rep.periodo.invertido`, `rep.periodo.requerido`, `rep.alcance.demasiadas_filas`, `rep.exportacion.caducada`, `rep.exportacion.demasiadas_en_curso`, `rep.exportacion.demasiadas_filas`, `rep.exportacion.error_interno`, `rep.exportacion.intentos_agotados`, `rep.exportacion.no_lista`, `rep.exportacion.permiso_perdido`, `rep.exportacion.usuario_inactivo` |
| Sincronizacion | `syn.version.activacion_fallida`, `syn.version.borrador_cambio` (IT-701), `syn.version.firma_no_valida`, `syn.version.indice_no_valido`, `syn.version.no_existe`, `syn.version.no_publicable`, `syn.version.no_soportada`, `syn.version.no_valida`, `syn.version.resumen_distinto`, `syn.version.sin_clave_de_firma` (IT-503), `syn.activacion.no_valida`, `syn.aplicacion.operacion_detenida` (aplicación interna, sin ruta en `main`), `syn.datos_invalidos`, `syn.desafio.demasiados_intentos`, `syn.dispositivo.es_el_de_la_sesion`, `syn.dispositivo.nombre_repetido`, `syn.dispositivo.tipo_no_valido`, `syn.dispositivo.transicion_invalida`, `syn.dispositivo.ya_activada`, `syn.peticion_mal_formada`, `syn.enlace.alta_no_valida`, `syn.enlace.alta_rechazada`, `syn.enlace.central_no_disponible`, `syn.enlace.demasiadas_llamadas`, `syn.enlace.demasiados_desafios`, `syn.enlace.identidad_distinta`, `syn.enlace.identidad_no_coincide`, `syn.enlace.modo_no_valido`, `syn.enlace.no_activo` (IT-825), `syn.enlace.no_valido`, `syn.enlace.revocado`, `syn.enlace.suspendido`, `syn.enlace.transicion_invalida`, `syn.enlace.url_no_segura`, `syn.enlace.ya_enlazada`, `syn.linea_base.cerrada`, `syn.linea_base.incompleta`, `syn.linea_base.no_aplica`, `syn.linea_base.no_cuadra`, `syn.linea_base.no_existe`, `syn.linea_base.ocupada`, `syn.linea_base.parte_distinta`, `syn.linea_base.resumen_distinto`, `syn.linea_base.sin_exportadores`, `syn.linea_base.ya_hay_envio`, `syn.lote.epoca`, `syn.lote.hueco`, `syn.lote.no_valido`, `syn.lote.secuencia_usada`, `syn.revision.accion_no_valida`, `syn.revision.no_descartable`, `syn.revision.nota_obligatoria`, `syn.revision.ocupada`, `syn.revision.ya_resuelta` (rutas del portal, IT-654) |
| Taller | `tal.almacen.no_definido`, `tal.archivo.no_valido`, `tal.asignacion.motivo_requerido`, `tal.asignacion.no_retirable`, `tal.asignacion.ya_registrada`, `tal.bahia.codigo_repetido`, `tal.bahia.inactiva`, `tal.bahia.ocupada`, `tal.cita.no_valida`, `tal.cliente.bloqueado`, `tal.cliente.no_valido`, `tal.hallazgo.no_abierto`, `tal.hallazgo.ya_presupuestado`, `tal.hallazgo.ya_registrado`, `tal.linea.mano_obra_libre_no_configurada`, `tal.linea.no_editable`, `tal.linea.precio_no_admitido`, `tal.linea.ya_registrada`, `tal.lista.no_vigente`, `tal.lista.repetida`, `tal.orden.estado_no_admitido`, `tal.orden.transicion_invalida`, `tal.orden.ya_abierta`, `tal.presupuesto.borrador_abierto`, `tal.presupuesto.desactualizado`, `tal.presupuesto.estado_no_valido`, `tal.presupuesto.sin_borrador`, `tal.presupuesto.sin_lineas`, `tal.presupuesto.vigencia_no_configurada`, `tal.presupuesto.ya_registrado`, `tal.recepcion.cambio`, `tal.recepcion.lectura_menor`, `tal.recepcion.sin_aceptacion`, `tal.recepcion.ya_aceptada`, `tal.tecnico.con_trabajo_abierto`, `tal.tecnico.inactivo`, `tal.tecnico.usuario_no_valido`, `tal.tecnico.ya_registrado`, `tal.unidad.con_orden_abierta`, `tal.unidad.no_valida`, `tal.actividad.tramo_traslapado`, `tal.actividad.transicion_invalida`, `tal.actividad.ya_registrada`, `tal.asignacion.actividad_abierta`, `tal.asignacion.requerida`, `tal.autorizacion.linea_con_trabajo`, `tal.autorizacion.sin_lineas`, `tal.autorizacion.ya_registrada`, `tal.devolucion.entrega_no_valida`, `tal.diagnostico.cargo_no_configurado`, `tal.entrega_refaccion.ya_registrada`, `tal.linea.con_trabajo_hecho`, `tal.orden.trabajo_incompleto`, `tal.presupuesto.vencido`, `tal.presupuesto.version_abierta`, `tal.presupuesto.version_no_vigente`, `tal.refaccion.almacen_distinto`, `tal.refaccion.nada_pendiente`, `tal.refaccion.no_requerida_excede`, `tal.sustitucion.excede_pendiente`, `tal.sustitucion.mismo_concepto`, `tal.sustitucion.ya_registrada`, `tal.tecnico.con_actividad_en_curso`, `tal.tecnico.no_asignado`, `BR-TAL-003`, `BR-TAL-004`, `BR-TAL-008`, `BR-TAL-009`, `BR-TAL-017`, `BR-TAL-021`, `tal.orden.anticipo_pendiente`, `tal.orden.cancelacion.autorizar`, `tal.consumo_no_cobrado.autorizar`, `BR-INV-006`, `BR-CAT-005`, `BR-TAL-018`, `BR-TAL-020`, `BR-TER-004`, `tal.calidad.prueba_incorrecta`, `tal.calidad.retrabajo_requerido`, `tal.calidad.sin_contenido`, `tal.calidad.ya_aprobada`, `tal.calidad.ya_registrada`, `tal.devolucion.consumo_clasificado` (IT-564) |
| Terceros | `ter.importacion.archivo_no_valido`, `ter.importacion.archivo_demasiado_grande`, `ter.importacion.simulacion_requerida`, `ter.importacion.simulacion_obsoleta`, `ter.importacion.con_errores` (lleva `importacionId`); por fila `ter.importacion.fila_repetida`, `ter.importacion.coincidencia_ambigua`; advertencias `ter.importacion.posible_duplicado`, `ter.importacion.ficha_incompleta`, `ter.importacion.tercero_inactivo`; `ter.clasificacion.clave_repetida`, `ter.condicion.lista_no_existe`, `ter.condicion.moneda_no_valida`, `ter.condicion.porcentaje_fuera_de_rango`, `ter.condicion.rol_no_asignado`, `ter.condicion.tope_fuera_de_rango`, `ter.condicion.vendedor_no_valido`, `ter.condicion.vigencia_incoherente`, `ter.contacto.sin_medio`, `ter.direccion.tipo_no_valido`, `ter.tercero.clasificacion_no_valida`, `ter.tercero.identificador_fiscal_repetido`, `ter.tercero.motivo_requerido`, `ter.tercero.posible_duplicado`, `ter.tercero.publico_general_no_bloqueable`, `ter.tercero.publico_general_no_editable`, `ter.tercero.publico_general_protegido`, `ter.tercero.rol_no_asignado`, `ter.tercero.rol_no_valido`, `ter.tercero.rol_repetido`, `ter.tercero.transicion_invalida`, `ter.tipo_unidad.clave_repetida`, `ter.unidad.en_baja`, `ter.unidad.identificador_repetido`, `ter.unidad.mismo_propietario`, `ter.unidad.propietario_no_valido`, `ter.unidad.tipo_no_valido` |
| Ventas | `BR-INV-006`, `BR-VEN-003`, `BR-VEN-004`, `BR-VEN-013`, `core.autorizacion.no_valida`, `ven.almacen.no_definido`, `ven.aplicacion.ya_registrada`, `ven.calculo.desactualizado`, `ven.cancelacion.con_devoluciones`, `ven.cancelacion.fuera_de_plazo`, `ven.cancelacion.motivo_requerido`, `ven.cancelacion.reembolso_distinto`, `ven.cancelacion.ya_registrada`, `ven.cliente.bloqueado`, `ven.cliente.no_valido`, `ven.concepto.inactivo`, `ven.concepto.no_valido`, `ven.cotizacion.cantidad_excede`, `ven.cotizacion.cliente_distinto`, `ven.cotizacion.con_conversiones`, `ven.cotizacion.linea_con_precio_propio`, `ven.cotizacion.linea_no_existe`, `ven.cotizacion.motivo_requerido`, `ven.cotizacion.publico_general_no_permitido`, `ven.cotizacion.transicion_invalida`, `ven.cotizacion.unidad_no_valida`, `ven.cotizacion.vencida`, `ven.cotizacion.vigencia_no_configurada`, `ven.cotizacion.ya_creada`, `ven.credito.cliente_no_identificado`, `ven.credito.modulo_no_disponible`, `ven.devolucion.abonos_a_saldo_favor`, `ven.devolucion.cliente_no_identificado`, `ven.devolucion.destino_no_valido`, `ven.devolucion.excede_pagado`, `ven.devolucion.motivo_requerido`, `ven.devolucion.reembolso_distinto`, `ven.devolucion.sin_lineas`, `ven.devolucion.ya_registrada`, `ven.documento.cambio_mayor_al_efectivo`, `ven.documento.cancelacion_bloqueada`, `ven.documento.cancelado`, `ven.documento.pago_excede_saldo`, `ven.documento.pagos_distintos_del_total`, `ven.documento.sin_lineas`, `ven.documento.sin_saldo`, `ven.documento.ya_confirmado`, `ven.documento_por_origen.con_datos_distintos`, `ven.inventario.modulo_no_disponible`, `ven.operacion.requiere_caja`, `ven.precio.sin_precio`, `ven.reembolso.excede_pagado`, `ven.regla.referencia_no_valida`, `ven.regla.vigencia_en_uso`, `ven.saldo_favor.cliente_no_identificado`, `ven.saldo_favor.insuficiente`, `ven.saldo_favor.modulo_no_disponible`, `ven.anticipo.cliente_no_identificado`, `ven.anticipo.origen_distinto`, `ven.anticipo.saldo_insuficiente`, `ven.anticipo.ya_registrado`, `ven.calculo.precio_convenido_no_valido` |

**Códigos definidos fuera de `Errores*.cs`** (hallados por búsqueda de texto; no se comprobó en ejecución cuáles llegan al cliente): `core.idempotencia.en_proceso`, `core.idempotencia.revertida`, `core.idempotencia.llave_no_disponible` (503: la clave se guardó con HMAC de la llave del servidor y esa llave no está; no ejecuta nada y se puede repetir cuando vuelva; IT-450, DEC-252), `core.operacion.reintentable`, `com.operacion.reintentable`, `inv.operacion.reintentable`, `core.sesion.dispositivo_no_autorizado`, `core.sesion.debe_cambiar_contrasena`, `core.ruta.no_existe`, `core.ruta.metodo_no_permitido`, `syn.dispositivo.modulo_no_admitido`, `core.usuario.contrasena_actual_incorrecta`, `core.usuario.bloqueo_temporal`; `cat.precio.requiere_autorizacion` (error de fila de la importación); `fis.cola.no_se_puede_rearmar` y `fis.cola.ya_tomada` (de la cola de FIS). Los avisos y advertencias de cálculo, cola y reportes no se listan.

---

## Lista de discrepancias del cotejo de permisos (IT-982)

Cotejo con `git grep` del código de rutas (`src/backend/Modulos/*/*.Api`) y de los casos de uso (`*.Aplicacion`). Las discrepancias se anotan aquí y en su fila; no se corrige el código ni el contrato. La ficha propuesta la decide el coordinador.

| Id | Ruta | Columna del catálogo | Código | Ficha propuesta |
|---|---|---|---|---|
| D1 | `POST /api/v1/ter/terceros/{id}/roles` | `ter.tercero.editar` como permiso de ruta | `ConSesion()`; el caso de uso `AgregarRolAsync` (`Terceros.cs`) exige `ter.tercero.editar`, o `ter.tercero.crear` si el rol es `cliente` | pendiente |
| D2 | `POST /api/v1/pos/ventas-espera` | sesión | `ConPermiso(PermisosDeVentas.VentaCrear)` = `ven.venta.crear` (`RutasDeVentasEnEspera.cs`) | pendiente |
| D3 | `DELETE /api/v1/pos/ventas-espera/{id}` | sesión | `ConPermiso(PermisosDeVentas.VentaCrear)` = `ven.venta.crear` (`RutasDeVentasEnEspera.cs`) | pendiente |

**No cotejadas (sin confirmar):** las rutas de TAL de actividades (`/ordenes/{id}/actividades/{actId}/…`, `/ordenes/{id}/calidad`, `/ordenes/{id}/incidencias`) y las de `/ordenes/{id}/terminar-trabajo`, por no hallarse su `Map` con el patrón de búsqueda, y las rutas del central (`/enlace/*`, `/emergencia/*`, §10 del portal). Requieren cotejo manual.

**Cotejadas sin discrepancia:** las filas de caso de uso de INV (almacenes, ubicaciones, conteos, ajustes, traspasos, sucursales y solicitudes de red, valuación), COM (compras, costos, requisiciones, documentos de proveedor), POS (cajas), FIN (por cobrar, abonos, saldos a favor, por pagar), CRM (interacciones, tareas, pendientes, seguimiento, etapas, oportunidades, embudo), FIS (preparación, comprobantes, globales, certificados) y CAT (márgenes mínimos, altas urgentes, con la salvedad de la fila de altas urgentes).
