# SPEC-COM-002 — Requisición, cotización de proveedor, orden de compra y documento del proveedor

| | |
|---|---|
| Módulo | COM |
| Entrega | V1 (ola V1-b) |
| Estado | **Aprobada (DEC-238)**, 2026-12-06, por el dueño del producto, con las recomendaciones DN-01 a DN-25 (SC-030). Los datos del negocio quedan «pendiente de dato» (§12). El plan técnico de cada iteración lo aprueba el coordinador (DEC-032) |
| Depende de | SPEC-COM-001 (compra, recepción, devolución), SPEC-TER-001, SPEC-CORE-002 (autorizaciones, folios), SPEC-FIN-002 (contrato `IPorPagar`) |
| Decisiones | DEC-048, DEC-133 (N4: costos sin IVA), DEC-145, DEC-194 (correo después), DEC-116 (MXN), DEC-238 (DN-01 a DN-25) |

## 1. Objetivo

Que la necesidad de una sucursal llegue al proveedor como una orden autorizada según su monto, que lo
recibido se compare contra esa orden, y que el documento del proveedor se convierta en lo que se le debe.

## 2. Alcance

Incluye: requisición (FR-COM-006); cotizaciones de proveedor y su comparación (FR-COM-007); orden de compra
con autorización por monto y envío (FR-COM-008, BR-COM-004); recepción contra la orden (reutiliza la de
SPEC-COM-001 sin cambiarla); documento del proveedor (factura y nota de crédito) ligado a recepciones o
devoluciones, que crea el documento por pagar o el saldo a favor en FIN (FR-FIN-007, 008; DN-09, DN-14).

No incluye: costos adicionales (FR-COM-005), compra centralizada (FR-COM-011, BR-COM-001), compra dirigida
(FR-COM-013), margen sugerido e importación de listas (FR-COM-010), evaluación de proveedores (FR-COM-012, V2),
correo al proveedor (DN-06), otra moneda (DN-23), datos fiscales del proveedor (regla dura 2).

## 3. Requisitos, reglas e historias

| Tipo | Identificadores |
|---|---|
| Requisitos | FR-COM-006, 007, 008; FR-FIN-007 (lado COM) |
| Reglas | BR-COM-002, 003, 004, 005 (sin cambio); BR-CORE-003, 004, 006; reglas RP-COM-01 a 06 (§7; reglas de esta especificación, sin número BR) |
| Historias | US-COM-010, 011, 012; US-COM-016 y 017 (SC-030) |
| Casos de uso | UC-COM-03; UC-COM-01 (recepción) |
| Criterios | AC-V1B-01 a 10 (`criterios-aceptacion.md` §3.1) |

## 4. Entidades y modelo de datos

Tablas planeadas en `catalogo-tablas.md`: `com_requisicion`, `com_requisicion_linea` (S),
`com_cotizacion_proveedor`, `com_cotizacion_proveedor_linea` (E en el catálogo; ver T3), `com_orden`,
`com_orden_linea` (S). **Nuevas, no están en el catálogo (T4):** `com_documento_proveedor`,
`com_documento_proveedor_origen`. **Cambio a una tabla de E1 (T1):** `com_compra` agrega `orden_id`
(nulo) y `documento_proveedor` pasa a admitir nulo solo cuando `orden_id` no es nulo.

| Tabla | Columnas propuestas (además de id, empresa, sucursal, version, creado_por, creado_en) |
|---|---|
| `com_requisicion` | `folio` (serie `com.requisicion`), `area` (texto), `observaciones`, `estado_accion` (`cancelada`, `rechazada` o nulo), `motivo` |
| `com_requisicion_linea` | `requisicion_id`, `concepto_id`, `cantidad` (4 dec.), `fecha_requerida` (nula), `nota` |
| `com_cotizacion_proveedor` | `proveedor_id`, `requisicion_id` (nula), `referencia_proveedor`, `fecha`, `vigente_hasta` (nula), `plazo_entrega_dias` (nulo), `moneda`, `descartada` |
| `com_cotizacion_proveedor_linea` | `cotizacion_id`, `concepto_id`, `cantidad`, `costo_unitario` (4 dec.), `requisicion_linea_id` (nula) |
| `com_orden` | `folio` (serie `com.orden`), `proveedor_id`, `cotizacion_id` (nula), `almacen_id` (nulo), `fecha_entrega_esperada` (nula), `observaciones`, `importe_total`, `moneda`, `estado` (`borrador`, `autorizada`, `enviada`, `cancelada`, `cerrada`), `autorizacion_id`, `huella_autorizada`, `compra_id`, `motivo` |
| `com_orden_linea` | `orden_id`, `concepto_id`, `cantidad`, `costo_unitario`, `importe` (2 dec.), `requisicion_linea_id` (nula), `cotizacion_linea_id` (nula) |
| `com_documento_proveedor` | `tipo` (`factura`, `notaCredito`), `proveedor_id`, `folio_proveedor`, `fecha_documento`, `vence` (solo factura), `subtotal`, `impuestos`, `total`, `importe_referencia`, `diferencia`, `autorizacion_id`, `por_pagar_id` (opaco, de FIN), `estado` (`vigente`, `cancelado`), `motivo` |
| `com_documento_proveedor_origen` | `documento_id`, `origen_tipo` (`com.recepcion`, `com.devolucion`), `origen_id`, `importe_referencia`, `vigente` (nulo al cancelar: única por `(origen_tipo, origen_id, vigente)`, DN-12) |

