# Diccionario de datos

Fase 3 — 2026-11-29 — Estado: PROPUESTO

Detalla las columnas de las tablas que sostienen las reglas críticas de E1 y E2. Puesto al día contra las migraciones el 2026-12-03 (`main` en `2d184c6`): las tablas construidas sin detalle propio están en §19, generadas de las migraciones, y las que ninguna migración crea todavía (TAL, anticipos y lo demás de `catalogo-tablas.md`) se marcan «planeado» y se detallan en la especificación de su funcionalidad (`08-specifications`). Las columnas comunes (`id`, aislamiento, origen, cambio) están en `modelo-logico.md` §1 y no se repiten.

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
| `ven_anticipo_aplicacion.tipo` | `aplicacion`, `devolucion` (una reversa es otra fila con `compensa_a_id`) (planeado: la tabla no existe en el código) |
| `pos_turno.estado` | `abierto`, `cerrado` |
| `pos_movimiento_caja.tipo` | `entrada`, `salida`, `retiro` |
| `pos_corte.tipo` | `arqueo`, `corte` |
| `pos_corte.estado` | `vigente`, `anulado` |
| `core_forma_pago.tipo` | `efectivo`, `electronico`, `otro` (SC-015) |
| `fin_linea_credito.estado` | `activa`, `cancelada` |
| `fin_documento_cobrar.estado` | `abierto`, `saldado`, `cancelado` |
| `fin_abono.estado` | `vigente`, `revertido` |
| `fin_abono.excedente_tipo` | `saldoFavor`, `cambio`; nulo si no hubo excedente |
| `fin_abono.descuento_tipo` | `porcentaje`, `monto`; nulo si no hubo descuento por liquidación |
| `fin_abono_aplicacion.tipo` | `abono`, `devolucion`, `cancelacion`, `saldoFavor`, `reversa`, `descuento` (descuento por liquidación: resta saldo, no es dinero) |
| `fin_abono_aplicacion.origen_tipo` | `fin.abono`, `ven.devolucion`, `ven.cancelacion`, `fin.saldo_favor` |
| `com_compra.estado` | `registrada`, `parcial`, `recibida`, `cerrada`, `cancelada` |
| `com_recepcion.tipo` | `recepcion`, `correccion` |
| `com_devolucion_linea.origen` | `vendible`, `danada` |
| `core_autorizacion.estado` | `pendiente`, `aprobada`, `rechazada`, `vencida`, `usada` |
| `syn_dispositivo.estado` | `pendiente`, `activa`, `suspendida`, `revocada` (el código; la propuesta decía `activo` y `bloqueado`). Desde `syn/0028` (ADR-018) `revocada` no es definitiva: la PC se activa de nuevo con un código nuevo y su huella |
| `tal_orden.estado` | `recibida`, `en_diagnostico`, `presupuestada`, `autorizada`, `rechazada`, `en_proceso`, `en_espera_refaccion`, `en_control_calidad`, `terminada`, `lista_entrega`, `entregada`, `cancelada` (planeado: la tabla no existe en el código) |
| `tal_orden.tipo` | `cliente`, `garantia`, `interna` (planeado: la tabla no existe en el código) |
| `tal_orden_linea.tipo` | `mano_obra`, `refaccion`, `concepto`; `servicio_tercero` es V1 (planeado: la tabla no existe en el código) |
| `tal_orden_linea.estado` | `propuesta`, `autorizada`, `rechazada`, `realizada`, `cancelada` (planeado: la tabla no existe en el código) |
| `tal_autorizacion.resultado` | `total`, `parcial`, `rechazo` (planeado: la tabla no existe en el código) |
| `tal_autorizacion.medio` | `presencial`, `telefono`, `mensaje`, `liga` (catálogo ampliable; `liga` es V1) (planeado: la tabla no existe en el código) |
| `tal_entrega_refaccion.sentido` | `entrega`, `devolucion` (planeado: la tabla no existe en el código) |
| `tal_consumo_no_cobrado.clasificacion` | `garantia`, `cortesia`, `cargo_interno` (planeado: la tabla no existe en el código) |
| `tal_presupuesto.estado` | `borrador`, `enviado`, `autorizado`, `rechazado`, `reemplazado`, `descartado` (planeado) |
| `tal_autorizacion_linea.decision` | `autorizada`, `rechazada` (planeado) |
| `tal_hallazgo.clase` | `necesario`, `recomendacion` (planeado) |
| `tal_hallazgo.estado` | `abierto`, `atendido`, `descartado` (planeado) |
| `tal_cita.estado` | `agendada`, `cumplida`, `cancelada`, `no_asistio` (planeado) |
| `tal_asignacion.papel` | `diagnostico`, `responsable`, `apoyo` (planeado) |
| `tal_actividad.clase` | `diagnostico`, `trabajo`, `retrabajo`, `incidencia` (planeado) |
| `tal_actividad.estado` | `pendiente`, `en_curso`, `pausada`, `terminada`, `cancelada` (planeado) |
| `tal_entrega_refaccion.motivo` | `sobrante`, `equivocada`, `danada`, `no_corresponde` (planeado) |
| `tal_entrega_refaccion.condicion` | `vendible`, `no_vendible` (planeado) |
| `tal_control_calidad.resultado` | `pasa`, `no_pasa` (planeado) |
| `tal_cierre.clase` | `principal`, `complementario` (planeado) |
| `tal_cierre.estado` | `vigente`, `reemplazado` (planeado) |
| `tal_entrega.condicion_pago` | `sin_cobro`, `pagado`, `credito`, `con_saldo` (planeado) |
| `aut_aplicacion.estado` | `vigente`, `retirada` |
| `aut_referencia_cruzada.direccion` | `bidireccional`, `origenADestino` |
| `aut_referencia_cruzada.estado` | `vigente`, `retirada` |
| `aut_referencia_cruzada.tipo` | `equivalente`, `sustitucion` |
| `aut_regla_normalizacion.tipo_regla` | `quitarCerosIzquierda` |
| `aut_tipo_parte.nivel` | `categoria`, `grupo`, `tipo` |
| `aut_version_catalogo.estado` | `cargando`, `incompleta`, `conErrores`, `validada`, `activa`, `reemplazada`, `descartada` |
| `aut_version_marca.accion` | `creada`, `cerrada`, `reabierta`, `actualizada`, `sinCambio` |
| `aut_version_marca.tabla` | `aplicacion`, `referencia` |
| `aut_version_pendiente.tabla` | `marca`, `modelo`, `tipoParte`, `parte`, `vinculo`, `alterno`, `sinonimo` |
| `aut_vinculo_concepto.tipo_opcion` | `original`, `equivalente`, `generica` |
| `cat_codigo.tipo` | `barras`, `secundario` |
| `cat_equivalencia.direccion` | `bidireccional`, `direccional` |
| `cat_importacion.estado` | `simulada`, `aplicada`, `procesando`, `fallida` |
| `cat_precio.estado` | `activo`, `cancelado` |
| `core_asignacion_rol.tipo_alcance` | `organizacion`, `empresa`, `sucursal` |
| `core_autorizacion.unidad` | `porcentaje`, `importe`, `cantidad` |
| `core_parametro_definicion.tipo` | `entero`, `decimal`, `logico`, `texto`, `lista` |
| `core_parametro_valor.nivel` | `organizacion`, `empresa`, `sucursal` |
| `core_sesion.estado` | `activa`, `cerrada`, `rechazada` |
| `core_sucursal.estado` | `activa`, `suspendida`, `baja` |
| `core_tarea_ejecucion.resultado` | `correcto`, `fallido` |
| `core_usuario.estado` | `activo`, `bloqueado`, `desactivado` |
| `inv_ajuste.clase` | `ajuste`, `merma` |
| `inv_ajuste.estado` | `solicitado`, `autorizado`, `rechazado` |
| `inv_almacen.tipo` | `vendible`, `no_vendible` |
| `inv_conteo.estado` | `abierto`, `cerrado`, `autorizado`, `cancelado` |
| `inv_conteo.tipo` | `completo`, `ciclico` |
| `inv_conteo_linea.resolucion` | `autorizada`, `descartada` |
| `inv_negativo_pendiente.estado` | `pendiente`, `regularizado` |
| `inv_ubicacion.nivel` | `zona`, `pasillo`, `anaquel`, `nivel`, `posicion` |
| `syn_bandeja_salida.estado` | `pendiente`, `enviado` |
| `ter_direccion.tipo` | `fiscal`, `entrega`, `cobranza` |
| `ter_tercero.estado` | `activo`, `inactivo` |
| `ter_tercero.tipo_persona` | `fisica`, `moral` |
| `ter_tercero_rol.rol` | `cliente`, `proveedor`, `prospecto` |
| `ter_tipo_unidad.medida_uso` | `kilometros`, `horas` |
| `ter_unidad.estado` | `activa`, `baja` |
| `ter_unidad.medida_uso` | `kilometros`, `horas` |
| `ven_cotizacion_linea.descuento_tipo` | `ninguno`, `cliente`, `producto`, `categoria`, `volumen`, `promocion`, `manual` |
| `ven_cotizacion_linea.tipo_concepto` | `producto`, `servicio`, `concepto` |
| `ven_cotizacion_linea_autorizacion.excepcion` | `descuento`, `precio`, `margen` |
| `ven_documento.clase` | `principal`, `complementario` |
| `ven_documento_linea_autorizacion.excepcion` | `descuento`, `precio`, `margen`, `negativo` |
| `ven_documento_pago_aplicado.tipo` | `pago`, `reembolso`, `saldoFavor` |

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

Índices: `uq_cat_concepto_empresa_id_codigo` (empresa, código); `ix_cat_concepto_empresa_id_nombre_id` (`cat/0003`, IT-381: orden `nombre, id` de la lista de conceptos dentro de la empresa).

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
| `reserva_id` | Identificador | No | Reserva que el movimiento consume (`inv/0005`, H-37). Nula en los demás movimientos y en los anteriores a la migración. Repetir la línea de origen con otra reserva, o sin ella, no es la misma operación (BR-INV-009) |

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

**`ven_documento_linea_autorizacion`**: `linea_id`; `accion` (Texto 80; `ven.descuento.autorizar`, `ven.precio.autorizar`, `ven.margen.autorizar`, `inv.negativo.autorizar`); `autorizacion_id` y `autorizador_id` (Identificador); `heredada` (Lógico; verdadero si la venta recibió la referencia de la autorización de su cotización sin consumir otra, DEC-131 punto 7). Hasta tres por línea (descuento, precio y margen) y cada excepción tiene su acción (el precio, `ven.precio.autorizar`; el margen, `ven.margen.autorizar`); la llave única es `linea_id, autorizacion_id`. La autorización de crédito va en el documento, no en la línea; su rastro es la bitácora.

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
| `contexto_tipo`, `contexto_id`, `contexto_texto` | Texto 60, identificador, texto 200 | No | Contexto de la búsqueda con que se cotizó (SPEC-VEN-002 §14, `ven/0013`): tipo e identificador opacos para VEN, sin llave foránea ni índice; el texto es la copia que entregó la interfaz. Las tres nulas o las tres con valor (`ck_ven_cotizacion_contexto_completo`) | Sí (`contexto_texto`) |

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
| `observaciones` | Texto | No | Columna nula; migración `ven/0014`, por construir en IT-551 (DEC-265) |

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
| `importe_saldo_pendiente` | Importe | Sí | Descontado del saldo por pagar del documento (nombre en el código; la propuesta decía `importe_pendiente`) |
| `importe_saldo_favor_aplicado` | Importe | Sí | Saldo a favor que el documento había aplicado y se regresa |
| `importe_anticipos` | Importe | Sí | Anticipos aplicados que se regresan (E2; hoy en cero) |
| `saldo_favor_id` | Identificador | No | Saldo a favor generado, cuando la resolución es `saldoFavor` |
| `folio` | Texto | Sí | `folio_serie` y `folio_numero` unidos (columna agregada por la tabla) |
| `autorizacion_id` | Identificador | Sí | Acción `ven.devolucion.autorizar` |
| `autorizacion_plazo_id` | Identificador | No | Acción `ven.devolucion.autorizar_fuera_de_plazo`; solo si estaba fuera de plazo |
| `observaciones` | Texto | No | Columna nula; migración `ven/0014`, por construir en IT-551 (DEC-265) |

