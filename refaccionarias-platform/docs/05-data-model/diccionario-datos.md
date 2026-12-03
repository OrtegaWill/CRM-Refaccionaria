# Diccionario de datos

Fase 3 — 2026-11-29 — Estado: PROPUESTO

Detalla las columnas de las tablas que sostienen las reglas críticas de E1 y E2. Las tablas restantes de `catalogo-tablas.md` se detallan en la especificación de su funcionalidad (`08-specifications`), con este mismo formato. Las columnas comunes (`id`, aislamiento, origen, cambio) están en `modelo-logico.md` §1 y no se repiten.

Columnas: **Ob.** = obligatoria. **DP** = dato personal (NFR-PRO-01).

## 1. Valores de estados y tipos

| Campo | Valores |
|---|---|
| `cat_concepto.tipo` | `producto`, `servicio`, `concepto` |
| `cat_concepto.estado` | `activo`, `descontinuado`, `sustituido`, `inactivo` |
| `inv_movimiento.tipo` | `entrada_compra`, `entrada_traspaso`, `entrada_devolucion_cliente`, `entrada_devolucion_taller`, `entrada_apertura`, `salida_venta`, `salida_traspaso`, `salida_merma`, `salida_devolucion_proveedor`, `salida_consumo_orden`, `ajuste_conteo`, `entrada_ajuste`, `salida_ajuste` (SC-013) |
| `inv_reserva.estado` | `activa`, `consumida`, `liberada` |
| `inv_traspaso.estado` | `solicitado`, `autorizado`, `rechazado`, `enviado`, `recibido_parcial`, `recibido`, `cerrado` |
| `ven_cotizacion.estado` | `abierta`, `convertida`, `vencida`, `perdida` |
| `ven_documento.estado` | `confirmado`, `cancelado` |
| `ven_documento_linea.descuento_tipo` | `ninguno`, `cliente`, `producto`, `categoria`, `volumen`, `promocion`, `manual` |
| `pos_pago.estado` | `confirmado`, `devuelto` (la fila de un pago no se actualiza: «devuelto» se deriva de los pagos que lo compensan y solo viaja en las respuestas, SPEC-VEN-003 T6) |
| `ven_documento_linea.tipo_concepto` | `producto`, `servicio`, `concepto` (los de `cat_concepto.tipo`) |
| `ven_regla_descuento.tipo` | `producto`, `categoria`, `volumen`, `promocion` |
| `ven_devolucion.resolucion` | `reembolso`, `saldoFavor` |
| `ven_devolucion_linea.destino` | `vendible`, `noVendible`, `noReingresa` |
| `ven_anticipo_aplicacion.tipo` | `aplicacion`, `devolucion` (una reversa es otra fila con `compensa_a_id`) |
| `pos_turno.estado` | `abierto`, `cerrado` |
| `pos_movimiento_caja.tipo` | `entrada`, `salida`, `retiro` |
| `pos_corte.tipo` | `arqueo`, `corte` |
| `pos_corte.estado` | `vigente`, `anulado` |
| `core_forma_pago.tipo` | `efectivo`, `electronico`, `otro` (SC-015) |
| `fin_linea_credito.estado` | `activa`, `cancelada` |
| `fin_documento_cobrar.estado` | `abierto`, `saldado`, `cancelado` |
| `fin_abono.estado` | `vigente`, `revertido` |
| `fin_abono.excedente_tipo` | `saldoFavor`, `cambio`; nulo si no hubo excedente |
| `fin_abono_aplicacion.tipo` | `abono`, `devolucion`, `cancelacion`, `saldoFavor`, `reversa` |
| `fin_abono_aplicacion.origen_tipo` | `fin.abono`, `ven.devolucion`, `ven.cancelacion`, `fin.saldo_favor` |
| `com_compra.estado` | `registrada`, `parcial`, `recibida`, `cerrada`, `cancelada` |
| `com_recepcion.tipo` | `recepcion`, `correccion` |
| `com_devolucion_linea.origen` | `vendible`, `danada` |
| `core_autorizacion.estado` | `pendiente`, `aprobada`, `rechazada`, `vencida`, `usada` |
| `syn_dispositivo.estado` | `pendiente`, `activo`, `bloqueado` |
| `tal_orden.estado` | `recibida`, `en_diagnostico`, `presupuestada`, `autorizada`, `rechazada`, `en_proceso`, `en_espera_refaccion`, `en_control_calidad`, `terminada`, `lista_entrega`, `entregada`, `cancelada` |
| `tal_orden.tipo` | `cliente`, `garantia`, `interna` |
| `tal_orden_linea.tipo` | `mano_obra`, `refaccion`, `servicio_tercero`, `concepto` |
| `tal_orden_linea.estado` | `propuesta`, `autorizada`, `rechazada`, `realizada`, `cancelada` |
| `tal_autorizacion.resultado` | `total`, `parcial`, `rechazo` |
| `tal_autorizacion.medio` | `presencial`, `telefono`, `mensaje`, `liga` (catálogo ampliable) |
| `tal_entrega_refaccion.sentido` | `entrega`, `devolucion` |
| `tal_consumo_no_cobrado.clasificacion` | `garantia`, `cortesia`, `cargo_interno` |

## 2. `ter_tercero`

| Columna | Tipo | Ob. | Descripción | DP |
|---|---|---|---|---|
| `tipo_persona` | Clave | Sí | Física o moral | |
| `nombre` | Texto 200 | Sí | Nombre o razón social | Sí |
| `nombre_comercial` | Texto 200 | No | | |
| `identificador_fiscal` | Texto 20 | No | Único por empresa salvo valores genéricos | Sí |
| `clasificacion_id` | Identificador | No | Clasificación de cliente | |
| `estado` | Clave | Sí | Activo o inactivo | |
| `bloqueado_ventas`, `bloqueado_compras` | Lógico | Sí | Con motivo en bitácora | |
| `es_publico_general` | Lógico | Sí | Uno por empresa | |

## 3. `ter_unidad`

