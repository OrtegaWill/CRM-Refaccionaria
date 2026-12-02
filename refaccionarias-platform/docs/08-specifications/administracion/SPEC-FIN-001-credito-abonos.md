# SPEC-FIN-001 — Crédito a clientes, documentos por cobrar, abonos y saldos a favor

| | |
|---|---|
| Módulo | FIN |
| Entrega | E1 |
| Estado | **Aprobada** el 2026-12-02 por el dueño del producto (DEC-133) |
| Depende de | SPEC-TER-001, SPEC-POS-001 |
| Decisiones | DEC-046; DEC-011 |

## 1. Objetivo

Vender a crédito con límite y cobrar lo vendido, con saldos que siempre se derivan de sus movimientos.

## 2. Alcance

Incluye: Línea de crédito por cliente; validación y bloqueo; documento por cobrar por venta a crédito; abonos y su aplicación; estado de cuenta; saldos a favor por devolución; saldo de anticipos (consulta).

No incluye: Antigüedad de saldos, gestión de cobranza, cuentas por pagar, tesorería y conciliación (V1); intereses moratorios (no están en las fuentes).

## 3. Requisitos, reglas e historias

| Tipo | Identificadores |
|---|---|
| Requisitos | FR-FIN-001 a 005, 011, 012 |
| Reglas | BR-FIN-001 a 004 |
| Historias | US-FIN-001, 002 |
| Casos de uso | UC-FIN-01, 02 |
| Criterios de aceptación | AC-FIN-01, 02, 03 |

## 4. Entidades y modelo de datos

`fin_linea_credito` (`tercero_id`, `limite`, `dias_plazo`, `estado`), `fin_documento_cobrar` (`tercero_id`, `documento_venta_id`, `importe`, `saldo`, `vence`), `fin_abono`, `fin_abono_aplicacion`, `fin_saldo_favor` (`tercero_id`, `origen_tipo`, `origen_id`, `importe`, `saldo`). Responsabilidad de cada tabla en `05-data-model/catalogo-tablas.md`; convenciones en `05-data-model/modelo-fisico.md`.

## 5. Contratos de API

Convenciones en `04-architecture/catalogo-api.md` §1.

| Operación | Ruta | Permiso |
|---|---|---|
| Crédito | `GET`, `PUT /fin/creditos/{terceroId}` | `fin.credito.administrar` |
| Por cobrar | `GET /fin/por-cobrar?terceroId=`; `GET /fin/por-cobrar/estado-cuenta/{terceroId}` | `fin.credito.administrar` o `fin.abono.registrar` |
| Abonos | `POST`, `GET /fin/abonos` | `fin.abono.registrar` |
| Saldos a favor | `GET /fin/saldos-favor?terceroId=` | `fin.abono.registrar` |

### 5.1 Contrato detallado (coordinador, DEC-076 A; contrato primero)

Lo fija el coordinador para que la interfaz y el servidor se construyan en paralelo. No cambia el alcance ni las reglas de §6 a §9. Lo que el servidor descubra que no cuadra se reporta como precisión y no se inventa. Reutiliza sin repetir SPEC-VEN-001 §6.1 (identificadores de la terminal, autorizaciones, orden de bloqueo) y SPEC-POS-001 §5.1 (turno y pagos); el orden de bloqueo común de los flujos de dinero está en SPEC-VEN-003 §5.1. El diccionario de datos no detalla ninguna tabla de FIN: los objetos (línea de crédito, documento por cobrar, abono, aplicación, saldo a favor) se proponen aquí a partir de FR-FIN-001 a 005, 011 y 012 y se confirman al escribir el modelo físico. Las dudas están numeradas al final (T = técnica, N = de negocio). **Donde difiera de la tabla de §5, prevalece esta sección.**

**Convenciones comunes**
- **Listas:** `{ datos, pagina, tamano, total }`, con tamaño máximo 200. **`PUT`:** solo la línea de crédito lo tiene y exige `version` (409 `core.version_obsoleta`).
- **Idempotencia (regla dura 11):** toda escritura acepta `Idempotency-Key` (1 a 64 caracteres) con las reglas de SPEC-CORE-002 §5.1 y la advertencia de VEN-001 §6.1. Además, la terminal genera `abonoId` y el `pagoId` de cada pago (UUID versión 7), que la base impide repetir.
- **Importes:** dos decimales; moneda en campo aparte (MXN en E1). Fechas ISO 8601 con zona, fijadas por el servidor; **«hoy» y los vencimientos usan la fecha local de la sucursal.** Enumerados en camelCase.
- **Aislamiento (regla dura 4):** el crédito y los saldos son **de la empresa** (BR-FIN-001); los documentos por cobrar, abonos y aplicaciones llevan además la sucursal que los originó, tomada de la sesión. Ninguna ruta ni cuerpo acepta `empresaId`, `sucursalId` ni `turnoId`. Un tercero o documento de otra empresa responde 404 `core.no_existe`.
- **Sin edición ni borrado:** `PUT`, `PATCH` y `DELETE` sobre documentos por cobrar, abonos, aplicaciones y saldos a favor responden 405 `core.ruta.metodo_no_permitido`. **Todo saldo se deriva y nunca se escribe** (BR-FIN-004): ninguna ruta acepta `saldo`, `disponible` ni `saldoFavor` como entrada. Se corrige con una reversa (abajo).
- **Bitácora (BR-CORE-003):** alta y cambio de línea de crédito (límite, plazo y estado, con valor anterior y nuevo), toda autorización de crédito excedido, cada abono y su reversa, cada saldo a favor generado o aplicado.
- **Errores comunes:** 400 `core.peticion_mal_formada`; 401; 403 `core.permiso.denegado` y `core.modulo.deshabilitado`; 404 `core.no_existe`; 409 `core.version_obsoleta`; 422 `core.datos_invalidos` con `detalle: [ { campo, mensaje } ]`; 428 `requiere-autorizacion`. Los datos extra (`disponible`, `saldo`) van al nivel del error.
- **Núcleo sin giro (regla dura 2):** nada de este contrato es automotriz, de taller ni fiscal. El documento de venta de un documento por cobrar viaja como `documentoVentaId` y `folio` opacos.
- **Dependencias (regla dura 3):** FIN depende solo de TER. **FIN nunca llama a VEN ni a POS**: todo dato de la venta que necesita (folio, fecha, cliente) se lo da VEN al crear el documento por cobrar. VEN y POS llaman a FIN por contrato. Con FIN deshabilitado, las ventas son de contado y las devoluciones solo con reembolso.