**`ven_devolucion_linea`**: `devolucion_id`; `linea_id` (la del documento); `cantidad` (Cantidad); `importe` y `base` (Importe); `destino` (Clave); `almacen_id` (nulo si `noReingresa`); `costo_unitario` (Costo; el costo original de la salida); `movimiento_id` (Identificador del movimiento de INV; nulo si `noReingresa`). Llave única `devolucion_id, linea_id`. **`ven_devolucion_linea_impuesto`**: `devolucion_linea_id`, `clave`, `nombre`, `tasa`, `monto` (el reparto de lo devuelto; `base + Σ monto = importe`).

**`ven_anticipo`** (sucursal) — planeado, E2: ninguna migración la crea todavía

| Columna | Tipo | Ob. | Descripción | DP |
|---|---|---|---|---|
| `folio_serie`, `folio_numero` | Texto, entero | Sí | Serie `ven.anticipo` | |
| `cliente_id` | Identificador | Sí | Nunca el «público en general» | |
| `origen_tipo`, `origen_id` | Texto 50, identificador | No | Opacos; con ellos el anticipo solo se aplica a documentos de ese origen | |
| `importe` | Importe | Sí | Lo pagado menos el cambio; mayor que cero | |
| `moneda` | Clave | Sí | | |
| `version` | Número de versión | Sí | Sube con cada aplicación o devolución | |

El saldo y el estado (`vigente`, `aplicado`, `devuelto`) no se guardan: `saldo = importe − aplicado − devuelto`, derivado de `ven_anticipo_aplicacion`.

**`ven_anticipo_aplicacion`** (planeado, E2: sin migración): `anticipo_id`; `tipo` (Clave); `documento_id` (nulo en una devolución); `importe` (Importe); `compensa_a_id` (Identificador; la fila que revierte, por ejemplo al cancelar el documento). Solo se inserta. El `id` es el `aplicacionId` o el `devolucionId` de la terminal.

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

Índices para las listas (`fin/0007`): `empresa_id, vence, fecha_documento, id` (orden de la lista y filtro de vencidos) y `empresa_id, estado, vence, fecha_documento, id` (lista por estado).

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
| `descuento_tipo`, `descuento_valor` | Clave, importe | No | Lo pedido en el descuento por liquidación (`fin/0011`, SPEC-FIN-001 §15). Las cuatro columnas van juntas o ninguna |
| `descuento_importe` | Importe | No | Lo descontado; mayor que cero. No está en `importe`, que es solo el dinero |
| `descuento_autorizacion_id` | Identificador | No | La autorización consumida; sin llave foránea, como `reversa_autorizacion_id` |

Índice para la lista de la empresa, del más reciente al más antiguo (`fin/0007`): `empresa_id, creado_en, id`.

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

## 14. `tal_orden` (planeado: sin migración)

| Columna | Tipo | Ob. | Descripción | DP |
|---|---|---|---|---|
| `folio_serie`, `folio_numero`, `folio` | Texto 10, Entero, Texto 40 | Sí | Folio de tipo `tal.orden` | |
| `tipo` | Clave | Sí | Ver valores; en E2 solo `cliente` | |
| `estado`, `estado_desde` | Clave, Fecha y hora | Sí | Solo los cambia la máquina de estados | |
| `cliente_id`, `cliente_nombre` | Identificador, Texto 200 | Sí | Copia al abrir | Sí |
| `unidad_id`, `unidad_tipo_id`, `unidad_identificador`, `unidad_descripcion` | Identificador, Identificador, Texto 50, Texto 200 | Sí | Copia de la unidad | |
| `unidad_vehiculo`, `unidad_placa`, `unidad_numero_serie` | Texto 300, Texto 50, Texto 50 | No | Copia del vehículo; nulos sin AUT | |
| `cita_id`, `orden_original_id` | Identificador | No | | |
| `motivo_ingreso` | Texto largo | Sí | | |
| `sintomas` | Texto largo | No | | |
| `asesor_id` | Identificador | Sí | Quien recibe | |
| `fecha_prometida` | Fecha y hora | No | | |
| `complementario_pendiente`, `sin_aceptacion` | Lógico | Sí | `sin_aceptacion` baja con la firma | |
| `documento_venta_id`, `documento_venta_folio` | Identificador, Texto 40 | No | Documento principal vigente; sin llave foránea | |
| `terminada_en`, `lista_entrega_en`, `pagada_en`, `entregada_en`, `cancelada_en` | Fecha y hora | No | | |
| `motivo_cancelacion`, `cancelacion_autorizacion_id` | Texto 300, Identificador | No | | |

## 15. `tal_orden_linea` (planeado: sin migración)

| Columna | Tipo | Ob. | Descripción |
|---|---|---|---|
| `orden_id`, `numero` | Identificador, Entero | Sí | Número único por orden |
| `presupuesto_id` | Identificador | Sí | Versión donde está viva |
| `presupuesto_linea_id` | Identificador | No | Copia que el cliente autorizó |
| `tipo` | Clave | Sí | Ver valores |
| `concepto_id`, `libre` | Identificador, Lógico | Sí | La mano de obra libre usa el concepto genérico del parámetro |
| `codigo`, `descripcion` | Texto 50, Texto 200 | Sí | Copia |
| `unidad_clave`, `unidad_nombre`, `maneja_existencias` | Texto 20, Texto 200, Lógico | Sí | Copia de CAT |
| `almacen_id` | Identificador | No | Almacén del que se reserva y surte |
| `tecnico_id`, `tiempo_estimado_min`, `hallazgo_id`, `sustituye_a_id` | Identificador, Entero, Identificador, Identificador | No | |
| `aporta_cliente` | Lógico | Sí | Siempre falso en E2: las piezas del cliente quedan fuera (FR-TAL-036; DEC-209, D21) |
| `compatibilidad` | Clave | No | `aplica`, `verificar`, `sin_aplicacion`; solo informa |
| `lista_precio_id`, `precio_lista`, `precio_convenido`, `descuento_manual`, `descuento_tipo`, `descuento_porcentaje`, `descuento_monto`, `precio_aplicado`, `base`, `impuestos`, `importe` | Como `ven_cotizacion_linea` | Como en cotización | Lo calcula VEN |
| `cantidad_presupuestada`, `cantidad_autorizada`, `cantidad_consumida`, `cantidad_cobrada` | Cantidad | Sí | Las cuatro cantidades (BR-TAL-019) |
| `cantidad_no_requerida`, `no_requerida_motivo` | Cantidad, Texto 300 | Cantidad sí; motivo no | Parte de lo autorizado que ya no hace falta |
| `estado`, `motivo_cancelacion` | Clave, Texto 300 | Estado sí; motivo si está cancelada | Ver valores |

## 16. `tal_autorizacion` (planeado: sin migración)

| Columna | Tipo | Ob. | Descripción | DP |
|---|---|---|---|---|
| `orden_id`, `presupuesto_id`, `presupuesto_huella` | Identificador, Identificador, Texto 64 | Sí | Versión autorizada | |
| `resultado` | Clave | Sí | | |
| `autorizo_nombre` | Texto 200 | Sí | Quien autoriza por el cliente | Sí |
| `medio` | Clave | Sí | | |
| `autorizada_en` | Fecha y hora | Sí | | |
| `evidencia_archivo_id` | Identificador | Según medio | Firma o captura del mensaje | Sí |
| `registro_id` | Identificador | Sí | Usuario que la registra | |
| `total_autorizado` | Importe | Sí | Calculado por VEN | |
| `observaciones` | Texto 1000 | Según medio | Obligatorio por teléfono | |
| `corrige_id`, `motivo_correccion` | Identificador, Texto 300 | Al corregir | Una autorización se corrige una vez | |

Solo inserción. Una corrección es una autorización nueva.

## 17. `tal_entrega_refaccion` (planeado: sin migración)

| Columna | Tipo | Ob. | Descripción |
|---|---|---|---|
| `orden_id`, `orden_linea_id` | Identificador | Sí | |
| `sentido` | Clave | Sí | Entrega o devolución |
| `cantidad` | Cantidad | Sí | |
| `almacen_id` | Identificador | No | A dónde fue o de dónde salió |
| `tecnico_id` | Identificador | Sí | Quien recibe o devuelve |
| `almacenista_id` | Identificador | Sí | |
| `movimiento_id` | Identificador | No | Movimiento de inventario; único; nulo solo sin INV |
| `costo_unitario` | Costo | No | Copia del movimiento |
| `entrega_original_id`, `motivo`, `condicion` | Identificador, Clave, Clave | En devolución | |
| `reponer` | Lógico | Sí | Si hace falta otra pieza igual |
| `nota` | Texto 300 | Con motivo `danada` | |

Solo inserción. Las demás tablas de TAL están en `catalogo-tablas.md`; sus columnas, en SPEC-TAL-001 a 004 §6.1 y sus llaves en `modelo-fisico.md` §11.

## 17b. `core_organizacion`, `core_empresa` y `core_sucursal` (IT-004, migración `core/0001`)

Las columnas comunes (`id`, `creado_en`, `creado_por`, `dispositivo_id`, `actualizado_en`, `actualizado_por` y `version`) siguen `modelo-logico.md` §1:
- `creado_por` y `actualizado_por` aceptan nulos; desde `core/0002` (IT-005) tienen llave foránea a `core_usuario`.
- `dispositivo_id` nunca tiene llave foránea, porque la tabla de dispositivos es de SYN (DEC-070, P7).

**`core_organizacion`**

| Columna | Tipo | Ob. | Descripción |
|---|---|---|---|
| `nombre` | Texto 200 | Sí | Puede repetirse entre organizaciones (m2 de IT-464; el índice único se quitó en `core/0020`) |
| `activo` | Lógico | Sí | Se usa `activo` en lugar de `estado` (DEC-072); solo activa o inactiva, sin «suspendida» hasta el licenciamiento de V1 (DEC-075). Hoy no hay operación para desactivarla |
| `empresa_duena_id` | Identificador | No | Llave foránea a `core_empresa`, agregada en `core/0022` (IT-482). Es la empresa que escribe la fila de organización y los parámetros de nivel organización en la sincronización; las demás empresas de la organización solo pueden traer valores iguales. Se rellena con la empresa más antigua de la organización; `CrearEmpresa` la fija si falta |

**`core_instalacion_marca`** (IT-489, migración `core/0023`; tabla global, sin empresa)

| Columna | Tipo | Ob. | Descripción |
|---|---|---|---|
| `clave` | Texto | Sí | Llave primaria. `tipo` o `catalogos` |
| `valor` | Texto | Sí | `tipo`: `productiva` o `demo`. `catalogos`: `no_solicitados`, `cargados` o `pendientes`. El CHECK `ck_core_instalacion_marca_valor` fija el conjunto cerrado |
| `version` | Entero | Sí | Desde 1; sube con cada cambio |
| `actualizado_en` | Fecha y hora UTC | Sí | |

Excepción razonada a BR-CORE-002 (DEC-258): describe la base y no un dato de operación, por eso no lleva empresa ni sucursal. Cada cambio deja bitácora `marca_instalacion` sin empresa ni usuario.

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
| `nombre` | Texto 200 | Sí | Editable, igual que `zona_horaria` |
| `zona_horaria` | Texto 64 | No | Zona horaria IANA propia de la sucursal, agregada en `core/0021` (IT-476). Nula: hereda la de la empresa. Si tiene valor no puede estar en blanco (CHECK `ck_core_sucursal_zona_horaria`). No se siembra ninguna |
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