| Columna | Tipo | Ob. | Descripción | DP |
|---|---|---|---|---|
| `tipo_unidad_id` | Identificador | Sí | Automóvil, tractocamión, remolque, maquinaria, equipo (configurable) | |
| `identificador` | Texto 50 | Sí | Placa, número de serie o identificador interno; único por empresa y tipo | Sí |
| `descripcion` | Texto 200 | Sí | Descripción legible de la unidad | |
| `medida_uso` | Clave | Sí | Kilómetros u horas | |
| `lectura_uso` | Cantidad | No | Última lectura conocida | |
| `estado` | Clave | Sí | Activa o baja | |

## 4. `cat_concepto`

| Columna | Tipo | Ob. | Descripción |
|---|---|---|---|
| `tipo` | Clave | Sí | Ver valores |
| `codigo` | Texto 50 | Sí | Código interno, único por empresa |
| `nombre` | Texto 200 | Sí | |
| `descripcion` | Texto largo | No | |
| `categoria_id`, `marca_id` | Identificador | No | |
| `unidad_medida_id` | Identificador | Sí | |
| `maneja_existencias` | Lógico | Sí | Falso para servicio y concepto |
| `costo_referencia` | Costo | No | Usado hasta la primera compra |
| `estado` | Clave | Sí | Ver valores |
| `sustituto_id` | Identificador | No | Cuando el estado es sustituido |

## 5. `inv_movimiento`

| Columna | Tipo | Ob. | Descripción |
|---|---|---|---|
| `concepto_id` | Identificador | Sí | Producto |
| `almacen_id` | Identificador | Sí | |
| `tipo` | Clave | Sí | Ver valores |
| `sentido` | Entero | Sí | +1 entrada, −1 salida |
| `cantidad` | Cantidad | Sí | Siempre positiva |
| `costo_unitario` | Costo | Sí | Entradas: costo de adquisición. Salidas: costo promedio vigente |
| `origen_tipo` | Clave | Sí | Tipo de documento de origen |
| `origen_id` | Identificador | Sí | Documento de origen |
| `origen_linea_id` | Identificador | Sí | Línea del documento |
| `compensa_a_id` | Identificador | No | Movimiento que este corrige (BR-INV-001) |
| `existencia_resultante` | Cantidad | Sí | Saldo después del movimiento; acelera el kardex |
| `costo_promedio_resultante` | Costo | Sí | Costo promedio de la sucursal después del movimiento; permite valuar a una fecha pasada (SC-013) |
| `autorizacion_id` | Identificador | No | Cuando el movimiento exigió autorización |

Sin columnas de cambio: la fila no se modifica.

## 6. `inv_saldo`

| Columna | Tipo | Ob. | Descripción |
|---|---|---|---|
| `concepto_id`, `almacen_id` | Identificador | Sí | Llave única |
| `existencia` | Cantidad | Sí | Suma de movimientos; puede ser negativa solo con autorización |
| `reservado` | Cantidad | Sí | Suma de reservas activas pendientes de consumir |
| `en_transito` | Cantidad | Sí | Enviado hacia este almacén y aún no recibido |
| `ultimo_movimiento_id` | Identificador | No | Para la verificación |

Disponible no se guarda: es `existencia − reservado`.

**`inv_costo`** (SC-013, BR-INV-008): `sucursal_id` y `concepto_id` (llave única) y `costo_promedio`. El costo promedio es por producto y sucursal, no por almacén.

## 7. `inv_reserva`

| Columna | Tipo | Ob. | Descripción |
|---|---|---|---|
| `concepto_id`, `almacen_id` | Identificador | Sí | |
| `cantidad` | Cantidad | Sí | Reservada originalmente |
| `cantidad_consumida` | Cantidad | Sí | Lo ya surtido contra la reserva |
| `vigente_hasta` | Fecha y hora | No | Las reservas de órdenes de servicio no vencen solas |
| `estado` | Clave | Sí | Ver valores |
| `origen_tipo`, `origen_id`, `origen_linea_id` | | Sí | Llave única |
| `liberada_motivo` | Texto 200 | No | |

## 8. `ven_documento`

Importes a dos decimales (`modelo-fisico.md` §2). El `id` es el `documentoId` que genera la terminal (SPEC-VEN-001 §6.1, T1): es la llave primaria y por eso la base impide repetir un documento aunque cambie la clave de idempotencia (SC-015).

| Columna | Tipo | Ob. | Descripción | DP |
|---|---|---|---|---|
| `folio_serie`, `folio_numero` | Texto, entero | Sí | Serie `ven.venta`; se asigna casi al final de la transacción | |
| `cliente_id` | Identificador | Sí | | |
| `cliente_nombre` | Texto 200 | Sí | Copia al confirmar | Sí |
| `estado` | Clave | Sí | Ver valores | |
| `clase` | Clave | Sí | `principal` o `complementario` | |
| `origen_tipo`, `origen_id` | Texto 50, identificador | No | Texto opaco `modulo.entidad`: cotización, pedido u orden de servicio | |
| `vendedor_id` | Identificador | Sí | El usuario de la sesión | |
| `turno_id` | Identificador | No | Turno en que se confirmó; dato opaco que entrega POS, sin llave foránea | |
| `subtotal`, `descuento_total`, `impuestos`, `total` | Importe | Sí | Suma de las líneas; nunca se recalculan sobre el documento (BR-CAT-006) | |
| `a_credito` | Lógico | Sí | Verdadero si `importe_a_credito` es mayor que cero | |
| `importe_a_credito` | Importe | Sí | Lo que quedó a crédito (SC-015, VEN-001 T6 y T11) | |
| `importe_pagado` | Importe | Sí | Pagado neto en caja: pagos aplicados menos reembolsos (`IPagosDeDocumento`; SC-016) | |
| `importe_anticipos` | Importe | Sí | Anticipos aplicados, menos los regresados (SC-016) | |
| `importe_saldo_favor` | Importe | Sí | Saldo a favor aplicado, menos el regresado (SC-016) | |
| `importe_devuelto` | Importe | Sí | Importe de las devoluciones registradas (SC-016) | |
| `saldo_por_pagar` | Importe | Sí | **`total − importe_devuelto − importe_pagado − importe_anticipos − importe_saldo_favor − crédito vigente`**, nunca negativo; la identidad la garantiza la aplicación, no una restricción de base (SC-016, VEN-003 T2) | |
| `moneda` | Clave | Sí | MXN en E1 | |
| `precios_con_impuesto` | Lógico | Sí | Copia del valor de **la lista de precios** usada; la empresa solo da el valor por omisión (SC-015, DEC-116 y DEC-125; BR-CAT-007) | |

