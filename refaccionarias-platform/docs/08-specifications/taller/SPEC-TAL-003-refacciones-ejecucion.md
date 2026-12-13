# SPEC-TAL-003 — Refacciones y ejecución del trabajo

| | |
|---|---|
| Módulo | TAL (usa INV por contrato) |
| Entrega | E2 |
| Estado | **Aprobada** (Ortega, 2026-12-03, DEC-182); construcción iniciada solo con los contratos |
| Depende de | SPEC-TAL-002, SPEC-INV-001 |
| Decisiones | DEC-050 (reserva al autorizar, salida al entregar, sin movimiento al cobrar), DEC-209 |

## 1. Objetivo

Que cada refacción usada en una orden salga del inventario una sola vez, en el momento en que el almacén la entrega al técnico, con referencia a la línea que la autorizó; y que cada trabajo tenga responsable y tiempos registrados.

## 2. Alcance

Incluye: asignación de técnicos y bahía; solicitud de surtido; entrega al técnico; devolución de sobrante; sustitución; espera de refacción; actividades con inicio, pausa y fin; incidencias.

No incluye: compra dirigida y trabajos con terceros (V1); productividad y carga de trabajo (V1); refacciones aportadas por el cliente e insumos generales (FR-TAL-036, fuera de E2: DEC-209, D21).

## 3. Requisitos, reglas e historias

| Tipo | Identificadores |
|---|---|
| Requisitos | FR-TAL-025 a 027, 030 a 035, 037, 038; FR-INV-006, 019 |
| Reglas | BR-TAL-003, 005, 007, 008, 009, 016, 019; BR-INV-001, 003, 004, 009 |
| Historias | US-TAL-010 a 016, 028, 029 |
| Casos de uso | UC-TAL-05, UC-TAL-06, UC-TAL-07 |
| Criterios de aceptación | AC-TAL-06 a 09, AC-TAL-13; CP-TAL-61 a 68 |

## 4. Entidades y modelo de datos

Propias: `tal_tecnico`, `tal_bahia`, `tal_asignacion`, `tal_actividad`, `tal_entrega_refaccion`. Modifica: `tal_orden_linea.cantidad_consumida`, `tal_orden.estado`. De INV, por contrato: `inv_reserva`, `inv_movimiento`, `inv_saldo`. Columnas en `05-data-model/diccionario-datos.md` §15 y §17.

Columnas de las tablas no detalladas en el diccionario:

| Tabla | Columnas propias |
|---|---|
| `tal_tecnico` | `usuario_id`, `especialidades` (texto), `activo` |
| `tal_bahia` | `codigo`, `nombre`, `tipos_unidad` (lista), `activa` |
| `tal_asignacion` | `orden_id`, `actividad_id` (opcional), `tecnico_id`, `bahia_id` (opcional), `papel`, `desde`, `hasta`, `motivo_cambio` |
| `tal_actividad` | `orden_id`, `orden_linea_id` (opcional), `descripcion`, `tecnico_id`, `estado`, `inicio`, `fin`, `minutos_reales`, `observaciones`, `es_incidencia` |

## 5. Contratos

### 5.1 API (detalle en `04-architecture/catalogo-api.md` §6)

| Operación | Ruta | Permiso |
|---|---|---|
| Asignar técnico y bahía | `POST /tal/ordenes/{id}/asignaciones` | `tal.asignacion.administrar` |
| Solicitar surtido | `POST /tal/ordenes/{id}/solicitudes-surtido` | `tal.refaccion.solicitar` |
| Pendientes de surtir (almacén) | `GET /tal/surtido-pendiente` | `tal.refaccion.entregar` |
| Entregar al técnico | `POST /tal/ordenes/{id}/lineas/{lineaId}/entregas` | `tal.refaccion.entregar` |
| Devolver sobrante | `POST /tal/ordenes/{id}/lineas/{lineaId}/devoluciones` | `tal.refaccion.devolver` (almacenista y jefe de taller; DEC-209, D12) |
| Sustituir | `POST /tal/ordenes/{id}/lineas/{lineaId}/sustituir` | `tal.presupuesto.elaborar` |
| Actividades | `POST /tal/ordenes/{id}/actividades`; `POST …/{actId}/iniciar`, `/pausar`, `/terminar` | `tal.actividad.registrar` |

`GET /tal/surtido-pendiente` y `POST …/solicitudes-surtido` se agregan al catálogo de API con esta especificación.

### 5.2 Contrato interno que TAL usa de INV

| Operación de INV | Entrada | Efecto |
|---|---|---|
| Consumir reserva con salida | origen (`tal.orden_linea`, orden, línea), almacén, cantidad, tipo `salida_consumo_orden`, clave | Movimiento de salida; reserva consumida; saldo actualizado |
| Entrada por devolución | origen, movimiento que se compensa, cantidad, tipo `entrada_devolucion_taller`, clave | Movimiento de entrada; saldo actualizado |
| Reservar | origen, concepto, almacén, cantidad | Reserva activa, total o parcial según disponible |
| Liberar reserva | origen | Reserva liberada |

Si INV no está habilitado, TAL usa una implementación nula: no hay reservas ni movimientos y las cantidades consumidas se registran solo en la orden.

## 6. Flujos

### 6.1 Contrato detallado para construir

Precisa el alcance de §2 con los contratos que ya existen en `src/backend/Modulos/*/*.Contratos`. **Donde difiera de §4, §5, §6.2 a §6.4, §7, §8 u §11, prevalece esta sección.** La orden, sus estados, la línea, el presupuesto, la autorización y la bitácora de la orden son de SPEC-TAL-001 («Modelo común de la orden», en adelante **MC**); aquí se usan y no se redefinen. Lo que falta en otro módulo se describe como contrato nuevo de su dueño (punto 10) y no se suple leyendo sus tablas. Dudas al final: N de negocio, T técnica.

#### 1. Reglas comunes
- **Cuatro hechos distintos:** autorizar reserva (SPEC-TAL-002), entregar al técnico saca, devolver compensa y cobrar no mueve nada. Ninguna otra operación de TAL llama a INV para mover existencia.
- **Cantidades de una línea de refacción `autorizada`.** Todas a cuatro decimales, en la unidad del concepto:
  - `entregadoBruto` = Σ entregas; `devuelto` = Σ devoluciones; `consumida` = `entregadoBruto − devuelto` (es `tal_orden_linea.cantidad_consumida`).
  - `noRequerida` = `tal_orden_linea.cantidad_no_requerida`: lo autorizado que ya no hace falta.
  - `pendiente`, `reservada`, `faltante` (`porSurtir` en JSON) y `objetivoDeReserva`: las de MC §B, sin otra fórmula. En términos de aquí, `pendiente = autorizada − consumida − noRequerida` y `objetivoDeReserva = entregadoBruto + pendiente`.
- **Origen en INV** (constantes `OrigenesDeTaller`, en `Taller.Contratos`): la reserva es `OrigenDocumento("tal.orden_linea", ordenId, ordenLineaId)`; el movimiento de salida o de entrada, `OrigenDocumento("tal.entrega_refaccion", ordenId, entregaId)`. Por eso dos entregas parciales no chocan con la llave única del libro (BR-INV-009). Los tipos de movimiento son `salida_consumo_orden` y `entrada_devolucion_taller`, que INV ya acepta.
- **Identificadores de la terminal** (UUID versión 7): `entregaId`, `devolucionId`, `actividadId`, `asignacionId`, `sustitucionId` y `lineaNuevaId`. Son la llave primaria: un reintento con otra clave de idempotencia no repite el efecto y responde 409 `…ya_registrada` con el registro guardado.
- **Idempotencia:** toda escritura exige `Idempotency-Key` con las reglas de SPEC-CORE-002 §5.1. Un 428 no se guarda bajo la clave.
- **Versión:** todo lo que escribe sobre la orden sube su `version` y la devuelve (MC §E). `version` en un cuerpo es siempre la de la orden, salvo en los `PUT` de catálogos y al corregir un tramo, que es la de esa fila; una vieja responde 409 `core.version_obsoleta`. Entregar, devolver, solicitar, completar reservas y las acciones de una actividad **no** la piden: se validan con la orden bloqueada.
- **Aislamiento:** empresa, sucursal, usuario y terminal salen de la sesión. Una orden, línea, técnico, bahía o actividad de otra sucursal responde 404 `core.no_existe`.
- **Alcance del mecánico (`P` de `permisos.md`).** Sin `tal.orden.consultar_todas` (MC §E), el usuario solo actúa en órdenes donde su técnico tiene asignación vigente, y en actividades solo en las suyas. Fuera de eso, 404 `core.no_existe`. La regla está en un solo lugar (`AlcanceDelTecnico`), y la usan todas las rutas de TAL.
- **Precios y costos:** ninguna respuesta de esta especificación lleva precio ni costo, salvo `sustituir`, y solo a quien tiene `tal.importe.consultar`. El costo del movimiento se guarda y solo lo usa el cierre.
- **Enumerados:** en la base, con guion bajo, como abajo; en JSON, en camelCase (`noVendible`, `noCorresponde`, `enCurso`), como en SPEC-TAL-001 §6.1.
- **Registro:** cada operación inserta su fila en `tal_orden_evento` (acción en la columna «Acción» del punto 4), la entrada en la bitácora general si el punto 4 lo marca, y su evento, todo en la misma transacción.
- **INV deshabilitado:** TAL registra la implementación nula `InventarioNulo`: reservar responde «todo reservado», la entrega y la devolución se guardan con `movimiento_id` nulo, no hay faltantes ni espera. La línea conserva sus cuatro cantidades.

