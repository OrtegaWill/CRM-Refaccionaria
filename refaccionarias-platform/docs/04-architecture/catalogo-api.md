# Catálogo de API

Fase 3 — 2026-11-29; puesto al día el 2026-12-02 (SC-015, SC-016, DEC-131 a DEC-133) — Estado: PROPUESTO. Los contratos detallados de cada operación se cierran en la especificación de su funcionalidad (`08-specifications`); aquí están las convenciones, los recursos y los contratos de las operaciones críticas.

**De dónde sale cada tabla de rutas.** Las de CORE, SYN, TER, CAT e INV son las que existen en el código (`Map(Get|Post|Put|Delete)` de `src/backend`; INV, de la rama `iter/IT-031-inv-servidor`). Las de AUT, VEN, POS, FIN y COM son las de sus contratos detallados (`§5.1` de cada especificación), todavía sin construir. Si una ruta construida difiere de su contrato, manda el contrato y se reporta; este catálogo no lo corrige a favor del código sin aviso.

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
| Idempotencia | Encabezado `Idempotency-Key` obligatorio en toda operación que crea o cambia estado. Misma clave y mismo cuerpo: misma respuesta. Misma clave y cuerpo distinto: 422 |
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
| `no-encontrado` | 404: el recurso no existe o es de otra empresa u organización (misma respuesta, para no revelar existencia); ruta inexistente | `core.no_existe`, `core.ruta.no_existe` |
| `metodo-no-permitido` | 405: la ruta existe con otro método; lleva el encabezado `Allow` | `core.ruta.metodo_no_permitido` |
| `conflicto` | 409: versión obsoleta o transición de estado no válida | `core.version_obsoleta`, `core.sucursal.transicion_invalida`, `core.usuario.transicion_invalida`, `core.rol.semilla_no_editable`, `syn.dispositivo.transicion_invalida` (IT-018) |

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

## 2. Núcleo y dispositivos

