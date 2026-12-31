# SPEC-FIS-003 — Complemento de pago (CFDI tipo `P`) de ventas nominativas a crédito

| | |
|---|---|
| Módulo | FIS (lee FIN y POS por contratos neutros; no cambia VEN) |
| Entrega | E1 ampliada (venta a crédito con emisor por flujo de efectivo); se enciende solo con `fis.facturar_credito` |
| Estado | **Borrador: requiere aprobación de Ortega y validación del contador.** No se programa (regla dura 1, DEC-032). Todo lo marcado **PROPUESTA** es del coordinador y está **pendiente de validación del contador antes del timbrado productivo**. Sin timbrado productivo (DEC-295, DEC-310, DEC-311) |
| Depende de | SPEC-FIS-004 (operación 3 de C7, tablas `fis_aplicacion*` y distribución §6.3), SPEC-FIS-001 (§6.1 puntos 4, 5, 7, 8, 10, 11 y 13), SPEC-FIS-002 (adaptador; **requiere enmienda para pagos**), SPEC-FIN-001 (§5.1, §15.13), **SPEC-FIS-005** (pendientes fiscales y clasificación, DEC-353 punto 13 d; borrador por DEC-356), IT-1354 (folios) |
| Decisiones | DEC-353 (puntos 0, 1, 2, 5, 6, 10, 11, 13 a, 14, 15); DEC-347 (3); DEC-349 (4 y 5); DEC-245; DEC-142; DEC-110; P-11 cerrada (`docs/propuestas/fis/respuestas-contador.md`); **DEC-356** (1), (2), (4) y (6) |
| Enmienda DEC-356 (2026-12-30; decisión de Ortega; **Borrador: requiere validación del contador antes del timbrado productivo**; ficha IT-1363, no lanzar) | **Un `P` por abono (`por_abono`) como modo inicial y sin sustitución de un `P` emitido**: validada por el contador, según Ortega 2026-12-30. El modo agrupado se agrega cuando el contador confirme las disposiciones y no se programa. FIS nunca rechaza un abono por motivo fiscal. C8 (formas de pago) se declara en `Finanzas.Contratos` y lo implementa POS. La nominativa facturada completa no admite descuento por liquidación en la primera versión. Toca la cabecera, §2, §4.3, §6.1, §6.2, §6.6, §10 y §12 |
| Enmienda DEC-360 (2026-12-30; **Aprobada** por Ortega sobre las respuestas del contador; no se programa sin su autorización expresa; sin timbrado productivo) | Respuesta 38: al emitir la nominativa se decide `PPD` (con saldo; complementos por cada abono anterior con su fecha, importe y forma reales) o `PUE` (ya pagada, sin complementos); complementos fuera del plazo ordinario se emiten con marca `fuera_de_plazo_ordinario`, sin bloquear. Respuesta 41: el egreso contra una `I` `PPD` con saldo se emite (relación 03) y el saldo anterior del siguiente `P` descuenta los egresos vigentes. Respuesta 9: saldo a favor con clave 17. Toca §6.5 y §12 (preguntas 7, 8 y 9) |

> **Qué es firme y qué no.** Es **criterio confirmado** (DEC-353 punto 2): en la venta **nominativa** a crédito se emite al vender y entregar un CFDI de ingreso (`I`) por el total, método `PPD` y forma `99`; por los pagos se emiten CFDI tipo `P`, que **pueden ser individuales o agrupar pagos del mismo receptor, conforme a las disposiciones aplicables** (no se supone un `P` por abono); el plazo ordinario es a más tardar el 5.º día natural del mes siguiente al del pago. Es **dato del proveedor** (P-11): timbra el complemento Pagos 2.0; `POST /v1/invoices/{id}/payments` para un pago a una factura; `POST /v1/payments` para un pago de 1 a 100 documentos del mismo emisor, receptor y moneda (un REP, un timbre); calcula saldo anterior, insoluto y parcialidad (la asigna si no se envía); vista previa sin gasto `POST /v1/payments/preview`; rechaza con 400 antes de gastar el sobrepago, la parcialidad fuera de secuencia y la factura liquidada o no `PPD`; cancelar un REP restaura el saldo; una factura ligada a un REP vigente no se cancela; idempotencia con el id del pago del sistema. **Todo lo demás es PROPUESTA — pendiente de validación del contador antes del timbrado productivo**: la forma de agrupar, el aviso del plazo, el reparto de impuestos del pago, la reversa de un abono ya incluido, saldos iniciales y anticipos, y `PUE`/`PPD` para la venta facturada ya liquidada. Los valores fijos del comprobante `P` (uso, clave de producto, unidad, moneda, objeto de impuesto) y los nombres de los nodos y atributos del complemento **no se escriben aquí de memoria**: la ficha los toma del estándar Pagos 2.0 y de la Guía de llenado oficiales vigentes y los comprueba contra el catálogo cargado (DEC-353 punto 13 a). Repositorio público: importes inventados, sin RFC ni nombres reales.

> **Agrupación y sustitución (DEC-353 punto 13 a; decididas por DEC-356 punto 1).** DEC-353 (13 a) pidió contemplar **agrupar pagos del mismo receptor** y la **sustitución** del `P`. Esta especificación propuso para la primera versión **un `P` por abono (`por_abono`) y sin sustitución** (solo cancelar y reemitir). **Ortega lo aprobó el 2026-12-30 y lo da por validado por el contador, según Ortega 2026-12-30** (DEC-356): `por_abono` es el **modo inicial** (parámetro) y el modo agrupado se agrega cuando el contador confirme las disposiciones aplicables, **sin especificarse ni programarse ahora**. Esto **no habilita el timbrado productivo**: lo demás marcado PROPUESTA sigue pendiente del contador y del PAC.

## 1. Objetivo

Que cada cobro de una venta nominativa a crédito facturada `PPD` quede amparado, una sola vez, por un complemento de pago con su parcialidad, su saldo anterior, su importe pagado, su saldo insoluto y sus impuestos por tasa, emitido a tiempo y sin duplicar timbrados aunque la cola reintente (BR-FIS-002 enmendada; BR-FIS-004).

## 2. Alcance

**Incluye**
- La emisión del `P` desde las aplicaciones fiscales `nominativa` de C7 (SPEC-FIS-004 §5.1), idempotente por (`abonoId`, `documentoVentaId`).
- Un `P` por abono (modo inicial, DEC-356, §6.2), parcialidad, saldo anterior, importe pagado y saldo insoluto por documento relacionado; impuestos del pago por tasa (§6.3).
- Estados, cola, reintentos y recuperación sin duplicar (reutiliza SPEC-FIS-001 §6.1 punto 8 y SPEC-FIS-002 §6.2).
- Aviso del plazo del día 5, **que no bloquea** (PROPUESTA, §6.5).
- Cancelación del `P`; corrección; reversa de un abono ya incluido (PROPUESTA, pendiente del contador, §6.6).
- Folios propios del `P` (`IFolios`, tipo `fis.pago`), con IT-1354.
- API, errores, permisos, eventos, tablas y migración propuesta, aislamiento y bitácora.