## 17d. `core_adopcion` (IT-727c, migración `core/0031`; solo central, solo inserción)

| Columna | Tipo | Nulo | Qué es |
|---|---|---|---|
| `id` | BINARY(16) | no | Identificador |
| `organizacion_id` | BINARY(16) | no | Organización que adoptó; única; llave a `core_organizacion` |
| `empresa_id` | BINARY(16) | no | Empresa adoptada, con el identificador de la sucursal; llave a `core_empresa` |
| `sucursal_id` | BINARY(16) | no | Sucursal adoptada; única; llave a `core_sucursal` |
| `resumen` | CHAR(64) | no | SHA-256 de la ficha (detecta copias dañadas, no prueba quién la emitió) |
| `creado_en` | DATETIME(3) | no | Fecha de la adopción |
| `creado_por` | BINARY(16) | no | Usuario del portal; llave a `core_usuario` |

Que la línea base siga pendiente no se guarda: se deriva de la línea base aceptada de SYN.

## 18. Inventario de datos personales

| Módulo | Datos personales | Finalidad |
|---|---|---|
| CORE | Nombre y acceso de usuarios | Operación y auditoría |
| TER | Nombre, identificador fiscal, contactos, direcciones, identificadores de unidades | Relación comercial y fiscal |
| FIS | Datos fiscales del receptor | Obligación fiscal |
| TAL | Copia del nombre del cliente; placa, número de serie e identificador de la unidad; nombre de quien acepta la recepción, de quien autoriza y de quien recibe; firmas y evidencia de autorización; fotografías de la unidad y del trabajo; pertenencias y daños; borradores de recepción; texto libre capturado; identificación del personal que atiende, ejecuta, surte, revisa y entrega, con sus tiempos de trabajo | Evidencia y control del servicio; operación y auditoría |
| CRM | Contenido de las interacciones | Seguimiento comercial |

No se guardan datos de tarjetas: solo la referencia de aprobación de la terminal bancaria.

## 19. Tablas sin detalle propio (tomadas de las migraciones)

Las tablas de esta sección existen en `database/migrations/` y no tenían detalle arriba. Se generaron de los `CREATE TABLE` y los `ALTER TABLE` de las migraciones del 2026-12-03 (`main` en `2d184c6`); el tipo es el de MySQL. No se repiten las columnas comunes (`id`, `empresa_id`, `sucursal_id`, `creado_en`, `creado_por`, `dispositivo_id`, `actualizado_en`, `actualizado_por`, `version`), salvo cuando la tabla las usa de otro modo. **Ob.** = `NOT NULL` sin valor por omisión. Una migración que agrega la columna se indica en la nota. La descripción de cada tabla está en `catalogo-tablas.md`.

### CORE

**`core_permiso`** (`core/0003`)

| Columna | Tipo | Ob. | Nota |
|---|---|---|---|
| `codigo` | varchar(100) | Sí | comparación binaria |
| `modulo` | varchar(10) | Sí |  |
| `descripcion` | varchar(200) | Sí |  |
| `admite_limite` | lógico | No | por omisión 0 |

Restricciones: única (codigo); valores: `admite_limite IN (0, 1)`.

**`core_rol_permiso`** (`core/0003`)

| Columna | Tipo | Ob. | Nota |
|---|---|---|---|
| `rol_id` | id | Sí |  |
| `permiso_id` | id | Sí |  |
| `limite` | decimal(14,4) | No |  |

Restricciones: única (rol_id, permiso_id).

**`core_idempotencia`** (`core/0005`)

| Columna | Tipo | Ob. | Nota |
|---|---|---|---|
| `usuario_id` | id | Sí |  |
| `ruta` | varchar(255) | Sí | comparación binaria |
| `clave` | varchar(64) | Sí | comparación binaria |
| `resumen_cuerpo` | binary(32) | Sí |  |
| `estado_http` | int | No |  |
| `tipo_contenido` | varchar(100) | No |  |
| `respuesta` | mediumblob | No |  |
| `vence_en` | datetime(3) | Sí |  |

Restricciones: única (usuario_id, ruta, clave).

**`core_parametro_definicion`** (`core/0005`)

| Columna | Tipo | Ob. | Nota |
|---|---|---|---|
| `codigo` | varchar(100) | Sí | comparación binaria |
| `modulo` | varchar(10) | Sí | comparación binaria |
| `descripcion` | varchar(300) | Sí |  |
| `tipo` | varchar(10) | Sí |  |
| `opciones` | json | No |  |
| `minimo` | decimal(18,4) | No |  |
| `maximo` | decimal(18,4) | No |  |
| `niveles_permitidos` | varchar(40) | Sí |  |
| `valor_por_omision` | varchar(400) | Sí |  |

Restricciones: única (codigo); valores: `tipo IN ('entero', 'decimal', 'logico', 'texto', 'lista')`.

**`core_parametro_valor`** (`core/0005`)

| Columna | Tipo | Ob. | Nota |
|---|---|---|---|
| `parametro_id` | id | Sí |  |
| `nivel` | varchar(12) | Sí |  |
| `nivel_id` | id | Sí |  |
| `valor` | varchar(400) | Sí |  |

Restricciones: única (parametro_id, nivel, nivel_id); valores: `nivel IN ('organizacion', 'empresa', 'sucursal')`.

**`core_division_territorial`** (`core/0005`)

| Columna | Tipo | Ob. | Nota |
|---|---|---|---|
| `clave` | varchar(20) | Sí | comparación binaria |
| `descripcion` | varchar(200) | Sí |  |
| `nivel` | varchar(40) | Sí |  |
| `padre_id` | id | No |  |
| `activo` | lógico | No | por omisión 1 |

Restricciones: única (empresa_id, clave); valores: `activo IN (0, 1)`.

**`core_serie_folio`** (`core/0005`)

| Columna | Tipo | Ob. | Nota |
|---|---|---|---|
| `tipo_documento` | varchar(60) | Sí | comparación binaria |
| `prefijo` | varchar(10) | No | por omisión ``; comparación binaria |
| `siguiente` | bigint | Sí |  |
| `longitud` | int | Sí |  |
| `activa` | lógico | No | por omisión 1 |
| `folios_emitidos` | bigint | No | por omisión 0; agregada en `core/0009` |

Restricciones: única (sucursal_id, tipo_documento); valores: `activa IN (0, 1)`.

**`core_modulo`** (`core/0005`)

| Columna | Tipo | Ob. | Nota |
|---|---|---|---|
| `codigo` | varchar(10) | Sí | comparación binaria |
| `nombre` | varchar(100) | Sí |  |
| `requiere` | varchar(100) | No | por omisión ``; comparación binaria |
| `obligatorio` | lógico | No | por omisión 0 |

Restricciones: única (codigo); valores: `obligatorio IN (0, 1)`.

**`core_modulo_habilitado`** (`core/0005`)

| Columna | Tipo | Ob. | Nota |
|---|---|---|---|
| `modulo` | varchar(10) | Sí | comparación binaria |
| `habilitado` | lógico | Sí |  |

Restricciones: única (empresa_id, modulo); valores: `habilitado IN (0, 1)`.

**`core_archivo`** (`core/0005`)

| Columna | Tipo | Ob. | Nota |
|---|---|---|---|
| `nombre` | varchar(255) | Sí |  |
| `tipo` | varchar(100) | Sí | comparación binaria |
| `tamano` | bigint | Sí |  |
| `resumen` | binary(32) | Sí |  |

**`core_archivo_vinculo`** (`core/0005`)

| Columna | Tipo | Ob. | Nota |
|---|---|---|---|
| `archivo_id` | id | Sí |  |
| `entidad` | varchar(60) | Sí | comparación binaria |
| `entidad_id` | id | Sí |  |

**`core_tarea_ejecucion`** (`core/0005`)

| Columna | Tipo | Ob. | Nota |
|---|---|---|---|
| `tarea` | varchar(80) | Sí | comparación binaria |
| `inicio_en` | datetime(3) | Sí |  |
| `fin_en` | datetime(3) | Sí |  |
| `resultado` | varchar(10) | Sí |  |
| `detalle` | varchar(500) | No |  |

Restricciones: valores: `resultado IN ('correcto', 'fallido')`.

### SYN

**`syn_tipo_dispositivo`** (`syn/0001`)

| Columna | Tipo | Ob. | Nota |
|---|---|---|---|
| `codigo` | varchar(20) | Sí | comparación binaria |
| `nombre` | varchar(100) | Sí |  |

Restricciones: única (codigo).

**`syn_tipo_dispositivo_modulo`** (`syn/0001`)

| Columna | Tipo | Ob. | Nota |
|---|---|---|---|
| `tipo_id` | id | Sí |  |
| `modulo` | varchar(10) | Sí | comparación binaria |

Restricciones: única (tipo_id, modulo).

**`syn_dispositivo`** (`syn/0001`)

| Columna | Tipo | Ob. | Nota |
|---|---|---|---|
| `nombre` | varchar(100) | Sí |  |
| `tipo` | varchar(20) | Sí | comparación binaria |
| `estado` | varchar(20) | No | por omisión `pendiente` |
| `clave_publica` | varchar(400) | No | comparación binaria |
| `nombre_declarado` | varchar(100) | No |  |
| `navegador` | varchar(100) | No |  |
| `sistema` | varchar(100) | No |  |
| `activada_en` | datetime(3) | No |  |
| `ultima_actividad_en` | datetime(3) | No |  |
| `nombre_vigente` | varchar(100) | No | columna generada; agregada en `syn/0003` |
| `huella` | binary(32) | No | SHA-256 del certificado del equipo (ADR-018); nula en las PC del método anterior; agregada en `syn/0028` |
| `proteccion` | varchar(10) | No | `tpm`, `software` o `archivo` (CHECK); agregada en `syn/0028` |
| `huella_vigente` | binary(32) | No | columna generada (virtual): vale `huella` mientras la PC no está revocada y es nula cuando lo está; agregada en `syn/0028` |

Restricciones: única (sucursal_id, nombre); valores: `estado IN ('pendiente', 'activa', 'suspendida', 'revocada')`; valores: ` (estado IN ('activa', 'suspendida') AND clave_publica IS NOT NULL AND activada_en IS NOT NULL) OR (estado = 'pendiente' AND clave_publica I`.

Desde `syn/0028` (ADR-018): `ck_syn_dispositivo_clave` admite una PC activa o suspendida con clave pública o con huella, y cualquier `revocada`; `ck_syn_dispositivo_proteccion` (`proteccion` en `tpm`, `software` o `archivo`) y `ck_syn_dispositivo_proteccion_con_huella` (sin huella no hay protección); `uq_syn_dispositivo_huella_vigente` sobre `huella_vigente`. Dos PC no revocadas no comparten huella. La tabla `syn_dispositivo_huella_respaldo` no la crea ninguna migración de avance: solo el guion de reversa `database/reversas/syn/0028_huella_del_equipo.reversa.sql` la crea y guarda ahí las huellas antes de quitarlas.

**`syn_codigo_activacion`** (`syn/0001`)

| Columna | Tipo | Ob. | Nota |
|---|---|---|---|
| `pc_id` | id | Sí |  |
| `resumen` | binary(32) | Sí |  |
| `vence_en` | datetime(3) | Sí |  |
| `usado_en` | datetime(3) | No |  |

Restricciones: única (resumen).

**`syn_intento_activacion`** (`syn/0001`; `syn/0009`, IT-246: intentos también por código y purga, ver la migración)