Un documento usa una sola lista, por eso guarda un solo valor. «Pendiente de cobro» y «pagado» no son estados: se derivan del saldo. La cancelación y las devoluciones se consultan en `ven_cancelacion` y `ven_devolucion`.

## 9. `ven_documento_linea`

El `id` es el `lineaId` que genera la terminal; es la llave primaria y el origen del movimiento de inventario (`ven.documento_linea`).

| Columna | Tipo | Ob. | Descripción |
|---|---|---|---|
| `documento_id` | Identificador | Sí | |
| `concepto_id` | Identificador | Sí | |
| `tipo_concepto` | Clave | Sí | Copia del tipo del concepto (SC-015) |
| `codigo`, `descripcion` | Texto 50, texto 200 | Sí | Copia al confirmar (BR-VEN-007) |
| `unidad_clave`, `unidad_nombre` | Texto 20, texto 200 | Sí | Copia de la unidad (SC-015); reemplaza a la columna `unidad` |
| `cantidad` | Cantidad | Sí | |
| `lista_precio_id` | Identificador | Sí | Lista de la que salió el precio (copia, sin llave foránea) |
| `precio_lista` | Precio | Sí | |
| `precio_aplicado` | Precio | Sí | Informativo: `importe ÷ cantidad`. El importe es el que manda |
| `descuento_tipo` | Clave | Sí | Ver valores |
| `descuento_porcentaje` | Porcentaje | Sí | Cero si no hay |
| `descuento_monto` | Importe | Sí | Cero si no hay |
| `base` | Importe | Sí | Base gravable de la línea; `base + Σ impuestos = importe` |
| `importe` | Importe | Sí | Lo que paga el cliente por la línea |
| `costo_unitario` | Costo | No | Costo promedio al vender, el que devuelve INV; base del margen. Solo se lee con `cat.costo.consultar` |
| `surtida_por_origen` | Lógico | Sí | Verdadero: no genera movimiento (BR-VEN-011) |
| `almacen_id` | Identificador | No | Almacén de salida |
| `cantidad_devuelta` | Cantidad | Sí | Suma de las devoluciones registradas |
| `origen_linea_id` | Identificador | No | Línea del documento de origen (la de la cotización o de la orden) |

Los impuestos y las autorizaciones de una línea son varios; ya no viven en la línea (SC-015, VEN-001 T11):

**`ven_documento_linea_impuesto`**: `linea_id`; `clave` (Texto 20) y `nombre` (Texto 200) del impuesto, copia; `tasa` (Porcentaje) y `monto` (Importe), copia. Llave única `linea_id, clave`. El centavo sobrante del redondeo va en el primer impuesto.

**`ven_documento_linea_autorizacion`**: `linea_id`; `accion` (Texto 80; `ven.descuento.autorizar`, `ven.precio.autorizar`, `ven.margen.autorizar`, `inv.negativo.autorizar`); `autorizacion_id` y `autorizador_id` (Identificador); `heredada` (Lógico; verdadero si la venta recibió la referencia de la autorización de su cotización sin consumir otra, DEC-131 punto 7). Hasta tres por línea (descuento, precio y margen) y el precio y el margen comparten la acción: la llave única es `linea_id, autorizacion_id`. La autorización de crédito va en el documento, no en la línea; su rastro es la bitácora.

## 10. `pos_pago`

El `id` es el `pagoId` que genera la terminal; es la llave primaria, así que un reintento con otra clave no duplica dinero (409 `pos.pago.ya_registrado`). Solo se inserta: ni se edita ni se borra.

| Columna | Tipo | Ob. | Descripción |
|---|---|---|---|
| `turno_id` | Identificador | Sí | El turno abierto del usuario de la sesión; en un reembolso, el de quien atiende |
| `forma_pago_id` | Clave | Sí | La **clave** de `core_forma_pago` (Texto 20), no su identificador |
| `importe` | Importe | Sí | Lo que entrega la persona. Positivo: cobro. Negativo: reembolso |
| `cambio` | Importe | Sí | Parte devuelta como cambio; solo en efectivo y se asigna al renglón de efectivo. Lo aplicado al documento es `importe − cambio` (SC-015) |
| `referencia` | Texto 50 | Según forma | Obligatoria si la forma lo pide (BR-POS-002). Folio de aprobación de la terminal; nunca un número de tarjeta |
| `estado` | Clave | Sí | Ver valores |
| `pagado_tipo`, `pagado_id` | Texto 50, identificador | Sí | `ven.documento`, `fin.abono` o `ven.anticipo`; sin llave foránea |
| `compensa_a_id` | Identificador | No | Pago que este revierte; obligatorio en un reembolso |

`reembolsable = importe − cambio − Σ reembolsos que lo compensan`. Una restricción de verificación exige `cambio >= 0` y `cambio <= importe`. `core_forma_pago` agrega `tipo` (Clave; `efectivo`, `electronico` u `otro`) y `requiere_referencia` (Lógico), sin filas sembradas (SC-015).

## 10b. VEN: cotización, reglas de descuento, cancelación, devolución y anticipo (SC-015, SC-016)

Columnas comunes en `modelo-logico.md` §1. Los identificadores que genera la terminal (`cotizacionId`, `lineaId`, `cancelacionId`, `devolucionId`, `anticipoId`, `aplicacionId`) son el `id` de su fila y llave primaria. Importes a dos decimales; precios, costos y cantidades a cuatro; porcentajes `DECIMAL(7,4)`.

**`ven_cotizacion`** (sucursal)

