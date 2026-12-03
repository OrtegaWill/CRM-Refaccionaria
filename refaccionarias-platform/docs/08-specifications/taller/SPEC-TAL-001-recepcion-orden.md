# SPEC-TAL-001 — Citas, recepción, orden de servicio y expediente

| | |
|---|---|
| Módulo | TAL |
| Entrega | E2 |
| Estado | Borrador — pendiente de aprobación del dueño del producto |
| Depende de | SPEC-TER-001 (terceros y unidades), SPEC-CORE-001, SPEC-CORE-002 (folios, archivos) |
| Decisiones | DEC-036, DEC-041, DEC-054 |

## 1. Objetivo

Recibir la unidad de un cliente dejando constancia de cómo llegó, abrir la orden de servicio que gobernará todo el trabajo y dar acceso a la historia de la unidad.

## 2. Alcance

Incluye: catálogos del taller (listas de verificación; técnicos y bahías se definen en SPEC-TAL-003); cita simple; recepción con ficha, lista de verificación, pertenencias, daños, fotografías y aceptación; apertura de la orden con folio; máquina de estados y bitácora de la orden; cancelación; expediente de la unidad; tablero.

No incluye: agenda con capacidad, órdenes de garantía e internas (V1); diagnóstico y presupuesto (SPEC-TAL-002).

## 3. Requisitos, reglas e historias

| Tipo | Identificadores |
|---|---|
| Requisitos | FR-TAL-001, 003 a 014, 045, 048, 051 |
| Reglas | BR-TAL-001, 002, 017, 020; BR-TER-004; BR-CORE-006 |
| Historias | US-TAL-001 a 004, 022, 024 a 027, 031 |
| Casos de uso | UC-TAL-01, 02, 12, 14, 15 |
| Criterios de aceptación | AC-TAL-01, 02, 03, 19, 21, 22; CP-TAL-50 a 54, 71, 72 |

## 4. Entidades y modelo de datos

`tal_cita`, `tal_orden`, `tal_orden_evento`, `tal_recepcion`, `tal_lista_verificacion`, `tal_lista_verificacion_punto`, `tal_verificacion_respuesta`, `tal_pertenencia`. `tal_orden` está en el diccionario de datos §14.

| Tabla | Columnas propias |
|---|---|
| `tal_cita` | `cliente_id`, `unidad_id` (opcional), `motivo`, `momento`, `duracion_min`, `estado`, `motivo_cancelacion`, `orden_id` |
| `tal_orden_evento` | `orden_id`, `accion`, `estado_anterior`, `estado_nuevo`, `usuario_id`, `dispositivo_id`, `momento`, `nota` — solo inserción |
| `tal_recepcion` | `orden_id`, `lectura_uso`, `nivel_combustible`, `condiciones`, `observaciones`, `recibio_id`, `aceptacion_archivo_id`, `aceptacion_nombre`, `aceptacion_momento`, `sin_aceptacion_motivo` |
| `tal_lista_verificacion` | `nombre`, `momento` (ingreso o calidad), `tipo_unidad_id`, `activa` |
| `tal_lista_verificacion_punto` | `lista_id`, `orden`, `texto`, `tipo_respuesta` (sí o no, bien-regular-mal, texto), `obligatorio` |
| `tal_verificacion_respuesta` | `orden_id`, `punto_id`, `respuesta`, `nota`, `archivo_id` |
| `tal_pertenencia` | `orden_id`, `clase` (pertenencia o daño), `descripcion`, `archivo_id` |

Las fotografías usan el servicio de archivos del núcleo, vinculadas a la orden con una etiqueta de momento (recepción, proceso, terminado, entrega).

## Modelo común de la orden

Contrato único de SPEC-TAL-001 a 004: aquí están la orden, sus estados, la línea, el presupuesto y la autorización del cliente. SPEC-TAL-003 y 004 lo usan y no lo redefinen; sus tablas propias (técnicos, bahías, asignaciones, actividades, entregas al técnico, calidad, consumos no cobrados, entrega y garantías) viven allá. **Donde difiera de §4, §5, §7 o del diccionario §14 a §16, prevalece esta sección.** Dudas: C1, C2… de este modelo, al final de la sección.

