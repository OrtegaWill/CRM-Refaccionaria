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
- `precio_origen` de `ven_documento_linea` y `ven_cotizacion_linea` (`ven/0016`, IT-603): nulo, `empresa` o `sucursal` (`ck_ven_documento_linea_precio_origen`, `ck_ven_cotizacion_linea_precio_origen`); las filas anteriores quedan nulas.
- Portal central (`core/0026`, IT-614): `core_invitacion.tipo` admite `operador` y `organizacion`; `core_acceso_portal.administra_organizacion` (0/1, nunca junto con `es_operador`, `ck_core_acceso_portal_administra_organizacion`) marca al administrador de la organización, que alcanza todas sus empresas y sucursales.
- `precio_origen` de `tal_orden_linea` y `tal_presupuesto_linea` (`tal/0011`, IT-619): nulo, `empresa` o `sucursal` (`ck_tal_orden_linea_precio_origen`, `ck_tal_presupuesto_linea_precio_origen`); las filas anteriores, el cargo por diagnóstico y el convenido sin precio en la lista quedan nulos. La copia firme lo lleva al documento del cierre.
- `unidad_identificador` y `unidad_descripcion` de `ven_cotizacion` (`ven/0017`, IT-608): copia de la unidad al cotizar (BR-VEN-007), nulas sin unidad; las filas anteriores no se rellenan.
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
| `core_aviso` | `empresa_id, clave_unica` (los nulos no chocan) | SPEC-CORE-003 §8: el mismo hecho no avisa dos veces |
| `core_aviso_lectura` | `aviso_id, usuario_id` | SPEC-CORE-003 §8: leer es idempotente |
| `core_licencia` | `organizacion_id, numero`; `activa_organizacion_id` (columna generada: la organización solo si `estado = 'activa'`; `core/0025`) | SPEC-SYN-004 §6: el número solo sube y hay una sola licencia activa por organización (IT-599) |
| `core_credencial_central` | `usuario_id` (una credencial por usuario; la baja la deja en `baja`, no la borra; `core/0027`) | SPEC-SYN-005 §4; DV2-06 = B (IT-609) |
| `core_sesion_emergencia` | `resumen` (el token solo como SHA-256; `core/0027`) | SPEC-SYN-005 §9 (IT-609) |
| `core_autorizacion` | `clave_pendiente` (columna virtual: huella SHA-256 de empresa, sucursal, solicitante, acción, documento, valor y unidad, solo si `estado = 'pendiente'`; `core/0007`) | BR-CORE-004: una sola solicitud pendiente igual por solicitante; antes de crear la llave, las duplicadas previas pasaron a `vencida` |
| `com_requisicion`, `com_orden` | `sucursal_id, folio` (`com/0003`, `com/0005`); `com_orden.compra_id` y `com_compra.orden_id` únicos | BR-CORE-006; una orden da una compra a lo más |
| `com_requisicion_linea`, `com_cotizacion_proveedor_linea`, `com_orden_linea` | `(padre_id, orden)` | Una posición por línea |
| `com_documento_proveedor` | `empresa_id, proveedor_id, tipo, folio_vigente` (generada: el folio solo mientras `estado = 'vigente'`; `com/0006`) | Un folio de proveedor vigente una vez; el cancelado libera el folio |
| `com_documento_proveedor_origen` | `origen_tipo, origen_id, vigente` (`vigente` es 1 o NULL; `com/0006`) | Una recepción o devolución se cubre con un solo documento vigente. Regla BR por verificar (SPEC-COM-002 §5.4) |
| `fin_documento_pagar` | `empresa_id, origen_tipo, origen_id` (`fin/0008`) | Un adeudo por documento de origen (BR-FIN-004) |
| `fin_saldo_favor_proveedor` | `empresa_id, origen_tipo, origen_id` (`fin/0008`) | Un saldo a favor por origen |
| `fin_saldo_favor_proveedor_aplicacion` | `compensa_a_id`; `empresa_id, operacion_id` (`fin/0008`, `fin/0010`) | Una reversa compensa una aplicación una sola vez; la operación es idempotente. Compensar y no editar (BR-FIN-004) |
| `fin_pago_proveedor` | `sucursal_id, folio_serie, folio_numero`; `empresa_id, reversa_operacion_id` (`fin/0009`) | BR-CORE-006; la reversa de un pago es idempotente |
| `fin_pago_proveedor_aplicacion` | `compensa_a_id` (`fin/0008`) | Una compensación por aplicación |
| `fin_devolucion_de_abono` | `empresa_id, origen_tipo, origen_id` (llave primaria, `fin/0006`) | Un abono se devuelve una vez por origen |
| `fis_comprobante` | `global_viva_sucursal, periodo_desde, periodo_hasta, parte` (columna generada: sucursal solo si `tipo = 'global'` y el estado no es rechazado, descartado ni cancelado; `fis/0003`); `cancelacion_id` (`fis/0005`) | BR-FIS-002 (una factura global viva por sucursal, periodo y parte); la cancelación tiene identificador único |
| `ven_documento` | `empresa_id, sucursal_id, origen_tipo, origen_vigente, clase` (`origen_vigente` generada: `origen_id` si hay origen que no es cotización y `estado = 'confirmado'`; `ven/0010`) | BR-TAL-012: un documento confirmado por origen y clase |
| `ter_tercero` | `empresa_id, clave_externa` (`ter/0002`; sensible a mayúsculas) | Carga masiva idempotente por clave del sistema de origen |
| `crm_segmento` | `empresa_id, nombre` (`crm/0005`) | Un nombre de segmento por empresa |
| `tal_tecnico` | `sucursal_id, usuario_id` (`tal/0002`) | Un técnico por usuario y sucursal |
| `tal_bahia` | `sucursal_id, codigo` (`tal/0002`) | Código de bahía único por sucursal |
| `tal_asignacion` | `vigente_clave, papel` (`vigente_clave` generada: `orden_id` si `hasta` es nulo y el papel no es `apoyo`; `tal/0002`) | Un solo diagnóstico y un solo responsable vigentes por orden; el apoyo puede repetirse |
| `syn_revision` | `sucursal_id, operacion_id` (`syn/0013`) | Una operación detenida por sucursal |
| `syn_linea_base` | `abierta_sucursal` (generada: sucursal si `estado` es `preparada` o `abierta`; `syn/0014`) | A lo más una línea base abierta por sucursal |
| `syn_conciliacion` | `sucursal_id, dia, modulo` (`syn/0014`) | Una conciliación por día y módulo |
| `fis_comprobante_documento` | `documento_venta_id, tipo_comprobante` entre comprobantes vigentes | BR-FIS-002 |
| `tal_entrega_refaccion` (planeado) | `movimiento_id` (nulo solo sin INV) | Un movimiento por entrega. Las demás llaves de TAL, en §11 |
| `ven_documento` | `origen_tipo, origen_id, clase` cuando el origen no es una cotización (una cotización se convierte en varios documentos) | BR-TAL-012 |
| `ven_documento`, `ven_documento_linea` | `id`, que genera la terminal (`documentoId`, `lineaId`) | Impide el duplicado aunque cambie la clave de idempotencia (SC-015) |
| `ven_documento_linea_impuesto` | `linea_id, clave` | Un impuesto una vez por línea |
| `ven_documento_linea_autorizacion` | `linea_id, autorizacion_id` | El precio y el margen comparten acción |
| `ven_cotizacion`, `ven_cancelacion`, `ven_devolucion`, `ven_anticipo`, `ven_anticipo_aplicacion` | `id`, que genera la terminal (`cotizacionId`, `cancelacionId`, `devolucionId`, `anticipoId`, `aplicacionId`) | Un identificador ya usado responde 409 con el registro (SC-016) |
| `ven_cotizacion`, `ven_devolucion`, `ven_anticipo` | `sucursal_id, folio_serie, folio_numero` | BR-CORE-006 |
| `ven_cancelacion` | `documento_id` | Un documento se cancela una vez |
| `ven_devolucion_linea` | `devolucion_id, linea_id` | Una línea una vez por devolución |
| `pos_pago`, `pos_movimiento_caja`, `pos_corte`, `fin_abono` | `id`, que genera la terminal (`pagoId`, `movimientoId`, `arqueoId` y `corteId`, `abonoId`) | Un reintento con otra clave no duplica dinero |
| `pos_caja` | `sucursal_id, clave`; `sucursal_id, dispositivo_id` | Una PC en una sola caja; los nulos no chocan |
| `pos_turno` | Un turno abierto por caja y uno por usuario (dos columnas generadas) | BR-POS-005 |
| `pos_corte` | Un corte vigente por turno (columna generada) | BR-POS-003 y BR-POS-004 |
| `pos_corte_forma` | `corte_id, forma_pago_id` | Una fila por forma |
| `fin_linea_credito` | `empresa_id, tercero_id` | BR-FIN-001: una línea por cliente |
| `fin_documento_cobrar` | `documento_venta_id` | Un documento por cobrar por documento de venta |
| `fin_abono_aplicacion` | `compensa_a_id` | Una reversa por aplicación |
| `fin_saldo_favor` | `origen_tipo, origen_id` | Registrar el saldo es idempotente por origen |
| `com_compra` | `sucursal_id, proveedor_id, documento_proveedor` entre las no canceladas (columna generada) |
| `com_producto_proveedor` | `empresa_id, proveedor_id, concepto_id`; `empresa_id, proveedor_id, codigo_proveedor`; un principal por concepto (columna generada) | FR-COM-001 |
| `com_recepcion`, `com_devolucion`, `com_compra` | `id` (`recepcionId`, `devolucionId`, `compraId`, que genera la terminal) y `sucursal_id, folio_serie, folio_numero` | Un reintento con otra clave responde 409 |
| `ter_unidad_propietario` | Un propietario vigente por unidad | BR-TER-004 |
| `cat_concepto` | `empresa_id, codigo` | BR-CAT-001 |
| `cat_politica_precio_sucursal` | `empresa_id, lista_precio_id, alcance` (generada: la categoría o «lista» si es nula). Viaja en la versión «empresa» (lista `politicas`, IT-607) | SPEC-CAT-002 §4 |
| `cat_precio_sucursal` | Un abierto y un inicio activo por `sucursal_id, concepto_id, lista_precio_id` (columnas generadas). Sube por su evento y en la línea base de su sucursal, nunca en la versión; en el central `creado_por` queda nulo (IT-607) | SPEC-CAT-002 §4 y §8 |
| `syn_bandeja_salida` | `sucursal_id, secuencia` | Orden de eventos |
| `syn_sucursal_enlace` | Un enlace no revocado por sucursal (columna generada `sucursal_vigente`) | SPEC-SYN-002 §6 |
| `syn_enlace` | Un enlace no revocado en la sucursal (columna generada `vigente`); `pcs_reenviadas_en` nula hasta el reenvío único de las PCs (`syn/0020`, IT-647) | SPEC-SYN-002 §6 y §8.6 |
| `syn_bandeja_entrada` | `id` (evento) y `sucursal_id, epoca, secuencia` | SPEC-SYN-002 §8.2, BR-SYN-004 |
| `syn_estado_sucursal` | `sucursal_id` (su bloqueo serializa la recepción y la aplicación de la sucursal) | SPEC-SYN-002 §8.2, §8.3 |
| `syn_revision` | `sucursal_id, operacion_id` (una revisión por operación detenida) | SPEC-SYN-002 §8.3, §8.4 |
| `syn_revision_clave` | `revision_id, tipo, clave_id` | SPEC-SYN-002 §8.3 punto 5 |
| `syn_linea_base` | `abierta_sucursal` (generada: una `preparada` o `abierta` por sucursal) | SPEC-SYN-002 §8.6 |
| `syn_linea_base_parte` | `linea_base_id, numero` | SPEC-SYN-002 §8.6 paso 4 |
| `syn_conciliacion` | `sucursal_id, dia, modulo` (una por día y módulo; se actualiza al repetir) | SPEC-SYN-002 §8.10 |
| `syn_salto_folios` | `abierta_sucursal_id` (generada: sucursal si `estado` es `pendiente` o `firmado`; syn/0031) | SPEC-SYN-002 §8.9; DEC-346 |
| `syn_cambio` | `sucursal_id, cursor_cambio` (cursor consecutivo por sucursal destino, de `syn_cambio_contador` bloqueado) | SPEC-SYN-002 §8.8 |
| `syn_orden_recibida` | `id` (el de la orden en el central: se guarda y ejecuta una sola vez) | SPEC-SYN-002 §10 |
| `syn_emergencia` | `sucursal_abierta` (generada: una `emergencia` o `conciliando` por sucursal); `sucursal_id, epoca`; `orden_id` | SPEC-SYN-005 §4; ADR-015 punto 1 |
| `syn_emergencia_local` | `sucursal_activa` (generada: una `ventaSuspendida` o `aplicando` por sucursal; syn/0022); `emergencia_id` (la orden se aplica una sola vez) | SPEC-SYN-005 §4 |
| `syn_emergencia_paso` | `emergencia_id, paso` (un renglón por paso de la conciliación, 1 a 5) | SPEC-SYN-005 §4; ADR-015 punto 9 |
| `syn_codigo_enlace`, `syn_desafio_enlace`, `syn_token_enlace` | `resumen` (SHA-256; el secreto en claro nunca se guarda) | SPEC-SYN-002 §10 |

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
| Documentos de una unidad del cliente | `ven_documento (empresa_id, unidad_id)` (`ven/0015`, IT-598) |
| Ventas del día | `ven_documento (sucursal_id, creado_en)` |
| Pagos de un turno | `pos_pago (turno_id)` |
| Pagos de un documento y reembolsos de un pago | `pos_pago (pagado_tipo, pagado_id)`, `pos_pago (compensa_a_id)` |
| Pendientes de cobro | `ven_documento (sucursal_id, estado, saldo_por_pagar, creado_en)` |
| Línea de venta de un documento | `ven_documento_linea (documento_id)` |
| Cotizaciones por vencer y de un cliente | `ven_cotizacion (sucursal_id, estado, vigente_hasta)`, `ven_cotizacion (cliente_id, creado_en)` |
| Devoluciones de un documento | `ven_devolucion (documento_id)` |
| Anticipos con saldo de un cliente | `ven_anticipo (cliente_id, creado_en)`; `ven_anticipo_aplicacion (anticipo_id)` |
| Descuentos vigentes | `ven_regla_descuento (empresa_id, tipo, activa, vigente_desde)` |
| Turnos y movimientos de caja | `pos_turno (caja_id, estado, abierto_en)`, `pos_movimiento_caja (turno_id)`, `pos_corte (turno_id)` |
| Saldos por cobrar | `fin_documento_cobrar (tercero_id, saldo)` |
| Documentos por cobrar por vencimiento | `fin_documento_cobrar (empresa_id, tercero_id, vence)` |
| Aplicaciones de un documento por cobrar y por origen | `fin_abono_aplicacion (documento_cobrar_id)`, `fin_abono_aplicacion (origen_tipo, origen_id)` |
| Abonos y saldos a favor de un cliente | `fin_abono (tercero_id, creado_en)`, `fin_saldo_favor (tercero_id, saldo, creado_en)`, `fin_saldo_favor_aplicacion (saldo_favor_id)` |
| Compras pendientes de recibir | `com_compra (sucursal_id, estado, creado_en)` |
| Compras de un proveedor | `com_compra (proveedor_id, creado_en)` |
| Recepciones de una compra | `com_recepcion (compra_id)`, `com_recepcion_linea (compra_linea_id)` |
| Devoluciones de una recepción | `com_devolucion (recepcion_id)`, `com_devolucion_linea (recepcion_linea_id)` |
| Historial de costo | `com_costo_historial (proveedor_id, concepto_id, creado_en)` |
| Tablero del taller (planeado) | `tal_orden (empresa_id, sucursal_id, estado, fecha_prometida, id)` |
| Expediente de una unidad (planeado) | `tal_orden (empresa_id, unidad_id, creado_en)` |
| Tareas de un responsable | `crm_tarea (responsable_id, estado, fecha_compromiso)` |
| Oportunidades de un responsable | `crm_oportunidad (empresa_id, sucursal_id, responsable_id, estado, creado_en, id)` |
| Historial de etapas de una oportunidad | `crm_oportunidad_historial (oportunidad_id, version_resultante)` |
| Prospectos de una sucursal | `crm_prospecto_dato (empresa_id, sucursal_id, convertido_en, creado_en)` |
| Bitácora por entidad | `core_bitacora (entidad, entidad_id, creado_en)` |
| Eventos pendientes | `syn_bandeja_salida (estado, secuencia)` |

