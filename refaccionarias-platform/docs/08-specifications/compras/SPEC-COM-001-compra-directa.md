# SPEC-COM-001 — Compra directa, recepción y devolución a proveedor

| | |
|---|---|
| Módulo | COM |
| Entrega | E1 |
| Estado | **Aprobada** el 2026-12-02 por el dueño del producto (DEC-133) |
| Depende de | SPEC-TER-001, SPEC-CAT-001, SPEC-INV-001 |
| Decisiones | DEC-048 |

## 1. Objetivo

Que entre al inventario lo que realmente llegó, a su costo, con referencia al proveedor y a su documento.

## 2. Alcance

Incluye: Productos por proveedor; compra directa; recepción total o parcial con diferencias; devolución a proveedor; historial de costo por proveedor.

No incluye: Requisiciones, cotizaciones de proveedor, órdenes con autorización, costos adicionales, compra centralizada y dirigida, cuentas por pagar (V1), margen sugerido e importación de listas de proveedor (FR-COM-010; V1, DEC-194, SC-017).

## 3. Requisitos, reglas e historias

| Tipo | Identificadores |
|---|---|
| Requisitos | FR-COM-001 a 004; 010 en E1 solo el historial de costo (margen sugerido e importación de listas: V1, DEC-194) |
| Reglas | BR-COM-002, 003, 005; BR-INV-003, 008 |
| Historias | US-COM-001 a 003 |
| Casos de uso | UC-COM-01, 02 |
| Criterios de aceptación | AC-COM-01; AC-INV-09; CP-COM-50, 51 |

## 4. Entidades y modelo de datos

`com_producto_proveedor`, `com_costo_historial`, `com_compra`, `com_compra_linea`, `com_recepcion`, `com_recepcion_linea`, `com_devolucion`, `com_devolucion_linea`. Responsabilidad de cada tabla en `05-data-model/catalogo-tablas.md`; convenciones en `05-data-model/modelo-fisico.md`.

## 5. Contratos de API

Convenciones en `04-architecture/catalogo-api.md` §1.

| Operación | Ruta | Permiso |
|---|---|---|
| Productos por proveedor | `GET`, `POST`, `PUT /com/productos-proveedor` | `com.compra.registrar` |
| Compras | `POST`, `GET`, `PUT /com/compras`; `POST /{id}/cancelar` | `com.compra.registrar` |
| Recepciones | `POST`, `GET /com/compras/{id}/recepciones` | `com.recepcion.registrar` |
| Devoluciones | `POST`, `GET /com/devoluciones` | `com.devolucion.registrar` |

### 5.1 Contrato detallado (coordinador, DEC-076 A; contrato primero)

Lo fija el coordinador para que la interfaz y el servidor se construyan en paralelo. No cambia el alcance ni las reglas de §6 a §9. Lo que el servidor descubra que no cuadra se reporta como precisión y no se inventa. Reutiliza sin repetir SPEC-INV-001 §5.1 y sus «Precisiones del contrato» (DEC-129): el contrato en proceso de INV, la idempotencia por origen, el costo promedio y la existencia negativa; y SPEC-VEN-001 §6.1 (identificadores de la terminal y autorizaciones). El diccionario de datos no detalla ninguna tabla de COM: los objetos (producto por proveedor, compra, recepción, devolución, historial de costo) se proponen aquí a partir de FR-COM-001 a 004 y 010 y se confirman al escribir el modelo físico. Las dudas están numeradas al final (T = técnica, N = de negocio).

**Convenciones comunes**
- **Listas:** `{ datos, pagina, tamano, total }`, con tamaño máximo 200. **`PUT`:** exige `version` (409 `core.version_obsoleta`); las acciones (`/cancelar`, `/cerrar`) también.
- **Idempotencia (regla dura 11):** toda escritura acepta `Idempotency-Key` (1 a 64 caracteres) con las reglas de SPEC-CORE-002 §5.1 y la advertencia de VEN-001 §6.1: se guarda el primer 2xx o 4xx definitivo y no el 428; una clave nueva por cada intento con cuerpo distinto. Además, la terminal genera `compraId`, `recepcionId`, `devolucionId` y un identificador por línea (UUID versión 7), que la base impide repetir: un reintento con otra clave y el mismo contenido devuelve lo guardado; con otro contenido responde 409 con el registro existente (`com.compra.ya_registrada`, `com.recepcion.ya_registrada`, `com.devolucion.ya_registrada`).
- **Cantidades, costos e importes:** cantidades y costos unitarios con cuatro decimales (`modelo-fisico.md` §2; prevalece sobre «dos decimales» para costos de INV-001 §5.1, SC-013); importes de línea y de documento con dos. Moneda en campo aparte (MXN en E1, DEC-116). Enumerados en camelCase; fechas ISO 8601 con zona, fijadas por el servidor.
- **Aislamiento (regla dura 4):** compras, recepciones y devoluciones son de una empresa y una sucursal que salen de la sesión; ninguna ruta ni cuerpo las acepta. Un recurso de otra sucursal o empresa responde 404 `core.no_existe`. Los productos por proveedor son de la empresa.
- **Sin edición ni borrado:** una recepción y una devolución confirmadas no se editan ni se borran: `PUT`, `PATCH` y `DELETE` responden 405 `core.ruta.metodo_no_permitido` (BR-CORE-005). Se corrigen con una recepción correctiva (abajo). Una compra solo se edita mientras está `registrada` y sin recepciones.
- **Costo (§9):** `costoUnitario`, `importe` y todo valor de costo solo se devuelven a quien tiene `cat.costo.consultar`; sin él los campos se omiten (no vienen en `null`). **Escribir un costo exige el mismo permiso:** capturar una compra sin él es 403 `core.permiso.denegado`. El almacenista recibe contra una compra sin ver costos.
- **Bitácora (BR-CORE-003):** alta y cambio de compras y de productos por proveedor, cada recepción (con quién y cuánto), toda autorización de recibir de más, cada corrección y cada devolución, sin secretos.
- **Errores comunes:** 400 `core.peticion_mal_formada`; 401; 403 `core.permiso.denegado` y `core.modulo.deshabilitado`; 404 `core.no_existe`; 409 `core.version_obsoleta`; 422 `core.datos_invalidos` con `detalle: [ { campo, mensaje } ]`; 422 `core.autorizacion.no_valida`; 428 `requiere-autorizacion`. Los datos extra de un error (`lineas`, `disponible`) van al nivel del error, no dentro de `detalle`.
- **Núcleo sin giro (regla dura 2):** nada de este contrato es automotriz, de taller ni fiscal. Los códigos de producto son los del catálogo; el código del proveedor es texto libre. **No se capturan datos fiscales de la compra** (la deducibilidad y el CFDI de proveedor no están en el alcance).
- **Dependencias (regla dura 3):** COM llama a INV por contrato en proceso y a TER para validar al proveedor; INV nunca consulta a COM y COM nunca lee tablas de INV. FIN es opcional: no hay cuentas por pagar en E1.

