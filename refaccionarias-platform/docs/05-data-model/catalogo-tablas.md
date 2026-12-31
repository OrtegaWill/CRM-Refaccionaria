# Catálogo de tablas

Fase 3 — 2026-11-29; puesto al día contra el código el 2026-12-04 (IT-194) — Estado: PROPUESTO. Es la lista de tablas con la responsabilidad que justifica cada una [D-15 §7 (9)]. No es DDL.

- **Nivel**: P = plataforma (compartido), O = organización, E = empresa, S = sucursal.
- **Entrega**: primera entrega en que la tabla se usa. Las tablas de E1 y E2 se crean desde la primera migración de su módulo.
- **Estado**: `construida` si una migración de `database/migrations/` crea la tabla (se indica cuál); `planeado` si todavía no existe en el código (parte de CRM, TAL, el central y lo posterior a E1). El código manda sobre la columna Entrega.
- Prefijo = módulo dueño. Ningún otro módulo escribe en ellas.

## CORE

| Tabla | Responsabilidad | Nivel | Entrega | Estado |
|---|---|---|---|---|
| `core_organizacion` | Quien licencia la plataforma | O | E1 | construida (`core/0001`; `core/0020`, `core/0022`) |
| `core_empresa` | Razón social que opera y factura | O | E1 | construida (`core/0001`) |
| `core_sucursal` | Punto de operación con ciclo de vida | E | E1 | construida (`core/0001`; `core/0021`) |
| `core_adopcion` | Marca de la sucursal adoptada en el central: organización, empresa, sucursal, resumen de la ficha, fecha y usuario; una por organización y por sucursal; solo inserción (SPEC-SYN-002 §8.6; IT-727c, SC-041) | E | V1 | construida (`core/0031`) |
| `core_instalacion_marca` | Marca de la instalación: tipo y catálogos (global, sin empresa; DEC-258) | P | E1 | construida (`core/0023`) |
| `core_usuario` | Persona que inicia sesión | O | E1 | construida (`core/0002`) |
| `core_invitacion` | Invitación de un solo uso al portal: correo, organización, tipo (`operador`), resumen del código, vencimiento (central; IT-586) | O | V1 | construida (`core/0024`) |
| `core_acceso_portal` | Credencial del portal: correo, contraseña derivada con clave adicional, estado (central; SPEC-SYN-003 §5) | O | V1 | construida (`core/0024`) |
| `core_segundo_factor` | Segundo factor del portal: TOTP con secreto cifrado fuera de la base y último paso usado (central) | O | V1 | construida (`core/0024`) |
| `core_codigo_recuperacion` | Resumen de cada código de recuperación de un solo uso (central) | O | V1 | construida (`core/0024`) |
| `core_sesion_portal` | Sesión del portal: resumen del identificador y de la marca, vencimientos, segundo factor (central) | O | V1 | construida (`core/0024`) |
| `core_intento_de_acceso` | Intentos de acceso al portal, aceptados o rechazados; solo inserción; base de los límites (central) | P | V1 | construida (`core/0024`) |
| `core_rol` | Conjunto de permisos con nombre | E | E1 | construida (`core/0002`) |
| `core_permiso` | Operaciones que los módulos declaran | P | E1 | construida (`core/0003`) |
| `core_rol_permiso` | Permisos de un rol, con límite cuando aplica | E | E1 | construida (`core/0003`) |
| `core_asignacion_rol` | Rol de un usuario con su alcance | O | E1 | construida (`core/0002`) |
| `core_sesion` | Sesiones y tokens de renovación; historial de accesos | S | E1 | construida (`core/0002`) |
| `core_autorizacion` | Solicitudes de excepción y su resolución | S | E1 | construida (`core/0005`) |
| `core_bitacora` | Hechos auditables, solo inserción | S | E1 | construida (`core/0005`) |
| `core_parametro_definicion` | Parámetros que los módulos declaran | P | E1 | construida (`core/0005`) |
| `core_parametro_valor` | Valor de un parámetro en un nivel | O/E/S | E1 | construida (`core/0005`) |
| `core_moneda`, `core_forma_pago`, `core_motivo`, `core_division_territorial` | Catálogos generales | P o E | E1 | construida (`core/0005`) |
| `core_serie_folio` | Serie y siguiente número por sucursal y tipo de documento. V2: marca `emergencia` y prefijo propio por tipo (SPEC-SYN-005 §4, DV2-05 = A; prefijo pendiente de dato; SC-036) | S | E1 | construida (`core/0005`) |
| `core_modulo` | Módulos instalados y sus dependencias | P | E1 | construida (`core/0005`) |
| `core_modulo_habilitado` | Habilitación por empresa o sucursal | E/S | E1 | construida (`core/0005`) |
| `core_archivo` | Metadatos de un archivo guardado | E (se ve según la entidad, DEC-212; `sucursal_id` = sucursal que lo subió) | E1 | construida (`core/0005`) |
| `core_archivo_vinculo` | Relación del archivo con una entidad (genérica) | E (igual que `core_archivo`) | E1 | construida (`core/0005`) |
| `core_aviso` | Avisos a usuarios o a un rol (`destino_rol_id` con FK a `core_rol`; SPEC-CORE-003, T-02; SC-035) | S | V1 | construida (`core/0017`) |
| `core_aviso_lectura` | Lectura de un aviso por persona; solo inserción (SPEC-CORE-003; SC-035) | S | V1 | construida (`core/0017`) |
| `core_credencial_central` | Credencial de emergencia propia del usuario, en el central (SPEC-SYN-005 §4; ADR-015 punto 6, DV2-06 = B): una por usuario, sucursal de alta, solo el resumen derivado (regla del portal), estado (`activa`, `baja`) | S | V2 | construida (`core/0027`, IT-609) |
| `core_sesion_emergencia` | Sesión de emergencia en el central: resumen del token, usuario, PC, sucursal, emergencia, 10 h de vigencia y cierre (SPEC-SYN-005 §9; IT-609) | S | V2 | construida (`core/0027`, IT-609) |
| `core_tarea_ejecucion` | Resultado de cada ejecución de una tarea programada | S | E1 | construida (`core/0005`) |
| `core_idempotencia` | Clave de idempotencia y resultado guardado | S | E1 | construida (`core/0005`) |
| `core_licencia` | Licencia de la organización: archivo firmado completo, número, estado (`activa`, `sustituida`, `revocada`), recibida por, instalada por; los derechos se leen del archivo (SPEC-SYN-004 §5.4) | O | V1 | construida (`core/0025`, IT-599) |
| `core_licencia_tiempo` | Tiempo de la licencia por organización: hora confiable, mayor hora vista, días operados, contador monotónico y reloj dudoso (SPEC-SYN-004 §9.3) | O | V1 | construida (`core/0025`, IT-599) |