#### 2. Transiciones de la orden que hace esta especificación
Los números son las filas de MC §B. Las ejecuta siempre `Orden.CambiarEstado`.

| # | De → a | Operación | Quién | Condición exacta |
|---|---|---|---|---|
| 2 | `recibida` → `en_diagnostico` | `POST …/asignaciones` con papel `diagnostico` | `tal.asignacion.administrar` (jefe de taller, gerente) | Técnico activo y la aceptación del cliente o su motivo de falta. Reasignar el diagnóstico no cambia el estado |
| 9 | `autorizada` → `en_proceso` | Iniciar la primera actividad de clase `trabajo` | `tal.actividad.registrar`: el técnico de la actividad o el jefe | Responsable vigente con bahía |
| 8, 10 | `autorizada` o `en_proceso` → `en_espera_refaccion` | **`RevisarEspera`** | Sistema | Alguna línea con `faltante > 0` |
| 11 | `en_espera_refaccion` → `en_proceso` | **`RevisarEspera`** | Sistema | Ninguna línea con `faltante > 0` |
| 12 | `en_proceso` → `en_control_calidad` | `POST …/terminar-trabajo` | `tal.actividad.registrar`: el responsable o el jefe | Punto 8 |

**`RevisarEspera(orden)`** es la de MC §B. Aquí la llaman, dentro de su transacción y después de mover las reservas: devolver, ajustar lo requerido, sustituir, cancelar una línea, completar reservas y la tarea; entregar también, aunque una entrega no cambia el faltante. Nadie más decide la espera y no hay botón para entrar ni salir de ella. **Intentar entregar sin existencia no cambia el estado.**

| Operación | Estados de la orden en que se admite (si no, 409 `tal.orden.estado_no_admitido` con `estado`) |
|---|---|
| Asignar | Los abiertos hasta `en_control_calidad`, incluido |
| Solicitar, entregar, sustituir, ajustar lo requerido, completar reservas, cancelar una línea | `autorizada`, `en_proceso`, `en_espera_refaccion` |
| Devolver | Los tres anteriores y, solo con `reponer: false`, `en_control_calidad` (la línea sigue `realizada` aunque su consumo quede en cero, y entonces no se cobra). Después del cierre, solo con SPEC-TAL-004 §6.1, punto 9 |
| Iniciar, pausar, terminar o cancelar una actividad | Los tres anteriores; en `en_diagnostico`, solo las de clase `diagnostico` |

#### 3. Tablas
Todas InnoDB, `utf8mb4`, con `id BINARY(16)` como llave primaria, `empresa_id`, `sucursal_id` (llaves foráneas a CORE, con índice), `creado_en DATETIME(3)`, `creado_por BINARY(16) NULL` y `dispositivo_id BINARY(16) NULL` (sin llave foránea). «Modificable» agrega `actualizado_en`, `actualizado_por` y `version INT NOT NULL DEFAULT 1`. Lo de otro módulo opcional o consultado por contrato va sin llave foránea; `usuario_id` sí la lleva a `core_usuario`. No se borra nada.

| Tabla | Columnas propias | Llaves, índices y restricciones | Cuenta de operar |
|---|---|---|---|
| `tal_tecnico` (modificable) | `usuario_id BINARY(16) NOT NULL`; `especialidades VARCHAR(300) NULL`; `activo TINYINT(1) NOT NULL DEFAULT 1` | `uq (sucursal_id, usuario_id)` | Leer, Insertar, Actualizar |
| `tal_bahia` (modificable) | `codigo VARCHAR(50) NOT NULL`; `nombre VARCHAR(200) NOT NULL`; `tipos_unidad JSON NULL` (arreglo de identificadores; nulo: admite todos); `activa TINYINT(1) NOT NULL DEFAULT 1` | `uq (sucursal_id, codigo)` | Leer, Insertar, Actualizar |
| `tal_asignacion` (modificable) | `orden_id`; `actividad_id NULL`; `papel VARCHAR(20)` (`diagnostico`, `responsable`, `apoyo`); `tecnico_id`; `bahia_id NULL`; `desde DATETIME(3)`; `hasta DATETIME(3) NULL`; `motivo_cambio VARCHAR(300) NULL`; `vigente_clave BINARY(16)` generada: `orden_id` si `hasta IS NULL` y el papel no es `apoyo`, si no nulo | `uq (vigente_clave, papel)`: un responsable y un diagnóstico vigentes por orden; `ix (tecnico_id, hasta)`, `ix (bahia_id, hasta)`, `ix (orden_id)`; `ck` `hasta IS NULL OR hasta >= desde`; llaves foráneas a orden, técnico, bahía y actividad | Leer, Insertar, Actualizar (solo `hasta` y `motivo_cambio`) |
| `tal_linea_surtido` (modificable; `id` = `orden_linea_id`) | `orden_id`; `solicitada_en DATETIME(3) NULL`; `solicitada_por NULL`; `solicitud_nota VARCHAR(300) NULL` | llave foránea `id` → `tal_orden_linea`; `ix (orden_id)` | Leer, Insertar, Actualizar |
| `tal_sustitucion` (solo inserción) | `orden_id`; `linea_original_id`; `linea_nueva_id`; `cantidad DECIMAL(14,4)`; `motivo VARCHAR(300)`; `hereda TINYINT(1)`; `precios_con_impuesto TINYINT(1)` | `uq (linea_nueva_id)`; `ix (linea_original_id)`; `ck cantidad > 0` | Leer, Insertar |
| `tal_sustitucion_impuesto` (solo inserción) | `sustitucion_id`; `clave`, `nombre`, `tasa`, `monto`, como `ven_documento_linea_impuesto` | `uq (sustitucion_id, clave)`. Es la copia firme de una línea que nunca estuvo en una versión enviada | Leer, Insertar |
| `tal_entrega_refaccion` (solo inserción) | `orden_id`; `orden_linea_id`; `sentido VARCHAR(20)` (`entrega`, `devolucion`); `cantidad DECIMAL(14,4)`; `almacen_id NULL` (a dónde fue o de dónde salió); `tecnico_id`; `almacenista_id` (usuario); `movimiento_id NULL` (nulo solo sin INV); `costo_unitario DECIMAL(14,4) NULL` (copia de `ResultadoMovimiento.CostoUnitario`); `entrega_original_id NULL`; `motivo VARCHAR(20) NULL` (`sobrante`, `equivocada`, `danada`, `no_corresponde`); `condicion VARCHAR(20) NULL` (`vendible`, `no_vendible`); `reponer TINYINT(1) NOT NULL DEFAULT 0`; `nota VARCHAR(300) NULL` | `uq (movimiento_id)`; `ix (orden_linea_id, creado_en)`, `ix (entrega_original_id)`, `ix (orden_id)`; `ck cantidad > 0`; `ck` una devolución lleva original, motivo y condición, y una entrega ninguno de los tres | Leer, Insertar |
| `tal_actividad` (modificable) | `orden_id`; `orden_linea_id NULL`; `control_calidad_id NULL` (retrabajo que la creó); `clase VARCHAR(20)` (`diagnostico`, `trabajo`, `retrabajo`, `incidencia`; sustituye a `es_incidencia`); `descripcion VARCHAR(300)`; `tecnico_id`; `estado VARCHAR(20)` (`pendiente`, `en_curso`, `pausada`, `terminada`, `cancelada`); `tiempo_estimado_min INT NULL`; `inicio DATETIME(3) NULL`; `fin DATETIME(3) NULL`; `minutos_reales INT NOT NULL DEFAULT 0`; `observaciones TEXT NULL`; `archivos JSON NULL` (identificadores de archivos de la orden); `motivo_cancelacion VARCHAR(300) NULL`; `en_curso_tecnico BINARY(16)` generada: `tecnico_id` si `estado = 'en_curso'`, si no nulo | `uq (en_curso_tecnico)`: un técnico tiene una sola actividad corriendo (N5); `ix (orden_id, estado)`, `ix (tecnico_id, estado)`, `ix (orden_linea_id)`; `ck minutos_reales >= 0` | Leer, Insertar, Actualizar |
| `tal_actividad_tramo` (modificable) | `actividad_id`; `tecnico_id`; `inicio DATETIME(3)`; `fin DATETIME(3) NULL`; `motivo_pausa VARCHAR(300) NULL`; `corregido_motivo VARCHAR(300) NULL`; `abierto_clave BINARY(16)` generada: `actividad_id` si `fin IS NULL` | `uq (abierto_clave)`: un solo tramo abierto por actividad; `ix (actividad_id, inicio)`, `ix (tecnico_id, inicio)`; `ck fin IS NULL OR fin >= inicio` | Leer, Insertar, Actualizar |