**Orden de bloqueo.** Es el de INV-001 y VEN-003 §5.1: 1) la fila de la compra (`FOR UPDATE`); 2) INV: `inv_costo` y luego `inv_saldo`, por identificador; 3) el folio; 4) inserciones, historial de costo, bitácora y eventos. **Dos recepciones de la misma compra, o una recepción y una devolución, se serializan en la compra**; la segunda recalcula lo pendiente ya con el bloqueo. Una recepción y una venta de la misma pieza se serializan en INV.

**Productos por proveedor** (`com.compra.registrar`; FR-COM-001)
- **Objeto:** `{ id, proveedorId, proveedor: { id, nombre }, conceptoId, codigo, nombre, codigoProveedor, esPrincipal, activo, ultimoCosto*, version }`. `codigo` y `nombre` son los del concepto de CAT, en la misma consulta. `ultimoCosto` es el de la última recepción de ese proveedor **en la sucursal de la sesión** (con `cat.costo.consultar`; C-04, DEC-213); sin recepciones en ella se omite. Una recepción corregida a cero no cuenta (ver «Precisión: último costo y recepciones corregidas a cero», H-19, DEC-224).
- **Rutas:** `GET /com/productos-proveedor?proveedorId&conceptoId&q&activo&pagina&tamano`, `GET /{id}`, `POST` `{ proveedorId, conceptoId, codigoProveedor?, esPrincipal? }` (201 con `Location`) y `PUT /{id}` `{ codigoProveedor?, esPrincipal?, activo?, version }`. Se desactiva con `activo: false`; no se borra.
- **Reglas:** el proveedor debe tener rol de proveedor y estar activo (TER); el concepto es un producto activo que maneja existencias; una sola fila por `(proveedorId, conceptoId)` y un `codigoProveedor` único por proveedor. **Un solo proveedor principal por concepto:** marcar uno como principal desmarca al anterior en la misma transacción (los demás son alternos).
- **Errores:** 422 `com.proveedor.no_valido` (sin rol, inactivo o de otra empresa); 422 `com.producto_proveedor.repetido`; 422 `com.producto_proveedor.codigo_repetido`; 422 `BR-CAT-005` (el concepto no maneja existencias); 422 `com.concepto.inactivo`.

**Compra** (`com.compra.registrar`; FR-COM-002)
- **Objeto (`Compra`):** `{ id, folio, estado: "registrada"|"parcial"|"recibida"|"cerrada"|"cancelada", proveedor: { id, nombre }, documentoProveedor, fechaDocumento?, almacenId?, observaciones, moneda, lineas: [ { id, conceptoId, codigo, nombre, unidad: { clave, nombre }, cantidad, recibida, danada, pendiente, costoUnitario*, importe*, productoProveedorId? } ], importeTotal*, version, creadoPor: { id, nombre }, creadoEn }`. `recibida`, `danada` y `pendiente` salen de las recepciones; **el estado se deriva**: `registrada` sin recepciones; `parcial` con alguna y pendiente; `recibida` con pendiente cero en todas las líneas; `cerrada` y `cancelada` por acción.
- **`POST /com/compras`** (201 con `Location` y folio de la serie `com.compra`). **Cuerpo:** `{ compraId, proveedorId, documentoProveedor, fechaDocumento?, almacenId?, observaciones?, lineas: [ { lineaId, conceptoId, cantidad, costoUnitario, productoProveedorId? } ], recepcionInmediata? }`. `recepcionInmediata` es el cuerpo de una recepción (abajo); si viene, **la compra y su recepción se registran en una sola transacción** (para quien captura al llegar la mercancía, §12.1: sin orden previa). El importe de cada línea es `redondear2(cantidad × costoUnitario)` y el total, la suma de las líneas.
- **Validaciones:** proveedor con rol y activo, y **no bloqueado para compras** (BR-TER-002, el bloqueo es de TER): 422 `com.proveedor.no_valido` o `com.proveedor.bloqueado`; **`documentoProveedor` único por proveedor** entre las compras no canceladas: 422 `com.compra.documento_repetido` con `{ compraId, folio }` al nivel del error; conceptos activos que manejen existencias (un servicio o gasto no entra en E1: 422 `BR-CAT-005`); cantidad mayor que cero; costo de cero en adelante (422 `core.datos_invalidos`); `lineaId` repetido; al menos una línea (422 `com.compra.sin_lineas`). El producto que no está en el catálogo se da de alta antes con `cat.producto.administrar` (§8); no se crea desde esta ruta.
- **`GET /com/compras?folio&proveedorId&estado&documentoProveedor&conceptoId&pendientesDeRecibir&desde&hasta&pagina&tamano`** y **`GET /com/compras/{id}`**. `pendientesDeRecibir=true` lista las compras `registrada` o `parcial` con piezas pendientes, de la más antigua a la más reciente (FR-COM-009 por mínimos y máximos es de INV).
- **`PUT /com/compras/{id}`** `{ proveedorId?, documentoProveedor?, fechaDocumento?, almacenId?, observaciones?, lineas?, version }`: solo con la compra `registrada` y **sin recepciones**; con alguna, 422 `com.compra.con_recepciones`. Reemplaza las líneas completas. (El catálogo de API dice `PUT (borrador)`; en E1 no hay estado borrador, duda T7.) (IT-241) Al crear, o al cambiar a un almacén distinto del guardado, uno inexistente, de otra sucursal o inactivo da 422 `com.almacen.no_valido`; un identificador de línea repetido da 422 `core.datos_invalidos`.
- **`POST /com/compras/{id}/cancelar`** `{ motivo, version }`: solo sin recepciones (§8); con alguna, 422 `com.compra.con_recepciones`. La compra queda `cancelada` con su folio.
- **`POST /com/compras/{id}/cerrar`** `{ motivo, version }` (duda T4): cierra una compra `parcial` cuyo pendiente ya no va a llegar; queda `cerrada`, con lo recibido intacto y sin generar movimientos. Una compra `cerrada` no admite recepciones.
- **Eventos:** `com.compra.registrada`, `.actualizada`, `.cancelada` y `.cerrada` (cuerpo en «Eventos publicados»; DEC-139).