**Rutas que mueven dinero (precisa la tabla de §5)**
- FIN no puede recibir dinero de caja sin ser llamado por POS: el abono es un pago en un turno (§6.4, BR-POS-001) y POS orquesta. Por eso **el abono entra por `POST /pos/cobros` con `documentoTipo: "fin.abono"`** (el cuerpo es el de abajo; resuelve POS-001 T9), y `POST /fin/abonos` de §5 no se construye en E1: responde 405 `core.ruta.metodo_no_permitido` (duda T1). `GET /fin/abonos` y `GET /fin/abonos/{id}` sí son de FIN.
- La **reversa de un abono** devuelve el dinero por caja: `POST /pos/reembolsos` con `tipo: "abono"` (cuerpo y reglas del dinero en SPEC-VEN-003 §5.1).
- Rutas que se agregan: `GET /fin/por-cobrar/{id}`, `GET /fin/abonos/{id}`. Se suman a `catalogo-api.md` al cerrar la iteración (duda T9).

**Línea de crédito** (`fin.credito.administrar`; BR-FIN-001: una sola por cliente para toda la empresa)
- **Objeto:** `{ terceroId, tercero: { id, nombre }, limite, diasPlazo, estado: "activa"|"cancelada", saldo, disponible, excedido, vencido: { bloqueado, documentos, importe, diasMaximo }, version, actualizadoEn }`. `saldo` es la suma de los saldos de los documentos por cobrar de la empresa; `disponible = max(0, limite − saldo)`; `excedido` es verdadero si `saldo > limite` (el límite se bajó después de vender). `vencido` es derivado (abajo).
- **`GET /fin/creditos/{terceroId}`:** 404 `fin.credito.sin_linea` si el cliente no tiene línea. **`PUT /fin/creditos/{terceroId}`** `{ limite, diasPlazo, estado?, motivo?, version? }`: la primera vez crea (201 con `Location`); después actualiza (200) y `version` es obligatoria. No hay `DELETE`: la línea se cancela con `estado: "cancelada"` y motivo. Cambiar el límite o el estado queda en bitácora con valor anterior y nuevo.
- **Reglas:** `limite` y `diasPlazo` de cero en adelante y enteros de días naturales para el plazo (§7); el tercero debe tener el rol de cliente, estar activo y **no ser el «público en general»** (BR-TER-005): 422 `fin.credito.cliente_no_valido`. Bajar el límite por debajo del saldo está permitido y deja `excedido`; no cobra ni cancela nada. Ni el límite ni el plazo tienen valor inicial: los asigna una persona.
- **Errores:** 422 `core.datos_invalidos` (límite o plazo negativo, no entero); 422 `fin.credito.cliente_no_valido`; 422 `fin.credito.motivo_requerido` (cancelar sin motivo); 409 `core.version_obsoleta`; 404 `fin.credito.sin_linea` en el `GET`.

**Cuándo hay bloqueo (BR-FIN-002, FR-FIN-002)**
- **Documento vencido:** un documento por cobrar con saldo mayor que cero y `vence + días de gracia < hoy`. Los días de gracia son el parámetro `fin.dias_gracia` (de la empresa, enteros, **sin valor se toma 0**; duda N3). `vencido.bloqueado` es verdadero si existe alguno.
- **Sin disponible:** el importe a crédito solicitado es mayor que `disponible`.
- **Línea cancelada o inexistente:** no hay crédito y **no se ofrece autorización**: 422 `fin.credito.cancelada` o `fin.credito.sin_linea` (§8: «cliente con crédito cancelado y saldo pendiente: no compra a crédito; puede abonar»).
- Con bloqueo por vencido o por falta de disponible, **la venta sigue con autorización** `fin.credito.autorizar_excedente`: 428 con `accion: "fin.credito.autorizar_excedente"`, `documentoTipo: "ven.documento"`, `documentoId`, `valorSolicitado` el importe a crédito, `unidad: "importe"`, `limiteUsuario` el crédito disponible (0 si hay vencido), `motivoRequerido: true` (VEN-001 §6.1, tabla de autorizaciones). La autorización es de un solo uso y para su valor exacto.

