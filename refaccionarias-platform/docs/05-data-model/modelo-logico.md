# Modelo lógico

Fase 3 — 2026-11-29 — Estado: PROPUESTO

Describe las entidades principales con sus atributos clave, relaciones, llaves únicas de negocio y estados. Los tipos y los índices están en `modelo-fisico.md`; el detalle de columnas, en `diccionario-datos.md`; la lista completa de tablas, en `catalogo-tablas.md`.

## 1. Columnas comunes

| Grupo | Columnas | Dónde |
|---|---|---|
| Identidad | `id` (identificador global, llave primaria) | Todas |
| Aislamiento | `organizacion_id`, `empresa_id`, `sucursal_id`, según el nivel de la tabla | Todas las de negocio |
| Origen | `creado_en`, `creado_por`, `dispositivo_id` | Todas las de operación |
| Cambio | `actualizado_en`, `actualizado_por`, `version` | Las modificables |
| Estado | `activo` o `estado` | Maestras y documentos |
| Documento | `folio_serie`, `folio_numero` | Documentos con folio |
| Referencia de origen | `origen_tipo`, `origen_id` (y `origen_linea_id` cuando aplica) | Movimientos, reservas, documentos de venta, interacciones, archivos |

No hay borrado físico de operaciones ni de maestras con uso. Las maestras se desactivan (BR-CORE-005, BR-TER-002, BR-CAT-004).

## 2. CORE y SYN

| Entidad | Atributos clave | Relaciones | Unicidad de negocio |
|---|---|---|---|
| Organización | nombre, estado | — | nombre |
| Empresa | razón social, identificador fiscal, moneda, zona horaria, precios con impuesto incluido (sí o no) | → organización | identificador fiscal por organización |
| Sucursal | código, nombre, estado (activa, suspendida, baja) | → empresa | código por empresa |
| Usuario | nombre de acceso, nombre, resumen de contraseña, estado, intentos fallidos | → organización | nombre de acceso por organización |
| Rol | nombre, es semilla | → empresa | nombre por empresa |
| Rol–permiso | límite numérico opcional | → rol, → permiso | rol + permiso |
| Asignación de rol | tipo de alcance, identificador del alcance | → usuario, → rol | usuario + rol + alcance |
| Autorización | acción (permiso), documento (tipo e identificador), valor solicitado, motivo, estado (pendiente, aprobada, rechazada, vencida, usada), solicitante, autorizador, momentos | → usuario (dos veces) | — |
| Bitácora | entidad, identificador, acción, valores anterior y nuevo, usuario, dispositivo, momento, correlación, autorización | — | — |
| Parámetro (valor) | clave, nivel, identificador del nivel, valor | → definición | clave + nivel + identificador |
| Serie de folio | tipo de documento, serie, siguiente número | → sucursal | sucursal + tipo + serie |
| Módulo habilitado | módulo, alcance, estado, desde, hasta | → módulo | módulo + alcance |
| Archivo | nombre, tipo, tamaño, resumen de contenido, ruta | — | resumen de contenido |
| Dispositivo | nombre, tipo, estado (pendiente, activo, bloqueado), resumen del token, última actividad | → sucursal | nombre por sucursal |
| Evento de salida | tipo, versión, secuencia, cuerpo, estado (pendiente, enviado), momento | → sucursal | sucursal + secuencia |

## 3. TER

| Entidad | Atributos clave | Relaciones | Unicidad de negocio |
|---|---|---|---|
| Tercero | tipo de persona, nombre o razón social, nombre comercial, identificador fiscal, clasificación, estado, bloqueos (ventas, compras) | → empresa | identificador fiscal por empresa, salvo los genéricos |
| Rol de tercero | rol (cliente, proveedor, prospecto), desde | → tercero | tercero + rol |
| Contacto | nombre, puesto, teléfonos, correo, principal, acepta comunicaciones | → tercero | — |
| Dirección | tipo, calle y número, colonia, división territorial, código postal | → tercero | — |
| Condición de cliente | lista de precios, porcentaje de descuento, vigencia, tope, vendedor | → tercero (uno a uno) | tercero |
| Condición de proveedor | días de crédito, plazo de entrega, moneda | → tercero (uno a uno) | tercero |
| Unidad | tipo de unidad, identificador principal (placa, serie o interno), descripción, lectura de uso actual, estado | → empresa | identificador principal por empresa y tipo |
| Propietario de unidad | desde, hasta | → unidad, → tercero | un solo propietario vigente por unidad |

## 4. CAT y AUT

