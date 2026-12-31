# SPEC-VEN-003 — Cancelaciones, devoluciones, anticipos y documentos de otros orígenes

| | |
|---|---|
| Módulo | VEN |
| Entrega | E1 (cancelación y devolución); E2 (anticipos y documentos de otro origen) |
| Estado | **Aprobada** el 2026-12-02 por el dueño del producto (DEC-133) |
| Depende de | SPEC-VEN-001, SPEC-POS-001, SPEC-FIN-001 |
| Decisiones | ADR-007; DEC-050, DEC-051 |

## 1. Objetivo

Corregir ventas sin borrar nada, manejar dinero adelantado sin llamarlo venta, y permitir que otro módulo genere un documento de venta sin duplicar inventario.

## 2. Alcance

Incluye: Cancelación con reversa; devolución total o parcial y cambio; saldo a favor; anticipos (recibir, aplicar, devolver); creación de documentos por cuenta de otro módulo con líneas surtidas por origen; evento de documento pagado.

No incluye: Pedidos y apartados (V1); nota de crédito fiscal (SPEC-FIS-001).

## 3. Requisitos, reglas e historias

| Tipo | Identificadores |
|---|---|
| Requisitos | FR-VEN-009, 010, 013, 014, 015; FR-FIN-011, 012 |
| Reglas | BR-VEN-009 a 013; BR-CORE-005; BR-TAL-012 |
| Historias | US-VEN-009 a 012 |
| Casos de uso | UC-VEN-04, 05, 07 |
| Criterios de aceptación | AC-VEN-08, 09, 10; CP-VEN-52, 53 |

## 4. Entidades y modelo de datos

`ven_cancelacion`, `ven_devolucion`, `ven_devolucion_linea`, `ven_anticipo`, `ven_anticipo_aplicacion`; agrega a `ven_documento`: `origen_tipo`, `origen_id`, `clase`; a la línea: `surtida_por_origen`, `origen_linea_id`, `cantidad_devuelta`. Responsabilidad de cada tabla en `05-data-model/catalogo-tablas.md`; convenciones en `05-data-model/modelo-fisico.md`.

## 5. Contratos de API

Convenciones en `04-architecture/catalogo-api.md` §1.

| Operación | Ruta | Permiso |
|---|---|---|
| Cancelar sin reembolso (documento sin pagos o a crédito) | `POST /ven/documentos/{id}/cancelar` | `ven.venta.cancelar` más autorización |
| Cancelar o devolver con reembolso en caja | `POST /pos/reembolsos` (documento, motivo, líneas si es devolución) | `pos.cobro.registrar` más la autorización de la cancelación o devolución |
| Devoluciones | `POST`, `GET /ven/devoluciones` | `ven.devolucion.registrar` más autorización |
| Anticipos | `POST`, `GET /ven/anticipos`; `POST /{id}/devolver` | `ven.anticipo.recibir` |

### 5.1 Contrato detallado (coordinador, DEC-076 A; contrato primero)

Lo fija el coordinador para que la interfaz y el servidor se construyan en paralelo. No cambia el alcance ni las reglas de §6 a §10. Lo que el servidor descubra que no cuadra se reporta como precisión y no se inventa. Reutiliza sin repetir SPEC-VEN-001 §6.1 (identificadores de la terminal, autorizaciones, redondeo, orden de bloqueo) y SPEC-POS-001 §5.1 (turno, pagos, corte). El diccionario de datos solo detalla `ven_documento`, `ven_documento_linea` y `pos_pago`; el resto (cancelación, devolución, anticipo y sus aplicaciones) se propone aquí a partir de FR-VEN-009, 010, 013 a 015 y FR-FIN-011 y 012, y se confirma al escribir el modelo físico. Las dudas están numeradas al final (T = técnica, N = de negocio). **Donde difiera de la tabla de §5, prevalece esta sección** (ver «Rutas que mueven dinero»).

**Convenciones comunes**
- **Listas:** `{ datos, pagina, tamano, total }`, con tamaño máximo 200. **Sin edición ni borrado:** `PUT`, `PATCH` y `DELETE` sobre cancelaciones, devoluciones y anticipos responden 405 `core.ruta.metodo_no_permitido` (BR-CORE-005). Una devolución mal hecha no se deshace en E1 (duda T9).
- **Idempotencia (regla dura 11):** toda escritura acepta `Idempotency-Key` (1 a 64 caracteres) con las reglas de SPEC-CORE-002 §5.1 y la advertencia de VEN-001 §6.1: se guarda el primer 2xx o 4xx definitivo y no el 428; una clave nueva por cada intento con cuerpo distinto. Además, la terminal genera un identificador por operación (UUID versión 7) que la base impide repetir: `cancelacionId`, `devolucionId`, `anticipoId`, `aplicacionId` y, en los reembolsos, el `pagoId` de cada pago negativo. Un identificador ya usado responde 409 con el registro existente (`ven.devolucion.ya_registrada`, `ven.anticipo.ya_registrado`, `ven.aplicacion.ya_registrada`, `pos.pago.ya_registrado`), aunque el contenido sea igual, sea cual sea la clave. La cancelación es la excepción: con el mismo `cancelacionId` de un documento ya cancelado devuelve lo guardado (catálogo §5).
- **Importes y cantidades:** importes con dos decimales; cantidades y costos con cuatro (`modelo-fisico.md` §2); moneda en campo aparte (MXN en E1). Enumerados en camelCase. Fechas ISO 8601 con zona, fijadas por el servidor (`IReloj`).
- **Aislamiento (regla dura 4):** ninguna ruta ni cuerpo acepta `empresaId`, `sucursalId`, `usuarioId` ni `turnoId`. Un documento, anticipo o devolución de otra sucursal responde 404 `core.no_existe`.
- **Bitácora (BR-CORE-003):** cada cancelación, devolución, reembolso, anticipo recibido, aplicado o devuelto, aplicación de saldo a favor y toda autorización, con motivo, valor anterior y nuevo, sin secretos ni datos de tarjeta.
- **Errores comunes:** 400 `core.peticion_mal_formada`; 401; 403 `core.permiso.denegado` y `core.modulo.deshabilitado`; 404 `core.no_existe`; 409 `core.version_obsoleta`; 422 `core.datos_invalidos` con `detalle: [ { campo, mensaje } ]`; 422 `core.autorizacion.no_valida`; 428 `requiere-autorizacion`. Los datos extra de un error (`importeAReembolsar`, `lineas`, `disponible`) van al nivel del error, no dentro de `detalle`.
- **Núcleo sin giro (regla dura 2):** nada de este contrato es automotriz, de taller ni fiscal. El origen de un documento o de un anticipo viaja como texto opaco `modulo.entidad`. Lo fiscal es solo el evento `ven.devolucion.registrada` y `ven.documento.cancelado`, que FIS consumirá.
- **Dependencias (regla dura 3):** VEN nunca llama a POS. Todo lo que mueve dinero de caja entra por POS, que abre la transacción, llama a VEN y registra los pagos. VEN llama a INV y a FIN por contrato, ambos opcionales (§9 de VEN-001).

**Rutas que mueven dinero (precisa la tabla de §5)**
- VEN no puede recibir ni devolver dinero de caja sin llamar a POS, lo que prohíbe la regla dura 3. Por eso:
  - **Recibir un anticipo** no es `POST /ven/anticipos`: es `POST /pos/cobros` con `documentoTipo: "ven.anticipo"` (POS-001 §5.1 ya lo prevé para E2). `GET /ven/anticipos` y `GET /ven/anticipos/{id}` sí son de VEN.
  - **Cancelar o devolver con dinero que devolver, y devolver un anticipo en dinero:** `POST /pos/reembolsos`.
  - **Sin dinero de caja** (documento sin pagos, a crédito, o resolución en saldo a favor): `POST /ven/documentos/{id}/cancelar`, `POST /ven/devoluciones` y `POST /ven/anticipos/{id}/devolver` (esta última, solo a saldo a favor). Si la operación sí tiene dinero que devolver en caja, responden 422 `ven.operacion.requiere_caja` con `importeAReembolsar` al nivel del error.
- **Rutas que se agregan:** `POST /ven/devoluciones/calcular` (solo lectura), `GET /ven/devoluciones/{id}`, `GET /ven/anticipos/{id}`, `POST /ven/anticipos/{id}/aplicar`, `POST /ven/documentos/{id}/aplicar-saldo-favor` y `GET /pos/reembolsos/pagos-reembolsables`. Se suman a `catalogo-api.md` al cerrar la iteración (duda T5).