**Crédito disponible y dos ventas a la vez sobre el mismo límite**
- El disponible se calcula **después de bloquear la fila de la línea de crédito del cliente** (`FOR UPDATE`) y con los saldos ya confirmados. Todas las ventas a crédito, de cualquier terminal, y toda reducción de saldo del mismo cliente pasan por esa fila, de modo que se serializan.
- Ejemplo (límite 10,000.00 y saldo 9,500.00, AC-FIN-01): dos cajas venden a crédito 400.00 al mismo tiempo. La primera toma el bloqueo, ve disponible 500.00, crea su documento y deja saldo 9,900.00. La segunda espera, ve disponible 100.00 y recibe el 428 por 400.00 (`limiteUsuario: 100.00`); **no se guarda ninguna de sus líneas ni su salida de inventario** (todo o nada, BR-VEN-008). Con autorización, la terminal reenvía con otra clave de idempotencia y esa venta pasa.
- **La suma de saldos nunca excede el límite sin una autorización registrada.** El bloqueo se toma después de las salidas de INV y antes del folio, en el orden de VEN-001; las solicitudes de autorización nacen fuera de la transacción.
- Con varias sucursales (V1) el bloqueo es por sucursal y aplica la regla de saldo desactualizado de `arquitectura-sincronizacion.md` §7 (§8); en E1 es trivial.

**Documento por cobrar** (`fin.credito.administrar` o `fin.abono.registrar`)
- **Objeto:** `{ id, terceroId, documentoVentaId, folio, fechaDocumento, importe, saldo, vence, vencido, diasVencido, estado: "abierto"|"saldado"|"cancelado", sucursalId?, aplicaciones?: [ { id, tipo, origenId, importe, creadoEn, compensaAId } ] }`. `estado` se deriva: `saldado` con saldo cero, `cancelado` si la venta se canceló. `aplicaciones` solo en el detalle.
- **Rutas:** `GET /fin/por-cobrar?terceroId&estado&vencidos&desde&hasta&pagina&tamano` (de lo más antiguo a lo más reciente por `vence`); `GET /fin/por-cobrar/{id}`. Con `fin.abono.registrar` de alcance de caja solo se listan los de un cliente por `terceroId` obligatorio (duda T7).
- **Un solo documento por cobrar por documento de venta** (§7): llave única en `(documento_venta_id)`.
- **`vence = fecha local del documento + diasPlazo` de la línea al momento de vender**, copiado al documento (un cambio posterior del plazo no mueve los ya creados).
- **El saldo se deriva:** `saldo = importe − Σ aplicaciones vigentes`. Una aplicación es una fila de `fin_abono_aplicacion` con `tipo`: `abono`, `devolucion`, `cancelacion`, `saldoFavor` o `reversa`; las reversas son filas con `compensa_a_id`, nunca ediciones. El `saldo` guardado en la fila se actualiza dentro de la misma transacción y lo comprueba la verificación diaria (como `inv_verificacion`).

**Abono** (entra por `POST /pos/cobros`, `documentoTipo: "fin.abono"`; `pos.cobro.registrar` y `fin.abono.registrar`; BR-FIN-003)
- **Cuerpo:** el de POS-001 (`documentoTipo`, `documentoId` = `abonoId`, `pagos`) más `abono: { terceroId, aplicaciones?: [ { documentoPorCobrarId, importe } ], excedente?: "saldoFavor"|"cambio", observaciones? }`.
- **Importe del abono** = `Σ importe de los pagos − cambio` (el cambio solo sale de efectivo, como en un cobro). Debe ser mayor que cero.
- **Cómo se aplica:**
  - **Sin `aplicaciones`:** por antigüedad, de la más antigua a la más reciente por `vence` (empate: fecha del documento y luego identificador), a todos los documentos abiertos del cliente, hasta agotar el abono (§6.4).
  - **Con `aplicaciones`:** exactamente lo indicado; cada importe es mayor que cero, el documento es del mismo cliente, está abierto y `importe ≤ saldo`. Lo que no se aplica es el excedente.
  - **Excedente:** si el abono es mayor que los saldos aplicables, `excedente: "saldoFavor"` lo registra como saldo a favor del cliente y `"cambio"` lo devuelve como cambio (solo si lo recibido en efectivo alcanza; un pago electrónico nunca genera cambio). Sin `excedente` y con sobrante: 422 `fin.abono.excede_adeudo` con `adeudo` y `sobrante` al nivel del error (§6.4 dice «saldo a favor»; BR-FIN-003 dice «no excede el saldo»; esta distinción pide la decisión explícita, duda N2).