## 6. Auditoría en la base

- Columnas de origen y cambio en cada tabla (`modelo-logico.md` §1).
- `core_bitacora` de solo inserción: la cuenta de base de datos de la aplicación no tiene permiso de actualizar ni borrar en ella, ni en `inv_movimiento`, `tal_orden_evento`, `fis_bitacora`, `core_intento_de_acceso` (portal, IT-586) y `syn_bandeja_salida`. De esta última, la aplicación sí puede borrar lo ya enviado con secuencia ≤ `purgable_hasta`, porque la purga corre con ella (DEC-139), y desde la sincronización (V1, IT-411, DEC-243) puede actualizarla, porque el envío al central corre con la misma cuenta y marca lo confirmado: el privilegio es de tabla (la declaración no da privilegios por columna) y una prueba de arquitectura vigila que el código solo cambie `estado` y `enviado_en`; el cuerpo, la secuencia, el tipo y la identidad del evento no se reescriben. La estructura la cambia otra cuenta, la de migrar, y los privilegios de operar se conceden tabla por tabla (IT-055).
- No se usan disparadores para la bitácora: el registro lo hace la aplicación en la misma transacción, donde conoce al usuario y a la terminal.

## 7. Concurrencia

| Recurso | Mecanismo |
|---|---|
| Registros editables (maestras, documentos en borrador, órdenes) | Columna `version`; la actualización exige la versión leída |
| Saldo de inventario | Bloqueo de la fila de `inv_saldo` dentro de la transacción; siempre en orden de identificador para evitar bloqueos mutuos |
| Serie de folios | Bloqueo de la fila de `core_serie_folio` |
| Turno de caja | Bloqueo de la fila de `pos_turno` al cerrar (`FOR UPDATE`); los cobros y reembolsos la toman con `FOR SHARE` |
| Flujos de dinero (venta, cancelación, devolución, abono, compra) | Un mismo orden de bloqueo para evitar interbloqueos: turno, documento de venta, anticipos, `inv_costo` y `inv_saldo`, línea de crédito, documentos por cobrar y saldos a favor, folio, inserciones (SPEC-VEN-003 §5.1). Una compra se bloquea antes que INV (SPEC-COM-001 §5.1) |
| Aislamiento de transacciones | Lectura confirmada como nivel por defecto; los bloqueos explícitos cubren lo que exige más |

