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

Convenciones de `modelo-fisico.md`: `id BINARY(16)` (UUID 7; lo genera la terminal donde la ruta lo dice), `empresa_id` y `sucursal_id` con llave foránea, columnas de origen y `version INT`. Lo ajeno (cliente, unidad, concepto, almacén, archivo, documento, autorización de CORE) es identificador **sin llave foránea**, como en `ven/0001`; entre tablas `tal_` sí hay llave foránea, sin cascada. Migraciones en `database/migrations/tal/`: la orden, su bitácora y la recepción van en `0001`; línea, presupuesto y autorización, en la de SPEC-TAL-002, que se integra después de la de técnicos (SPEC-TAL-003). El número lo da el orden de integración. Importes de línea `DECIMAL(18,6)`, del documento `DECIMAL(14,2)` (DEC-142); precios y cantidades `DECIMAL(14,4)`.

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

### 6.1 Contrato detallado para construir

Lo fija el contrato antes de programar (L5), para que interfaz y servidor se construyan en paralelo. Usa el «Modelo común de la orden» sin repetirlo. **Donde difiera de §4, §5, §7, §8 o §11, prevalece esta sección.** Mientras una duda siga abierta, rige su recomendación, salvo donde diga «no se construye». Lo que el servidor descubra que no cuadra se reporta y no se inventa. Dudas al final (N = de negocio, T = técnica).

#### 1. Reglas comunes
- **Módulo.** `Modulos/Taller/Taller.{Contratos,Dominio,Aplicacion,Api}`, código `tal`, dependencias obligatorias `core`, `ter`, `cat`, `ven` (las de `core_modulo.requiere`, ya sembradas). INV y AUT son opcionales: se piden con el mismo patrón `IIntegracionOpcional<T>` de VEN; VEN la tiene en su capa de aplicación, así que TAL lleva su propia copia (T1).
- **Ningún módulo del núcleo conoce al taller.** TAL implementa los puertos que ya existen: `IEntidadConArchivos`, `ISeccionHistorialTercero`, `IProcesosAbiertos` e `IImpedimentoSuspension` (los dos últimos responden «Hay N órdenes de servicio abiertas»).
- **Estilo:** `catalogo-api.md` §1. Campos en `camelCase`; los valores de enumerado viajan en `camelCase` (`enDiagnostico`, `manoObra`) y se guardan como dice el modelo común (`en_diagnostico`). Fechas del servidor. Toda escritura, con `Idempotency-Key`. `DELETE` solo donde se dice; en lo demás, 405.
- **Errores comunes:** 400 `core.peticion_mal_formada`; 403 `core.permiso.denegado` y `core.modulo.deshabilitado`; 404 `core.no_existe` (inexistente, de otra sucursal o no visible para el mecánico); 409 `core.version_obsoleta` y `tal.orden.transicion_invalida`; 422 `core.datos_invalidos` con `detalle` por campo, todos juntos.

#### 2. Permisos, roles y equipos

Los declara `DeclaracionTaller` (`PermisoDeclarado` con `RolesSemilla`). Roles nuevos de origen: **Asesor de servicio**, **Jefe de taller** y **Mecánico** (migración de CORE con el patrón de `core/0012`; DEC-159). Los demás módulos agregan esos nombres a sus permisos según `permisos.md` §3.

| Permiso | Roles de origen | Qué permite aquí |
|---|---|---|
| `tal.cita.administrar` | Gerente, Asesor, Jefe | Citas |
| `tal.orden.abrir` | Gerente, Asesor, Jefe | Abrir, editar la recepción, aceptar, subir fotografías de ingreso |
| `tal.orden.consultar` | Todos los de la matriz, con Mecánico | Leer órdenes; sin el siguiente, solo las asignadas |
| `tal.orden.consultar_todas` **(nuevo)** | Los mismos, sin Mecánico | Leer todas las de la sucursal, tablero y expediente |
| `tal.importe.consultar` **(nuevo)** | Los mismos, sin Mecánico ni Almacenista | Ver precios y totales |
| `tal.orden.cancelar` (admite límite) | Jefe sin límite; Asesor con límite 0 | Cancelar; con límite 0 pide autorización |
| `tal.orden.cancelacion.autorizar` **(nuevo)** | Administrador, Gerente, Jefe | Autorizar la cancelación que pidió otro |
| `tal.asignacion.administrar` | Gerente, Jefe | Listas de verificación y campos obligatorios |