| Columna | Tipo | Ob. | Descripción | DP |
|---|---|---|---|---|
| `folio_serie`, `folio_numero` | Texto, entero | Sí | Serie `ven.cotizacion` | |
| `cliente_id` | Identificador | Sí | Puede ser un prospecto | |
| `cliente_nombre` | Texto 200 | Sí | Copia al crear | Sí |
| `unidad_id` | Identificador | No | Unidad genérica de TER | |
| `estado` | Clave | Sí | Ver valores | |
| `vigente_hasta` | Fecha | Sí | Último día vigente, inclusive, en la zona de la empresa | |
| `moneda`, `precios_con_impuesto` | Clave, lógico | Sí | Copia de la lista usada | |
| `subtotal`, `descuento_total`, `impuestos`, `total` | Importe | Sí | | |
| `perdida_motivo_id` | Identificador | No | Motivo de `core_motivo` con tipo `perdidaCotizacion` | |
| `perdida_comentario` | Texto 300 | No | | |
| `observaciones` | Texto largo | No | | |

Las conversiones no tienen tabla: son los `ven_documento` cuyo origen es la cotización.

**`ven_cotizacion_linea`**: `cotizacion_id`; las mismas columnas de copia de `ven_documento_linea` (`concepto_id`, `tipo_concepto`, `codigo`, `descripcion`, `unidad_clave`, `unidad_nombre`, `cantidad`, `lista_precio_id`, `precio_lista`, `precio_aplicado`, `descuento_tipo`, `descuento_porcentaje`, `descuento_monto`, `base`, `importe`) y `cantidad_convertida` (Cantidad). No lleva costo, margen ni almacén. Sus impuestos y autorizaciones van en `ven_cotizacion_linea_impuesto` y `ven_cotizacion_linea_autorizacion`, con las columnas de las tablas hijas de la línea de venta. Se reemplazan completas al editar la cotización.

**`ven_regla_descuento`** (empresa)

| Columna | Tipo | Ob. | Descripción |
|---|---|---|---|
| `tipo` | Clave | Sí | Ver valores |
| `nombre` | Texto 200 | Sí | |
| `concepto_id` | Identificador | Según tipo | Tipo `producto` |
| `categoria_id` | Identificador | Según tipo | Tipo `categoria` |
| `cantidad_minima` | Cantidad | Según tipo | Solo tipo `volumen` |
| `porcentaje` | Porcentaje | Sí | Mayor que 0 y hasta 100 |
| `vigente_desde`, `vigente_hasta` | Fecha | Sí, no | `vigente_hasta` no es anterior a `vigente_desde` |
| `activa` | Lógico | Sí | Se desactiva; no se borra |

**`ven_cancelacion`** (sucursal)

| Columna | Tipo | Ob. | Descripción |
|---|---|---|---|
| `documento_id` | Identificador | Sí | Llave única: un documento se cancela una vez |
| `motivo_id` | Identificador | Sí | Motivo de `core_motivo` con tipo `cancelacionVenta` |
| `autorizacion_id` | Identificador | Sí | Acción `ven.cancelacion.autorizar` |
| `importe` | Importe | Sí | Total del documento cancelado |
| `importe_reembolsado` | Importe | Sí | Dinero devuelto por caja |
| `saldo_favor_generado` | Importe | Sí | Lo abonado a crédito que pasó a saldo a favor |

**`ven_devolucion`** (sucursal)

| Columna | Tipo | Ob. | Descripción |
|---|---|---|---|
| `folio_serie`, `folio_numero` | Texto, entero | Sí | Serie `ven.devolucion` |
| `documento_id` | Identificador | Sí | Documento devuelto; varias devoluciones por documento |
| `motivo_id` | Identificador | Sí | Motivo con tipo `devolucionVenta` |
| `resolucion` | Clave | Sí | Ver valores |
| `importe` | Importe | Sí | Suma de las líneas |
| `importe_reembolsado` | Importe | Sí | Pagos negativos de caja |
| `importe_saldo_favor` | Importe | Sí | Registrado como saldo a favor |
| `importe_credito` | Importe | Sí | Descontado del documento por cobrar |
| `autorizacion_id` | Identificador | Sí | Acción `ven.devolucion.autorizar` |
| `autorizacion_plazo_id` | Identificador | No | Acción `ven.devolucion.autorizar_fuera_de_plazo`; solo si estaba fuera de plazo |

**`ven_devolucion_linea`**: `devolucion_id`; `linea_id` (la del documento); `cantidad` (Cantidad); `importe` y `base` (Importe); `destino` (Clave); `almacen_id` (nulo si `noReingresa`); `costo_unitario` (Costo; el costo original de la salida); `movimiento_id` (Identificador del movimiento de INV; nulo si `noReingresa`). Llave única `devolucion_id, linea_id`. **`ven_devolucion_linea_impuesto`**: `devolucion_linea_id`, `clave`, `nombre`, `tasa`, `monto` (el reparto de lo devuelto; `base + Σ monto = importe`).

**`ven_anticipo`** (sucursal)

| Columna | Tipo | Ob. | Descripción | DP |
|---|---|---|---|---|
| `folio_serie`, `folio_numero` | Texto, entero | Sí | Serie `ven.anticipo` | |
| `cliente_id` | Identificador | Sí | Nunca el «público en general» | |
| `origen_tipo`, `origen_id` | Texto 50, identificador | No | Opacos; con ellos el anticipo solo se aplica a documentos de ese origen | |
| `importe` | Importe | Sí | Lo pagado menos el cambio; mayor que cero | |
| `moneda` | Clave | Sí | | |
| `version` | Número de versión | Sí | Sube con cada aplicación o devolución | |

El saldo y el estado (`vigente`, `aplicado`, `devuelto`) no se guardan: `saldo = importe − aplicado − devuelto`, derivado de `ven_anticipo_aplicacion`.

**`ven_anticipo_aplicacion`**: `anticipo_id`; `tipo` (Clave); `documento_id` (nulo en una devolución); `importe` (Importe); `compensa_a_id` (Identificador; la fila que revierte, por ejemplo al cancelar el documento). Solo se inserta. El `id` es el `aplicacionId` o el `devolucionId` de la terminal.

## 10c. POS: cajas, turnos, movimientos, cortes y ventas en espera (SC-015)