## SYN

| Tabla | Responsabilidad | Nivel | Entrega | Estado |
|---|---|---|---|---|
| `syn_dispositivo` | Terminales, tipo y estado | S | E1 | construida (`syn/0001`) |
| `syn_bandeja_salida` | Eventos por enviar | S | E1 | construida (`syn/0002`) |
| `syn_bandeja_entrada` | Eventos recibidos y aplicados (en el central): llave `id`, única sucursal-época-secuencia, resumen SHA-256 del sobre normalizado por MySQL | S | V1 | construida (`syn/0012`) |
| `syn_revision` | Operaciones detenidas en el central (`enEspera`, `enRevision`, `cerrada`): motivo, referencia, intentos, resolución, quién, cuándo y nota; una por sucursal y operación | S | V1 | construida (`syn/0013`) |
| `syn_revision_clave` | Documentos o registros que toca cada operación detenida (`IAplicadorDeEvento.Claves`): la posterior con una clave común espera detrás | S | V1 | construida (`syn/0013`) |
| `syn_linea_base` | Línea base «adoptar»: corte, partes, totales de la sucursal por módulo, estado (`preparada`, `abierta`, `aceptada`, `rechazada`, `abandonada`) y diferencias; a lo más una `preparada` o `abierta` por sucursal | S | V1 | construida (`syn/0014`) |
| `syn_linea_base_parte` | Partes de la línea base con su resumen SHA-256 y contenido (se vacía al aceptar) | S | V1 | construida (`syn/0014`) |
| `syn_conciliacion` | Conciliación de un día local cerrado por módulo: totales de la sucursal y del central, diferencia, estado (`cuadra`, `alerta`, `repetir`) | S | V1 | construida (`syn/0014`) |
| `syn_salto_folios` | Salto de folios de una restauración, propuesto por `aplicar-recuperacion` y firmado antes de hacerse (`pendiente`, `firmado`, `usado`, `sustituido`); una abierta por sucursal | S | V1 | construida (`syn/0031`) |
| `syn_version_recibida` | Versiones de catálogo y configuración activas | S | V1 | planeado |
| `syn_estado_sucursal` | Última conexión y pendientes (en el central): recibido, aplicado y purgable hasta, latido, desfase del reloj y su marca, última alerta | O | V1 | construida (`syn/0012`) |
| `syn_cambio` | Flujo de cambios hacia una sucursal (en el central): cursor consecutivo por sucursal destino, tipo, versión y cuerpo; inmutable (SPEC-SYN-002 §8.8; IT-584) | S | V1 | construida (`syn/0017`) |
| `syn_cambio_contador` | Último cursor de cambios por sucursal destino (fila bloqueada, nunca `MAX + 1`) | S | V1 | construida (`syn/0017`) |
| `syn_orden` | Órdenes del portal a una sucursal (en el central; lista cerrada §10): tipo, cuerpo, quién la pidió, vence, estado (`pendiente`, `ejecutada`, `rechazada`, `vencida`) y detalle | S | V1 | construida (`syn/0017`) |
| `syn_orden_recibida` | Órdenes recibidas en el latido (en la sucursal): estado de su ejecución, detalle e `informada` (el central ya tiene el resultado) | S | V1 | construida (`syn/0017`) |
| `syn_emergencia` | Emergencia de una sucursal (en el central; SPEC-SYN-005 §4): estado (`emergencia`, `conciliando`, `cerrada`), época propia por sucursal (1, 2, …), motivo, quién y cuándo la abrió, último latido visto, la orden `suspenderVenta` y el cierre | S | V2 | construida (`syn/0018`, IT-597) |
| `syn_emergencia_local` | Venta suspendida por la emergencia del central (en la sucursal): emergencia, época, estado (`ventaSuspendida`), orden y quién la pidió; una activa por sucursal | S | V2 | construida (`syn/0018`, IT-597) |
| `syn_emergencia` | Emergencia de una sucursal: estado, época, quién la abrió y resultado de la verificación; vive en el central (SPEC-SYN-005 §4; ADR-015; SC-036) | S | V2 | planeado |
| `syn_emergencia_paso` | Los cinco pasos de cierre y conciliación de una emergencia; en el central (SPEC-SYN-005 §4; SC-036) | S | V2 | planeado |
| `syn_emergencia_local` | Estado de la emergencia en la sucursal (venta suspendida, aplicando, aplicada); una fila activa a la vez (SPEC-SYN-005 §4; SC-036) | S | V2 | planeado |
| `syn_tipo_dispositivo` | Tipos de PC (dato de referencia de la plataforma) | P | E1 | construida (`syn/0001`) |
| `syn_tipo_dispositivo_modulo` | Módulos que admite cada tipo de PC (`*` = todos) | P | E1 | construida (`syn/0001`) |
| `syn_codigo_activacion` | Código de activación de un solo uso (solo su resumen), con vencimiento | S | E1 | construida (`syn/0001`) |
| `syn_intento_activacion` | Intentos fallidos de activar, por origen y por código, para el límite de intentos; los antiguos se purgan | S | E1 | construida (`syn/0001`, `syn/0009`) |
| `syn_desafio` | Desafío de un solo uso de la prueba de posesión (solo su resumen) | S | E1 | construida (`syn/0001`) |
| `syn_bandeja_contador` | Consecutivo por sucursal de la bandeja de salida, sin huecos | S | E1 | construida (`syn/0002`; `epoca` en `syn/0011`) |
| `syn_enlace` | Enlace de la sucursal con el central: URL, identificador, huella de la clave propia, época, cursores y estado; una fila vigente; `pcs_reenviadas_en` marca el reenvío único de las PCs (IT-647) | S | V1 | construida (`syn/0011`, `syn/0020`) |
| `syn_sucursal_enlace` | En el central: enlace de cada sucursal, clave pública, época y estado (`porEnlazar`, `activo`, `suspendido`, `revocado`) | O | V1 | construida (`syn/0011`) |
| `syn_codigo_enlace` | En el central: código de enlace de un solo uso (solo su resumen), modo `adoptar`/`nueva`, vence a los 15 min | O | V1 | construida (`syn/0011`) |
| `syn_intento_enlace` | En el central: intentos fallidos de alta por origen y por código; los antiguos se purgan | O | V1 | construida (`syn/0011`) |
| `syn_desafio_enlace` | En el central: desafío de un solo uso del enlace (solo su resumen) | O | V1 | construida (`syn/0011`) |
| `syn_token_enlace` | En el central: token de vida corta del enlace (solo su resumen y la huella de la clave que lo obtuvo) | O | V1 | construida (`syn/0011`) |