Los permisos de CORE no conocen «solo lo propio» (la **P** de la matriz); se resuelve como en cotizaciones: permiso base más `consultar_todas` (T2). **Tipo de PC Taller:** ya admite `tal`; se agregan `ter` y `cat` (DEC-128, punto 3) y, si está habilitado, `aut` (T3). Una tableta o un teléfono se registra como equipo de tipo Taller y se activa igual que una PC (ADR-016).

#### 3. Tablas propias (además del modelo común)

Migración `tal/0001`, con `TablasDeTaller` declarando los privilegios de la última columna. Todas llevan `empresa_id`; las marcadas S, también `sucursal_id`.

| Tabla | Columnas | Llaves, índices y restricciones | Operar (L leer, I insertar, A actualizar, B borrar) |
|---|---|---|---|
| `tal_recepcion` (S) | `orden_id`, `lectura_uso DECIMAL(14,4)` nula, `medida_uso VARCHAR(20)`, `lectura_anterior` nula, `lectura_menor_nota VARCHAR(300)` nula, `nivel_combustible VARCHAR(10)` nulo, `condiciones TEXT`, `observaciones TEXT`, `recibio_id`, `recibida_en`, `lista_id` nula, `aceptacion_archivo_id`, `aceptacion_nombre VARCHAR(200)`, `aceptacion_momento`, `aceptacion_huella CHAR(64)`, `sin_aceptacion_motivo VARCHAR(300)` (los cinco, nulos) | Única `(orden_id)`. `nivel_combustible` en `vacio`, `1/4`, `1/2`, `3/4`, `lleno`. Archivo, nombre, momento y huella van los cuatro o ninguno; no conviven con el motivo | L I A |
| `tal_verificacion_respuesta` (S) | `orden_id`, `momento` (`ingreso`, `calidad`), `punto_id`, `numero`, `punto_texto VARCHAR(300)`, `tipo_respuesta`, `obligatorio` (copias), `respuesta VARCHAR(500)`, `nota VARCHAR(500)`, `ronda INT` (1 en ingreso; 004 la usa en calidad) | Única `(orden_id, momento, ronda, punto_id)` | L I A |
| `tal_pertenencia` (S) | `orden_id`, `numero`, `clase` (`pertenencia`, `dano`), `descripcion VARCHAR(300)`, `retirada TINYINT(1)` | Única `(orden_id, numero)` | L I A |
| `tal_recepcion_borrador` (S) | `usuario_id`, `titulo VARCHAR(200)`, `contenido JSON` (hasta 64 KB), `actualizado_en` | `(sucursal_id, usuario_id, actualizado_en)` | L I A **B** |
| `tal_cita` (S) | `cliente_id`, `cliente_nombre`, `unidad_id` nula, `unidad_descripcion` nula, `motivo VARCHAR(500)`, `momento`, `duracion_min INT`, `estado` (`agendada`, `cumplida`, `cancelada`, `no_asistio`), `motivo_cancelacion VARCHAR(300)`, `orden_id` nula | Única `(orden_id)`; `(empresa_id, sucursal_id, momento)`. `cancelada` exige motivo; `cumplida` exige orden | L I A |
| `tal_lista_verificacion` | `nombre VARCHAR(200)`, `momento` (`ingreso`, `calidad`), `tipo_unidad_id` nulo (todas), `activa`, `vigente_clave` generada | Única `(empresa_id, momento, vigente_clave)`: una activa por tipo; `vigente_clave` es el tipo, o ceros si es para todas, y nula si está inactiva | L I A |
| `tal_lista_verificacion_punto` | `lista_id`, `numero`, `texto VARCHAR(300)`, `tipo_respuesta` (`si_no`, `bien_regular_mal`, `texto`), `obligatorio`, `activo` | `(lista_id, numero)` | L I A |
| `tal_recepcion_campo` **(nueva)** | `tipo_unidad_id`, `campo` (`lectura_uso`, `nivel_combustible`, `condiciones`, `sintomas`, `fecha_prometida`, `pertenencias`), `obligatorio` | Única `(empresa_id, tipo_unidad_id, campo)` | L I A |