Columnas comunes en `modelo-logico.md` §1. Todas son de sucursal. `pos_pago` está en §10.

**`pos_caja`**: `clave` (Texto 20) y `nombre` (Texto 200); `dispositivo_id` (Identificador de la PC de SYN, nulo si no tiene; sin llave foránea, DEC-094); `activa` (Lógico). Llaves únicas `sucursal_id, clave` y `sucursal_id, dispositivo_id` (una PC en una sola caja; los nulos no chocan). La `clave` no se edita.

**`pos_turno`**

| Columna | Tipo | Ob. | Descripción |
|---|---|---|---|
| `caja_id` | Identificador | Sí | |
| `usuario_id` | Identificador | Sí | El cajero |
| `estado` | Clave | Sí | Ver valores |
| `abierto_en`, `cerrado_en` | Fecha y hora | Sí, no | |
| `fondo_inicial` | Importe | Sí | Cero o mayor |
| `reaperturas` | Entero | Sí | Cuántas veces se reabrió |
| `caja_abierta_id`, `usuario_abierto_id` | Identificador | Generadas | Valen `caja_id` o `usuario_id` mientras `estado = 'abierto'` y son nulas si no; cada una con llave única (BR-POS-005 y un turno abierto por usuario) |

**`pos_movimiento_caja`**: `turno_id`; `tipo` (Clave); `importe` (Importe, mayor que cero); `motivo_id` (Identificador; motivo con tipo `movimientoCaja`); `observaciones` (Texto largo, no). Solo se inserta; se corrige con el movimiento contrario.

**`pos_corte`** (arqueos y cortes)

| Columna | Tipo | Ob. | Descripción |
|---|---|---|---|
| `turno_id` | Identificador | Sí | |
| `tipo` | Clave | Sí | `arqueo` o `corte` |
| `estado` | Clave | Sí | `vigente` o `anulado`; un arqueo es siempre `vigente` |
| `diferencia_total` | Importe | No | Solo en el corte; suma con signo de las diferencias |
| `tolerancia` | Importe | No | La vigente al cortar (`pos.tolerancia_diferencia`) |
| `autorizacion_id` | Identificador | No | Acción `pos.corte.autorizar_diferencia`, ligada a `pos.turno` |
| `declaraciones` | Entero | Sí | Intentos de declarar que terminaron en 428, más el que se guardó |
| `observaciones` | Texto largo | No | |
| `anulado_por`, `anulado_en`, `anulado_motivo` | Identificador, fecha y hora, texto 300 | No | Al reabrir el turno; el corte no se borra |
| `turno_corte_vigente_id` | Identificador | Generada | Vale `turno_id` si `tipo = 'corte'` y `estado = 'vigente'`; llave única: un corte vigente por turno |

**`pos_corte_forma`**: `corte_id`; `forma_pago_id` (Clave); `declarado`, `esperado` y `diferencia` (Importe; el arqueo guarda solo el declarado). Llave única `corte_id, forma_pago_id`.

**`pos_venta_espera`**: `etiqueta` (Texto 200, no); `cliente_id` y `cotizacion_id` (Identificador, no); `id` lo genera la terminal. Es el carrito: sin precios, sin folio y sin efecto en inventario. Cómo se guardan sus líneas no lo define SPEC-POS-001 §5.1; queda pendiente de decisión del coordinador.

## 10d. FIN: crédito, documentos por cobrar, abonos y saldos a favor (SC-016)

Columnas comunes en `modelo-logico.md` §1. El crédito y los saldos son de la empresa (BR-FIN-001); los documentos por cobrar, abonos y aplicaciones llevan además la sucursal que los originó. **Ninguna tabla se actualiza**, salvo el `saldo` derivado y su estado, en la misma transacción; la verificación diaria lo comprueba.

**`fin_linea_credito`** (empresa): `tercero_id`; `limite` (Importe, cero o mayor); `dias_plazo` (Entero, cero o mayor); `estado` (Clave); `version`. Llave única `empresa_id, tercero_id`. No tiene valores iniciales.

**`fin_documento_cobrar`** (sucursal)

| Columna | Tipo | Ob. | Descripción |
|---|---|---|---|
| `tercero_id` | Identificador | Sí | |
| `documento_venta_id` | Identificador | Sí | Sin llave foránea (FIN no conoce a VEN). Llave única: un documento por cobrar por documento de venta |
| `folio_serie`, `folio_numero` | Texto, entero | No | Copia que VEN da con `FijarFolioAsync`, para el estado de cuenta |
| `fecha_documento` | Fecha | Sí | Fecha local del documento de venta |
| `importe` | Importe | Sí | Solo lo que quedó a crédito |
| `saldo` | Importe | Sí | Derivado: `importe − Σ aplicaciones`; nunca negativo |
| `vence` | Fecha | Sí | `fecha_documento + dias_plazo` de la línea al vender; no se mueve después |
| `estado` | Clave | Sí | Se deriva del saldo y de la cancelación de la venta |

**`fin_abono`** (sucursal)

| Columna | Tipo | Ob. | Descripción |
|---|---|---|---|
| `folio_serie`, `folio_numero` | Texto, entero | Sí | Serie `fin.abono` |
| `tercero_id` | Identificador | Sí | |
| `importe` | Importe | Sí | `Σ pagos − cambio`; mayor que cero |
| `excedente_tipo` | Clave | No | Ver valores |
| `saldo_favor_id` | Identificador | No | El saldo que generó el excedente |
| `estado` | Clave | Sí | `revertido` tras la reversa total |
| `turno_id` | Identificador | No | Opaco, de POS |

**`fin_abono_aplicacion`** (libro de todo lo que mueve el saldo de un documento por cobrar): `documento_cobrar_id`; `origen_tipo` y `origen_id` (qué lo originó; sin llave foránea); `tipo` (Clave); `importe` (Importe); `compensa_a_id` (Identificador; la aplicación que revierte; llave única, una reversa por aplicación). Solo se inserta. Índice por `origen_tipo, origen_id` para la idempotencia por origen.