**Orden de bloqueo (el mismo en todos los flujos de dinero de VEN-003, FIN-001 y COM-001, para evitar interbloqueos).** 1) el turno de quien atiende (`FOR SHARE`, lo toma POS); 2) el documento de venta (`FOR UPDATE`); 3) anticipos, por identificador; 4) INV: `inv_costo` y luego `inv_saldo`, por identificador; 5) FIN: línea de crédito, documentos por cobrar y saldos a favor, por identificador; 6) el folio; 7) inserciones, bitácora y eventos; 8) los pagos de POS. La venta nueva de VEN-001 toma INV antes que FIN, igual que aquí. **Consecuencia:** como toda corrección de un documento pasa primero por el bloqueo de su fila, dos cajas no pueden devolver ni cancelar el mismo documento a la vez; la segunda espera, ve lo ya devuelto y recibe el error que corresponde.

**Cuánto vale lo devuelto (BR-VEN-007, BR-VEN-013)**
- Todo se calcula con la **copia de lo vendido** de la línea (precio aplicado, descuento, impuestos, costo), nunca con el catálogo vivo. Un cambio de precio posterior no afecta una devolución (BR-CAT-002).
- Por línea, con `vendida`, `devueltaAntes` y `q` (lo que se devuelve ahora): **tope** `q ≤ vendida − devueltaAntes`; si no, 422 `BR-VEN-013` con `lineas: [ { lineaId, vendida, devuelta, devolvible } ]` (AC-VEN-09: «solo queda 1»). `q` es mayor que cero y respeta la fracción de la unidad.
- **Importe de la línea devuelta:** si `devueltaAntes + q = vendida`, es `importe − Σ importes ya devueltos de esa línea` (el resto exacto); si no, `redondear2(importe × q ÷ vendida)`. Así **Σ de lo devuelto de una línea nunca excede su importe y la devolución completa lo agota al centavo**, aunque se haga en varias partes. Los impuestos y la base se reparten igual, con el centavo sobrante en el primer impuesto, de modo que `base + Σ impuestos = importe devuelto` (VEN-001, impuestos y redondeo). El importe de la devolución es la suma de sus líneas.
- **Tope por dinero:** `importeDevuelto acumulado ≤ total` del documento. Es consecuencia del tope por cantidad; un 500 `ERR-INTERNO` si no se cumple, nunca un ajuste.
- **Centavo de ajuste (DEC-179):** ninguna devolución pasa de `total − devuelto`, y la que agota el documento vale exactamente ese resto. La diferencia positiva va a la última línea devuelta; la negativa se reparte de la última hacia atrás sin bajar de 0.00, primero de los impuestos y después de la base; nada queda negativo. Se admite una línea o una devolución de importe 0.00.
- **Descuento de la venta:** la línea devuelve lo que se pagó por ella, ya con su descuento. No hay devolución de «precio de lista».

**Cancelar** (`POST /ven/documentos/{id}/cancelar`, sin dinero que devolver; `ven.venta.cancelar` y autorización `ven.cancelacion.autorizar`; BR-VEN-009)
- **Cuerpo:** `{ cancelacionId, motivoId, observaciones?, autorizacionId?, version }`. `motivoId` es del catálogo `motivos` de CORE con `tipo: "cancelacionVenta"`; sus valores son pendientes del negocio (duda N2). `version` es la del documento que vio la terminal: otra versión, 409 `core.version_obsoleta` (alguien lo cobró o devolvió mientras tanto).
- **Quién y cuándo puede cancelar una venta (duda N1):** el documento debe estar `confirmado`, **sin devoluciones previas** (422 `ven.cancelacion.con_devoluciones`: si ya se devolvió algo, lo que falta se devuelve, no se cancela) y dentro del plazo de cancelación: parámetro `ven.cancelacion_dias` (de la sucursal, días naturales desde la fecha local del documento; **sin valor se entiende solo el mismo día**). Fuera de plazo: 422 `ven.cancelacion.fuera_de_plazo`; ahí corresponde una devolución. **Cancelar y devolver son dos cosas:** la cancelación deshace la venta entera, sin plazo de devolución, sin condición de la pieza y sin saldo a favor por el valor de la mercancía; la devolución es posterior, parcial o total, por línea, con la condición de la pieza.
- **428:** `accion: "ven.cancelacion.autorizar"`; la autorización solicitada guarda `documentoTipo: "ven.documento"` y `documentoId`, que **no viajan en el cuerpo del 428** (SPEC-CORE-002 §5.1; se leen en `GET /core/autorizaciones/{id}`); `valorSolicitado` el `total` del documento, `unidad: "importe"`, `limiteUsuario` el límite del solicitante en `ven.venta.cancelar` (0 si no lo tiene), `motivoRequerido: true`. Se consume en la transacción (VEN-001, T7). Quien solicita no se autoriza a sí mismo (BR-CORE-011).
- **Con restricción de otro módulo:** VEN pregunta a los módulos que lo hayan registrado por `IRestriccionesDeDocumento` (abajo); si alguno responde que no, 422 `ven.documento.cancelacion_bloqueada` con `motivo` al nivel del error. VEN no sabe qué módulo ni por qué (§7: «venta facturada»; duda T3).
- **Efectos en una sola transacción, en el orden de bloqueo de arriba:**
  1. Bloquea el documento. Si está `cancelado`, **repetir con el mismo `cancelacionId` devuelve el 200 guardado**; con otro, 422 `ven.documento.cancelado`.
  2. **Inventario:** una sola llamada a INV `Compensar` por cada movimiento de salida de las líneas con existencias (se consultan por `PorOrigen`), por la cantidad completa y **al mismo almacén de la salida y a su costo original** (DEC-122 punto 5: la entrada compensatoria va al costo del original). Tipo `entrada_devolucion_cliente`, origen `{ tipo: "ven.cancelacion", documentoId: cancelacionId, lineaId: lineaId }` (AC-VEN-08). No se llama a INV por líneas `surtidaPorOrigen` ni por servicios (BR-VEN-011, BR-CAT-005).
  3. **Anticipos aplicados** al documento: la aplicación se revierte y el saldo vuelve al anticipo (no se hace dinero de caja con él). **Saldo a favor aplicado** al documento: se vuelve a registrar como saldo a favor del cliente por el mismo importe.
  4. **Crédito:** FIN cancela el documento por cobrar; si tenía abonos aplicados, esas aplicaciones se revierten y el importe abonado queda como saldo a favor (FIN-001 §5.1).
  5. Guarda `ven_cancelacion` (con `autorizacionId`, motivo, importes) y pasa el documento a `cancelado`, **conservando folio y líneas**; `saldoPorPagar` queda en cero; sube `version`; bitácora; eventos.
  6. En `POST /pos/reembolsos` los pagos negativos se registran después (abajo).
- **Responde 200** `{ cancelacionId, documentoId, folio, estado: "cancelado", importeCancelado, inventario: [ { lineaId, movimientoId } ], reembolsado, saldoFavorGenerado, anticiposRegresados, version }`.
- **Errores propios:** 409 `ven.cancelacion.ya_registrada`; 422 `ven.documento.cancelado`; 422 `ven.cancelacion.con_devoluciones`; 422 `ven.cancelacion.fuera_de_plazo`; 422 `ven.documento.cancelacion_bloqueada`; 422 `ven.operacion.requiere_caja`; 422 `inv.compensacion.excede_original` y `BR-INV-006` (si regresar la pieza deja un saldo por debajo de cero) los emite INV; 422 `ven.cancelacion.motivo_requerido`.