Las fotografías no se exigen para abrir, porque se suben después de que la orden existe (punto 6). No se siembra ninguna lista ni campo obligatorio: los da el negocio (N1, N2).

**Serie de folios:** tipo `tal.orden`, letra `S` (libre en `SeriesDeFolio.Catalogo`), y se crea sola si falta, como las de INV (T4).

#### 4. Rutas y cuerpos

| Operación | Ruta | Permiso |
|---|---|---|
| Borradores propios | `GET /tal/recepciones-borrador`; `PUT` y `DELETE /tal/recepciones-borrador/{id}` | `tal.orden.abrir` |
| Abrir | `POST /tal/ordenes` | `tal.orden.abrir` |
| Listar, detalle, bitácora | `GET /tal/ordenes`, `/{id}`, `/{id}/bitacora` | `tal.orden.consultar` |
| Editar encabezado | `PUT /tal/ordenes/{id}` | `tal.orden.abrir` |
| Recepción | `GET` (consultar) y `PUT` (abrir) `/tal/ordenes/{id}/recepcion` | |
| Aceptación | `POST /tal/ordenes/{id}/recepcion/aceptacion` | `tal.orden.abrir` |
| Comprobante | `GET /tal/ordenes/{id}/recepcion/pdf` | `tal.orden.consultar` |
| Cancelar | `POST /tal/ordenes/{id}/cancelar` | `tal.orden.cancelar` |
| Tablero y expediente | `GET /tal/tablero`; `GET /tal/unidades/{unidadId}/expediente` | `tal.orden.consultar_todas` |
| Citas | `GET ?desde&hasta`, `POST`, `PUT /{id}`; `POST /{id}/cancelar`, `/{id}/no-asistio`, `/{id}/recibir` en `/tal/citas` | `tal.cita.administrar` |
| Listas de verificación | `GET` (consultar), `POST`, `PUT /{id}` en `/tal/listas-verificacion` | `tal.asignacion.administrar` |
| Campos obligatorios | `GET` (consultar) y `PUT /tal/campos-recepcion/{tipoUnidadId}` | `tal.asignacion.administrar` |

**Abrir** responde 201 con `Location` y el objeto orden.
- **Cuerpo:** `{ ordenId, clienteId, unidadId, citaId?, borradorId?, motivoIngreso, sintomas?, fechaPrometida?, recepcion: { lecturaUso?, lecturaMenorNota?, nivelCombustible?, condiciones?, observaciones?, listaId?, respuestas: [ { puntoId, respuesta, nota? } ], pertenencias: [ { clase, descripcion } ] }, confirmarOrdenAbierta? }`. `ordenId` lo genera la terminal; si ya existe, 409 `tal.orden.ya_abierta` con `ordenId` y `folio`, o la misma respuesta si la clave y el cuerpo son iguales.
- **Validaciones, en este orden:**
  1. Cliente por `ITerceros.ObtenerAsync`: 422 `tal.cliente.no_valido` (inexistente, inactivo, sin rol `cliente` o «público en general»: BR-TAL-001); 422 `tal.cliente.bloqueado` si `BloqueadoVentas`.
  2. Unidad por `IUnidades.ObtenerAsync`: 422 `tal.unidad.no_valida` (inexistente o de baja). Si `PropietarioActualId` no es el cliente, 422 `BR-TER-004` con `propietarioActual: { id, nombre }`; la pantalla ofrece el cambio de propietario por la ruta que ya existe en TER, y TAL no lo hace por su cuenta.
  3. Datos mínimos y campos obligatorios del tipo de unidad, y puntos obligatorios de la lista: 422 `BR-TAL-020` con un renglón de `detalle` por faltante (`recepcion.lecturaUso`, `recepcion.respuestas[puntoId]`). `listaId` debe ser la lista vigente del tipo, o la general si el tipo no tiene propia: 422 `tal.lista.no_vigente`.
  4. Lectura menor que `UnidadResumen.LecturaUso` sin `lecturaMenorNota`: 422 `tal.recepcion.lectura_menor` con `ultimaLectura`. Con nota, procede y queda en la bitácora.
  5. Otra orden abierta de la unidad sin `confirmarOrdenAbierta: true`: 409 `tal.unidad.con_orden_abierta` con `ordenes: [ { id, folio, estado } ]`. Se lee con `FOR UPDATE` sobre el índice `(empresa_id, unidad_id, creado_en)`: de dos aperturas a la vez, una ve a la otra.
  6. Cita `agendada`, de la sucursal y del mismo cliente: 422 `tal.cita.no_valida`.