| Recurso | Operaciones | Permiso |
|---|---|---|
| `/core/sesiones` | `POST` iniciar y `POST /renovar`, con cuerpo `dispositivo: { id, desafio, firma }` (prueba de posesión, SPEC-SYN-001 §5); `DELETE` cerrar; `POST /verificar`, `{ "contrasena" }`: 204, o 401 `core.sesion.credenciales_o_acceso_no_validos` con `intentosRestantes` (no abre sesión nueva; el inicio no trae `intentosRestantes`). Encabezados: `X-Dispositivo` = `dispositivoId` (identificador de la PC, no es secreto; el canal exige que sea la PC de la sesión y que esté activa) y `Authorization: Bearer` (token de acceso, en `DELETE`). Un 403 `core.sesion.dispositivo_no_autorizado` lleva `motivo` (`suspendida`, `revocada` o `no-reconocida`). El acceso dura 15 minutos y `renovacionVenceEn` marca el tope fijo de 10 horas. Las respuestas con tokens llevan `Cache-Control: no-store`. Los tokens son opacos y se guardan solo como resumen (IT-005). `GET /permisos`: permisos de la sesión, `{ "permisos": [ { "permiso", "limite" } ] }`. `POST /contrasena`: `{ "contrasenaActual", "contrasenaNueva" }`, responde 204 y cierra las demás sesiones. `POST /contrasena` responde 422 `core.usuario.contrasena_no_cumple_politica` con `detalle` si la nueva no cumple la política. `DELETE`, `GET /permisos`, `POST /contrasena` y `POST /verificar` exigen sesión y `X-Dispositivo`, y siguen disponibles con la contraseña pendiente (IT-011) | Iniciar y renovar, sin sesión; las demás, sesión |
| `/core/organizacion` | `GET` (sin edición) | `core.sucursal.administrar` |
| `/core/empresas` | `GET` (solo la de la sesión), `POST`; `GET`, `PUT /{id}`. Sin suspender ni dar de baja (DEC-075, DEC-099) | `core.sucursal.administrar` |
| `/core/sucursales` | `GET` (paginado), `POST`; `GET`, `PUT /{id}`; `POST /{id}/suspender`, `/reactivar`, `/baja` (definitiva, DEC-075). No se suspende ni se da de baja la de la sesión (DEC-091) | `core.sucursal.administrar` |
| `/core/usuarios` | `GET ?estado&pagina&tamano`; `POST` alta con `{ nombreAcceso, nombre }`, que responde 201 con `contrasenaTemporal` y `venceEn` (si el cuerpo trae `contrasena`, 422); `GET`, `PUT /{id}`; `POST /{id}/bloquear`, `/desbloquear` (también libera el bloqueo por 3 bloqueos en un día), `/desactivar`, `/reactivar` (reinicia el contador de intentos); `POST /{id}/restablecer-contrasena`, que responde 200 `{ contrasenaTemporal, venceEn }`, se muestra una sola vez, cierra las sesiones del usuario, desbloquea la cuenta y levanta solo los bloqueos por intentos; `GET`, `POST /{id}/asignaciones`; `DELETE /{id}/asignaciones/{asignacionId}`. Solo usuarios de la empresa de la sesión (DEC-091); un usuario sin asignaciones solo es visible para su `empresa_origen_id`; las asignaciones listadas se acotan a esa empresa. Los 422 de política (`core.usuario.contrasena_no_cumple_politica`, en alta, cambio y restablecimiento) llevan `detalle: [{ campo: "contrasenaNueva", mensaje }]`, con `mensaje` `largo`, `contiene-usuario`, `comun` o `repetida` | `core.usuario.administrar`, con alcance de toda la empresa (DEC-099) |
| `/core/roles` | `GET` (los de la empresa y los semilla), `POST`; `GET`, `PUT /{id}`; `POST /{id}/copiar`. El semilla no se edita; nadie concede lo que no tiene (DEC-091) | `core.rol.administrar` |
| `/core/permisos` | `GET` | `core.rol.administrar` |
| `/core/autorizaciones` | `GET` pendientes; `GET /{id}`; `POST /{id}/aprobar`, `/rechazar` | El de la acción |
| `/core/bitacora` | `GET` con filtros | `core.bitacora.consultar` |
| `/core/parametros` | `GET`; `PUT /{codigo}` | `core.parametro.editar` |
| `/core/catalogos/{nombre}` | `GET`, `POST`; `PUT /{id}`. Los de `motivos` (con `tipo`) y `formas-pago` (con `tipo` y `requiereReferencia`, SC-015) | `core.parametro.editar` |
| `/core/series` | `GET`, `POST`; `PUT /{id}` | `core.folio.administrar` |
| `/core/modulos` | `GET`; `POST /{codigo}/habilitar`, `/deshabilitar` | `core.modulo.habilitar` |
| `/core/archivos` | `POST` (multiparte), `GET /{id}`, `GET ?entidad=&entidadId=` | El de la entidad |
| `/core/avisos` | `GET` propios; `POST /{id}/leer` | — |
| `/core/salud` | `GET` | Sin sesión; sin datos de negocio. Responde 200 siempre que el servidor atiende, con `estado` (`ok` o `degradado`), `servidor` y `baseDatos` (`ok` o `no-disponible`). Con la base caída el código sigue siendo 200 y `estado` es `degradado`: quien consulta debe leer el cuerpo (SC-002) |
| `/core/respaldos/estado` | `GET` | `core.respaldo.consultar`. Estado del respaldo (IT-021) |
| `/syn/dispositivos` | `GET ?pagina&tamano&estado&tipo` (paginado); `POST` `{ nombre, tipo }` → 201 en estado `pendiente`; `GET /{id}`; `POST /{id}/codigo` → 201 `{ codigo, venceEn }`; `POST /{id}/suspender`, `/reactivar`, `/revocar` (definitiva) → 200, con cuerpo opcional `{ version }`. Una PC: `{ id, nombre, tipo, estado, sucursalId, descripcion: { navegador, sistema }, activadaEn, ultimaActividadEn, version }`; `estado` vale `pendiente`, `activa`, `suspendida` o `revocada`. No se suspende ni se revoca la PC de la sesión (422 `syn.dispositivo.es_el_de_la_sesion`) | `syn.dispositivo.administrar`, con alcance de toda la empresa (DEC-099) |
| `/syn/activacion` | `POST` `{ codigo, clavePublica (JWK EC P-256: kty, crv, x, y), descripcion: { nombre?, navegador, sistema } }` → 201 `{ dispositivoId, sucursal: { id, codigo, nombre }, tipo }`. Código inválido, vencido, usado o con demasiados intentos: el mismo 422 `syn.activacion.no_valida`. Sustituye a `/syn/enrolamiento` | Sin sesión |
| `/syn/desafios` | `POST` `{ dispositivoId }` → 200 `{ desafio, venceEn }`. El desafío son 32 bytes aleatorios en base64url, de un solo uso, con vida de 60 segundos. PC desconocida, suspendida o revocada: 403 `core.sesion.dispositivo_no_autorizado` | Sin sesión |
| `/syn/estado` | `GET` → `{ internet, central }`. `internet` llega como cadena (la ficha de IT-018 reporta `desconocido`); `central` vale `no-configurado` | Sesión |