## 5. Contratos

Convenciones: las de SPEC-COM-001 §5.1 sin repetirlas (listas paginadas, `version` en `PUT` y acciones,
`Idempotency-Key`, identificadores UUID v7 generados por la terminal y 409 `com.*.ya_registrada`, aislamiento
por sesión, costos solo con `cat.costo.consultar`, cuatro decimales en cantidades y costos y dos en importes,
MXN, errores comunes, sin edición ni borrado de lo confirmado).

### 5.1 Requisición (FR-COM-006; DN-04)

| Operación | Ruta | Permiso (T6) |
|---|---|---|
| Alta | `POST /com/requisiciones` `{ requisicionId, area?, observaciones?, lineas: [ { lineaId, conceptoId, cantidad, fechaRequerida?, nota? } ] }` → 201 con folio | `com.requisicion.registrar` |
| Cambio | `PUT /com/requisiciones/{id}` `{ area?, observaciones?, lineas?, version }`: solo sin líneas atendidas | `com.requisicion.registrar` |
| Consulta | `GET /com/requisiciones?estado&conceptoId&desde&hasta&pendientes`, `GET /{id}` | `com.requisicion.registrar` o `com.compra.registrar` |
| Cancelar (quien la pidió) | `POST /{id}/cancelar` `{ motivoId, version }`: solo sin atender | `com.requisicion.registrar` |
| Rechazar (comprador) | `POST /{id}/rechazar` `{ motivoId, version }`: solo sin atender | `com.compra.registrar` |

- **Objeto:** `{ id, folio, area, estado, lineas: [ { id, conceptoId, codigo, nombre, cantidad, atendida, pendiente, fechaRequerida, nota } ], solicitante, creadoEn, version }`. **Sin costos.**
- **Estado derivado:** `registrada` (nada atendido), `enAtencion` (algo), `atendida` (pendiente cero en todas), o `cancelada` / `rechazada` por acción. `atendida` = Σ cantidades de líneas de órdenes no canceladas que la citan.
- **Validaciones:** conceptos activos que manejan existencias (422 `BR-CAT-005`); cantidad > 0; al menos una línea (422 `com.requisicion.sin_lineas`).
- **Eventos:** `com.requisicion.registrada`, `.actualizada`, `.cancelada`, `.rechazada` (T7).

### 5.2 Cotización de proveedor (FR-COM-007; DN-05)

| Operación | Ruta | Permiso |
|---|---|---|
| Alta | `POST /com/cotizaciones-proveedor` `{ cotizacionId, proveedorId, requisicionId?, referenciaProveedor?, fecha, vigenteHasta?, plazoEntregaDias?, lineas: [ { lineaId, conceptoId, cantidad, costoUnitario, requisicionLineaId? } ] }` | `com.compra.registrar` + `cat.costo.consultar` |
| Consulta | `GET /com/cotizaciones-proveedor?proveedorId&requisicionId&conceptoId&vigentes`, `GET /{id}` | ídem |
| Descartar | `POST /{id}/descartar` `{ version }` | `com.compra.registrar` |
| Comparar | `GET /com/cotizaciones-proveedor/comparacion?requisicionId` o `?conceptoId=…` | ídem |

