# Catálogo de tablas

Fase 3 — 2026-11-29 — Estado: PROPUESTO. Es la lista de tablas con la responsabilidad que justifica cada una [D-15 §7 (9)]. No es DDL.

- **Nivel**: P = plataforma (compartido), O = organización, E = empresa, S = sucursal.
- **Entrega**: primera entrega en que la tabla se usa. Las tablas de E1 y E2 se crean desde la primera migración de su módulo.
- Prefijo = módulo dueño. Ningún otro módulo escribe en ellas.

## CORE

| Tabla | Responsabilidad | Nivel | Entrega |
|---|---|---|---|
| `core_organizacion` | Quien licencia la plataforma | O | E1 |
| `core_empresa` | Razón social que opera y factura | O | E1 |
| `core_sucursal` | Punto de operación con ciclo de vida | E | E1 |
| `core_usuario` | Persona que inicia sesión | O | E1 |
| `core_rol` | Conjunto de permisos con nombre | E | E1 |
| `core_permiso` | Operaciones que los módulos declaran | P | E1 |
| `core_rol_permiso` | Permisos de un rol, con límite cuando aplica | E | E1 |
| `core_asignacion_rol` | Rol de un usuario con su alcance | O | E1 |
| `core_sesion` | Sesiones y tokens de renovación; historial de accesos | S | E1 |
| `core_autorizacion` | Solicitudes de excepción y su resolución | S | E1 |
| `core_bitacora` | Hechos auditables, solo inserción | S | E1 |
| `core_parametro_definicion` | Parámetros que los módulos declaran | P | E1 |
| `core_parametro_valor` | Valor de un parámetro en un nivel | O/E/S | E1 |
| `core_moneda`, `core_forma_pago`, `core_motivo`, `core_division_territorial` | Catálogos generales | P o E | E1 |
| `core_serie_folio` | Serie y siguiente número por sucursal y tipo de documento | S | E1 |
| `core_modulo` | Módulos instalados y sus dependencias | P | E1 |
| `core_modulo_habilitado` | Habilitación por empresa o sucursal | E/S | E1 |
| `core_archivo` | Metadatos de un archivo guardado | S | E1 |
| `core_archivo_vinculo` | Relación del archivo con una entidad (genérica) | S | E1 |
| `core_aviso` | Avisos a usuarios o roles | S | E2 |
| `core_tarea_ejecucion` | Resultado de cada ejecución de una tarea programada | S | E1 |
| `core_idempotencia` | Clave de idempotencia y resultado guardado | S | E1 |
| `core_licencia` | Licencia de la organización | O | V1 |

## SYN

| Tabla | Responsabilidad | Nivel | Entrega |
|---|---|---|---|
| `syn_dispositivo` | Terminales, tipo y estado | S | E1 |
| `syn_codigo_enrolamiento` | Códigos de un solo uso | S | E1 |
| `syn_bandeja_salida` | Eventos por enviar | S | E1 |
| `syn_bandeja_entrada` | Eventos recibidos y aplicados | S | V1 |
| `syn_revision` | Eventos que no pudieron aplicarse y su resolución | S | V1 |
| `syn_version_recibida` | Versiones de catálogo y configuración activas | S | V1 |
| `syn_estado_sucursal` | Última conexión y pendientes (en el central) | O | V1 |

## TER

| Tabla | Responsabilidad | Nivel | Entrega |
|---|---|---|---|
| `ter_tercero` | Persona o empresa, una sola vez | E | E1 |
| `ter_tercero_rol` | Roles: cliente, proveedor, prospecto | E | E1 |
| `ter_contacto` | Personas de contacto | E | E1 |
| `ter_direccion` | Direcciones por tipo | E | E1 |
| `ter_clasificacion` | Clasificaciones de cliente configurables | E | E1 |
| `ter_condicion_cliente` | Lista de precios, descuento, vigencia, tope, vendedor | E | E1 |
| `ter_condicion_proveedor` | Condiciones de pago, plazo, moneda | E | E1 |
| `ter_tipo_unidad` | Tipos de unidad y su forma de medir el uso | E | E1 |
| `ter_unidad` | Bien del cliente que se atiende | E | E1 |
| `ter_unidad_propietario` | Historial de propietarios de la unidad | E | E1 |
| `ter_fusion` | Registro de fusiones de duplicados | E | V1 |