Notas de IT-011: las listas responden `{ datos, pagina, tamano, total }` con tamaño máximo 200; `PUT` exige `version`; los valores enumerados viajan como texto en camelCase (por ejemplo, `tipoAlcance: "sucursal"`); la idempotencia (`Idempotency-Key`) llega con SPEC-CORE-002.

Notas de IT-021: el 428 lleva el campo `unidad` (`porcentaje`, `importe` o `cantidad`, según `UnidadDeValor`), junto a `valorSolicitado` y `limiteUsuario`. Un 428 no se guarda bajo la clave de idempotencia: el reenvío con `autorizacionId` es una petición nueva. Una respuesta repetida con la misma clave lleva el encabezado `Idempotency-Replayed: true`. `GET /core/archivos?entidad=&entidadId=` lista los archivos de la entidad, filtrados por empresa y por sucursal. `/core/bitacora` solo tiene lectura: cualquier otro método responde 405, con el encabezado `Allow`.
## 3. Terceros, catálogo y automotriz

TER y CAT: rutas construidas. AUT: según SPEC-AUT-001 §5.1, sin construir. Las listas son paginadas (§1). Un `PUT` exige `version`.

| Recurso | Operaciones | Permiso |
|---|---|---|
| `/ter/terceros` | `GET` (búsqueda `?q&rol`), `POST`; `GET`, `PUT /{id}`; `POST /{id}/roles`; `DELETE /{id}/roles/{rol}`; `POST /{id}/inactivar`, `/reactivar`, `/bloquear` | `ter.tercero.consultar` (lecturas), `.crear`, `.editar`, `.inactivar`, `.bloquear` |
| `/ter/terceros/buscar-duplicados`, `/ter/terceros/{id}/duplicados` | `POST`; `GET` | `ter.tercero.crear` |
| `/ter/terceros/{id}/historial` | `GET` (vista única; cada sección exige además su permiso) | `ter.tercero.consultar` |
| `/ter/terceros/{id}/condiciones` | `GET`, `PUT` | `ter.tercero.condiciones` |
| `/ter/terceros/{id}/contactos`, `/direcciones` | `GET`; `POST`; `PUT`, `DELETE` lógico `/{contactoId}` o `/{direccionId}` | `ter.tercero.consultar`; escritura `ter.tercero.editar` |
| `/ter/clasificaciones` | `GET`, `POST`, `PUT /{id}` | `ter.tercero.consultar`; escritura `ter.tercero.editar` |
| `/ter/unidades` | `GET` (`?identificador&clienteId`), `POST`; `GET`, `PUT /{id}`; `GET /{id}/propietarios`; `POST /{id}/cambiar-propietario` | `ter.tercero.consultar`; escritura `ter.unidad.administrar` |
| `/ter/tipos-unidad` | `GET`, `POST`, `PUT /{id}` | `ter.tercero.consultar`; escritura `ter.unidad.administrar` |
| `/cat/conceptos` | `GET` (búsqueda), `POST`; `GET`, `PUT /{id}`; `POST /{id}/desactivar`, `/reactivar`; `GET /{id}/historial` | `cat.producto.consultar`; escritura `cat.producto.administrar` |
| `/cat/conceptos/{id}/equivalencias` | `GET`, `POST`; `PUT /{equivalenciaId}` | `cat.producto.consultar`; escritura `cat.producto.administrar` |
| `/cat/categorias`, `/marcas`, `/unidades`, `/impuestos` | `GET`, `POST`; `GET`, `PUT /{id}` | `cat.producto.consultar`; escritura `cat.producto.administrar` |
| `/cat/listas-precio` | `GET`, `POST`; `GET`, `PUT /{id}` | `cat.precio.consultar`; escritura `cat.precio.administrar` |
| `/cat/precios` | `GET`, `POST`; `POST /cambio-masivo`; `POST /{id}/cancelar` (no hay `PUT`: un precio no se edita, se cancela y se crea otro) | `cat.precio.consultar`; escritura `cat.precio.administrar` |
| `/cat/margenes-minimos` | `GET`, `PUT` (por concepto o categoría) | `cat.costo.consultar` |
| `/cat/importaciones` | `POST` (archivo, `simular`); `GET`; `GET /{id}`; `GET /plantilla` | `cat.producto.administrar` |
| `/aut/vehiculos/marcas`, `/modelos`, `/configuraciones` | `GET` en cascada | `cat.producto.consultar` |
| `/aut/tipos-parte`, `/aut/partes-referencia` | `GET` | `cat.producto.consultar` |
| `/aut/configuraciones/{id}/partes` | `GET` | `cat.producto.consultar` |
| `/aut/busqueda` | `GET ?q&configuracionId&tipoParteId&marcaId&listaPrecioId&amplia` | `cat.producto.consultar` |
| `/aut/partes/{conceptoId}/ficha` | `GET` | `cat.producto.consultar`; el precio solo con `cat.precio.consultar` |
| `/aut/aplicaciones` | `GET`, `POST`; `PUT /{id}`; `POST /{id}/revisar` | `aut.compatibilidad.revisar` |
| `/aut/referencias-cruzadas`, `/aut/vinculos`, `/aut/numeros-alternos` | `GET`, `POST`, `PUT /{id}` | `aut.compatibilidad.revisar` |
| `/aut/versiones` | `POST` (paquete, multiparte); `GET`; `GET /{id}`; `POST /{id}/activar`, `/descartar` | `aut.catalogo.importar` |
| `/aut/unidades/{unidadId}/vehiculo` | `GET`, `PUT` | `ter.unidad.administrar` |