**No incluye**
- La emisión del `I` `PPD` al vender: es la de SPEC-FIS-001 con `fis.facturar_credito` encendido y régimen confirmado (DEC-353 puntos 2 y 11); aquí solo se exige que exista timbrado.
- Distribución de abonos entre conceptos y tasas: SPEC-FIS-004 §6.3 (se usa).
- Captura de la solicitud de factura del comprador y pendientes fiscales: SPEC-FIS-005 (borrador, DEC-356).
- Descuento por liquidación en la venta nominativa facturada completa: **DEC-356 (6)** lo cierra para la primera versión: **no se admite** y el sistema avisa antes de cobrar («Esta venta ya está facturada completa; no admite descuento por liquidación», `fin.abono.descuento_sobre_facturado`). El egreso por ese descuento es de una segunda versión, con validación del contador.
- Moneda extranjera (`fis.documento.moneda_no_admitida`), pagos de terceros, factoraje, retenciones: fuera.
- Pantallas: ficha aparte.

## 3. Requisitos, reglas e historias

| Tipo | Identificadores |
|---|---|
| Requisitos | FR-FIS-010 (complemento de pago, V1 según el requisito; DEC-353 lo adelanta como especificación) |
| Reglas | BR-FIS-001 (acotada), BR-FIS-002 (enmendada), BR-FIS-003, BR-FIS-004, BR-FIS-005; BR-CORE-001 a 004; BR-FIN-003 |
| Historias | Nuevas, con la ficha |
| Criterios de aceptación | CP-FIS-300 a 303 y 310 a 338 (§10; 304 a 309 sin uso) |

## 4. Entidades y modelo de datos

Migración propuesta **`fis/00NN_complemento_de_pago`**, posterior a la de SPEC-FIS-004 (número según el orden de fusión). Convenciones de SPEC-FIS-001 §6.1 punto 5.

### 4.1 Tablas nuevas

| Tabla | Columnas propias | Llaves, índices y verificaciones | Privilegios |
|---|---|---|---|
| `fis_pago` | `comprobante_id` (el `P`), `numero INT`, `abono_id BINARY(16)` (opaco), `fecha_pago DATETIME` (local de la sucursal, sin milésimas), `forma_pago_sat VARCHAR(20)`, `moneda CHAR(3)`, `monto DECIMAL(14,2)` | **S**; única `comprobante_id, numero`; `monto > 0`; `moneda = 'MXN'` en esta entrega | L I |
| `fis_pago_documento` | `pago_id`, `relacionado_id` (el `fis_comprobante` `I`), `uuid_relacionado CHAR(36)`, `serie`, `folio`, `moneda CHAR(3)`, `equivalencia DECIMAL(18,6)`, `num_parcialidad INT`, `saldo_anterior`, `importe_pagado`, `saldo_insoluto` (las tres `DECIMAL(14,2)`), `objeto_impuesto`, `activo TINYINT(1)` | **S**; generada `parcialidad_activa = IF(activo = 1, num_parcialidad, NULL)`, única `relacionado_id, parcialidad_activa`; `saldo_insoluto = saldo_anterior − importe_pagado`; `importe_pagado > 0`; `saldo_insoluto ≥ 0` | L I A |
| `fis_pago_documento_impuesto` | `pago_documento_id`, `numero`, `base DECIMAL(18,6)`, `impuesto_sat`, `tipo_factor`, `tasa_o_cuota DECIMAL(8,6) NULL`, `importe DECIMAL(18,6) NULL` | **S**; única `pago_documento_id, numero` | L I |
| `fis_pago_impuesto` | `pago_id`, `impuesto_sat`, `tipo_factor`, `tasa_o_cuota NULL`, `base DECIMAL(18,6)`, `importe DECIMAL(18,6) NULL` | **S**; única `pago_id, impuesto_sat, tipo_factor, tasa_o_cuota` | L I |

`activo` de `fis_pago_documento` pasa a 0 en la misma transacción en que el `P` llega a `rechazado`, `descartado` o `cancelado`, igual que `fis_comprobante_documento.activo` y `fis_aplicacion_comprobante.activo`.

### 4.2 Cambios aditivos

| Tabla | Cambio |
|---|---|
| `fis_comprobante` | `tipo` admite `pago`. Encabezado del `P` con los valores fijos de `ValoresDelComplemento` (§4.4); `subtotal`, `descuento`, `impuestos` y `total` en 0 (la verificación `total = subtotal − descuento + impuestos` se cumple). **Importes del encabezado en 0: pendiente de fuente (Guía de llenado del complemento) y de validación del contador o del proveedor**; si la fuente dice otra cosa, cambia este renglón |
| `fis_comprobante_documento` | `papel = 'pago'` (la venta que el `P` cobra; sin unicidad: una venta tiene varios `P`). Trazabilidad venta → `P` e `IRestriccionesDeDocumento` |
| `fis_aplicacion_comprobante` (SPEC-FIS-004) | Se usa igual: cada aplicación `nominativa` en un solo `P` vigente (`ampara_activo`) |

### 4.3 Parámetros (`core_parametro_definicion`, módulo `fis`) — PROPUESTA

| Código | Nivel | Por omisión | Nota |
|---|---|---|---|
| `fis.complemento_emision` | empresa | `automatica` | `automatica`: la tarea arma el `P` en cuanto la aplicación y su `I` timbrado existen. `manual`: una persona lo emite desde la lista de pendientes |
| `fis.complemento_agrupacion` | empresa | `por_abono` | **Modo inicial (DEC-356 punto 1; validado por el contador, según Ortega 2026-12-30).** Único valor habilitado (§6.2). El modo agrupado por receptor se agrega cuando el contador confirme las disposiciones y el proveedor responda; no se programa ahora |
| `fis.complemento_maximo_documentos` | empresa | 100 | Límite confirmado del proveedor (P-11); más documentos se parten en varios `P` del mismo abono |

### 4.4 Lo que se usa

- `fis_aplicacion`, `fis_aplicacion_clase`, `fis_aplicacion_forma` y la distribución de SPEC-FIS-004.
- El `I` relacionado: `fis_comprobante` `tipo = ingreso`, `metodo_pago = 'PPD'`, `estado = timbrado`, con `uuid` y `proveedor_documento_id` (SPEC-FIS-002 §4).
- `ValoresDelComplemento` (clase nueva, como `ValoresDeLaGlobal`): valores fijos del encabezado y del concepto del `P` tomados de la Guía de llenado del complemento de pagos vigente, comprobados contra el catálogo cargado. La ficha cita la fuente y su versión.
- `fis_forma_pago` para la correspondencia de `forma_clave` con la clave del SAT (BR-FIS-005).

## 5. Contratos

### 5.1 Rutas (base `/api/v1/fis`)