**Devolver**
- **`POST /ven/devoluciones/calcular`** (`ven.devolucion.registrar`; solo lectura, sin idempotencia, sin solicitudes de autorización). **Cuerpo:** `{ documentoId, lineas: [ { lineaId, cantidad, destino?, almacenId? } ], resolucion: "reembolso"|"saldoFavor" }`. **Responde 200:** `{ documentoId, folio, fechaDocumento, diasTranscurridos, plazoDias, fueraDePlazo, lineas: [ { lineaId, vendida, devueltaAntes, devolvible, cantidad, importe, base, impuestos: [ { clave, nombre, tasa, monto } ], destino, almacenDestino? } ], importeDevolucion, desglose: { absorbidoPorSaldoPendiente, absorbidoPorCredito, aResolver, aPagosDeCaja, aSaldoFavorAplicado, aAnticipos }, requiereAutorizacion: [ { accion, valorSolicitado, unidad } ], advertencias, version }`. La terminal lo usa para mostrar cuánto se devuelve y qué se necesita antes de enviar; es lo que alimenta a `GET /pos/reembolsos/pagos-reembolsables`.
- **`POST /ven/devoluciones`** (`ven.devolucion.registrar`; devolución **sin dinero de caja**: resolución `saldoFavor`, o el desglose dejó `aResolver` en cero) y **`POST /pos/reembolsos`** con `tipo: "devolucion"` (con dinero) comparten estas reglas.
  - **Cuerpo de VEN:** `{ devolucionId, documentoId, lineas: [ { lineaId, cantidad, destino, almacenId? } ], resolucion, motivoId, observaciones?, autorizacionIds?: [id], version }`. `motivoId` del catálogo `motivos` con `tipo: "devolucionVenta"` (pendiente del negocio, duda N2). `observaciones` es obligatoria si el motivo lo marca.
  - **Condición de la pieza (`destino`, por línea):** `vendible` (regresa al almacén de la salida original; también se puede indicar `almacenId` vendible de la sucursal), `noVendible` (regresa a un almacén de tipo `noVendible`: el indicado, o el parámetro `ven.almacen_no_vendible`, o el único activo de ese tipo; si no hay uno solo, 422 `ven.almacen.no_definido`) o `noReingresa` (no hay movimiento: la pieza no vuelve a existencia). El destino lo elige la persona; el sistema no juzga la condición (DP-20, duda N4). Una línea `surtidaPorOrigen` o de un concepto sin existencias solo admite `noReingresa` (422 `ven.devolucion.destino_no_valido`; §8: el reingreso físico lo registra el módulo de origen).
  - **A qué costo regresa:** al **costo original de la salida** de esa línea (el `costoUnitario` guardado en ella, que es el movimiento de INV), no al promedio de hoy ni al precio de venta (DEC-122 punto 5). La entrada recalcula el promedio de INV de la sucursal como toda entrada (VEN no lo toca). Una pieza que regresa a `noVendible` entra al costo original y cuenta en el promedio de la sucursal (SC-013: el promedio usa todos los almacenes; duda T1).
  - **Inventario:** una llamada a INV `Compensar` por línea con destino distinto de `noReingresa`, con `cantidad` parcial (INV permite compensar por partes y rechaza si lo acumulado excede el original), tipo `entrada_devolucion_cliente` y origen `{ tipo: "ven.devolucion_linea", documentoId: devolucionId, lineaId }`. Una línea que se devuelve en dos partes produce dos devoluciones, cada una con su origen, y por eso no choca con BR-INV-009. INV no sabe qué almacén es «noVendible» salvo por su tipo; para dirigir la entrada a otro almacén que el de la salida, `Compensar` necesita un `almacenDestinoId` opcional (duda T1).
  - **Fuera de plazo:** `diasTranscurridos` es la diferencia en días naturales entre la fecha local del documento y hoy; `plazoDias` es el parámetro `ven.devolucion_dias` (de la sucursal; BR-VEN-010 y DEC-012 hablan de dos semanas, pero el detalle sigue pendiente, DP-20, duda N3). Con el parámetro sin valor no se revisa el plazo y se avisa en `advertencias`. Fuera de plazo hace falta una segunda autorización de nivel superior (abajo).
  - **Resolución:** `reembolso` o `saldoFavor`. `saldoFavor` exige un cliente identificado (no el «público en general», BR-TER-005): 422 `ven.devolucion.cliente_no_identificado`; y FIN habilitado: 422 `ven.saldo_favor.modulo_no_disponible` (sin FIN solo hay reembolso, `arquitectura-modular.md` §4). **Cambio por otro producto:** no es una operación aparte; es una devolución con `saldoFavor` y una venta nueva que aplica ese saldo (`aplicar-saldo-favor`, abajo), en el mismo acto de la terminal.
  - **Abonos que pasan a saldo a favor** (DEC-219, H-45 A; DEC-228): en una venta a crédito, lo devuelto que excede el adeudo y lo recibido al vender (dinero, saldo a favor aplicado y anticipos) es dinero abonado en FIN y solo se resuelve como saldo a favor. VEN declara ese importe a FIN en la misma transacción (`ICredito.DeclararAbonosASaldoFavorAsync`), y desde entonces los abonos de ese documento no se revierten (FIN-001 §5.1).
  - **Desglose de lo devuelto (en este orden fijo; el resultado cuadra al centavo con `importeDevolucion`):**
    1. `absorbidoPorSaldoPendiente`: lo que aún falta por cobrar del documento (`min(importe, saldoPorPagar)`). Si el cliente todavía no pagó, no hay dinero que devolver.
    2. `absorbidoPorCredito`: lo que aún debe a crédito de ese documento (`min(resto, saldo del documento por cobrar)`, consultado a FIN con `ICredito.SaldoDeDocumentoAsync`). Se descuenta del saldo antes de generar saldo a favor (FIN-001 §6.5). Solo uno de los dos primeros puede ser mayor que cero en un documento.
    3. **El resto** se devuelve de lo que el documento recibió, **en este orden: primero dinero de caja** (`aPagosDeCaja`, sin exceder el pagado neto en caja), **luego saldo a favor aplicado** a este documento (`aSaldoFavorAplicado`, que vuelve a registrarse como saldo a favor) **y luego anticipos aplicados** (`aAnticipos`, que vuelven a su saldo). Nunca se devuelve en dinero más de lo que se pagó en caja por ese documento (duda N5).
    4. De `aPagosDeCaja`: con `resolucion: "reembolso"`, es el dinero que POS devuelve; con `saldoFavor`, se convierte en saldo a favor (`ISaldosFavor.RegistrarAsync`). `aResolver` es esa cantidad.
  - **428 (una por vez, en este orden):** en las dos, `documentoTipo: "ven.documento"` y `documentoId` son de la autorización solicitada y **no viajan en el cuerpo del 428** (SPEC-CORE-002 §5.1; se leen en `GET /core/autorizaciones/{id}`). 1) `accion: "ven.devolucion.autorizar"`, `valorSolicitado` el `importeDevolucion`, `unidad: "importe"`, `limiteUsuario` el límite del solicitante en `ven.devolucion.registrar` (0 si no lo tiene: toda devolución pasa por otra persona, §9); 2) si `fueraDePlazo`, `accion: "ven.devolucion.autorizar_fuera_de_plazo"`, `valorSolicitado` los días de retraso, `unidad: "dias"`, `limiteUsuario: 0` (permiso nuevo de nivel superior, duda T4). `motivoRequerido: true` en las dos. Cada autorización es de un solo uso, para su valor exacto (DEC-125): si la terminal cambia una cantidad, pide otra.
  - **Efectos, en el orden de bloqueo:** bloquea el documento y valida `version`; valida tope por línea (`BR-VEN-013`); calcula importes y desglose; INV `Compensar`; anticipos y saldo a favor que regresan; FIN (`ReducirSaldoDeDocumentoAsync` por `absorbidoPorCredito`; `RegistrarAsync` de saldo a favor por lo que corresponda); folio `ven.devolucion`; inserta `ven_devolucion` y `ven_devolucion_linea` con importes, base, impuestos, destino, almacén, costo y `movimientoId`; actualiza `cantidad_devuelta` de las líneas, `importe_devuelto`, `saldoPorPagar` y `version` del documento; bitácora; eventos.
  - **Responde 201** con `Location: /api/v1/ven/devoluciones/{id}`: `{ id, folio, documentoId, documentoFolio, estado: "registrada", importeDevolucion, desglose, resolucion, lineas: [ { lineaId, cantidad, importe, destino, almacenId, movimientoId } ], saldoFavor: { id, importe }, reembolso, devueltoTotal, version, creadoEn }`. `devueltoTotal` es verdadero si todas las líneas quedaron devueltas por completo; el documento sigue `confirmado` (no hay estado «devuelto» en el diccionario).
  - **Errores propios:** 404 `core.no_existe`; 409 `ven.devolucion.ya_registrada`; 409 `core.version_obsoleta`; 422 `ven.documento.cancelado`; 422 `ven.devolucion.sin_lineas`; 422 `BR-VEN-013` con `lineas`; 422 `ven.devolucion.destino_no_valido`; 422 `ven.almacen.no_definido`; 422 `ven.devolucion.cliente_no_identificado`; 422 `ven.saldo_favor.modulo_no_disponible`; 422 `ven.operacion.requiere_caja`; 422 `ven.devolucion.reembolso_distinto` (en `/pos/reembolsos`, la suma de lo reembolsado no es `aResolver`; trae `aResolver`); 422 `inv.compensacion.excede_original`; 428.
- **`GET /ven/devoluciones?documentoId&folio&clienteId&desde&hasta&pagina&tamano`** y **`GET /ven/devoluciones/{id}`** (`ven.devolucion.registrar` o `rep.ventas.consultar`; el elemento es el de la respuesta de arriba más `autorizaciones` y `registradoPor: { id, nombre }`). Costo y margen solo con `cat.costo.consultar`; sin él se omiten.