## 4. Inventarios y compras

INV: rutas construidas (rama `iter/IT-031-inv-servidor`). COM: según SPEC-COM-001 §5.1, sin construir.

| Recurso | Operaciones | Permiso |
|---|---|---|
| `/inv/almacenes`, `/inv/ubicaciones` | `GET`, `POST`; `GET /{id}` (almacenes); `PUT /{id}`. Sin `DELETE`: se desactivan | Lectura `inv.existencia.consultar`; escritura `core.sucursal.administrar` (lo comprueba el caso de uso; la ruta exige sesión) |
| `/inv/saldos` | `GET ?conceptoId&almacenId` | `inv.existencia.consultar` |
| `/inv/movimientos` | `GET` (kardex); `GET /{id}`; `POST` manual | `inv.existencia.consultar`; `inv.movimiento.registrar` |
| `/inv/aperturas` | `POST` (archivo o líneas); `GET /plantilla` | `inv.movimiento.registrar` |
| `/inv/reservas` | `GET`; `GET /{id}`; `POST /{id}/liberar` | `inv.existencia.consultar`; `inv.reserva.liberar` |
| `/inv/negativos` | `GET` | `inv.existencia.consultar` |
| `/inv/valuacion` | `GET ?almacenId&fecha` | `cat.costo.consultar` (lo comprueba el caso de uso) |
| `/inv/ajustes` | `GET`, `GET /{id}`, `POST`; `POST /{id}/autorizar`, `/rechazar` | `inv.ajuste.solicitar`; `inv.ajuste.autorizar` |
| `/inv/conteos` | `GET`, `GET /{id}`, `POST`; `POST /{id}/capturar`, `/cerrar`, `/cancelar`, `/autorizar` | `inv.conteo.ejecutar`; `/autorizar` con `inv.ajuste.autorizar` |
| `/inv/traspasos` | `GET`, `GET /{id}`, `POST`; `POST /{id}/autorizar`, `/rechazar`, `/enviar`, `/recibir`, `/cerrar` | `inv.traspaso.solicitar` (también `/enviar`), `inv.traspaso.autorizar`, `inv.traspaso.recibir` (también `/cerrar`) |
| `/inv/productos-almacen` | `GET`, `PUT` (mínimos y máximos) | `inv.movimiento.registrar` |
| `/inv/resurtido`, `/inv/sin-movimiento` | `GET` | `inv.existencia.consultar` |
| `/com/productos-proveedor` | `GET`, `POST`; `GET`, `PUT /{id}` | `com.compra.registrar` |
| `/com/compras` | `POST` (con `recepcionInmediata` opcional), `GET`; `GET /{id}`; `PUT /{id}` solo `registrada` y sin recepciones; `POST /{id}/cancelar`, `/cerrar` (compra parcial que ya no llegará; motivo, sin movimientos) | `com.compra.registrar`; escribir costos exige además `cat.costo.consultar` |
| `/com/compras/{id}/recepciones` | `POST`, `GET` | `com.recepcion.registrar`; recibir de más, 428 `com.recepcion.autorizar` |
| `/com/recepciones/{id}` | `GET`; `POST /{id}/corregir` (solo hacia menos; recepción correctiva) | `com.recepcion.registrar`; corregir, además la autorización `com.recepcion.autorizar` |
| `/com/devoluciones` | `POST`, `GET`; `GET /{id}` | `com.devolucion.registrar` |
| `/com/costos-historial` | `GET ?proveedorId&conceptoId&desde&hasta` | `cat.costo.consultar` |