| Entidad | Atributos clave | Relaciones | Unicidad de negocio |
|---|---|---|---|
| Concepto | tipo (producto, servicio, concepto comercial), código interno, nombre, estado (activo, descontinuado, sustituido), costo de referencia, maneja existencias | → categoría, → marca, → unidad de medida | código interno por empresa |
| Código | valor, tipo (barras, secundario) | → concepto | valor por empresa |
| Lista de precios | nombre, clasificación de cliente por defecto | → empresa | nombre por empresa |
| Precio | importe, vigente desde, vigente hasta | → concepto, → lista | concepto + lista + vigente desde |
| Margen mínimo | porcentaje | → concepto o → categoría | — |
| Equivalencia | tipo (equivalente, sustituye a) | → concepto (dos veces) | par + tipo |
| Configuración vehicular | año, motor, región | → modelo → marca de vehículo | modelo + año + motor + región |
| Parte de referencia | número, número normalizado, descripción | → tipo de parte | número normalizado + marca |
| Aplicación | posición, lado, fuente, revisada, versión de catálogo | → parte de referencia, → configuración, → tipo de parte | parte + configuración + posición + lado |
| Vínculo concepto–parte | tipo de opción (original, equivalente, genérica) | → concepto, → parte de referencia | concepto + parte |
| Número alterno | número, número normalizado | → concepto | — |
| Referencia cruzada | dirección de sustitución | → parte o número (dos veces) | par |
| Vehículo de unidad | número de serie, placa | → unidad (misma llave), → configuración | número de serie por empresa |

Regla de modelo: `aut_` referencia a `cat_` y a `ter_`; nunca al revés.

## 5. INV y COM

| Entidad | Atributos clave | Relaciones | Unicidad de negocio |
|---|---|---|---|
| Almacén | código, nombre, tipo (vendible, no vendible, tránsito), estado | → sucursal | código por sucursal |
| Movimiento | tipo, sentido (entrada o salida), cantidad, costo unitario, documento de origen (tipo, identificador, línea), movimiento compensado, momento | → concepto, → almacén | origen tipo + origen identificador + línea + tipo de movimiento |
| Saldo | existencia, reservado, en tránsito | → concepto, → almacén | concepto + almacén |
| Costo | costo promedio | → concepto, → sucursal | concepto + sucursal |
| Reserva | cantidad, cantidad consumida, vigente hasta, estado (activa, consumida, liberada), documento de origen | → concepto, → almacén | origen tipo + origen identificador + línea |
| Ajuste | motivo, estado, autorización | → almacén | folio |
| Conteo | tipo, zona, estado (abierto, capturado, autorizado, aplicado), quien cuenta, quien autoriza | → almacén | folio |
| Traspaso | almacén origen y destino, estado, momentos de envío y recepción | → almacén (dos veces) | folio |
| Compra | proveedor, documento del proveedor, estado (registrada, parcial, recibida, cerrada, cancelada), importe total | → tercero | folio; proveedor + documento del proveedor entre las no canceladas |
| Recepción | tipo (recepción, corrección), momento, quien recibe | → compra | folio |
| Línea de recepción | cantidad recibida, cantidad dañada, costo, exceso, movimientos de inventario | → línea de compra | — |
| Producto por proveedor | código del proveedor, principal, activo | → tercero, → concepto | proveedor + concepto; un principal por concepto |
| Historial de costo | costo, línea de recepción, corregido | → tercero, → concepto | — |
| Devolución a proveedor | motivo | → recepción | folio |

Restricciones lógicas: reservado ≤ existencia salvo negativo autorizado; la suma de movimientos de un concepto y almacén es igual a la existencia del saldo; cantidad recibida acumulada ≤ cantidad comprada, salvo autorización.

## 6. VEN, POS y FIN