**Recepción** (`com.recepcion.registrar`; FR-COM-003, BR-COM-002, BR-COM-005; AC-COM-01, AC-INV-09)
- **`POST /com/compras/{id}/recepciones`** responde 201 con `Location: /api/v1/com/recepciones/{id}` y folio de la serie `com.recepcion`. **Cuerpo:** `{ recepcionId, almacenId?, observaciones?, lineas: [ { recepcionLineaId, compraLineaId, cantidadRecibida, cantidadDanada, almacenDanadosId?, autorizacionId? } ] }`. `almacenId` es el destino de lo vendible (si falta, el de la compra, y si tampoco, el único almacén `vendible` activo; si no hay uno solo, 422 `com.almacen.no_definido`).
- **Qué cuenta:** `cantidadRecibida` es lo que llegó **en buen estado**; `cantidadDanada` es lo que llegó dañado. **Contra la compra solo cuenta lo recibido en buen estado**: lo dañado no reduce lo pendiente, para que la reposición del proveedor entre sin autorización (duda N2). `pendiente = max(0, cantidad − Σ recibida)`. Cada línea trae al menos una de las dos cantidades mayor que cero, y la recepción trae al menos una línea (422 `com.recepcion.sin_lineas`).
- **Recibir de más (BR-COM-002):** `exceso = Σ recibida acumulada + cantidadRecibida − cantidad` de la línea. Un exceso mayor que la tolerancia, el parámetro `com.tolerancia_recepcion` (**porcentaje de la cantidad comprada, de la sucursal, sin valor se toma 0**; duda N3), exige autorización (con lo dañado entrando a inventario, ver «Precisión: tope de lo dañado», C-02): 428 con `accion: "com.recepcion.autorizar"`, `documentoTipo: "com.compra_linea"`, `documentoId: compraLineaId`, `valorSolicitado` el exceso total de la línea, `unidad: "cantidad"`, `limiteUsuario` la tolerancia en piezas (0 si no hay), `motivoRequerido: true`. Una autorización por línea, en el orden de las líneas recibidas, un 428 por vez; la terminal reenvía con `autorizacionId` en la línea y la misma `Idempotency-Key`; se consume en la transacción y **vale una sola vez y para su valor exacto** (DEC-125). Quien solicita no se autoriza a sí mismo salvo el parámetro de CORE (BR-CORE-011). Un 428 no guarda nada. Una autorización de otra línea o de otro valor: 422 `core.autorizacion.no_valida`.
- **Orden de evaluación:** 1) permiso y módulo (con INV deshabilitado, 422 `com.inventarios.modulo_no_disponible`: sin INV, COM solo compra servicios y gastos y no hay recepción de existencias, `arquitectura-modular.md` §4); 2) idempotencia y `recepcionId` ya existente (409); 3) la compra: existe, de la sucursal y en `registrada` o `parcial` (422 `com.compra.cancelada`, `com.compra.cerrada` o `com.compra.recibida` si no admite recepción); 4) forma de las líneas y cantidades (422 `core.datos_invalidos`); 5) almacenes: activos, de la sucursal, el de dañados de tipo `noVendible` (404 o 422 `com.almacen.no_valido`); 6) excesos (422 antes que 428); 7) autorizaciones (428); 8) efectos.
- **Efectos en una sola transacción** (la abre COM; INV participa de ella, ADR-005):
  1. Bloquea la compra y recalcula lo pendiente y el exceso.
  2. **INV `RegistrarEntradas`**, una sola llamada para toda la recepción: por cada línea con `cantidadRecibida > 0`, tipo `entrada_compra`, origen `{ tipo: "com.recepcion_linea", documentoId: recepcionId, lineaId: recepcionLineaId }`, `almacenId`, `cantidad`, `costoUnitario` el **de la línea de la compra** (cuatro decimales). INV bloquea `inv_costo` y `inv_saldo` en su orden, **recalcula el costo promedio de la sucursal** y regulariza negativos pendientes (INV-001 §7).
  3. **Costo promedio:** `nuevoPromedio = (existencia × promedio + cantidad × costo) ÷ (existencia + cantidad)`, con la existencia de **todos los almacenes de la sucursal** (SC-013), redondeado a cuatro decimales; si la existencia previa es cero o negativa, el promedio pasa a ser el costo de la entrada. Con varias líneas del mismo concepto en una recepción, cada entrada recalcula en el orden de la lista. **Ejemplo (AC-INV-09):** existencia 10 a 100.0000; recepción de 10 a 120.0000 deja 110.0000; una recepción posterior de 5 a 90.0000 deja `(20 × 110 + 5 × 90) ÷ 25 = 106.0000`. Las ventas anteriores conservan su costo (BR-INV-008).
  4. **Dañados:** con el parámetro `com.danados_destino` (de la sucursal; duda N2): `noVendible` registra otra entrada `entrada_compra` al almacén `almacenDanadosId` (o el parámetro `com.almacen_danados`, o el único almacén `noVendible`), a **ese mismo costo**, con origen `{ tipo: "com.recepcion_linea_danada", documentoId: recepcionId, lineaId: recepcionLineaId }` (otro `origen.tipo`, para no chocar con BR-INV-009: una línea produce como máximo un movimiento por tipo y origen). `soloDiferencia` no mueve existencia: la cantidad queda registrada en la recepción como diferencia. **Sin valor, se toma `soloDiferencia`** (no mezcla piezas dañadas con el costo promedio vendible; duda T3).
  5. Folio de la serie `com.recepcion` (no se consume si la recepción falla, BR-CORE-006).
  6. Inserta `com_recepcion` y `com_recepcion_linea` (con el `movimientoId` de cada entrada y el costo usado); **historial de costo** (`com_costo_historial`: proveedor, concepto, costo, recepción, fecha), una fila por línea recibida; recalcula el estado de la compra y sube su `version`; bitácora y eventos.
