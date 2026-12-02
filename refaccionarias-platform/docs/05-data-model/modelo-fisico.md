# Modelo físico

Fase 3 — 2026-11-29 — Estado: PROPUESTO

Fija las convenciones físicas para MySQL 8 (ADR-003). **No contiene el DDL definitivo**: se genera como migraciones al implementar cada especificación, después de aprobar este modelo [D-15 §3.4].

## 1. Convenciones de nombres

| Elemento | Convención | Ejemplo |
|---|---|---|
| Tabla | `prefijo_de_modulo` + nombre en singular, minúsculas con guion bajo | `inv_movimiento` |
| Columna | Minúsculas con guion bajo; sin prefijo de tabla | `costo_unitario` |
| Llave primaria | `id` | |
| Llave foránea | nombre de la entidad + `_id` | `almacen_id` |
| Restricción de llave foránea | `fk_{tabla}_{columna}` | `fk_inv_movimiento_almacen_id` |
| Índice | `ix_{tabla}_{columnas}`; único: `uq_{tabla}_{columnas}` | `uq_inv_saldo_concepto_almacen` |
| Estados y tipos | Texto corto con valores definidos en el diccionario, validados por restricción | `estado = 'confirmado'` |

Las fuentes usaban nombres en otra forma (`EmpresaId`, `VentaLinea`) [D-05]. Se adopta minúsculas con guion bajo porque MySQL distingue mayúsculas en nombres de tabla según el sistema operativo y la sucursal puede correr en Windows o Linux (NFR-COM-02). El código C# conserva sus propios nombres; el mapeo es automático.

## 2. Tipos

| Dato | Tipo | Nota |
|---|---|---|
| Identificador global | `BINARY(16)` | UUID versión 7 (ADR-004) |
| Clave corta de catálogo estable | `VARCHAR(20)` | Formas de pago, tipos, estados |
| Texto corto | `VARCHAR(n)` con `n` justificado | Códigos 50, nombres 200 |
| Texto largo | `TEXT` | Observaciones, diagnósticos |
| Importe | `DECIMAL(14,2)` | Moneda |
| Precio y costo unitario | `DECIMAL(14,4)` | Evita pérdida en promedios |
| Cantidad | `DECIMAL(14,4)` | Admite unidades fraccionables |
| Porcentaje | `DECIMAL(7,4)` | |
| Fecha y hora | `DATETIME(3)` en hora universal, más la zona de la empresa para presentar | El servidor fecha las operaciones |
| Fecha | `DATE` | Vigencias |
| Lógico | `TINYINT(1)` | |
| Estructura variable | `JSON` | Solo cuerpo de eventos, valores de bitácora, respuestas de listas de verificación y atributos configurables |
| Número de versión | `INT` | Concurrencia optimista |
| Secuencia de evento | `BIGINT` | |

Juego de caracteres `utf8mb4`; comparación insensible a mayúsculas y acentos para búsquedas de texto, y binaria para códigos normalizados.

## 3. Llaves e integridad

- Toda tabla tiene llave primaria `id`.
- Las llaves foráneas se declaran siempre que la relación sea obligatoria según `modelo-logico.md` §8. Sin borrado en cascada: el borrado físico no es una operación del sistema.
- Las llaves únicas de negocio incluyen la columna de aislamiento (`empresa_id` o `sucursal_id`).
- Restricciones de verificación para: cantidades positivas en movimientos, sentido válido, estados dentro de su lista, `autorizada <= presupuestada`, `consumida <= autorizada`.
- Las reglas que cruzan filas (saldo igual a la suma de movimientos) no son restricciones de base: las garantiza la aplicación en la transacción y las comprueba la verificación diaria.

## 4. Llaves únicas que sostienen reglas de negocio

| Tabla | Llave única | Regla |
|---|---|---|
| `inv_movimiento` | `origen_tipo, origen_id, origen_linea_id, tipo` | BR-INV-009: no duplicar movimientos |
| `inv_reserva` | `origen_tipo, origen_id, origen_linea_id` | Una reserva por línea de documento |
| `inv_saldo` | `concepto_id, almacen_id` | BR-INV-002 |
| `core_serie_folio` | `sucursal_id, tipo_documento, serie` | BR-CORE-006 |
| Documentos con folio | `sucursal_id, folio_serie, folio_numero` | BR-CORE-006 |
| `core_idempotencia` | `sucursal_id, clave` | NFR-INT-02 |
| `fis_comprobante_documento` | `documento_venta_id, tipo_comprobante` entre comprobantes vigentes | BR-FIS-002 |
| `tal_entrega_refaccion` | `movimiento_id` | Un movimiento por entrega |
| `ven_documento` | `origen_tipo, origen_id, clase` cuando el origen es una orden | BR-TAL-012 |
| `pos_turno` | Un turno abierto por caja | BR-POS-005 |
| `ter_unidad_propietario` | Un propietario vigente por unidad | BR-TER-004 |
| `cat_concepto` | `empresa_id, codigo` | BR-CAT-001 |
| `syn_bandeja_salida` | `sucursal_id, secuencia` | Orden de eventos |