Las operaciones de reserva, salida por consumo y entrada por devolución que usan ventas y taller **no** son rutas HTTP: son contratos internos entre módulos. Desde fuera solo se llega a ellas a través de la operación de negocio (confirmar venta, entregar refacción). Lo mismo vale para las operaciones de dinero: ver §5.

## 5. Ventas, caja, finanzas y fiscal

Rutas de VEN, POS y FIN según sus contratos (SPEC-VEN-001 a 003, SPEC-POS-001, SPEC-FIN-001 §5.1), sin construir; FIS, según su especificación.

**Todo dinero entra y sale por POS (SC-016, DEC-132).** VEN y FIN no pueden llamar a la caja (VEN nunca llama a POS; FIN nunca llama a VEN ni a POS). Por eso un anticipo se recibe y un abono se registra con `POST /pos/cobros`, y todo reembolso (cancelación o devolución con dinero, devolución de anticipo, reversa de abono) con `POST /pos/reembolsos`. `POST /ven/anticipos` y `POST /fin/abonos` no se construyen: responden 405 `core.ruta.metodo_no_permitido`. Las rutas de VEN y FIN que no mueven dinero de caja (cancelar, devolver a saldo a favor, aplicar un anticipo o un saldo) siguen siendo de su módulo; si la operación sí tiene dinero que devolver, responden 422 `ven.operacion.requiere_caja` con `importeAReembolsar`.