## TER

| Tabla | Responsabilidad | Nivel | Entrega | Estado |
|---|---|---|---|---|
| `ter_tercero` | Persona o empresa, una sola vez | E | E1 | construida (`ter/0001`) |
| `ter_tercero_rol` | Roles: cliente, proveedor, prospecto | E | E1 | construida (`ter/0001`) |
| `ter_contacto` | Personas de contacto (`ter/0003` agrega `telefono_clave` y `telefono_alterno_clave`, solo dígitos, generadas) | E | E1 | construida (`ter/0001`) |
| `ter_importacion` | Carga masiva de terceros: archivo, huella, conteos, errores y avance; `simulada`, `aplicada`, `procesando`, `fallida` | S | E1 | construida (`ter/0002`) |
| `ter_direccion` | Direcciones por tipo | E | E1 | construida (`ter/0001`) |
| `ter_clasificacion` | Clasificaciones de cliente configurables | E | E1 | construida (`ter/0001`) |
| `ter_condicion_cliente` | Lista de precios, descuento, vigencia, tope, vendedor y `exige_unidad` (`ter/0004`, IT-598) | E | E1 | construida (`ter/0001`) |
| `ter_condicion_proveedor` | Condiciones de pago, plazo, moneda | E | E1 | construida (`ter/0001`) |
| `ter_tipo_unidad` | Tipos de unidad y su forma de medir el uso | E | E1 | construida (`ter/0001`) |
| `ter_unidad` | Bien del cliente que se atiende | E | E1 | construida (`ter/0001`) |
| `ter_unidad_propietario` | Historial de propietarios de la unidad | E | E1 | construida (`ter/0001`) |
| `ter_fusion` | Registro de fusiones de duplicados. El evento `ter.tercero.fusionado` tampoco tiene código | E | V1 | planeado |

## CAT