## 8. Volumen y conservación

| Tabla | Crecimiento | Tratamiento |
|---|---|---|
| `inv_movimiento`, `ven_documento_linea`, `pos_pago`, `fin_abono_aplicacion` | Permanente | Sin purga. Si el volumen lo exige, partición por año |
| `core_bitacora` | Permanente | Archivo anual después de 5 años (NFR-AUD-02) |
| `syn_bandeja_salida` | Alto | **Solo se purgan los enviados** con más de N días. Lo no enviado nunca se borra: en una instalación sin central, la bandeja se conserva completa (DEC-139, que sustituye a DEC-096). Son de 4.6 a 9.5 KB por venta, medidos (SPEC-SYN-002 §12) |
| `core_idempotencia` | Alto | Purga a las 24 horas, la vigencia de la respuesta guardada (SC-015); lo que impide el duplicado después es el identificador de la terminal, que no caduca |
| `core_aviso`, `core_aviso_lectura` | Medio | Solo inserción hasta AV2, que purga los leídos por todos y los caducados con un parámetro de la empresa sin valor por omisión (SPEC-CORE-003 §6.5) |
| `core_licencia`, `core_licencia_tiempo` | Bajo | Sin purga: una fila por licencia instalada y una de tiempo por organización (IT-599). Nivel organización, sin empresa: la licencia se ata a la organización (SPEC-SYN-004 §6) |
| `core_sesion` | Medio | El historial de accesos (filas de `core_sesion`) se conserva 12 meses y puede purgarse después (DEC-292; SPEC-CORE-001 §14); hoy no se purga nada. `core_bitacora` no se purga |
| Archivos | Alto con el taller | Compresión de fotografías al subir; alerta de espacio |