**`fin_saldo_favor`** (empresa): `tercero_id`; `origen_tipo` y `origen_id` (devolución, excedente de abono o cancelación de una venta a crédito; llave única `origen_tipo, origen_id`, que sostiene la idempotencia de `RegistrarAsync`); `importe` (Importe); `saldo` (Importe derivado; el estado `vigente` o `agotado` se deriva y no se guarda). No caduca.

**`fin_saldo_favor_aplicacion`**: `saldo_favor_id`; `destino_tipo` y `destino_id` (a qué se aplicó, por ejemplo `ven.documento`; sin llave foránea); `importe`; `compensa_a_id` (la reversa de una aplicación). Solo se inserta; se consume del saldo más antiguo al más reciente.

## 10e. COM: productos por proveedor, compras, recepciones y devoluciones (SC-016)

Columnas comunes en `modelo-logico.md` §1. Cantidades y costos a cuatro decimales; importes a dos (el total de la compra es la suma de los importes de línea). Los costos solo se leen y se escriben con `cat.costo.consultar`.

**`com_producto_proveedor`** (empresa): `proveedor_id` (tercero con rol de proveedor); `concepto_id`; `codigo_proveedor` (Texto 50, no); `es_principal` y `activo` (Lógico); `version`. Llaves únicas: `empresa_id, proveedor_id, concepto_id`; `empresa_id, proveedor_id, codigo_proveedor` (los nulos no chocan); y, con una columna generada que vale `concepto_id` cuando `es_principal` es verdadero, un solo proveedor principal por concepto.

**`com_compra`** (sucursal)

| Columna | Tipo | Ob. | Descripción |
|---|---|---|---|
| `folio_serie`, `folio_numero` | Texto, entero | Sí | Serie `com.compra` |
| `proveedor_id` | Identificador | Sí | |
| `documento_proveedor` | Texto 50 | Sí | |
| `fecha_documento` | Fecha | No | |
| `almacen_id` | Identificador | No | Destino de lo vendible |
| `estado` | Clave | Sí | Ver valores; se recalcula con cada recepción |
| `importe_total` | Importe | Sí | |
| `moneda` | Clave | Sí | MXN en E1 |
| `observaciones` | Texto largo | No | |
| `cerrada_motivo`, `cancelada_motivo` | Texto 300 | No | |
| `documento_vigente` | Texto 50 | Generada | Vale `documento_proveedor` mientras `estado <> 'cancelada'`; con `sucursal_id, proveedor_id` forma la llave única |

**`com_compra_linea`**: `compra_id`; `concepto_id`; `cantidad`; `costo_unitario` (Costo); `importe` (`redondear2(cantidad × costo_unitario)`); `producto_proveedor_id` (no). Lo recibido, lo dañado y lo pendiente se derivan de las recepciones.

**`com_recepcion`** (sucursal): `folio_serie` y `folio_numero` (serie `com.recepcion`); `compra_id`; `tipo` (Clave); `recepcion_origen_id` (la original, solo en una corrección); `almacen_id`; `observaciones` (Texto largo, no). **`com_recepcion_linea`**: `recepcion_id`; `compra_linea_id`; `cantidad_recibida` y `cantidad_danada`; `costo_unitario` (Costo; el de la línea de la compra); `movimiento_id` y `movimiento_danados_id` (Identificador del movimiento de INV, no); `exceso` (Cantidad); `autorizacion_id` (no; acción `com.recepcion.autorizar`). Una recepción no se edita ni se borra.

**`com_devolucion`** (sucursal): `folio_serie` y `folio_numero` (serie `com.devolucion`); `recepcion_id`; `motivo_id` (motivo con tipo `devolucionProveedor`). **`com_devolucion_linea`**: `devolucion_id`; `recepcion_linea_id`; `origen` (Clave); `cantidad`; `almacen_id`; `movimiento_id`; `costo_unitario` (Costo; el de la salida, promedio vigente); `costo_recepcion` (Costo; el de compra, base del saldo a favor informativo).

**`com_costo_historial`** (empresa): `proveedor_id`; `concepto_id`; `costo_unitario` (Costo); `recepcion_linea_id`; `corregido` (Lógico; una corrección lo marca sin borrarlo). Una fila por línea recibida; solo se escribe en la transacción de una recepción. La fecha es `creado_en`.

## 11. `core_autorizacion`

| Columna | Tipo | Ob. | Descripción |
|---|---|---|---|
| `accion` | Texto 80 | Sí | Código del permiso de autorizar |
| `documento_tipo`, `documento_id` | | Sí | Sobre qué |
| `valor_solicitado` | Decimal | No | Porcentaje o importe |
| `motivo` | Texto 300 | Sí | |
| `solicitante_id` | Identificador | Sí | |
| `autorizador_id` | Identificador | No | Distinto del solicitante salvo parámetro (BR-CORE-011) |
| `estado` | Clave | Sí | |
| `solicitada_en`, `resuelta_en`, `vence_en` | Fecha y hora | | |
| `autoautorizada` | Lógico | Sí | Para el reporte de excepciones |

## 12. `core_bitacora`

| Columna | Tipo | Ob. | Descripción |
|---|---|---|---|
| `entidad`, `entidad_id` | Texto, identificador | Sí | |
| `accion` | Texto 80 | Sí | Alta, cambio, o código de la acción sensible |
| `valores_anteriores`, `valores_nuevos` | JSON | No | Solo los campos que cambiaron; sin contraseñas ni secretos |
| `usuario_id`, `dispositivo_id` | Identificador | Sí | |
| `autorizacion_id` | Identificador | No | |
| `correlacion` | Texto 40 | Sí | Enlaza con el registro técnico |
| `creado_en` | Fecha y hora | Sí | |

## 13. `syn_bandeja_salida`

| Columna | Tipo | Ob. | Descripción |
|---|---|---|---|
| `operacion_id` | Identificador | Sí | El mismo para todos los eventos de una transacción; lo pone la operación (DEC-139, IT-036) |
| `secuencia` | Entero largo | Sí | Consecutivo por sucursal |
| `tipo` | Texto 80 | Sí | Ejemplo: `ven.documento.confirmado` |
| `version_tipo` | Entero | Sí | |
| `cuerpo` | JSON | Sí | |
| `ocurrio_en` | Fecha y hora | Sí | |
| `estado` | Clave | Sí | Pendiente o enviado |
| `enviado_en`, `intentos` | | No | |