| Operación | Ruta | Permiso |
|---|---|---|
| Pagos pendientes de complemento | `GET /complementos/pendientes?terceroId&vencidos&pagina&tamano` | `fis.comprobante.consultar` |
| Revisar antes de emitir (solo lectura) | `POST /complementos/revisar` | `fis.factura.emitir` |
| Emitir (modo manual, o tras liberar) | `POST /complementos` | `fis.factura.emitir` |
| Pagos de una factura `PPD` | `GET /comprobantes/{id}/pagos` | `fis.comprobante.consultar` |
| Consultar, descargar | `GET /comprobantes?tipo=pago`, `GET /comprobantes/{id}`, `/xml`, `/pdf`, `/acuse` (existentes) | `fis.comprobante.consultar` |
| Cancelar | `POST /comprobantes/{id}/cancelar` (existente) | `fis.factura.cancelar` |
| Liberar una aplicación retenida | `POST /aplicaciones/{id}/liberar` (SPEC-FIS-004) | `fis.factura.emitir` para `nominativa` |

**Sin permisos nuevos** (PROPUESTA). La emisión automática corre sin sesión, con `ContextoDeAuditoria` de empresa y sucursal (como el procesador de la cola). Lo ajeno es 404 `core.no_existe`. Escrituras con `Idempotency-Key` y `comprobanteId` generado por la terminal (UUID v7), como `POST /comprobantes`.

**Cuerpos.**
- **`GET /complementos/pendientes`** → `{ datos: [ { aplicacionId, abono: { id, folio }, fechaPago, importe, venta: { id, folio }, factura?: { id, serie, folio, uuid, estado }, receptor: { terceroId, rfc, nombre }, limite, vencido, impedimento?: { codigo, mensaje } } ], pagina, tamano, total }`. `limite` es el fin del 5.º día natural del mes siguiente al de `fechaPago`, en la zona de la sucursal.
- **`POST /complementos/revisar`** `{ aplicacionIds }` → `{ puedeEmitir, impedimentos: [ { codigo, mensaje, aplicacionId? } ], receptor, pagos: [ { fechaPago, formaPago, monto, documentos: [ { facturaId, uuid, numParcialidad, saldoAnterior, importePagado, saldoInsoluto, impuestos: [ { impuesto, tipoFactor, tasa, base, importe } ] } ], impuestos: [ … ] } ], totales }`. No guarda nada.
- **`POST /complementos`** `{ comprobanteId, aplicacionIds, version }` → **201** con el comprobante `pendiente` (no espera al PAC); **200** `{ yaExistia: true, comprobante }` si esas aplicaciones ya están en un `P` vivo con el mismo `comprobanteId`; **409** `BR-FIS-002` si alguna está en otro `P` vivo.
- **Comprobante** (existente) agrega, para `tipo = pago`, `pagos: [ { numero, abonoId, fechaPago, formaPago, monto, documentos: [ … ] } ]`.
- **`GET /comprobantes/{id}/pagos`** (de un `I` `PPD`) → `{ facturaId, total, saldoFiscal, pagado, parcialidades: [ { numParcialidad, complemento: { id, serie, folio, uuid?, estado }, fechaPago, importePagado, saldoInsoluto } ], pendientes: [ aplicaciones sin complemento ] }`.

### 5.2 Errores y avisos nuevos (`fis.*`, propuestos)

| HTTP | `codigo` | Texto (mensaje al usuario) | Cuándo |
|---|---|---|---|
| 422 | `fis.complemento.factura_no_timbrada` | «La factura de la venta {folio} aún no está timbrada; el complemento se emitirá cuando lo esté.» | Aplicación cuya venta no tiene `I` timbrado. En modo automático es `impedimento`, no error |
| 422 | `fis.complemento.no_es_ppd` | «La factura {serie}-{folio} no es de pago en parcialidades o diferido (PPD); no admite complemento de pago.» | `I` con `PUE` |
| 422 | `fis.complemento.sobrepago` | «El pago de {importe} excede el saldo de {saldo} de la factura {serie}-{folio}.» | `importe_pagado > saldo_anterior` |
| 422 | `fis.complemento.receptor_distinto` | «Un complemento solo agrupa pagos del mismo emisor, receptor y moneda.» | Aplicaciones de receptores distintos en `POST /complementos` |
| 422 | `fis.complemento.agrupacion_no_habilitada` | «Solo se puede emitir un complemento por abono; agrupar varios abonos no está habilitado.» | `aplicacionIds` de más de un abono con `por_abono` |
| 409 | `fis.complemento.parcialidad_en_curso` | «La factura {serie}-{folio} tiene un complemento anterior sin timbrar; este espera su turno.» | Otro `P` `pendiente` o `porConfirmar` sobre la misma `I` |
| 422 | `fis.complemento.no_es_el_ultimo` | «Solo se puede cancelar el último complemento vigente de la factura {serie}-{folio} (parcialidad {n}). Cancele antes los posteriores.» | Cancelar un `P` que no es el último vivo de alguna de sus `I` (§6.6) |
| motivo | `fis.complemento.no_concilia` | «Las bases e impuestos de los pagos de la factura {serie}-{folio} difieren de los de la factura en más de la tolerancia; requiere atención.» | §6.3, conciliación `P` ↔ `I` |
| 422 | `fis.complemento.vista_previa_no_coincide` | «El proveedor calcula saldo anterior {a}, pagado {b} e insoluto {c}, distinto de lo registrado ({x}, {y}, {z}). No se envía y requiere atención.» | §6.4 |
| motivo | `fis.complemento.abono_revertido` | «El abono {folio} de este complemento se revirtió. El complemento sigue vigente hasta que una persona lo cancele.» | §6.6 |
| aviso | `fis.complemento.plazo_por_vencer` | «N pago(s) recibidos en {mes} no tienen complemento timbrado; el plazo vence el {fecha}.» | §6.5 |
| aviso | `fis.complemento.plazo_vencido` | «N pago(s) recibidos en {mes} no tienen complemento timbrado y el plazo venció el {fecha}.» | §6.5 |

Se reutilizan `BR-FIS-002`, `BR-FIS-005`, `fis.forma_pago.requerida`, `fis.comprobante.con_relacionados` (ahora también cuando la `I` tiene `P` vivos), `fis.comprobante.transicion_no_valida`, `fis.documento.credito_no_habilitado`, `fis.aplicacion.*` (SPEC-FIS-004) y `fin.abono.reversa_bloqueada_por_factura_pendiente`.

### 5.3 Eventos (regla dura 11)

En la misma transacción del cambio, con `IEventos`, versión 1: los existentes `fis.comprobante.registrado`, `.timbrado`, `.rechazado`, `.descartado`, `.cancelacion_solicitada`, `.cancelacion_rechazada` y `.cancelado`, con `tipo = pago` y, en `registrado`, los pagos y documentos relacionados; y `fis.aplicacion.incorporada` / `.liberada` de SPEC-FIS-004. Ningún evento lleva XML, certificado ni credencial.

### 5.4 Puerto del proveedor — requiere **enmienda de SPEC-FIS-002** (FX9, PROPUESTA)