## 9. Estrategia multiempresa y multisucursal en lo físico

Una base por servidor. Aislamiento por columnas (`arquitectura-multiempresa.md`). En la base central conviven todas las organizaciones con las mismas tablas; las columnas de aislamiento encabezan los índices de las tablas grandes.

## 10. Lo que falta para generar el DDL

1. Aprobación de este modelo y de los ADR-003, ADR-004 y ADR-006.
2. Longitudes definitivas de los campos de texto, que dependen de los datos reales del cliente y de los catálogos fiscales.
3. El PAC (define campos de `fis_comprobante`).
4. La taxonomía para vehículo pesado (DP-08), que puede agregar columnas a `aut_configuracion`.

## 11. Taller (TAL): planeado, sin migración

SC-024. No existe `database/migrations/tal` ni código del módulo (DEC-182). Resume llaves, índices y privilegios de SPEC-TAL-001 (modelo común D y §6.1, punto 3), SPEC-TAL-002 (§6.1, punto 2), SPEC-TAL-003 y SPEC-TAL-004 (§6.1, punto 3). Las columnas y restricciones completas están allí y mandan sobre esta tabla.

- `id BINARY(16)`; `empresa_id` y, en las tablas de sucursal, `sucursal_id`, con llave foránea a CORE. Lo de otro módulo (cliente, unidad, concepto, almacén, archivo, documento, movimiento, autorización) va sin llave foránea; entre tablas `tal_`, con ella y sin cascada. `usuario_id` de `tal_tecnico` sí la lleva a `core_usuario`.
- Importes de línea `DECIMAL(18,6)`, del documento `DECIMAL(14,2)` (DEC-142); precios y cantidades `DECIMAL(14,4)`.
- Migraciones: la orden, su bitácora y la recepción van en `tal/0001`; línea, presupuesto y autorización, después de la de técnicos. El número lo da el orden de integración. Los privilegios se declaran en `TablasDeTaller`.
- Privilegios de operar: L leer, I insertar, A actualizar, B borrar.