## CAT

| Tabla | Responsabilidad | Nivel | Entrega |
|---|---|---|---|
| `cat_concepto` | Producto, servicio o concepto comercial | E | E1 |
| `cat_producto_detalle` | Datos propios del producto: presentación, peso, dimensiones | E | E1 |
| `cat_servicio_detalle` | Datos propios del servicio: precio mínimo, duración estimada | E | E1 |
| `cat_codigo` | Códigos de barras y secundarios | E | E1 |
| `cat_categoria` | Jerarquía de categorías | E | E1 |
| `cat_marca` | Marcas comerciales | E | E1 |
| `cat_unidad_medida`, `cat_conversion_unidad` | Unidades y conversiones | E | E1 |
| `cat_impuesto`, `cat_concepto_impuesto` | Impuestos y su aplicación por concepto | E | E1 |
| `cat_lista_precio` | Listas de precios | E | E1 |
| `cat_precio` | Precio por concepto y lista, con vigencia | E | E1 |
| `cat_margen_minimo` | Margen mínimo por concepto o categoría | E | E1 |
| `cat_equivalencia` | Equivalentes y sustitutos con dirección | E | E1 |
| `cat_importacion` | Importaciones realizadas y su resultado | E | E1 |
| `cat_promocion` | Promociones con vigencia | E | V1 |
| `cat_atributo_definicion`, `cat_atributo_valor` | Atributos configurables por categoría | E | V1 |
| `cat_precio_sucursal` | Excepciones de precio por sucursal | S | V2 |

## INV

| Tabla | Responsabilidad | Nivel | Entrega |
|---|---|---|---|
| `inv_almacen` | Almacenes de la sucursal | S | E1 |
| `inv_ubicacion` | Ubicaciones jerárquicas | S | E1 |
| `inv_producto_almacen` | Mínimo, máximo, reorden y ubicación por producto y almacén | S | E1 |
| `inv_movimiento` | Libro de movimientos, solo inserción | S | E1 |
| `inv_saldo` | Existencia, reservado y en tránsito por producto y almacén | S | E1 |
| `inv_costo` | Costo promedio por producto y sucursal (SC-013) | S | E1 |
| `inv_reserva` | Cantidad comprometida para la línea de un documento | S | E1 |
| `inv_ajuste`, `inv_ajuste_linea` | Documento de ajuste o merma | S | E1 |
| `inv_conteo`, `inv_conteo_linea` | Conteo físico y sus diferencias | S | E1 |
| `inv_traspaso`, `inv_traspaso_linea` | Traspaso con estados | S | E1 |
| `inv_negativo_pendiente` | Salidas sin existencia por regularizar | S | E1 |
| `inv_verificacion` | Resultado de la comparación diaria de saldos | S | E1 |
| `inv_existencia_red` | Último resumen conocido de otras sucursales | S | V1 |

## COM

| Tabla | Responsabilidad | Nivel | Entrega |
|---|---|---|---|
| `com_producto_proveedor` | Código y costo por proveedor | E | E1 |
| `com_costo_historial` | Historial de costo de compra por proveedor | E | E1 |
| `com_compra`, `com_compra_linea` | Compra directa | S | E1 |
| `com_recepcion`, `com_recepcion_linea` | Lo recibido contra una compra | S | E1 |
| `com_devolucion`, `com_devolucion_linea` | Devolución a proveedor | S | E1 |
| `com_requisicion`, `com_requisicion_linea` | Solicitudes de compra | S | V1 |
| `com_cotizacion_proveedor`, `com_cotizacion_proveedor_linea` | Cotizaciones recibidas | E | V1 |
| `com_orden`, `com_orden_linea` | Orden de compra con autorización | S | V1 |
| `com_costo_adicional` | Fletes y otros costos de una compra | S | V1 |

## VEN