- `IProveedorTimbrado` gana la capacidad `ComplementoDePago` y `SolicitudDeTimbrado` lleva el tipo. El adaptador elige: un documento relacionado → `POST /v1/invoices/{id}/payments` con `id` = `proveedor_documento_id` de la `I`; de 2 a 100 → `POST /v1/payments`. Vista previa: `POST /v1/payments/preview`.
- **Clave de idempotencia:** el `id` del `P` (32 hexadecimales), que es «el id del pago del sistema» en el sentido de P-11: estable desde antes del primer envío y el mismo en todo reintento (SPEC-FIS-002 §6.2 y §6.2.1, vigencia y consulta antes de reenviar).
- Rechazos 400 de P-11 (sobrepago, parcialidad fuera de secuencia, factura liquidada o no `PPD`) → `Rechazado` con categoría `importe`; cualquier respuesta no reconocida → `NoSeSabe` (SPEC-FIS-001 mutación 3).
- **Pendiente de dato del proveedor:** búsqueda de un REP por referencia propia, cancelación del REP (ruta y motivos), descarga, si admite varios nodos de pago en un REP, y si toma en cuenta los egresos al calcular el saldo.

## 6. Flujos

### 6.1 Del abono a la aplicación

Lo hace SPEC-FIS-004 §6.1 dentro de la transacción de FIN: la aplicación `nominativa` queda `pendiente_de_incorporar` con su distribución por clase. **La venta nunca espera al complemento** y el abono nunca se rechaza por motivos fiscales (**DEC-356 punto 2**, decisión de Ortega): lo fiscal queda pendiente con alerta; con FIS deshabilitado se cobra igual y FIS recupera el estado al habilitarse (SPEC-FIS-004 §6.2). CP-FIS-477 y CP-FIS-478.

### 6.2 Agrupación — modo inicial `por_abono` (DEC-356 punto 1)

- **`por_abono` (modo inicial; decisión de Ortega, validada por el contador según Ortega 2026-12-30, DEC-356):** un `P` por abono, con **un** pago (el abono: fecha y forma) y un documento relacionado por cada `I` que cobra, hasta `fis.complemento_maximo_documentos`; más documentos se parten en varios `P` del mismo abono. **El monto del pago de cada `P` es la suma de los importes pagados de los documentos de ese `P`**; la suma de los montos de los `P` del abono es la de sus aplicaciones `nominativa`. Razón: el abono ya es un pago del sistema con su id, folio, fecha y forma; un abono es de un solo cliente (mismo receptor) y en MXN (mismo emisor, receptor y moneda, P-11); y una reversa afecta a un solo `P`.
- **Agrupar varios abonos del mismo receptor en un `P`** (DEC-353 lo admite «conforme a las disposiciones aplicables»): **no se habilita ni se programa** (DEC-356); se agrega cuando el contador confirme las disposiciones y el proveedor confirme si un REP admite varios pagos. Queda previsto en el modelo (`fis_pago.numero`).
- Un abono con aplicaciones a ventas `publico_general` y `nominativa` (mismo cliente, operaciones distintas): solo las `nominativa` van al `P`; las otras, a la global (SPEC-FIS-004).
- **Forma de pago del pago:** la de mayor importe en `fis_aplicacion_forma` (mismo criterio que SPEC-FIS-001 §6.1 punto 11); empate → `impedimento` `fis.forma_pago.requerida` y la elige una persona en `POST /complementos`. *Para el contador:* si un abono pagado con varias formas debe ir en varios pagos. **Cerrado por DEC-360 (c), regla por omisión:** un pago por abono (`por_abono`) con la forma de mayor importe; empate, la elige una persona.

### 6.3 Armado (una transacción por `P`)

Lo inicia la tarea `fis.complementos` (cada minuto y tras cada timbrado de una `I`; `Plataforma:Fiscal:TareasProgramadas = false` la apaga) en modo automático, o `POST /complementos`.

1. **Bloqueos** (DEC-349 punto 4): `ven_documento` `FOR UPDATE` de las ventas del abono por identificador ascendente → `fis_aplicacion` del abono `FOR UPDATE` → `fis_comprobante` de cada `I`. No toca FIN.
2. **Revalida:** cada aplicación `pendiente_de_incorporar`, `requiere_atencion = 0`, `tipo_operacion = nominativa`; cada `I` `timbrado`, `PPD`, misma moneda y receptor; ningún otro `P` `pendiente` o `porConfirmar` sobre esas `I` (si lo hay, se pospone: `fis.complemento.parcialidad_en_curso`). Si algo cambió, no escribe.
3. **Por documento relacionado** (el último `P` vivo de cada `I` es el de mayor parcialidad, §6.6): `saldo_anterior = total de la I − Σ importe_pagado` de sus `fis_pago_documento` activos (**PROPUESTA**: si los egresos timbrados relacionados reducen también el saldo, pendiente del contador y del proveedor); `importe_pagado` = importe de la aplicación; `saldo_insoluto = saldo_anterior − importe_pagado` (si es negativo: `fis.complemento.sobrepago` y atención); `num_parcialidad = 1 +` número de documentos activos de esa `I`.
4. **Impuestos del documento relacionado — PROPUESTA:** por cada clase de la aplicación (SPEC-FIS-004 §6.3, pasos 1 a 3), `base = redondear6(a_g ÷ (1 + t))` e `importe = a_g − base` a seis decimales (tasa 0: importe 0; exento: sin importe). Los del pago (`fis_pago_impuesto`) son la suma por impuesto, factor y tasa; los totales del complemento, a dos decimales con mitad hacia arriba (DEC-142). **Dos bases de la misma aplicación:** la de `fis_aplicacion_clase` (dos decimales, SPEC-FIS-004) sirve para la global y para la conciliación de lo cobrado; en una aplicación `nominativa` es solo informativa. Para el `P` y su conciliación con la `I` valen las de seis decimales de `fis_pago_documento_impuesto`; lo común a las dos es el importe con impuesto `a_g`, a centavos. *Alternativa para el contador:* el factor de proporción de la Guía de llenado (`importe pagado ÷ total de la I` aplicado a cada traslado de la `I`). **Con una sola tasa coinciden a la millonésima; con varias tasas difieren en milésimas**, porque el reparto por clase lleva cada `a_g` a centavos. En el ejemplo de tres clases (abajo), el factor 1,000 ÷ 2,800 da 16 %: base 714.285714 e IVA 114.285714; 0 %: 107.142857; exenta: 64.285714. El reparto por clase da 714.284483, 114.285517, 107.140000 y 64.290000: diferencias de 0.001231, 0.000197, 0.002857 y 0.004286. Así se le plantea al contador. La vista previa del proveedor (§6.4) es la comprobación final.