- **Responde 201 (`RecepcionRespuesta`):** `{ id, folio, compraId, compraFolio, estadoCompra, almacenId, lineas: [ { recepcionLineaId, compraLineaId, conceptoId, cantidadRecibida, cantidadDanada, recibidaAcumulada, pendiente, exceso, movimientoId, movimientoDanadosId?, costoPromedioResultante*, costoUnitario* } ], creadoPor, creadoEn, version }`. Los asteriscos son de costo.
- **Errores propios:** 409 `com.recepcion.ya_registrada`; 422 `com.compra.cancelada` | `cerrada` | `recibida`; 422 `com.compra.linea_no_es_de_la_compra`; 422 `com.recepcion.sin_lineas`; 422 `com.almacen.no_definido` | `no_valido`; 422 `BR-CAT-005`; 422 `core.datos_invalidos`; 422 `inv.movimiento.origen_con_datos_distintos` (un reenvío del mismo `recepcionLineaId` con otra cantidad); 428 de recibir de más.
- **`GET /com/compras/{id}/recepciones`** y **`GET /com/recepciones/{id}`** (`com.recepcion.registrar`): lo de arriba más `correcciones` y `devoluciones` que la afectan. La recepción **no se edita ni se borra**.
- **Evento:** `com.recepcion.registrada` (cuerpo en «Eventos publicados»), para FIN (por pagar, V1) y TAL (compra dirigida, V1).
- **Error de captura de una recepción** (`POST /com/recepciones/{id}/corregir`; `com.recepcion.registrar` y autorización `com.recepcion.autorizar`; §8): `{ correccionId, motivoId, lineas: [ { recepcionLineaId, cantidadRecibidaCorrecta, cantidadDanadaCorrecta } ], autorizacionId?, version }`. **Solo corrige hacia menos:** lo correcto no puede exceder lo capturado; **para recibir más, una recepción nueva**. Por cada diferencia, COM llama a INV `Compensar` sobre el movimiento original, por la cantidad de la diferencia (compensar por partes lo admite INV), con origen `{ tipo: "com.recepcion_correccion", documentoId: correccionId, lineaId: recepcionLineaId }`; la salida compensatoria va **al costo promedio vigente** (DEC-122 punto 5) y **no cambia el promedio**. Si parte de lo recibido ya se vendió y compensar dejaría la existencia debajo de cero, INV responde `BR-INV-006` y COM lo traduce a 422 `com.recepcion.correccion_sin_existencia` con `disponible` al nivel del error: no hay autorización de negativo en una corrección. Queda una **recepción correctiva** (`com_recepcion` con `tipo: "correccion"` y referencia a la original) y el recibido de la compra baja; el historial de costo conserva la fila original con una marca de corregida. 428 `accion: "com.recepcion.autorizar"`, `documentoTipo: "com.recepcion"`, `valorSolicitado` el total de piezas corregidas, `unidad: "cantidad"`, `limiteUsuario: 0`. 201 con la recepción correctiva. Publica `com.recepcion.corregida` (DEC-139). La corrección tampoco puede dejar la existencia por debajo de lo reservado: ver «Precisión: corrección de recepción que respeta reservas» (D-01, DEC-195).

**Devolución a proveedor** (`com.devolucion.registrar`; FR-COM-004, BR-COM-003; CP-COM-51)
- **`POST /com/devoluciones`** responde 201 con `Location`, folio de la serie `com.devolucion` y `GET /com/devoluciones`, `GET /{id}`. **Cuerpo:** `{ devolucionId, recepcionId, motivoId, observaciones?, lineas: [ { devolucionLineaId, recepcionLineaId, cantidad, almacenId?, origen: "vendible"|"danada" } ], autorizacionId? }`. `motivoId` es del catálogo `motivos` con `tipo: "devolucionProveedor"` (valores pendientes del negocio, duda N5). Por línea, `origen` dice si se devuelve lo recibido en buen estado o lo dañado; `almacenId` por omisión es el almacén de esa entrada.
- **Topes (BR-COM-003):** por línea, `cantidad ≤ recibida (o dañada, según origen) − devuelta acumulada` de esa línea: 422 `BR-COM-003` con `lineas: [ { recepcionLineaId, recibida, devuelta, devolvible } ]`. **No puede exceder la existencia:** INV valida el disponible del almacén; si no alcanza, 422 `com.devolucion.sin_existencia` con `disponible` y la línea al nivel del error. **COM nunca ofrece la autorización de negativo en una devolución:** si INV responde que podría con autorización, COM la traduce al mismo 422. Una recepción de otra sucursal, 404; una recepción `correccion` no se devuelve (se devuelve la original), 422 `com.devolucion.recepcion_no_valida`.
- **Efectos en una sola transacción:** bloquea la compra de la recepción; INV `RegistrarSalidas`, una sola llamada, tipo `salida_devolucion_proveedor`, origen `{ tipo: "com.devolucion_linea", documentoId: devolucionId, lineaId: devolucionLineaId }`; **la salida se toma al costo promedio vigente** (INV-001: toda salida lo hace; la devolución a proveedor no es una compensación de la entrada); folio; inserta `com_devolucion` y sus líneas con `movimientoId`, el costo de la salida y **el costo de la recepción**; bitácora; evento. Una devolución **no cambia el costo promedio** (la salida no lo altera).
- **Saldo a favor informativo (§6.4):** `importeAFavor = Σ cantidad × costo de la línea de la recepción` (el costo de compra, no el promedio), con dos decimales por línea. Es informativo hasta que existan cuentas por pagar (V1): se muestra en la respuesta y en el evento y no genera movimiento financiero. La diferencia entre ese costo y el del movimiento de inventario no se registra en E1 (duda T2).
- **Responde 201:** `{ id, folio, recepcionId, recepcionFolio, compraId, proveedor, lineas: [ { devolucionLineaId, recepcionLineaId, cantidad, movimientoId, costoUnitario*, importeAFavor* } ], importeAFavor*, creadoPor, creadoEn }`.
- **Evento:** `com.devolucion.registrada` (cuerpo en «Eventos publicados»).
- **Errores propios:** 409 `com.devolucion.ya_registrada`; 422 `BR-COM-003`; 422 `com.devolucion.sin_existencia`; 422 `com.devolucion.recepcion_no_valida`; 422 `core.datos_invalidos`; 422 `com.devolucion.sin_lineas`.
- **Reglas de concurrencia:** dos devoluciones de la misma recepción y una venta de las mismas piezas se serializan: la compra y luego INV; la segunda ve lo devuelto y la existencia ya reducidas.