**Reembolso en caja** (`POST /pos/reembolsos`; `pos.cobro.registrar` y, según `tipo`, `ven.venta.cancelar`, `ven.devolucion.registrar`, `ven.anticipo.recibir` o `fin.abono.registrar`; más las autorizaciones de la operación). POS-001 §5.1 fijó lo de POS; aquí va el cuerpo.
- **Cuerpo:** `{ tipo: "cancelacion"|"devolucion"|"anticipo"|"abono", operacionId, documentoId?, anticipoId?, abonoId?, motivoId, observaciones?, lineas?, version, reembolsos: [ { pagoId, compensaAPagoId, formaPagoId, importe, referencia? } ], autorizacionIds?: [id] }`. `operacionId` es el `cancelacionId`, `devolucionId`, el de la devolución del anticipo o el de la reversa del abono (FIN-001 §5.1), según el `tipo`. Para `devolucion`, `lineas` y `resolucion` implícita `reembolso` son los de arriba; para `cancelacion`, no hay `lineas`. Cada reembolso nombra el pago original que compensa.
- **Orden dentro de la transacción de POS:** 1) turno abierto **del usuario de la sesión** (el turno actual de quien atiende, aunque el de la venta ya esté cerrado, §8): 422 `BR-POS-001`, o 422 `pos.turno.de_dia_anterior`; 2) forma y referencia de cada reembolso (422 `pos.pago.forma_no_valida`; un reembolso electrónico lleva `referencia`, 422 `BR-POS-002`); 3) llama a VEN (`ICancelacionDeVentas` o `IDevolucionDeVentas`, con `importeReembolsado` = suma de los reembolsos), que bloquea el documento y hace todo lo de arriba; si la suma no es lo que VEN calculó (`aResolver`, o el pagado neto en caja en una cancelación), 422 `ven.devolucion.reembolso_distinto` o `ven.cancelacion.reembolso_distinto` con el importe esperado y **todo se revierte**; 4) con el documento ya bloqueado, POS bloquea los pagos originales (por identificador) y verifica por cada uno que `importe ≤ reembolsable`, donde `reembolsable = importe − cambio − Σ reembolsos que ya lo compensan`: 422 `pos.reembolso.excede_pagado` (con `pagoId` y `reembolsable` al nivel del error); 5) registra los pagos negativos; 6) publica `pos.pago.devuelto`.
- **Reglas del dinero:**
  - **Nunca más de lo pagado:** el tope es doble, por documento (el pagado neto en caja que VEN conoce) y por pago original (lo que POS conoce). Como todo reembolso de un documento pasa por el bloqueo de su fila, dos reembolsos simultáneos del mismo pago no pueden pasar los dos.
  - **Misma forma de pago:** un reembolso devuelve en la forma del pago original (`formaPagoId` igual a la del `compensaAPagoId`); otra forma es 422 `pos.reembolso.forma_no_permitida` (duda N6). Una cancelación reembolsa **todos** los pagos del documento, cada uno hasta su `reembolsable`.
  - **En qué turno:** en el turno abierto de quien atiende (el cajero que devuelve), nunca en el del cobro original. El pago negativo lleva `turnoId` de ese turno, `pagadoTipo: "ven.documento"` y `compensa_a_id`. Entra en el esperado del corte como devolución (POS-001, «Efectivo esperado y diferencia»).
  - **Efectivo:** un reembolso en efectivo no puede exceder el efectivo esperado del turno: 422 `pos.reembolso.excede_efectivo`, sin revelar el monto (corte ciego); el supervisor registra una entrada de caja (`pos.movimiento.registrar`) y se reintenta con una clave nueva.
  - El pago original no se edita ni cambia de estado: «devuelto» se deriva de sus compensaciones (duda T6).
- **Responde 201:** `{ tipo, operacionId, documentoId, folio, importeAReembolsar, reembolsos: [ { pagoId, compensaAPagoId, formaPagoId, importe, referencia } ], turnoId, resultado }`, con `resultado` igual a la respuesta de VEN (200 de cancelar o 201 de devolver). Publica además los eventos de VEN.
- **`GET /pos/reembolsos/pagos-reembolsables?documentoTipo&documentoId`** (`pos.cobro.registrar`): `{ pagos: [ { pagoId, formaPagoId, descripcion, importe, cambio, reembolsado, reembolsable, turnoId, referencia } ], turnoActual: { abierto, deDiaAnterior } }`. Sin esperado ni montos del corte. Es lo que la terminal muestra para armar `reembolsos`.

**Saldo a favor y su aplicación** (FIN guarda el saldo; VEN lo aplica a un documento)
- **`POST /ven/documentos/{id}/aplicar-saldo-favor`** (`ven.venta.crear`). **Cuerpo:** `{ aplicacionId, importe, version }`. Aplica el saldo a favor **del cliente del documento**, del más antiguo al más reciente, hasta `importe`. **Efecto:** bloquea el documento (exige `confirmado`, `importe ≤ saldoPorPagar`), llama a `ISaldosFavor.AplicarAsync` (FIN bloquea las filas de saldo por identificador y rechaza si no alcanza), baja `saldoPorPagar` y publica `ven.documento.pagado` si llega a cero. No pasa por caja ni por el turno: no es un pago. **Responde 200** `{ documentoId, folio, aplicado, saldoPorPagar, saldoFavorRestante, pagado, version }`. **Errores:** 422 `ven.documento.sin_saldo` y `ven.documento.pago_excede_saldo` (de VEN-001); 422 `ven.saldo_favor.insuficiente` con `disponible` al nivel del error; 422 `ven.saldo_favor.cliente_no_identificado`; 422 `ven.saldo_favor.modulo_no_disponible`; 409 `ven.aplicacion.ya_registrada`.
- **Cómo se paga una venta con saldo a favor:** la venta se confirma como documento pendiente de cobro (`POST /ven/documentos`), se aplica el saldo y el resto se cobra por `POST /pos/cobros` (duda T7: VEN-001 no tiene un campo de aplicaciones en el cuerpo de la confirmación y no se cambia aquí).

**Anticipos** (E2; FR-VEN-013, FR-FIN-011, BR-VEN-012; DEC-051)
- **Objeto (`Anticipo`):** `{ id, folio, clienteId, cliente: { id, nombre }, origen: { tipo, id }?, importe, aplicado, devuelto, saldo, estado: "vigente"|"aplicado"|"devuelto", moneda, version, creadoEn }`. `saldo = importe − aplicado − devuelto`, siempre derivado de `ven_anticipo_aplicacion` (filas de tipo `aplicacion` y `devolucion`, que no se editan; una reversa es otra fila). Un anticipo no es una venta: no tiene folio de venta, no mueve inventario y no se factura al recibirse en este contrato (lo fiscal, si lo hay, es de FIS).
- **Recibir** (`POST /pos/cobros`, `documentoTipo: "ven.anticipo"`, `documentoId` = `anticipoId`; `pos.cobro.registrar` y `ven.anticipo.recibir`): cuerpo de POS-001 más `anticipo: { importe, clienteId, origenTipo?, origenId?, motivoId?, observaciones? }`. El cliente es obligatorio y no puede ser el «público en general»: 422 `ven.anticipo.cliente_no_identificado`. `anticipo.importe` es el importe del anticipo, mayor que cero y no mayor que `Σ pagos`; el **cambio** es `Σ pagos − anticipo.importe` y sigue las reglas de cambio de un cobro de POS-001 (DEC-188). POS abre la transacción, valida el turno y los pagos como en un cobro, llama a `IAnticipos.RecibirAsync` (VEN crea el anticipo con folio `ven.anticipo` y publica `ven.anticipo.recibido`) y registra los pagos con `pagadoTipo: "ven.anticipo"`. Responde 201 con la respuesta de un cobro y `anticipo: { id, folio, importe, saldo }`. `origenTipo` y `origenId` son opacos; con ellos, el anticipo se aplica solo a documentos de ese origen; sin ellos, a cualquier documento del cliente.
- **Aplicar** (`POST /ven/anticipos/{id}/aplicar`; `ven.anticipo.recibir`): `{ aplicacionId, documentoId, importe, version }`. Bloquea el documento, luego el anticipo (orden de arriba). Exige: documento `confirmado` y del mismo cliente; mismo origen si el anticipo lo tiene (422 `ven.anticipo.origen_distinto`); `importe ≤ saldo del anticipo` (422 `ven.anticipo.saldo_insuficiente` con `saldo`) y `importe ≤ saldoPorPagar` del documento (422 `ven.documento.pago_excede_saldo`). Baja el saldo del documento, publica `ven.anticipo.aplicado` y, si el documento llega a cero, `ven.documento.pagado`. Una aplicación no pasa por la caja. 200 `{ anticipoId, documentoId, aplicado, saldoAnticipo, saldoPorPagar, pagado, version }`.
- **Aplicación automática:** `IDocumentosPorOrigen.CrearAsync` recibe `anticiposAAplicar: [ { anticipoId, importe } ]`; aplica cada uno en la transacción de la creación del documento (el mismo cuerpo de validaciones). La terminal de caja, al cobrar un documento, muestra los anticipos disponibles del cliente (`GET /ven/anticipos?clienteId&conSaldo=true`) y llama a `aplicar` antes de cobrar el resto.
- **Devolver** (el cliente desiste; `ven.anticipo.recibir` para solicitar y autorización `ven.anticipo.autorizar`, duda T4): con dinero, `POST /pos/reembolsos` con `tipo: "anticipo"`, `anticipoId`; sin dinero (a saldo a favor), `POST /ven/anticipos/{id}/devolver`. **Cuerpo:** `{ devolucionId, importe, motivoId, observaciones?, autorizacionId?, version }`; `importe` mayor que cero y no mayor que el saldo (422 `ven.anticipo.saldo_insuficiente`). **Devolución total, parcial o retención:** el contrato permite devolver una parte; **lo que no se devuelve sigue como saldo vigente** hasta aplicarse o devolverse; la **retención** como cobro o ingreso no está definida y no se construye (duda N7). Con dinero, el tope es lo pagado en caja por ese anticipo (`pagos-reembolsables` con `documentoTipo: "ven.anticipo"`). 428: `accion: "ven.anticipo.autorizar"`, `documentoTipo: "ven.anticipo"`, `documentoId`, `valorSolicitado` el importe a devolver, `unidad: "importe"`, `limiteUsuario: 0`. Publica `ven.anticipo.devuelto`. Un anticipo `aplicado` por completo ya no se devuelve.
- **Anticipo y cancelación de la venta:** si el documento cancelado tenía aplicaciones, regresan al saldo del anticipo (arriba); no se convierten en dinero.
- **Saldo de anticipos (FR-FIN-011):** lo da VEN (`GET /ven/anticipos?clienteId&conSaldo`); FIN no lo duplica ni depende de VEN. La pestaña de crédito de la ficha del cliente lo muestra por `ISeccionHistorialTercero` (duda T8).