| Entidad | Atributos clave | Relaciones | Unicidad de negocio |
|---|---|---|---|
| Cotización | cliente, vigente hasta, estado (abierta, convertida, vencida, perdida), motivo de pérdida, unidad opcional, precios con impuesto (copia de la lista) | → tercero | folio |
| Línea de cotización | copia de lo cotizado (como la línea de venta, sin costo), cantidad convertida; sus impuestos y autorizaciones son entidades hijas | → cotización, → concepto | — |
| Documento de venta | cliente, estado (confirmado, cancelado), origen (tipo, identificador), subtotal, impuestos, total, importes a crédito, pagado, de anticipos, de saldo a favor y devuelto, saldo por pagar, precios con impuesto (copia de la lista), vendedor | → tercero, → cotización opcional | folio; origen tipo + origen identificador cuando el origen es una orden y el tipo es principal |
| Línea de venta | concepto, copia de código, descripción, tipo y unidad, cantidad, lista, precio de lista, precio aplicado, tipo y porcentaje de descuento, monto de descuento, base, importe, costo al vender, surtida por origen, cantidad devuelta | → documento, → concepto | — |
| Impuesto de la línea | clave, nombre, tasa y monto (copia) | → línea de venta | línea + clave |
| Autorización de la línea | acción, autorización, autorizador, heredada de la cotización | → línea de venta | línea + autorización |
| Regla de descuento | tipo (producto, categoría, volumen, promoción), concepto o categoría, cantidad mínima, porcentaje, vigencia, activa | → concepto o categoría | — |
| Cancelación | motivo, autorización, importe, importe reembolsado, saldo a favor generado | → documento de venta (uno a uno) | documento |
| Devolución | motivo, tipo de resolución (reembolso, saldo a favor), importes reembolsado, a saldo a favor y a crédito, autorización y autorización fuera de plazo | → documento de venta | folio |
| Línea de devolución | línea de venta, cantidad, importe, base, destino (vendible, no vendible, no reingresa), almacén, costo, movimiento de inventario; sus impuestos son una entidad hija | → devolución, → línea de venta | devolución + línea |
| Anticipo | cliente, importe, origen (tipo, identificador); el saldo y el estado se derivan | → tercero | folio |
| Aplicación de anticipo | tipo (aplicación, devolución), documento, importe, reversa | → anticipo | — |
| Caja | clave, nombre, PC asignada, activa | → sucursal | clave por sucursal; una PC en una sola caja |
| Turno | usuario, apertura, fondo inicial, cierre, reaperturas, estado (abierto, cerrado) | → caja | un turno abierto por caja y uno por usuario |
| Pago | forma de pago, importe, cambio, referencia, estado (confirmado, devuelto), documento pagado (tipo, identificador), pago que compensa | → turno | identificador de la terminal |
| Movimiento de caja | tipo (entrada, salida, retiro), importe, motivo | → turno | identificador de la terminal |
| Corte o arqueo | tipo, estado (vigente, anulado), diferencia total, tolerancia, autorización, declaraciones | → turno | un corte vigente por turno |
| Forma del corte | forma de pago, declarado, esperado, diferencia | → corte | corte + forma |
| Venta en espera | etiqueta, cliente, cotización | → sucursal | — |
| Línea de crédito | límite, días de plazo, estado (activa, cancelada) | → tercero (uno a uno) | tercero |
| Documento por cobrar | importe, saldo, vence, folio y fecha copiados del documento, estado | → tercero, → documento de venta | documento de venta |
| Abono | importe, excedente (saldo a favor o cambio), estado (vigente, revertido) | → tercero | folio |
| Aplicación al documento por cobrar | origen (abono, devolución, cancelación, saldo a favor), tipo, importe, reversa | → documento por cobrar | — |
| Saldo a favor | origen (tipo, identificador), importe, saldo | → tercero | origen |
| Aplicación de saldo a favor | destino (tipo, identificador), importe, reversa | → saldo a favor | — |

Restricciones lógicas: suma de pagos confirmados = total del documento, salvo la parte a crédito; cantidad devuelta ≤ cantidad vendida; saldo del documento por cobrar = importe − aplicaciones; saldo del anticipo = importe − aplicaciones − devoluciones; saldo por pagar del documento = total − devuelto − pagado − anticipos − saldo a favor − crédito vigente, nunca negativo; efectivo esperado y diferencia del corte, por forma de pago, según SPEC-POS-001 §5.1.

## 7. TAL