**Historial de costo** (`cat.costo.consultar`; FR-COM-010)
- **`GET /com/costos-historial?proveedorId&conceptoId&desde&hasta&pagina&tamano`** (ruta nueva, duda T5): `{ id, proveedor: { id, nombre }, conceptoId, codigo, nombre, costoUnitario, recepcion: { id, folio, compraId }, fecha, corregido }`, de lo más reciente a lo más antiguo. Se escribe solo en la transacción de una recepción y nunca se edita; una corrección lo marca (`corregido: true`) sin borrarlo.

**Contratos en proceso usados** (COM no ofrece contratos en E1: nadie depende de COM, regla dura 3; INV nunca la consulta)
- `Inventarios.Contratos.IMovimientosPorDocumento`: `RegistrarEntradas`, `RegistrarSalidas`, `Compensar`, `PorOrigen`; `IExistencias.Consultar` (para avisar del disponible antes de una devolución). Las firmas y errores son los de INV-001 §5.1; los tipos de origen que COM pone son `com.recepcion_linea`, `com.recepcion_linea_danada`, `com.recepcion_correccion` y `com.devolucion_linea` (se suman al catálogo de `origen.tipo`, INV-001 T8).
- `Terceros.Contratos.ITerceros`: validar que el proveedor tiene el rol, está activo y no está bloqueado para compras.
- `Core.Contratos.IFolios` (series `com.compra`, `com.recepcion`, `com.devolucion`) e `IAutorizaciones`.

**Eventos publicados** (sobre y reglas comunes en `catalogo-api.md` §7; completados por DEC-139). Todos en la transacción de la operación, que abre COM. INV publica además `inv.movimiento.registrado` por cada movimiento, antes que el de COM.

| Evento | Cuándo se publica | Cuerpo |
|---|---|---|
| `com.compra.registrada` | `POST /com/compras`, al guardar la compra y sus líneas. Con `recepcionInmediata`, va antes de `com.recepcion.registrada`, en la misma transacción y con `estado: "registrada"` | `{ compraId, folio, folioSerie, folioNumero, proveedorId, documentoProveedor, fechaDocumento, almacenId, estado, importeTotal, moneda, observaciones, version, creadoEn, lineas: [ { lineaId, conceptoId, cantidad, costoUnitario, importe, productoProveedorId } ] }` |
| `com.compra.actualizada` | `PUT /com/compras/{id}` (solo sin recepciones) | El mismo cuerpo, con el conjunto **completo** de líneas: sustituye al anterior |
| `com.compra.cancelada` | `POST …/cancelar` | `{ compraId, folio, proveedorId, estado: "cancelada", motivo, version }` |
| `com.compra.cerrada` | `POST …/cerrar` | `{ compraId, folio, proveedorId, estado: "cerrada", motivo, version }` |
| `com.recepcion.registrada` | Al guardar la recepción, el historial de costo y el estado de la compra (paso 6) | `{ recepcionId, folio, folioSerie, folioNumero, tipo: "recepcion", compraId, proveedorId, documentoProveedor, almacenId, observaciones, importeRecibido, creadoEn, lineas: [ LineaDeRecepcion ], compra: { estado, version } }` |
| `com.recepcion.corregida` | `POST /com/recepciones/{id}/corregir`, al guardar la recepción correctiva | `{ recepcionId, folio, folioSerie, folioNumero, tipo: "correccion", recepcionOrigenId, compraId, proveedorId, almacenId, observaciones, motivoId, autorizacionId, creadoEn, lineas: [ LineaDeRecepcion ], costosCorregidos: [ costoHistorialId ], compra: { estado, version } }`. `recepcionId` es el `correccionId` de la terminal. `costosCorregidos` son las filas del historial que quedaron con `corregido` |
| `com.devolucion.registrada` | `POST /com/devoluciones`, al guardar la devolución y sus líneas | `{ devolucionId, folio, folioSerie, folioNumero, recepcionId, compraId, proveedorId, motivoId, importeAFavor, creadoEn, lineas: [ { devolucionLineaId, recepcionLineaId, conceptoId, origen: "vendible"\|"danada", cantidad, almacenId, movimientoId, costoUnitario, costoRecepcion, importeAFavor } ] }` |

- `LineaDeRecepcion`: `{ recepcionLineaId, compraLineaId, conceptoId, cantidadRecibida, cantidadDanada, costoUnitario, movimientoId, movimientoDanadosId, exceso, autorizacionId, costoHistorialId }`, con los valores tal como quedan en la fila. `costoHistorialId` es la fila de `com_costo_historial` que nació con la línea; `null` en una corrección.
- `importeRecibido = Σ redondear2(cantidadRecibida × costoUnitario)`. No incluye lo dañado.
- Los productos por proveedor no tienen evento: son de la empresa (SPEC-SYN-002 §5).

**Datos que el modelo no guarda** (pendientes del coordinador): `observaciones` de la devolución a proveedor; y en la recepción correctiva, el motivo y la autorización (viajan en el evento, pero `com_recepcion` no tiene columnas), **el signo de sus cantidades** y a qué línea de la recepción original corrige cada una (`com_recepcion_linea` solo apunta a la línea de la compra). Recomendación: guardar la diferencia en negativo y agregar `recepcion_linea_origen_id`; si se agrega, va también en `LineaDeRecepcion`.