- **Bloqueo y concurrencia:** POS toma el turno (`FOR SHARE`) y llama a `IAbonos.RegistrarAsync`; FIN bloquea los documentos por cobrar involucrados **por identificador** (`FOR UPDATE`) y calcula la aplicación **sobre los saldos ya bloqueados**. En modo automático la concurrencia no produce error: el abono se aplica a lo que realmente quede abierto. En modo explícito, si un saldo bajó mientras tanto, 422 `fin.abono.excede_saldo` con `documentoPorCobrarId` y `saldo` al nivel del error y no se guarda nada. Dos cajas abonando al mismo documento nunca dejan un saldo negativo.
- **Qué se guarda:** `fin_abono` (`id`, `folio` de la serie `fin.abono`, `tercero_id`, `importe`, `excedente_tipo`, `saldo_favor_id`, `turno_id` opaco, `creado_por`); una `fin_abono_aplicacion` por cada documento (con su importe y `tipo: "abono"`); el saldo a favor si hubo excedente; y POS los pagos con `pagadoTipo: "fin.abono"`. **Ejemplo de AC-FIN-03:** documentos de 500.00 y 300.00; abono de 600.00 sin `aplicaciones` deja saldos 0.00 y 200.00; el mismo abono con `aplicaciones` [300.00, 300.00] deja 200.00 y 0.00.
- **Responde 201** (la de un cobro de POS-001, con `documentoTipo: "fin.abono"`): `{ documentoTipo, documentoId, folio, aplicado, cambio, pagos, turnoId, abono: { id, folio, terceroId, importe, aplicaciones: [ { documentoPorCobrarId, folio, importe, saldoDespues } ], saldoFavor: { id, importe }?, saldoRestanteDelCliente } }`.
- **Errores:** 404 `core.no_existe`; 409 `pos.pago.ya_registrado`; 409 `fin.abono.ya_registrado` (`abonoId` repetido, con el registro); 422 `fin.abono.cliente_no_valido` (tercero sin rol de cliente o de otra empresa); 422 `fin.abono.sin_adeudo` (sin documentos abiertos y sin `excedente: "saldoFavor"`); 422 `fin.abono.excede_adeudo`; 422 `fin.abono.excede_saldo`; 422 `fin.abono.documento_no_es_del_cliente`; 422 `core.datos_invalidos`; y los de POS (`BR-POS-001`, `BR-POS-002`, `pos.turno.de_dia_anterior`, `pos.pago.forma_no_valida`, `pos.pago.referencia_no_valida`). Un cliente con crédito cancelado **sí puede abonar**.
- **`GET /fin/abonos?terceroId&desde&hasta&folio&pagina&tamano`** y **`GET /fin/abonos/{id}`** (`fin.abono.registrar`): `{ id, folio, terceroId, tercero: { id, nombre }, importe, aplicaciones, saldoFavor?, estado: "vigente"|"revertido", reversa?: { id, motivo, creadoEn }, registradoPor: { id, nombre }, creadoEn }`.

**Reversa de un abono** (BR-FIN-003; «abono registrado por error: abono de reversa con autorización», §8)
- **`POST /pos/reembolsos`** con `tipo: "abono"`, `abonoId`, `operacionId` (el identificador de la reversa), `motivoId`, `reembolsos` y `version`. Exige `fin.abono.registrar` y la autorización de la reversa. El motivo es del catálogo `motivos` con `tipo: "reversaAbono"` (pendiente del negocio, duda N5).
- **428:** `accion: "fin.abono.autorizar_reversa"`, `documentoTipo: "fin.abono"`, `documentoId: abonoId`, `valorSolicitado` el importe del abono, `unidad: "importe"`, `limiteUsuario: 0`, `motivoRequerido: true` (permiso nuevo, duda T4).
- **Es total:** se revierte el abono entero, no una parte (un abono por una cantidad equivocada se revierte y se vuelve a capturar). Efecto, en una transacción: bloquea el abono y sus documentos por identificador; **inserta una reversa por cada aplicación** (con `compensa_a_id`; el saldo de cada documento vuelve a subir); el saldo a favor que generó el excedente se retira, si no se ha usado; POS registra los pagos negativos en el turno de quien atiende, con las reglas de dinero de VEN-003 §5.1 (misma forma, tope por pago, efectivo del turno). El abono pasa a `revertido`.
- **Qué lo impide:** el abono ya revertido (409 `fin.abono.ya_revertido`); un saldo a favor derivado del abono que ya se aplicó total o parcialmente (422 `fin.abono.saldo_favor_usado`, con lo usado); un documento por cobrar cancelado cuyas aplicaciones ya se movieron a saldo a favor y se usó. El mensaje dice qué hay que deshacer primero. Un abono con más de un pago se reembolsa en el mismo orden de sus pagos.
- **Responde 201** de `/pos/reembolsos` con `resultado: { abonoId, estado: "revertido", importeRevertido, documentosReabiertos: [ { documentoPorCobrarId, saldo } ] }`.

**Aplicación por un documento ajeno: cancelación y devolución** (las pide VEN, no hay ruta HTTP)
- **Devolución** de una venta a crédito: el contrato reduce el saldo del documento por cobrar (`tipo: "devolucion"`) hasta `min(importe, saldo)` y devuelve lo reducido; el resto lo resuelve VEN (VEN-003 §5.1, desglose). No genera saldo a favor por lo que se descontó del adeudo (§6.5).
- **Cancelación** de la venta: el documento por cobrar pasa a `cancelado` (fila `tipo: "cancelacion"` por el saldo vigente) y las aplicaciones de abonos que ya tenía **se revierten y su importe pasa a saldo a favor** del cliente, con origen `fin.documento_cobrar`; no se devuelve dinero por caja desde aquí.

**Saldos a favor** (FR-FIN-012; `fin.abono.registrar`)
- **Objeto:** `{ id, terceroId, origen: { tipo, id }, importe, aplicado, saldo, estado: "vigente"|"agotado", creadoEn }`; `saldo = importe − Σ aplicaciones`. **`GET /fin/saldos-favor?terceroId&conSaldo&pagina&tamano`** devuelve la lista y `saldoTotal`. `terceroId` es obligatorio. No hay ruta de escritura: los saldos nacen de una devolución con saldo a favor, de un excedente de abono o de la cancelación de una venta a crédito, y se aplican a una **venta nueva** (SPEC-VEN-003 §5.1, `aplicar-saldo-favor`). No caducan en este contrato (duda N6).
- **Aplicación y concurrencia:** `ISaldosFavor.AplicarAsync` bloquea las filas de saldo del cliente por identificador, consume **del más antiguo al más reciente** y rechaza lo que no alcanza (`fin.saldo_favor.insuficiente`, con `disponible`); dos ventas que quieran gastar el mismo saldo se serializan y la segunda ve lo que quedó.
- **Reversa de una aplicación** (cancelación de la venta a la que se aplicó): `RevertirAplicacionAsync` inserta la reversa y vuelve a dar saldo, sin editar la fila original.