### A. Tres objetos distintos

| Objeto | Dueño | Nace | Nunca |
|---|---|---|---|
| Orden de servicio y sus líneas | TAL | Al recibir la unidad | Mueve existencias ni crea saldo por sí misma |
| Reserva, salida y devolución de una refacción | INV | Reserva al autorizar; salida al entregar al técnico; entrada al devolver | Nace del cobro ni del cierre |
| Documento comercial | VEN | En el cierre técnico, una vez (`principal`) | Nace del presupuesto ni de la autorización |

Origen con que TAL se identifica (textos que INV y VEN no interpretan): reserva `OrigenDocumento("tal.orden_linea", ordenId, lineaId)`; salida y devolución `("tal.entrega_refaccion", ordenId, entregaId)`; documento y anticipos `OrigenDeDocumento("tal.orden", ordenId)`.

### B. Estados y transiciones de la orden

Un solo punto del dominio, `Orden.CambiarEstado(destino, accion, contexto)`, valida contra esta tabla, escribe `estado` y `estado_desde` e inserta el renglón de `tal_orden_evento`. Ningún otro código asigna `estado`. Fuera de la tabla: 409 `tal.orden.transicion_invalida` con `estado` y `destino` al nivel del error.

| # | De | A | Quién (permiso) | Operación que la dispara | Condición | Define |
|---|---|---|---|---|---|---|
| 1 | — | `recibida` | `tal.orden.abrir` | Abrir orden | Datos mínimos (BR-TAL-020) | 001 |
| 2 | `recibida` | `en_diagnostico` | `tal.asignacion.administrar` | Asignar técnico con papel `diagnostico` | Aceptación del cliente o su motivo de falta (§6.1 de 001) | 003 |
| 3 | `en_diagnostico` | `presupuestada` | `tal.presupuesto.elaborar` | Enviar la versión | Una línea, vigencia y excepciones autorizadas | 002 |
| 4 | `recibida` | `presupuestada` | `tal.presupuesto.elaborar` | Enviar la versión (trabajo solicitado, sin diagnóstico) | Las de 2 y 3. **Pendiente de C1** | 002 |
| 5 | `presupuestada` | `autorizada` | `tal.presupuesto.registrar_autorizacion` | Registrar autorización | Al menos una línea autorizada, con evidencia | 002 |
| 6 | `presupuestada` | `rechazada` | `tal.presupuesto.registrar_autorizacion` | Registrar autorización | Todas las líneas rechazadas, con evidencia | 002 |
| 7 | `rechazada` | `presupuestada` | `tal.presupuesto.elaborar` | Enviar una versión nueva | Sin documento comercial. **Pendiente de C2** | 002 |
| 8 | `autorizada` | `en_espera_refaccion` | Sistema | Registrar autorización (misma transacción que 5), o entregar sin existencia | Hay **faltante por surtir** (abajo) | 002, 003 |
| 9 | `autorizada` | `en_proceso` | `tal.actividad.registrar` | Iniciar la primera actividad | Técnico y bahía asignados | 003 |
| 10 | `en_proceso` | `en_espera_refaccion` | Sistema | Autorizar un complementario, sustituir o surtir | Hay faltante por surtir | 002, 003 |
| 11 | `en_espera_refaccion` | `en_proceso` | Sistema | Se completa la reserva, o la línea con faltante se cancela | Ya no hay faltante | 003 |
| 12 | `en_proceso` | `en_control_calidad` | `tal.actividad.registrar` | Terminar el trabajo | Actividades terminadas o canceladas con motivo, sin faltante y `complementario_pendiente = 0` | 003 |
| 13 | `en_control_calidad` | `en_proceso` | `tal.calidad.liberar` | Calidad «no pasa» | Motivo | 004 |
| 14 | `en_control_calidad` | `terminada` | `tal.orden.cerrar` | Cierre técnico | BR-TAL-011 completa | 004 |
| 15 | `rechazada` | `terminada` | `tal.orden.cerrar` | Cierre técnico | Sin reservas ni consumos | 004 |
| 16 | `terminada` | `lista_entrega` | Sistema | Cierre técnico (misma transacción que 14 o 15) | Documento comercial creado, o nada que cobrar | 004 |
| 17 | `lista_entrega` | `terminada` | Sistema | Se canceló el documento comercial | Antes de la entrega; SPEC-TAL-004 §8 | 004 |
| 18 | `lista_entrega` | `entregada` | `tal.orden.entregar` | Entregar | BR-TAL-013, lectura de salida y aceptación | 004 |
| 19 | `recibida`, `en_diagnostico`, `presupuestada`, `autorizada` | `cancelada` | `tal.orden.cancelar` | Cancelar | BR-TAL-017; consumo neto cero o clasificado | 001 |
| 20 | `en_espera_refaccion` | `cancelada` | `tal.orden.cancelar` | Cancelar | Las de 19 y ninguna actividad iniciada. **Pendiente de C3** | 001 |