**Si se pierde la respuesta (cada operación)**
1. **Recepción** (la operación que mete dinero al inventario): mismo cuerpo y misma clave, se devuelve el 201 guardado, con el mismo folio y los mismos `movimientoId`, sin tocar el saldo ni el costo. Sin la clave, la terminal consulta `GET /com/recepciones/{recepcionId}` con el id de su diario local: 200 es que se registró (no reenvía); 404, que no. **Con una clave nueva y el mismo `recepcionId`**, con el mismo contenido devuelve la recepción guardada; con otro contenido, 409 `com.recepcion.ya_registrada` con la recepción. **Con una clave nueva y un `recepcionId` nuevo para lo mismo,** la base no lo detecta por documento: lo que lo frena es la verificación de la terminal contra el diario y el tope de BR-COM-002 (el recibido acumulado excede lo comprado y pide autorización); duda T6.
2. **Compra:** `GET /com/compras/{compraId}`; con `recepcionInmediata`, la compra y su recepción están las dos o ninguna.
3. **Devolución:** `GET /com/devoluciones/{devolucionId}`; 200 significa que la salida ya se hizo; un reenvío con otro identificador sobre las mismas piezas es 422 `BR-COM-003` o `com.devolucion.sin_existencia`, nunca una segunda salida.
4. **Corrección:** `GET /com/recepciones/{id}` (lista `correcciones`); mismo `correccionId` es 409 con el registro.
5. Ninguna operación queda a medias: la recepción, sus entradas, el costo promedio, el historial y el estado de la compra están todos o ninguno.
6. La respuesta guardada por la clave dura lo que fije CORE (24 horas); el 409 por identificador no caduca (VEN-001, T8).

**Permisos y parámetros.** Permisos de COM (los declara el módulo, como en IT-018; de `permisos.md`): `com.compra.registrar`, `com.recepcion.registrar`, `com.devolucion.registrar`, más `cat.costo.consultar` y `cat.producto.administrar` ya existentes. Propuesto, que no está en `permisos.md` (duda T8): `com.recepcion.autorizar` (gerente y administrador). `com.compra.autorizar` es de órdenes por monto (V1, BR-COM-004) y se compara contra importes, no contra piezas. Parámetros propuestos (los códigos no están en el expediente): `com.tolerancia_recepcion`, `com.danados_destino`, `com.almacen_danados`; sin valor sembrado ninguno.

**Pendientes del contrato**
- **T1.** `Compensar` de INV no recibe almacén; no se usa en este contrato salvo para corregir una recepción, que sí regresa al mismo almacén. No se necesita cambio.
- **T2.** La devolución a proveedor sale al costo promedio vigente y el saldo a favor es a costo de compra: la diferencia (ganancia o pérdida por costo) no se registra. Recomendación: aceptarlo en E1, es informativo; FIN (V1) lo trata.
- **T3.** `com.danados_destino: noVendible` hace que la pieza dañada entre al promedio de la sucursal (SC-013, el promedio usa todos los almacenes) y aumente la existencia total, aunque no se venda. Recomendación: `soloDiferencia` por omisión hasta que el negocio decida; si se usa `noVendible`, aceptar el efecto.
- **T4.** Ruta nueva `POST /com/compras/{id}/cerrar`: sin ella una compra `parcial` que el proveedor ya no surte queda pendiente para siempre. Recomendación: agregarla; no mueve inventario.
- **T5.** Rutas y eventos que no están en §5 ni en el catálogo: `GET /com/recepciones/{id}`, `POST /com/recepciones/{id}/corregir`, `POST /com/compras/{id}/cerrar`, `GET /com/costos-historial`, `GET /com/compras/{id}` y el evento de corrección. Recomendación: agregar las rutas al catálogo al cerrar la iteración. Los eventos de cambio, cancelación, cierre y corrección sí existen (DEC-139).
- **T6.** Una recepción repetida por la terminal con un identificador nuevo para las mismas piezas físicas no tiene llave de negocio que lo impida (no hay un identificador natural). Recomendación: confiar en el diario de la terminal y en el tope por compra; en lo demás, la compensación (corrección).
- **T7.** `catalogo-api.md` dice `PUT /com/compras (borrador)` y el estado de la compra de §6 es `registrada`. Recomendación: sin borrador; `PUT` mientras sea `registrada` y sin recepciones.
- **T8.** Autorización de recibir de más y de corregir: no hay permiso en `permisos.md`. Recomendación: `com.recepcion.autorizar`.
- **T9.** Tablas y columnas para el modelo físico: `com_compra` (`folio`, `proveedor_id`, `documento_proveedor`, `fecha_documento`, `almacen_id`, `estado`, `importe_total`, `moneda`, `cerrada_motivo`, `cancelada_motivo`; única por `(sucursal, proveedor, documento_proveedor)` entre las no canceladas); `com_compra_linea` (`concepto_id`, `cantidad`, `costo_unitario`, `importe`); `com_recepcion` (`folio`, `compra_id`, `tipo`: `recepcion` o `correccion`, `recepcion_origen_id`, `almacen_id`); `com_recepcion_linea` (`compra_linea_id`, `cantidad_recibida`, `cantidad_danada`, `costo_unitario`, `movimiento_id`, `movimiento_danados_id`, `exceso`, `autorizacion_id`); `com_devolucion` y `com_devolucion_linea` (`recepcion_linea_id`, `origen`, `cantidad`, `movimiento_id`, `costo_unitario`, `costo_recepcion`); `com_costo_historial` (`proveedor_id`, `concepto_id`, `costo_unitario`, `recepcion_linea_id`, `corregido`); `com_producto_proveedor` (`codigo_proveedor`, `es_principal`, `activo`). Llaves únicas por `(sucursal, recepcion_id)`, `(sucursal, devolucion_id)` y por folio.
- **T10.** El movimiento de entrada guarda el costo con cuatro decimales; el importe de línea con dos. El total de la compra es la suma de los importes de línea, no `Σ cantidad × costo` sin redondear.
- **N1.** ¿El negocio compra con orden previa o registra la compra al llegar la mercancía? (§12.1) Recomendación: el contrato admite las dos (la recepción inmediata en una sola operación); la interfaz arranca con la que el cliente use.
- **N2.** Qué se hace con lo que llega dañado: ¿se lleva a un almacén aparte o solo se anota como diferencia?, y ¿lo dañado cuenta como recibido o sigue pendiente de que el proveedor lo reponga? Recomendación: solo se anota, y sigue pendiente (así la reposición entra sin pedir autorización). Fuente: UC-COM-01 EX2, DEC-127 punto 3, FR-COM-003.
- **N3.** Cuánto más de lo comprado se puede recibir sin pedir permiso (por ejemplo, una pieza más en una caja). Recomendación: ninguna tolerancia hasta que la den; toda pieza de más pide autorización (BR-COM-002).
- **N4.** El costo de la compra: ¿con o sin IVA? ¿puede cambiar al recibir si la factura del proveedor trae otro precio? Recomendación: sin IVA; para cambiarlo, corregir la compra antes de recibir (solo con la compra sin recepciones) y, después, comprar de nuevo la diferencia; no se corrige el costo de lo ya recibido.
- **N5.** Motivos de devolución a proveedor. Recomendación: que los dé el negocio; ninguno se siembra.
- **N6.** ¿Quién puede ver los costos y quién puede recibir? Recomendación: como en `permisos.md`: el almacenista recibe sin ver costos; el comprador captura y ve.
- **N7.** Lo que se devuelve a un proveedor ¿baja de inmediato de la existencia o espera a que el proveedor lo recoja? Recomendación: baja al registrar la devolución; si el proveedor no la acepta, entra de nuevo con una recepción y su motivo.