| Entidad | Atributos clave | Relaciones | Unicidad de negocio |
|---|---|---|---|
| Cita | cliente, unidad, motivo, momento, estado (agendada, cumplida, cancelada, no presentada) | → tercero, → unidad | — |
| Orden | tipo (cliente, garantía, interna), estado, cliente, unidad, motivo de ingreso, fecha prometida, orden original, complementario pendiente, sin aceptación | → tercero, → unidad, → orden | folio |
| Evento de orden | acción, estado anterior y nuevo, usuario, momento, nota | → orden | — |
| Recepción | lectura de uso, nivel de combustible, condiciones, observaciones, quien recibe, archivo de aceptación | → orden (uno a uno) | orden |
| Hallazgo | descripción, gravedad, clase (necesario, recomendación), estado (abierto, presupuestado, atendido, pendiente) | → orden | — |
| Presupuesto | número de versión, vigente hasta, estado (borrador, enviado, vigente, reemplazado, vencido), totales, es complementario | → orden | orden + versión |
| Línea de orden | concepto, tipo (mano de obra, refacción, servicio de tercero, concepto), descripción, técnico, precio, descuento, **cantidad presupuestada, autorizada, consumida, cobrada**, estado (propuesta, autorizada, rechazada, realizada, cancelada), tiempo estimado, hallazgo | → orden, → concepto | — |
| Autorización del cliente | resultado (total, parcial, rechazo), quien autoriza, medio, momento, archivo de evidencia, quien registra | → presupuesto | — |
| Línea de autorización | decisión (autorizada, rechazada) | → autorización, → línea de orden | autorización + línea |
| Técnico | usuario, especialidades, activo | → usuario | usuario por sucursal |
| Bahía | código, tipos de unidad que admite, activa | → sucursal | código por sucursal |
| Asignación | papel (responsable, apoyo), desde, hasta | → orden, → técnico, → bahía opcional, → actividad opcional | — |
| Actividad | descripción, técnico, inicio, fin, estado (pendiente, en curso, pausada, terminada, cancelada), observaciones | → orden, → línea de orden opcional | — |
| Entrega de refacción | sentido (entrega, devolución), cantidad, técnico, almacenista, identificador del movimiento de inventario | → línea de orden | movimiento de inventario |
| Control de calidad | resultado (pasa, no pasa), quien revisa, observaciones | → orden | — |
| Entrega de la unidad | lectura de uso de salida, quien recibe, archivo de aceptación, autorización de entrega con saldo, momento | → orden (uno a uno) | orden |
| Garantía | tipo (mano de obra, refacción), vigente hasta por fecha, vigente hasta por uso, condiciones | → línea de orden | línea |
| Consumo no cobrado | clasificación (garantía, cortesía, cargo interno), motivo, cantidad | → línea de orden | — |

Restricciones lógicas: autorizada ≤ presupuestada; consumida ≤ autorizada (BR-TAL-008); cobrada ≤ consumida para refacciones; consumida = suma de entregas − suma de devoluciones; una orden tiene como máximo un documento de venta principal (BR-TAL-012).

## 8. Relaciones entre módulos

| Desde | Hacia | Tipo | Con llave foránea |
|---|---|---|---|
| Cualquier tabla | `core_empresa`, `core_sucursal`, `core_usuario` | Obligatoria | Sí |
| `ven_`, `com_`, `fin_`, `crm_`, `tal_` | `ter_tercero` | Obligatoria | Sí |
| `fis_receptor` | `ter_tercero` | Obligatoria: uno por empresa y tercero (SPEC-FIS-001 §6.1) | Sí |
| Cualquier módulo | catálogos de `core_` (`core_moneda`, `core_motivo`) | Obligatoria | Sí |
| `inv_`, `ven_`, `com_`, `tal_`, `aut_` | `cat_concepto` | Obligatoria | Sí |
| `tal_orden` | `ter_unidad` | Obligatoria | Sí |
| `aut_unidad_vehiculo` | `ter_unidad` | Obligatoria | Sí |
| `pos_pago` | documento pagado (`ven_documento`, `fin_abono`, `ven_anticipo`) | Genérica | No: tipo e identificador |
| `inv_movimiento`, `inv_reserva` | documento de origen | Genérica | No |
| `ven_documento` | origen (`ven_cotizacion`, `tal_orden`) | Genérica | No |
| `tal_entrega_refaccion` | `inv_movimiento` | Referencia a contrato de un módulo opcional | No: identificador validado en la aplicación |
| `fis_comprobante_documento` | `ven_documento` | Obligatoria | Sí |
| `fin_documento_cobrar` | `ven_documento` | Referencia a módulo del que FIN no depende | No |
| `core_archivo_vinculo`, `crm_interaccion`, `crm_tarea` | entidad relacionada | Genérica | No |

Las referencias sin llave foránea se comprueban con una verificación periódica que reporta huérfanos (ADR-005).

## 9. Historial y versionamiento

| Necesidad | Mecanismo |
|---|---|
| Qué valor tenía un dato de maestra | Bitácora con valores anterior y nuevo |
| Qué precio estaba vigente | Vigencias en `cat_precio`; el documento guarda copia del precio aplicado |
| Qué decía el presupuesto que autorizó el cliente | Versiones de presupuesto con sus líneas |
| Qué se le hizo a una unidad con otro dueño | Historial de propietarios; las órdenes guardan cliente y unidad |
| Qué pasó con una orden | Eventos de la orden |
| Qué catálogo estaba activo | Versión de catálogo en cada aplicación |