- **Finales:** `entregada` y `cancelada`. No se reabren; un regreso es una orden nueva. **Abiertas:** todas las demás.
- **Pendiente de Cn:** esa fila se agrega a la tabla solo si la duda se aprueba; sin ella el resto del contrato no cambia.
- **Faltante por surtir:** `Σ (cantidad_autorizada − cantidad_consumida − reservado vivo en INV) > 0` en las líneas de refacción `autorizada` que manejan existencias. Basta una línea (CP-TAL-68). Sin INV habilitado siempre es cero. En `en_espera_refaccion` se puede entregar lo ya reservado y trabajar en las demás líneas (SPEC-TAL-003): el estado avisa, no detiene.
- **Complementario:** no cambia el estado de la orden; enciende `complementario_pendiente` desde que se crea su borrador hasta que se autoriza, se rechaza o se descarta.
- **Dos cambios en una transacción** (5 y 8; 14 y 16) dejan dos renglones de bitácora, en orden.

### C. Estados de la línea

| De | A | Cuándo | Define |
|---|---|---|---|
| — | `propuesta` | Se agrega a una versión en borrador | 002 |
| `propuesta` | `autorizada` o `rechazada` | El cliente decide sobre la versión enviada | 002 |
| `propuesta` | `cancelada` | Se retira del borrador, o se descarta su versión | 002 |
| `rechazada` | `propuesta` | Se incluye otra vez en una versión nueva | 002 |
| `autorizada` ⇄ `rechazada` | | Otra autorización corrige la anterior; a `rechazada` solo con consumo neto cero, y libera su reserva | 002 |
| `autorizada` | `realizada` | Mano de obra terminada, o refacción surtida e instalada | 003 |
| `autorizada` | `cancelada` | Con motivo (también «sustituida»), consumo neto cero; libera su reserva | 003 |

Solo `autorizada` se surte y se ejecuta (BR-TAL-003). Las cuatro cantidades (BR-TAL-019): **presupuestada** (editable solo en borrador), **autorizada** (002), **consumida** (003: refacción = entregado − devuelto; mano de obra = realizado) y **cobrada** (004). Cada especificación escribe solo la suya. La mano de obra repetida son líneas distintas: nunca se juntan (BR-TAL-014).

### D. Tablas comunes

Convenciones de `modelo-fisico.md`: `id BINARY(16)` (UUID 7; lo genera la terminal donde la ruta lo dice), `empresa_id` y `sucursal_id` con llave foránea, columnas de origen y `version INT`. Lo ajeno (cliente, unidad, concepto, almacén, archivo, documento, autorización de CORE) es identificador **sin llave foránea**, como en `ven/0001`; entre tablas `tal_` sí hay llave foránea, sin cascada. Migración: `database/migrations/tal/0001`. Importes de línea `DECIMAL(18,6)`, del documento `DECIMAL(14,2)` (DEC-142); precios y cantidades `DECIMAL(14,4)`.

**`tal_orden`** — operar: leer, insertar, actualizar