- **Efecto, una sola transacción:** copia de cliente, unidad y vehículo (`ConfiguracionDeUnidadAsync`, solo con AUT); orden `recibida` con `sin_aceptacion = 1`; recepción, respuestas y pertenencias; cita `cumplida`; borrador borrado; lectura a la unidad (`RegistrarLecturaAsync`, punto 7); **folio al final**; renglón `abrir`, bitácora y evento. Un fallo no deja orden ni consume folio.

**Objeto orden** (`OrdenDetalle`): `{ id, folio, tipo, estado, estadoDesde, cliente: { id, nombre }, unidad: { id, tipoUnidadId, identificador, descripcion, vehiculo, placa, numeroSerie }, citaId, motivoIngreso, sintomas, asesor: { id, nombre }, fechaPrometida, complementarioPendiente, sinAceptacion, recepcion: RecepcionDatos, lineas, presupuestos, autorizaciones (002), asignaciones, actividades (003), documento, entrega (004), cancelacion, alertas: [ … ], acciones: [ … ], version, creadoEn }`. `acciones` son los códigos de lo que **esta persona puede hacer ahora** (`editarRecepcion`, `aceptar`, `cancelar`, `crearPresupuesto`…), calculados con la tabla de transiciones y los permisos: la pantalla no repite la máquina de estados. Cada especificación agrega los suyos.

**Listar:** `?q&estado&abiertas&clienteId&unidadId&tecnicoId&desde&hasta&pagina&tamano&orden`; por omisión, `-creadoEn`. `q` busca en folio, cliente, identificador, placa y número de serie copiados. **Bitácora:** `?pagina&tamano`, por `numero` ascendente: `{ numero, momento, accion, estadoAnterior, estadoNuevo, usuario, nota, detalle }`.

**Editar encabezado:** `{ motivoIngreso?, sintomas?, fechaPrometida?, version }`, en cualquier estado abierto. El cambio de fecha prometida deja el valor anterior en la bitácora.

**Editar recepción:** el mismo objeto `recepcion` de «Abrir» más `version`; `respuestas` y `pertenencias` reemplazan el conjunto (lo que falta se marca, no se borra). Solo en `recibida` o `enDiagnostico` y **sin aceptación**: después, 409 `tal.recepcion.ya_aceptada`. Lo que aparezca más tarde se anota como hallazgo o fotografía, no se cambia lo firmado.

**Aceptación:** `{ nombre, archivoId, huella, version }` o `{ sinAceptacionMotivo, version }`; las dos o ninguna, 422 `core.datos_invalidos`. `huella` es la que devolvió `GET …/recepcion` (SHA-256 del contenido en forma canónica): si la recepción cambió mientras el cliente firmaba, 409 `tal.recepcion.cambio`. El archivo debe ser imagen o PDF subido a la firma de ingreso de **esta** orden: 422 `tal.archivo.no_valido`. Con firma, `sinAceptacion` pasa a falso y la recepción queda congelada. Con motivo, la orden sigue marcada; puede firmarse después. Sin firma ni motivo la orden no pasa a diagnóstico ni a presupuesto: 422 `tal.recepcion.sin_aceptacion` (N7). Solo mientras la orden esté abierta.