| Tabla | Responsabilidad | Nivel | Entrega | Estado |
|---|---|---|---|---|
| `cat_concepto` | Producto, servicio o concepto comercial | E | E1 | construida (`cat/0001`) |
| `cat_producto_detalle` | Datos propios del producto: presentación, peso, dimensiones | E | E1 | construida (`cat/0001`) |
| `cat_servicio_detalle` | Datos propios del servicio: precio mínimo, duración estimada | E | E1 | construida (`cat/0001`) |
| `cat_codigo` | Códigos de barras y secundarios | E | E1 | construida (`cat/0001`) |
| `cat_categoria` | Jerarquía de categorías | E | E1 | construida (`cat/0001`) |
| `cat_marca` | Marcas comerciales | E | E1 | construida (`cat/0001`) |
| `cat_unidad_medida`, `cat_conversion_unidad` | Unidades y conversiones | E | E1 | construida (`cat/0001`) |
| `cat_impuesto`, `cat_concepto_impuesto` | Impuestos y su aplicación por concepto | E | E1 | construida (`cat/0001`) |
| `cat_lista_precio` | Listas de precios | E | E1 | construida (`cat/0001`) |
| `cat_precio` | Precio por concepto y lista, con vigencia | E | E1 | construida (`cat/0001`) |
| `cat_margen_minimo` | Margen mínimo por concepto o categoría | E | E1 | construida (`cat/0001`) |
| `cat_equivalencia` | Equivalentes y sustitutos con dirección | E | E1 | construida (`cat/0001`) |
| `cat_importacion` | Importaciones realizadas y su resultado | E | E1 | construida (`cat/0001`) |
| `cat_promocion` | Promociones con vigencia | E | V1 | planeado |
| `cat_atributo_definicion`, `cat_atributo_valor` | Atributos configurables por categoría | E | V1 | planeado |
| `cat_precio_sucursal` | Excepciones de precio por sucursal; las posee la sucursal y viajan por evento (SPEC-CAT-002 §4, DV2-10; SC-036) | S | V2 | construida (`cat/0006`, IT-596) |
| `cat_politica_precio_sucursal` | Límites de variación del precio de sucursal por lista y categoría; del central, por versión (SPEC-CAT-002 §4, DV2-11; SC-036) | E | V2 | construida (`cat/0006`, IT-596) |

## INV

| Tabla | Responsabilidad | Nivel | Entrega | Estado |
|---|---|---|---|---|
| `inv_almacen` | Almacenes de la sucursal | S | E1 | construida (`inv/0001`) |
| `inv_ubicacion` | Ubicaciones jerárquicas | S | E1 | construida (`inv/0001`) |
| `inv_producto_almacen` | Mínimo, máximo, reorden y ubicación por producto y almacén | S | E1 | construida (`inv/0001`) |
| `inv_movimiento` | Libro de movimientos, solo inserción | S | E1 | construida (`inv/0001`) |
| `inv_saldo` | Existencia, reservado y en tránsito por producto y almacén | S | E1 | construida (`inv/0001`) |
| `inv_costo` | Costo promedio por producto y sucursal (SC-013) | S | E1 | construida (`inv/0001`) |
| `inv_reserva` | Cantidad comprometida para la línea de un documento | S | E1 | construida (`inv/0001`) |
| `inv_ajuste`, `inv_ajuste_linea` | Documento de ajuste o merma | S | E1 | construida (`inv/0002`) |
| `inv_conteo`, `inv_conteo_linea` | Conteo físico y sus diferencias | S | E1 | construida (`inv/0002`) |
| `inv_traspaso`, `inv_traspaso_linea` | Traspaso con estados; gana destino de sucursal en `inv/0006` | S | E1 | construida (`inv/0002`, `inv/0006`) |
| `inv_negativo_pendiente` | Salidas sin existencia por regularizar | S | E1 | construida (`inv/0001`) |
| `inv_verificacion` | Resultado de la comparación diaria de saldos | S | E1 | construida (`inv/0001`) |
| `inv_existencia_red` | Último resumen conocido de otras sucursales, con su fecha; sin costos (SPEC-INV-003 §4) | S | V1 | construida (`inv/0006`) |
| `inv_existencia_publicada` | Lo último que esta sucursal publicó de cada concepto, para publicar solo lo que cambió (interna; IT-452, D-T04) | S | V1 | construida (`inv/0006`) |
| `inv_solicitud_red`, `inv_solicitud_red_linea` | Solicitud que el destino hace a otra sucursal (SPEC-INV-003 §4) | S | V1 | construida (`inv/0006`) |
| `inv_solicitud_red_recibida`, `inv_solicitud_red_recibida_linea` | Copia de solo lectura de la solicitud de traspaso vista desde la sucursal de origen (SPEC-INV-003 §4, D-T03; SC-035) | S | V1 | construida (`inv/0006`) |
| `inv_traspaso_entrante`, `inv_traspaso_entrante_linea` | Copia de solo lectura, en el destino, del traspaso que llegó por evento, con el costo de envío (SPEC-INV-003 §4) | S | V1 | construida (`inv/0006`) |
| `inv_recepcion_red`, `inv_recepcion_red_linea` | Cada recepción del destino (SPEC-INV-003 §4) | S | V1 | construida (`inv/0006`) |

## COM