| Columna | Tipo | Nota |
|---|---|---|
| `folio_serie`, `folio_numero`, `folio` | `VARCHAR(10)`, `BIGINT`, `VARCHAR(40)` | `IFolios`, tipo `tal.orden` |
| `tipo` | `VARCHAR(20)` | `cliente`; `garantia` e `interna` existen en la restricción y la API las rechaza en E2 |
| `estado`, `estado_desde` | `VARCHAR(20)`, `DATETIME(3)` | Tabla B |
| `cliente_id`, `cliente_nombre` | `BINARY(16)`, `VARCHAR(200)` | Copia al abrir; un cambio de propietario posterior no la toca |
| `unidad_id`, `unidad_tipo_id`, `unidad_identificador`, `unidad_descripcion` | `BINARY(16)` ×2, `VARCHAR(50)`, `VARCHAR(200)` | Copia de `UnidadResumen` |
| `unidad_vehiculo`, `unidad_placa`, `unidad_numero_serie` | `VARCHAR(300)`, `VARCHAR(50)` ×2, nulos | Copia de AUT (`ICompatibilidad`); nulos sin AUT |
| `cita_id`, `orden_original_id` | `BINARY(16)` nulos | |
| `motivo_ingreso`, `sintomas` | `TEXT`, `TEXT` nulo | |
| `asesor_id` | `BINARY(16)` | Usuario que recibe |
| `fecha_prometida` | `DATETIME(3)` nulo | |
| `complementario_pendiente`, `sin_aceptacion` | `TINYINT(1)` | `sin_aceptacion` nace en 1 y baja a 0 con la firma |
| `documento_venta_id`, `documento_venta_folio` | `BINARY(16)`, `VARCHAR(40)` nulos | Solo el principal vigente (004) |
| `terminada_en`, `lista_entrega_en`, `pagada_en`, `entregada_en`, `cancelada_en` | `DATETIME(3)` nulos | Las escribe 004, salvo `cancelada_en` (001) |
| `motivo_cancelacion`, `cancelacion_autorizacion_id` | `VARCHAR(300)`, `BINARY(16)` nulos | |

Llaves e índices: única `(sucursal_id, folio_serie, folio_numero)`; `(empresa_id, sucursal_id, estado, fecha_prometida, id)` tablero; `(empresa_id, unidad_id, creado_en)` expediente y orden abierta; `(empresa_id, cliente_id, creado_en)`; `(empresa_id, sucursal_id, creado_en, id)`; `(documento_venta_id)`. Restricciones: listas de `tipo` y `estado`; `(estado = 'cancelada') = (cancelada_en IS NOT NULL)`; `(estado = 'entregada') = (entregada_en IS NOT NULL)`.

**`tal_orden_evento`** — operar: leer, insertar (solo inserción)

`orden_id`, `numero INT` (consecutivo por orden), `accion VARCHAR(60)`, `estado_anterior`, `estado_nuevo` `VARCHAR(20)` nulos, `detalle JSON` nulo (identificadores y cantidades, sin importes ni datos personales), `nota VARCHAR(500)` nula, `autorizacion_id` nula, `usuario_id` nulo (sistema), `dispositivo_id` nulo, `momento DATETIME(3)`. Única `(orden_id, numero)`; índice `(empresa_id, sucursal_id, estado_nuevo, momento)` para los indicadores. Toda operación sobre la orden, cambie o no el estado, deja un renglón; además va a `IBitacora` lo sensible (BR-CORE-003).

**`tal_orden_linea`** — operar: leer, insertar, actualizar