| Columna | Tipo | Ob. | Nota |
|---|---|---|---|
| `origen` | varchar(64) | Sí | comparación binaria |
| `ocurrido_en` | datetime(3) | Sí |  |

**`syn_desafio`** (`syn/0001`)

| Columna | Tipo | Ob. | Nota |
|---|---|---|---|
| `pc_id` | id | Sí |  |
| `resumen` | binary(32) | Sí |  |
| `vence_en` | datetime(3) | Sí |  |
| `consumido_en` | datetime(3) | No |  |

Restricciones: única (resumen).

**`syn_bandeja_contador`** (`syn/0002`)

| Columna | Tipo | Ob. | Nota |
|---|---|---|---|
| `ultima_secuencia` | bigint | No | por omisión 0 |

Restricciones: llave primaria sucursal_id.

### TER

**`ter_clasificacion`** (`ter/0001`)

| Columna | Tipo | Ob. | Nota |
|---|---|---|---|
| `clave` | varchar(50) | Sí | comparación binaria |
| `nombre` | varchar(200) | Sí |  |
| `activa` | lógico | No | por omisión 1 |

Restricciones: única (empresa_id, clave); valores: `activa IN (0, 1)`.

**`ter_tercero_rol`** (`ter/0001`)

| Columna | Tipo | Ob. | Nota |
|---|---|---|---|
| `tercero_id` | id | Sí |  |
| `rol` | varchar(20) | Sí |  |
| `desde` | datetime(3) | Sí |  |

Restricciones: única (tercero_id, rol); valores: `rol IN ('cliente', 'proveedor', 'prospecto')`.

**`ter_contacto`** (`ter/0001`)

| Columna | Tipo | Ob. | Nota |
|---|---|---|---|
| `tercero_id` | id | Sí |  |
| `nombre` | varchar(200) | Sí |  |
| `puesto` | varchar(100) | No |  |
| `telefono` | varchar(30) | No |  |
| `telefono_alterno` | varchar(30) | No |  |
| `correo` | varchar(200) | No |  |
| `preferencia_contacto` | varchar(100) | No |  |
| `es_principal` | lógico | No | por omisión 0 |
| `consentimiento_comunicaciones` | lógico | No | por omisión 0 |
| `consentimiento_en` | datetime(3) | No |  |
| `activo` | lógico | No | por omisión 1 |
| `principal_clave` | tinyint | No | columna generada |

Restricciones: única (tercero_id, principal_clave); valores: `es_principal IN (0, 1) AND consentimiento_comunicaciones IN (0, 1) AND activo IN (0, 1)`.

**`ter_direccion`** (`ter/0001`)

| Columna | Tipo | Ob. | Nota |
|---|---|---|---|
| `tercero_id` | id | Sí |  |
| `tipo` | varchar(20) | Sí |  |
| `calle` | varchar(200) | No |  |
| `numero_exterior` | varchar(30) | No |  |
| `numero_interior` | varchar(30) | No |  |
| `colonia` | varchar(100) | No |  |
| `municipio` | varchar(100) | No |  |
| `estado` | varchar(100) | No |  |
| `codigo_postal` | varchar(10) | No |  |
| `pais` | varchar(100) | No |  |
| `referencias` | varchar(500) | No |  |
| `activo` | lógico | No | por omisión 1 |

Restricciones: valores: `tipo IN ('fiscal', 'entrega', 'cobranza')`; valores: `activo IN (0, 1)`.

**`ter_condicion_cliente`** (`ter/0001`)

| Columna | Tipo | Ob. | Nota |
|---|---|---|---|
| `tercero_id` | id | Sí |  |
| `lista_precio_id` | id | No | Lista de CAT, sin llave foránea (TER no depende de CAT) |
| `descuento_porcentaje` | decimal(7,4) | No |  |
| `descuento_desde` | datetime(3) | No |  |
| `descuento_hasta` | datetime(3) | No |  |
| `descuento_tope` | decimal(7,4) | No |  |
| `vendedor_id` | id | No |  |

Restricciones: única (tercero_id).

**`ter_condicion_proveedor`** (`ter/0001`)

| Columna | Tipo | Ob. | Nota |
|---|---|---|---|
| `tercero_id` | id | Sí |  |
| `condiciones_pago` | varchar(500) | No |  |
| `plazo_entrega_dias` | int | No |  |
| `moneda_id` | id | No |  |

Restricciones: única (tercero_id).

**`ter_tipo_unidad`** (`ter/0001`)

| Columna | Tipo | Ob. | Nota |
|---|---|---|---|
| `clave` | varchar(50) | Sí | comparación binaria |
| `nombre` | varchar(200) | Sí |  |
| `medida_uso` | varchar(20) | Sí |  |
| `activo` | lógico | No | por omisión 1 |

Restricciones: única (empresa_id, clave); valores: `medida_uso IN ('kilometros', 'horas')`; valores: `activo IN (0, 1)`.

**`ter_unidad_propietario`** (`ter/0001`)

| Columna | Tipo | Ob. | Nota |
|---|---|---|---|
| `unidad_id` | id | Sí |  |
| `tercero_id` | id | Sí |  |
| `desde` | datetime(3) | Sí |  |
| `hasta` | datetime(3) | No |  |
| `motivo` | varchar(500) | No |  |
| `vigente_clave` | tinyint | No | columna generada |

Restricciones: única (unidad_id, vigente_clave).

### CAT

**`cat_categoria`** (`cat/0001`)

| Columna | Tipo | Ob. | Nota |
|---|---|---|---|
| `clave` | varchar(50) | Sí | comparación binaria |
| `nombre` | varchar(200) | Sí |  |
| `padre_id` | id | No |  |
| `activo` | lógico | No | por omisión 1 |

Restricciones: única (empresa_id, clave); valores: `activo IN (0, 1)`.

**`cat_marca`** (`cat/0001`)

| Columna | Tipo | Ob. | Nota |
|---|---|---|---|
| `clave` | varchar(50) | Sí | comparación binaria |
| `nombre` | varchar(200) | Sí |  |
| `activo` | lógico | No | por omisión 1 |

Restricciones: única (empresa_id, clave); valores: `activo IN (0, 1)`.

**`cat_unidad_medida`** (`cat/0001`)

| Columna | Tipo | Ob. | Nota |
|---|---|---|---|
| `clave` | varchar(20) | Sí | comparación binaria |
| `nombre` | varchar(100) | Sí |  |
| `activo` | lógico | No | por omisión 1 |

Restricciones: única (empresa_id, clave); valores: `activo IN (0, 1)`.

**`cat_conversion_unidad`** (`cat/0001`)

| Columna | Tipo | Ob. | Nota |
|---|---|---|---|
| `desde_unidad_id` | id | Sí |  |
| `hacia_unidad_id` | id | Sí |  |
| `factor` | decimal(18,6) | Sí |  |

Restricciones: única (desde_unidad_id, hacia_unidad_id).

**`cat_impuesto`** (`cat/0001`)

| Columna | Tipo | Ob. | Nota |
|---|---|---|---|
| `clave` | varchar(20) | Sí | comparación binaria |
| `nombre` | varchar(100) | Sí |  |
| `tasa` | decimal(7,4) | Sí |  |
| `activo` | lógico | No | por omisión 1 |

Restricciones: única (empresa_id, clave); valores: `activo IN (0, 1)`.

**`cat_producto_detalle`** (`cat/0001`)

| Columna | Tipo | Ob. | Nota |
|---|---|---|---|
| `concepto_id` | id | Sí |  |

Restricciones: única (concepto_id).

**`cat_servicio_detalle`** (`cat/0001`)

| Columna | Tipo | Ob. | Nota |
|---|---|---|---|
| `concepto_id` | id | Sí |  |
| `precio_minimo` | decimal(14,2) | No |  |
| `duracion_estimada_minutos` | int | No |  |

Restricciones: única (concepto_id).

**`cat_codigo`** (`cat/0001`)

| Columna | Tipo | Ob. | Nota |
|---|---|---|---|
| `concepto_id` | id | Sí |  |
| `valor` | varchar(50) | Sí |  |
| `tipo` | varchar(20) | Sí |  |

Restricciones: única (empresa_id, valor); valores: `tipo IN ('barras', 'secundario')`.

**`cat_concepto_impuesto`** (`cat/0001`)

| Columna | Tipo | Ob. | Nota |
|---|---|---|---|
| `concepto_id` | id | Sí |  |
| `impuesto_id` | id | Sí |  |

Restricciones: única (concepto_id, impuesto_id).

**`cat_lista_precio`** (`cat/0001`)

| Columna | Tipo | Ob. | Nota |
|---|---|---|---|
| `clave` | varchar(50) | Sí | comparación binaria |
| `nombre` | varchar(200) | Sí |  |
| `descripcion` | varchar(500) | No |  |
| `moneda_id` | id | Sí |  |
| `incluye_impuesto` | lógico | No | por omisión 1 |
| `activa` | lógico | No | por omisión 1 |

Restricciones: única (empresa_id, clave); valores: `incluye_impuesto IN (0, 1)`; valores: `activa IN (0, 1)`.

**`cat_precio`** (`cat/0001`)

| Columna | Tipo | Ob. | Nota |
|---|---|---|---|
| `concepto_id` | id | Sí |  |
| `lista_precio_id` | id | Sí |  |
| `importe` | decimal(14,2) | Sí |  |
| `vigente_desde` | datetime(3) | Sí |  |
| `vigente_hasta` | datetime(3) | No |  |
| `estado` | varchar(20) | No | por omisión `activo` |
| `motivo` | varchar(500) | No |  |
| `cancelado_en` | datetime(3) | No |  |
| `cancelado_por` | id | No |  |
| `motivo_cancelacion` | varchar(500) | No |  |
| `abierto` | tinyint | No | columna generada |
| `inicio_activo` | datetime(3) | No | columna generada |

Restricciones: única (concepto_id, lista_precio_id, abierto); única (concepto_id, lista_precio_id, inicio_activo); valores: `estado IN ('activo', 'cancelado')`.

**`cat_margen_minimo`** (`cat/0001`)

| Columna | Tipo | Ob. | Nota |
|---|---|---|---|
| `concepto_id` | id | No |  |
| `categoria_id` | id | No |  |
| `porcentaje` | decimal(7,4) | Sí |  |
| `alcance` | varchar(40) | Sí | columna generada |

Restricciones: única (empresa_id, alcance).

**`cat_equivalencia`** (`cat/0001`)

| Columna | Tipo | Ob. | Nota |
|---|---|---|---|
| `concepto_id` | id | Sí |  |
| `equivalente_id` | id | Sí |  |
| `direccion` | varchar(20) | Sí |  |
| `nota` | varchar(500) | No |  |
| `activa` | lógico | No | por omisión 1 |

Restricciones: única (concepto_id, equivalente_id); valores: `direccion IN ('bidireccional', 'direccional')`; valores: `activa IN (0, 1)`.

**`cat_importacion`** (`cat/0001`)

| Columna | Tipo | Ob. | Nota |
|---|---|---|---|
| `nombre_archivo` | varchar(255) | Sí |  |
| `estado` | varchar(20) | Sí |  |
| `simular` | lógico | Sí |  |
| `total_filas` | int | Sí |  |
| `filas_correctas` | int | Sí |  |
| `filas_con_error` | int | Sí |  |
| `conceptos_creados` | int | No | por omisión 0 |
| `conceptos_actualizados` | int | No | por omisión 0 |
| `precios_creados` | int | No | por omisión 0 |
| `errores` | json | Sí |  |
| `aplicada_en` | datetime(3) | No |  |
| `contenido` | longblob | No | agregada en `cat/0002` |
| `huella` | char(64) | No | agregada en `cat/0002` |
| `intentos` | int | No | por omisión 0; agregada en `cat/0002` |
| `detalle` | varchar(500) | No | agregada en `cat/0002` |
| `avance` | int | No | por omisión 0; agregada en `cat/0002` |
| `impuestos_asignados` | int | Sí | por omisión 0; `cat/0007` (IT-752, DEC-296): filas cuyo conjunto de impuestos se escribe, por celda o por omisión |
| `impuestos_por_omision` | int | Sí | por omisión 0; `cat/0007`: conceptos nuevos que reciben los impuestos por omisión |
| `conceptos_nuevos_sin_impuesto` | int | Sí | por omisión 0; `cat/0007`: conceptos nuevos que quedan sin impuestos |