| Tabla | Responsabilidad | Nivel | Entrega | Estado |
|---|---|---|---|---|
| `com_producto_proveedor` | Código y costo por proveedor | E | E1 | construida (`com/0001`) |
| `com_costo_historial` | Historial de costo de compra por proveedor | E | E1 | construida (`com/0001`) |
| `com_compra`, `com_compra_linea` | Compra directa | S | E1 | construida (`com/0001`) |
| `com_recepcion`, `com_recepcion_linea` | Lo recibido contra una compra | S | E1 | construida (`com/0001`) |
| `com_devolucion`, `com_devolucion_linea` | Devolución a proveedor | S | E1 | construida (`com/0001`) |
| `com_requisicion`, `com_requisicion_linea` | Solicitudes de compra | S | V1 | construida (`com/0003`, IT-395) |
| `com_cotizacion_proveedor`, `com_cotizacion_proveedor_linea` | Cotizaciones recibidas | E | V1 | construida (`com/0004`, IT-400) |
| `com_orden`, `com_orden_linea` | Orden de compra con autorización | S | V1 | construida (`com/0005`, IT-404; agrega `com_compra.orden_id`) |
| `com_documento_proveedor`, `com_documento_proveedor_origen` | Factura o nota de crédito del proveedor y las recepciones o devoluciones que cubre; una vigente por folio (SPEC-COM-002 §5.4; BR-COM-003 por verificar como justificación) | S | V1 | construida (`com/0006`, IT-408) |
| `com_costo_adicional` | Fletes y otros costos de una compra | S | V1 | planeado |

## VEN

| Tabla | Responsabilidad | Nivel | Entrega | Estado |
|---|---|---|---|---|
| `ven_cotizacion`, `ven_cotizacion_linea` | Cotización con vigencia. La cotización guarda el contexto de la búsqueda, opaco para VEN: `contexto_tipo`, `contexto_id` y `contexto_texto`, las tres nulas o las tres con valor (`ven/0013`, SPEC-VEN-002 §14, IT-201). Unidad del cliente: `unidad_id` y su copia `unidad_identificador`, `unidad_descripcion` (nulas sin unidad y en las anteriores; `ven/0017`, SPEC-VEN-004, IT-608). La línea guarda `precio_origen` (`empresa`, `sucursal` o nulo; `ven/0016`, SPEC-CAT-002, IT-603) | S | E1 | construida (`ven/0002`) |
| `ven_cotizacion_linea_impuesto`, `ven_cotizacion_linea_autorizacion` | Impuestos y excepciones autorizadas de cada línea de cotización (SC-015) | S | E1 | construida (`ven/0002`) |
| `ven_documento` | Documento de venta confirmado. Índice del historial del cliente `(empresa_id, sucursal_id, cliente_id, creado_en, id, vendedor_id)` (`ven/0012`, IT-173). Unidad del cliente y su copia: `unidad_id`, `unidad_identificador`, `unidad_descripcion` (`ven/0015`, IT-598) | S | E1 | construida (`ven/0001`) |
| `ven_documento_linea` | Líneas con copia de datos y descuento aplicado; `precio_origen` (`empresa`, `sucursal` o nulo) dice de dónde salió el precio de lista (`ven/0016`, SPEC-CAT-002, IT-603) | S | E1 | construida (`ven/0001`) |
| `ven_documento_linea_impuesto` | Impuestos de cada línea, con su copia (SC-015) | S | E1 | construida (`ven/0001`) |
| `ven_documento_linea_autorizacion` | Excepciones autorizadas de cada línea, hasta tres (SC-015) | S | E1 | construida (`ven/0001`) |
| `ven_cancelacion` | Cancelación de un documento | S | E1 | construida (`ven/0003`) |
| `ven_devolucion`, `ven_devolucion_linea` | Devoluciones por folio | S | E1 | construida (`ven/0003`) |
| `ven_devolucion_linea_impuesto` | Reparto de impuestos de lo devuelto, para la nota de crédito (SC-016) | S | E1 | construida (`ven/0003`) |
| `ven_regla_descuento` | Descuentos por producto, categoría, volumen | E | E1 | construida (`ven/0001`) |
| `ven_anticipo` | Dinero recibido antes de la venta | S | E1 | construida (`ven/0009`) |
| `ven_anticipo_aplicacion` | Aplicación o devolución del anticipo; solo inserción | S | E1 | construida (`ven/0009`) |
| `ven_pedido`, `ven_pedido_linea` | Pedidos de cliente | S | V1 | planeado |
| `ven_apartado`, `ven_apartado_linea` | Apartados con vigencia | S | V1 | planeado |
| `ven_documento_pago_aplicado` | Rastro de lo que ya se aplicó o revirtió por `pagoId`; hace idempotente el cambio de saldo | S | E1 | construida (`ven/0001`) |

## POS

| Tabla | Responsabilidad | Nivel | Entrega | Estado |
|---|---|---|---|---|
| `pos_caja` | Cajas de la sucursal | S | E1 | construida (`pos/0001`) |
| `pos_turno` | Turno de un usuario en una caja | S | E1 | construida (`pos/0001`) |
| `pos_pago` | Pago recibido o devuelto, por forma de pago | S | E1 | construida (`pos/0001`) |
| `pos_movimiento_caja` | Entradas, salidas y retiros de efectivo | S | E1 | construida (`pos/0001`) |
| `pos_corte` | Arqueos y cortes: conteo declarado, esperado y diferencia | S | E1 | construida (`pos/0001`) |
| `pos_corte_forma` | Declarado, esperado y diferencia de cada forma de pago (SC-015) | S | E1 | construida (`pos/0001`) |
| `pos_venta_espera` | Ventas en espera, sin efecto | S | E1 | construida (`pos/0001`) |
| `pos_abono_cobrado` | Copia del abono cobrado por caja para su comprobante (POS no lee tablas de FIN) | S | E1 | construida (`pos/0003`) |
| `pos_corte_intento` | Rastro de cada declaración de corte que terminó en 428; solo inserción | S | E1 | construida (`pos/0001`) |
| `pos_anticipo_cobrado` | Copia del anticipo cobrado por caja; solo inserción | S | E1 | construida (`pos/0006`) |