- **Comparación:** por concepto, un renglón por cotización vigente no descartada: `{ conceptoId, proveedor, cotizacionId, costoUnitario, plazoEntregaDias, vigenteHasta, menorCosto, menorPlazo }`. Solo marca; **no elige** (DN-05). Una cotización vencida (`vigenteHasta < hoy` local) se lista aparte y no se marca.
- **Validaciones:** proveedor con rol, activo y no bloqueado para compras (como COM-001); costo ≥ 0; plazo entero ≥ 0.
- Una cotización no se edita: se descarta y se registra otra. **Evento:** `com.cotizacion_proveedor.registrada` (T7).

### 5.3 Orden de compra (FR-COM-008; BR-COM-004; DN-02, 03, 06, 08)

| Operación | Ruta | Permiso |
|---|---|---|
| Alta | `POST /com/ordenes` `{ ordenId, proveedorId, cotizacionId?, almacenId?, fechaEntregaEsperada?, observaciones?, lineas: [ { lineaId, conceptoId, cantidad, costoUnitario, requisicionLineaId?, cotizacionLineaId? } ] }` → `borrador` | `com.compra.registrar` + `cat.costo.consultar` |
| Cambio | `PUT /com/ordenes/{id}` (reemplaza líneas) — en `borrador`; en `autorizada` la regresa a `borrador` y anula la autorización | ídem |
| Confirmar | `POST /com/ordenes/{id}/confirmar` `{ version, autorizacionId? }` → `autorizada` o 428 | `com.compra.registrar` |
| Enviar | `POST /com/ordenes/{id}/enviar` `{ version }` → `enviada` y crea la compra | `com.compra.registrar` |
| Cancelar | `POST /{id}/cancelar` `{ motivoId, version }`: `borrador` o `autorizada`; `enviada` solo sin recepciones (cancela también su compra) | `com.compra.registrar` |
| Cerrar | `POST /{id}/cerrar` `{ motivoId, version }`: `enviada` con recepción parcial; llama al cerrar de la compra (COM-001 T4) | `com.compra.registrar` |
| Consulta | `GET /com/ordenes?estado&proveedorId&folio&requisicionId&desde&hasta`, `GET /{id}` | `com.compra.registrar` |

- **Objeto:** `{ id, folio, estado, estadoRecepcion: "sinRecibir"|"parcial"|"recibida"|null, proveedor, cotizacionId, almacenId, fechaEntregaEsperada, lineas: [ { id, conceptoId, codigo, nombre, cantidad, costoUnitario*, importe*, recibida, pendiente, requisicionLineaId } ], importeTotal*, autorizacion: { id, autorizadoPor, fecha }?, compraId, compraFolio, version }`. `estadoRecepcion` se deriva de la compra (SPEC-COM-001: `registrada`/`parcial`/`recibida`); los estados de `procesos-compras.md` §3 quedan cubiertos: «por autorizar» es un `borrador` con solicitud pendiente en CORE (T2).
- **Desde cotización o requisición:** la interfaz precarga; el servidor valida que `cotizacionLineaId` y `requisicionLineaId` existan, sean de la sucursal y del mismo concepto. Una línea de requisición puede repartirse en varias órdenes; atender de más **no** se impide (se informa en la requisición como `pendiente` 0).
- **Confirmar (BR-COM-004):** `importeTotal` (sin impuestos, DN-03) contra el **límite del usuario** en `com.compra.autorizar` (CORE, `limiteUsuario`; sin permiso o sin límite: 0). Si `importeTotal ≤ límite` → `autorizada` con el propio usuario como autorizador registrado. Si no → **428** `accion: "com.compra.autorizar"`, `documentoTipo: "com.orden"`, `documentoId` la **huella** (orden, versión, proveedor, líneas, importe), `valorSolicitado: importeTotal`, `unidad: "importe"`, `limiteUsuario`, `motivoRequerido: false` (T8). La terminal reenvía con `autorizacionId`; vale una vez, para esa huella (DEC-125, DEC-219); quien solicita no se autoriza (BR-CORE-011). Un 428 no guarda nada. Sin límites capturados, toda orden pide autorización (DN-02).
- **Enviar:** en una transacción: bloquea la orden; crea `com_compra` `registrada` con `orden_id`, mismas líneas y costos, `documento_proveedor` nulo, folio `com.compra`; guarda `compra_id`; publica `com.orden.enviada` y `com.compra.registrada`. **Desde ahí, la recepción es la de SPEC-COM-001 contra esa compra, sin cambios** (exceso, dañados, correcciones, costo promedio y sugerencia de compra ya cuentan lo pendiente). La compra de una orden no se edita con `PUT /com/compras/{id}` (422 `com.compra.de_orden`): se cambia la orden antes de enviar.
- **Impresión:** `GET /com/ordenes/{id}` alimenta el formato imprimible de la interfaz (DN-06). El formato no incluye datos del cliente de validación.
- **Errores propios:** 422 `com.orden.sin_lineas`, `com.orden.estado_no_valido`, `com.orden.con_recepciones`, `com.orden.linea_no_valida`, `com.compra.de_orden`; 409 `com.orden.ya_registrada`; 428 de autorización; 422 `core.autorizacion.no_valida`.
- **Eventos:** `com.orden.registrada`, `.actualizada`, `.autorizada`, `.enviada`, `.cancelada`, `.cerrada` (T7). Cuerpo como el de la compra (COM-001 «Eventos publicados») más `estado`, `autorizacionId`, `compraId`.