**Cancelar:** `{ motivo, autorizacionId?, version }`, `motivo` de 5 a 300 caracteres. Responde 200 con la orden.
1. Bloquea la orden y valida la transición (filas 19 y 20).
2. Consumo neto cero, o clasificado por SPEC-TAL-004; si no, 422 `BR-TAL-017` con `lineas: [ { lineaId, codigo, consumida, sinClasificar } ]`.
3. Anticipos con saldo (`IAnticipos.ConsultarAsync(clienteId, origen)`): 422 `tal.orden.anticipo_pendiente` con sus folios. Primero se devuelven en caja (UC-TAL-12; N9). Mientras VEN no implemente `IAnticipos`, no hay anticipos y el paso se omite.
4. Quien tiene límite 0 en `tal.orden.cancelar`: `IAutorizaciones.ExigirAsync` con acción `tal.orden.cancelacion.autorizar`, documento `tal.orden` e `ordenId`, valor 1 en `Cantidad`, motivo obligatorio y detalles folio, cliente, unidad y estado. Es un 428 la primera vez.
5. `IReservas.LiberarReservaAsync("tal.orden_linea", ordenId, null, motivo)`, si INV está habilitado.
6. Líneas `propuesta` y `autorizada` a `cancelada`; versión abierta a `descartado`; `complementarioPendiente` a falso; orden `cancelada`; evento. El folio se conserva.

**Tablero:** `?tecnicoId&bahiaId&soloRetrasadas`. `{ generadoEn, truncado, columnas: [ { estado, total, tarjetas: [ { ordenId, folio, unidad, vehiculo, cliente, tecnico, bahia, fechaPrometida, diasEnEstado, alertas } ] } ] }`. Una columna por estado abierto, en el orden de `procesos-taller.md` §4; `rechazada` y `terminada` solo si tienen órdenes. Dentro, por fecha prometida (sin fecha, al final) y luego `estadoDesde`. Máximo 300 tarjetas. Alertas: `retraso`, `complementarioPendiente`, `sinAceptacion`, `presupuestoVencido`, `refaccionFaltante`. No hay umbrales inventados: «lleva N días» se muestra, no se juzga. Se resuelve en dos consultas, sin una por tarjeta.

**Expediente:** `{ unidad, propietarioActual, ordenes: { total, datos: [ { id, folio, fecha, estado, cliente, motivoIngreso, lecturaUso, trabajos: [ … ], refacciones: [ { codigo, descripcion, cantidad } ], totalAutorizado? } ] }, recomendaciones: [ { hallazgoId, ordenId, folio, descripcion, gravedad, fecha } ], garantias: [ … ] (004) }`. Por empresa y no por sucursal: incluye las órdenes de otros propietarios (BR-TER-004) y, cuando haya sincronización, las de otras sucursales; abrir el detalle de una de otra sucursal es 404. `refacciones` usa lo consumido, no lo presupuestado. Las mismas órdenes alimentan la vista única del cliente (`ISeccionHistorialTercero`, título «Órdenes de servicio», permiso `tal.orden.consultar_todas`).

**Citas.** `{ citaId, clienteId, unidadId?, motivo, momento, duracionMin }`, `duracionMin` de 5 a 1440. Editar y cancelar (`{ motivo, version }`) solo `agendada`: 409 `tal.cita.transicion_invalida`. `no-asistio` solo después de su hora. `recibir` es una **preparación sin efecto**, como convertir una cotización: devuelve el cuerpo de «Abrir» con los datos de la cita; la cita cambia cuando la orden se abre. Dos citas a la misma hora no se impiden (la capacidad es V1). El calendario se pide por fechas locales de la sucursal.

**Listas y campos.** `{ nombre, momento, tipoUnidadId?, activa, puntos: [ { id?, texto, tipoRespuesta, obligatorio } ], version }`; un punto que ya no viene queda inactivo. Las respuestas guardan copia del texto: cambiar la lista no altera lo firmado. Otra activa para el mismo tipo y momento: 422 `tal.lista.repetida`. Una lista `calidad` la usa SPEC-TAL-004.

#### 5. Eventos publicados

Reglas de `catalogo-api.md` §7. Todos en la transacción de la operación.

| Evento | Cuándo | Cuerpo |
|---|---|---|
| `tal.orden.abierta` | Abrir | `{ ordenId, folio, folioSerie, folioNumero, tipo, estado, clienteId, clienteNombre, unidad: { … }, citaId, motivoIngreso, sintomas, asesorId, fechaPrometida, recepcion: { … }, version, creadoEn }` |
| `tal.orden.actualizada` **(nuevo)** | Editar encabezado o recepción, y aceptación | El mismo cuerpo, completo |
| `tal.orden.cancelada` | Cancelar | `{ ordenId, folio, clienteId, unidadId, estadoAnterior, motivo, autorizacionId, lineasCanceladas: [ id ], version, canceladaEn }` |
| `tal.cita.guardada` **(nuevo)** | Crear, editar, cancelar, no asistió, cumplida | La cita completa |