## 6. Flujos

1. Compra: proveedor, documento del proveedor, líneas con cantidad y costo; estado registrada.
2. Recepción: por línea, cantidad recibida y cantidad dañada; en una transacción: se guarda la recepción, INV registra una entrada por cada línea (origen: línea de recepción) al costo de la compra, se actualiza el historial de costo y el estado de la compra.
3. Lo dañado no entra al almacén vendible: va al almacén no vendible o queda solo como diferencia, según parámetro.
4. Devolución: referida a una recepción; INV registra la salida por devolución a proveedor; queda un saldo a favor informativo hasta que exista cuentas por pagar.

## 7. Validaciones

- Proveedor activo y no bloqueado para compras.
- Documento del proveedor único por proveedor.
- Recibido acumulado no mayor a lo comprado, salvo autorización (BR-COM-002).
- Con `com.danados_destino = noVendible`: buenas más dañadas no mayores a lo pendiente y dañadas acumuladas no mayores a lo comprado, salvo la misma autorización (C-02, DEC-213).
- Devuelto acumulado no mayor a lo recibido ni a la existencia (BR-COM-003).
- Costo no negativo.

## 8. Excepciones y recuperación

- Recepción con error de captura: movimiento compensatorio referenciado y recepción correctiva; nunca edición.
- Producto que no está en el catálogo: alta desde la compra con permiso de catálogo.
- Compra cancelada: solo si no tiene recepciones.

## 9. Seguridad

Costos visibles con `cat.costo.consultar`. Recibir de más requiere autorización de otra persona.

## 10. Pruebas

Integración: recepción total; parcial con pendiente; de más con y sin autorización; dañados; costo promedio tras dos recepciones a distinto costo; devolución limitada; idempotencia de la recepción. Aceptación: AC-COM-01, AC-INV-09.

## 11. Plan técnico

| Elemento | Detalle |
|---|---|
| Entidades | `ProductoProveedor`, `Compra`, `CompraLinea`, `Recepcion`, `RecepcionLinea`, `DevolucionProveedor`, `CostoHistorial` |
| Casos de uso | `RegistrarCompra`, `RecibirCompra`, `DevolverAProveedor`, `CancelarCompra`, `ConsultarPendientesDeRecibir` |
| Contratos usados | `Inventarios.Contratos.IMovimientosPorDocumento`; `Terceros.Contratos.ITerceros`; `Core.Contratos.IFolios`, `IAutorizaciones` |
| Rutas (DEC-067) | grupo `ProductosProveedor`, grupo `Compras`, grupo `Recepciones`, grupo `DevolucionesProveedor` |
| Eventos | `com.compra.registrada`, `.actualizada`, `.cancelada`, `.cerrada`; `com.recepcion.registrada`, `.corregida`; `com.devolucion.registrada` |
| Migraciones | Las ocho tablas; series; permisos; parámetro de tolerancia |
| Interfaz | Captura de compra; recepción contra compra apta para tableta; devolución; pendientes de recibir |
| Orden | 1) productos por proveedor; 2) compra; 3) recepción con INV; 4) historial de costo; 5) devolución |

## 12. Preguntas abiertas

1. ¿El cliente de validación compra con orden previa o registra la compra al llegar la mercancía?
2. Tratamiento de dañados: almacén no vendible o solo diferencia.

## 13. Aprobación

| Aprobador | Fecha | Decisión |
|---|---|---|
| Dueño del producto | 2026-12-02 | Aprobada (DEC-133) |

**Dudas para la aprobación:** al final de SPEC-VEN-003. Las técnicas están resueltas en DEC-132 y SC-016.

**Aprobada (DEC-133, Ortega, 2026-12-02),** con las recomendaciones de negocio. Los datos del cliente siguen pendientes y van como parámetros.

## Precisiones del contrato de compras y crédito (DEC-145, 2026-12-02)

Salen de construir las pantallas (IT-038). **Prevalecen** sobre los contratos detallados de COM-001 y FIN-001.

1. **Recibir de más:** una autorización por recepción, como `autorizacionId` en la raíz, ligada a la huella de las líneas excedidas (igual que DEC-137) y al almacén de destino (ver «Precisión: huella y título de la autorización de recibir de más»).
2. **Motivo** de una corrección de recepción: catálogo `motivos`, tipo `correccionRecepcion`.
3. **Recepción inmediata:** cada línea recibida usa el `lineaId` de la compra nueva como `compraLineaId`.
4. **Identificador repetido:** 409 `com.recepcion.ya_registrada`, `com.compra.ya_registrada` o `com.devolucion.ya_registrada`, con el `id` al nivel del error.
5. **Abono:** el objeto trae `version`, y su reversa la exige. El servidor decide cuánto se aplica, el cambio y el excedente; la caja muestra lo que responde.
6. **Comprobante de abono:** lo da caja, `GET /pos/comprobantes/{abonoId}`, con `tipo: "abono"`.
7. **Antigüedad de saldos** por rangos: fuera de E1. Se muestran días vencidos y saldo vencido.

## Precisión del contrato: sugerencia de compra (FR-COM-009, IT-146)