- Los privilegios se declaran en `TablasDeTaller.Declaracion` (`Taller.Contratos`), una sola lista para todo TAL que abre la primera iteración de SPEC-TAL-001. Una tabla sin declarar hace fallar la prueba de arquitectura (IT-055).
- `tal_linea_surtido` guarda solo la solicitud de surtido y nace con ella. Lo no requerido está en `tal_orden_linea` (MC §D): lo escriben las operaciones de aquí, y SPEC-TAL-002 lo regresa a cero al corregir una autorización.
- `tal_orden_linea.cantidad_consumida` y los pasos de `autorizada` a `realizada` o `cancelada` (MC §C) los escriben las operaciones de aquí. El `UPDATE` de la cantidad lleva en su condición `cantidad_consumida + cantidad_no_requerida + @q <= cantidad_autorizada`: si no toca la fila, es `BR-TAL-008`, aunque falle la validación previa.
- La migración no siembra técnicos, bahías, almacén ni tiempos.

#### 4. Rutas
Base `/api/v1/tal`. Errores comunes a todas: 400, 401, 403 `core.permiso.denegado`, 403 `core.modulo.deshabilitado`, 404 `core.no_existe`, 422 `core.datos_invalidos` con `detalle`, 409 `tal.orden.estado_no_admitido`, 409 `tal.orden.transicion_invalida` (MC §B) y 409 reintentable por bloqueo agotado. `PUT`, `PATCH` y `DELETE` sobre entregas responden 405 `core.ruta.metodo_no_permitido`.

**Catálogos** (`tal.asignacion.administrar`)
- `GET /tecnicos?activo&pagina&tamano` → `{ id, usuario: { id, nombre }, especialidades, activo, version }`; el nombre sale de `IUsuarios.ObtenerAsync`. `POST` `{ usuarioId, especialidades? }` (201); `PUT /{id}` `{ especialidades?, activo?, version }`. Errores: 422 `tal.tecnico.usuario_no_valido` (no existe o está inactivo, `IUsuarios.ExisteActivoEnEmpresaAsync`), 409 `tal.tecnico.ya_registrado`, 422 `tal.tecnico.con_trabajo_abierto` al desactivar con asignación vigente o actividad sin terminar (con la lista de folios).
- `GET /tecnicos/usuarios-asignables?q&pagina&tamano` (IT-567, DEC-265) → página de `{ id, nombre }`: usuarios activos con `tal.actividad.registrar` en la sucursal de la sesión, por nombre (`IUsuariosConPermiso`). Lectura histórica. El `POST /tecnicos` no cambia.
- `GET /bahias?activa&pagina&tamano` → `{ id, codigo, nombre, tiposUnidad, activa, ocupadaPor: [{ ordenId, folio }], version }`; `POST`, `PUT /{id}`. Errores: 409 `tal.bahia.codigo_repetido`, 422 `tal.bahia.ocupada` al desactivar.

**Asignar** — `POST /ordenes/{id}/asignaciones`, `GET` la misma ruta (`tal.orden.consultar`)
- Cuerpo `{ asignacionId, papel, tecnicoId, bahiaId?, actividadId?, fechaPrometida?, motivoCambio?, version }`. `version` es la de la orden, porque puede cambiar `fecha_prometida`.
- Con un vigente del mismo papel (`diagnostico` o `responsable`), lo cierra con `hasta` y exige `motivoCambio`; las actividades `pendiente` del técnico anterior pasan al nuevo, y las `en_curso` o `pausada` lo impiden (409 `tal.asignacion.actividad_abierta`): se terminan o se cancelan antes. Cambiar solo la bahía es otra asignación del mismo técnico.
- Responde 201 `{ asignacion, estadoOrden, advertencias: [{ codigo, mensaje }], version }`. Advertencias que no detienen (BR-TAL-016 es de V1): `tal.bahia.ocupada`, `tal.bahia.tipo_unidad`. Errores: 422 `tal.tecnico.inactivo`, 422 `tal.bahia.inactiva`, 422 `tal.asignacion.motivo_requerido`. Acción `asignada`; bitácora general: sí.
- `POST /ordenes/{id}/asignaciones/{asignacionId}/retirar` `{ motivo }`: solo para `apoyo`.

**Solicitar surtido** — `POST /ordenes/{id}/solicitudes-surtido` (`tal.refaccion.solicitar`)
- Cuerpo `{ lineas: [lineaId], nota? }`; sin `lineas`, todas las que tienen `pendiente > 0`. Marca `solicitada_en`, `solicitada_por` y la nota; repetirla conserva la primera hora. No mueve ni reserva nada, y **no es obligatoria** para entregar. Responde 200 con las líneas. Errores: 422 `BR-TAL-003` (línea no autorizada), 422 `tal.refaccion.nada_pendiente`. Acción `surtido_solicitado`.

**Líneas de la orden sin importes** (IT-557; por delegación, DEC-265) — `GET /ordenes/{id}/lineas` (`tal.orden.consultar`): las líneas de refacción y servicio de la orden con sus cantidades (autorizada, reservada, por surtir, entregada, consumida, devuelta, no requerida), estado y sustituta, incluidas las ya surtidas completas. **Sin precios, importes ni costos.** Filtra por empresa y sucursal de la sesión; 404 si la orden no es de la sucursal.

**Pendientes de surtir** — `GET /surtido-pendiente?q&ordenId&solicitadas&almacenId&pagina&tamano` (`tal.refaccion.entregar`)
- Una fila por línea con `pendiente > 0` de órdenes en los tres estados de entrega: `{ ordenId, folio, estadoOrden, unidad, tecnicoResponsable, lineaId, conceptoId, codigo, descripcion, unidadMedida, almacenId, autorizada, consumida, noRequerida, pendiente, reservada, porSurtir, disponible, solicitadaEn, solicitadaPor, nota }`. Primero lo solicitado, por hora de solicitud; luego lo demás, por la fecha de su autorización (`tal_autorizacion.autorizada_en` de la vigente de su `presupuesto_id`; una línea sustituta usa la de la original). `q` busca por folio, código o descripción.
- Las reservas de la página se piden en una sola llamada (T2) y el disponible con `IExistencias.ConsultarVariosAsync`.