Los borradores de recepción no publican. Las listas y los campos se distribuyen con la configuración de empresa (V1).

#### 6. Archivos, fotografías y firma
- El servicio es el de CORE (`POST /core/archivos`, multiparte `archivo`, `entidad`, `entidadId`): JPEG, PNG o PDF; tamaño por `core.archivo.tamano_maximo_mb`; un archivo no se edita ni se borra. **CORE exige que la entidad ya exista,** así que la orden se abre primero y las fotografías y la firma se suben después. Lo que no se subió se reintenta; la orden ya es válida.
- Cada momento es una entidad declarada por TAL, porque CORE admite un solo permiso de carga y otro de lectura por entidad. `entidadId` es la orden, salvo donde se dice:

| Entidad | Carga | Lectura |
|---|---|---|
| `tal_orden_ingreso` (fotografías de recepción) | `tal.orden.abrir` | `tal.orden.consultar` |
| `tal_orden_firma_ingreso` | `tal.orden.abrir` | `tal.orden.consultar_todas` |
| `tal_hallazgo` (002; `entidadId` es el hallazgo) | `tal.diagnostico.registrar` | `tal.orden.consultar` |
| `tal_orden_autorizacion` (002: firma o captura del mensaje) | `tal.presupuesto.registrar_autorizacion` | `tal.orden.consultar_todas` |
| `tal_orden_proceso` (003), `tal_orden_terminado`, `tal_orden_firma_entrega` (004) | Las de su especificación | |

- `ExisteAsync` recibe solo la empresa: la implementación de TAL agrega la sucursal y la visibilidad del mecánico con `IContextoOperacion` e `IPermisos`. Así, una fotografía de una orden ajena responde 404 aunque se conozca su identificador (NFR-PRO-04).
- La pantalla reduce la imagen a 1600 píxeles por lado en JPEG antes de subirla y quita la ubicación. La firma es un PNG del trazo; en papel, la fotografía o el PDF de la hoja firmada sirve igual (N3).

#### 7. Contratos nuevos que pide a otros módulos
- **TER, `IUnidades.RegistrarLecturaAsync(empresaId, unidadId, lectura, permitirMenor, cancelacion)`** → `Resultado<decimal>` con la lectura guardada. Dentro de la transacción de quien llama; una menor sin permiso devuelve la actual y no cambia nada.
- **CORE, `IArchivosVinculados.ObtenerAsync(entidad, entidadId, archivoIds, cancelacion)`** → los archivos que existen y están vinculados a esa entidad: `{ id, nombre, tipo, tamano, resumen, creadoEn }`. Solo lectura, de la empresa y sucursal de la sesión.

#### 8. Pantallas

Distribución TAL de `diseno-interfaz.md` §6. Todas con cargando, vacío, error con reintento y sin permiso; teclado completo; `violacionesAxe` sin hallazgos. Bandera `taller`, apagada.

| Pantalla | Contenido y estados |
|---|---|
| Tablero | Columnas con desplazamiento horizontal; en menos de 1024 px, una columna a la vez con selector y contador. Se actualiza cada 30 segundos mientras está visible y al volver a ella. La alerta lleva texto, no solo color |
| Recepción (asistente) | 1) cliente y unidad, con expediente a un toque y alta de ambos sin salir; 2) motivo y síntomas; 3) ficha; 4) lista de verificación; 5) pertenencias y daños; **6) revisar y abrir: aquí nace el folio**; 7) fotografías; 8) firma o motivo, y comprobante. El borrador se guarda al cambiar de paso y cada 20 segundos si hubo cambios |
| Ficha de la orden | Encabezado con estado y `acciones`; pestañas Recepción, Diagnóstico, Presupuesto, Trabajo, Entrega y Bitácora; cada especificación llena las suyas |
| Expediente | Línea de tiempo, recomendaciones pendientes y garantías |
| Citas | Día y semana; en teléfono, lista del día |
| Configuración del taller | Listas de verificación y campos obligatorios |