### 5.4 Documento del proveedor (FR-FIN-007; DN-09 a 14)

| Operación | Ruta | Permiso (T6) |
|---|---|---|
| Registrar | `POST /com/documentos-proveedor` | `com.documento_proveedor.registrar` |
| Consulta | `GET /com/documentos-proveedor?proveedorId&tipo&estado&desde&hasta`, `GET /{id}`; `GET /com/recepciones?proveedorId&sinDocumento=true` | ídem o `fin.cxp.administrar` |
| Cancelar | `POST /{id}/cancelar` `{ motivoId, version }` | ídem |

- **Cuerpo:** `{ documentoId, tipo: "factura"|"notaCredito", proveedorId, folioProveedor, fechaDocumento, vence? (factura, obligatorio; DN-13 A), subtotal, impuestos, origenes: [ { tipo: "com.recepcion"|"com.devolucion", id } ], observaciones?, autorizacionId? }`. `total = subtotal + impuestos` (dos decimales; el sistema no calcula impuestos, DN-10).
- **Orígenes:** una factura liga **recepciones** (tipo `recepcion`, no correctivas) y una nota de crédito liga **devoluciones**, todas del mismo proveedor, de la sucursal de la sesión y sin documento vigente (DN-12): 422 `com.documento_proveedor.origen_no_valido` / `.origen_ya_documentado` con el `documentoId` existente.
- **Importe de referencia:** factura = Σ `importeRecibido` de sus recepciones **menos** sus correcciones (COM-001); nota de crédito = Σ `importeAFavor` de sus devoluciones. `diferencia = subtotal − importeReferencia`.
- **Diferencia (DN-11):** si `|diferencia| >` parámetro `com.tolerancia_documento_proveedor` (importe, de la sucursal; sin valor, 0) → 428 `accion: "com.documento_proveedor.autorizar_diferencia"` (T6), `documentoTipo: "com.documento_proveedor"`, `documentoId` huella (proveedor, folio, subtotal, orígenes), `valorSolicitado: |diferencia|`, `unidad: "importe"`, `motivoRequerido: true`.
- **Único:** `(proveedor_id, tipo, folio_proveedor)` entre los vigentes: 422 `com.documento_proveedor.repetido`. Es independiente del `documentoProveedor` de la compra de E1 (que puede ser remisión); la interfaz lo propone como folio.
- **Efectos, una transacción:** bloquea las compras de los orígenes por identificador (mismo orden que recepción y devolución, COM-001); valida que ningún origen tenga documento; guarda documento y orígenes; **con FIN habilitado** llama a `IPorPagar.RegistrarDocumentoAsync` (factura) o `IPorPagar.RegistrarSaldoFavorAsync` (nota de crédito) con origen `{ tipo: "com.documento_proveedor", id }` e importe `total`; guarda `por_pagar_id`; bitácora; evento `com.documento_proveedor.registrado`. **Con FIN deshabilitado** se registra igual y no hay adeudo en el sistema (matriz de dependencias, `COM → FIN` opcional); `por_pagar_id` nulo. Habilitar FIN después no crea adeudos de lo anterior (va en saldos iniciales, DN-17).
- **Cancelar:** solo si FIN acepta cancelar (sin pagos ni aplicaciones): `IPorPagar.CancelarAsync(origen)`; si no, 422 `com.documento_proveedor.con_pagos`. Libera los orígenes (`vigente` nulo). Evento `com.documento_proveedor.cancelado`.
- **Corregir una recepción ya documentada** (COM-001): se permite y deja la factura con diferencia; la interfaz lo avisa; no cambia el adeudo (se resuelve con cancelar y volver a capturar). T9.

## 6. Flujos