Restricciones: valores: `estado IN ('simulada', 'aplicada', 'con_errores')`; valores: `simular IN (0, 1)`; `ck_cat_importacion_impuestos`: los tres contadores `>= 0`.

Parámetro de CAT en `core_parametro_definicion` (`cat/0007`, sin tabla nueva):

| Código | Tipo, nivel, valor por omisión | Regla |
|---|---|---|
| `cat.importacion.impuestos_por_omision` | texto, empresa, vacío (ninguno) | DEC-296 punto 4: claves de impuestos activos separadas por `\|` que reciben los conceptos nuevos de una importación con la celda `impuesto` vacía o sin esa columna. Nunca a un concepto existente; solo la importación lo usa (no el alta manual ni la urgente). Entra en la huella de la simulación |

### AUT

**`aut_version_catalogo`** (`aut/0001`)

| Columna | Tipo | Ob. | Nota |
|---|---|---|---|
| `alcance_clave` | id | No | columna generada |
| `numero` | int | Sí |  |
| `estado` | varchar(20) | No | por omisión `cargando` |
| `nombre_archivo` | varchar(255) | Sí |  |
| `hash` | char(64) | Sí | comparación binaria |
| `total_filas` | int | No | por omisión 0 |
| `filas_procesadas` | int | No | por omisión 0 |
| `filas_con_error` | int | No | por omisión 0 |
| `resumen` | json | No |  |
| `validada_en` | datetime(3) | No |  |
| `activada_en` | datetime(3) | No |  |
| `descartada_en` | datetime(3) | No |  |
| `motivo_descarte` | varchar(500) | No |  |
| `activa_clave` | tinyint | No | columna generada |
| `numero_vigente_clave` | int | No | columna generada |
| `contenido` | longblob | No | agregada en `aut/0002` |
| `intentos` | int | No | por omisión 0; agregada en `aut/0002` |
| `detalle` | varchar(500) | No | agregada en `aut/0002` |
| `avance` | int | No | por omisión 0; agregada en `aut/0002` |

Restricciones: única (alcance_clave, activa_clave); única (alcance_clave, numero_vigente_clave); valores: `estado IN ('cargando', 'incompleta', 'conErrores', 'validada', 'activa', 'reemplazada', 'descartada')`.

**`aut_version_error`** (`aut/0001`)

| Columna | Tipo | Ob. | Nota |
|---|---|---|---|
| `version_catalogo_id` | id | Sí |  |
| `seccion` | varchar(40) | Sí |  |
| `fila` | int | Sí |  |
| `columna` | varchar(80) | No |  |
| `codigo` | varchar(80) | Sí |  |
| `mensaje` | varchar(500) | Sí |  |

**`aut_version_marca`** (`aut/0001`)

| Columna | Tipo | Ob. | Nota |
|---|---|---|---|
| `version_catalogo_id` | id | Sí |  |
| `tabla` | varchar(20) | Sí |  |
| `fila_id` | id | Sí |  |
| `accion` | varchar(20) | Sí |  |
| `prev_estado` | varchar(20) | No |  |
| `prev_version_catalogo_id` | id | No |  |
| `prev_desde` | int | No |  |
| `prev_hasta` | int | No |  |
| `prev_nota` | varchar(500) | No |  |
| `prev_fuente` | varchar(200) | No |  |
| `prev_revisada` | lógico | No |  |
| `prev_revisada_por` | id | No |  |
| `prev_revisada_en` | datetime(3) | No |  |
| `nueva_nota` | varchar(500) | No |  |
| `nueva_fuente` | varchar(200) | No |  |

Restricciones: única (version_catalogo_id, tabla, fila_id); valores: `tabla IN ('aplicacion', 'referencia')`; valores: `accion IN ('creada', 'cerrada', 'reabierta', 'actualizada', 'sinCambio')`.

**`aut_version_pendiente`** (`aut/0003`; DEC-213, C-01). Sin `empresa_id`: se llega por su versión. Se aplica al activar; un campo nulo no cambia el valor guardado.

| Columna | Tipo | Ob. | Nota |
|---|---|---|---|
| `version_catalogo_id` | id | Sí |  |
| `tabla` | varchar(20) | Sí |  |
| `fila_id` | id | Sí | Fila que cambia, o id con que se creará |
| `concepto_id` | id | No |  |
| `parte_referencia_id` | id | No |  |
| `tipo_parte_id` | id | No |  |
| `padre_id` | id | No |  |
| `texto` | varchar(500) | No | Nombre, descripción, número o término |
| `normalizado` | varchar(100) | No |  |
| `nivel` | varchar(20) | No |  |
| `depende_de_motor` | lógico | No |  |
| `tipo_opcion` | varchar(20) | No |  |

Restricciones: única (version_catalogo_id, tabla, fila_id); valores: `tabla IN ('marca', 'modelo', 'tipoParte', 'parte', 'vinculo', 'alterno', 'sinonimo')`.

**`aut_marca_vehiculo`** (`aut/0001`)

| Columna | Tipo | Ob. | Nota |
|---|---|---|---|
| `alcance_clave` | id | No | columna generada |
| `clave` | varchar(100) | Sí | comparación binaria |
| `nombre` | varchar(200) | Sí |  |

Restricciones: única (alcance_clave, clave).

**`aut_modelo_vehiculo`** (`aut/0001`)

| Columna | Tipo | Ob. | Nota |
|---|---|---|---|
| `alcance_clave` | id | No | columna generada |
| `marca_id` | id | Sí |  |
| `clave` | varchar(100) | Sí | comparación binaria |
| `nombre` | varchar(200) | Sí |  |

Restricciones: única (alcance_clave, marca_id, clave).

**`aut_configuracion`** (`aut/0001`)

| Columna | Tipo | Ob. | Nota |
|---|---|---|---|
| `alcance_clave` | id | No | columna generada |
| `modelo_id` | id | Sí |  |
| `anio` | smallint | Sí |  |
| `motor` | varchar(100) | No |  |
| `motor_clave` | varchar(100) | No | columna generada; comparación binaria |
| `region` | varchar(10) | No | por omisión `MX`; comparación binaria |

Restricciones: única (alcance_clave, modelo_id, anio, motor_clave, region).

**`aut_tipo_parte`** (`aut/0001`)

| Columna | Tipo | Ob. | Nota |
|---|---|---|---|
| `alcance_clave` | id | No | columna generada |
| `clave` | varchar(100) | Sí | comparación binaria |
| `nombre` | varchar(200) | Sí |  |
| `nivel` | varchar(20) | Sí |  |
| `padre_id` | id | No |  |
| `depende_de_motor` | lógico | No | por omisión 1 |

Restricciones: única (alcance_clave, clave); valores: `nivel IN ('categoria', 'grupo', 'tipo')`; valores: `depende_de_motor IN (0, 1)`.

**`aut_parte_referencia`** (`aut/0001`)

| Columna | Tipo | Ob. | Nota |
|---|---|---|---|
| `alcance_clave` | id | No | columna generada |
| `numero` | varchar(100) | Sí |  |
| `numero_normalizado` | varchar(100) | Sí | comparación binaria |
| `marca_parte` | varchar(100) | No |  |
| `marca_parte_clave` | varchar(100) | No | columna generada; comparación binaria |
| `descripcion` | varchar(500) | No |  |
| `tipo_parte_id` | id | Sí |  |

Restricciones: única (alcance_clave, numero_normalizado, marca_parte_clave).

**`aut_aplicacion`** (`aut/0001`)

| Columna | Tipo | Ob. | Nota |
|---|---|---|---|
| `alcance_clave` | id | No | columna generada |
| `parte_referencia_id` | id | Sí |  |
| `configuracion_id` | id | Sí |  |
| `tipo_parte_id` | id | Sí |  |
| `posicion` | varchar(30) | Sí | comparación binaria |
| `lado` | varchar(30) | Sí | comparación binaria |
| `nota` | varchar(500) | No |  |
| `fuente` | varchar(200) | Sí |  |
| `estado` | varchar(20) | No | por omisión `vigente` |
| `revisada` | lógico | No | por omisión 0 |
| `revisada_por` | id | No |  |
| `revisada_en` | datetime(3) | No |  |
| `version_catalogo_id` | id | No |  |
| `version_desde` | int | No |  |
| `version_hasta` | int | No |  |

Restricciones: única (alcance_clave, parte_referencia_id, configuracion_id, posicion, lado); valores: `estado IN ('vigente', 'retirada')`; valores: `revisada IN (0, 1) AND (revisada = 0 OR (revisada_por IS NOT NULL AND revisada_en IS NOT NULL))`.

**`aut_vinculo_concepto`** (`aut/0001`)

| Columna | Tipo | Ob. | Nota |
|---|---|---|---|
| `concepto_id` | id | Sí |  |
| `parte_referencia_id` | id | Sí |  |
| `tipo_opcion` | varchar(20) | Sí |  |
| `activo` | lógico | No | por omisión 1 |

Restricciones: única (concepto_id, parte_referencia_id); valores: `tipo_opcion IN ('original', 'equivalente', 'generica')`; valores: `activo IN (0, 1)`.

**`aut_numero_alterno`** (`aut/0001`)

| Columna | Tipo | Ob. | Nota |
|---|---|---|---|
| `concepto_id` | id | Sí |  |
| `numero` | varchar(100) | Sí |  |
| `numero_normalizado` | varchar(100) | Sí | comparación binaria |
| `activo` | lógico | No | por omisión 1 |

Restricciones: única (concepto_id, numero_normalizado); valores: `activo IN (0, 1)`.

**`aut_referencia_cruzada`** (`aut/0001`)

| Columna | Tipo | Ob. | Nota |
|---|---|---|---|
| `alcance_clave` | id | No | columna generada |
| `numero_origen` | varchar(100) | Sí |  |
| `numero_origen_normalizado` | varchar(100) | Sí | comparación binaria |
| `numero_destino` | varchar(100) | Sí |  |
| `numero_destino_normalizado` | varchar(100) | Sí | comparación binaria |
| `tipo` | varchar(20) | Sí |  |
| `direccion` | varchar(20) | Sí |  |
| `extremo_a` | varchar(100) | No | columna generada; comparación binaria |
| `extremo_b` | varchar(100) | No | columna generada; comparación binaria |
| `nota` | varchar(500) | No |  |
| `fuente` | varchar(200) | Sí |  |
| `estado` | varchar(20) | No | por omisión `vigente` |
| `version_catalogo_id` | id | No |  |
| `version_desde` | int | No |  |
| `version_hasta` | int | No |  |

Restricciones: única (alcance_clave, tipo, extremo_a, extremo_b); valores: `tipo IN ('equivalente', 'sustitucion')`; valores: `(tipo = 'equivalente' AND direccion = 'bidireccional') OR (tipo = 'sustitucion' AND direccion IN ('bidireccional', 'origenADestino'))`; valores: `estado IN ('vigente', 'retirada')`.

**`aut_regla_normalizacion`** (`aut/0001`)

| Columna | Tipo | Ob. | Nota |
|---|---|---|---|
| `alcance_clave` | id | No | columna generada |
| `marca_parte` | varchar(100) | Sí | comparación binaria |
| `tipo_regla` | varchar(40) | Sí |  |
| `activa` | lógico | No | por omisión 1 |