**Conciliación `P` ↔ `I` — PROPUESTA, pendiente del contador.** Por cada `I` y cada tasa: `Σ base` y `Σ importe` de sus documentos relacionados activos, llevadas a centavos (mitad hacia arriba), se comparan con la base y el impuesto de esa tasa **en el resumen de impuestos de la `I` timbrada (a centavos)**: **manda la base de la `I`**. Con `n` = número de parcialidades activas incluida la que se arma: **(i) en el `P` que liquida** la `I` (`saldo_insoluto = 0`), igualdad con tolerancia de **$0.01 por parcialidad**: `|Σ − base de la I| ≤ 0.01 × n`; **(ii) en un `P` parcial** (`saldo_insoluto > 0`) no se compara contra la base completa: la condición es que **no la exceda**, `Σ ≤ base de la I + 0.01 × n` (igual para el impuesto). Fuera de tolerancia, el `P` no se arma y queda `requiere_atencion` con `fis.complemento.no_concilia`. No hay cierre en el `P`: cada parcialidad se calcula sola. Ejemplo: `I` de 100.00 al 16 % (base 86.21, IVA 13.79) pagada con 33.33, 33.33 y 33.34: bases 28.732759, 28.732759 y 28.741379 (Σ 86.206897 → 86.21) e IVA 4.597241, 4.597241 y 4.598621 (Σ 13.793103 → 13.79): diferencia 0.00, dentro de 0.03. En el primer `P` (parcial, 33.33): base 28.73 ≤ 86.21 + 0.01, así que **no falla**; la igualdad solo se exige en el tercero, que liquida.
5. Valida con `ValidadorDeComplemento` (función pura: sumas, `saldo_insoluto ≥ 0`, parcialidades consecutivas, límites de decimales del estándar, esquema oficial incrustado), pide folio a `IFolios` (`fis.pago`; prefijo de IT-1354 que cabe en la serie del SAT), arma la solicitud y guarda sus bytes (`fis_comprobante_xml` `solicitud`, SPEC-FIS-002 §4), inserta comprobante, pagos, documentos, impuestos, `fis_aplicacion_comprobante` (`ampara`, activo), `fis_comprobante_documento` (`pago`), pasa las aplicaciones a `en_proceso`, encola, bitácora y eventos. Todo o nada.

**Ejemplos de prueba (escritos a mano, L4; PROPUESTA):**
- *Dos parcialidades.* `I` de 1,160.00 (base 1,000.00, IVA 16 % 160.00), `PPD`. Abono de 400.00 el 12 de marzo: parcialidad 1, saldo anterior 1,160.00, pagado 400.00, insoluto 760.00; traslado base **344.827586**, importe **55.172414**. Abono de 760.00 el 20 de abril: parcialidad 2, saldo anterior 760.00, insoluto 0.00; base **655.172414**, importe **104.827586**. Σ bases 1,000.000000 y Σ IVA 160.000000. Avisos: hasta el 5 de abril y el 5 de mayo.
- *Un abono, dos facturas.* Abono de 1,000.00 aplicado a la `I` A (saldo 580.00, 16 %) y a la `I` B (saldo 1,160.00, 16 %) por 580.00 y 420.00: un `P`, un pago de 1,000.00, dos documentos: A base 500.000000 / IVA 80.000000, insoluto 0.00; B base 362.068966 / IVA 57.931034, insoluto 740.00. Traslados del pago: base 862.068966, IVA 137.931034; totales 862.07 y 137.93.
- *Tres clases.* `I` de 2,800.00 (2,320.00 al 16 %, 300.00 al 0 %, 180.00 exenta), abono de 1,000.00: clases 828.57 / 107.14 / 64.29 (SPEC-FIS-004 E2); 16 %: base **714.284483**, IVA **114.285517**; 0 %: base 107.140000, importe 0.000000; exento: base 64.290000.

### 6.4 Envío, cola y reintentos

- Cola de SPEC-FIS-001 §6.1 punto 8 sin cambios de fondo: primero consta `enviando`, después se envía; `NoSeSabe` → `porConfirmar`, nunca se reenvía con otra referencia ni se vuelve a armar sin la prueba del punto 8.
- **Antes del primer envío:** vista previa del proveedor. Si saldo anterior, pagado, insoluto o parcialidad difieren de lo armado: no se envía, `requiere_atencion` con `fis.complemento.vista_previa_no_coincide`. **PROPUESTA.**
- Un `P` a la vez por `I`: la cola no toma un `P` si otro sobre la misma `I` está `enviando` o `porConfirmar` (evita «parcialidad fuera de secuencia»).
- **Timbrado:** aplicaciones a `incorporado`, en la transacción del timbrado. **Rechazo o descarte:** `activo = 0` en documentos y aplicaciones, que vuelven a `pendiente_de_incorporar`; si el rechazo fue por datos, con `requiere_atencion` (no se rearman solas en un bucle).
- **Restauración o corte:** el `P` existe con sus bytes desde la solicitud; la recuperación por referencia es la de SPEC-FIS-002 §6.5 hasta que el proveedor confirme la búsqueda de REP.

### 6.5 Plazo del día 5 — aviso que **no bloquea** (PROPUESTA; DEC-353 punto 2)

- Por cada aplicación `nominativa` sin `P` timbrado, `limite` = fin del 5.º día natural del mes siguiente al de `fecha_pago`, en la zona de la sucursal.
- `fis.complemento.plazo_por_vencer` desde el día 1 de ese mes siguiente; `fis.complemento.plazo_vencido` pasado el límite. En `avisos` de `GET /preparacion` y en la tarea horaria `fis.avisoDeComplemento` (bitácora de tareas), como los avisos de la global.
- Nada se bloquea: ni la venta, ni el cobro, ni la emisión tardía.
- **DEC-360 (respuesta 38):** el `P` emitido después del límite lleva la marca `fuera_de_plazo_ordinario` en `fis_comprobante` y fila en bitácora; aplica también a los complementos de los pagos anteriores de una regularización (SPEC-FIS-001, «Enmienda DEC-360» §6).

### 6.6 Cancelación, corrección y reversa

- **Solo se cancela el último `P` vivo de cada factura** (DEC-356 punto 1, decisión de Ortega). Un `P` se cancela solo si, en **cada** `I` que relaciona, su documento es el de mayor `num_parcialidad` entre los activos; si no, 422 `fis.complemento.no_es_el_ultimo`. Así, al cancelar, el saldo anterior y la parcialidad del `P` siguiente quedan bien definidos (no hay huecos ni saldos que dependan de un `P` intermedio cancelado). Para corregir uno intermedio se cancelan antes los posteriores, del último hacia atrás.
- **Cancelar un `P`** (`POST /comprobantes/{id}/cancelar`, motivo `02` en esta entrega; SPEC-FIS-001 §6.1 punto 13): al acuse, `activo = 0` y sus aplicaciones vuelven a `pendiente_de_incorporar` **retenidas** (`requiere_atencion`, «complemento cancelado; libérelas para reemitir»); no las toma otro `P` hasta `POST /aplicaciones/{id}/liberar`. **PROPUESTA.**
- **Sustituir un `P` (motivo `01`): no se ofrece** (DEC-356 punto 1; decisión de Ortega, validada por el contador según Ortega 2026-12-30). El proveedor restaura el saldo al cancelar (P-11); un sustituto timbrado antes de cancelar el original sería sobrepago ante el proveedor. Se corrige cancelando (02) y reemitiendo; `POST /comprobantes/{id}/sustituir` sobre un `P` responde 422 `fis.comprobante.transicion_no_valida` (CP-FIS-482).
- **Cancelar o sustituir una `I` con `P` vivos:** 422 `fis.comprobante.con_relacionados` con la lista (P-11: el proveedor tampoco lo admite). Primero se cancelan los `P`.
- **Reversa de un abono ya incluido en un `P`** — **PROPUESTA, pendiente de validación del contador** (DEC-353 punto 15):
  - `P` `pendiente` o `porConfirmar`: la reversa se rechaza (`fin.abono.reversa_bloqueada_por_factura_pendiente`, SPEC-FIS-004 §5.1).
  - `P` `timbrado`: la reversa comercial no se bloquea (como DEC-349 punto 5). FIS pasa las aplicaciones a `revertido_tras_incorporar` y marca el `P` con `requiere_atencion` y `fis.complemento.abono_revertido`. **Nada se cancela solo.** Una persona con `fis.factura.cancelar` cancela el `P` (con `por_abono`, el `P` solo contiene ese abono). Si ese `P` no es el último vivo de alguna de sus facturas, **primero se cancelan los posteriores, en orden inverso** (del último hacia atrás; `fis.complemento.no_es_el_ultimo`), y las aplicaciones vigentes de esos posteriores quedan retenidas para reemitirse. Al acuse, las aplicaciones revertidas quedan `revertido` (final) y no se reemiten.
  - Sin `P` todavía: `revertido`, nunca entra.