Contrato del coordinador (DEC-076 A). Desarrolla SPEC-INV-002 §6.4.
- **`GET /com/sugerencia-compra?almacenId&categoriaId&pagina&tamano`** (`com.compra.registrar`), solo lectura: la lista de `IResurtido.Sugerir` de INV, paginada `{ datos, pagina, tamano, total }`.
- **Elemento:** `{ conceptoId, codigo, nombre, almacenId, existencia, disponible, enTransito, minimo, maximo, puntoReorden, cantidadSugerida, pendienteDeRecibir, pendienteSinAlmacen, cantidadAComprar, sinMaximo }`. Sin costos.
- **Pendiente:** por línea, `máximo(0, cantidad − recibida)`, de compras `registrada` o `parcial` de la empresa y la sucursal de la sesión. Se asigna al almacén de la compra y, si es nulo, al único almacén vendible activo. Sin un único vendible va en `pendienteSinAlmacen` (del concepto: se repite en cada almacén) y no se descuenta.
- **`cantidadAComprar` = `máximo(0, cantidadSugerida − pendienteDeRecibir)`.** Sin máximo, `cantidadSugerida` y `cantidadAComprar` son `null` y `sinMaximo: true`. Un renglón con cero a comprar se sigue mostrando.
- Sin INV habilitado, 422 `com.inventarios.modulo_no_disponible`.
- Fuera: rotación, plazo de entrega y crear la compra desde la lista.

## Precisión: corrección de recepción que respeta reservas (D-01, DEC-195, IT-160)

Anota en COM la regla R26 de SPEC-INV-001; se suma a «Error de captura de una recepción» (§5.1).
- La corrección a la baja no puede dejar la existencia del concepto en el almacén por debajo de lo reservado (BR-INV-004). INV responde `inv.compensacion.afecta_reservas` y COM lo traduce a 422 `com.recepcion.correccion_afecta_reservas`, con los mismos datos al nivel del error (`existencia`, `reservado`, `disponible`, `faltante`, `reservas`) y la línea (`recepcionLineaId`). La corrección completa no se guarda (todo o nada).
- Para seguir, primero se liberan o reducen las reservas afectadas (`POST /inv/reservas/{id}/liberar`, permiso `inv.reserva.liberar`, motivo obligatorio, bitácora y evento) y después se corrige.
- No cambia: lo que dejaría la existencia debajo de cero sigue siendo 422 `com.recepcion.correccion_sin_existencia`.

## Precisión: tope de lo dañado que entra a inventario (C-02, DEC-213, IT-259)

Se suma a «Recibir de más (BR-COM-002)» de §5.1. Aplica solo con `com.danados_destino = noVendible`; con `soloDiferencia` lo dañado no mueve existencia y no tiene tope.
- En cada recepción, por línea, `cantidadRecibida + cantidadDanada` no pasa de lo pendiente, y las dañadas acumuladas de la línea (todas las anotadas, restadas las correcciones) no pasan de lo comprado.
- `exceso` de la línea, cuando la recepción trae dañadas: el mayor de `recibida acumulada + cantidadRecibida + cantidadDanada − cantidad` y `dañada acumulada + cantidadDanada − cantidad`, nunca negativo. Sin dañadas en la recepción, el de siempre; lo ya dañado de más no estorba a lo bueno que cabe en lo pendiente.
- Pasarse exige la misma autorización que el exceso: `com.recepcion.autorizar`, con la misma tolerancia, una por recepción (DEC-145 punto 1), ligada además a las dañadas, las dañadas previas y el almacén de dañados de las líneas excedidas. Queda en la línea (`exceso`, `autorizacionId`), la bitácora y el evento (BR-CORE-004).
- **Ejemplo:** compra de 10; 8 buenas y 3 dañadas piden autorizar 1; 8 y 2 pasan, y las 2 buenas que faltan entran sin autorización. Tras dos recepciones de 4 dañadas, otras 4 piden autorizar 2.
- Lo dañado sigue sin reducir lo pendiente (duda N2). La corrección solo va hacia menos y no cambia.
- (DEC-216, IT-271) `GET /com/compras/{id}` manda `danadosDestino` (`soloDiferencia`, también sin valor, o `noVendible`, de la sucursal de la sesión); la pantalla avisa el exceso con la misma regla antes de enviar. El aviso solo informa: decide el servidor.

## Precisión: huella y título de la autorización de recibir de más (DEC-217, IT-279)

- La huella incluye el **almacén de destino ya resuelto** (el de la recepción; si falta, el de la compra; si tampoco, el único vendible activo). Omitirlo o mandarlo explícito no cambia la huella; cambiar de almacén con una autorización ya aprobada responde 422 `core.autorizacion.no_valida`. Con lo dañado entrando a inventario sigue incluyendo además lo que dice C-02.
- Título de la solicitud: «Recibir de más por mercancía dañada» cuando en todas las líneas excedidas las buenas solas no pasan de lo pendiente; en cualquier otro caso, también si se mezclan, «Recibir más de lo comprado». El título es texto: no forma parte de la huella.

## Precisión: lectura con el módulo apagado (DEC-212, IT-271)

Con COM deshabilitado siguen respondiendo 9 lecturas: productos por proveedor (lista y detalle), compras (lista y detalle), recepciones de una compra, recepción, devoluciones (lista y detalle) e historial de costos. Piden el permiso y el aislamiento de siempre. La sugerencia de compra y toda escritura responden 403 `core.modulo.deshabilitado` (SPEC-CORE-002, D-12).

## Precisión: último costo por sucursal (C-04, DEC-213, IT-259)

`ultimoCosto` de los productos por proveedor sale solo de `com_costo_historial` de la empresa y la sucursal de la sesión, igual que `GET /com/costos-historial`. Los productos por proveedor siguen siendo de la empresa.

## Precisión: último costo y recepciones corregidas a cero (H-19 A, DEC-224, IT-361)

- `ultimoCosto` sale de la línea recibida más reciente de ese proveedor y concepto en la sucursal que **conserve cantidad vigente**: su `cantidadRecibida` original más las diferencias (en negativo) de todas sus correcciones, mayor que cero. Si ninguna la conserva, el campo se omite.
- Se decide por línea de recepción. Una corrección parcial no la salta. Lo dañado no cuenta, igual que una recepción solo de dañadas no escribe historial (una fila por línea recibida). Las devoluciones a proveedor no cambian esta regla.
- No se reescribe nada: `GET /com/costos-historial` sigue mostrando la fila con `corregido: true`.
- **Ejemplo:** se recibe a 17.00 y después a 23.00; si una corrección deja la segunda en 0, `ultimoCosto` vuelve a 17.00.