Restricciones: única (alcance_clave, marca_parte, tipo_regla); valores: `tipo_regla IN ('quitarCerosIzquierda')`; valores: `activa IN (0, 1)`.

**`aut_sinonimo`** (`aut/0001`)

| Columna | Tipo | Ob. | Nota |
|---|---|---|---|
| `alcance_clave` | id | No | columna generada |
| `termino` | varchar(100) | Sí |  |
| `termino_normalizado` | varchar(100) | Sí | comparación binaria |
| `tipo_parte_id` | id | No |  |
| `parte_referencia_id` | id | No |  |
| `destino_clave` | id | No | columna generada |
| `activo` | lógico | No | por omisión 1 |

Restricciones: única (alcance_clave, termino_normalizado, destino_clave); valores: `activo IN (0, 1)`.

**`aut_unidad_vehiculo`** (`aut/0001`)

| Columna | Tipo | Ob. | Nota |
|---|---|---|---|
| `configuracion_id` | id | No |  |
| `numero_serie` | varchar(50) | No | comparación binaria |
| `placa` | varchar(20) | No | comparación binaria |

Restricciones: única (empresa_id, numero_serie).

**`aut_cerrojo`** (`aut/0001`)

| Columna | Tipo | Ob. | Nota |
|---|---|---|---|
| `nombre` | varchar(40) | Sí | comparación binaria |

Restricciones: llave primaria empresa_id, nombre.

### INV

**`inv_almacen`** (`inv/0001`)

| Columna | Tipo | Ob. | Nota |
|---|---|---|---|
| `clave` | varchar(50) | Sí | comparación binaria |
| `nombre` | varchar(200) | Sí |  |
| `tipo` | varchar(20) | No | por omisión `vendible` |
| `activo` | lógico | No | por omisión 1 |

Restricciones: única (sucursal_id, clave); valores: `tipo IN ('vendible', 'no_vendible')`; valores: `activo IN (0, 1)`.

**`inv_ubicacion`** (`inv/0001`)

| Columna | Tipo | Ob. | Nota |
|---|---|---|---|
| `almacen_id` | id | Sí |  |
| `padre_id` | id | No |  |
| `padre_llave` | id | Sí | columna generada |
| `nivel` | varchar(10) | Sí |  |
| `clave` | varchar(50) | Sí | comparación binaria |
| `nombre` | varchar(200) | Sí |  |
| `activo` | lógico | No | por omisión 1 |

Restricciones: única (almacen_id, padre_llave, clave); valores: `nivel IN ('zona', 'pasillo', 'anaquel', 'nivel', 'posicion')`; valores: `activo IN (0, 1)`.

**`inv_producto_almacen`** (`inv/0001`)

| Columna | Tipo | Ob. | Nota |
|---|---|---|---|
| `concepto_id` | id | Sí |  |
| `almacen_id` | id | Sí |  |
| `minimo` | decimal(14,4) | No |  |
| `maximo` | decimal(14,4) | No |  |
| `punto_reorden` | decimal(14,4) | No |  |
| `ubicacion_id` | id | No |  |

Restricciones: única (almacen_id, concepto_id).

**`inv_negativo_pendiente`** (`inv/0001`)

| Columna | Tipo | Ob. | Nota |
|---|---|---|---|
| `concepto_id` | id | Sí |  |
| `almacen_id` | id | Sí |  |
| `cantidad` | decimal(14,4) | Sí |  |
| `cantidad_regularizada` | decimal(14,4) | No | por omisión 0 |
| `movimiento_id` | id | Sí |  |
| `autorizacion_id` | id | No |  |
| `estado` | varchar(12) | No | por omisión `pendiente` |
| `regularizado_en` | datetime(3) | No |  |

Restricciones: única (movimiento_id); valores: `estado IN ('pendiente', 'regularizado')`.

**`inv_verificacion`** (`inv/0001`)

| Columna | Tipo | Ob. | Nota |
|---|---|---|---|
| `iniciada_en` | datetime(3) | Sí |  |
| `terminada_en` | datetime(3) | Sí |  |
| `saldos_revisados` | int | Sí |  |
| `diferencias` | int | Sí | total real de pares con diferencia |
| `detalle` | json | No | hasta 100 pares; nulo si no hay diferencias |

**`inv_conteo`** (`inv/0002`)

| Columna | Tipo | Ob. | Nota |
|---|---|---|---|
| `folio` | varchar(40) | Sí | comparación binaria |
| `almacen_id` | id | Sí |  |
| `tipo` | varchar(10) | Sí |  |
| `ubicacion_id` | id | No |  |
| `concepto_ids` | json | No |  |
| `estado` | varchar(12) | No | por omisión `abierto` |
| `abierto_por` | id | Sí |  |
| `abierto_en` | datetime(3) | Sí |  |
| `cerrado_por` | id | No |  |
| `cerrado_en` | datetime(3) | No |  |
| `autorizado_por` | id | No |  |
| `autorizado_en` | datetime(3) | No |  |
| `cancelado_por` | id | No |  |
| `cancelado_en` | datetime(3) | No |  |
| `cancelacion_motivo` | varchar(200) | No |  |
| `ajuste_id` | id | No |  |

Restricciones: única (sucursal_id, folio); valores: `tipo IN ('completo', 'ciclico')`; valores: `estado IN ('abierto', 'cerrado', 'autorizado', 'cancelado')`.

**`inv_conteo_linea`** (`inv/0002`)

| Columna | Tipo | Ob. | Nota |
|---|---|---|---|
| `conteo_id` | id | Sí |  |
| `concepto_id` | id | Sí |  |
| `ubicacion_id` | id | No |  |
| `cantidad_contada` | decimal(14,4) | No |  |
| `no_contado` | lógico | No | por omisión 0 |
| `existencia_foto` | decimal(14,4) | Sí |  |
| `movimientos_durante` | decimal(14,4) | No | Se llena en cada captura: movimientos desde la apertura hasta la captura vigente |
| `diferencia` | decimal(14,4) | No |  |
| `contado_por` | json | No |  |
| `resolucion` | varchar(12) | No |  |

Restricciones: única (conteo_id, concepto_id); valores: `no_contado IN (0, 1)`; valores: `resolucion IS NULL OR resolucion IN ('autorizada', 'descartada')`.

**`inv_ajuste`** (`inv/0002`)

| Columna | Tipo | Ob. | Nota |
|---|---|---|---|
| `folio` | varchar(40) | Sí | comparación binaria |
| `clase` | varchar(10) | Sí |  |
| `almacen_id` | id | Sí |  |
| `motivo_id` | id | No |  |
| `observaciones` | varchar(500) | No |  |
| `estado` | varchar(12) | No | por omisión `solicitado` |
| `conteo_id` | id | No |  |
| `traspaso_id` | id | No |  |
| `solicitado_por` | id | Sí |  |
| `solicitado_en` | datetime(3) | Sí |  |
| `autorizado_por` | id | No |  |
| `autorizado_en` | datetime(3) | No |  |
| `autoautorizada` | lógico | No | por omisión 0 |
| `resolucion_motivo` | varchar(200) | No |  |
| `autorizacion_id` | id | No |  |

Restricciones: única (sucursal_id, folio); valores: `clase IN ('ajuste', 'merma')`; valores: `estado IN ('solicitado', 'autorizado', 'rechazado')`; valores: `autoautorizada IN (0, 1)`.

**`inv_ajuste_linea`** (`inv/0002`)

| Columna | Tipo | Ob. | Nota |
|---|---|---|---|
| `ajuste_id` | id | Sí |  |
| `concepto_id` | id | Sí |  |
| `sentido` | tinyint | Sí |  |
| `cantidad` | decimal(14,4) | Sí |  |
| `costo_unitario` | decimal(14,4) | No |  |
| `movimiento_id` | id | No |  |

Restricciones: valores: `sentido IN (1, -1)`.

**`inv_traspaso`** (`inv/0002`)

| Columna | Tipo | Ob. | Nota |
|---|---|---|---|
| `folio` | varchar(40) | Sí | comparación binaria |
| `almacen_origen_id` | id | Sí |  |
| `almacen_destino_id` | id | No | nulo si hay `sucursal_destino_id` (`inv/0006`, D-T08) |
| `sucursal_destino_id` | id | No | otro extremo del traspaso entre sucursales; nunca el alcance (`inv/0006`) |
| `solicitud_id` | id | No | solicitud del destino que atiende; opaco (`inv/0006`) |
| `estado` | varchar(20) | No | por omisión `solicitado` |
| `motivo` | varchar(500) | No |  |
| `solicitado_por` | id | Sí |  |
| `solicitado_en` | datetime(3) | Sí |  |
| `autorizado_por` | id | No |  |
| `autorizado_en` | datetime(3) | No |  |
| `rechazado_por` | id | No |  |
| `rechazado_en` | datetime(3) | No |  |
| `rechazo_motivo` | varchar(200) | No |  |
| `enviado_por` | id | No |  |
| `enviado_en` | datetime(3) | No |  |
| `cerrado_por` | id | No |  |
| `cerrado_en` | datetime(3) | No |  |
| `ajuste_id` | id | No |  |

Restricciones: única (sucursal_id, folio); valores: `estado IN ('solicitado', 'autorizado', 'rechazado', 'enviado', 'recibido_parcial', 'recibido', 'cerrado')`; `ck_inv_traspaso_destino` (`inv/0006`): almacén destino distinto del de origen y sin sucursal destino, o sucursal destino distinta de la propia y sin almacén destino.

**`inv_traspaso_linea`** (`inv/0002`)

| Columna | Tipo | Ob. | Nota |
|---|---|---|---|
| `traspaso_id` | id | Sí |  |
| `concepto_id` | id | Sí |  |
| `cantidad_solicitada` | decimal(14,4) | Sí |  |
| `cantidad_enviada` | decimal(14,4) | No | por omisión 0 |
| `cantidad_recibida` | decimal(14,4) | No | por omisión 0 |
| `cantidad_danada` | decimal(14,4) | No | por omisión 0 |
| `cantidad_liberada` | decimal(14,4) | No | por omisión 0 |
| `costo_envio` | decimal(14,4) | No |  |

Restricciones: única (traspaso_id, concepto_id).

**Red de sucursales (`inv/0006`, SPEC-INV-003 §4; IT-452).** Todas con `id`, `empresa_id` y `sucursal_id` (la dueña de la fila). Ninguna lleva costo salvo `inv_traspaso_entrante_linea.costo_envio` (RP-INV-07).

| Tabla | Columnas propias | Restricciones |
|---|---|---|
| `inv_existencia_red` | `sucursal_origen_id`, `concepto_id`, `disponible` decimal(14,4), `fecha_corte`, `recibido_en`; `version` | única (empresa_id, sucursal_id, sucursal_origen_id, concepto_id); `disponible >= 0`; origen distinto de la propia |
| `inv_existencia_publicada` | `concepto_id`, `disponible`, `fecha_corte` | llave (sucursal_id, concepto_id); interna |
| `inv_solicitud_red` (+ `_linea`: `concepto_id`, `cantidad`) | `folio`, `sucursal_origen_id`, `almacen_destino_id`, `estado`, `traspaso_id` (opaco), `motivo`, `rechazo_motivo`, `cancelacion_motivo`, `solicitado_por`, `solicitado_en`, `resuelto_en` | única (sucursal_id, folio); `estado IN ('solicitada', 'atendida', 'rechazada', 'cancelada')` |
| `inv_solicitud_red_recibida` (+ `_linea`) | `sucursal_destino_id`, `folio_destino`, `almacen_destino_id` (opaco), `estado`, `traspaso_id`, `motivo`, `rechazo_motivo`, `solicitada_en`, `recibido_en`, `version_origen` | única (sucursal_id, sucursal_destino_id, folio_destino); su `id` es el de la solicitud original |
| `inv_traspaso_entrante` (+ `_linea`: `concepto_id`, `cantidad_enviada`, `costo_envio`, `cantidad_recibida`, `cantidad_danada`) | `sucursal_origen_id`, `folio_origen`, `solicitud_id`, `almacen_destino_id`, `estado`, `enviado_en`, `cerrado_en`, `ajuste_origen_id`, `recibido_en`, `version_origen` | única (sucursal_id, sucursal_origen_id, folio_origen); `estado IN ('enviado', 'recibido_parcial', 'recibido', 'cerrado')`; recibido + dañado no pasa de lo enviado; su `id` es el del traspaso de origen |
| `inv_recepcion_red` (+ `_linea`: `traspaso_entrante_linea_id`, `concepto_id`, `cantidad_recibida`, `cantidad_danada`, `movimiento_id`) | `traspaso_entrante_id`, `almacen_id`, `recibido_por`, `recibido_en` | única (recepcion_id, traspaso_entrante_linea_id) en la línea |