| Columna | Tipo | Nota |
|---|---|---|
| `orden_id`, `numero` | `BINARY(16)`, `INT` | Única `(orden_id, numero)` |
| `presupuesto_id` | `BINARY(16)` | La versión donde está viva |
| `presupuesto_linea_id` | `BINARY(16)` nulo | La copia que el cliente autorizó: de ahí sale el precio firme |
| `tipo` | `VARCHAR(20)` | `mano_obra`, `refaccion`, `concepto`; `servicio_tercero` es V1 |
| `concepto_id`, `libre` | `BINARY(16)`, `TINYINT(1)` | Siempre hay concepto: la mano de obra libre usa el genérico del parámetro (002) |
| `codigo`, `descripcion` | `VARCHAR(50)`, `VARCHAR(200)` | Copia; 200 porque así la guarda VEN |
| `unidad_clave`, `unidad_nombre`, `maneja_existencias` | `VARCHAR(20)`, `VARCHAR(200)`, `TINYINT(1)` | Copia de CAT |
| `almacen_id` | `BINARY(16)` nulo | De donde se reserva y se surte |
| `tecnico_id`, `tiempo_estimado_min`, `hallazgo_id` | nulos | |
| `sustituye_a_id` | `BINARY(16)` nulo | Línea que reemplaza (003) |
| `aporta_cliente` | `TINYINT(1)` | Siempre 0 hasta resolver FR-TAL-036 |
| `compatibilidad` | `VARCHAR(20)` nulo | `aplica`, `verificar`, `sin_aplicacion`; nulo sin AUT. Solo informa |
| `lista_precio_id`, `precio_lista`, `precio_convenido`, `descuento_manual`, `descuento_tipo`, `descuento_porcentaje`, `descuento_monto`, `precio_aplicado`, `base`, `impuestos`, `importe` | Como `ven_cotizacion_linea` | Lo que calculó VEN; TAL no calcula |
| `cantidad_presupuestada`, `cantidad_autorizada`, `cantidad_consumida`, `cantidad_cobrada` | `DECIMAL(14,4)` | Nacen en cero, salvo la primera |
| `estado`, `motivo_cancelacion` | `VARCHAR(20)`, `VARCHAR(300)` nulo | Tabla C |

Restricciones: `0 <= autorizada <= presupuestada`, `0 <= consumida <= autorizada`, `0 <= cobrada <= autorizada`; `propuesta` y `rechazada` tienen autorizada cero; `cancelada` exige motivo. Índices `(orden_id, estado)`, `(presupuesto_id)`, `(empresa_id, concepto_id, estado)` (quién espera esa pieza).

**`tal_presupuesto`** — operar: leer, insertar, actualizar

`orden_id`, `version_numero INT` (consecutivo por orden, también entre complementarios; es el `{version}` de la ruta), `es_complementario`, `estado` (`borrador`, `enviado`, `autorizado`, `rechazado`, `reemplazado`, `descartado`), `vigente_hasta DATE` nulo en borrador, `moneda`, `precios_con_impuesto`, `subtotal`, `descuento_total`, `impuestos`, `total`, `observaciones VARCHAR(1000)`, `huella CHAR(64)` (contenido enviado; nula en borrador), `enviado_en`, `enviado_por`, `motivo_descarte VARCHAR(300)`. «Vencido» no es un estado: es `enviado` con `vigente_hasta` anterior a la fecha local de hoy. Únicas: `(orden_id, version_numero)` y `(orden_id, abierto_clave)`, con `abierto_clave` generada (1 si es `borrador` o `enviado`, nula si no): **una orden tiene como máximo una versión abierta.** Índice `(empresa_id, sucursal_id, estado, vigente_hasta)`.

**`tal_presupuesto_linea`, `tal_presupuesto_linea_impuesto` y `tal_presupuesto_linea_autorizacion`** — operar: leer, insertar (copia inmutable que se escribe al enviar)

Las columnas de copia y precio de `tal_orden_linea` más `presupuesto_id`, `orden_linea_id`, `numero` y `cantidad`; única `(presupuesto_id, orden_linea_id)`. El impuesto, como `ven_cotizacion_linea_impuesto` (`clave`, `nombre`, `tasa`, `monto`); la autorización interna, como `ven_cotizacion_linea_autorizacion` (`accion`, `autorizacion_id`, `autorizador_id`).

**`tal_autorizacion`** — operar: leer, insertar

`orden_id`, `presupuesto_id`, `presupuesto_huella CHAR(64)`, `resultado` (`total`, `parcial`, `rechazo`), `autorizo_nombre VARCHAR(200)`, `medio VARCHAR(20)` (`presencial`, `telefono`, `mensaje`), `evidencia_archivo_id` nulo, `registro_id`, `autorizada_en`, `total_autorizado DECIMAL(14,2)`, `observaciones VARCHAR(1000)`, `corrige_id` nulo (única: una autorización se corrige una vez), `motivo_correccion VARCHAR(300)`. Índices `(orden_id, autorizada_en)` y `(presupuesto_id)`. La vigente de una versión es la que ninguna otra corrige.