**Documento por cuenta de otro módulo** (`IDocumentosPorOrigen`; SPEC-TAL-004 §5.2; BR-VEN-011, BR-TAL-012). No es HTTP; lo llama TAL dentro de su propia transacción.
- **`CrearAsync(CrearDocumentoPorOrigenComando)` → `Resultado<DocumentoPorOrigenCreado>`.** **Comando:** `{ documentoId, clienteId, origen: { tipo, id }, clase: "principal"|"complementario", lineas: [ { lineaId, conceptoId, descripcion?, cantidad, precioAplicado, descuento?, surtidaPorOrigen, origenLineaId, firme?, costoUnitario? } ], anticiposAAplicar?, totalEsperado, claveIdempotencia }`. **Resultado:** `{ documentoId, folio, total, saldoPorPagar, yaExistia, anticiposAplicados }`. `firme?` es la copia firme: `{ listaPrecioId, precioLista, precioConvenido?, descuentoTipo, descuentoPorcentaje, preciosConImpuesto, impuestos }` (SC-026).
- **El documento nace `confirmado` y pendiente de cobro**, sin salida de INV por las líneas `surtidaPorOrigen` y por los servicios; las líneas con existencias que **no** son surtidas por origen sí piden su salida a INV como en una venta de mostrador. VEN aplica sus reglas de impuestos y redondeo (con `precioAplicado`, o con la copia de `firme`); no recalcula descuentos con el algoritmo (el precio ya viene decidido por el presupuesto autorizado) pero **sí recalcula el total y lo compara con `totalEsperado`**: 422 `ven.calculo.desactualizado`.
- **Copia firme y costo (SC-026).** Con `firme`, el importe sale de la copia guardada, al centavo de lo autorizado; `precioAplicado` y `descuento` no intervienen en el importe, solo en la huella que reconoce una repetición. Sin `firme`, `precioAplicado` es un precio convenido: solo conceptos sin existencias y sin `descuento`. `costoUnitario` solo con `surtidaPorOrigen`.
- **Idempotencia:** hay como máximo un documento **confirmado** por `(empresa, sucursal, origen.tipo, origen.id, clase)`; los cancelados no cuentan, para poder cerrar de nuevo, y las conversiones de cotización quedan fuera. Repetir la creación devuelve el documento existente con `yaExistia: true` y 200, sin duplicar folio ni salidas; con líneas o importes distintos, 422 `ven.documento_por_origen.con_datos_distintos`. Dos documentos `principal` confirmados para el mismo origen son imposibles por la llave (BR-TAL-012), también si entran a la vez. Un `complementario` es otro documento del mismo origen.
- **Errores:** 422 `ven.cliente.no_valido` o `ven.cliente.bloqueado`; 422 `ven.concepto.inactivo`; 422 `ven.documento.sin_lineas`; 422 `ven.anticipo.*` (los de «Aplicar»); 404 `core.no_existe`. VEN no emite 428: la autorización de lo que sale de política la resuelve el módulo de origen.

**Contratos en proceso** (`Ventas.Contratos`; no son HTTP; los llaman POS, TAL, FIS, TER y la tarea de FIN dentro de la transacción de quien los llama; VEN nunca llama a POS)

| Contrato | Firma (entrada → salida) | Efecto y reglas |
|---|---|---|
| `ICancelacionDeVentas` | `CancelarAsync(CancelarVentaComando)` → `Resultado<VentaCancelada>` | El comando es el cuerpo de «Cancelar» más `importeReembolsado` y `turnoId` opaco que pone POS. Hace los pasos 1 a 5; participa de la transacción en curso y nunca abre otra. Las excepciones de regla llevan el `codigo` de HTTP y `AutorizacionRequerida` la traduce el canal a 428 |
| `IDevolucionDeVentas` | `CalcularAsync(CalcularDevolucionPeticion)` → `CalculoDevolucion`; `RegistrarAsync(RegistrarDevolucionComando)` → `Resultado<DevolucionRegistrada>` | El cálculo es el de «Calcular», de solo lectura. El registro es el cuerpo de «Devolver» más `importeReembolsado`. Con `importeReembolsado` distinto de `aResolver` en resolución `reembolso`, falla con `ven.devolucion.reembolso_distinto` |
| `IAnticipos` | `RecibirAsync(RecibirAnticipoComando)` → `AnticipoRecibido`; `AplicarAsync(anticipoId, aplicacionId, documentoId, importe)` → `AplicacionDeAnticipo`; `DevolverAsync(DevolverAnticipoComando)` → `AnticipoDevuelto`; `ConsultarAsync(clienteId, origen?)` → `Anticipo[]` | `RecibirAsync` lo llama POS; `AplicarAsync`, TAL y la ruta HTTP; `DevolverAsync`, POS (con `importeReembolsado`) o la ruta HTTP. Idempotentes por `anticipoId` y `aplicacionId`. Las reglas son las de «Anticipos» |
| `IDocumentosPorOrigen` | `CrearAsync(CrearDocumentoPorOrigenComando)` → `Resultado<DocumentoPorOrigenCreado>` | El de la sección anterior |
| `ISaldoDeDocumentos` | `BloquearAsync(documentoId)` → `SaldoDeDocumentoDeVenta?`; `ConsultarVariosAsync(documentoIds)` → `SaldoDeDocumentoDeVenta[]`; `PasarSaldoACreditoAsync(documentoId, autorizacionCreditoId?)` → `Resultado<SaldoPasadoACredito>` | Lo llama el módulo de origen dentro de su transacción. Bloquear toma el documento `FOR UPDATE`; consultar no bloquea; pasar a crédito crea el documento por cobrar en FIN por todo el saldo, deja el saldo en cero y publica `ven.documento.pagado` (SPEC-TAL-004 T4; SC-026) |
| `IRestriccionesDeDocumento` | `PuedeCancelarAsync(documentoId)` → `{ permitido, motivo? }` | VEN la define y la implementan los módulos que tengan algo que resolver antes de cancelar un documento (FIS, por ejemplo); VEN solo conoce el contrato. Sin implementaciones, siempre permitido. Solo lectura |
| `IPagosDeDocumento` (de VEN-001) | Se agrega `RevertirAsync(documentoId, pagoId, importe)` → `{ saldoPorPagar, pagadoNeto }` | Resta lo reembolsado del pagado neto en caja de un documento ya bloqueado por la operación en curso; no se llama fuera de «Cancelar» y «Devolver». Idempotente por `pagoId` |