**Estado de cuenta** (`GET /fin/por-cobrar/estado-cuenta/{terceroId}?desde&hasta`; `fin.credito.administrar` o `fin.abono.registrar`)
- **Responde 200:** `{ tercero: { id, nombre }, linea: { limite, diasPlazo, estado }, moneda, desde, hasta, saldoInicial, movimientos: [ { fecha, tipo: "cargo"|"abono"|"devolucion"|"cancelacion"|"reversa"|"saldoFavor", documento: { id, folio }, referencia, cargo, abono, saldo } ], saldoFinal, documentosAbiertos: [ { id, folio, fechaDocumento, importe, saldo, vence, diasVencido } ], saldoFavor: { saldo }, vencido: { bloqueado, importe }, disponible }`. Los movimientos van en orden de fecha con saldo corrido, derivados de los documentos y sus aplicaciones. `desde` y `hasta` son opcionales (sin ellos, todo el histórico); el estado es imprimible por la interfaz. **Sin antigüedad de saldos en E1.**
- El folio y la fecha del documento de venta salen de la copia que VEN dio a FIN al crear el documento por cobrar, no de VEN.

**Contratos en proceso** (`Finanzas.Contratos`; no son HTTP; los llaman VEN y POS dentro de su transacción; FIN nunca llama a VEN ni a POS; FIN no abre ni cierra transacciones propias, ADR-005)

| Contrato | Firma (entrada → salida) | Efecto y reglas |
|---|---|---|
| `ICredito` | `ConsultarDisponibleAsync(terceroId)` → `{ limite, saldo, disponible, excedido, vencido: { bloqueado, importe, diasMaximo }, estado }` o nada si no hay línea | Lectura sin bloqueo, para calcular y avisar antes. No concede nada: la validación real es la siguiente |
| | `ValidarYCrearDocumentoAsync(terceroId, documentoVentaId, importe, fechaOperacion, autorizacionId?)` → `{ documentoPorCobrarId, vence, saldo, disponibleDespues }` | Bloquea la línea del cliente (`FOR UPDATE`), recalcula el disponible y el vencido y crea el documento por cobrar con `vence = fecha + diasPlazo` en la misma transacción de la venta. Sin disponible o con vencido y sin `autorizacionId`: excepción `AutorizacionRequerida` con los datos del 428 de arriba; con `autorizacionId`, `IAutorizaciones.ExigirAsync` la consume. Idempotente por `documentoVentaId`: si ya existe, lo devuelve. Errores: `fin.credito.sin_linea`, `fin.credito.cancelada`, `fin.credito.cliente_no_valido`, `core.autorizacion.no_valida` |
| | `FijarFolioAsync(documentoVentaId, serie, numero, fecha)` → nada | VEN lo llama después de asignar el folio (VEN-001 §6.1 asigna el folio después de FIN), para que el estado de cuenta lo muestre sin consultar a VEN (duda T3). No altera saldos |
| | `SaldoDeDocumentoAsync(documentoVentaId)` → `{ importe, saldo }` o nada | Lectura; la usa VEN para el desglose de una devolución |
| | `ReducirSaldoDeDocumentoAsync(documentoVentaId, importeMaximo, origen: { tipo, id })` → `{ reducido, saldo }` | Bloquea el documento y reduce `min(importeMaximo, saldo)` como aplicación `devolucion`. Idempotente por `origen`. Nunca deja saldo negativo |
| | `CancelarDocumentoPorCobrarAsync(documentoVentaId, origen)` → `{ saldoCancelado, aSaldoFavor }` | Cancela y mueve a saldo a favor lo abonado (arriba). Idempotente por `origen` |
| `ISaldosFavor` | `RegistrarAsync(terceroId, origen: { tipo, id }, importe, motivo?)` → `{ saldoFavorId }` | Crea el saldo. Idempotente por `origen`. El cliente debe ser identificado |
| | `AplicarAsync(terceroId, destino: { tipo, id }, importe)` → `{ aplicado, saldoRestante }` | Del más antiguo al más reciente; `fin.saldo_favor.insuficiente` si no alcanza. Idempotente por `destino` |
| | `RevertirAplicacionAsync(destino)` → `{ revertido }` | Inserta la reversa. Repetirla no falla (0 revertido) |
| | `ConsultarAsync(terceroId)` → `{ saldoTotal, saldos[] }` | Lectura |
| `IAbonos` | `RegistrarAsync(RegistrarAbonoComando)` → `Resultado<AbonoRegistrado>`; `RevertirAsync(abonoId, origen)` → `AbonoRevertido` | Los llama POS. El comando es el cuerpo de «Abono» más `importeAbonado` y `importeEnEfectivo` (sumas que POS ya validó forma por forma), `pagoIds[]`, `turnoId` opaco y `fechaOperacion`. Las reglas son las de «Abono» y «Reversa» |
| `ISeccionHistorialTercero` (de `Terceros.Contratos`) | Implementación de FIN, módulo `fin`, permiso `fin.credito.administrar` o `fin.abono.registrar` | Aporta crédito, saldo, vencido y saldos a favor a la vista única del cliente |