## FIN

| Tabla | Responsabilidad | Nivel | Entrega | Estado |
|---|---|---|---|---|
| `fin_linea_credito` | Límite y plazo por cliente | E | E1 | construida (`fin/0001`) |
| `fin_documento_cobrar` | Adeudo por venta a crédito | S | E1 | construida (`fin/0001`) |
| `fin_abono`, `fin_abono_aplicacion` | Abonos y su aplicación; con el descuento por liquidación (`fin/0011`) | S | E1 | construida (`fin/0001`) |
| `fin_saldo_favor` | Saldos a favor de clientes | E | E1 | construida (`fin/0001`) |
| `fin_saldo_favor_aplicacion` | Uso de un saldo a favor y su reversa (SC-016) | E | E1 | construida (`fin/0001`) |
| `fin_documento_pagar` | Adeudo con proveedor | S | V1 | construida (`fin/0008`, IT-394) |
| `fin_proveedor_candado` | Candado por proveedor para serializar su saldo (empresa, tercero) | E | V1 | construida (`fin/0008`) |
| `fin_saldo_favor_proveedor`, `fin_saldo_favor_proveedor_aplicacion` | Saldo a favor del proveedor y su aplicación o reversa a documentos por pagar (BR-FIN-004) | S | V1 | construida (`fin/0008`; reversa en `fin/0010`, IT-407) |
| `fin_pago_proveedor`, `fin_pago_proveedor_aplicacion` | Pagos y su aplicación (la aplicación se crea en `fin/0008`) | S | V1 | construida (`fin/0009`, IT-401; aplicación `fin/0008`) |
| `fin_devolucion_de_abono` | Importe devuelto de un abono por origen; una fila por (empresa, origen_tipo, origen_id) | S | V1 | construida (`fin/0006`) |
| `fin_cuenta`, `fin_movimiento_cuenta` | Tesorería | E | V1 | planeado |
| `fin_gestion_cobranza` | Gestiones y compromisos | E | V1 | planeado |
| `fin_saldo_inicial_carga`, `fin_saldo_inicial_partida` | Carga de saldos iniciales de cartera y sus partidas | S | E1 | construida (`fin/0003`, `fin/0004`) |
| `fin_saldo_inicial_reversa_operacion` | Operación de cada reversa de saldos iniciales, para que confirme una sola vez | S | E1 | construida (`fin/0005`) |
| `fin_cliente_candado` | Candado único por cliente: toda operación sobre su dinero lo toma primero (orden de bloqueos) | E | E1 | construida (`fin/0002`) |
| `fin_verificacion` | Verificación diaria de saldos contra su libro; detecta y reporta, nunca corrige | E | E1 | construida (`fin/0001`) |

## CRM

| Tabla | Responsabilidad | Nivel | Entrega | Estado |
|---|---|---|---|---|
| `crm_interaccion` | Lo que se habló con un tercero | E | E1 | construida (`crm/0001`) |
| `crm_tarea` | Pendiente con responsable y fecha | E | E1 | construida (`crm/0001`) |
| `crm_etapa`, `crm_oportunidad`, `crm_oportunidad_historial` | Embudo, oportunidades y su historial de etapas | E | V1 | construida (`crm/0003`, IT-417) |
| `crm_prospecto_dato` | Origen, interés y calificación del prospecto, y cuándo se convirtió (el prospecto es un tercero con rol `prospecto`) | E | V1 | construida (`crm/0004`, IT-425) |
| `crm_segmento` | Criterios de agrupación guardados (JSON objeto; nombre único por empresa) | E | V1 | construida (`crm/0005`, IT-437) |
| `crm_comunicacion` | Mensajes por canales externos | E | V2 | planeado |

## REP

| Tabla | Responsabilidad | Nivel | Entrega | Estado |
|---|---|---|---|---|
| `rep_exportacion` | Reportes pesados generados en segundo plano | S | E1 | construida (`rep/0002`) |
| `rep_exportacion_cupo` | Una fila por persona que ha pedido una exportación; se bloquea al encolar para respetar el tope en curso | E | E1 | construida (`rep/0002`) |

Los reportes leen de las consultas que cada módulo publica; REP no copia datos en E1 ni E2.

## FIS