| Tabla | Responsabilidad | Nivel | Entrega |
|---|---|---|---|
| `ven_cotizacion`, `ven_cotizacion_linea` | Cotización con vigencia | S | E1 |
| `ven_cotizacion_linea_impuesto`, `ven_cotizacion_linea_autorizacion` | Impuestos y excepciones autorizadas de cada línea de cotización (SC-015) | S | E1 |
| `ven_documento` | Documento de venta confirmado | S | E1 |
| `ven_documento_linea` | Líneas con copia de datos y descuento aplicado | S | E1 |
| `ven_documento_linea_impuesto` | Impuestos de cada línea, con su copia (SC-015) | S | E1 |
| `ven_documento_linea_autorizacion` | Excepciones autorizadas de cada línea, hasta tres (SC-015) | S | E1 |
| `ven_cancelacion` | Cancelación de un documento | S | E1 |
| `ven_devolucion`, `ven_devolucion_linea` | Devoluciones por folio | S | E1 |
| `ven_devolucion_linea_impuesto` | Reparto de impuestos de lo devuelto, para la nota de crédito (SC-016) | S | E1 |
| `ven_regla_descuento` | Descuentos por producto, categoría, volumen | E | E1 |
| `ven_anticipo` | Dinero recibido antes de la venta | S | E2 |
| `ven_anticipo_aplicacion` | Aplicación o devolución del anticipo | S | E2 |
| `ven_pedido`, `ven_pedido_linea` | Pedidos de cliente | S | V1 |
| `ven_apartado`, `ven_apartado_linea` | Apartados con vigencia | S | V1 |

## POS

| Tabla | Responsabilidad | Nivel | Entrega |
|---|---|---|---|
| `pos_caja` | Cajas de la sucursal | S | E1 |
| `pos_turno` | Turno de un usuario en una caja | S | E1 |
| `pos_pago` | Pago recibido o devuelto, por forma de pago | S | E1 |
| `pos_movimiento_caja` | Entradas, salidas y retiros de efectivo | S | E1 |
| `pos_corte` | Arqueos y cortes: conteo declarado, esperado y diferencia | S | E1 |
| `pos_corte_forma` | Declarado, esperado y diferencia de cada forma de pago (SC-015) | S | E1 |
| `pos_venta_espera` | Ventas en espera, sin efecto | S | E1 |

## FIN

| Tabla | Responsabilidad | Nivel | Entrega |
|---|---|---|---|
| `fin_linea_credito` | Límite y plazo por cliente | E | E1 |
| `fin_documento_cobrar` | Adeudo por venta a crédito | S | E1 |
| `fin_abono`, `fin_abono_aplicacion` | Abonos y su aplicación | S | E1 |
| `fin_saldo_favor` | Saldos a favor de clientes | E | E1 |
| `fin_saldo_favor_aplicacion` | Uso de un saldo a favor y su reversa (SC-016) | E | E1 |
| `fin_documento_pagar` | Adeudo con proveedor | S | V1 |
| `fin_pago_proveedor`, `fin_pago_proveedor_aplicacion` | Pagos y su aplicación | S | V1 |
| `fin_cuenta`, `fin_movimiento_cuenta` | Tesorería | E | V1 |
| `fin_gestion_cobranza` | Gestiones y compromisos | E | V1 |

## CRM

| Tabla | Responsabilidad | Nivel | Entrega |
|---|---|---|---|
| `crm_interaccion` | Lo que se habló con un tercero | E | E1 |
| `crm_tarea` | Pendiente con responsable y fecha | E | E1 |
| `crm_etapa`, `crm_oportunidad` | Embudo y oportunidades | E | V1 |
| `crm_segmento` | Criterios de agrupación guardados | E | V1 |
| `crm_comunicacion` | Mensajes por canales externos | E | V2 |

## REP

| Tabla | Responsabilidad | Nivel | Entrega |
|---|---|---|---|
| `rep_exportacion` | Reportes pesados generados en segundo plano | S | E1 |

Los reportes leen de las consultas que cada módulo publica; REP no copia datos en E1 ni E2.

## FIS

| Tabla | Responsabilidad | Nivel | Entrega |
|---|---|---|---|
| `fis_emisor` | Datos fiscales del emisor y referencia a sus secretos | E | E1 |
| `fis_receptor` | Datos fiscales del tercero para CFDI | E | E1 |
| `fis_clave_concepto` | Claves fiscales por concepto o categoría | E | E1 |
| `fis_comprobante` | Comprobante emitido y su estado | S | E1 |
| `fis_comprobante_documento` | Documentos de venta que ampara un comprobante | S | E1 |
| `fis_comprobante_relacion` | Relación entre comprobantes (sustitución, egreso) | S | E1 |
| `fis_cola` | Solicitudes de timbrado y cancelación pendientes | S | E1 |
| `fis_bitacora` | Cada intento ante el PAC | S | E1 |