**Eventos publicados** (sobre y reglas comunes en `catalogo-api.md` §7; completados por DEC-139). FIN los publica en la transacción de quien lo llama (VEN o POS), salvo la línea de crédito y la tarea diaria, que abren la suya. **Cada fila del libro de aplicaciones viaja en un solo evento:** las de un abono, en `fin.abono.*`; las demás, en `fin.aplicacion.registrada`.

| Evento | Cuándo se publica | Cuerpo |
|---|---|---|
| `fin.linea_credito.actualizada` | Alta y cada cambio de la línea (`PUT /fin/creditos/{terceroId}`), también al cancelarla | `{ lineaCreditoId, terceroId, limite, diasPlazo, estado, version, creadoEn }` |
| `fin.documento_cobrar.registrado` | Una vez por documento, en `ICredito.FijarFolioAsync`: ahí la fila queda completa. `ValidarYCrearDocumentoAsync` no publica; VEN siempre hace las dos llamadas en la misma transacción (DEC-132 punto 4) | `{ documentoPorCobrarId, terceroId, documentoVentaId, folio, folioSerie, folioNumero, fechaDocumento, importe, saldo, vence, estado: "abierto", creadoEn }` |
| `fin.abono.registrado` | `IAbonos.RegistrarAsync` | `{ abonoId, folio, folioSerie, folioNumero, terceroId, importe, excedenteTipo, excedenteSaldoFavor, saldoFavorId, estado: "vigente", turnoId, creadoEn, aplicaciones: [ AplicacionDeEvento ], documentos: [ SaldoPorCobrar ] }`. `excedenteSaldoFavor` es el importe que pasó a saldo a favor; cero si no hubo |
| `fin.abono.revertido` | `IAbonos.RevertirAsync` | `{ abonoId, folio, terceroId, importe, estado: "revertido", motivoId, autorizacionId, aplicaciones: [ AplicacionDeEvento ], documentos: [ SaldoPorCobrar ] }`. Las aplicaciones son las filas de reversa |
| `fin.aplicacion.registrada` | Una vez por llamada de `ReducirSaldoDeDocumentoAsync` (devolución) o `CancelarDocumentoPorCobrarAsync` (cancelación y reversa de los abonos que tenía) | `{ terceroId, origen: { tipo, id }, aplicaciones: [ AplicacionDeEvento ], documentos: [ SaldoPorCobrar ] }`. Si la cancelación no inserta ninguna fila, va igual, con `aplicaciones: []` y el documento `cancelado` |
| `fin.saldo_favor.movido` | Cada alta, aplicación o reversa de saldo a favor: `RegistrarAsync`, `AplicarAsync`, `RevertirAplicacionAsync`, el excedente de un abono y la cancelación de una venta con abonos. Uno por llamada | `{ terceroId, movimiento: "alta"\|"aplicacion"\|"reversa", saldos: [ { saldoFavorId, origen: { tipo, id }, importe, saldo, creadoEn } ], aplicaciones: [ { aplicacionId, saldoFavorId, destino: { tipo, id }, importe, compensaAId, creadoEn } ] }`. `saldos` trae cada fila que nació o cambió; en un alta, `aplicaciones` va vacío |
| `fin.credito.bloqueado` | Solo al **cambiar de estado**: cuando la tarea programada diaria detecta que un cliente pasó a tener un documento vencido, cuando una venta a crédito deja el disponible en cero y cuando se cancela la línea (duda T6). No se publica al rechazar una venta: esa transacción se revierte | `{ terceroId, motivo: "vencido"\|"limite"\|"cancelada", saldo, limite }`. Es un aviso derivado; no lleva filas |

- `AplicacionDeEvento`: `{ aplicacionId, documentoPorCobrarId, origen: { tipo, id }, tipo: "abono"|"devolucion"|"cancelacion"|"saldoFavor"|"reversa", importe, compensaAId, creadoEn }`.
- `SaldoPorCobrar`: `{ documentoPorCobrarId, saldo, estado }`, con los valores finales de cada documento que cambió en esa llamada.
- **Orden en un abono con excedente:** `fin.saldo_favor.movido` y luego `fin.abono.registrado`, que lo cita. En una venta a crédito, el documento por cobrar va antes de `ven.documento.confirmado`.
- Con estos eventos se reconstruye el saldo de cada cliente: `Σ importe de documentos − Σ aplicaciones`, igual al de la sucursal.

**Datos que el modelo no guarda** (pendientes del coordinador): el motivo, la autorización, el identificador (`operacionId`) y la fecha de la reversa de un abono, que el `GET` de abonos promete devolver y `fin_abono` no tiene (`motivoId` y `autorizacionId` ya estaban en el evento y se conservan); `observaciones` del abono; el motivo de cancelar la línea (queda en bitácora); y **cómo se retira el saldo a favor que generó un abono revertido**: ninguna tabla define esa fila. Recomendación: una fila de `fin_saldo_favor_aplicacion` con destino `{ tipo: "fin.abono", id: abonoId }`, que viajaría en `fin.saldo_favor.movido`.