**Entregar al técnico** — `POST /ordenes/{id}/lineas/{lineaId}/entregas` (`tal.refaccion.entregar`); `GET` la misma ruta lista entregas y devoluciones (`tal.orden.consultar`)
- Cuerpo `{ entregaId, cantidad, tecnicoId, almacenId?, nota? }`. `almacenId` es opcional y solo confirma: si no es el de la línea, 422 `tal.refaccion.almacen_distinto` (INV no admite mover una reserva de almacén con el mismo origen; T6). `tecnicoId` debe tener asignación vigente en la orden.
- Responde 201 `{ entregaId, movimientoId, autorizada, consumida, pendiente, reservada, porSurtir }` y `Location`.
- Errores: 422 `BR-TAL-003` (la línea no es de refacción o no está `autorizada`), 422 `BR-TAL-008` con `pendiente` al nivel del error, 422 `BR-INV-006` con `disponible`, 422 `tal.tecnico.no_asignado`, 422 `tal.refaccion.almacen_distinto`, 409 `tal.entrega_refaccion.ya_registrada`, 428 `inv.negativo.autorizar` (punto 7). Acción `refaccion_entregada`; bitácora general: sí.

**Devolver** — `POST /ordenes/{id}/lineas/{lineaId}/devoluciones` (`tal.refaccion.devolver`; solo almacenista y jefe de taller, N4; DEC-209, D12)
- Cuerpo `{ devolucionId, entregaOriginalId, cantidad, motivo, condicion, reponer, tecnicoId, almacenDestinoId?, nota? }`. La nota es obligatoria con `motivo: "danada"`.
- `reponer` es obligatorio y sin valor por omisión: `true` si hace falta otra pieza igual (vuelve a quedar pendiente y se reserva lo que haya); `false` si ya no hace falta (suma a `noRequerida` y no se cobra).
- Responde 201 con los mismos campos que la entrega, más `movimientoId` de la entrada. Errores: 422 `BR-TAL-009` con `devolvible` (más de lo que queda de esa entrega), 422 `tal.devolucion.consumo_clasificado`, 422 `tal.devolucion.entrega_no_valida` (es de otra línea o es una devolución), 422 `tal.almacen.no_definido` (dañada sin un único almacén no vendible), 409 `tal.entrega_refaccion.ya_registrada`. Acción `refaccion_devuelta`; bitácora general: sí.

**Ajustar lo requerido** — `POST /ordenes/{id}/lineas/{lineaId}/ajustar-requerido` (`tal.presupuesto.elaborar`)
- Cuerpo `{ cantidadNoRequerida, motivo, version }`. El valor es **absoluto**, entre 0 y `autorizada − consumida`. Subirlo libera la reserva sobrante; bajarlo vuelve a reservar. Con todo no requerido y nada consumido, la línea pasa a `cancelada` con ese motivo. Mientras la sustituta siga viva, el ajuste no baja de lo que ella reemplaza; si se rechazó o se canceló, sí. Responde 200 con las cantidades. Error: 422 `tal.refaccion.no_requerida_excede`. Acción `requerido_ajustado`.

**Sustituir** — `POST /ordenes/{id}/lineas/{lineaId}/sustituir` (`tal.presupuesto.elaborar`)
- Cuerpo `{ sustitucionId, lineaNuevaId, conceptoId, cantidad, motivo, version }`, con `cantidad ≤ pendiente` de la original. Punto 6. Responde 201 `{ lineaOriginal, lineaNueva, heredaAutorizacion, reservada, porSurtir }`. Errores: 422 `tal.sustitucion.mismo_concepto`, 422 `BR-CAT-005`, 422 `tal.sustitucion.excede_pendiente`, 422 `ven.precio.sin_precio`. Acción `linea_sustituida`; bitácora general: sí.

**Completar reservas** — `POST /ordenes/{id}/completar-reservas` (`tal.refaccion.solicitar`), sin cuerpo: intenta reservar cada `faltante`, sin esperar a la tarea. 200 `{ lineas: [{ lineaId, reservada, porSurtir }], estadoOrden, version }`.

**Actividades** (`tal.actividad.registrar`; crear trabajo y retrabajo, además, con `tal.asignacion.administrar`)
- `GET /ordenes/{id}/actividades` (`tal.orden.consultar`) y `GET /mis-actividades?estado&pagina&tamano`, que es la pantalla de inicio del mecánico: las suyas sin terminar, con folio, unidad, trabajo, fecha prometida, estado, minutos y refacciones pendientes de esa orden. Sin precios ni datos del cliente salvo el nombre.
- Objeto: `{ id, ordenId, lineaId, clase, descripcion, tecnico: { id, nombre }, estado, tiempoEstimadoMin, inicio, fin, minutosReales, tramoAbiertoDesde, observaciones, tramos: [{ id, inicio, fin, motivoPausa, corregido }], version }`. Con un tramo abierto, la pantalla suma el tiempo a partir de `tramoAbiertoDesde` y de la hora del servidor, nunca de la del aparato.
- `POST /ordenes/{id}/actividades` `{ actividadId, clase, lineaId?, descripcion, tecnicoId, tiempoEstimadoMin? }` (201). Al autorizar, SPEC-TAL-002 no crea actividades: las crea el jefe al asignar; la pantalla propone una por línea de mano de obra, con su técnico y su tiempo estimado. Error: 422 `BR-TAL-003` si la línea no está autorizada.
- `POST …/{actId}/iniciar` (también reanuda), `/pausar` `{ motivo }`, `/terminar` `{ observaciones?, archivoIds?, lineaRealizada }`, `/cancelar` `{ motivo }`. Todas responden 200 con la actividad y `estadoOrden`. Iniciar un `trabajo` o `retrabajo` exige responsable vigente con bahía, en cualquier estado (422 `tal.asignacion.requerida`). Errores: 409 `tal.actividad.transicion_invalida`; 409 `tal.tecnico.con_actividad_en_curso` con `{ actividadId, folio, descripcion }` al nivel del error, para que la pantalla ofrezca «Pausar esa y comenzar esta» (dos llamadas).
- `POST …/{actId}/tramos/{tramoId}/corregir` `{ inicio, fin, motivo, version }` (`tal.asignacion.administrar`): solo para un tramo cerrado u olvidado abierto; sin traslape con otro tramo del mismo técnico (422 `tal.actividad.tramo_traslapado`) ni en el futuro. Bitácora general: sí, con los valores anteriores.
- `POST /ordenes/{id}/incidencias` `{ actividadId, descripcion, archivoIds? }`: una actividad `incidencia`, ya terminada y con cero minutos. No cuenta para las condiciones de cierre. Enciende el aviso de la orden en el tablero. Un trabajo adicional no es una incidencia: es un hallazgo (SPEC-TAL-002).

**Terminar el trabajo** — `POST /ordenes/{id}/terminar-trabajo` `{ version }` (`tal.actividad.registrar`). Punto 8.

#### 5. Entrega y devolución, paso a paso
**Orden de bloqueo** (MC §E, con las tablas de aquí): 1) `tal_orden` (`FOR UPDATE`), siempre primero; 2) sus líneas por `numero` y `tal_linea_surtido`; 3) asignaciones y actividades, por identificador; 4) CORE, la autorización; 5) INV: `inv_costo`, `inv_saldo` e `inv_reserva`, que INV toma en ese orden; 6) VEN: documento y anticipos; 7) folio; 8) inserciones, bitácora y eventos. Ninguna transacción de TAL bloquea a la vez un documento de VEN y un saldo de INV. Ningún módulo llama a TAL con un bloqueo tomado, salvo `IRestriccionesDeDocumento`, que **lee sin bloquear** (SPEC-TAL-004). Todo corre en la transacción que abre el canal (ADR-005); TAL no abre otra. Un 1213 o 1205 sube sin tocarse y lo repite completo `ReintentoDeOperacion` (3 intentos).

**Entregar:**
1. Bloquea la orden y la línea. Valida estado, línea, técnico y cantidad.
2. Si `entregaId` ya existe, 409 `tal.entrega_refaccion.ya_registrada` con el registro.
3. Lee la reserva (`IReservas.ConsultarReservaAsync`). Si lo pendiente de la reserva no cubre la cantidad, llama a `ReservarAsync` con `objetivoDeReserva` y `admiteParcial: true`; si aun así no alcanza, 422 `BR-INV-006` y se revierte todo.
4. `IReservas.ConsumirReservaAsync(origen de la línea, origen de la entrega, "salida_consumo_orden", cantidad)`. INV baja existencia y reservado a la vez. **Nunca `RegistrarSalidasAsync`**: dejaría la reserva viva y la pieza contada dos veces.
5. Inserta `tal_entrega_refaccion` con `movimientoId` y costo; suma a `cantidad_consumida`.
6. `RevisarEspera`, `tal_orden_evento`, bitácora y `tal.refaccion.entregada`.