**Tableta y teléfono en el patio (FR-TAL-048).** Recepción, hallazgos y actividades funcionan a 768 px y a 390 px de ancho, con controles de 44 px o más, cámara trasera por el selector de archivos del navegador y firma con el dedo en pantalla completa. `diseno-interfaz.md` §3.4 reserva hoy el teléfono para consulta: se agrega esta excepción (T5). Sin red con el servidor, lo capturado se conserva en la pantalla con el aviso «Sin conexión con el servidor», las fotografías pendientes muestran su estado y se reintentan; nada se guarda como dato del negocio en el equipo (§8 de ese documento). Cerrar con algo pendiente pide confirmación.

#### 9. Pruebas de aceptación y mutaciones

Integración por HTTP con un `EscenarioTaller` ficticio, además de §10:
1. Abrir con mínimos: folio, `recibida`, quien recibe y fecha (AC-TAL-01). Falta un campo configurado: 422 con ese campo y **el folio siguiente no se salta** (AC-TAL-02).
2. La tabla B completa: cada par de estados, los permitidos y todos los demás, contra literales propios (AC-TAL-03).
3. Cincuenta aperturas a la vez: folios consecutivos sin huecos. Dos a la vez de la misma unidad: una sola pasa sin confirmación.
4. Misma clave: una orden. Otra clave con el mismo `ordenId`: 409.
5. Unidad de otro propietario, de baja o de otra empresa; cliente bloqueado; «público en general».
6. Firma: con huella vieja, 409; con un archivo de otra orden, 422; después de firmar, editar la recepción, 409. Sin firma y con motivo: marca «sin aceptación» (CP-TAL-51).
7. Cancelar con reserva: el disponible vuelve a su valor (AC-TAL-19). Con piezas sin devolver, 422 (CP-TAL-71). El asesor recibe 428 y quien pidió no se autoriza a sí mismo.
8. Mecánico no asignado: 404 en orden, bitácora, recepción y fotografía; asignado: sin importes. Tablero y expediente: 403.
9. Cita a recepción y cancelada sin motivo (CP-TAL-52). Expediente tras cambio de propietario y con recomendación pendiente (AC-TAL-22).
10. Tablero con 100 órdenes abiertas sobre 20,000 históricas en 2 segundos o menos.
11. Cuenta de operar: `UPDATE` y `DELETE` en `tal_orden_evento` fallan por privilegio.

**Deben morir:** quitar `sucursal_id` de una consulta; permitir una transición fuera de la tabla; asignar el folio antes de validar; no comparar la huella al firmar; no liberar reservas al cancelar; cancelar con consumo sin clasificar; saltar la autorización con límite 0; no filtrar por asignación; aceptar un archivo de otra orden.

#### 10. Iteraciones, en orden

| # | Contenido | Clase | Depende de |
|---|---|---|---|
| 001-1 | Módulo `tal`, migración `tal/0001`, máquina de estados con su prueba de tabla, permisos, tres roles, tipo de PC, serie de folios; contratos nuevos de TER y CORE | Compleja | — |
| 001-2 | Abrir, recepción, borradores, listas y campos, aceptación, archivos, detalle, lista, bitácora y comprobante | Compleja | 001-1 |
| 001-3 | Pantallas: recepción, ficha y configuración, en escritorio, tableta y teléfono | Compleja | Contrato de 001-2 |
| 001-4 | Tablero, expediente, vista única del cliente y citas, con sus pantallas | Compleja | 001-2 |
| 001-5 | Cancelar, con reservas, consumo y anticipos | Compleja (inventario) | 001-2; SPEC-TAL-002 autorización y SPEC-TAL-003 entrega para cubrir el caso 7 |

#### 11. Dudas