**Si se pierde la respuesta (cada operación de dinero)**
1. **Abono:** mismo cuerpo y misma clave, se devuelve el 201 guardado, con el mismo folio, aplicaciones y cambio. Sin la clave, la terminal consulta `GET /fin/abonos/{abonoId}` y `GET /pos/pagos/{pagoId}`: ambos 200 significan que **el dinero ya está registrado y aplicado**; imprime el recibo y no cobra de nuevo. 404 en el abono y en el pago, que no se registró. Un reintento con clave nueva y el mismo `abonoId` o `pagoId` responde 409 con el registro. La terminal escribe en su diario local, antes de enviar, la clave, el `abonoId` y los `pagoId`.
2. **Venta a crédito:** la confirmación es la de VEN-001: `GET /ven/documentos/{documentoId}`; 200 es que se creó el documento de venta y, con él, el documento por cobrar y su saldo, juntos; nunca solo uno.
3. **Reversa de abono:** `GET /fin/abonos/{abonoId}`: `estado: "revertido"` y `GET /pos/pagos/{pagoId}` de los reembolsos; el dinero ya se devolvió y no se devuelve otra vez.
4. **Cambio de línea de crédito:** `PUT` con `version`; si se perdió la respuesta, `GET` y comparar `version`.
5. **Aplicación de saldo a favor** a una venta: la de VEN-003 §5.1.
6. Un abono, una reversa o una venta a crédito **nunca quedan a medias**: el pago, el abono, sus aplicaciones y el saldo de los documentos están todos o ninguno.

**Permisos y parámetros.** Permisos de FIN (los declara el módulo, como en IT-018; de `permisos.md`): `fin.credito.administrar`, `fin.credito.autorizar_excedente`, `fin.abono.registrar`; más `pos.cobro.registrar` y `ven.venta.crear` ya existentes. Propuesto, que no está en `permisos.md` (duda T4): `fin.abono.autorizar_reversa`. Parámetro propuesto (el código no está en el expediente): `fin.dias_gracia`. No hay semilla de límites ni de plazos.

**Pendientes del contrato**
- **T1.** `POST /fin/abonos` de §5 y su permiso suponen que FIN recibe dinero, pero un abono en caja es un pago en un turno y FIN no puede llamar a POS. Recomendación: el abono entra por `POST /pos/cobros` (`fin.abono`) y la ruta de §5 se retira del E1; un cobro «en administración» sin turno requiere tesorería (V1).
- **T2.** Tablas y columnas para el modelo físico: `fin_linea_credito` (`tercero_id`, `limite`, `dias_plazo`, `estado`, `version`; única por empresa y tercero); `fin_documento_cobrar` (agregar `folio_serie`, `folio_numero`, `fecha_documento`, `sucursal_id`, `estado`; llave única en `documento_venta_id`); `fin_abono` (`folio`, `importe`, `excedente_tipo`, `estado`, `turno_id`); `fin_abono_aplicacion` generalizada: `origen_tipo` (`fin.abono`, `ven.devolucion`, `ven.cancelacion`, `fin.saldo_favor`), `origen_id`, `tipo` y `compensa_a_id`, de modo que el saldo del documento y las reducciones por devolución se deriven del mismo libro; `fin_saldo_favor` (agregar tabla hija `fin_saldo_favor_aplicacion` con `destino_tipo`, `destino_id`, `importe` y `compensa_a_id`). Ninguna tabla se actualiza salvo el `saldo` derivado, en la misma transacción.
- **T3.** VEN-001 asigna el folio después de llamar a FIN y FIN lo necesita para el estado de cuenta sin llamar a VEN. Recomendación: `FijarFolioAsync` como segunda llamada en la misma transacción; no se cambia el orden de VEN-001.
- **T4.** Permiso de autorizar la reversa de un abono: no hay uno en `permisos.md`. Recomendación: `fin.abono.autorizar_reversa` (administrativo con límite, gerente y administrador). El de excedente de crédito es `fin.credito.autorizar_excedente`; con `L` (límite) para el administrativo, falta definir con qué se compara su límite: el importe a crédito (como lo liga VEN-001) o solo el excedente. Recomendación: el excedente sobre el disponible.
- **T5.** (cerrada por DEC-139) `fin.abono.revertido` existe, junto con los demás eventos de arriba.
- **T6.** `fin.credito.bloqueado` sin disparador definido en las fuentes. Recomendación: el de arriba (cambio de estado), porque publicarlo al rechazar se revertiría con la transacción.
- **T7.** El cajero necesita ver el adeudo de un cliente para cobrar un abono: `fin.abono.registrar` basta, con `terceroId` obligatorio y sin listados generales. Recomendación: así.
- **T8.** En una devolución de un documento a crédito, la reducción de saldo se hace con `min(importe, saldo)` dentro de la misma transacción de VEN, y la parte que queda la resuelve VEN. Si FIN está deshabilitado en un documento que alguna vez fue a crédito, la devolución se bloquea (422 `ven.saldo_favor.modulo_no_disponible`).
- **T9.** Rutas que no están en §5 y se agregan al catálogo de API al cerrar la iteración: `GET /fin/por-cobrar/{id}`, `GET /fin/abonos/{id}`.
- **T10.** Comprobante del abono y del anticipo: `GET /pos/comprobantes/{documentoId}` de POS-001 es por documento de venta. Recomendación: agregar `documentoTipo` y una plantilla de recibo, con los datos de la copia guardada del abono.
- **N1.** Plazo y límite de crédito de cada cliente, y a quiénes se les da. Recomendación: el negocio los asigna uno por uno; ninguno se siembra ni hay valor por omisión. Fuente: FR-FIN-001, AC-FIN-01 y 02 (los números del criterio son de ejemplo).
- **N2.** Si un cliente abona más de lo que debe: ¿se le da cambio o queda a favor? Recomendación: lo decide quien cobra, con el cliente presente; por omisión se rechaza (`fin.abono.excede_adeudo`). Fuente: FIN-001 §6.4 contra BR-FIN-003.
- **N3.** Días de gracia después del vencimiento antes de bloquear y los saldos iniciales de clientes a cargar (§12.2). Recomendación: sin valor se toma 0; los saldos iniciales se cargan con una plantilla propia en una iteración posterior, igual que la existencia inicial (DEC-127 punto 4), y no tienen ruta en este contrato.
- **N4.** ¿Una venta a crédito reduce el crédito por su total o solo por lo no pagado? Recomendación: por lo no pagado (el documento por cobrar es solo lo que quedó a crédito). Fuente: VEN-001 §6.1, «con pagos, `aCredito` significa que lo no pagado queda a crédito».
- **N5.** Motivos para la reversa de un abono. Recomendación: que los dé el negocio.
- **N6.** ¿El saldo a favor caduca y se puede devolver en efectivo? Recomendación: no caduca, no se devuelve en dinero y se aplica solo a ventas nuevas; si el negocio quiere pagar deuda vieja con él, es una iteración distinta.
- **N7.** ¿Un cliente con saldo a favor y adeudo vencido puede usar el saldo en una venta de contado? Recomendación: sí; el bloqueo es solo para vender a crédito.