**Devolver:**
1. Bloquea la orden y la línea. `devolvible` = cantidad de la entrega original − Σ de sus devoluciones.
2. `IMovimientosPorDocumento.CompensarAsync(movimientoOriginalId, origen de la devolución, "entrada_devolucion_taller", cantidad, …, almacenDestinoId)`. Sin destino si la pieza es `vendible`: vuelve al almacén del que salió. Si es `no_vendible`, el destino es `almacenDestinoId`, o `IAlmacenes.UnicoNoVendibleAsync`. La entrada va al costo con que salió.
3. Inserta la fila con `sentido = 'devolucion'`; en un solo `UPDATE` resta de `cantidad_consumida` y, con `reponer: false`, suma lo mismo a `cantidad_no_requerida`. Con la orden abierta, la devolución no puede dejar lo consumido por debajo de lo ya clasificado para cancelar (SPEC-TAL-004 §6.1, punto 9): 422 `tal.devolucion.consumo_clasificado`; esa pieza entra después, como reingreso.
4. Con `reponer: true`, `ReservarAsync` con el nuevo `objetivoDeReserva` y parcial. Lo que no haya queda como faltante.
5. `RevisarEspera`, eventos y bitácora como arriba.

#### 6. Casos de surtido

| Caso | Qué pasa |
|---|---|
| Surtido parcial: autorizadas 4, hay 3 | Se reservan 3, `faltante` 1. Se pueden entregar 3 en una o varias entregas. Al llegar la cuarta se reserva sobre la **misma** reserva, que INV ya había pasado a `consumida`: necesita T1 |
| Pieza sin existencia | La línea queda con `faltante` y la orden, en espera; se trabaja en lo demás. TAL no compra: el almacén ve el faltante en «Pendientes de surtir» y pide la compra como siempre; la compra dirigida es V1 |
| Llega la pieza | La tarea `tal.completar_reservas` corre cada 60 segundos (`Plataforma:Taller:SegundosEntreReservas`; `Plataforma:Taller:TareasProgramadas = false` la apaga). Recorre los faltantes por fecha de autorización y luego por identificador (N7), una orden por transacción, y reserva lo que haya. Sin faltantes, la orden en espera vuelve a `en_proceso` y el tablero lo avisa. Queda registrada en `core_tarea_ejecucion`. Hasta un minuto el mostrador puede vender la pieza: se acepta y se vuelve a intentar |
| Pieza distinta de la presupuestada | Nunca se entrega otro concepto sobre una línea. Se sustituye (abajo) y se entrega la línea nueva |
| Sobrante | Devolución `vendible` con `reponer: false`. Baja lo consumido y por tanto lo que se cobrará |
| Pieza equivocada o defectuosa de origen | Devolución con `reponer: true`; `vendible` si es la equivocada, `no_vendible` si viene mal. La reclamación al proveedor es de COM |
| Pieza dañada al instalarla | Devolución `danada`, `no_vendible`, `reponer: true`, con nota. La salida neta de la línea sigue sin pasar de lo autorizado (BR-TAL-008), al cliente se le cobra una pieza y la dañada queda en el almacén no vendible, de donde sale por merma o ajuste autorizado de INV. Quién absorbe el costo, N8 |
| Pieza que no puede regresar (se usó, se rompió sin restos) | No hay devolución. Una pieza más pasa de lo autorizado: exige presupuesto complementario (BR-TAL-005). Si no se le va a cobrar al cliente, el complementario lo dice y el cierre la clasifica como cargo interno (SPEC-TAL-004) |
| Entrega capturada por error | Devolución `equivocada` por la misma cantidad. Nunca se edita |
| Reserva liberada a mano desde INV | La línea queda con faltante. La tarea la vuelve a reservar si hay disponible; si no, pone la orden en espera |
| Pieza que aporta el cliente | Fuera (N2). Una línea con `aporta_cliente` no reserva, no se entrega y no entra a estas rutas: 422 `BR-TAL-003` |
| Existencia física menor que lo reservado | Punto 7 |

**Sustitución.** Con la orden bloqueada:
1. Calcula el precio del concepto nuevo para el cliente con `ICalculoPorOrigen`, en la forma «de lista» (SPEC-TAL-002 §6.1, punto 3). Si VEN pide una autorización de margen o descuento, no hereda.
2. **Hereda la autorización** si el nuevo es equivalente registrado del original (T3) y su precio unitario aplicado es menor o igual (N6): la línea nueva nace `autorizada`, con `presupuestada = autorizada = cantidad`, el precio nuevo, el `presupuesto_id` de la original, `presupuesto_linea_id` nulo y `sustituye_a_id` (columna de MC §D). Su precio firme es el de la propia línea y sus impuestos, los de `tal_sustitucion_impuesto`. La cadena hasta la autorización del cliente se sigue por `sustituye_a_id`; las copias del presupuesto enviado y de la autorización no se tocan.
3. Si no, la línea nueva nace `propuesta` con `sustituye_a_id` en el complementario en borrador de SPEC-TAL-002: se crea si no hay y, si ya hay uno, se agrega a él. Con un complementario enviado y sin respuesta, 409 `tal.presupuesto.version_abierta`: se crea antes su versión siguiente. La original no cambia hasta que el cliente autorice; entonces «registrar autorización» llama a `Sustitucion.Aplicar`, que hace el paso 4 en su transacción (SPEC-TAL-002 §6.1, «Efecto», pasos 3 y 4). Si el cliente no la autoriza, la original sigue autorizada y pendiente.
4. `Sustitucion.Aplicar`, al heredar o al autorizar el cliente: exige que la original tenga esa cantidad `pendiente` (422 `tal.sustitucion.excede_pendiente`), suma `cantidad` a su `noRequerida` con motivo «sustituida», y libera o baja su reserva; si no queda nada pendiente ni consumido, pasa a `cancelada`; si se había consumido una parte, conserva esa parte y se cobra. Luego reserva la línea nueva y llama a `RevisarEspera`. Las dos llamadas a INV van por orden de `conceptoId`.

**Bajar una reserva:** con `pendiente` en cero se llama a `LiberarReservaAsync("tal.orden_linea", ordenId, lineaId, motivo)`; con `pendiente` mayor, a `ReservarAsync` con el objetivo menor.

#### 7. Concurrencia
- **Dos entregas de la misma línea a la vez:** la segunda espera el bloqueo de la orden y valida contra lo que dejó la primera. Cien entregas de 1 sobre una línea autorizada por 10 dejan exactamente 10 movimientos (PI-TAL-11).
- **Entrega contra cancelación, cierre o terminar el trabajo:** todas bloquean la orden primero; la que llega tarde ve el estado nuevo y recibe 409 `tal.orden.estado_no_admitido`.
- **Entrega contra venta de mostrador:** compiten en `inv_saldo`. La venta valida disponible y no puede llevarse lo reservado.
- **Tarea contra una persona:** la tarea también bloquea la orden y vuelve a calcular el faltante dentro; una orden ocupada se salta (`FOR UPDATE SKIP LOCKED`) y queda para la vuelta siguiente.
- **Existencia negativa:** `ConsumirReservaAsync` valida la existencia física. Con `inv.negativo_permitido` apagado, 422 `BR-INV-006`. Encendido, INV pide `inv.negativo.autorizar` (428); como la petición de INV se identifica por el origen, y el origen es `entregaId`, se reenvía **el mismo cuerpo con el mismo `entregaId`** y CORE usa la autorización aprobada (DEC-125, punto 1). INV guarda la autorización en el movimiento; el contrato no la recibe de TAL (T7).
- **Un técnico, dos aparatos:** la llave única de actividad en curso deja pasar un solo inicio; el otro es 409 `tal.tecnico.con_actividad_en_curso`.