- **Cancelar la venta en VEN:** ya la impide la `I` viva (`IRestriccionesDeDocumento`); con `P` vivos, el motivo los menciona.

## 7. Validaciones

| Validación | Regla | Respuesta |
|---|---|---|
| Régimen confirmado y `fis.facturar_credito` encendido | DEC-353 puntos 5 y 11 | Sin ellos no hay aplicaciones `nominativa` que emitir ni `I` `PPD` |
| `I` timbrada, `PPD`, `MXN`, del mismo receptor | DEC-353 punto 2; P-11 | `fis.complemento.factura_no_timbrada`, `no_es_ppd`, `receptor_distinto` |
| Una aplicación en un solo `P` vigente | BR-FIS-002 enmendada | Llave `ampara_activo`; 409 `BR-FIS-002` |
| Parcialidad única y consecutiva por `I` | Estándar; P-11 | Llave `relacionado_id, parcialidad_activa`; un `P` en vuelo por `I` |
| `saldo_insoluto ≥ 0`; Σ documentos = monto del pago | Estándar | `fis.complemento.sobrepago`; validador |
| Forma con clave SAT validada | BR-FIS-005 | `BR-FIS-005` como impedimento |
| Valores fijos del `P` vigentes en el catálogo | DEC-353 punto 13 a | `fis.catalogo.no_cargado` |

## 8. Excepciones y recuperación

| Situación | Tratamiento |
|---|---|
| Reintento de la tarea o de `POST /complementos` | La llave `ampara_activo` y `comprobanteId` impiden un segundo `P`; misma respuesta |
| Respuesta perdida del proveedor | `porConfirmar`; consulta antes de reenviar (SPEC-FIS-002 §6.2.1); la misma clave; un solo timbre |
| La `I` se rechaza o se cancela antes del `P` | Las aplicaciones esperan (`fis.complemento.factura_no_timbrada`); si una nueva `I` de la venta se timbra, se relacionan con ella |
| Abono antes de que la `I` se timbre | Espera; el `P` lleva la fecha real del pago |
| Corte a mitad del armado | Todo o nada |
| FIS deshabilitado o PAC caído | Vender, cobrar y revertir siguen; los `P` esperan; los avisos de plazo lo hacen visible |

## 9. Seguridad

- Empresa y sucursal de la sesión o del contexto de la tarea (BR-CORE-001, 002); `aplicacionIds` ajenos son 404.
- Bitácora (BR-CORE-003) en armado, envío, timbrado, rechazo, cancelación, liberación, reversa con `P` vigente y cada vista previa que no coincide.
- Cancelar un `P` usa `fis.factura.cancelar` con su límite por importe (el `monto` del pago; 428 `requiere-autorizacion` sobre el límite, BR-CORE-004).
- Ningún secreto en respuestas, eventos ni bitácora (CP-FIS-75); datos ficticios (DEC-126).

## 10. Pruebas

Integración con MySQL desechable y simulador del proveedor ampliado con las rutas de pagos de P-11 (incluidos sus rechazos 400 y la restauración de saldo al cancelar); `fis.facturar_credito` encendido solo en la prueba. Importes de §6.3 escritos a mano (L4).

**Unitarias**

| Caso | Pasa si |
|---|---|
| CP-FIS-300 | Los tres ejemplos de §6.3, al millonésimo y a centavos en totales |
| CP-FIS-301 | `ValidadorDeComplemento`: Σ documentos ≠ monto, insoluto negativo, parcialidad repetida o con hueco, decimales de más: cada uno falla con su código |
| CP-FIS-302 | 50,000 `I` al azar (16 %/0 %/exento) con 1 a 12 pagos hasta liquidar: Σ `importe_pagado` = total; por tasa, Σ bases y Σ impuestos llevados a centavos difieren de la base y el impuesto del resumen de la `I` en no más de $0.01 por parcialidad (manda la `I`); insoluto final 0.00; en cada `P` parcial, Σ ≤ base de la `I` + 0.01 × n; incluye el ejemplo de 33.33/33.33/33.34 |
| CP-FIS-303 | `limite` del plazo: pago del 31 de enero → 5 de febrero; del 1 de diciembre → 5 de enero del año siguiente; en el cambio de horario, la zona de la sucursal |

**Integración**