| Recurso | Operaciones | Permiso |
|---|---|---|
| `/ven/precios/calcular` | `POST` (cliente, líneas) → precio, descuento elegido, impuestos, faltantes y excepciones por autorizar. Solo lectura: sin idempotencia ni 428 | `ven.venta.crear` o `ven.cotizacion.crear` |
| `/ven/cotizaciones` | `POST`, `GET`; `GET`, `PUT /{id}` (solo abierta); `POST /{id}/convertir` (preparación sin efecto), `/perder`; `GET /{id}/pdf`. Sin `DELETE` | `ven.cotizacion.crear`; convertir, `ven.venta.crear` |
| `/ven/documentos` | `POST` confirmar sin cobro inmediato (a crédito o pendiente de cobro); `GET`; `GET /{id}`; `POST /{id}/cancelar` (sin dinero de caja); `POST /{id}/aplicar-saldo-favor`. `PUT`, `PATCH` y `DELETE`: 405 | `ven.venta.crear` o `rep.ventas.consultar` (lecturas); cancelar, `ven.venta.cancelar` más la autorización `ven.cancelacion.autorizar` |
| `/ven/reglas-descuento` | `GET`, `POST`; `GET`, `PUT /{id}` | `cat.precio.administrar` |
| `/ven/devoluciones` | `POST` (sin dinero de caja); `POST /calcular` (solo lectura); `GET`; `GET /{id}` | `ven.devolucion.registrar` más la autorización `ven.devolucion.autorizar` y, fuera de plazo, `ven.devolucion.autorizar_fuera_de_plazo` |
| `/ven/anticipos` | `GET ?clienteId&conSaldo`; `GET /{id}`; `POST /{id}/aplicar`; `POST /{id}/devolver` (solo a saldo a favor). Recibirlo es `POST /pos/cobros` | `ven.anticipo.recibir`; devolver, además la autorización `ven.anticipo.autorizar` |
| `/pos/cajas` | `GET`, `GET /{id}`, `POST`, `PUT /{id}` | `core.sucursal.administrar`; la lectura también con `pos.turno.abrir` |
| `/pos/turnos` | `POST` abrir; `GET`; `GET /actual`, `GET /{id}`; `POST /{id}/movimientos`, `GET /{id}/movimientos`; `POST /{id}/arqueo`, `/corte`, `/reabrir` | `pos.turno.abrir`, `pos.movimiento.registrar`, `pos.corte.realizar` (428 `pos.corte.autorizar_diferencia`), `pos.turno.reabrir` |
| `/pos/ventas-espera` | `POST`, `GET`; `GET /{id}`; `DELETE /{id}` (recupera y elimina) | `ven.venta.crear` |
| `/pos/pendientes-cobro` | `GET` | `pos.cobro.registrar` |
| `/pos/ventas` | `POST` venta de mostrador con cobro; POS orquesta la confirmación de VEN y el pago en una transacción | `ven.venta.crear` y `pos.cobro.registrar` |
| `/pos/cobros` | `POST` cobro de un documento ya confirmado: `documentoTipo` `ven.documento`, `fin.abono` (abono) o, en E2, `ven.anticipo` | `pos.cobro.registrar`; abono, además `fin.abono.registrar`; anticipo, además `ven.anticipo.recibir` |
| `/pos/reembolsos` | `POST` con `tipo` `cancelacion`, `devolucion`, `anticipo` o `abono`; `GET /pagos-reembolsables`. POS orquesta a VEN o a FIN | `pos.cobro.registrar`, el permiso de la operación (`ven.venta.cancelar`, `ven.devolucion.registrar`, `ven.anticipo.recibir`, `fin.abono.registrar`) y su autorización (`fin.abono.autorizar_reversa` para el abono) |
| `/pos/pagos/{pagoId}` | `GET` (recuperar una respuesta perdida; solo pagos del propio turno) | `pos.cobro.registrar` |
| `/pos/comprobantes/{documentoId}` | `GET ?copia&formato` | `pos.cobro.registrar` |
| `/fin/creditos/{terceroId}` | `GET`, `PUT` (la primera vez crea) | `fin.credito.administrar` |
| `/fin/por-cobrar` | `GET`; `GET /{id}`; `GET /estado-cuenta/{terceroId}` | `fin.credito.administrar` o `fin.abono.registrar` (con `terceroId` obligatorio) |
| `/fin/abonos` | `GET`; `GET /{id}`. Registrarlo es `POST /pos/cobros`; `POST`: 405 | `fin.abono.registrar` |
| `/fin/saldos-favor` | `GET ?terceroId&conSaldo` (`terceroId` obligatorio). Sin ruta de escritura | `fin.abono.registrar` |
| `/fis/receptores/{terceroId}` | `GET`, `PUT` | `fis.factura.emitir` |
| `/fis/comprobantes` | `POST` (documentoId); `GET`; `POST /{id}/cancelar`; `GET /{id}/pdf`, `/xml` | `fis.factura.*` |
| `/fis/globales` | `POST` (periodo), `GET` | `fis.global.emitir` |
| `/fis/cola` | `GET` | `fis.factura.emitir` |

Toda escritura de VEN, POS, FIN y COM acepta `Idempotency-Key` y, además, lleva un identificador que genera la terminal (UUID versión 7: `documentoId`, `lineaId`, `pagoId`, `cancelacionId`, `devolucionId`, `anticipoId`, `aplicacionId`, `abonoId`, `compraId`, `recepcionId`…), que es la llave primaria de su fila. Un identificador ya usado responde 409 con el registro existente, sea cual sea la clave. La respuesta guardada por la clave dura 24 horas; el 409 por identificador no caduca (SC-015).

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

Errores: 409 `ven.documento.ya_confirmado` (con `documentoId` y `folio`); 422 `ven.calculo.desactualizado`; 422 `BR-VEN-003` (faltante sin decidir, con las líneas afectadas); 422 `BR-INV-006`; 422 `BR-POS-001`, `BR-POS-002`; 428 (requiere autorización, de una en una); 422 `core.autorizacion.no_valida`. Si se pierde la respuesta: la misma clave y el mismo cuerpo devuelven el mismo 201; sin la clave, `GET /api/v1/ven/documentos/{documentoId}` (200: se confirmó; 404: no).

## 6. CRM y taller