Llamados por VEN: INV `Compensar`, `PorOrigen` y `RegistrarSalidas`; FIN `ICredito` (`SaldoDeDocumentoAsync`, `ReducirSaldoDeDocumentoAsync`, `CancelarDocumentoPorCobrarAsync`) e `ISaldosFavor` (`RegistrarAsync`, `AplicarAsync`, `RevertirAplicacionAsync`), con las firmas de FIN-001 §5.1. Sin INV, VEN no mueve existencias y las devoluciones son solo `noReingresa`; sin FIN, solo hay reembolso (§9 de VEN-001).

**Eventos publicados** (sobre y reglas comunes en `catalogo-api.md` §7; completados por DEC-139). Todos en la transacción de la operación: la de VEN si no hay dinero de caja, la de POS en `POST /pos/reembolsos` y `POST /pos/cobros`, la del módulo de origen en `IDocumentosPorOrigen`. `SaldosDeDocumento` es el grupo de VEN-001.

- **`ven.documento.cancelado`.** Al guardar la cancelación y el documento (paso 5), después de los eventos de INV y FIN y antes de los pagos negativos de POS.
  - `{ documentoId, folio, clienteId, total, estado: "cancelado", motivoId, cancelacionId, importeReembolsado, saldoFavorGenerado, autorizacionId, turnoId, …SaldosDeDocumento, version, creadoEn }`. `total` es también `ven_cancelacion.importe`; `creadoEn` es el de la cancelación.
- **`ven.devolucion.registrada`.** Al guardar la devolución, sus líneas y el documento, después de los eventos de INV y FIN.
  - `{ devolucionId, folio, folioSerie, folioNumero, documentoId, documentoFolio, clienteId, moneda, preciosConImpuesto, motivoId, resolucion, importeDevolucion, aResolver, importeReembolsado, aCredito, aSaldoFavor, autorizacionId, autorizacionPlazoId, turnoId, creadoEn, lineas: [ LineaDevuelta ], documento: { estado, …SaldosDeDocumento, version } }`.
  - `LineaDevuelta`: `{ devolucionLineaId, lineaId, conceptoId, cantidad, cantidadDevuelta, importe, base, impuestos: [ { clave, nombre, tasa, monto } ], destino, almacenId, costoUnitario, movimientoId }`. `cantidadDevuelta` es el acumulado de la línea vendida. `almacenId` y `movimientoId` van en `null` con `noReingresa`.
  - `aCredito` es `importe_credito` y `aSaldoFavor`, `importe_saldo_favor`. Trae los importes con su desglose para que FIS arme la nota de crédito sin consultar a VEN ni recalcular (BR-FIS-003; el evento no lleva datos fiscales).
- **`ven.documento.saldo_actualizado` y `ven.documento.pagado`** (VEN-001): también al aplicar un anticipo (`causa.tipo: "anticipo"`) o un saldo a favor (`"saldoFavor"`): `pagado` si el saldo llega a cero, `saldo_actualizado` si no. Si `IPagosDeDocumento.RevertirAsync` vuelve a guardar el documento después de `cancelado` o `devolucion.registrada`, publica `saldo_actualizado` con causa `"reembolso"`, sea cual sea el saldo: un reembolso nunca publica `pagado`. Si esos eventos ya llevaban los valores finales y la fila no cambia, no publica nada.
- **Anticipos (E2):**

| Evento | Cuándo | Cuerpo |
|---|---|---|
| `ven.anticipo.recibido` | `IAnticipos.RecibirAsync`, en la transacción de POS | `{ anticipoId, folio, folioSerie, folioNumero, clienteId, origen: { tipo, id } \| null, importe, saldo, moneda, version, creadoEn }` |
| `ven.anticipo.aplicado` | Cada aplicación: por ruta, por `AplicarAsync` o al crear un documento por origen. Antes del evento de saldo del documento | `{ anticipoId, folio, clienteId, origen, importe, saldo, version, aplicacion: { aplicacionId, tipo: "aplicacion", documentoId, importe, compensaAId: null, creadoEn } }` |
| `ven.anticipo.regresado` | Cada aplicación que se revierte, toda o en parte, al cancelar o devolver el documento. Antes de `cancelado` o `devolucion.registrada` | El mismo cuerpo; la fila de `aplicacion` es la reversa, con `compensaAId` |
| `ven.anticipo.devuelto` | Devolución al cliente, en dinero (transacción de POS) o a saldo a favor (la de VEN) | El mismo cuerpo, con `aplicacion.tipo: "devolucion"` y `documentoId: null` |

  En los tres últimos, `importe` es el del anticipo, `aplicacion.importe` el del movimiento y `saldo` el que queda.
- POS publica `pos.pago.devuelto` por cada reembolso (POS-001). FIN publica los suyos (FIN-001).

**Datos que el modelo no guarda y por eso no viajan o no se pueden reconstruir desde las tablas** (pendientes del coordinador): `observaciones` de la cancelación y de la devolución (el cuerpo HTTP las recibe; `ven_cancelacion` y `ven_devolucion` no tienen columna); el turno de la cancelación y de la devolución (`turnoId` ya estaba en el evento, pero no hay columna; con dinero se obtiene del pago); el motivo, las observaciones y la autorización al recibir o devolver un anticipo.

**Si se pierde la respuesta (cada operación de dinero)**
1. **Misma clave y mismo cuerpo:** se devuelve la respuesta guardada, con el mismo código y cuerpo, sin tocar inventario, saldos ni caja.
2. **Sin la clave** (la terminal reinició): la terminal guarda en su diario local, **antes** de enviar, la clave, el identificador de la operación y los `pagoId` de los reembolsos. Consulta según la operación:
   - cancelación: `GET /ven/documentos/{documentoId}`; `estado: "cancelado"` y `cancelacion.id` igual al suyo significa que se canceló y se reembolsó (imprime, no reenvía);
   - devolución: `GET /ven/devoluciones/{devolucionId}`; 200 es que se registró; 404, que no;
   - reembolso en caja: `GET /pos/pagos/{pagoId}` (POS-001); 200 significa que **el dinero ya se devolvió** y no se devuelve de nuevo;
   - anticipo recibido: `GET /ven/anticipos/{anticipoId}` y `GET /pos/pagos/{pagoId}`; los dos 200 son un cobro completo;
   - aplicación de anticipo o de saldo a favor: `GET /ven/documentos/{id}` (el saldo) y la lista de aplicaciones del anticipo.
3. **Con clave nueva:** en devolución, anticipo y aplicación, el identificador de la operación ya existente responde 409 con el registro; la terminal lo toma como éxito. En cancelación, el mismo `cancelacionId` sobre el documento ya cancelado devuelve 200 con lo guardado (`CancelarVenta.cs:53-55`), sin reembolsar ni mover inventario de nuevo. Un identificador **nuevo** sobre un documento que ya se canceló o se devolvió por completo responde 422 (`ven.documento.cancelado`, `BR-VEN-013`), nunca una segunda devolución.
4. **Una operación de dinero nunca queda a medias:** el movimiento de inventario, el saldo y el pago negativo están todos o ninguno. Un 428 o un 422 se reenvía sin efecto.
5. La respuesta guardada por la clave dura lo que fije CORE (24 horas); el 409 por identificador no caduca (VEN-001, T8).

**Permisos y parámetros.** Permisos de VEN (los declara el módulo, como en IT-018; de `permisos.md`): `ven.venta.cancelar`, `ven.cancelacion.autorizar`, `ven.devolucion.registrar`, `ven.devolucion.autorizar`, `ven.anticipo.recibir`; propuestos por este contrato, que no están en `permisos.md` (duda T4): `ven.devolucion.autorizar_fuera_de_plazo` y `ven.anticipo.autorizar`. Roles de origen de los anticipos (DEC-204, D-04):

| Permiso | Administrador de empresa | Gerente de sucursal | Supervisor | Cajero |
|---|---|---|---|---|
| `ven.anticipo.recibir` (recibir, aplicar y solicitar la devolución) | Sí | Sí | Sí | Sí |
| `ven.anticipo.autorizar` (autorizar la devolución pedida por otra persona) | Sí | Sí | Sí | No |

Parámetros propuestos (los códigos no están en el expediente): `ven.devolucion_dias`, `ven.cancelacion_dias`, `ven.almacen_no_vendible`; sin valor sembrado ninguno.