| Caso | Se comprueba |
|---|---|
| CP-FIS-310 | Pagos parciales: dos abonos, dos `P` con parcialidades 1 y 2 y saldos del ejemplo |
| CP-FIS-311 | Un abono a dos facturas: un `P`, dos documentos (ejemplo 2) |
| CP-FIS-312 | 150 facturas de un cliente cubiertas por un abono: dos `P` (100 + 50) del mismo abono, parcialidades correctas |
| CP-FIS-313 | Varias tasas (ejemplo 3) |
| CP-FIS-314 | Reintento idempotente del abono, de la tarea y de `POST /complementos`: un `P`, un timbre en el simulador |
| CP-FIS-315 | Respuesta perdida al timbrar el `P`: se recupera; el simulador cuenta un timbre |
| CP-FIS-316 | Vista previa distinta: no se envía; atención con el código |
| CP-FIS-317 | Rechazo 400 por sobrepago: `rechazado`; aplicaciones pendientes con atención; nada se rearma solo |
| CP-FIS-318 | Abono antes de que la `I` se timbre: el `P` sale al timbrarse, con la fecha real del pago |
| CP-FIS-319 | Plazo: aviso por vencer el día 1, vencido el 6; nada se bloquea |
| CP-FIS-320 | Cancelar la `I` con un `P` vivo: 422 `fis.comprobante.con_relacionados` |
| CP-FIS-321 | Cancelar un `P`: aplicaciones retenidas; liberadas, un `P` nuevo con la misma parcialidad; el simulador restaura el saldo |
| CP-FIS-322 | Reversa con `P` `porConfirmar`: rechazada; con `P` timbrado: admitida, `P` con atención, aplicaciones `revertido_tras_incorporar`; al cancelar el `P`, `revertido` y sin reemisión |
| CP-FIS-323 | Abono mixto (una venta `nominativa` y una `publico_general` del mismo cliente): la primera al `P`, la segunda a la global |
| CP-FIS-324 | Venta `pendiente_informacion` con abonos: ningún `P` |
| CP-FIS-325 | Aislamiento por empresa y sucursal en cada ruta |
| CP-FIS-326 | `fis.facturar_credito` apagado o régimen distinto: ningún `P`; todo como hoy |
| CP-FIS-327 | Modo `manual`: la tarea no arma; `POST /complementos` sí; `agrupacion_no_habilitada` con dos abonos |
| CP-FIS-328 | Abono pagado con dos formas de igual importe: impedimento `fis.forma_pago.requerida`; ningún `P` automático; con la forma elegida en `POST /complementos`, un `P` |
| CP-FIS-329 | Abono pagado con saldo a favor: aplicación `en_espera` con `fis.aplicacion.saldo_favor_pendiente` (SPEC-FIS-004); ningún `P` |
| CP-FIS-337 | Conciliación `P` ↔ `I`: (a) `P` que liquida fuera de tolerancia (forzado en la prueba): no se arma, `fis.complemento.no_concilia`; (b) **`P` parcial** de 33.33 sobre la `I` de 100.00 (base 28.73 contra 86.21): **se arma sin error**; (c) `P` parcial cuya Σ excedería la base de la `I` más la tolerancia (forzado): no se arma |

**Concurrencia (orden de DEC-349 punto 4)**

| Caso | Se comprueba |
|---|---|
| CP-FIS-330 | Dos abonos simultáneos a la misma `I`, 50 veces: parcialidades 1 y 2 sin hueco ni repetición; nunca dos `P` en vuelo sobre la misma `I` |
| CP-FIS-331 | Tarea automática y `POST /complementos` a la vez sobre el mismo abono: un `P` |
| CP-FIS-332 | Reversa del abono y armado del `P` a la vez: o el `P` lo incluye y la reversa queda bloqueada, o la reversa gana y no hay `P`; sin interbloqueo |
| CP-FIS-333 | Cancelar la `I` y armar un `P` a la vez: nunca un `P` vivo sobre una `I` cancelada |
| CP-FIS-338 | Orden de bloqueos en el `P`: reversa del abono contra el timbrado, el rechazo y la cancelación concluida del `P`, a la vez, 50 veces cada una: sin interbloqueo; en cada ruta la primera espera es sobre `ven_documento` (`performance_schema.data_lock_waits`); el estado final de las aplicaciones es uno de los de §6.6 |
| CP-FIS-334 | Cancelar el `P` de la parcialidad 1 con la 2 vigente: 422 `fis.complemento.no_es_el_ultimo`; cancelar la 2 y luego la 1: admitido |
| CP-FIS-482 | **Sin sustitución (DEC-356):** `POST /comprobantes/{id}/sustituir` sobre un `P` timbrado responde 422 `fis.comprobante.transicion_no_valida`; no se crea comprobante ni se encola nada; el simulador no cuenta timbre |

**Volumen**

| Caso | Se comprueba |
|---|---|
| CP-FIS-335 | 5,000 abonos en un día: todos los `P` armados en ≤ 10 minutos con la cola del simulador; armar uno, ≤ 1 s |
| CP-FIS-336 | `GET /comprobantes/{id}/pagos` de una `I` con 120 parcialidades en ≤ 1 s |

**Mutaciones que deben morir** (DEC-110: dinero, concurrencia, contratos)

1. Quitar la unicidad `ampara_activo` de la aplicación → CP-FIS-314, 331.
2. Quitar la unicidad de la parcialidad activa, o permitir dos `P` en vuelo por `I` → CP-FIS-330.
3. Calcular el saldo anterior sin restar los `P` activos, o restando los cancelados → CP-FIS-310, 321.
4. Calcular `num_parcialidad` contando los inactivos → CP-FIS-321.
5. Emitir con la `I` `pendiente` o `PUE` → CP-FIS-318, CP-FIS-301.
6. Repartir el impuesto por base en lugar de por total con impuesto, o redondear a dos decimales en el documento relacionado → CP-FIS-300, 313.
7. Enviar sin vista previa o ignorar la diferencia → CP-FIS-316.
8. Rearmar un `P` rechazado o cancelado sin liberación → CP-FIS-317, 321.
9. No bloquear la reversa con el `P` en vuelo, o reemitir tras la reversa → CP-FIS-322.
10. Bloquear la venta o el cobro por el plazo vencido → CP-FIS-319.
11. Partir con más de 100 documentos o mezclar receptores → CP-FIS-312, 327.
12. Tomar `ven_documento` después de `fis_aplicacion` → CP-FIS-332.
13. Usar en el reintento una clave de idempotencia distinta del `id` del `P` → CP-FIS-315.
14. Admitir la cancelación de un `P` intermedio → CP-FIS-334.
15. Conciliar contra la suma de bases a seis decimales sin llevarla a centavos, tomar la del `P` como la que manda, o exigir la igualdad en un `P` parcial → CP-FIS-302, 337.
16. Tocar `fis_aplicacion` en el timbrado o la cancelación del `P` sin tomar antes `ven_documento` → CP-FIS-338.
17. **Sustitución de `P` (DEC-356):** admitir el motivo 01 o `sustituir` sobre un `P` → CP-FIS-482.
18. **Abono rechazado por motivo fiscal (DEC-356):** que el armado o la operación 3 de C7 devuelvan un error que revierta el abono → CP-FIS-477 (SPEC-FIS-004).

## 11. Plan técnico

### 11.1 Piezas

- `Fiscal.Dominio/Complementos/` (armado, `ValidadorDeComplemento`, `ValoresDelComplemento`).
- `Fiscal.Aplicacion/Complementos/` (tarea `fis.complementos`, `POST /complementos`, consultas, avisos).
- Cola: los parciales de `ProcesadorDeCola` (tipo `pago`, uno en vuelo por `I`, vista previa).
- Adaptador del proveedor: operaciones de pagos (enmienda de SPEC-FIS-002, FX9) y simulador.
- Migración de FIS (§4). **No cambia VEN ni FIN** (FIN ya informa por SPEC-FIS-004).

### 11.2 Propuesta de fichas — **NO LANZAR** (sin número; las numera y aprueba el coordinador)