Donde la unicidad es condicional ("un turno abierto por caja") y MySQL no ofrece índice único parcial, se usa una columna generada que vale la llave cuando la condición se cumple y nulo cuando no; los nulos no chocan.

## 5. Índices

Regla general: un índice por cada llave foránea, por cada llave única de negocio y por cada consulta frecuente identificada en los requisitos. Los demás se agregan con mediciones.

| Consulta frecuente | Índice |
|---|---|
| Buscar concepto por código o código de barras | `cat_codigo (empresa_id, valor)` |
| Buscar por número de parte normalizado | `aut_numero_alterno (empresa_id, numero_normalizado)`, `aut_parte_referencia (numero_normalizado, marca)` (SC-014) |
| Buscar por texto | Índice de texto completo sobre nombre y descripción de `cat_concepto` |
| Partes de una configuración vehicular | `aut_aplicacion (configuracion_id, tipo_parte_id)` |
| Kardex | `inv_movimiento (concepto_id, almacen_id, creado_en)` |
| Reservas de un documento | `inv_reserva (origen_tipo, origen_id)` |
| Documentos de un cliente | `ven_documento (cliente_id, creado_en)` |
| Ventas del día | `ven_documento (sucursal_id, creado_en)` |
| Pagos de un turno | `pos_pago (turno_id)` |
| Saldos por cobrar | `fin_documento_cobrar (tercero_id, saldo)` |
| Tablero del taller | `tal_orden (sucursal_id, estado, fecha_prometida)` |
| Expediente de una unidad | `tal_orden (unidad_id, creado_en)` |
| Tareas de un responsable | `crm_tarea (responsable_id, estado, fecha_compromiso)` |
| Bitácora por entidad | `core_bitacora (entidad, entidad_id, creado_en)` |
| Eventos pendientes | `syn_bandeja_salida (estado, secuencia)` |

## 6. Auditoría en la base

- Columnas de origen y cambio en cada tabla (`modelo-logico.md` §1).
- `core_bitacora` de solo inserción: la cuenta de base de datos de la aplicación no tiene permiso de actualizar ni borrar en ella, ni en `inv_movimiento`, `tal_orden_evento`, `fis_bitacora` y `syn_bandeja_salida` (salvo el cambio de estado de envío, que se hace con una cuenta de la tarea de sincronización).
- No se usan disparadores para la bitácora: el registro lo hace la aplicación en la misma transacción, donde conoce al usuario y a la terminal.

## 7. Concurrencia

| Recurso | Mecanismo |
|---|---|
| Registros editables (maestras, documentos en borrador, órdenes) | Columna `version`; la actualización exige la versión leída |
| Saldo de inventario | Bloqueo de la fila de `inv_saldo` dentro de la transacción; siempre en orden de identificador para evitar bloqueos mutuos |
| Serie de folios | Bloqueo de la fila de `core_serie_folio` |
| Turno de caja | Bloqueo de la fila de `pos_turno` al cerrar |
| Aislamiento de transacciones | Lectura confirmada como nivel por defecto; los bloqueos explícitos cubren lo que exige más |

## 8. Volumen y conservación

| Tabla | Crecimiento | Tratamiento |
|---|---|---|
| `inv_movimiento`, `ven_documento_linea`, `pos_pago` | Permanente | Sin purga. Si el volumen lo exige, partición por año |
| `core_bitacora` | Permanente | Archivo anual después de 5 años (NFR-AUD-02) |
| `syn_bandeja_salida` | Alto | Purga de enviados con más de N días; en instalaciones sin central, purga por antigüedad |
| `core_idempotencia` | Alto | Purga a los 7 días |
| `core_sesion` | Medio | Purga de sesiones cerradas a los 90 días; el historial de accesos queda en bitácora |
| Archivos | Alto con el taller | Compresión de fotografías al subir; alerta de espacio |

## 9. Estrategia multiempresa y multisucursal en lo físico

Una base por servidor. Aislamiento por columnas (`arquitectura-multiempresa.md`). En la base central conviven todas las organizaciones con las mismas tablas; las columnas de aislamiento encabezan los índices de las tablas grandes.

## 10. Lo que falta para generar el DDL

1. Aprobación de este modelo y de los ADR-003, ADR-004 y ADR-006.
2. Longitudes definitivas de los campos de texto, que dependen de los datos reales del cliente y de los catálogos fiscales.
3. El PAC (define campos de `fis_comprobante`).
4. La taxonomía para vehículo pesado (DP-08), que puede agregar columnas a `aut_configuracion`.