#### 8. Mano de obra, tiempos y fin del trabajo
- **Tiempo real:** suma de los tramos cerrados, en segundos, llevada a minutos con redondeo al más cercano (la mitad, hacia arriba) al pausar, terminar o corregir. La hora es la del servidor. De 10:00 a 11:30 son 90 minutos. Los tramos olvidados abiertos no se cierran solos: el tablero marca los que llevan más de 12 horas y el jefe los corrige.
- **El tiempo no cambia el precio.** La mano de obra se cobra como se autorizó (BR-TAL-014). Los minutos sirven para comparar con el estimado; comisiones y productividad son V1.
- **Línea de mano de obra realizada:** al terminar una actividad con `lineaRealizada: true`, si no quedan otras actividades abiertas de esa línea, pasa a `realizada` y `cantidad_consumida = cantidad_autorizada`. No hay mano de obra realizada a medias: si se hizo menos, se cancela la línea y se presupuesta lo hecho. Las líneas `concepto` se marcan `realizada`, con consumida igual a autorizada, al terminar el trabajo. Cancelar una línea autorizada de mano de obra: `POST /ordenes/{id}/lineas/{lineaId}/cancelar` `{ motivo, version }` (`tal.presupuesto.elaborar`), solo sin actividades terminadas ni abiertas; si las hay terminadas, 422 `tal.linea.con_trabajo_hecho`.
- **Terminar el trabajo** revisa, con la orden bloqueada, y devuelve **todas** las faltas juntas en un 422 `tal.orden.trabajo_incompleto` con `detalle: [{ condicion, lineas?, actividades? }]`:
  - `actividades-abiertas`: `pendiente`, `en_curso` o `pausada`;
  - `mano-obra-sin-realizar`: línea autorizada ni realizada ni cancelada;
  - `refaccion-pendiente`: línea con `pendiente > 0`;
  - `complementario-pendiente`: un complementario se autoriza con la orden `autorizada`, `en_proceso` o `en_espera_refaccion`, nunca en calidad, así que la orden no puede salir esperándolo.
  
  Si cumple, las refacciones con consumo pasan a `realizada`, las de consumo cero a `cancelada` con su motivo, y la orden a `en_control_calidad`. Una orden cuyas líneas quedaron todas canceladas también puede terminar: pasa por calidad y cierra sin documento.

#### 9. Eventos que se publican
Sobre y reglas en `catalogo-api.md` §7 y DEC-139: en la transacción del hecho, completos, con `version`, y ninguno en una repetición. Cada fila nueva o cambiada viaja en uno solo.

| Evento | Cuándo | Cuerpo |
|---|---|---|
| `tal.tecnico.registrado`, `.actualizado`; `tal.bahia.registrada`, `.actualizada` | Catálogos | La fila completa |
| `tal.asignacion.registrada`, `.cerrada` | Asignar, reasignar, retirar | La fila, con `ordenId` y folio |
| `tal.refaccion.entregada`, `tal.refaccion.devuelta` | Punto 5 | La fila de `tal_entrega_refaccion` y `linea: { id, autorizada, consumida, noRequerida, estado, version }` |
| `tal.surtido.actualizado` | Solicitar, ajustar lo requerido | La fila de `tal_linea_surtido` si la hay y la línea, con sus cantidades |
| `tal.linea.sustituida` | Sustituir | La línea original y la nueva, completas |
| `tal.actividad.registrada`, `.actualizada` | Cada cambio de estado o corrección | La actividad y el tramo que cambió |

Los cambios de estado sin evento propio en `catalogo-api.md` §7 (`en_diagnostico`, `en_proceso`, `en_espera_refaccion`, `en_control_calidad`) salen como `tal.orden.actualizada` (SPEC-TAL-001 §6.1, punto 5), una sola vez por transacción y con el estado final. INV publica además `inv.movimiento.registrado` e `inv.reserva.*` en la misma transacción. **TAL no escucha eventos en E2:** no existe todavía la entrega local a los módulos que describe `arquitectura-modular.md` §7, solo la bandeja de salida. La llegada de una pieza la detecta la tarea (T4).

#### 10. Contratos que se usan y contratos nuevos

Los que faltan están en MC §F: K1, K2 y K3 (INV), K6 (CAT), K8 (VEN, que fija SPEC-TAL-002) y K12 (CORE). Ya existen y se usan: de INV, `IReservas` (`ReservarAsync`, `ConsumirReservaAsync`, `LiberarReservaAsync`, `ConsultarReservaAsync`), `IMovimientosPorDocumento.CompensarAsync`, `IExistencias.ConsultarVariosAsync` e `IAlmacenes`; de CAT, `IConceptos.ObtenerVariosAsync`; de CORE, `IUsuarios`, `IParametros`, `IBitacora`, `IEventos`, `ITareasProgramadas` e `IEntidadConArchivos`.

- **Almacén:** el de la línea (`tal_orden_linea.almacen_id`), que SPEC-TAL-002 fija con `tal.almacen_surtido`. Debe ser vendible: INV rechaza reservar y consumir de uno que no lo es (`inv.almacen.no_vendible`).
- **Permisos:** los de §5.1, declarados en `PermisosDeTaller`, con los roles de origen de `permisos.md` §3.4 (los roles de taller llegan con E2, DEC-159). Las fotografías del trabajo y de las incidencias son de la entidad `tal_orden_proceso` (SPEC-TAL-001 §6.1, punto 6), con `entidadId` la orden: carga con `tal.actividad.registrar`, lectura con `tal.orden.consultar`. Un `archivoId` que no sea de esta orden es 422 `tal.archivo.no_valido` (`IArchivosVinculados`).
- **`acciones` que agrega a `OrdenDetalle`:** `asignar`, `solicitarSurtido`, `entregarRefaccion`, `devolverRefaccion`, `ajustarRequerido`, `sustituir`, `completarReservas`, `registrarActividad`, `cancelarLinea`, `terminarTrabajo`. La pestaña «Trabajo» de la ficha es de esta especificación.

#### 11. Pantallas
Todas con el Design System, detrás de la bandera `taller` y sin importes. Estados comunes: cargando, vacío con qué hacer, error con «Reintentar», sin permiso (la opción no aparece) y sin conexión con el servidor de la sucursal (no se captura: los botones se bloquean y se dice por qué; no hay cola local).

| Pantalla | Aparato | Contenido y estados |
|---|---|---|
| **Surtido del taller** | PC de almacén o tableta | Tabla de pendientes con filtro «solicitadas»; al elegir una fila, panel con cantidad (propuesta: lo reservado), técnico que recibe y «Entregar». Insignias: `Reservada`, `Parcial`, `Sin existencia`. Lector de código: leer la pieza elige su línea; si es de otra, avisa y no entrega. Al repetirse por red, muestra «Esa entrega ya estaba registrada» con sus datos, no un error. Se refresca cada 30 segundos |
| **Devolver** | PC de almacén o tableta | Desde la entrega: cantidad, por qué, cómo viene la pieza y «¿Hace falta otra igual?», sin respuesta preseleccionada |
| **Refacciones de la orden** | PC y tableta | Por línea: presupuestada, autorizada, entregada, devuelta, pendiente, y lo cobrado después del cierre. Acciones según permiso: solicitar, ajustar, sustituir, completar reservas |
| **Mis trabajos** (mecánico) | Teléfono (desde 390 px) y tableta | Tarjetas con folio, unidad, trabajo y un botón grande según el estado: «Comenzar», «Pausar», «Terminar». Cronómetro con la hora del servidor. Accesos: pedir refacciones, reportar incidencia con foto, reportar trabajo adicional. Con otra actividad corriendo, pregunta antes de pausarla. Botones de 44 px o más y una sola acción principal |
| **Asignación** | PC y tableta | Técnico, bahía, fecha prometida; avisos de bahía ocupada o de tipo no admitido, que no impiden guardar. Propuesta de actividades por línea de mano de obra |
| **Técnicos y bahías** | PC | Listas con alta, cambio y desactivación |

Un teléfono o una tableta se activa como equipo de tipo Taller (ADR-016). El uso en teléfono depende de T9.