| Recurso | Operaciones | Permiso |
|---|---|---|
| `/crm/interacciones` | `POST`, `GET ?terceroId=` | `crm.actividad.registrar` |
| `/crm/tareas` | `POST`, `GET ?responsable=&estado=`, `PUT`; `POST /{id}/cerrar`, `/reasignar` | `crm.actividad.*` |
| `/crm/seguimiento` | `GET` (cotizaciones y presupuestos abiertos del usuario) | `crm.actividad.registrar` |
| `/tal/citas` | `POST`, `GET ?fecha=`, `PUT`; `POST /{id}/cancelar`, `/recibir` | `tal.cita.administrar` |
| `/tal/ordenes` | `POST` (recepción), `GET`, `GET /{id}` | `tal.orden.abrir`, `tal.orden.consultar` |
| `/tal/ordenes/{id}/recepcion` | `GET`, `PUT` (ficha, lista de verificación, pertenencias); `POST /aceptacion` | `tal.orden.abrir` |
| `/tal/ordenes/{id}/hallazgos` | `POST`, `GET`, `PUT` | `tal.diagnostico.registrar` |
| `/tal/ordenes/{id}/presupuestos` | `POST` (nueva versión), `GET`; `POST /{version}/enviar` | `tal.presupuesto.elaborar` |
| `/tal/ordenes/{id}/autorizaciones` | `POST`, `GET` | `tal.presupuesto.registrar_autorizacion` |
| `/tal/ordenes/{id}/asignaciones` | `POST`, `GET`, `PUT` | `tal.asignacion.administrar` |
| `/tal/ordenes/{id}/solicitudes-surtido` | `POST` | `tal.refaccion.solicitar` |
| `/tal/surtido-pendiente` | `GET` (vista del almacén) | `tal.refaccion.entregar` |
| `/tal/ordenes/{id}/lineas/{lineaId}/entregas` | `POST`, `GET` | `tal.refaccion.entregar` |
| `/tal/ordenes/{id}/lineas/{lineaId}/devoluciones` | `POST` | `tal.refaccion.devolver` |
| `/tal/ordenes/{id}/actividades` | `POST`, `GET`; `POST /{actId}/iniciar`, `/pausar`, `/terminar` | `tal.actividad.registrar` |
| `/tal/ordenes/{id}/calidad` | `POST` (resultado) | `tal.calidad.liberar` |
| `/tal/ordenes/{id}/condiciones-cierre` | `GET` | `tal.orden.consultar` |
| `/tal/ordenes/{id}/cerrar` | `POST` → cierre técnico y documento comercial | `tal.orden.cerrar` |
| `/tal/ordenes/{id}/entregar` | `POST` | `tal.orden.entregar` |
| `/tal/ordenes/{id}/cancelar` | `POST` | `tal.orden.cancelar` |
| `/tal/ordenes/{id}/bitacora` | `GET` | `tal.orden.consultar` |
| `/tal/tablero` | `GET ?tecnicoId=&bahiaId=` | `tal.orden.consultar` |
| `/tal/unidades/{unidadId}/expediente` | `GET` | `tal.orden.consultar` |
| `/tal/tecnicos`, `/bahias`, `/listas-verificacion` | `GET`, `POST`, `PUT` | `tal.asignacion.administrar` |
| `/tal/garantias` | `GET ?unidadId=&activas=` | `tal.orden.consultar` |

### Contrato: registrar la autorización — `POST /api/v1/tal/ordenes/{id}/autorizaciones`

```json
{
  "presupuestoVersion": 2,
  "resultado": "parcial",
  "lineasAutorizadas": ["l1…", "l2…"],
  "lineasRechazadas": ["l3…"],
  "autorizo": "Nombre de quien autoriza",
  "medio": "telefono",
  "evidenciaArchivoId": null,
  "observaciones": "Autoriza por llamada; pide revisar la línea 3 en la próxima visita."
}
```

Validaciones: la orden está Presupuestada o En proceso con complementario pendiente; la versión es la vigente y no está vencida; toda línea de la versión aparece en una de las dos listas; `medio` pertenece al catálogo; si el medio es presencial se exige `evidenciaArchivoId` (firma), salvo parámetro.

Efectos en la misma transacción: se guarda la autorización (BR-TAL-004); las líneas pasan a autorizadas o rechazadas; se reservan las refacciones autorizadas (BR-TAL-006); la orden cambia de estado; se publica el evento.

Respuesta 201: la autorización, el nuevo estado de la orden y, por línea, la cantidad reservada y la pendiente de surtir.