**Pendientes del contrato**
- **T1.** `Compensar` de INV no recibe almacén: una entrada compensatoria regresa al almacén de la salida. Para devolver a un almacén `noVendible` hace falta un `almacenDestinoId` opcional (solo en entradas compensatorias). Recomendación: agregarlo al contrato de INV (archivo de otra iteración); mientras no, `noVendible` y almacén distinto responden 422 `ven.devolucion.destino_no_valido`. Además, el promedio de INV usa todos los almacenes (SC-013): una pieza dañada que regresa a `noVendible` a su costo sube la existencia y se promedia con lo vendible; aceptable, pero queda por escrito.
- **T2.** Tablas y columnas para el modelo físico: `ven_cancelacion` (`id`, `documento_id`, `motivo_id`, `autorizacion_id`, `importe`, `importe_reembolsado`, `saldo_favor_generado`, `creado_por`); `ven_devolucion` (`folio`, `resolucion`, `importe`, `importe_reembolsado`, `importe_saldo_favor`, `importe_credito`, `autorizacion_id`, `autorizacion_plazo_id`); `ven_devolucion_linea` (`linea_id`, `cantidad`, `importe`, `base`, `destino`, `almacen_id`, `costo_unitario`, `movimiento_id`) más una tabla hija de impuestos devueltos (como `ven_documento_linea_impuesto`, SC-015); `ven_anticipo` (`folio`, `cliente_id`, `origen_tipo`, `origen_id`, `importe`) y `ven_anticipo_aplicacion` (`tipo`, `documento_id`, `importe`, `compensa_a_id`); en `ven_documento`: `importe_pagado`, `importe_anticipos`, `importe_saldo_favor`, `importe_devuelto` y los de VEN-001 T6 y T11 (`importe_a_credito`); en `ven_documento_linea`: `cantidad_devuelta` (ya está). **Identidad que la aplicación garantiza** (no es restricción de base): `saldoPorPagar = total − importeDevuelto − pagado − anticipos − saldoFavor − crédito vigente`, nunca negativo. Llaves únicas: `(sucursal, devolucion_id)`, `(sucursal, cancelacion_id)`, `(documento_id)` en `ven_cancelacion`, `(sucursal, folio)`.
- **T3.** §7 pide resolver «lo fiscal» antes de cancelar, pero VEN no puede conocer a FIS (regla dura 2). Recomendación: el contrato `IRestriccionesDeDocumento`, que implementa FIS; mientras FIS no exista, siempre permitido.
- **T4.** Autorizaciones sin permiso en `permisos.md`: fuera de plazo (nivel superior) y devolución de anticipo. Recomendación: `ven.devolucion.autorizar_fuera_de_plazo` (gerente y administrador) y `ven.anticipo.autorizar` (supervisor, gerente y administrador). Sin esos permisos, ni siquiera el gerente podría autorizar. **Resuelto para `ven.anticipo.autorizar` por DEC-204 (D-04):** supervisor, gerente y administrador.
- **T5.** Rutas que no están en §5 y se agregan al catálogo de API al cerrar la iteración (ver «Rutas que mueven dinero»).
- **T6.** `pos_pago.estado` tiene `devuelto` en el diccionario. Recomendación: no actualizar la fila del pago original: «devuelto» se deriva de sus compensaciones y el estado se usa solo en las respuestas; así los pagos son solo de inserción.
- **T7.** El cuerpo de la confirmación de VEN-001 no admite aplicar saldo a favor ni anticipos al confirmar. Recomendación: no cambiarlo; confirmar, aplicar y cobrar el resto son tres llamadas, cada una completa; si falla una, el documento queda pendiente de cobro.
- **T8.** FIN-001 §2 incluye «saldo de anticipos (consulta)» y FIN solo depende de TER. Recomendación: VEN aporta el saldo por `ISeccionHistorialTercero` y por `GET /ven/anticipos`.
- **T9.** Una devolución mal capturada no tiene reversa en E1. Recomendación: no construirla; se corrige con una venta nueva y un ajuste autorizado de inventario, y la nota de crédito sigue su curso en FIS.
- **T10.** `GET /ven/documentos/{id}` (VEN-001) debe traer `cancelacion: { id, motivo, canceladoEn }` y `devuelto: { importe, total: bool }` para la recuperación de la respuesta perdida.
- **N1.** Hasta cuándo se puede cancelar una venta (el mismo día, o los días que diga el negocio) y desde cuándo solo se devuelve. Recomendación: **el mismo día**; después, devolución. Fuente: AC-VEN-08 («pago en el turno actual»), BR-VEN-009; no hay plazo en las fuentes.
- **N2.** Lista de motivos de cancelación, devolución y devolución de anticipo. Recomendación: que los dé el negocio; ninguno se siembra.
- **N3.** Días de plazo de devolución y desde qué fecha cuentan. Recomendación: 14 días desde la fecha de la venta (BR-VEN-010, DEC-012: «dos semanas», alcance impreciso, DP-20); queda en el parámetro hasta que el negocio lo confirme.
- **N4.** Quién decide si la pieza regresa a la venta o va a no vendible, y qué piezas no se aceptan (eléctricas, ya instaladas). Recomendación: el cajero con el supervisor, línea por línea; ninguna regla automática hasta que el negocio diga cuáles (DP-20).
- **N5.** Si el cliente pagó con tarjeta, ¿se le devuelve a la tarjeta o en efectivo? Recomendación: en la misma forma en que pagó; cambiarla requiere decisión del dueño.
- **N6.** Devolución parcial de una venta pagada con varias formas de pago: cuál se devuelve primero. Recomendación: en el orden en que se cobraron, cada forma hasta lo que pagó.
- **N7.** Si el cliente desiste de un anticipo: devolución total, parcial o retención (§12.2). Recomendación: solo devolver; si el negocio retiene algo, que lo diga y se agrega como operación con autorización.
- **N8.** ¿Un cliente puede cambiar una pieza por otra sin salir del saldo a favor? Recomendación: sí, es una devolución con saldo a favor más una venta nueva; si el cliente prefiere el dinero, reembolso.
- **N9.** Venta cancelada de un documento que quedó pendiente de cobro (VEN-001 N8): la mercancía regresa y no hay reembolso; no necesita turno de caja. Recomendación: así, con autorización.

## 6. Flujos

1. Cancelación: autorización; VEN pide a INV compensar cada salida (salvo líneas surtidas por origen) y a FIN cancelar el documento por cobrar; el documento queda cancelado con su folio. Si hay dinero que devolver, la operación entra por la caja: POS abre la transacción, llama a VEN para cancelar y registra la devolución de los pagos en el turno actual. VEN nunca llama a POS.
2. Devolución: por folio; valida plazo y cantidades; autorización; por línea se indica si la mercancía reingresa y a qué almacén; resolución: saldo a favor en FIN, o reembolso; el reembolso lo registra POS como pago negativo en el turno, orquestando la devolución igual que en la cancelación.
3. Anticipo: se recibe en caja como pago ligado a un cliente y a un origen (tipo e identificador); al crear o cobrar un documento del mismo origen o cliente, se aplica; el saldo no aplicado puede devolverse con autorización.
4. Documento por cuenta de otro módulo: contrato `IDocumentosPorOrigen` descrito en SPEC-TAL-004 §5.2; el documento nace confirmado y pendiente de cobro; aparece en los pendientes de la caja.
5. Documento pagado: cuando el saldo por pagar llega a cero, o se cubre con crédito, se publica `ven.documento.pagado`.

## 7. Validaciones

- Documento confirmado para cancelar o devolver.
- Devuelto acumulado no mayor a lo vendido (BR-VEN-013).
- Plazo de devolución según parámetro; fuera de plazo, autorización de nivel superior.
- Aplicación de anticipo no mayor a su saldo ni al saldo del documento.
- Un solo documento principal vigente por origen (BR-TAL-012).
- Venta facturada: la cancelación exige resolver antes lo fiscal.

## 8. Excepciones y recuperación

- Turno original cerrado: el reembolso se registra en el turno actual de quien atiende.
- Devolución de una línea surtida por origen: no reingresa inventario desde ventas; el reingreso físico, si existe, lo registra el módulo de origen.
- Creación repetida del documento de un origen: se devuelve el existente.

## 9. Seguridad

Cancelación, devolución y devolución de anticipo exigen autorización de otra persona. Todo queda en bitácora con motivo.

## 10. Pruebas

Integración: cancelación con reversa completa; devolución parcial con reingreso y sin reingreso; saldo a favor aplicado; anticipo aplicado parcial y devuelto; documento por origen sin movimientos de inventario; documento por origen repetido. Aceptación: AC-VEN-08, 09, 10.

## 11. Plan técnico