## AUT

| Tabla | Responsabilidad | Nivel | Entrega |
|---|---|---|---|
| `aut_marca_vehiculo`, `aut_modelo_vehiculo` | Taxonomía | P o E | E1 |
| `aut_configuracion` | Combinación de modelo, año y motor | P o E | E1 |
| `aut_tipo_parte` | Categorías, grupos y tipos de parte | P o E | E1 |
| `aut_parte_referencia` | Parte original de referencia | P o E | E1 |
| `aut_aplicacion` | Qué parte aplica a qué configuración, con posición y lado | P o E | E1 |
| `aut_vinculo_concepto` | Relación entre concepto comercial y parte de referencia | E | E1 |
| `aut_numero_alterno` | Números de parte alternos, normalizados | E | E1 |
| `aut_referencia_cruzada` | Equivalencias entre números y sustituciones | P o E | E1 |
| `aut_regla_normalizacion` | Reglas por marca | P | E1 |
| `aut_sinonimo` | Sinónimos del giro para la búsqueda | P o E | E1 |
| `aut_version_catalogo` | Versiones importadas y la activa | P o E | E1 |
| `aut_unidad_vehiculo` | Datos de vehículo de una unidad (misma llave que `ter_unidad`) | E | E1 |

## TAL

| Tabla | Responsabilidad | Nivel | Entrega |
|---|---|---|---|
| `tal_cita` | Cita agendada | S | E2 |
| `tal_orden` | Orden de servicio y su estado | S | E2 |
| `tal_orden_evento` | Bitácora de la orden: cada cambio de estado y acción | S | E2 |
| `tal_recepcion` | Ficha de ingreso | S | E2 |
| `tal_lista_verificacion`, `tal_lista_verificacion_punto` | Plantillas por tipo de unidad y por momento (ingreso, calidad) | E | E2 |
| `tal_verificacion_respuesta` | Respuestas de una orden a una lista | S | E2 |
| `tal_pertenencia` | Pertenencias y daños registrados | S | E2 |
| `tal_hallazgo` | Hallazgos de inspección y diagnóstico | S | E2 |
| `tal_presupuesto` | Versión del presupuesto | S | E2 |
| `tal_orden_linea` | Concepto de la orden con sus cuatro cantidades y su estado | S | E2 |
| `tal_presupuesto_linea` | Qué líneas y con qué valores formaban cada versión | S | E2 |
| `tal_autorizacion`, `tal_autorizacion_linea` | Evidencia de lo que el cliente autorizó o rechazó | S | E2 |
| `tal_tecnico` | Técnicos y especialidades | S | E2 |
| `tal_bahia` | Espacios de trabajo | S | E2 |
| `tal_asignacion` | Técnico y bahía de una orden o actividad | S | E2 |
| `tal_actividad` | Trabajo ejecutado, con tiempos | S | E2 |
| `tal_entrega_refaccion` | Entrega al técnico o devolución, con el movimiento generado | S | E2 |
| `tal_control_calidad` | Revisión y resultado | S | E2 |
| `tal_entrega` | Entrega de la unidad | S | E2 |
| `tal_garantia` | Garantía otorgada por línea | S | E2 |
| `tal_consumo_no_cobrado` | Clasificación de lo consumido y no cobrado | S | E2 |
| `tal_reclamacion` | Reclamaciones de garantía | S | V1 |
| `tal_servicio_externo` | Trabajos enviados a terceros | S | V1 |
| `tal_plan_preventivo` | Próximo servicio por unidad | E | V1 |
| `tal_comision` | Comisiones calculadas | S | V1 |

## Resumen

| Módulo | Tablas E1 + E2 | Tablas posteriores |
|---|---|---|
| CORE | 25 | 1 |
| SYN | 3 | 4 |
| TER | 10 | 1 |
| CAT | 15 | 4 |
| INV | 14 | 1 |
| COM | 8 | 7 |
| VEN | 15 | 4 |
| POS | 7 | 0 |
| FIN | 6 | 6 |
| CRM | 2 | 4 |
| REP | 1 | 0 |
| FIS | 8 | 0 |
| AUT | 13 | 0 |
| TAL | 23 | 4 |
| **Total** | **150** | **36** |