| Tabla | Llaves únicas e índices | Operar |
|---|---|---|
| `tal_orden` | única `(sucursal_id, folio_serie, folio_numero)`; `(empresa_id, sucursal_id, estado, fecha_prometida, id)`; `(empresa_id, unidad_id, creado_en)`; `(empresa_id, cliente_id, creado_en)`; `(empresa_id, sucursal_id, creado_en, id)`; `(documento_venta_id)` | L I A |
| `tal_orden_evento` | única `(orden_id, numero)`; `(empresa_id, sucursal_id, estado_nuevo, momento)` | L I |
| `tal_orden_linea` | única `(orden_id, numero)`; `(orden_id, estado)`; `(presupuesto_id)`; `(empresa_id, concepto_id, estado)` | L I A |
| `tal_recepcion` | única `(orden_id)` | L I A |
| `tal_verificacion_respuesta` | única `(orden_id, momento, ronda, punto_id)` | L I A |
| `tal_pertenencia` | única `(orden_id, numero)` | L I A |
| `tal_recepcion_borrador` | `(sucursal_id, usuario_id, actualizado_en)` | L I A B |
| `tal_cita` | única `(orden_id)`; `(empresa_id, sucursal_id, momento)` | L I A |
| `tal_lista_verificacion` | única `(empresa_id, momento, vigente_clave)`, columna generada: una activa por tipo | L I A |
| `tal_lista_verificacion_punto` | `(lista_id, numero)` | L I A |
| `tal_recepcion_campo` | única `(empresa_id, tipo_unidad_id, campo)` | L I A |
| `tal_hallazgo` | única `(orden_id, numero)`; `(empresa_id, estado, clase, creado_en)` | L I A |
| `tal_presupuesto` | únicas `(orden_id, version_numero)` y `(orden_id, abierto_clave)`, generada: una versión abierta por orden; `(empresa_id, sucursal_id, estado, vigente_hasta)` | L I A |
| `tal_presupuesto_linea` y sus tablas `_impuesto` y `_autorizacion` | única `(presupuesto_id, orden_linea_id)` en la línea | L I |
| `tal_autorizacion` | única `(corrige_id)`; `(orden_id, autorizada_en)`; `(presupuesto_id)` | L I |
| `tal_autorizacion_linea` | única `(autorizacion_id, orden_linea_id)` | L I |
| `tal_tecnico` | única `(sucursal_id, usuario_id)` | L I A |
| `tal_bahia` | única `(sucursal_id, codigo)` | L I A |
| `tal_asignacion` | única `(vigente_clave, papel)`, generada: un responsable y un diagnóstico vigentes; `(tecnico_id, hasta)`; `(bahia_id, hasta)`; `(orden_id)` | L I A (solo `hasta` y `motivo_cambio`) |
| `tal_linea_surtido` | llave primaria igual a la de la línea; `(orden_id)` | L I A |
| `tal_sustitucion` | única `(linea_nueva_id)`; `(linea_original_id)` | L I |
| `tal_sustitucion_impuesto` | única `(sustitucion_id, clave)` | L I |
| `tal_entrega_refaccion` | única `(movimiento_id)`; `(orden_linea_id, creado_en)`; `(entrega_original_id)`; `(orden_id)` | L I |
| `tal_actividad` | única `(en_curso_tecnico)`, generada: una actividad en curso por técnico; `(orden_id, estado)`; `(tecnico_id, estado)`; `(orden_linea_id)` | L I A |
| `tal_actividad_tramo` | única `(abierto_clave)`, generada: un tramo abierto por actividad; `(actividad_id, inicio)`; `(tecnico_id, inicio)` | L I A |
| `tal_control_calidad` | única `(orden_id, ronda)` | L I |
| `tal_control_calidad_prueba` | única `(control_id, numero)` | L I |
| `tal_cierre` | únicas `(vigente_clave, clase)`, generada: barrera contra dos documentos (BR-TAL-012), `(orden_id, numero)` y `(documento_id)` | L I A (solo `estado`) |
| `tal_cierre_linea` | únicas `(cierre_id, orden_linea_id)` y `(documento_linea_id)` | L I |
| `tal_consumo_no_cobrado` | `(orden_linea_id)`; `(cierre_id)` | L I |
| `tal_entrega` | única `(orden_id)` | L I |
| `tal_garantia` | única `(orden_linea_id)`; `(empresa_id, unidad_id, vigente_hasta_fecha)` | L I |