### Contrato: entregar una refacción al técnico — `POST /api/v1/tal/ordenes/{id}/lineas/{lineaId}/entregas`

```json
{ "cantidad": 2, "almacenId": "a1…", "tecnicoId": "t9…" }
```

Validaciones: línea autorizada (BR-TAL-003); entregado − devuelto + cantidad ≤ autorizado (BR-TAL-008); existencia suficiente.

Efectos: salida por consumo en inventario referida a la línea, con la clave de idempotencia de la petición; reserva consumida; cantidad consumida de la línea actualizada.

Respuesta 201:

```json
{ "entregaId": "e3…", "movimientoId": "m7…", "consumidoLinea": 2, "reservadoLinea": 0 }
```

Errores: 422 `BR-TAL-003`, 422 `BR-TAL-008`, 422 `BR-INV-006` (sin existencia).

### Contrato: cierre técnico — `POST /api/v1/tal/ordenes/{id}/cerrar`

Sin cuerpo, o con la clasificación de consumos no cobrados:

```json
{ "consumosNoCobrados": [{ "lineaId": "l5…", "clasificacion": "cortesia", "motivo": "Atención al cliente" }] }
```

Respuesta 200 si cierra: estado `ListaParaEntrega` y `documentoVentaId`. Respuesta 422 `BR-TAL-011` si no:

```json
{
  "tipo": "regla-negocio",
  "codigo": "BR-TAL-011",
  "mensaje": "La orden no cumple las condiciones de cierre.",
  "detalle": [
    { "condicion": "reservas-vivas", "lineas": ["l2…"] },
    { "condicion": "actividades-abiertas", "actividades": ["a4…"] }
  ]
}
```

## 7. Eventos publicados

Los eventos tienen el mismo sobre y un cuerpo por tipo.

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

Tipos de E1 y E2: `ter.tercero.creado|actualizado`, `ter.unidad.propietario_cambiado`, `cat.concepto.creado|actualizado`, `cat.precio.cambiado`, `inv.movimiento.registrado`, `inv.reserva.creada|consumida|liberada`, `inv.saldo.bajo_minimo`, `inv.conteo.cerrado|autorizado`, `inv.ajuste.autorizado`, `inv.traspaso.enviado|recibido|cerrado`, `inv.almacen.registrado|actualizado`, `inv.ubicacion.registrada|actualizada`, `inv.producto_almacen.actualizado`, `com.compra.registrada|actualizada|cancelada|cerrada`, `com.recepcion.registrada|corregida`, `com.devolucion.registrada`, `ven.cotizacion.creada|actualizada|convertida|vencida|perdida`, `ven.documento.confirmado|saldo_actualizado|pagado|cancelado`, `ven.devolucion.registrada`, `ven.anticipo.recibido|aplicado|regresado|devuelto`, `pos.caja.registrada|actualizada`, `pos.turno.abierto|cerrado|reabierto`, `pos.movimiento.registrado`, `pos.arqueo.registrado`, `pos.pago.registrado|devuelto`, `fin.linea_credito.actualizada`, `fin.documento_cobrar.registrado`, `fin.aplicacion.registrada`, `fin.saldo_favor.movido`, `fin.abono.registrado|revertido`, `fin.credito.bloqueado`, `core.autorizacion.resuelta`, `fis.comprobante.timbrado|cancelado`, `tal.orden.abierta|presupuestada|autorizada|rechazada|terminada|entregada|cancelada`, `tal.recomendacion.registrada`.

Cuerpos de los eventos de dinero y de documentos: en `§5.1` de SPEC-VEN-001 a 003, SPEC-POS-001, SPEC-FIN-001 y SPEC-COM-001. No tienen evento la venta en espera, las reglas de descuento ni los productos por proveedor: los dos últimos son datos de la empresa, que con el central viajan como versión (SPEC-SYN-002 §5).

## 8. Reportes

`GET /api/v1/rep/{reporte}?…filtros` devuelve datos paginados; `?formato=xlsx|pdf` devuelve el archivo o, si es pesado, 202 con la dirección donde consultarlo. Cada reporte exige su permiso; las columnas de costo y margen se omiten sin `cat.costo.consultar`.

## 9. Documentación viva

En la construcción, cada módulo publica su descripción OpenAPI generada desde el código; las pruebas de contrato verifican que coincida con las especificaciones aprobadas. Este catálogo queda como índice.