**`tal_autorizacion_linea`** — operar: leer, insertar

`autorizacion_id`, `orden_linea_id`, `presupuesto_linea_id`, `decision` (`autorizada`, `rechazada`), `cantidad_autorizada`. Única `(autorizacion_id, orden_linea_id)`. En E2 la decisión es por línea completa: la cantidad es la de la versión o cero.

### E. Concurrencia, orden de bloqueo y quién escribe

- **`tal_orden` es la raíz.** Toda escritura sobre la orden o cualquiera de sus partes empieza con `SELECT … FOR UPDATE` de su fila, compara `version` si la ruta la pide (409 `core.version_obsoleta`) y la sube en 1 al final. Las respuestas devuelven siempre la `version` de la orden. Iniciar, pausar y terminar actividades y las entregas de almacén **no piden** `version` (dos personas trabajan a la vez), pero también bloquean la fila.
- **Orden de bloqueo:** `tal_orden`, sus líneas por `numero`, CORE (autorización), INV (conceptos por identificador), VEN, folio y, al final, eventos y bitácora. Un 1205 o 1213 repite la operación completa (`ReintentoDeOperacion`).
- **Idempotencia:** toda escritura es `.Idempotente()`; además, los identificadores que genera la terminal impiden el duplicado con otra clave.
- **Aislamiento:** empresa y sucursal de la sesión en cada consulta; otra sucursal o empresa, 404 `core.no_existe`.
- **Mecánico:** sin `tal.orden.consultar_todas` solo existen para él las órdenes con asignación vigente (SPEC-TAL-003); las demás, 404. Sin `tal.importe.consultar`, ningún precio, descuento, impuesto ni total viaja: los campos se omiten.

### F. Lo que falta en otros módulos

| Contrato | Dueño | Estado en `main` | Lo necesitan |
|---|---|---|---|
| `ICalculoPorOrigen` (cálculo con precio convenido o firme, 002 §6.1) | VEN | No existe | 002, 004 |
| `IDocumentosPorOrigen`, `IAnticipos` | VEN | Declarados en `Correcciones.cs`, **sin implementación** | 001 (cancelar), 004 |
| Copia firme (precio de lista, descuento e impuestos autorizados) en `LineaPorOrigen` | VEN | `LineaPorOrigen` solo lleva `PrecioAplicado` a cuatro decimales y `Descuento`; con eso el total puede diferir por centavos del autorizado | 004 |
| `IReservas.ConsultarDelDocumentoAsync(tipo, documentoId)` (todas las reservas de la orden en una consulta) | INV | Solo hay consulta por línea | 002, 003, 004 |
| `IServicios` (precio mínimo y duración) e impuestos de un concepto sin precio | CAT | Los datos existen en `cat_servicio_detalle`; no hay contrato | 002 |
| `IUnidades.RegistrarLecturaAsync` | TER | No existe | 001, 004 |
| `IArchivosVinculados` (comprobar que un archivo es de esta orden) | CORE | No existe | 001, 002, 004 |
| Reaccionar a un evento dentro del servidor («documento pagado», «entró la pieza») | CORE o SYN | `IEventos` solo publica en la bandeja; **nadie consume** | 003, 004 |
| Avisos a una persona | CORE | No existe. En E2, las alertas del tablero | 001 a 004 |

### G. Dudas del modelo común

- **C1 (negocio, decide Ortega).** ¿Se puede presupuestar sin pasar por diagnóstico cuando el cliente ya sabe lo que quiere? US-TAL-006 lo pide y el diagrama no lo permite. Recomendación: **sí** (fila 4). Si no: hay que asignar un técnico a un diagnóstico que no se hará.
- **C2 (negocio, decide Ortega).** El cliente rechazó todo y luego cambia de opinión, con la unidad todavía en el taller. Recomendación: **se envía una versión nueva en la misma orden** (fila 7). Si no: se cierra esa orden y se abre otra, con otra recepción y otro folio.
- **C3 (negocio, decide Ortega).** Una orden en espera de refacción, sin nada entregado ni iniciado, ¿se puede cancelar? Recomendación: **sí** (fila 20). Si no: el cliente que se cansa de esperar deja una orden abierta que nadie puede cerrar.