## 14. `tal_orden`

| Columna | Tipo | Ob. | Descripción | DP |
|---|---|---|---|---|
| `folio_serie`, `folio_numero` | | Sí | | |
| `tipo` | Clave | Sí | Ver valores | |
| `estado` | Clave | Sí | Ver valores | |
| `cliente_id` | Identificador | Sí | | |
| `unidad_id` | Identificador | Sí | | |
| `cita_id` | Identificador | No | | |
| `orden_original_id` | Identificador | No | Para garantía | |
| `motivo_ingreso` | Texto largo | Sí | | |
| `sintomas` | Texto largo | No | | |
| `asesor_id` | Identificador | Sí | Quien recibe | |
| `fecha_prometida` | Fecha y hora | No | | |
| `complementario_pendiente` | Lógico | Sí | | |
| `sin_aceptacion` | Lógico | Sí | El cliente no firmó la recepción | |
| `documento_venta_id` | Identificador | No | Documento principal generado; referencia sin llave foránea obligatoria | |
| `terminada_en`, `entregada_en`, `cancelada_en` | Fecha y hora | No | | |
| `motivo_cancelacion` | Texto 300 | No | | |

## 15. `tal_orden_linea`

| Columna | Tipo | Ob. | Descripción |
|---|---|---|---|
| `orden_id` | Identificador | Sí | |
| `tipo` | Clave | Sí | Ver valores |
| `concepto_id` | Identificador | No | Nulo en mano de obra libre |
| `descripcion` | Texto 300 | Sí | |
| `tecnico_id` | Identificador | No | |
| `precio_lista`, `precio_aplicado` | Precio | Sí | |
| `descuento_tipo`, `descuento_porcentaje` | | Sí | Misma regla que ventas (BR-VEN-004) |
| `autorizacion_interna_id` | Identificador | No | Precio bajo el mínimo (BR-TAL-014) |
| `cantidad_presupuestada` | Cantidad | Sí | |
| `cantidad_autorizada` | Cantidad | Sí | Cero hasta autorizar |
| `cantidad_consumida` | Cantidad | Sí | Refacciones: entregado − devuelto. Mano de obra: realizado |
| `cantidad_cobrada` | Cantidad | Sí | Lo que pasó al documento de venta |
| `estado` | Clave | Sí | Ver valores |
| `tiempo_estimado_min` | Entero | No | |
| `hallazgo_id` | Identificador | No | |
| `aporta_cliente` | Lógico | Sí | Pieza del cliente: sin inventario ni cobro (FR-TAL-036, pendiente) |
| `almacen_id` | Identificador | No | Almacén del que se surte |

## 16. `tal_autorizacion`

| Columna | Tipo | Ob. | Descripción | DP |
|---|---|---|---|---|
| `presupuesto_id` | Identificador | Sí | Versión autorizada | |
| `resultado` | Clave | Sí | | |
| `autorizo_nombre` | Texto 200 | Sí | Quien autoriza por el cliente | Sí |
| `medio` | Clave | Sí | | |
| `autorizada_en` | Fecha y hora | Sí | | |
| `evidencia_archivo_id` | Identificador | Según medio | Firma, captura del mensaje | Sí |
| `registro_id` | Identificador | Sí | Usuario que la registra | |
| `observaciones` | Texto largo | No | | |

Solo inserción. Una corrección es una autorización nueva.

## 17. `tal_entrega_refaccion`

| Columna | Tipo | Ob. | Descripción |
|---|---|---|---|
| `orden_linea_id` | Identificador | Sí | |
| `sentido` | Clave | Sí | Entrega o devolución |
| `cantidad` | Cantidad | Sí | |
| `almacen_id` | Identificador | Sí | |
| `tecnico_id` | Identificador | Sí | Quien recibe o devuelve |
| `almacenista_id` | Identificador | Sí | |
| `movimiento_id` | Identificador | Sí | Movimiento de inventario generado; único |
| `entrega_original_id` | Identificador | En devolución | Entrega que se devuelve |

## 17b. `core_organizacion`, `core_empresa` y `core_sucursal` (IT-004, migración `core/0001`)

Las columnas comunes (`id`, `creado_en`, `creado_por`, `dispositivo_id`, `actualizado_en`, `actualizado_por` y `version`) siguen `modelo-logico.md` §1:
- `creado_por` y `actualizado_por` aceptan nulos; desde `core/0002` (IT-005) tienen llave foránea a `core_usuario`.
- `dispositivo_id` nunca tiene llave foránea, porque la tabla de dispositivos es de SYN (DEC-070, P7).

**`core_organizacion`**

| Columna | Tipo | Ob. | Descripción |
|---|---|---|---|
| `nombre` | Texto 200 | Sí | Único |
| `activo` | Lógico | Sí | Se usa `activo` en lugar de `estado` (DEC-072); solo activa o inactiva, sin «suspendida» hasta el licenciamiento de V1 (DEC-075). Hoy no hay operación para desactivarla |

**`core_empresa`**

| Columna | Tipo | Ob. | Descripción |
|---|---|---|---|
| `organizacion_id` | Identificador | Sí | Llave foránea a la organización |
| `razon_social` | Texto 200 | Sí | |
| `identificador_fiscal` | Texto 50, comparación binaria | Sí | Sin espacios y en mayúsculas. Único por organización. CORE no valida su formato, eso es fiscal (DEC-070, P6) |
| `moneda` | Texto 3, comparación binaria | Sí | Código ISO 4217, validado por forma. Llave foránea a `core_moneda` cuando exista (SPEC-CORE-002) |
| `zona_horaria` | Texto 64 | Sí | Identificador IANA |
| `precios_con_impuesto` | Lógico | Sí | |
| `activo` | Lógico | Sí | |

**`core_sucursal`**