1. Almacén o gerente registran una requisición (sin costos).
2. El comprador registra cotizaciones (opcional) y las compara.
3. El comprador crea la orden (desde requisición, cotización o en blanco) y la confirma; arriba de su límite, la autoriza otra persona.
4. Enviar: la orden queda `enviada` y nace su compra `registrada` en la misma transacción.
5. Llega la mercancía: recepción de SPEC-COM-001 contra la compra de la orden.
6. Llega la factura: el administrativo la captura ligando recepciones; con FIN nace el documento por pagar (SPEC-FIN-002).
7. Devolución a proveedor (COM-001) y, al llegar la nota de crédito, saldo a favor en FIN.

## 7. Validaciones y reglas

- **RP-COM-01.** Una orden arriba del límite del rol de quien la confirma no pasa a `autorizada` sin autorización registrada (desarrolla BR-COM-004).
- **RP-COM-02.** Una orden autorizada que cambia vuelve a `borrador` y pierde la autorización.
- **RP-COM-03.** Una orden enviada no se edita; su compra tampoco por la ruta de compras.
- **RP-COM-04.** Una recepción o devolución está en un solo documento del proveedor vigente (DN-12).
- **RP-COM-05.** La diferencia entre el subtotal del documento y lo recibido, fuera de tolerancia, exige autorización (DN-11).
- **RP-COM-06.** Un documento del proveedor con pagos o aplicaciones no se cancela.
- Proveedor activo, con rol y no bloqueado para compras en requisición (si se indica), cotización, orden y documento.

## 8. Excepciones y recuperación

- **Respuesta perdida:** `GET` por el identificador de la terminal (`requisicionId`, `cotizacionId`, `ordenId`, `documentoId`); mismo id con clave nueva → 409 con el registro. Enviar repetido sobre una orden ya `enviada` → 422 `com.orden.estado_no_valido` con `compraId` al nivel del error.
- **Concurrencia:** dos confirmaciones o envíos de la misma orden se serializan en su fila; dos documentos que ligan la misma recepción se serializan en la compra y el segundo recibe `origen_ya_documentado`.
- **Falla a mitad:** orden enviada y compra, o documento y adeudo, están juntos o ninguno.

## 9. Seguridad

| Permiso | Estado | Roles (DN-25: como la tabla; pendiente del negocio) |
|---|---|---|
| `com.requisicion.registrar` | nuevo | almacenista, gerente, comprador |
| `com.compra.registrar` | existe | gerente, comprador (orden, cotización, rechazo de requisición) |
| `com.compra.autorizar` | existe, se declara ahora | administrador A, gerente L (`permisos.md`) |
| `com.documento_proveedor.registrar` | nuevo | administrativo, administrador |
| `com.documento_proveedor.autorizar_diferencia` | nuevo | administrador; otros, lo decide el negocio |

Costos solo con `cat.costo.consultar` (requisición sin costos). Bitácora: todo alta, cambio, confirmación,
autorización, envío, cancelación, cierre y documento del proveedor, con motivo cuando aplica.

**Con COM apagado (SC-035, DEC-243 punto 7):** las lecturas de requisición y de cotización de proveedor
(`GET` de §5.1 y §5.2) **quedan negadas** (403 `core.modulo.deshabilitado`) y no entran a la lista de
lectura histórica de DEC-212 (`docs/borradores/rutas-lectura-modulo-apagado.md`).

## 10. Pruebas

Integración: requisición atendida por dos órdenes; comparación de tres cotizaciones; confirmar bajo y sobre el
límite, con autorización y con autorización de otra huella; cambio tras autorizar; enviar crea compra y la
sugerencia de compra la cuenta; recepción parcial contra orden; cancelar enviada sin y con recepciones;
documento con diferencia dentro y fuera de tolerancia; origen ya documentado en concurrencia; FIN deshabilitado;
nota de crédito. Mutaciones (dinero y autorizaciones, DEC-110): comparación `≤` del límite, huella sin el
importe, tolerancia con signo. Volumen: 5,000 órdenes y 20,000 líneas en listas y comparación.

## 11. Plan técnico