## 5. Contratos de API

| Operación | Ruta | Permiso |
|---|---|---|
| Citas | `POST`, `GET ?fecha=`, `PUT /tal/citas`; `POST /{id}/cancelar`, `/recibir` | `tal.cita.administrar` |
| Abrir orden (recepción) | `POST /tal/ordenes` | `tal.orden.abrir` |
| Borrador de recepción | `PUT /tal/recepciones-borrador/{id}` | `tal.orden.abrir` |
| Ficha, lista, pertenencias | `GET`, `PUT /tal/ordenes/{id}/recepcion` | `tal.orden.abrir` |
| Aceptación del cliente | `POST /tal/ordenes/{id}/recepcion/aceptacion` | `tal.orden.abrir` |
| Consultar orden y bitácora | `GET /tal/ordenes/{id}`, `/bitacora` | `tal.orden.consultar` |
| Cancelar | `POST /tal/ordenes/{id}/cancelar` | `tal.orden.cancelar` |
| Expediente | `GET /tal/unidades/{unidadId}/expediente` | `tal.orden.consultar` |
| Tablero | `GET /tal/tablero` | `tal.orden.consultar` |
| Listas de verificación | `GET`, `POST`, `PUT /tal/listas-verificacion` | `tal.asignacion.administrar` |

Cuerpo de `POST /tal/ordenes`:

```json
{
  "clienteId": "…", "unidadId": "…", "citaId": null,
  "motivoIngreso": "Ruido en suspensión trasera",
  "sintomas": "Al pasar topes",
  "recepcion": {
    "lecturaUso": 182340, "nivelCombustible": "1/2",
    "condiciones": "Golpe en salpicadera derecha",
    "respuestasVerificacion": [{ "puntoId": "…", "respuesta": "bien" }],
    "pertenencias": [{ "clase": "pertenencia", "descripcion": "Gato y llave de cruz" }]
  },
  "fechaPrometida": null
}
```

Respuesta 201: `id`, `folio`, `estado: "recibida"`, `version`. Errores: 422 `BR-TAL-020` con la lista de campos faltantes; 409 si la unidad tiene otra orden abierta y no se envía `confirmarOrdenAbierta: true`.

Respuesta del tablero: una lista por estado abierto; cada tarjeta con `ordenId`, `folio`, `unidad`, `cliente`, `tecnico`, `bahia`, `fechaPrometida`, `diasEnEstado`, `alertas[]`.

## 6. Flujos

- Recepción: `03-business-processes/procesos-taller.md` §1 y UC-TAL-02.
- Máquina de estados: `procesos-taller.md` §2. Se implementa en un solo lugar del dominio (`Orden.CambiarEstado`), que valida la transición y su condición, y escribe el evento de la orden. Ningún otro código asigna el estado.
- Cancelación: UC-TAL-12. Llama a "liberar reservas" de INV; exige que el consumo neto de cada línea sea cero o esté clasificado (SPEC-TAL-004 §4).

## 7. Validaciones

| Validación | Regla | Respuesta |
|---|---|---|
| Cliente activo y no bloqueado para ventas | BR-TER-002 | 422 |
| La unidad pertenece al cliente o se registra el cambio de propietario | BR-TER-004 | 422 con sugerencia |
| Campos mínimos y campos obligatorios configurados para el tipo de unidad | BR-TAL-020 | 422 `BR-TAL-020` |
| Puntos obligatorios de la lista de verificación respondidos | BR-TAL-020 | 422 |
| Lectura de uso no menor que la última registrada, salvo confirmación con nota | — | Advertencia |
| Transición válida | BR-TAL-002 | 409 |
| Cancelación solo desde Recibida, En diagnóstico, Presupuestada o Autorizada | BR-TAL-017 | 409 |