| Tabla | Responsabilidad | Nivel | Entrega | Estado |
|---|---|---|---|---|
| `fis_emisor` | Datos fiscales del emisor | E | E1 | construida (`fis/0001`) |
| `fis_sucursal` | Datos fiscales de cada sucursal | S | E1 | construida (`fis/0001`) |
| `fis_certificado` | Certificado de sello digital y su llave cifrada | E | E1 | construida (`fis/0001`) |
| `fis_credencial` | Credenciales cifradas del proveedor de timbrado | E | E1 | construida (`fis/0001`) |
| `fis_receptor` | Datos fiscales del tercero para CFDI | E | E1 | construida (`fis/0001`) |
| `fis_clave_concepto` | Claves fiscales por concepto o categoría | E | E1 | construida (`fis/0001`) |
| `fis_unidad`, `fis_impuesto`, `fis_forma_pago` | Correspondencias de unidades, impuestos y formas de pago con las claves fiscales | E | E1 | construida (`fis/0001`) |
| `fis_catalogo_version`, `fis_catalogo_valor` | Versiones cargadas de los catálogos del SAT y sus valores | P | E1 | construida (`fis/0001`) |
| `fis_comprobante` | Comprobante emitido y su estado; `reintento_de_id` liga el egreso que vuelve a emitir uno fallido (`fis/0006`, DEC-195) | S | E1 | construida (`fis/0002`) |
| `fis_comprobante_concepto`, `fis_comprobante_impuesto` | Conceptos del comprobante y sus impuestos | S | E1 | construida (`fis/0002`) |
| `fis_comprobante_documento` | Documentos de venta que ampara un comprobante | S | E1 | construida (`fis/0002`) |
| `fis_comprobante_relacion` | Relación entre comprobantes (sustitución, egreso) | S | E1 | construida (`fis/0002`) |
| `fis_comprobante_xml` | Bytes exactos de cada XML: sellado, timbrado, acuses y lo no reconocido | S | E1 | construida (`fis/0002`) |
| `fis_cola` | Solicitudes de timbrado y cancelación pendientes | S | E1 | construida (`fis/0002`) |
| `fis_bitacora` | Cada intento ante el PAC; solo inserción | S | E1 | construida (`fis/0002`) |

## AUT

| Tabla | Responsabilidad | Nivel | Entrega | Estado |
|---|---|---|---|---|
| `aut_marca_vehiculo`, `aut_modelo_vehiculo` | Taxonomía | P o E | E1 | construida (`aut/0001`) |
| `aut_configuracion` | Combinación de modelo, año y motor | P o E | E1 | construida (`aut/0001`) |
| `aut_tipo_parte` | Categorías, grupos y tipos de parte | P o E | E1 | construida (`aut/0001`) |
| `aut_parte_referencia` | Parte original de referencia | P o E | E1 | construida (`aut/0001`) |
| `aut_aplicacion` | Qué parte aplica a qué configuración, con posición y lado | P o E | E1 | construida (`aut/0001`) |
| `aut_vinculo_concepto` | Relación entre concepto comercial y parte de referencia | E | E1 | construida (`aut/0001`) |
| `aut_numero_alterno` | Números de parte alternos, normalizados | E | E1 | construida (`aut/0001`) |
| `aut_referencia_cruzada` | Equivalencias entre números y sustituciones | P o E | E1 | construida (`aut/0001`) |
| `aut_regla_normalizacion` | Reglas por marca | P | E1 | construida (`aut/0001`) |
| `aut_sinonimo` | Sinónimos del giro para la búsqueda | P o E | E1 | construida (`aut/0001`) |
| `aut_version_catalogo` | Versiones importadas y la activa | P o E | E1 | construida (`aut/0001`) |
| `aut_unidad_vehiculo` | Datos de vehículo de una unidad (misma llave que `ter_unidad`) | E | E1 | construida (`aut/0001`) |
| `aut_cerrojo` | Cerrojo por empresa para las reglas que miran varias filas a la vez (por ejemplo, ciclos de sustitución) | E | E1 | construida (`aut/0001`) |
| `aut_version_error` | Errores por fila de una carga de catálogo | E | E1 | construida (`aut/0001`) |
| `aut_version_marca` | Lo que una versión hizo a cada aplicación o referencia cruzada, para descartarla sin borrado físico | E | E1 | construida (`aut/0001`) |
| `aut_version_pendiente` | Lo no versionado de un paquete (vínculos, alternos, sinónimos, nombres, tipo de parte y descripción) que se aplica al activar (DEC-213) | E | E1 | construida (`aut/0003`) |

## TAL

El módulo existe desde IT-388 (OC-06): `tal/0001` crea las diez tablas de recepción, orden y listas; las demás siguen planeadas y las crean las iteraciones de SPEC-TAL-002 a 004. Tablas puestas al día con SPEC-TAL-001 a 004 (SC-024); columnas en esas especificaciones y llaves en `modelo-fisico.md` §11.