**Solo las puede contestar el cliente**
- **N1.** Campos obligatorios al recibir, por tipo de unidad. Recomendación: empezar solo con los mínimos y exigir lectura de uso. Más campos: mejor respaldo ante un reclamo, recepción más lenta. Menos: lo contrario. Se cambia en pantalla, no detiene la construcción.
- **N2.** Puntos de la lista de verificación de ingreso. Recomendación: que entregue la hoja que usa hoy. Sin ella, el paso no aparece en la recepción; el sistema no la inventa.
- **N3.** ¿Firma en pantalla, en papel digitalizado o ambas? Recomendación: **ambas**; el servidor las trata igual. Solo pantalla: exige tableta en recepción. Solo papel: hay que fotografiar cada hoja.
- **N4.** Texto que el cliente acepta al firmar (responsabilidad por pertenencias, plazo para recoger, uso de sus datos). Recomendación: que lo dé el negocio con su asesor legal. Mientras tanto el comprobante lleva solo los datos capturados, sin condiciones, y protege menos.
- **N5.** ¿Trabaja con citas o por orden de llegada? Recomendación: construir citas al final (001-4). Si no las usa, basta no dar el permiso.
- **N6.** ¿Paga siempre el dueño de la unidad (flotillas, aseguradoras, arrendadoras)? Recomendación: en E2 el cliente de la orden es el propietario. Si paga otro con frecuencia, hay que agregar «quién paga» a la orden antes de 001-1, porque cambia el documento comercial.

**Las decide Ortega**
- **N7.** ¿Se puede empezar sin firma? Recomendación: sí, **con motivo registrado**; sin firma ni motivo no se avanza. Exigir firma siempre: detiene las unidades que deja un chofer. No exigir nada: se pierde la constancia.
- **N8.** ¿Quién cancela una orden? Recomendación: el jefe de taller directo; el asesor, con autorización del gerente o del jefe. Que cancele cualquiera: más rápido y sin control.
- **N9.** Orden con anticipo que se cancela. Recomendación: **primero se devuelve el anticipo en caja** y luego se cancela. Si se permite antes, queda dinero del cliente ligado a una orden cerrada y alguien debe acordarse.
- **N10.** ¿Cuánto tiempo se conservan fotografías y firmas? Recomendación: no borrar nada en E2 y revisar el plazo con asesoría legal (NFR-PRO-01). Consecuencia: el disco y el respaldo crecen; CORE avisa al 85 %.

**Técnicas (decide el coordinador)**
- **T1.** `IIntegracionOpcional` está en `Ventas.Aplicacion`. Recomendación: moverla a `Core.Contratos` cuando la use el tercer módulo; aquí, copia propia.
- **T2.** Permisos nuevos `tal.orden.consultar_todas`, `tal.importe.consultar` y `tal.orden.cancelacion.autorizar`: agregarlos a `permisos.md`. Recomendación: sí.
- **T3.** `aut` en el tipo de PC Taller no está decidido (DEC-128 nombra clientes y catálogo). Recomendación: sí, para buscar refacciones por vehículo.
- **T4.** La letra de la serie vive en `Core.Dominio`. Es un rótulo de tipo de documento, como los de VEN o COM, no lógica de taller. Recomendación: agregar el renglón y crearla sola.
- **T5.** Excepción de teléfono en `diseno-interfaz.md` §3.4 para TAL. Recomendación: sí, por FR-TAL-048; es cambio visible y lo aprueba Ortega con la especificación.
- **T6.** Retención de borradores de recepción: llevan datos personales. Recomendación: borrar los que no se tocan en 30 días al guardar cualquier otro.
- **T7.** Las tres tablas o columnas que no estaban en el catálogo (`tal_recepcion_campo`, `tal_recepcion_borrador`, copias de vehículo) y los cambios de `permisos.md`, `catalogo-api.md`, `modelo-fisico.md` y el diccionario se registran como solicitud de cambio al aprobar.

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

1. Campos obligatorios por tipo de unidad del cliente de validación (N1 de §6.1).
2. ¿Firma en pantalla, en papel digitalizado, o ambas? (N3 de §6.1).
3. ¿Citas o atención por orden de llegada? (pregunta 9 al negocio; N5 de §6.1).

El resto, con recomendación y consecuencia: C1 a C3 del modelo común y N1 a N10 y T1 a T7 de §6.1.

## 13. Aprobación

| Aprobador | Fecha | Decisión |
|---|---|---|
| Dueño del producto | Pendiente | Pendiente |