## 6. Flujos

1. Crédito disponible = límite − suma de saldos de documentos por cobrar de la empresa.
2. Bloqueo: hay bloqueo si el disponible no alcanza o si existe algún documento vencido más los días de gracia; la venta puede seguir con autorización (`fin.credito.autorizar_excedente`).
3. Venta a crédito: dentro de la transacción de la venta se crea el documento por cobrar con vencimiento = fecha + días de plazo.
4. Abono: se cobra en caja (pago en el turno) y se aplica a uno o varios documentos; por defecto, del más antiguo al más reciente; el excedente queda como saldo a favor.
5. Devolución de una venta a crédito: reduce el saldo del documento antes de generar saldo a favor.

## 7. Validaciones

- Límite y plazo no negativos.
- Aplicación no mayor al saldo del documento ni al importe del abono.
- Un documento por cobrar por documento de venta.
- El saldo nunca se edita: se recalcula de sus aplicaciones.

## 8. Excepciones y recuperación

- Con una sola sucursal el crédito compartido es trivial; con varias (V1) aplica la regla de saldo desactualizado de `04-architecture/arquitectura-sincronizacion.md` §7.
- Abono registrado por error: abono de reversa con autorización.
- Cliente con crédito cancelado y saldo pendiente: no compra a crédito; puede abonar.

## 9. Seguridad

Asignar crédito y autorizar excedentes son permisos separados de vender. Cambios de límite en bitácora.

## 10. Pruebas

Unitarias: disponible; bloqueo por vencido; aplicación por antigüedad. Integración: venta a crédito crea documento; excedente con y sin autorización; abono aplicado a varios; saldo a favor aplicado a una venta nueva; con FIN deshabilitado, ventas solo de contado. Aceptación: AC-FIN-01, 02, 03.

## 11. Plan técnico

| Elemento | Detalle |
|---|---|
| Entidades | `LineaCredito`, `DocumentoPorCobrar`, `Abono`, `AplicacionAbono`, `SaldoFavor` |
| Contratos | `Finanzas.Contratos.ICredito`, `ISaldosFavor`; implementa `ISeccionHistorialTercero` |
| Casos de uso | `AsignarCredito`, `ConsultarCreditoDisponible`, `CrearDocumentoPorCobrar`, `RegistrarAbono`, `GenerarEstadoDeCuenta`, `RegistrarSaldoFavor`, `AplicarSaldoFavor` |
| Rutas (DEC-067) | grupo `Creditos`, grupo `PorCobrar`, grupo `Abonos` |
| Eventos | `fin.linea_credito.actualizada`, `fin.documento_cobrar.registrado`, `fin.abono.registrado`, `.revertido`, `fin.aplicacion.registrada`, `fin.saldo_favor.movido`, `fin.credito.bloqueado` |
| Migraciones | Cinco tablas; parámetro de días de gracia |
| Interfaz | Pestaña de crédito en la ficha del cliente; cobro de abono en caja; estado de cuenta imprimible |
| Orden | 1) línea de crédito; 2) documento por cobrar; 3) validación en la venta; 4) abonos; 5) estado de cuenta; 6) saldos a favor |

## 12. Preguntas abiertas

1. ¿El crédito entra en E1? Las fuentes se contradicen (C-13).
2. Días de gracia y saldos iniciales de clientes a cargar.

## 13. Aprobación

| Aprobador | Fecha | Decisión |
|---|---|---|
| Dueño del producto | 2026-12-02 | Aprobada (DEC-133) |

**Dudas para la aprobación:** al final de SPEC-VEN-003. Las técnicas están resueltas en DEC-132 y SC-016.

**Aprobada (DEC-133, Ortega, 2026-12-02),** con las recomendaciones de negocio. Los datos del cliente siguen pendientes y van como parámetros.

**Precisiones del contrato:** al final de SPEC-COM-001 (DEC-145). Prevalecen.