| Elemento | Detalle |
|---|---|
| Migraciones | `com/0003` requisición; `com/0004` cotización; `com/0005` orden y `com_compra.orden_id`; `com/0006` documento del proveedor; series `com.requisicion`, `com.orden`; parámetro `com.tolerancia_documento_proveedor`; tipos de motivo `cancelacionOrden`, `rechazoRequisicion`, `cancelacionRequisicion`, `cancelacionDocumentoProveedor` |
| Contratos usados | los de COM-001 más `Finanzas.Contratos.IPorPagar` (opcional, `IIntegracionOpcional`) y `IAutorizaciones` con límite del usuario |
| Rutas | grupos `Requisiciones`, `CotizacionesProveedor`, `Ordenes`, `DocumentosProveedor` |
| Interfaz | carpeta `app/compras`: requisiciones, cotizaciones y comparación, órdenes con confirmar/enviar/imprimir, documento del proveedor |
| Fuera de COM | `Compras.Aplicacion` agrega referencia a `Finanzas.Contratos` (prueba de fronteras, `Pruebas/Arquitectura`); semilla de roles en `core` |
| Orden | requisición → cotización → orden y envío → documento del proveedor (tras FIN F1) |

## 12. Decisiones de negocio y datos pendientes

**Decididas (DEC-238, recomendaciones):** DN-01 B (requisición, cotización y orden opcionales; la compra directa de E1 sigue); DN-02 B (límite por rol; sin límite capturado, toda orden pide autorización); DN-03 A (monto sin impuestos); DN-04 A (sin aprobación previa de la requisición); DN-05 A (cotizaciones opcionales, sin mínimo); DN-06 A (orden impresa o descargada; correo después); DN-08 A (cierre a mano con motivo); DN-09 B (el adeudo nace del documento del proveedor); DN-10 A (impuestos capturados, no calculados); DN-11 B con valor vacío = 0; DN-12 A (una recepción, un solo documento); DN-13 A (vencimiento capturado en el documento); DN-14 B (saldo a favor desde la nota de crédito; se aplica a mano); DN-15 (las devoluciones de E1 no se convierten solas); DN-16 A (sin notas de crédito sin devolución); DN-17 (saldos iniciales con plantilla); DN-22 (documentos de la sucursal de la sesión); DN-23 (solo MXN); DN-24 (fuera de la ola: FR-COM-005, 011, 013).

**Pendiente de dato (el negocio los da; no se inventa ninguno):**

| Dato | Dónde | DN |
|---|---|---|
| Límite de cada rol en `com.compra.autorizar` y si el comprador tiene alguno | §5.3 | DN-02 |
| Tolerancia `com.tolerancia_documento_proveedor` (vacía = 0) y quién autoriza la diferencia | §5.4 | DN-11 |
| Motivos de cancelación de orden, rechazo y cancelación de requisición, cancelación del documento del proveedor (ninguno se siembra) | §11 | DN-07 |
| Roles que llevan cada permiso nuevo | §9 | DN-25 |

**Técnicas (coordinador, al planear la iteración):**

- **T1.** La orden genera una compra al enviarse (recomendado: no toca recepción ni sugerencia de E1) en lugar de agregar estados previos a `com_compra`. Requiere `documento_proveedor` nulo en compras de orden y llave única solo con valor.
- **T2.** «Por autorizar» no se guarda: la autorización pendiente vive en CORE y un 428 no guarda nada (patrón de la plataforma). La lista puede mostrarlo consultando las solicitudes pendientes de `com.orden`.
- **T3.** `com_cotizacion_proveedor` está como «E» (empresa) en el catálogo; si se liga a requisiciones de sucursal, se recomienda «S».
- **T4.** Tablas nuevas `com_documento_proveedor` y `_origen`: agregar al catálogo de tablas (SC).
- **T5.** Contrato `COM → FIN`: en proceso y en la misma transacción (como `VEN → FIN`), no por evento. La arquitectura lista `com.recepcion.registrada → FIN`; no hay consumidores de eventos en proceso construidos. Recomendación: contrato.
- **T6.** Permisos nuevos y el parámetro no están en `permisos.md` ni en el expediente (SC).
- **T7.** Eventos nuevos no están en `catalogo-api.md` §7 (SC al cerrar).
- **T8.** `motivoRequerido` en la autorización de orden: falso (BR-COM-004 no lo pide). Confirmar.
- **T9.** Corrección de una recepción ya documentada: ¿bloquearla en lugar de avisar? Recomendación: avisar (la corrección es inventario físico; la deuda la corrige el documento).

## 13. Aprobación

| Aprobador | Fecha | Decisión |
|---|---|---|
| Dueño del producto | 2026-12-06 | Aprobada (DEC-238) |
| Coordinador (plan técnico) | — | Pendiente (por iteración, DEC-032) |