Parámetro `inv.red.minutos_atraso` (entero, nivel empresa, sin valor por omisión: pendiente de dato).

### VEN

**`ven_documento_pago_aplicado`** (`ven/0001`)

| Columna | Tipo | Ob. | Nota |
|---|---|---|---|
| `documento_id` | id | Sí |  |
| `tipo` | varchar(20) | Sí |  |
| `importe` | decimal(14,2) | Sí |  |
| `saldo_resultante` | decimal(14,2) | Sí |  |
| `pagado_resultante` | decimal(14,2) | Sí |  |

Restricciones: valores: `tipo IN ('pago', 'reembolso')`.

### POS

**`pos_corte_intento`** (`pos/0001`)

| Columna | Tipo | Ob. | Nota |
|---|---|---|---|
| `turno_id` | id | Sí |  |
| `valor_solicitado` | decimal(14,2) | Sí |  |
| `huella_declaracion` | id | No | agregada en `pos/0004` |

**`pos_abono_cobrado`** (`pos/0003`)

| Columna | Tipo | Ob. | Nota |
|---|---|---|---|
| `turno_id` | id | Sí |  |
| `folio` | varchar(50) | Sí |  |
| `tercero_id` | id | Sí |  |
| `tercero_nombre` | varchar(200) | Sí |  |
| `moneda` | varchar(10) | Sí |  |
| `importe` | decimal(14,2) | Sí |  |
| `cambio` | decimal(14,2) | No | por omisión 0 |
| `saldo_restante` | decimal(14,2) | Sí |  |
| `aplicaciones` | json | Sí |  |

**`pos_anticipo_cobrado`** (`pos/0006`)

| Columna | Tipo | Ob. | Nota |
|---|---|---|---|
| `turno_id` | id | Sí |  |
| `folio` | varchar(50) | Sí |  |
| `cliente_id` | id | Sí |  |
| `cliente_nombre` | varchar(200) | Sí |  |
| `moneda` | varchar(10) | Sí |  |
| `importe` | decimal(14,2) | Sí |  |
| `cambio` | decimal(14,2) | No | por omisión 0 |
| `origen_tipo` | varchar(64) | No | comparación binaria |
| `origen_id` | id | No |  |

Restricciones: `importe > 0` y `cambio >= 0`; `origen_tipo` y `origen_id` van los dos o ninguno. La llave `id` es el `anticipoId` que genera la terminal. Sin edición ni borrado.

### FIN

**`fin_verificacion`** (`fin/0001`)

| Columna | Tipo | Ob. | Nota |
|---|---|---|---|
| `iniciada_en` | datetime(3) | Sí |  |
| `terminada_en` | datetime(3) | Sí |  |
| `saldos_revisados` | int | Sí |  |
| `diferencias` | int | Sí |  |
| `detalle` | json | No |  |

**`fin_cliente_candado`** (`fin/0002`)

| Columna | Tipo | Ob. | Nota |
|---|---|---|---|
| `tercero_id` | id | Sí |  |

Restricciones: llave primaria empresa_id, tercero_id.

**`fin_saldo_inicial_carga`** (columnas en SPEC-FIN-001 §14.3, `fin/0003`; aquí solo la de `fin/0004`, IT-288)

| Columna | Tipo | Ob. | Nota |
|---|---|---|---|
| `reversa_operacion_id` | id | No | `operacionId` de la reversa de la carga entera; nulo si no se ha revertido entera o se revirtió antes de `fin/0004` |

Restricciones: única (empresa_id, reversa_operacion_id).

**`fin_saldo_inicial_reversa_operacion`** (`fin/0005`, IT-293; solo se inserta y se lee)

| Columna | Tipo | Ob. | Nota |
|---|---|---|---|
| `empresa_id` | id | Sí |  |
| `operacion_id` | id | Sí | `operacionId` de la reversa, de carga entera o de partida |
| `sucursal_id` | id | Sí |  |
| `carga_id` | id | Sí | Carga que se revirtió o de la que es la partida |
| `creado_en` | fecha y hora | Sí |  |
| `creado_por` | id | No |  |

Restricciones: llave primaria (empresa_id, operacion_id); llaves foráneas a `core_empresa`, `core_sucursal`, `fin_saldo_inicial_carga` y `core_usuario`. Las reversas anteriores a `fin/0005` no tienen fila.

### FIS

**`fis_comprobante`** (solo la columna de `fis/0006`, IT-161, DEC-195)

| Columna | Tipo | Ob. | Nota |
|---|---|---|---|
| `reintento_de_id` | id | No | `fis/0006`; egreso fallido (rechazado, descartado o cancelado) que este vuelve a emitir |

Restricciones: única (reintento_de_id); llave foránea a `fis_comprobante.id`; valores: `reintento_de_id IS NULL OR tipo = 'egreso'`.

## Precisiones de ventas, caja, crédito y compras (DEC-135)

1. `pos_venta_espera.contenido`: JSON con las líneas del carrito. Al recuperarla, el servidor recalcula precios y existencias; no es una copia de lo vendido.
2. `ven_cancelacion`, `ven_devolucion`, `ven_anticipo_aplicacion`, `fin_abono` y `com_devolucion` llevan `observaciones` (texto, opcional), `motivo_id` y `autorizacion_id` cuando su contrato los pide.
3. `ven_devolucion` guarda su desglose en importes propios: `importe_saldo_pendiente`, `importe_credito`, `importe_caja`, `importe_saldo_favor_aplicado` e `importe_anticipos` (la restricción `ck_ven_devolucion_desglose` exige que sumen `importe`); además `importe_reembolsado` e `importe_saldo_favor`. Su suma es el total devuelto. No tiene estado: nace aplicada y no se edita.
4. Una reversa es una fila nueva con `tipo` = `reversa` y `revierte_a_id` único. La original no se modifica.
5. `com_recepcion` correctiva: `corrige_a_id`, `motivo_id` y `autorizacion_id`. Sus líneas guardan la **diferencia** en negativo, nunca el valor corregido.
6. `ven_aplicacion_saldo_favor`: nombre de la propuesta; **no existe en el código**. Aplicar saldo a favor deja una fila de tipo `saldoFavor` en `ven_documento_pago_aplicado` (migración `ven/0004`) y su movimiento en `fin_saldo_favor_aplicacion`.
7. Se confirman `ven_cotizacion_linea_impuesto`, `ven_cotizacion_linea_autorizacion` y `ven_devolucion_linea_impuesto`.

## Precisiones de cálculo, folios y reversas (DEC-142 y DEC-143)

1. **Importes de línea** (base, descuento e impuesto): `DECIMAL(18,6)`, sin redondear. **Totales del documento** que se cobran, se abonan o se deben: `DECIMAL(14,2)`. El total es la suma exacta de las líneas llevada a centavos, mitad hacia arriba.
2. `ven_documento_linea`: `categoria_nombre` y `marca_nombre` al vender. `ven_documento`: `fecha_local` y `autorizacion_credito_id`.
3. `folio_serie` guarda el prefijo con el que se asignó el folio.
4. `fin_abono`: `reversa_id`, `reversa_motivo_id`, `reversa_autorizacion_id` y `revertido_en`. El saldo a favor que generó se retira con una fila de aplicación con destino `fin.abono`.
5. `com_recepcion_linea`: `recepcion_linea_origen_id` en las correctivas, con cantidad negativa.

## 20. Altas posteriores al 2026-12-04, tomadas de las migraciones (2026-12-08)

Se leyeron las migraciones de `database/migrations/` en `main` (`565c0327`). Los tipos son los del DDL; «por verificar» marca lo que el código no permite confirmar. Las columnas de auditoría (`creado_en`, `creado_por`, `dispositivo_id`, `actualizado_*`, `version`) siguen la convención de la sección 19 y no se repiten.

### 20.1 CORE: política de acceso, autorizaciones, avisos y parámetros

`core_usuario` (`core/0004`, política de acceso; BR-CORE-003 y bitácora de acciones sensibles, por verificar la regla exacta en SPEC-CORE-002):

| Columna | Tipo | Descripción |
|---|---|---|
| `resumen_contrasena_anterior` | VARCHAR(255) bin, nulo | Resumen de la contraseña previa, para impedir su reutilización inmediata |
| `contrasena_temporal_vence_en` | DATETIME(3), nulo | Vencimiento de la contraseña temporal |
| `bloqueos_del_dia` | INT, 0 por omisión, `>= 0` | Bloqueos por intentos fallidos acumulados en `dia_de_bloqueos` |
| `dia_de_bloqueos` | DATE, nulo | Día al que corresponde el contador |
| `bloqueado_por_intentos` | TINYINT(1), 0 por omisión | 1 si el bloqueo vigente es por intentos |
| `empresa_origen_id` | BINARY(16), nulo, índice | Empresa de origen del usuario; la migración la llena con la de su primer rol, o la de quien lo creó |

`core_autorizacion` (BR-CORE-004):

| Columna | Tipo | Migración | Descripción |
|---|---|---|---|
| `clave_pendiente` | BINARY(32), virtual, única | `core/0007` | SHA-256 de empresa, sucursal, solicitante, acción, documento, valor y unidad; solo con `estado = 'pendiente'`. Impide solicitudes pendientes idénticas |
| `descripcion` | VARCHAR(300), nulo | `core/0008` | Texto para quien autoriza |
| `detalles` | JSON, nulo | `core/0008` | Datos de contexto de la solicitud |
| `motivo_requerido` | TINYINT(1), 0 por omisión | `core/0008` | 1 si quien autoriza debe dar motivo |
| `reservada` | TINYINT(1), 0 por omisión | `core/0011` | Solicitud reservada (significado exacto por verificar en SPEC-CORE) |
| `excluidos` | JSON, nulo | `core/0015` | Lista de excluidos de la solicitud (contenido por verificar) |

Parámetros nuevos en `core_parametro_definicion` (sin tabla nueva):

| Código | Migración | Tipo, mínimo, nivel, valor por omisión | Regla |
|---|---|---|---|
| `core.avisos.dias_leidos` | `core/0018` (IT-436, AV2) | entero, mínimo 1, empresa, vacío | SPEC-CORE-003 §6.5: días que se conservan los avisos leídos por todos sus destinatarios, contados desde la última lectura; vacío = solo se purgan los caducados |
| `fis.global_periodicidad`, `fis.global_automatica`, `fis.global_maximo_documentos` | `fis/0003` | lista (`diaria`, `mensual`) vacío; lógico `false`; entero mín. 1, `1000`; todos de empresa | BR-FIS-001 y factura global (SPEC-FIS) |
| `fis.tolerancia_centavos` | `fis/0008` | entero, mínimo 0, empresa, `1` | SPEC-FIS-002 §6.1: diferencia máxima entre el total del proveedor y el del armado |
| `com.tolerancia_documento_proveedor` | `com/0006` | decimal, mínimo 0, sucursal | RP-COM-05: diferencia de subtotal sin autorización; 0 = toda diferencia pide autorización |