#### 12. Pruebas de aceptación
Integración contra la base real; además de §10:
1. AC-TAL-06 a 09 y 13, con existencia, reservado y número de movimientos comprobados en INV.
2. Los recorridos de SPEC-TAL-004 §14, hasta donde llega esta especificación. Surtido parcial: autorizadas 4 con 3 en existencia; se entregan 2 y luego 1; entra 1; la tarea la reserva; se entrega. Cuatro piezas consumidas, tres movimientos de salida, una sola reserva.
3. Devolución con `reponer: true` y nueva entrega: consumida igual a la autorizada, saldo igual a la suma de movimientos y reservado cero.
4. Dañada: la entrada va al almacén no vendible, al costo de la salida; la reposición sale del vendible.
5. Dos entregas con el mismo `entregaId` y distinta `Idempotency-Key`: un movimiento y un 409 con el registro. Con la misma clave, la misma respuesta.
6. Falla inyectada entre el consumo de la reserva y la inserción de la entrega: ni movimiento, ni entrega, ni evento.
7. PI-TAL-03 (espera y reanudación) y PI-TAL-11 (cien entregas a la vez).
8. Sustitución: equivalente y más barata hereda; equivalente y más cara, o no equivalente, queda propuesta sin reservar; con una pieza ya usada, la original conserva su consumo.
9. Mecánico no asignado: 404 en actividades, solicitudes y orden. Almacenista de otra sucursal: 404.
10. INV deshabilitado: la orden completa su surtido sin movimientos (PI-TAL-09).
11. Volumen: 300 órdenes abiertas con 10 líneas cada una; `GET /surtido-pendiente` en 1 segundo o menos, con un número fijo de consultas.
12. En pantalla, a 390 y a 768 px: comenzar, pausar y terminar; y entregar dos veces por un doble toque deja una sola entrega.

**Mutaciones que deben morir:** quitar el `FOR UPDATE` de la orden; quitar la condición del `UPDATE` de `cantidad_consumida` **y** la validación previa (cada una por separado puede sobrevivir: son dos barreras); usar `RegistrarSalidasAsync` en lugar de consumir la reserva; usar la línea de la orden como origen del movimiento; calcular el objetivo de reserva sin sumar lo entregado en bruto; permitir devolver más de lo que queda de una entrega; invertir `reponer`; mandar una pieza dañada al almacén vendible; aceptar una línea `propuesta`; heredar la autorización con precio mayor; quitar la regla de alcance del técnico; quitar la llave de actividad en curso; terminar el trabajo con `pendiente > 0`.

#### 13. Iteraciones

MC §H: OC-01, OC-02, OC-08, OC-12, OC-14, OC-15, OC-24 y OC-25.

#### 14. Dudas
**De negocio. Solo las puede contestar el cliente:**
- **N1. ¿El taller surte del almacén de mostrador o de uno propio?** Es la N8 de SPEC-TAL-002; **recomendación:** el de mostrador. Se agrega una consecuencia: INV solo reserva en almacenes vendibles, así que lo que haya en uno propio también lo verá el mostrador como disponible en la sucursal. Es un parámetro: cambiarlo no obliga a programar.
- **N2 (resuelta, DEC-209, D21). Piezas que trae el cliente e insumos generales.** Es la N9 de SPEC-TAL-002; **recomendación:** no construirlo en la primera parte de E2. Consecuencia aquí: esas piezas no se entregan, no se devuelven y no salen del inventario por la orden; los insumos que sí son del almacén salen por un ajuste autorizado y su costo no entra a la orden. **Resuelto:** fuera de E2; si el cliente pide control, historia de V1.
- **N3. ¿Se entrega alguna pieza antes de que el cliente autorice?** **Recomendación:** no (BR-TAL-003 está confirmada). Aceptarlo obligaría a decidir quién paga si el cliente rechaza.
- **N5. ¿Un mecánico puede tener dos trabajos corriendo a la vez?** (a) No (**recomendada**): los tiempos sirven para comparar, pero debe pausar uno. (b) Sí: más cómodo, y los minutos se cuentan dobles.
- **N7. Si llega una pieza y la esperan dos órdenes, ¿a cuál le toca?** (a) A la que se autorizó primero (**recomendada**). (b) A la de fecha prometida más próxima: salva entregas y puede dejar atrás a un cliente indefinidamente. (c) Lo decide una persona: no se reserva sola.
- **N8. Cuando el mecánico daña una pieza, ¿quién absorbe el costo?** **Recomendación:** el taller, como merma autorizada; al cliente se le cobra una. Si se le descuenta al mecánico, el sistema solo deja constancia de quién la tenía; no calcula descuentos de nómina.

**De negocio. Las puede decidir el dueño del producto:**
- **N4 (resuelta, DEC-209, D12). ¿Quién registra la devolución de una pieza?** `permisos.md` da `tal.refaccion.devolver` también al mecánico. (a) Solo almacenista y jefe de taller (**recomendada**): la entrada la registra quien recibe la pieza; hay que quitar la `P` del mecánico. (b) También el mecánico: más rápido, pero puede subir existencia sin que nadie reciba la pieza. **Resuelto:** la devolución la registran el almacenista y el jefe de taller, no el mecánico. El cambio de `permisos.md` está en SC-025.
- **N6 (resuelta, DEC-209, D13). ¿Una equivalente más barata hereda la autorización?** Los documentos no coinciden: §6.3 dice «igual o menor», FR-TAL-034 y US-TAL-028 dicen que con otro precio se autoriza de nuevo. (a) Igual o menor hereda (**recomendada**): no se detiene un trabajo para cobrar menos. (b) Solo el mismo precio: cualquier diferencia pide llamar al cliente. **Resuelto:** una equivalente registrada que cuesta igual o menos hereda la autorización. El ajuste de FR-TAL-034 y CP-TAL-67 está en SC-025.

**Técnicas:**
- **T1. Surtir un faltante después de entregar lo primero falla hoy.** `Reservas.ReservarAsync` responde `inv.reserva.transicion_invalida` si la reserva está `consumida`, y con una reserva parcial de 3 entregada completa, o después de una devolución con reposición, la reserva ya está en ese estado. **Recomendación:** que INV trate la `consumida` como la `liberada` cuando el objetivo es mayor que lo consumido: la reactiva, toma la diferencia y, si no hay nada que tomar, la deja `consumida` y responde con cero reservado, sin error. Con el objetivo igual a lo consumido, no cambia nada. Cambia la regla de SPEC-INV-001 §5.1 y DEC-122, punto 1. La alternativa, una reserva por tanda con otro origen, complica toda consulta de «qué tiene reservado la línea».
- **T2. Reservas por lote.** La lista de surtido junta muchas órdenes; una orden sola es el caso de una. **Recomendación:** un solo método, K2 de MC §F.
- **T3. Equivalencias en proceso:** CAT las tiene por HTTP y en `cat_equivalencia`, no en `Catalogo.Contratos`.
- **T4. Sin suscripción a eventos dentro del proceso.** **Recomendación:** tarea periódica en E2 en lugar de construir un despachador; se revisa cuando CRM lo necesite. La tarea solo lee si hay faltantes, y casi siempre no hay.
- **T5. INV toma el usuario de la sesión** y una tarea no la tiene. **Recomendación:** `IReservasDesatendidas.ReservarAsync(Guid empresaId, Guid sucursalId, OrigenDocumento origen, Guid conceptoId, Guid almacenId, decimal cantidad, CancellationToken)`, siempre parcial y sin usuario, como ya hace la tarea de reservas vencidas.
- **T6. Cambiar de almacén una línea autorizada** no se puede con la misma reserva. **Recomendación:** fuera de E2; si hace falta, se traspasa la pieza.
- **T7. `ConsumirReservaAsync` no recibe `autorizacionId`.** Funciona reenviando el mismo `entregaId`. **Recomendación:** dejarlo así y cubrirlo con una prueba; con el parámetro apagado, que es lo normal, nunca ocurre.
- **T8. La PC de Almacén no admite `tal`:** el almacenista no podría surtir desde la suya. **Recomendación:** agregarlo en la migración única de OC-06 (MC §F). La alternativa, una PC de Taller en el almacén, obliga a tener dos equipos.
- **T9. Mecánico en teléfono:** la excepción a `diseno-interfaz.md` §3.4 es la T5 de SPEC-TAL-001; aquí se necesita para «Mis trabajos».
- **T10.** `modelo-fisico.md` §4, el diccionario §17 (`movimiento_id` obligatorio) y `catalogo-tablas.md` deben ponerse al día: `movimiento_id` es nulo sin INV y hay dos tablas nuevas, `tal_linea_surtido` y `tal_actividad_tramo`. También `catalogo-api.md` §6, donde la entrega lleva `almacenId` como obligatorio y la clave del encabezado como origen.
- **T11 y T12, resueltas.** La fórmula del faltante y `cantidad_no_requerida` están en MC §B y §D; SPEC-TAL-002 §6.1 aplica la sustitución al autorizar y pone en cero lo no requerido al corregir. La columna existe desde OC-09 y la sustitución se agrega a esa ruta en OC-14: antes no hay líneas que sustituyan a otra.

