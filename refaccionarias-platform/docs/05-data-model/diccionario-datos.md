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
| `pos_pago.estado` | `confirmado`, `devuelto` |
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

| Columna | Tipo | Ob. | Descripción | DP |
|---|---|---|---|---|
| `folio_serie`, `folio_numero` | Texto, entero | Sí | | |
| `cliente_id` | Identificador | Sí | | |
| `cliente_nombre` | Texto 200 | Sí | Copia al confirmar | Sí |
| `estado` | Clave | Sí | Ver valores | |
| `clase` | Clave | Sí | `principal` o `complementario` | |
| `origen_tipo`, `origen_id` | | No | Cotización, pedido u orden de servicio | |
| `vendedor_id` | Identificador | Sí | | |
| `turno_id` | Identificador | No | Turno en que se confirmó | |
| `subtotal`, `descuento_total`, `impuestos`, `total` | Importe | Sí | | |
| `a_credito` | Lógico | Sí | | |
| `saldo_por_pagar` | Importe | Sí | Total menos pagos confirmados y anticipos aplicados | |
| `moneda` | Clave | Sí | | |
| `precios_con_impuesto` | Lógico | Sí | Copia de la configuración de la empresa | |

## 9. `ven_documento_linea`

| Columna | Tipo | Ob. | Descripción |
|---|---|---|---|
| `documento_id` | Identificador | Sí | |
| `concepto_id` | Identificador | Sí | |
| `codigo`, `descripcion`, `unidad` | Texto | Sí | Copia al confirmar (BR-VEN-007) |
| `cantidad` | Cantidad | Sí | |
| `precio_lista` | Precio | Sí | |
| `precio_aplicado` | Precio | Sí | |
| `descuento_tipo` | Clave | Sí | Ver valores |
| `descuento_porcentaje`, `descuento_monto` | | Sí | Cero si no hay |
| `impuesto_tasa`, `impuesto_monto` | | Sí | Copia |
| `importe` | Importe | Sí | |
| `costo_unitario` | Costo | No | Costo promedio al vender; base del margen |
| `autorizacion_id` | Identificador | No | Excepción de precio |
| `surtida_por_origen` | Lógico | Sí | Verdadero: no genera movimiento (BR-VEN-011) |
| `almacen_id` | Identificador | No | Almacén de salida |
| `cantidad_devuelta` | Cantidad | Sí | |
| `origen_linea_id` | Identificador | No | Línea del documento de origen |

## 10. `pos_pago`

| Columna | Tipo | Ob. | Descripción |
|---|---|---|---|
| `turno_id` | Identificador | Sí | |
| `forma_pago_id` | Clave | Sí | |
| `importe` | Importe | Sí | Positivo: cobro. Negativo: devolución |
| `referencia` | Texto 50 | Según forma | Obligatoria en pagos electrónicos (BR-POS-002) |
| `estado` | Clave | Sí | |
| `pagado_tipo`, `pagado_id` | | Sí | Documento de venta, abono o anticipo |
| `compensa_a_id` | Identificador | No | Pago que este revierte |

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