| Columna | Tipo | Ob. | Descripción |
|---|---|---|---|
| `empresa_id` | Identificador | Sí | Llave foránea a la empresa |
| `codigo` | Texto 50 | Sí | Único por empresa. No distingue mayúsculas ni acentos. Inmutable una vez creada (DEC-075) |
| `nombre` | Texto 200 | Sí | Único campo editable |
| `estado` | Texto 20 | Sí | `activa`, `suspendida` o `baja`. La baja es definitiva: conserva la historia en solo lectura y no se reactiva (DEC-075). Su operación se construye con el canal y los permisos |

## 17c. `core_usuario`, `core_sesion`, `core_rol` y `core_asignacion_rol` (IT-005, migración `core/0002`)

Las columnas comunes son las de §17b. Desde `core/0002`, `creado_por` y `actualizado_por` tienen llave foránea a `core_usuario` en las tablas de CORE.

**`core_usuario`** (organización)

| Columna | Tipo | Ob. | Descripción |
|---|---|---|---|
| `organizacion_id` | Identificador | Sí | |
| `nombre_acceso` | Texto 100, sin distinguir mayúsculas | Sí | Único por organización |
| `nombre` | Texto 200 | Sí | DP |
| `resumen_contrasena` | Texto 255 | Sí | `PBKDF2-SHA256$iteraciones$sal$derivación`. Nunca la contraseña |
| `estado` | Texto 20 | Sí | `activo`, `bloqueado` o `desactivado` |
| `intentos_fallidos` | Entero | Sí | Se reinicia con un acceso correcto |
| `bloqueado_hasta` | Fecha y hora | No | Bloqueo temporal tras 5 fallos |
| `debe_cambiar_contrasena` | Lógico | Sí | Verdadero al crear el usuario |

**`core_rol`** (empresa): `empresa_id`, `nombre` (único por empresa) y `es_semilla`. Los permisos se agregan en el paso 4.

**`core_asignacion_rol`** (organización)

| Columna | Descripción |
|---|---|
| `usuario_id`, `rol_id` | |
| `tipo_alcance` | `organizacion`, `empresa` o `sucursal` |
| `alcance_id` | Sin llave foránea, porque es polimórfico |

La combinación de usuario, rol y alcance es única. Según DEC-080, el alcance debe estar dentro de la empresa del rol; se aplica en la iteración del canal.

**`core_sesion`** (sucursal): una fila por sesión o por intento rechazado, que forman el historial de accesos.

| Columna | Descripción |
|---|---|
| `usuario_id`, `sucursal_id` | Aceptan nulos en un rechazo |
| `estado` | `activa`, `cerrada` o `rechazada` |
| `motivo` | Por ejemplo `credenciales`, `bloqueo_temporal`, `usuario_bloqueado`, `dispositivo_ausente`, `renovacion_reutilizada`, `otro_dispositivo`, `sucursal_no_activa`, `contrasena_cambiada` o `cierre_del_usuario` |
| `token_acceso_resumen`, `token_renovacion_resumen`, `token_renovacion_anterior_resumen` | SHA-256 de 32 bytes; nunca el token |
| `acceso_vence_en`, `renovacion_vence_en`, `cerrada_en` | |

Una restricción `CHECK` exige que una sesión activa tenga tokens, usuario y sucursal, y que una cerrada o rechazada no conserve ningún resumen y tenga motivo.

## 18. Inventario de datos personales

| Módulo | Datos personales | Finalidad |
|---|---|---|
| CORE | Nombre y acceso de usuarios | Operación y auditoría |
| TER | Nombre, identificador fiscal, contactos, direcciones, identificadores de unidades | Relación comercial y fiscal |
| FIS | Datos fiscales del receptor | Obligación fiscal |
| TAL | Nombre de quien autoriza y de quien recibe, firmas, fotografías de la unidad | Evidencia del servicio |
| CRM | Contenido de las interacciones | Seguimiento comercial |

No se guardan datos de tarjetas: solo la referencia de aprobación de la terminal bancaria.

## Precisiones de ventas, caja, crédito y compras (DEC-135)

1. `pos_venta_espera.contenido`: JSON con las líneas del carrito. Al recuperarla, el servidor recalcula precios y existencias; no es una copia de lo vendido.
2. `ven_cancelacion`, `ven_devolucion`, `ven_anticipo_aplicacion`, `fin_abono` y `com_devolucion` llevan `observaciones` (texto, opcional), `motivo_id` y `autorizacion_id` cuando su contrato los pide.
3. `ven_devolucion` guarda su desglose en importes propios: `importe_pendiente`, `importe_credito`, `importe_caja`, `importe_saldo_favor` e `importe_anticipos`. Su suma es el total devuelto. No tiene estado: nace aplicada y no se edita.
4. Una reversa es una fila nueva con `tipo` = `reversa` y `revierte_a_id` único. La original no se modifica.
5. `com_recepcion` correctiva: `corrige_a_id`, `motivo_id` y `autorizacion_id`. Sus líneas guardan la **diferencia** en negativo, nunca el valor corregido.
6. `ven_aplicacion_saldo_favor`: `id` (el `aplicacionId` de la terminal), `documento_id`, `importe` y `revierte_a_id`.
7. Se confirman `ven_cotizacion_linea_impuesto`, `ven_cotizacion_linea_autorizacion` y `ven_devolucion_linea_impuesto`.

## Precisiones de cálculo, folios y reversas (DEC-142 y DEC-143)

1. **Importes de línea** (base, descuento e impuesto): `DECIMAL(18,6)`, sin redondear. **Totales del documento** que se cobran, se abonan o se deben: `DECIMAL(14,2)`. El total es la suma exacta de las líneas llevada a centavos, mitad hacia arriba.
2. `ven_documento_linea`: `categoria_nombre` y `marca_nombre` al vender. `ven_documento`: `fecha_local` y `autorizacion_credito_id`.
3. `folio_serie` guarda el prefijo con el que se asignó el folio.
4. `fin_abono`: `reversa_id`, `reversa_motivo_id`, `reversa_autorizacion_id` y `revertido_en`. El saldo a favor que generó se retira con una fila de aplicación con destino `fin.abono`.
5. `com_recepcion_linea`: `recepcion_linea_origen_id` en las correctivas, con cantidad negativa.