| Tabla | Responsabilidad | Nivel | Entrega | Estado |
|---|---|---|---|---|
| `tal_cita` | Cita agendada | S | E2 | construida (`tal/0001`) |
| `tal_orden` | Orden de servicio y su estado | S | E2 | construida (`tal/0001`) |
| `tal_orden_evento` | Bitácora de la orden: cada cambio de estado y acción | S | E2 | construida (`tal/0001`) |
| `tal_recepcion` | Ficha de ingreso | S | E2 | construida (`tal/0001`) |
| `tal_recepcion_campo` | Campos obligatorios al recibir, por tipo de unidad | E | E2 | construida (`tal/0001`) |
| `tal_recepcion_borrador` | Captura de recepción a medias, por usuario; no consume folio ni viaja | S | E2 | construida (`tal/0001`) |
| `tal_lista_verificacion`, `tal_lista_verificacion_punto` | Plantillas por tipo de unidad y por momento (ingreso, calidad) | E | E2 | construida (`tal/0001`) |
| `tal_verificacion_respuesta` | Respuestas de una orden a una lista | S | E2 | construida (`tal/0001`) |
| `tal_pertenencia` | Pertenencias y daños registrados | S | E2 | construida (`tal/0001`) |
| `tal_hallazgo` | Hallazgos de inspección y diagnóstico | S | E2 | planeado |
| `tal_presupuesto` | Versión del presupuesto | S | E2 | planeado |
| `tal_orden_linea` | Concepto de la orden con sus cuatro cantidades y su estado; `precio_origen` (`empresa`, `sucursal` o nulo) dice de dónde salió el precio de lista (`tal/0011`, SPEC-CAT-002, IT-619) | S | E2 | planeado |
| `tal_presupuesto_linea` | Qué líneas y con qué valores formaban cada versión, con el `precio_origen` de la línea al enviarla (`tal/0011`, IT-619) | S | E2 | planeado |
| `tal_presupuesto_linea_impuesto`, `tal_presupuesto_linea_autorizacion` | Impuestos y autorizaciones internas de la copia enviada | S | E2 | planeado |
| `tal_autorizacion`, `tal_autorizacion_linea` | Evidencia de lo que el cliente autorizó o rechazó | S | E2 | planeado |
| `tal_tecnico` | Técnicos y especialidades | S | E2 | construida (`tal/0002`, IT-399) |
| `tal_bahia` | Espacios de trabajo | S | E2 | construida (`tal/0002`, IT-399) |
| `tal_asignacion` | Técnico y bahía de una orden o actividad | S | E2 | construida (`tal/0002`, IT-399) |
| `tal_actividad` | Trabajo ejecutado, con tiempos | S | E2 | planeado |
| `tal_entrega_refaccion` | Entrega al técnico o devolución, con el movimiento generado | S | E2 | planeado |
| `tal_linea_surtido` | Solicitud de surtido de una línea | S | E2 | planeado |
| `tal_sustitucion`, `tal_sustitucion_impuesto` | Sustitución de una refacción y su copia firme de impuestos | S | E2 | planeado |
| `tal_actividad_tramo` | Tramos de tiempo de una actividad | S | E2 | planeado |
| `tal_control_calidad` | Revisión y resultado | S | E2 | planeado |
| `tal_control_calidad_prueba` | Pruebas de cada ronda de calidad | S | E2 | planeado |
| `tal_cierre`, `tal_cierre_linea` | Cierre técnico, su documento comercial y lo cobrado por línea | S | E2 | planeado |
| `tal_entrega` | Entrega de la unidad | S | E2 | planeado |
| `tal_garantia` | Garantía otorgada por línea | S | E2 | planeado |
| `tal_consumo_no_cobrado` | Clasificación de lo consumido y no cobrado | S | E2 | planeado |
| `tal_reclamacion` | Reclamaciones de garantía | S | V1 | planeado |
| `tal_servicio_externo` | Trabajos enviados a terceros | S | V1 | planeado |
| `tal_plan_preventivo` | Próximo servicio por unidad | E | V1 | planeado |
| `tal_comision` | Comisiones calculadas | S | V1 | planeado |

## Resumen

> Nota 2026-12-08: las filas de COM, FIN, CRM, TER y TAL de arriba se pusieron al día contra `database/migrations/` (main `565c0327`), pero los conteos de la tabla siguiente son los del 2026-12-04 y están **por recalcular**: no se rehicieron en esta pasada.

Conteo hecho contra `database/migrations/**/*.sql` (2026-12-04; CORE puesto al día en IT-418 con `core_aviso` y `core_aviso_lectura`, `main` en `8b1f40a3`). «Construidas» son las tablas que crea alguna migración; «planeadas» son las del catálogo que ninguna migración crea todavía (parte de CRM, TAL y el central, entre otras). No se cuentan las tablas `{modulo}_migracion` que crea el ejecutor de migraciones. Una tabla del catálogo que el código reemplazó con otro nombre (`syn_codigo_enrolamiento` → `syn_codigo_activacion`) ya no se lista. SC-036 suma a «planeadas», sin recontar contra las migraciones, siete tablas: `core_aviso_lectura`, `core_credencial_central`, `syn_emergencia`, `syn_emergencia_paso`, `syn_emergencia_local`, `cat_politica_precio_sucursal` e `inv_solicitud_red_recibida`.

| Módulo | Tablas construidas | Tablas planeadas |
|---|---|---|
| CORE | 26 | 2 |
| SYN | 8 | 7 |
| TER | 10 | 1 |
| CAT | 15 | 5 |
| INV | 15 | 2 |
| COM | 8 | 7 |
| VEN | 16 | 4 |
| POS | 10 | 0 |
| FIN | 8 | 6 |
| CRM | 2 | 4 |
| REP | 2 | 0 |
| FIS | 19 | 0 |
| AUT | 16 | 0 |
| TAL | 0 | 38 |
| **Total** | **155** | **76** |