## 8. Excepciones y recuperación

| Situación | Tratamiento |
|---|---|
| Captura interrumpida | El borrador de recepción se guarda en el servidor por usuario; no consume folio |
| El cliente no firma | Orden con `sin_aceptacion` y motivo; visible en el tablero |
| Unidad sin placa ni número de serie | Identificador interno generado; descripción obligatoria |
| Fotografía que no sube por red inestable | La terminal reintenta; la orden puede abrirse y las fotografías agregarse después |
| Orden abierta por error | Cancelación con motivo; el folio se conserva |

## 9. Seguridad

Permisos de la sección 5. El expediente respeta el aislamiento por empresa: una unidad atendida en otra sucursal de la misma empresa se ve; de otra empresa, no. Firmas y fotografías, solo con permiso sobre la orden (NFR-PRO-04).

## 10. Pruebas

| Nivel | Casos |
|---|---|
| Unitarias | Todas las transiciones válidas y todas las inválidas de la máquina de estados (tabla completa); validación de campos obligatorios por configuración |
| Integración | Apertura con folio consecutivo en concurrencia; cita convertida en recepción; cancelación con liberación de reservas; expediente tras cambio de propietario; tablero con 100 órdenes en 2 segundos o menos (NFR-REN-05) |
| Aceptación | AC-TAL-01, 02, 03, 19, 21, 22 |
| Interfaz | Recepción completa en tableta con cámara |

## 11. Plan técnico

| Elemento | A crear |
|---|---|
| Entidades | `Cita`, `Orden` (raíz del agregado, con `CambiarEstado`), `OrdenEvento`, `Recepcion`, `ListaVerificacion`, `PuntoVerificacion`, `RespuestaVerificacion`, `Pertenencia`; tipo `EstadoOrden` con su tabla de transiciones |
| Contratos de entrada y salida | `AbrirOrdenPeticion`, `OrdenResumen`, `OrdenDetalle`, `RecepcionDatos`, `AceptacionPeticion`, `CancelarOrdenPeticion`, `ExpedienteUnidad`, `TableroRespuesta`, `CitaPeticion` |
| Casos de uso | `AgendarCita`, `ReprogramarCita`, `CancelarCita`, `AbrirOrden`, `GuardarBorradorRecepcion`, `RegistrarAceptacion`, `CancelarOrden`, `ConsultarExpediente`, `ConsultarTablero` |
| Acceso a datos | Repositorio de órdenes; consultas de lectura para tablero y expediente |
| Rutas (DEC-067) | grupo `Citas`, grupo `Ordenes`, grupo `Recepcion`, grupo `Tablero`, grupo `Expediente`, grupo `ListasVerificacion` |
| Eventos | `tal.orden.abierta`, `tal.orden.cancelada` |
| Migraciones | Las ocho tablas de la sección 4; serie de folios para órdenes; permisos; parámetros del taller |
| Semilla | Listas de verificación base por tipo de unidad |
| Interfaz | Calendario de citas; asistente de recepción en pasos (cliente y unidad, motivo, ficha, verificación, pertenencias y fotos, firma); detalle de la orden con línea de tiempo; tablero por columnas; expediente de la unidad |
| Contrato publicado | Sección "órdenes de servicio" para la vista única del tercero (TER) |
| Pruebas | Las de la sección 10 |

Orden de implementación: 1) entidad `Orden` con máquina de estados y sus pruebas; 2) apertura con recepción mínima; 3) ficha, verificación y pertenencias; 4) fotografías y aceptación; 5) bitácora y detalle; 6) tablero; 7) expediente; 8) citas; 9) cancelación; 10) ajuste a tableta.

## 12. Preguntas abiertas

1. Campos obligatorios por tipo de unidad del cliente de validación.
2. ¿Firma en pantalla, en papel digitalizado, o ambas?
3. ¿Citas o atención por orden de llegada? (pregunta 9 al negocio).

## 13. Aprobación

| Aprobador | Fecha | Decisión |
|---|---|---|
| Dueño del producto | Pendiente | Pendiente |