| Elemento | Detalle |
|---|---|
| Entidades | `Cancelacion`, `Devolucion`, `DevolucionLinea`, `Anticipo`, `AplicacionAnticipo`; cambios en `DocumentoVenta` y `LineaVenta` |
| Contratos | `Ventas.Contratos.IDocumentosPorOrigen`, `IAnticipos`, `ISaldoDeDocumentos` |
| Casos de uso | `CancelarVenta`, `RegistrarDevolucion`, `RecibirAnticipo`, `AplicarAnticipo`, `DevolverAnticipo`, `CrearDocumentoPorOrigen`, `MarcarDocumentoPagado` |
| Rutas (DEC-067) | Acción `cancelar` en grupo `DocumentosVenta`; grupo `Devoluciones`; grupo `Anticipos` |
| Eventos | `ven.documento.cancelado`, `.saldo_actualizado`, `.pagado`; `ven.devolucion.registrada`; `ven.anticipo.recibido`, `.aplicado`, `.regresado`, `.devuelto` |
| Migraciones | Cinco tablas y las columnas indicadas; llave única por origen y clase; parámetro de plazo; motivos |
| Interfaz | Búsqueda de venta por folio; diálogo de devolución por línea; recepción de anticipo; indicador de anticipos disponibles al cobrar |
| Orden | 1) cancelación; 2) devolución con reembolso; 3) saldo a favor; 4) columnas de origen (desde E1); 5) anticipos; 6) documento por origen; 7) evento de pago |

## 12. Preguntas abiertas

1. Política de devoluciones: plazo exacto, condición del producto, eléctricos, forma de reembolso (DP-20).
2. ¿Qué pasa con el anticipo si el cliente desiste? Devolución total, parcial o retención.

## 13. Aprobación

| Aprobador | Fecha | Decisión |
|---|---|---|
| Dueño del producto | 2026-12-02 | Aprobada (DEC-133) |

## Dudas para la aprobación (2026-12-02): devoluciones, crédito y compras

**Técnicas,** de VEN-003, FIN-001 y COM-001: resueltas por el coordinador en DEC-132 y SC-016.

**De negocio, para Ortega,** con la recomendación del coordinador:
1. Una venta se cancela completa el mismo día; después, solo se devuelve.
2. El plazo para devolver es de 14 días desde la venta (BR-VEN-010). Fuera de plazo, con autorización.
3. Quien recibe la devolución decide por pieza si regresa a la venta, va a «no vendible» o no reingresa. No hay regla automática.
4. El dinero se devuelve en la misma forma de pago y nunca más de lo pagado.
5. El crédito se asigna cliente por cliente: sin límite asignado, no hay crédito. Sin días de gracia definidos, son cero.
6. Si un cliente abona de más, quien cobra elige con él entre cambio y saldo a favor.
7. Lo que llega dañado del proveedor solo se anota y sigue pendiente de reposición.
8. Recibir más de lo comprado pide autorización. El costo de compra va sin IVA y no cambia después de recibir.
9. Un anticipo del que el cliente desiste se devuelve completo (los anticipos son E2).
10. **Datos del cliente, que no se inventan:** límites y plazos de crédito, motivos, piezas que no se aceptan en devolución y saldos iniciales.

**Aprobada (DEC-133, Ortega, 2026-12-02),** con las recomendaciones de negocio. Los datos del cliente siguen pendientes y van como parámetros.

## 14. Estado de implementación (2026-12-05)

Esta sección no cambia alcance, contratos, reglas ni el estado de la especificación. Describe lo que se halló leyendo la rama `iter/IT-307-spec-ven-estado` en `d177306e`; no se compiló, no se corrieron pruebas ni se consultó la CI. Las líneas «Estado» de las fichas `docs/iteraciones/` no se usan como evidencia de integración. Rutas de código relativas a `src/backend` y `src/frontend`.

**Construido** (matriz: IT-050 en servidor, PR 53; IT-042 e IT-054 en interfaz; anticipos IT-084, PR 86; documentos por origen IT-086, PR 91)
- Rutas (`Modulos/Ventas/Ventas.Api/`): cancelar, aplicar saldo a favor y devoluciones, con `devoluciones/calcular` (`RutasDeCorrecciones.cs`); consultar, aplicar y devolver anticipos (`RutasDeAnticipos.cs`). En caja: `POST /pos/reembolsos` y `GET /pos/reembolsos/pagos-reembolsables` (`Caja.Api/RutasDeReembolsos.cs`); el anticipo se recibe por `POST /pos/cobros` (`RutasDeCobros.cs`).
- Contratos en `Ventas.Contratos`: `ICancelacionDeVentas`, `IDevolucionDeVentas`, `IAnticipos`, `IDocumentosPorOrigen`, `ISaldoDeDocumentos`.
- Eventos declarados en `DeclaracionVentas.cs`: `ven.documento.cancelado`, `.saldo_actualizado`, `.pagado`, `ven.devolucion.registrada`, `ven.anticipo.recibido`, `.aplicado`, `.regresado` y `.devuelto`.
- Tablas: `ven_cancelacion`, `ven_devolucion`, `ven_devolucion_linea`, `ven_devolucion_linea_impuesto` (`ven/0003`), `ven_anticipo`, `ven_anticipo_aplicacion` (`ven/0009`); llave de documento vigente por origen (`ven/0010`).
- Interfaz: `aplicacion/src/app/ventas/` (`cancelacion-panel.ts`, `devolucion-panel.ts`, `saldo-favor-dialogo.ts`, `anticipos.ts`); banderas `devoluciones` y `anticipos` encendidas en `entorno.ts` (anticipos: IT-101, IT-171, DEC-204).

**Pruebas halladas**
- `EjemplosLiteralesDeVentaPruebas.cs`: `CP_VEN_09_AC_VEN_09_…` (IT-235, PR 151); la matriz todavía anota ese ejemplo como no usado.
- `CobroDeLineaSurtidaPorOrigenPruebas.cs`: `CP_VEN_10_AC_VEN_10_…`.
- `AnticiposPruebas.cs`: `CP_VEN_53_…`; `AplicarSaldoFavorPruebas.cs` (CP-VEN-52, según la matriz).
- AC-VEN-08: la matriz lo remite a las pruebas de CP-VEN-08 (`CorreccionesPruebas.cs`, `Caja/ReembolsosPruebas.cs`). La prueba llamada `AC_VEN_08_…` de `AnticiposPruebas.cs` prueba otra cosa.

**Pendiente o no verificado**
- Documentos por origen: construido el lado de VEN; no hay módulo de taller en `Modulos/` que lo llame (E2).
- Pedidos y apartados (V1) y nota de crédito fiscal (SPEC-FIS-001): fuera de alcance (§2).
- §12 y datos del negocio (motivos, piezas que no se aceptan en devolución, plazos como parámetros): no se verificó que estén capturados.
- `Modulos/Ventas/LEEME.md` menciona una prueba omitida sobre `CompensarAsync` con el almacén original inactivo; no se halló ninguna con `Skip` en `Pruebas/Integracion/Ventas/` y el comportamiento no se comprobó.
- No se verificaron los cuerpos de §5.1 campo por campo ni el equipo real (impresora, cajón).

## Nota DEC-357 (2026-12-30; sin cambio en esta especificación)

DEC-357 (devoluciones de ventas de público en general y la factura global; borrador fiscal) **no cambia VEN**. Lo que pide sobre inventario y dinero ya lo hace este contrato y se reutiliza:
- **Condición de la pieza:** `destino` `vendible`, `noVendible` o `noReingresa` por línea (§5.1; `Ventas/Ventas.Contratos/Correcciones.cs:43-49`). Solo `vendible` vuelve a la existencia vendible.
- **Dinero:** reembolso o saldo a favor, reducción del saldo por cobrar y abonos a saldo a favor (`Ventas/Ventas.Aplicacion/DevolverVenta.cs:119-121`, `:232-264`), con su desglose en `ven_devolucion` (`:287`).
- La devolución nunca cancela la venta; el egreso es de FIS (SPEC-FIS-001, «Enmienda DEC-357»). Emitir el egreso no mueve dinero.

Separar dentro de `noVendible` las categorías «dañado», «defectuoso» y «no revendible» **no existe hoy**. Si Ortega lo pide, es una ficha aparte de VEN e INV (DP-20, duda N4) y no cambia lo que se programa ahora.

## Nota DEC-359 (2026-12-30; sin cambio en esta especificación)

Pregunta 24 bis del cuestionario: si el egreso de una devolución daría 0.00, VEN registra la devolución igual (inventario y dinero, como hoy) y FIS no timbra egreso; el caso queda en la lista de pendientes fiscales (SPEC-FIS-001, «Enmienda DEC-359» §3 punto 2; CP-FIS-523). VEN no cambia el reparto de centavos para forzar un importe.