| Orden | Ficha propuesta | Alcance | Reservas probables | Depende de |
|---|---|---|---|---|
| — | IT-1238 → FIS-COB-1 → IT-1348 reescrita → FIS-COB-2 | Ver SPEC-FIS-004 §11.2 | — | — |
| — | IT-1324 → IT-1339 → **IT-1354** | Folios `RFX` | Las suyas | IT-1354 fusionada antes de FIS-PAG-3 |
| 1 | **Enmienda de SPEC-FIS-002 (FX9, solo documento)** | Rutas de pagos de P-11, idempotencia, traducción de rechazos, huecos de dato | `docs/…/SPEC-FIS-002-adaptador-de-timbrado.md` | Esta especificación aprobada |
| 2 | **FIS-PAG-1 Adaptador y simulador de pagos** (compleja) | Capacidad `ComplementoDePago`, tres rutas, rechazos 400, restauración de saldo en el simulador; CP-FIS-315 a 317 a nivel adaptador | `Fiscal.Infraestructura/…/CfdiExpress/` (archivos de pagos), simulador, pruebas del adaptador | Enmienda FX9; disjunta de FIS-COB-3, **puede ir en paralelo** |
| 3 | **FIS-PAG-2 Armado y validador** (compleja, dinero; dominio puro) | §6.3, CP-FIS-300 a 303 | `Fiscal.Dominio/Complementos/` (nuevo), pruebas unitarias nuevas | FIS-COB-1; paralela a FIS-COB-2/3 |
| 4 | **FIS-PAG-3 Emisión, cola, cancelación y reversa** (compleja) | Tablas §4, tarea, rutas §5.1, cola, avisos, §6.6; CP-FIS-310 a 336 | `Fiscal.Aplicacion/Complementos/` (nuevo), parciales de `ProcesadorDeCola`, `Fiscal.Api` (rutas), `database/migrations/fis/` (una nueva), pruebas | FIS-COB-3 (comparten cola y rutas: **no en paralelo**), FIS-PAG-1, FIS-PAG-2, IT-1354 |
| 5 | **FIS-PAG-4 Pantallas** | Pendientes de complemento, pagos de una factura, atención | `src/frontend/…/fiscal/` | FIS-PAG-3 (y tras FIS-COB-4 si comparten carpeta) |

`fis.facturar_credito` se enciende solo después de las cuatro especificaciones de DEC-353 punto 13 (a, b, c, d), la certificación en el ambiente de pruebas del proveedor y DEC-311 (DEC-353 punto 14 vi).

## 12. Preguntas abiertas

**Antes «para el contador»; todas cerradas por DEC-360** (respuestas del 30-dic y resolución (c), regla por omisión parametrizable; se comprueban en la certificación con sus CP-FIS). Ninguna queda pendiente del contador. Toda otra marca «PROPUESTA — pendiente de validación del contador» de esta especificación queda cerrada igual.
1. ~~**Agrupación:** ¿un `P` por abono (propuesta) basta, o se deben agrupar los pagos del mes de un receptor?~~ **Validada por el contador, según Ortega 2026-12-30 (DEC-356):** `por_abono` como modo inicial; el modo agrupado, cuando el contador confirme las disposiciones.
2. **Abono con varias formas de pago:** un pago con la forma de mayor importe (propuesta) o un pago por forma. **Cerrada (DEC-360 c):** un pago por abono con la forma de mayor importe.
3. **Impuestos del pago:** reparto por clase sobre lo pendiente (propuesta, SPEC-FIS-004 §6.3) o factor de proporción de la Guía; decimales. **Cerrada (DEC-360 c):** reparto de SPEC-FIS-004 §6.3 con cierre (A) y mayor residuo.
4. **Reversa de un abono ya incluido en un `P` timbrado:** cancelar el `P` con motivo 02 (propuesta) u otro camino. **Cerrada (DEC-360 c):** cancelación 02 (§6.6).
5. **Saldos iniciales de cartera y anticipos** (SPEC-FIN-001 §14 y §15.13): sin venta en VEN ni `I` en el sistema; ¿se emiten `P` por abonos a facturas `PPD` emitidas fuera del sistema? Hoy no se supone nada y esos abonos no generan `P`. **Cerrada (DEC-360 c):** no generan `P` y se listan.
6. **Pago al vender (enganche) en una venta nominativa a crédito:** ¿`P` por ese importe con la fecha de la venta, tratamiento de anticipo, u otro? **Cerrada (DEC-360 c):** un `P` con la fecha de la venta.
7. **`PUE` o `PPD` para la venta a crédito que se factura ya liquidada** (por ejemplo, el comprador completa sus datos después de pagar, o la primera `I` se rechazó): DEC-347 (3) dice `PPD` y hoy se mantiene; falta confirmar, con DEC-353, si aplica `PUE` cuando todo se cobró antes de facturar, y si los pagos anteriores a la `I` llevan `P`. **Cerrada por DEC-360 (respuesta 38 del contador, 2026-12-30):** se decide al emitir con los abonos confirmados: con saldo, `PPD` y un `P` por cada pago anterior con su fecha, importe y forma reales; ya pagada, `PUE` con la forma de DEC-354 (2), sin `P`.
8. **Egresos (BR-FIS-003) sobre una `I` `PPD`:** ¿reducen el saldo anterior de los `P` siguientes? **Cerrada por DEC-360 (4):** sí; el egreso se emite (relación 03) y el saldo anterior del siguiente `P` descuenta los egresos vigentes; «en espera» solo con un `P` en vuelo.
9. **Abono pagado con saldo a favor** (aplicación de FIN `saldoFavor`): ¿es pago para el `P` y con qué forma? Hoy queda `en_espera` con `fis.aplicacion.saldo_favor_pendiente` (SPEC-FIS-004). **Cerrada por DEC-360 (5):** forma `17` (Compensación) solo para el saldo a favor exigible registrado por FIN.
10. **Aviso del plazo:** desde el día 1 del mes siguiente (propuesta) o con otra anticipación. **Cerrada (DEC-360 c):** desde el día 1 del mes siguiente.
11. **Abonos anteriores a la habilitación de FIS** (DEC-353 punto 10). **Cerrada (DEC-360 c):** no generan `P` y se listan.

**Para el proveedor (pendiente de dato):** varios pagos en un REP; búsqueda de un REP por referencia propia; ruta y motivos de cancelación de un REP; si los egresos entran en su cálculo de saldo; sustitución (motivo 01) de un REP frente a la restauración de saldo.

**Para Ortega:**
12. ~~DEC-353 (13 a) pide contemplar agrupar y sustituir; esta especificación propone `por_abono` sin sustitución.~~ **Decidida (DEC-356 punto 1).** Sigue para Ortega: `fis.complemento_emision` automática por omisión.
13. ~~Cancelar solo el último `P` vivo de cada factura.~~ **Decidida (DEC-356 punto 1).**
14. Sin permisos nuevos (se reutilizan `fis.factura.emitir`, `fis.factura.cancelar` y `fis.comprobante.consultar`).
15. ~~La decisión abierta de DEC-353 punto 15.~~ **Cerrada para la primera versión por DEC-356 (6):** no se admite el descuento; el egreso, en una segunda versión con validación del contador.

## 13. Aprobación

| Aprobador | Fecha | Decisión |
|---|---|---|
| Ortega | — | Pendiente |
| Contador (criterio fiscal, antes del timbrado productivo) | — | Pendiente |