### 6.2 Entrega al técnico

```mermaid
sequenceDiagram
    participant A as Almacenista
    participant T as TAL
    participant I as INV
    A->>T: Entregar cantidad de la línea al técnico (con clave de idempotencia)
    T->>T: Valida estado de la orden y de la línea, y que no supere lo autorizado
    T->>I: Consumir reserva con salida (origen: línea de la orden)
    I->>I: Bloquea saldo, registra movimiento, consume reserva
    I-->>T: Identificador del movimiento
    T->>T: Registra la entrega con el movimiento y suma a cantidad consumida
    T-->>A: Entrega registrada
    Note over T,I: Todo en una sola transacción
```

### 6.3 Devolución, sustitución y espera

- **Devolución**: valida que no supere lo entregado neto; INV registra la entrada referida a la salida; TAL resta de la cantidad consumida.
- **Sustitución**: se sustituye lo que está pendiente; lo ya entregado se devuelve antes o se queda y se cobra. La línea original pasa a cancelada con motivo "sustituida" solo si no le queda nada pendiente ni consumido; se crea una línea nueva. Si el concepto nuevo es equivalente registrado en `cat_equivalencia` y su precio es igual o menor, hereda la autorización; en otro caso queda como propuesta dentro de un presupuesto complementario (SPEC-TAL-002).
- **Espera**: si al autorizar, devolver con reposición, ajustar o sustituir queda una línea con faltante, la orden pasa a En espera de refacción; intentar una entrega sin existencia se rechaza y no la cambia. Una tarea periódica intenta completar las reservas; si lo logra y ya no hay faltante, la orden regresa a En proceso y el tablero lo muestra.

### 6.4 Actividades

Estados: pendiente → en curso ⇄ pausada → terminada; o cancelada con motivo. `minutos_reales` suma los tramos en curso. La primera actividad iniciada pasa la orden de Autorizada a En proceso.

## 7. Validaciones

| Validación | Regla | Respuesta |
|---|---|---|
| La orden está Autorizada, En proceso o En espera de refacción | BR-TAL-002 | 409 |
| La línea es de tipo refacción y está autorizada | BR-TAL-003 | 422 `BR-TAL-003` |
| entregado − devuelto + no requerido + cantidad ≤ autorizado | BR-TAL-008 | 422 `BR-TAL-008` |
| Hay existencia en el almacén | BR-INV-006 | 422 `BR-INV-006` |
| Devolución ≤ entregado neto | BR-TAL-009 | 422 `BR-TAL-009` |
| El técnico está activo | — | 422 |
| El técnico que registra una actividad está asignado a la orden | Permiso "solo lo propio" | 404 |
| Bahía ocupada por otra orden en proceso | BR-TAL-016 | Advertencia en E2; no bloquea |

## 8. Excepciones y recuperación

| Situación | Tratamiento |
|---|---|
| La misma entrega llega dos veces | Misma clave: se devuelve la entrega registrada. Además, la llave única del movimiento por origen, línea y tipo lo impide en la base |
| Varias entregas parciales de una misma línea | Cada entrega es una línea de origen distinta para INV: el identificador de origen de línea es el de la **entrega**, no el de la línea de la orden; la línea de la orden viaja como dato adicional. Así la llave única no impide entregas parciales legítimas |
| Falla después de registrar el movimiento y antes de registrar la entrega | No puede ocurrir: es una sola transacción |
| Entrega capturada por error | Devolución referida; nunca edición |
| El técnico deja la empresa con actividades abiertas | El jefe de taller reasigna; queda registrado |

La segunda fila precisa el uso del ADR-006 y debe reflejarse en la especificación SPEC-INV-001 §5.

## 9. Seguridad

- El mecánico solo ve y registra en órdenes donde tiene asignación vigente, y no ve precios.
- El almacenista entrega; no modifica líneas ni precios.
- Entregas y devoluciones quedan en la bitácora de la orden y en la bitácora general con usuario y terminal.

## 10. Pruebas

| Nivel | Casos |
|---|---|
| Unitarias | Cálculo de cantidad consumida; reglas de sustitución; estados de la actividad; minutos reales |
| Integración | Entrega con reserva; entrega parcial; devolución; exceso rechazado; repetición con la misma clave; cien entregas concurrentes de la misma línea respetan lo autorizado; espera y salida de espera; operación con INV deshabilitado |
| Aceptación | AC-TAL-06, 07, 08, 09, 13 |
| Seguridad | Mecánico no asignado; almacenista de otra sucursal |

## 11. Plan técnico

Rutas relativas a `src/backend/Modulos/Taller/` y `src/frontend/bibliotecas/taller/`. Es una guía para el plan de la iteración; los nombres definitivos los fija el coordinador.

| Elemento | A crear |
|---|---|
| Entidades | `Tecnico`, `Bahia`, `Asignacion`, `Actividad`, `EntregaRefaccion`; métodos en `OrdenLinea`: `RegistrarEntrega`, `RegistrarDevolucion`, `Sustituir` |
| Contratos de entrada y salida | `AsignarTecnicoPeticion`, `EntregarRefaccionPeticion`, `EntregaRefaccionRespuesta`, `DevolverRefaccionPeticion`, `SustituirLineaPeticion`, `ActividadPeticion`, `SurtidoPendienteElemento` |
| Casos de uso | `AsignarTecnico`, `SolicitarSurtido`, `EntregarRefaccion`, `DevolverRefaccion`, `SustituirLinea`, `IniciarActividad`, `PausarActividad`, `TerminarActividad`, `CompletarReservas` (tarea periódica) |
| Acceso a datos | Repositorios de orden (agregado con líneas), técnicos, bahías, actividades |
| Contrato usado | `Inventarios.Contratos.IMovimientosPorDocumento`, `IReservas`; implementación nula en TAL para cuando INV no está |
| Rutas (DEC-067) | grupo `Asignaciones`, grupo `RefaccionesOrden`, grupo `Actividades` |
| Migraciones | `tal_tecnico`, `tal_bahia`, `tal_asignacion`, `tal_actividad`, `tal_entrega_refaccion`; índices del modelo físico §5 |
| Permisos | Los de la sección 5.1, como migración de datos |
| Interfaz | Pantalla de surtido para el almacén; panel de refacciones de la orden con las cuatro cantidades; lista de actividades del mecánico apta para tableta; diálogo de asignación |
| Pruebas | Las de la sección 10 |

Modifica: `Inventarios.Contratos` (operaciones por documento, si SPEC-INV-001 no las incluyó); menú y rutas del taller.

Orden de implementación: MC §H.

## 12. Preguntas abiertas

Cada una está desarrollada, con recomendación y consecuencias, en las dudas N de §6.1; las de esta lista se conservan como origen. Las que contesta el cliente, sin repetir: `docs/cuestionario-taller.md`.

1. ¿El taller surte del almacén de venta o de uno propio? (Parámetro previsto; pregunta 3 al negocio.)
2. ¿Se permite entregar antes de la autorización en algún caso? La especificación lo impide.
3. Tratamiento de insumos generales y piezas del cliente (FR-TAL-036). **Resuelta (DEC-209, D21): fuera de E2.**

## 13. Aprobación

| Aprobador | Fecha | Decisión |
|---|---|---|
| Dueño del producto | 2026-12-03 | Aprobada (DEC-182) |
| Dueño del producto | 2026-12-04 | Aceptadas las recomendaciones de las dudas D4 a D22 que tocan esta especificación (DEC-209; SC-025). DEC-182 sigue vigente |