Otras migraciones de CORE sin tablas nuevas y no revisadas a fondo: `core/0006` (módulo TER requiere CAT), `core/0010` (tipo y referencia de forma de pago), `core/0012` (series y roles semilla), `core/0013` (índice de excepciones para reportes), `core/0014` (parámetro de referencia), `core/0016` (roles semilla de taller): por verificar.

### 20.2 COM

| Tabla | Columnas principales | Llaves y verificaciones |
|---|---|---|
| `com_requisicion` (`com/0003`) | `folio_serie`, `folio_numero`, `folio`, `area` (100), `observaciones`, `estado_accion` (`cancelada`/`rechazada`/nulo), `motivo_id`, `motivo` (300), `huella` CHAR(64) | única `(sucursal_id, folio)` |
| `com_requisicion_linea` | `requisicion_id`, `orden` SMALLINT, `concepto_id`, `cantidad` DECIMAL(14,4) `> 0`, `fecha_requerida`, `nota` | única `(requisicion_id, orden)` |
| `com_cotizacion_proveedor` (`com/0004`) | `proveedor_id`, `requisicion_id` nulo, `referencia_proveedor`, `fecha`, `vigente_hasta`, `plazo_entrega_dias` `>= 0`, `moneda` CHAR(3), `descartada` 0/1, `huella` | |
| `com_cotizacion_proveedor_linea` | `cotizacion_id`, `orden`, `concepto_id`, `cantidad` `> 0`, `costo_unitario` DECIMAL(14,4) `>= 0`, `requisicion_linea_id` nulo | única `(cotizacion_id, orden)` |
| `com_orden` (`com/0005`) | folio (serie, número, texto), `proveedor_id`, `cotizacion_id`, `almacen_id`, `fecha_entrega_esperada`, `importe_total` DECIMAL(14,2), `moneda`, `estado` (`borrador`, `autorizada`, `enviada`, `cancelada`, `cerrada`), `autorizacion_id`, `huella_autorizada`, `autorizado_por`, `autorizado_en`, `compra_id`, `motivo_id`, `motivo`, `huella` | única `(sucursal_id, folio)` y `compra_id`. BR-COM-004 |
| `com_orden_linea` | `orden_id`, `orden`, `concepto_id`, `cantidad`, `costo_unitario`, `importe`, `requisicion_linea_id`, `cotizacion_linea_id` | única `(orden_id, orden)` |
| `com_compra` | columna nueva `orden_id` BINARY(16) nulo, única; verificación: `documento_proveedor` o `orden_id` presente | `com/0005` |
| `com_documento_proveedor` (`com/0006`) | `tipo` (`factura`, `notaCredito`), `proveedor_id`, `folio_proveedor` (50, binario), `fecha_documento`, `vence` (obligatorio solo en factura), `subtotal`, `impuestos`, `total` (= subtotal + impuestos), `importe_referencia`, `diferencia`, `moneda`, `observaciones`, `autorizacion_id`, `por_pagar_id`, `estado` (`vigente`, `cancelado`), `motivo_id`, `motivo`, `folio_vigente` (generada), `huella` | única `(empresa_id, proveedor_id, tipo, folio_vigente)` |
| `com_documento_proveedor_origen` | `documento_id`, `origen_tipo` (`com.recepcion`, `com.devolucion`), `origen_id`, `importe_referencia`, `vigente` (1 o nulo) | única `(origen_tipo, origen_id, vigente)` |

### 20.3 FIN

| Tabla | Columnas principales | Llaves y verificaciones |
|---|---|---|
| `fin_devolucion_de_abono` (`fin/0006`) | `empresa_id`, `origen_tipo`, `origen_id`, `sucursal_id`, `documento_cobrar_id`, `importe` `> 0`, `creado_*` | PK `(empresa_id, origen_tipo, origen_id)` (sin columnas de actualización) |
| `fin_proveedor_candado` (`fin/0008`) | `empresa_id`, `tercero_id`, `creado_en` | PK `(empresa_id, tercero_id)` |
| `fin_documento_pagar` (`fin/0008`) | `proveedor_id`, `origen_tipo`, `origen_id`, `folio_proveedor` (60), `fecha_documento`, `vence` (`>= fecha_documento`), `fecha_programada`, `importe` `> 0`, `saldo` (`0 <= saldo <= importe`), `estado` (`abierto`, `saldado`, `cancelado`), `moneda` (solo `MXN`) | única `(empresa_id, origen_tipo, origen_id)` |
| `fin_pago_proveedor_aplicacion` (`fin/0008`) | `documento_pagar_id`, `tipo` (`pago`, `saldoFavor`, `cancelacion`, `reversa`, `saldoInicial`), `origen_tipo`, `origen_id`, `importe` `> 0`, `compensa_a_id`, `saldo_despues` | única `compensa_a_id`; sin columnas de actualización (BR-FIN-004) |
| `fin_saldo_favor_proveedor` (`fin/0008`) | `proveedor_id`, `origen_tipo`, `origen_id`, `importe`, `saldo` (`0 <= saldo <= importe`), `estado` (`vigente`, `cancelado`) | única `(empresa_id, origen_tipo, origen_id)` |
| `fin_saldo_favor_proveedor_aplicacion` (`fin/0008`, `fin/0010`) | `saldo_favor_id`, `documento_pagar_id`, `importe` `> 0`, `compensa_a_id`, `operacion_id`, y desde `fin/0010` `motivo_id` y `autorizacion_id` (nulos) | únicas `compensa_a_id` y `(empresa_id, operacion_id)` |
| `fin_pago_proveedor` (`fin/0009`) | folio (serie, número, texto), `proveedor_id`, `fecha_pago`, `forma_pago_id`, `referencia` (100), `importe` `> 0`, `estado` (`vigente`, `revertido`), `observaciones` (500), `reversa_operacion_id`, `reversa_motivo_id`, `reversa_autorizacion_id`, `reversa_en` | únicas `(sucursal_id, folio_serie, folio_numero)` y `(empresa_id, reversa_operacion_id)` |

### 20.4 FIS, TER, VEN, CRM, TAL, SYN

| Tabla o columna | Detalle | Migración |
|---|---|---|
| `fis_comprobante.parte` INT nulo; `global_viva_sucursal` generada | `parte >= 1` y periodo obligatorios si `tipo = 'global'`; nulo en otros tipos. Única `(global_viva_sucursal, periodo_desde, periodo_hasta, parte)` | `fis/0003` |
| `fis_comprobante.cancelacion_id` BINARY(16) nulo, único; `cancelacion_rechazo` VARCHAR(500) nulo | Identificador de la solicitud de cancelación y motivo de rechazo del proveedor | `fis/0005` |
| `fis_comprobante.proveedor_documento_id` VARCHAR(64) binario nulo; `fis_cola.clave_primer_envio_en` DATETIME(3) nulo; `fis_comprobante_xml.tipo` admite también `solicitud` y `noReconocido` | Consulta antes de reenviar (SPEC-FIS-002); valores del tipo: `sellado`, `solicitud`, `timbrado`, `acuse`, `noReconocido` | `fis/0007` |
| `ter_tercero.clave_externa` VARCHAR(50), nulo, única por empresa | Clave del sistema de origen; no vacía | `ter/0002` |
| `ter_importacion` | `nombre_archivo`, `estado` (`simulada`, `aplicada`, `procesando`, `fallida`), `simular`, `huella` CHAR(64), conteos (`total_filas`, `filas_correctas`, `filas_con_error`, `filas_con_advertencia`, `terceros_creados`, `terceros_actualizados`, `filas_sin_cambio`), `errores` y `advertencias` JSON, `contenido` LONGBLOB nulo, `intentos`, `detalle`, `avance` 0-100, `aplicada_en`. Índice `(estado, creado_en)`. El archivo cargado puede traer datos personales: inventario de la sección 18 por actualizar (por verificar) | `ter/0002` |
| `ter_contacto.telefono_clave`, `telefono_alterno_clave` VARCHAR(30) generadas | Solo dígitos del teléfono; índices `(empresa_id, telefono_clave)` y `(empresa_id, telefono_alterno_clave)` | `ter/0003` |
| `ven_documento.origen_vigente` generada | Ver `modelo-fisico.md` §4 | `ven/0010` |
| `crm_segmento` | `nombre` (120), `criterios` JSON objeto válido; única `(empresa_id, nombre)` | `crm/0005` |
| `tal_tecnico` | `usuario_id`, `especialidades` (300), `activo` | `tal/0002` |
| `tal_bahia` | `codigo` (50), `nombre` (200), `tipos_unidad` JSON nulo, `activa` | `tal/0002` |
| `tal_asignacion` | `orden_id`, `actividad_id` nulo, `papel` (`diagnostico`, `responsable`, `apoyo`), `tecnico_id`, `bahia_id` nulo, `desde`, `hasta` (`>= desde`), `motivo_cambio` (300), `vigente_clave` generada | `tal/0002` |
| `syn_desafio.origen` VARCHAR(64) nulo; `syn_intento_activacion.resumen_codigo` BINARY(32) nulo | Límites por origen y por código de activación; índices por `(origen, creado_en)` y `(resumen_codigo, ocurrido_en)` | `syn/0009` |
| `syn_enlace`: `aplicado_hasta` BIGINT, `desfase_segundos` INT, `envio_detenido` VARCHAR(40), `fallos_seguidos` INT (0), `reintentar_en` | Estado del latido y reintento del envío | `syn/0012` |
| `syn_bandeja_entrada`, `syn_estado_sucursal` | Recepción en el central (`estado` `recibido`, `aplicado`, `enEspera`, `enRevision`, `descartado`; única `(sucursal_id, epoca, secuencia)`). Columnas de `syn_estado_sucursal` por verificar | `syn/0012` |
| `syn_revision`, `syn_revision_clave` | Cola de revisión: `estado` (`enEspera`, `enRevision`, `cerrada`), `motivo` (`falta`, `detras`, `esperaVencida`, `otraEmpresa`, `error`, `version`, `sinAplicador`), `resolucion` (`aplicada`, `descartada`) | `syn/0013` |
| `syn_linea_base`, `syn_linea_base_parte`, `syn_conciliacion` | Ver `catalogo-tablas.md` y `modelo-fisico.md` §4. `syn_linea_base.estado`: `preparada`, `abierta`, `aceptada`, `rechazada`, `abandonada`; `syn_conciliacion.estado`: `cuadra`, `alerta`, `repetir` | `syn/0014` |

Sin verificar en esta pasada (por verificar): CRM `crm/0002` (índices del historial por sucursal), `inv/0003` y `inv/0004` y `pos/0005` y `ven/0005`, `ven/0007`, `ven/0011` (índices para reportes), `ven/0006` y `com/0002` (parámetros de referencia), `ven/0008` (devolución de importe cero), `pos/0002` (motivo del corte), `rep/0001` y `syn/0004` a `syn/0008` y `syn/0010` (módulos por tipo de PC). No se documenta `core/0019` (aún no fusionada).
| `syn_salto_folios`: `empresa_id`, `sucursal_id`, `enlace_id`, `epoca`, `series` (JSON ordenado: `tipoDocumento`, `desde`, `hasta`), `total_folios`, `estado` (`pendiente`, `firmado`, `usado`, `sustituido`), `solicitante_id` nulo, `autorizacion_id` nulo (referencia a `core_autorizacion`, sin llave foránea), `firmado_en`, `usado_en`, `operador` (100) y `motivo_operador` (500) nulos | Firma previa del salto de folios (BR-CORE-004, DEC-346). `firmado` y `usado` exigen autorización, solicitante y hora; las series de una fila no cambian | `syn/0031` |
