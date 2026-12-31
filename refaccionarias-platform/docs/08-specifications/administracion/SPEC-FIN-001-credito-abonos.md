# SPEC-FIN-001 — Crédito a clientes, documentos por cobrar, abonos y saldos a favor

| | |
|---|---|
| **Aprobación DEC-207 (2026-12-04)** | **Aprobada** §14 (motivos de reversa pendientes). Prevalece sobre las notas «pendiente de aprobación» de esas secciones |
| Módulo | FIN |
| Entrega | E1 |
| Estado | **Aprobada** el 2026-12-02 por el dueño del producto (DEC-133) |
| Depende de | SPEC-TER-001, SPEC-POS-001 |
| Decisiones | DEC-046; DEC-011 |
| Enmienda | §14, saldos iniciales de cartera: **Aprobada** el 2026-12-04 (DEC-207; D-10 y D-10a a f, DEC-204). Los motivos de reversa (P-SI-7) quedan pendientes |
| Enmienda (2026-12-29, DEC-339) | §15, descuento por liquidación del adeudo total, con autorización y sin efecto fiscal. Prevalece sobre §5.1 donde lo toca |
| Enmienda SC-1348-FIN (2026-12-30; **Aprobada** (DEC-349, 2026-12-30); ficha IT-1348) | §15: el descuento solo se otorga a ventas sin CFDI timbrado, según el estado que FIS da por el contrato C7; §15.7, §15.8, §15.9, AC-FIN-11 y §15.12 acotados. Prevalece sobre DEC-339 (7) donde lo toca |
| Enmienda DEC-353 (2026-12-30; criterio **Aprobado** por Ortega; **no se programa** hasta que Ortega apruebe el resumen) | R-DL-14: el descuento se admite solo sobre lo **pendiente de facturación**, ya no por venta completa. §15.13 nueva: C7 ampliado, en el que cada abono confirmado genera en FIS un evento fiscal trazable e idempotente. Precisa §15.9 |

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
| Criterios de aceptación | AC-FIN-01, 02, 03; AC-FIN-08 a 11 (§15, DEC-339) |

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
- Con bloqueo por vencido o por falta de disponible, **la venta sigue con autorización** `fin.credito.autorizar_excedente`: 428 con `accion: "fin.credito.autorizar_excedente"`, `documentoTipo: "ven.documento"`, `documentoId` (huella del documento de venta y del cliente, no el id de la venta: cambiar cualquiera exige otra autorización; BR-CORE-004, DEC-219), `valorSolicitado` el importe a crédito, `unidad: "importe"`, `limiteUsuario` el crédito disponible (0 si hay vencido), `motivoRequerido: true` (VEN-001 §6.1, tabla de autorizaciones). La autorización es de un solo uso y para su valor exacto.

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
- **Cuerpo:** el de POS-001 (`documentoTipo`, `documentoId` = `abonoId`, `pagos`) más `abono: { terceroId, aplicaciones?: [ { documentoPorCobrarId, importe } ], excedente?: "saldoFavor"|"cambio", observaciones? }`. **Enmienda DEC-339 (2026-12-29):** además `abono.descuento?: { tipo, valor }` y `autorizacionId?` en el cuerpo del cobro, solo para liquidar el total (§15).
- **Importe del abono** = `Σ importe de los pagos − cambio` (el cambio solo sale de efectivo, como en un cobro). Debe ser mayor que cero.
- **Cómo se aplica:**
  - **Sin `aplicaciones`:** por antigüedad, de la más antigua a la más reciente por `vence` (empate: fecha del documento y luego identificador), a todos los documentos abiertos del cliente, hasta agotar el abono (§6.4).
  - **Con `aplicaciones`:** exactamente lo indicado; cada importe es mayor que cero, el documento es del mismo cliente, está abierto y `importe ≤ saldo`. Lo que no se aplica es el excedente.
  - **Excedente:** si el abono es mayor que los saldos aplicables, `excedente: "saldoFavor"` lo registra como saldo a favor del cliente y `"cambio"` lo devuelve como cambio (solo si lo recibido en efectivo alcanza; un pago electrónico nunca genera cambio). Sin `excedente` y con sobrante: 422 `fin.abono.excede_adeudo` con `adeudo` y `sobrante` al nivel del error (§6.4 dice «saldo a favor»; BR-FIN-003 dice «no excede el saldo»; esta distinción pide la decisión explícita, duda N2).
- **Bloqueo y concurrencia:** POS toma el turno (`FOR SHARE`) y llama a `IAbonos.RegistrarAsync`; FIN bloquea los documentos por cobrar involucrados **por identificador** (`FOR UPDATE`) y calcula la aplicación **sobre los saldos ya bloqueados**. En modo automático la concurrencia no produce error: el abono se aplica a lo que realmente quede abierto. En modo explícito, si un saldo bajó mientras tanto, 422 `fin.abono.excede_saldo` con `documentoPorCobrarId` y `saldo` al nivel del error y no se guarda nada. Dos cajas abonando al mismo documento nunca dejan un saldo negativo. *DEC-353 (por especificar; hoy no cambia):* con la operación 3 de C7 (§15.13), el abono tomará primero `ven_documento` y después estos bloqueos. Se coordina con IT-1238.
- **Qué se guarda:** `fin_abono` (`id`, `folio` de la serie `fin.abono`, `tercero_id`, `importe`, `excedente_tipo`, `saldo_favor_id`, `turno_id` opaco, `creado_por`); una `fin_abono_aplicacion` por cada documento (con su importe y `tipo: "abono"`); el saldo a favor si hubo excedente; y POS los pagos con `pagadoTipo: "fin.abono"`. **Ejemplo de AC-FIN-03:** documentos de 500.00 y 300.00; abono de 600.00 sin `aplicaciones` deja saldos 0.00 y 200.00; el mismo abono con `aplicaciones` [300.00, 300.00] deja 200.00 y 0.00.
- **Responde 201** (la de un cobro de POS-001, con `documentoTipo: "fin.abono"`): `{ documentoTipo, documentoId, folio, aplicado, cambio, pagos, turnoId, abono: { id, folio, terceroId, importe, aplicaciones: [ { documentoPorCobrarId, folio, importe, saldoDespues } ], saldoFavor: { id, importe }?, saldoRestanteDelCliente } }`.
- **Errores:** 404 `core.no_existe`; 409 `pos.pago.ya_registrado`; 409 `fin.abono.ya_registrado` (`abonoId` repetido, con el registro); 422 `fin.abono.cliente_no_valido` (tercero sin rol de cliente o de otra empresa); 422 `fin.abono.sin_adeudo` (sin documentos abiertos y sin `excedente: "saldoFavor"`); 422 `fin.abono.excede_adeudo`; 422 `fin.abono.excede_saldo`; 422 `fin.abono.documento_no_es_del_cliente`; 422 `core.datos_invalidos`; y los de POS (`BR-POS-001`, `BR-POS-002`, `pos.turno.de_dia_anterior`, `pos.pago.forma_no_valida`, `pos.pago.referencia_no_valida`). Un cliente con crédito cancelado **sí puede abonar**. Con descuento, además los de §15.8 (DEC-339).
- **`GET /fin/abonos?terceroId&desde&hasta&folio&pagina&tamano`** y **`GET /fin/abonos/{id}`** (`fin.abono.registrar`): `{ id, folio, terceroId, tercero: { id, nombre }, importe, aplicaciones, saldoFavor?, estado: "vigente"|"revertido", reversa?: { id, motivo, creadoEn }, registradoPor: { id, nombre }, creadoEn }`.

**Reversa de un abono** (BR-FIN-003; «abono registrado por error: abono de reversa con autorización», §8)
- **`POST /pos/reembolsos`** con `tipo: "abono"`, `abonoId`, `operacionId` (el identificador de la reversa), `motivoId`, `reembolsos` y `version` (la del abono que se consultó; **obligatoria**: sin ella 422 `core.datos_invalidos` en `version`, y una vieja 409 `core.version_obsoleta` antes de pedir autorización; IT-285). Exige `fin.abono.registrar` y la autorización de la reversa. El motivo es del catálogo `motivos` con `tipo: "reversaAbono"` (pendiente del negocio, duda N5).
- **428:** `accion: "fin.abono.autorizar_reversa"`, `documentoTipo: "fin.abono"`, `documentoId: abonoId`, `valorSolicitado` el importe del abono, `unidad: "importe"`, `limiteUsuario: 0`, `motivoRequerido: true` (permiso nuevo, duda T4).
- **Precisión sobre los 428 de esta especificación (§5.1 y §14):** `documentoTipo` y `documentoId` son datos de la autorización que se guarda (se leen en `GET /core/autorizaciones/{id}`); el cuerpo del 428 es el general de SPEC-CORE-002 §5.1 y no los lleva.
- **Es total:** se revierte el abono entero, no una parte (un abono por una cantidad equivocada se revierte y se vuelve a capturar). Efecto, en una transacción: bloquea el abono y sus documentos por identificador; **inserta una reversa por cada aplicación** (con `compensa_a_id`; el saldo de cada documento vuelve a subir); el saldo a favor que generó el excedente se retira, si no se ha usado; POS registra los pagos negativos en el turno de quien atiende, con las reglas de dinero de VEN-003 §5.1 (misma forma, tope por pago, efectivo del turno). El abono pasa a `revertido`. **Enmienda DEC-339:** si el abono llevó descuento, sus aplicaciones `descuento` se revierten en la misma transacción y no se devuelven por caja (§15.7).
- **Qué lo impide:** el abono ya revertido (409 `fin.abono.ya_revertido`); un saldo a favor derivado del abono que ya se aplicó total o parcialmente (422 `fin.abono.saldo_favor_usado`, con lo usado); un documento por cobrar cancelado cuyas aplicaciones ya se movieron a saldo a favor y se usó. Además (DEC-219, H-45 A; DEC-228), **una devolución que convirtió en saldo a favor lo abonado a alguno de sus documentos** (422 `fin.abono.devuelto_a_saldo_favor`, con `importe` al nivel del error: lo convertido en esos documentos): se rechaza antes de pedir autorización y sin escribir nada, se haya usado o no ese saldo a favor, y aunque se haya convertido solo una parte. Con varios abonos en el documento no se distingue cuál se convirtió: se bloquean todos. Si la devolución solo redujo el adeudo, el abono sí se revierte. Las devoluciones registradas antes de la migración `fin/0006` no quedaron declaradas y no bloquean. El mensaje dice qué lo impide y, si se puede, qué hay que deshacer primero. Un abono con más de un pago se reembolsa en el mismo orden de sus pagos.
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
| | `DeclararAbonosASaldoFavorAsync(documentoVentaId, importe, origen: { tipo, id })` → `{ documentoPorCobrarId, importe }` | VEN la llama en la transacción de la devolución cuando parte de lo abonado pasa a saldo a favor, después de reducir el adeudo (DEC-228). Bajo el candado del cliente comprueba que el adeudo está en cero y que los abonos vigentes menos lo ya declarado alcanzan; si no (una reversa entró en medio), la devolución se repite completa. Guarda la fila en `fin_devolucion_de_abono` (migración `fin/0006`; solo se inserta y se lee) y la bitácora; no mueve saldos ni publica evento propio. Idempotente por `origen` |
| | `CancelarDocumentoPorCobrarAsync(documentoVentaId, origen)` → `{ saldoCancelado, aSaldoFavor }` | Cancela y mueve a saldo a favor lo abonado (arriba). Idempotente por `origen` |
| `ISaldosFavor` | `RegistrarAsync(terceroId, origen: { tipo, id }, importe, motivo?)` → `{ saldoFavorId }` | Crea el saldo. Idempotente por `origen`. El cliente debe ser identificado |
| | `AplicarAsync(terceroId, destino: { tipo, id }, importe)` → `{ aplicado, saldoRestante }` | Del más antiguo al más reciente; `fin.saldo_favor.insuficiente` si no alcanza. Idempotente por `destino` |
| | `RevertirAplicacionAsync(destino)` → `{ revertido }` | Inserta la reversa. Repetirla no falla (0 revertido) |
| | `ConsultarAsync(terceroId)` → `{ saldoTotal, saldos[] }` | Lectura |
| `IAbonos` | `RegistrarAsync(RegistrarAbonoComando)` → `Resultado<AbonoRegistrado>`; `RevertirAsync(abonoId, origen)` → `AbonoRevertido` | Los llama POS. El comando es el cuerpo de «Abono» más `importeAbonado` y `importeEnEfectivo` (sumas que POS ya validó forma por forma), `pagoIds[]`, `turnoId` opaco y `fechaOperacion`. Las reglas son las de «Abono» y «Reversa» |
| `ISeccionHistorialTercero` (de `Terceros.Contratos`) | Implementación de FIN, módulo `fin`, permiso `fin.credito.administrar` o `fin.abono.registrar` | Aporta crédito, saldo, vencido y saldos a favor a la vista única del cliente. **La sección «Crédito» es de empresa** (DEC-209, H5): muestra lo del tercero en todas las sucursales de la empresa de la sesión y no filtra por sucursal |

**Eventos publicados** (sobre y reglas comunes en `catalogo-api.md` §7; completados por DEC-139). FIN los publica en la transacción de quien lo llama (VEN o POS), salvo la línea de crédito y la tarea diaria, que abren la suya. **Cada fila del libro de aplicaciones viaja en un solo evento:** las de un abono, en `fin.abono.*`; las demás, en `fin.aplicacion.registrada`.

| Evento | Cuándo se publica | Cuerpo |
|---|---|---|
| `fin.linea_credito.actualizada` | Alta y cada cambio de la línea (`PUT /fin/creditos/{terceroId}`), también al cancelarla | `{ lineaCreditoId, terceroId, limite, diasPlazo, estado, version, creadoEn }` |
| `fin.documento_cobrar.registrado` | Una vez por documento, en `ICredito.FijarFolioAsync`: ahí la fila queda completa. `ValidarYCrearDocumentoAsync` no publica; VEN siempre hace las dos llamadas en la misma transacción (DEC-132 punto 4) | `{ documentoPorCobrarId, terceroId, documentoVentaId, folio, folioSerie, folioNumero, fechaDocumento, importe, saldo, vence, estado: "abierto", creadoEn }` |
| `fin.abono.registrado` | `IAbonos.RegistrarAsync` | `{ abonoId, folio, folioSerie, folioNumero, terceroId, importe, excedenteTipo, excedenteSaldoFavor, saldoFavorId, estado: "vigente", turnoId, creadoEn, aplicaciones: [ AplicacionDeEvento ], documentos: [ SaldoPorCobrar ] }`. `excedenteSaldoFavor` es el importe que pasó a saldo a favor; cero si no hubo |
| `fin.abono.revertido` | `IAbonos.RevertirAsync` | `{ abonoId, folio, terceroId, importe, estado: "revertido", motivoId, autorizacionId, aplicaciones: [ AplicacionDeEvento ], documentos: [ SaldoPorCobrar ] }`. Las aplicaciones son las filas de reversa |
| `fin.aplicacion.registrada` | Una vez por llamada de `ReducirSaldoDeDocumentoAsync` (devolución) o `CancelarDocumentoPorCobrarAsync` (cancelación y reversa de los abonos que tenía). En la reversa de saldos iniciales (§14.4) no es una por llamada: va uno por cliente con partidas `cargo` revertidas, porque el cuerpo lleva un solo `terceroId` (IT-231) | `{ terceroId, origen: { tipo, id }, aplicaciones: [ AplicacionDeEvento ], documentos: [ SaldoPorCobrar ] }`. Si la cancelación no inserta ninguna fila, va igual, con `aplicaciones: []` y el documento `cancelado` |
| `fin.saldo_favor.movido` | Cada alta, aplicación o reversa de saldo a favor: `RegistrarAsync`, `AplicarAsync`, `RevertirAplicacionAsync`, el excedente de un abono y la cancelación de una venta con abonos. Uno por llamada; en la carga y la reversa de saldos iniciales, uno por cliente, porque el cuerpo lleva un solo `terceroId` (IT-231) | `{ terceroId, movimiento: "alta"\|"aplicacion"\|"reversa", saldos: [ { saldoFavorId, origen: { tipo, id }, importe, saldo, creadoEn } ], aplicaciones: [ { aplicacionId, saldoFavorId, destino: { tipo, id }, importe, compensaAId, creadoEn } ] }`. `saldos` trae cada fila que nació o cambió; en un alta, `aplicaciones` va vacío |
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

Plazo y sonda (DEC-214, IT-285): el abono y su reversa esperan lo mismo que caja (30 s); vencido es «sin respuesta», nunca «no». Un 404 de la consulta no basta: decide la sonda de la clave (la misma ruta del envío, `/pos/cobros` o `/pos/reembolsos`, sin cuerpo; SPEC-CORE-002 §5.1). Al reabrir el abono o la reversa de ese abono con un envío sin resolver, la pantalla lo avisa, lo consulta y no deja mandar otro hasta saberlo; la lista de abonos avisa de los de quien atiende.
4. **Cambio de línea de crédito:** `PUT` con `version`; si se perdió la respuesta, `GET` y comparar `version`.
5. **Aplicación de saldo a favor** a una venta: la de VEN-003 §5.1.
6. Un abono, una reversa o una venta a crédito **nunca quedan a medias**: el pago, el abono, sus aplicaciones y el saldo de los documentos están todos o ninguno.

**Un solo abono sin respuesta por cliente en el navegador** (precisión DEC-224, H-03 B; IT-359; aprobada bajo DEC-227):
- a) Mientras el diario local de quien atiende tenga un abono de un cliente sin respuesta definitiva, de cualquier pestaña, la pantalla no envía otro abono de ese cliente. Se comprueba al capturar y otra vez justo antes de enviar, con el envío propio ya anotado. Repetir **ese mismo** envío (misma clave) y consultarlo se permiten siempre.
- b) El diario de cobros no guarda el cliente. La pantalla anota, antes de enviar, en un diario propio (el diario común, `fin.abonos-por-cliente`), el `abonoId` y un resumen del identificador del cliente: ni el identificador ni otro dato suyo. Si de un abono sin respuesta falta esa nota (anotado antes de esta regla, o la nota no se pudo escribir), no se envía ningún abono hasta resolverlo.
- c) Un abono de otro cliente se permite, con aviso. No cambia que un abono recuperado del que ni la consulta ni la sonda dicen nada bloquea en su pestaña cualquier abono hasta saberlo.
- d) Cómo se resuelve, y así lo dice la pantalla: con la pestaña dueña abierta, allá («Consultar si ya se registró» o «Reintentar con los mismos datos»; si cerró el panel, volviendo a abrir «Registrar abono»); cerrada, con «Consultar si quedó registrado» o al reabrir «Registrar abono». Con Web Locks una pestaña cerrada se recupera al instante; sin ellos, cuando vence su latido (hasta 3 minutos). Solo una respuesta definitiva (consulta y, con 404, sonda) quita el bloqueo.
- e) Límites: solo el mismo navegador y la misma persona (el diario es por persona); no cubre otro equipo, otro navegador ni otra persona. A los 7 días la anotación caduca. El mostrador (venta) sigue solo con aviso.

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

## 14. Enmienda: saldos iniciales de cartera — Aprobada (DEC-207)

| | |
|---|---|
| Estado | **Aprobada** por el dueño del producto el 2026-12-04 (DEC-207), con las recomendaciones de §14.10 para P-SI-1, P-SI-3 a P-SI-6, P-SI-8 y P-SI-9, y 5,000 filas por archivo (P-SI-2). Los motivos de reversa (P-SI-7) siguen pendientes del negocio: sin ellos no se revierte |
| Origen | D-10 y D-10a a D-10f de `docs/hoja-de-decisiones-2026-12-04.md`, aceptadas en DEC-204; borrador `docs/borradores/saldos-iniciales-de-cartera.md`; acta INV/COM/FIN/CORE (Q4, P3); `10-sdd/checklist-liberacion.md` 8.4; IMP-P15 de `docs/borradores/importacion-de-terceros.md` |
| Clasificación | **Compleja** (dinero, varias tablas, concurrencia; DEC-104): integración .NET, revisor y mutaciones (DEC-110) |
| Entrega | E1: la lista de liberación pide la cartera cargada y conciliada antes de operar (8.4) |
| Qué sustituye | La parte de «saldos iniciales» de N3 (§5.1) y de la pregunta abierta 2 (§12). Los días de gracia (`fin.dias_gracia`) siguen como están. Lo demás de §1 a §13 no cambia; donde esta sección agrega algo a un objeto o un evento existentes, prevalece esta sección |

Ningún importe, plazo, límite, cliente, motivo ni fecha real entra al repositorio (DEC-126, DEC-128): los datos los da el negocio al cargar. Los números de los ejemplos y de las pruebas son sintéticos.

**Lo decidido (DEC-204) y dónde se aplica**

| Id | Decisión | Aplicación |
|---|---|---|
| D-10 | La cartera se migra por una enmienda a esta especificación, **después** de la importación de terceros y con la misma `clave_externa` | §14.1, §14.4 (columna `cliente`), §14.9 (orden) |
| D-10a | Un saldo por cada documento anterior, no uno global por cliente | Una fila del archivo = una partida (§14.4) |
| D-10b | Se conservan la fecha y el vencimiento originales | `fecha_documento` y `vence` obligatorios; nunca se calculan (R3) |
| D-10c | Se cargan también los saldos a favor, aparte de lo que se debe | `tipo = favor` (R4) |
| D-10d | Cliente sin línea o que excede el límite: se carga el saldo y se detiene el crédito nuevo | R6 |
| D-10e | Sin sobrescritura al recargar; corrección solo por reversa con motivo | R8, R9 |
| D-10f | Permiso propio, solo Administrador de empresa, con simulación y total conciliado contra el archivo | §14.5, R10, R11 |

### 14.1 Alcance

**Incluye:** carga, desde un archivo CSV, de los saldos **por cobrar** de clientes que vienen del sistema anterior, uno por documento anterior con su fecha y su vencimiento, y de los **saldos a favor** iniciales; simulación obligatoria; reporte por fila; totales de control para conciliar; consulta de cargas; reversa de una carga completa o de una partida que nadie ha tocado; marca de «saldo inicial» en por cobrar y estado de cuenta; comprobaciones de la verificación diaria.

**No incluye:** asignar líneas de crédito, límites o plazos (siguen siendo uno por uno con `PUT /fin/creditos/{terceroId}`, N1; pregunta P-SI-4); cuentas por pagar a proveedores (V1); anticipos iniciales (FR-FIN-011, E2); intereses; antigüedad de saldos (V1); alta o cambio de clientes (TER, importación de terceros, D-11); el historial del sistema anterior (importe original, abonos previos; P-SI-1).

**Fuera de caja, de VEN y de FIS:** el saldo inicial no es una venta. No pasa por un turno, no tiene folio de venta, no mueve inventario, no se factura ni genera nota de crédito (reglas duras 3, 5 y 9 no se tocan). FIN no llama a VEN, POS ni INV; solo a TER, por contrato (regla dura 3).

### 14.2 Reglas

| Id | Regla |
|---|---|
| R1 | **Un saldo inicial por cobrar es un documento por cobrar más** (BR-FIN-004): vive en `fin_documento_cobrar` con origen «saldo inicial», `importe` = saldo pendiente de la fila al corte y `saldo` derivado del libro igual que los demás. Cuenta en el saldo del cliente, en `disponible`, en `excedido`, en el bloqueo por vencido (`vence + fin.dias_gracia < hoy`), en el abono por antigüedad y en el estado de cuenta. Nada de §5.1 distingue el origen salvo lo que esta sección dice |
| R2 | **Un saldo a favor inicial es un saldo a favor más** (FR-FIN-012): vive en `fin_saldo_favor` con `origen_tipo = 'fin.saldo_inicial'`; se aplica igual que los demás, a ventas nuevas (N6), del más antiguo al más reciente por fecha de alta |
| R3 | **Fecha y vencimiento originales** (D-10b): `fecha_documento` y `vence` vienen en el archivo y se copian; `vence` **nunca** se calcula con el plazo de la línea. `fecha_documento ≤ fechaCorte ≤ hoy` (fecha local de la sucursal) y `vence ≥ fecha_documento`. Un `vence` ya pasado es válido y produce la advertencia `vencido` |
| R4 | **Una fila, una partida** (D-10a, D-10c): `tipo = cargo` crea un documento por cobrar; `tipo = favor` crea un saldo a favor. Un cliente puede tener las dos clases de partidas en el mismo archivo; **no se compensan entre sí** al cargar (cada una queda como vino; el cliente las usa con las reglas de siempre) |
| R5 | **Cliente** (D-10): se reconoce por la `clave_externa` de TER (IMP-P3), por contrato con TER. Debe existir en la empresa, tener rol de cliente y no ser el «público en general» (BR-TER-005). Inactivo o bloqueado en TER: advertencia, no error (P-SI-6) |
| R6 | **Sin línea o excedido** (D-10d): el saldo se carga. Sin línea, el cliente puede abonar y no compra a crédito (`fin.credito.sin_linea`, §8). Si su saldo supera el límite queda `excedido` con `disponible` 0, como al bajar un límite, y toda venta a crédito nueva pide la autorización `fin.credito.autorizar_excedente` de §5.1 (FR-FIN-002: excepción autorizada). La carga **no crea, cambia ni cancela** líneas de crédito y **no pide** la autorización de excedente: no es una venta. Es advertencia (`sin_linea`, `excede_limite`), no error |
| R7 | **Todo o nada:** con un solo error en cualquier fila no se escribe ninguna partida; la carga queda `fallida` y consultable con sus errores |
| R8 | **Sin sobrescritura** (D-10e): la misma `cliente` + `tipo` + `referencia` ya cargada y viva es error de fila `fin.saldo_inicial.ya_cargado`, con el `cargaId`; no se trata como «sin cambio» ni actualiza nada (en dinero, una recarga silenciosa esconde un doble cargo). Repetida dentro del mismo archivo: `fin.saldo_inicial.referencia_repetida` |
| R9 | **Corrección solo por reversa con motivo** (D-10e): no hay `PUT`, `PATCH` ni `DELETE` (405). Se revierte la partida o la carga (§14.4) y se carga de nuevo la fila correcta; una partida revertida deja de estar viva y su referencia se puede volver a cargar. Solo se revierte **lo que nadie ha tocado**: sin aplicaciones vigentes de abono, devolución, cancelación ni saldo a favor sobre sus documentos y sin aplicaciones sobre sus saldos a favor. Si las hay, primero se revierten por sus rutas (reversa de abono, §5.1) |
| R10 | **Simulación obligatoria** (D-10f): `simular` no tiene valor por omisión. Aplicar exige la `huella` de una simulación sin errores del **mismo archivo** y la misma `fechaCorte`, hecha por la misma empresa |
| R11 | **Total conciliado contra el archivo** (D-10f): para aplicar, quien carga escribe el total por cobrar y el total a favor que da el reporte del sistema anterior a la fecha de corte; deben coincidir **al centavo** con la suma del archivo. Si no: 422 `fin.saldo_inicial.totales_no_cuadran` con `calculado` y `esperado`, y nada se escribe. También la cuenta de partidas de cada tipo (P-SI-3) |
| R12 | **Aislamiento** (reglas duras 4; BR-FIN-001): empresa y sucursal de la sesión; ninguna ruta ni columna del archivo acepta empresa o sucursal. Los saldos son de la empresa; la carga y sus partidas llevan la sucursal que la aplicó |
| R13 | **Bloqueo y orden** (§5.1 y `fin/0002`): al aplicar o revertir, por cliente en orden de `terceroId`: `fin_cliente_candado`, la línea si existe, y documentos y saldos a favor por identificador. Una venta a crédito o un abono del mismo cliente se serializa con la carga; nunca se lee un saldo sin el candado |
| R14 | **Bitácora** (BR-CORE-003): una entrada por carga aplicada (totales, cuentas, fecha de corte, huella), una por cada reversa (motivo, autorización, importe) y una por carga fallida al aplicar. No una por fila |
| R15 | **Idempotencia y eventos** (regla dura 11): aplicar y revertir aceptan `Idempotency-Key` y publican sus eventos en la misma transacción (§14.4) |
| R16 | **Advertencias** (no bloquean; se listan en la simulación y se guardan en la carga): `sin_linea`, `excede_limite`, `vencido` (el cliente queda bloqueado para crédito; la tarea diaria lo avisa), `cliente_inactivo`, `cliente_con_movimientos` (ya tiene ventas a crédito, abonos o saldos a favor en este sistema: revisar que el saldo anterior no los incluya; P-SI-5) |
| R17 | **Núcleo sin giro** (regla dura 2): nada de la carga es automotriz, de taller ni fiscal; `observaciones` no lleva datos fiscales ni personales |

### 14.3 Datos y migración

**Decisión de fondo (técnica, del coordinador; T-SI-1).** Hoy `fin_documento_cobrar.documento_venta_id` es `NOT NULL` y único, y `ICredito` localiza el documento por él. Un saldo inicial no tiene venta. Se recomienda **la columna de origen**: el mismo documento por cobrar con `origen_tipo`, `documento_venta_id` nulo en los saldos iniciales, y una tabla de partidas que guarda la referencia anterior y la unicidad para los dos tipos. Se descartan un identificador sintético en `documento_venta_id` (el campo diría «venta» y apuntaría a nada; REP y el central lo confundirían) y una tabla aparte de saldos (duplicaría saldo, vencido, abono y estado de cuenta). `ICredito` sigue buscando por `documentoVentaId` y nunca encuentra un saldo inicial, así que el contrato con VEN no cambia.

**Migración `database/migrations/fin/0003_saldos_iniciales.sql`** (única migración de la enmienda; convenciones de `fin/0001`):

1. `fin_documento_cobrar`:
   - `documento_venta_id BINARY(16) NULL` (antes `NOT NULL`). La llave única sigue: MySQL admite varios nulos.
   - `origen_tipo VARCHAR(30) COLLATE utf8mb4_bin NOT NULL DEFAULT 'ven.documento'`, con verificación `origen_tipo IN ('ven.documento', 'fin.saldo_inicial')` y de coherencia `(origen_tipo = 'ven.documento') = (documento_venta_id IS NOT NULL)`. Las filas existentes quedan `ven.documento` por el valor por omisión, sin actualización de datos.
   - En un saldo inicial, `folio` lleva la referencia anterior (para que listas y estado de cuenta la muestren sin otra lectura); `folio_serie` y `folio_numero` quedan nulos.
2. `fin_saldo_inicial_carga` (nueva): `id`, `empresa_id`, `sucursal_id`, `estado` (`simulada`, `aplicada`, `fallida`, `revertida`), `nombre_archivo`, `huella BINARY(32)` (SHA-256 del archivo), `fecha_corte DATE`, `total_filas`, `filas_con_error`, `filas_con_advertencia`, `partidas_cargo`, `importe_por_cobrar DECIMAL(14,2)`, `partidas_favor`, `importe_a_favor DECIMAL(14,2)`, `clientes`, `total_por_cobrar_esperado` y `total_a_favor_esperado` (nulos en simulación), `errores JSON NULL` (hasta 10,000), `advertencias JSON NULL`, `reversa_motivo_id`, `reversa_autorizacion_id`, `revertida_en` (nulos), columnas de creación y cambio, `version`. Llaves a empresa, sucursal y usuarios; índice `(empresa_id, creado_en)`. Solo se actualizan `estado` y los datos de la reversa.
3. `fin_saldo_inicial_partida` (nueva; una fila por partida aplicada): `id`, `empresa_id`, `sucursal_id`, `carga_id` (llave a la carga), `tercero_id` (llave a `ter_tercero`, como en `fin_documento_cobrar`), `tipo` (`cargo`, `favor`), `referencia_anterior VARCHAR(40) COLLATE utf8mb4_bin`, `fila INT`, `importe DECIMAL(14,2)` (> 0), `documento_cobrar_id NULL` (llave, única), `saldo_favor_id NULL` (llave, única), `observaciones VARCHAR(200) NULL`, `revertida TINYINT(1) NOT NULL DEFAULT 0`, `reversa_operacion_id NULL`, `revertida_en NULL`, creación, `version`. Verificaciones: `(tipo = 'cargo') = (documento_cobrar_id IS NOT NULL)`, `(tipo = 'favor') = (saldo_favor_id IS NOT NULL)`. Única generada **`vivo`** = `IF(revertida = 0, CONCAT(empresa_id, tercero_id, tipo, referencia_anterior), NULL)`: la misma partida viva no se carga dos veces (R8) y una revertida libera la referencia (R9). Solo se actualizan los datos de la reversa.
4. `fin_saldo_favor`: sin cambio de forma. Un saldo a favor inicial lleva `origen_tipo = 'fin.saldo_inicial'` y `origen_id` = `id` de su partida; la llave única existente impide duplicarlo.
5. Libro: la reversa de un cargo es una fila de `fin_abono_aplicacion` con `tipo = 'cancelacion'`, `origen_tipo = 'fin.saldo_inicial_reversa'` y `origen_id` = `operacionId`, por el saldo vigente; la de un favor, una fila de `fin_saldo_favor_aplicacion` con destino `{ tipo: 'fin.saldo_inicial_reversa', id: operacionId }`. Ninguna verificación existente las impide (`origen_tipo` y `destino_tipo` no tienen lista cerrada); nada se borra ni se edita.
6. Privilegios (`TablasDeFinanzas`): lectura, inserción y actualización en las dos tablas nuevas, como las demás de FIN; sin borrado.
7. Datos existentes: ninguno cambia. La vuelta atrás de la migración solo es posible sin saldos iniciales cargados (`documento_venta_id` no podría volver a `NOT NULL`); lo dice el encabezado de la migración.

**Migración `database/migrations/fin/0004_operacion_de_reversa_de_la_carga.sql`** (IT-288; aditiva, sin tocar datos): `fin_saldo_inicial_carga.reversa_operacion_id BINARY(16) NULL`, con llave única `(empresa_id, reversa_operacion_id)`. La guarda toda reversa de una carga entera, tenga o no partidas vivas; así su repetición se reconoce y dos cargas no se revierten enteras con el mismo `operacionId`. Las cargas revertidas antes quedan con nulo y sus partidas siguen reconociendo la repetición. Entre reversas simultáneas de cargas distintas la unicidad la da `fin/0005`.

**Migración `database/migrations/fin/0005_operaciones_de_reversa_de_saldos_iniciales.sql`** (IT-293; aditiva, sin llenado): tabla `fin_saldo_inicial_reversa_operacion` (`empresa_id`, `operacion_id`, `sucursal_id`, `carga_id`, `creado_en`, `creado_por`), con llave primaria `(empresa_id, operacion_id)` y llaves a empresa, sucursal, carga y usuario. Privilegios: lectura e inserción. Toda reversa, de carga o de partida, inserta su operación en la misma transacción, tras la autorización y antes de cualquier efecto; la que pierde responde 409 `fin.saldo_inicial.operacion_repetida` con el registro y se revierte entera, y su autorización queda disponible. Las reversas anteriores no tienen fila: su repetición se reconoce por las partidas y la carga.

**Tipo de motivo:** `reversaSaldoInicial` en el catálogo `motivos` (como `reversaAbono`, N5). Sin semilla: los motivos los da el negocio (P-SI-7).

### 14.4 Contrato de API

Prefijo `/api/v1/fin`; convenciones de `catalogo-api.md` §1 y de §5.1 (listas, idempotencia, importes, aislamiento, sin edición, errores comunes).

| Método | Ruta | Permiso | Idempotente |
|---|---|---|---|
| `GET` | `/saldos-iniciales/plantilla` | `fin.saldo_inicial.cargar` | No |
| `POST` | `/saldos-iniciales` (multiparte) | `fin.saldo_inicial.cargar` | Sí |
| `GET` | `/saldos-iniciales?estado&desde&hasta&pagina&tamano` | `fin.saldo_inicial.cargar` | No |
| `GET` | `/saldos-iniciales/{id}?pagina&tamano` | `fin.saldo_inicial.cargar` | No |
| `POST` | `/saldos-iniciales/{id}/revertir` | `fin.saldo_inicial.cargar` y autorización | Sí |
| `POST` | `/saldos-iniciales/partidas/{partidaId}/revertir` | `fin.saldo_inicial.cargar` y autorización | Sí |

**Con el módulo apagado (DEC-224, H-23 A; IT-362).** Los tres `GET` de la tabla (`/saldos-iniciales/plantilla`, `/saldos-iniciales` y `/saldos-iniciales/{id}`) son lectura histórica y se agregan a las rutas de FIN de DEC-212: responden con FIN apagado, con el mismo permiso `fin.saldo_inicial.cargar` y el mismo aislamiento por empresa; el tipo de PC y la sesión se exigen igual. La plantilla solo trae encabezados y entra porque la decisión cubre los `GET /saldos-iniciales*`, aunque el criterio general de DEC-212 deja fuera las plantillas. La carga (simular y aplicar) y las dos reversas siguen en 403 `core.modulo.deshabilitado`, aunque `acciones` de una carga consultada traiga `revertir`.

**Plantilla y archivo.** CSV con la lectura de CAT e INV: UTF-8 con o sin BOM o Windows-1252; coma o punto y coma; RFC 4180. La plantilla trae BOM y solo encabezados. `.xlsx` se rechaza con el mensaje de guardarlo como CSV (DEC-128). Columna desconocida o faltante: rechazo del archivo completo. Tope por archivo: 5,000 filas y 5 MB, en la misma petición, sin segundo plano (P-SI-2); con más, varios archivos.

| Columna | Obligatoria | Regla |
|---|---|---|
| `cliente` | Sí | `clave_externa` del cliente en TER (R5); hasta 50; se compara sin distinguir mayúsculas, como en TER |
| `tipo` | Sí | `cargo` o `favor` |
| `referencia` | Sí | Folio del sistema anterior, hasta 40, tal como lo da el negocio; único por cliente y tipo en el archivo y entre las partidas vivas (R8) |
| `fecha_documento` | Sí en `cargo`; vacía en `favor` | `AAAA-MM-DD` (R3) |
| `vence` | Sí en `cargo`; vacía en `favor` | `AAAA-MM-DD` (R3) |
| `saldo` | Sí | Importe pendiente a la fecha de corte; mayor que 0; punto decimal y dos decimales como máximo. MXN (E1) |
| `observaciones` | No | Hasta 200 (R17) |

**`POST /saldos-iniciales`** (multiparte): `archivo`, `simular` (obligatorio), `fechaCorte` (obligatoria), y para aplicar además `huella`, `totalPorCobrarEsperado` y `totalAFavorEsperado`; `partidasCargoEsperadas` y `partidasFavorEsperadas` son opcionales (P-SI-3) y, si llegan, se concilian. La `Idempotency-Key` admite el cuerpo de hasta 5 MB (como IT-088).
- **Simular** (`simular=true`): valida todo, guarda la carga `simulada` con totales, errores y advertencias, y responde 200 con el objeto carga. No escribe partidas, documentos, saldos a favor, bitácora ni eventos.
- **Aplicar** (`simular=false`): exige huella y totales (R10, R11); vuelve a validar todo dentro de la transacción, con los candados de R13. Sin errores: 201 con la carga `aplicada` y `Location`. Con errores: 422 `fin.saldo_inicial.con_errores` con el `cargaId` (la carga queda `fallida`) y los primeros 100 errores.

**Objeto carga:** `{ id, estado, nombreArchivo, fechaCorte, huella, totalFilas, filasCorrectas, filasConError, filasConAdvertencia, partidasCargo, importePorCobrar, partidasFavor, importeAFavor, clientes, esperado?: { porCobrar, aFavor, partidasCargo, partidasFavor }, resumenPorCliente: [ { terceroId, nombre, clave, partidasCargo, porCobrar, vencido, aFavor, limite?, excedido, advertencias } ], partidas: [ { id, fila, terceroId, tipo, referencia, importe, saldoActual, revertida, documentoPorCobrarId?, saldoFavorId?, version } ], errores: [ { fila, columna, codigo, mensaje } ], advertencias: [ misma forma ], creadoPor: { id, nombre }, creadoEn, reversa?: { motivoId, autorizadoPor, revertidaEn }, acciones: [ "revertir" ]?, version }`. En el detalle, `resumenPorCliente`, `partidas`, `errores` y `advertencias` van paginados con `pagina` y `tamano`; la lista no los trae. `pagina` y `tamano` valen para las cuatro listas, sin total por lista. En `resumenPorCliente`, `advertencias` son códigos de R16 y `vencido` es un importe. `partidas[].version` es la propia de la partida (§14.3). `acciones` incluye `revertir` solo si la carga está `aplicada`, nada de ella se ha tocado y el usuario tiene el permiso.

**Reversa** (`POST /saldos-iniciales/{id}/revertir` y `/saldos-iniciales/partidas/{partidaId}/revertir`): cuerpo `{ operacionId, motivoId, autorizacionId?, version }`. En la reversa de carga, `version` es la de la carga; en la de partida, la de la partida, y contra ella se compara el 409 `core.version_obsoleta`. Sin autorización: 428 con `accion: "fin.saldo_inicial.autorizar_reversa"`, `documentoTipo: "fin.saldo_inicial_carga"` o `"fin.saldo_inicial_partida"`, `documentoId`, `valorSolicitado` el importe vigente que se revierte, `unidad: "importe"`, `limiteUsuario: 0`, `motivoRequerido: true`. Efecto, en una transacción: por cada partida `cargo`, la fila de cancelación del libro (el documento queda `cancelado`); por cada `favor`, la aplicación que lo agota; la partida queda `revertida`. Revertir la carga revierte todas sus partidas vivas y la pasa a `revertida`; revertir una partida deja la carga `aplicada`. Responde 200 con la carga actualizada.

**Cambios en objetos existentes** (campos agregados; no cambian la versión de la ruta):
- Documento por cobrar (`GET /fin/por-cobrar` y detalle): `origen: "venta" | "saldoInicial"`, `referenciaAnterior?`, `cargaId?`, `partidaId?`; `documentoVentaId` es nulo en un saldo inicial.
- Estado de cuenta: el movimiento `cargo` de un saldo inicial lleva `documento: { id, folio: referenciaAnterior }` y `origen: "saldoInicial"`; la reversa aparece como movimiento `cancelacion`.
- Saldo a favor: `origen: { tipo: "fin.saldo_inicial", id: partidaId }` y `referenciaAnterior`.

**Contrato con TER (nuevo; lo implementa TER).** `ITerceros.BuscarPorClavesExternasAsync(empresaId, claves)` → diccionario `clave → TerceroResumen` con lo necesario para R5 (rol de cliente, activo, público en general). Lectura en lote, sin bloqueo; las claves que no existen no aparecen. FIN nunca lee `ter_tercero` (arquitectura modular). Depende de la columna `clave_externa` de la importación de terceros (D-11).

**Eventos** (sobre común de `catalogo-api.md` §7; publicados en la transacción de la carga o la reversa; cada fila del libro viaja en un solo evento, como en §5.1):
- `fin.documento_cobrar.registrado` **versión 2**: agrega `origenTipo` y `referenciaAnterior`; `documentoVentaId`, `folioSerie` y `folioNumero` pueden ir nulos. Es un cambio de significado de un evento publicado (control de cambios §5, eventos; T-SI-2). Uno por partida `cargo`.
- `fin.saldo_favor.movido` (`movimiento: "alta"`) por las partidas `favor` (uno por cliente, con todas sus filas; IT-231) y (`movimiento: "aplicacion"`) en la reversa.
- `fin.aplicacion.registrada` con las filas de cancelación de la reversa (`origen: { tipo: "fin.saldo_inicial_reversa", id: operacionId }`), uno por cliente, con todas sus filas (§5.1; IT-231).
- Nuevos, de resumen y sin filas: `fin.saldo_inicial.aplicado` `{ cargaId, fechaCorte, partidasCargo, importePorCobrar, partidasFavor, importeAFavor, clientes, creadoEn }` y `fin.saldo_inicial.revertido` `{ cargaId, partidaIds[], operacionId, motivoId, autorizacionId, importePorCobrar, importeAFavor, creadoEn }`.
- `fin.credito.bloqueado` **no** se publica en la carga: lo publica la tarea diaria al detectar el vencido, como hoy (T6).

**Si se pierde la respuesta:** mismo cuerpo y clave devuelven la respuesta guardada; sin la clave, `GET /saldos-iniciales?desde=` muestra si la carga quedó `aplicada`; un reintento de aplicar el mismo archivo con otra clave falla por `ya_cargado` en todas las filas (R8), nunca duplica. Una reversa con el mismo `operacionId` y otra clave responde 409 con el registro, también si la carga no tenía partidas vivas o si se pide sobre otra carga (el registro es el de la carga que lo usó; IT-288).

**Pantalla** (para la ficha de interfaz): en `app/credito`, «Saldos iniciales», asistente como el de existencia inicial (`app/inventarios/apertura.ts`): plantilla, fecha de corte, archivo, simular, resumen por cliente, errores y advertencias paginados, captura de los totales de control y aplicar (habilitado solo tras simular sin errores). Lista de cargas con su detalle y «Revertir» cuando `acciones` lo trae. Marca «Saldo inicial» con la referencia en por cobrar, estado de cuenta y saldos a favor. Teclado completo según el Design System (`diseno-interfaz.md`).

### 14.5 Permisos y autorizaciones

| Permiso | Para qué | Roles (`permisos.md`) |
|---|---|---|
| `fin.saldo_inicial.cargar` (nuevo) | Plantilla, simular, aplicar, consultar cargas y pedir reversas | Solo AE, «Administrador de empresa» (D-10f). Alcance de empresa |
| `fin.saldo_inicial.autorizar_reversa` (nuevo) | Autorizar la reversa de una carga o partida | Solo AE, como `fin.abono.autorizar_reversa` (P-SI-8) |

Con la autoautorización apagada (SPEC-CORE-002, parámetro), quien pide la reversa no la autoriza: hace falta un segundo Administrador de empresa. Los permisos los declara el módulo (`DeclaracionFinanzas`) y entran al rol semilla «Administrador de empresa». Consultar por cobrar, estado de cuenta y saldos a favor sigue con los permisos de §5.1.

### 14.6 Errores

| HTTP | Código | Cuándo |
|---|---|---|
| 403 | `core.permiso.denegado` | Sin `fin.saldo_inicial.cargar` |
| 404 | `core.no_existe` | Carga o partida de otra empresa o inexistente |
| 405 | `core.ruta.metodo_no_permitido` | `PUT`, `PATCH` o `DELETE` sobre cargas o partidas |
| 409 | `core.version_obsoleta` | `version` vieja en una reversa: la de la carga o la de la partida, según la ruta |
| 409 | `fin.saldo_inicial.transicion_invalida` | Revertir una carga no `aplicada` o una partida ya revertida |
| 409 | `fin.saldo_inicial.operacion_repetida` | Mismo `operacionId` con otra clave; trae el registro |
| 422 | `fin.saldo_inicial.archivo_no_valido`, `.archivo_demasiado_grande` | Formato, encabezado, columnas, filas o bytes |
| 422 | `fin.saldo_inicial.simulacion_requerida`, `.simulacion_obsoleta` | Aplicar sin huella, o con huella de otro archivo, otra fecha de corte o una simulación con errores |
| 422 | `fin.saldo_inicial.totales_requeridos`, `.totales_no_cuadran` | R11; `totales_requeridos` solo por los dos importes. `totales_no_cuadran` lleva `calculado` y `esperado` al nivel del error |
| 422 | `fin.saldo_inicial.con_errores` | Aplicar con errores de fila; trae `cargaId` y los primeros 100 |
| 422 | `fin.saldo_inicial.con_aplicaciones` | Reversa de algo ya tocado (R9); trae en `pendientes`, al nivel del error, lo que hay que revertir antes |
| 422 | `fin.saldo_inicial.fecha_corte_no_valida` | `fechaCorte` posterior a hoy |
| 428 | `requiere-autorizacion` | Reversa (§14.4) |

**Datos de los errores** (contrato fijado en la ficha IT-225, tras su revisión):

- `totales_no_cuadran`: `calculado` y `esperado`, ambos `{ porCobrar, aFavor, partidasCargo, partidasFavor }`, con importes numéricos; en `esperado` se omiten las cuentas no enviadas.
- `con_aplicaciones`: `pendientes: [ { partidaId, origen: { tipo, id }, folio, importe } ]`, con `importe` numérico. La pantalla nombra los tipos `fin.abono`, `ven.devolucion` y `ven.documento`; otro `tipo` lo muestra tal cual.

**Errores por fila** (en `errores`, con fila y columna; el mensaje no repite identificadores fiscales): `core.datos_invalidos` (fechas, importes, enumerados, largos, columna vacía u obligatoria), `fin.saldo_inicial.cliente_no_encontrado`, `fin.credito.cliente_no_valido` (sin rol de cliente o público en general), `.fecha_posterior_al_corte`, `.vence_anterior`, `.referencia_repetida`, `.ya_cargado`.

### 14.7 Criterios de aceptación

Propuestos para `02-requirements/criterios-aceptacion.md` como AC-FIN-04 a 07 (numeración la asigna quien edite ese documento). Cada uno pasa o falla.

- **CA-SI-1 (simular sin escribir).** Dado un archivo correcto, al simular se obtienen totales, resumen por cliente y advertencias, y no se escribe ninguna fila en documentos por cobrar, saldos a favor, partidas, bitácora ni eventos.
- **CA-SI-2 (conciliación).** Dado un archivo cuya suma por cobrar difiere en 0.01 del total esperado capturado, aplicar responde `totales_no_cuadran` y no escribe nada; con los totales iguales al centavo, se aplica y la suma de saldos de las partidas de la carga es igual a los totales guardados.
- **CA-SI-3 (se comporta como cartera).** Dado un cliente con un saldo inicial vencido más los días de gracia, una venta a crédito pide `fin.credito.autorizar_excedente`; un abono sin aplicaciones se aplica primero al documento de `vence` más antiguo, sea saldo inicial o venta.
- **CA-SI-4 (sin sobrescritura y corrección por reversa).** Volver a aplicar el mismo archivo da `ya_cargado` en cada fila y no cambia ningún saldo; revertir una partida intacta con motivo y autorización la cancela, y la misma referencia se puede cargar de nuevo; una partida con un abono vigente no se revierte (`con_aplicaciones`).

### 14.8 Casos de prueba

Datos sintéticos generados por la prueba; nada del cliente. Integración .NET filtrada a `Finanzas` (y una corrida de `Ventas` y `Caja` por la regresión del caso 18), 10 minutos como máximo por corrida.

| # | Caso | Resultado esperado |
|---|---|---|
| 1 | Plantilla | Solo encabezados, con BOM, en el orden de §14.4 |
| 2 | Simular archivo correcto: 3 clientes, cargos y un saldo a favor | Totales y resumen; cero filas escritas fuera de la carga `simulada` (CA-SI-1) |
| 3 | Aplicar sin huella, con huella de otro archivo, con otra fecha de corte, sin totales, con total distinto por 0.01 | El 422 que corresponde; nada escrito (CA-SI-2) |
| 4 | Aplicar correcto | Documentos `origen_tipo = 'fin.saldo_inicial'`, `documento_venta_id` nulo, `folio` = referencia, `fecha_documento` y `vence` del archivo; saldos a favor; partidas; eventos en la misma transacción; una entrada de bitácora |
| 5 | Una fila con error entre 1,000 correctas | Nada escrito; carga `fallida` con la fila y columna señaladas |
| 6 | Misma referencia del mismo cliente y tipo dos veces en el archivo; y ya cargada viva | `referencia_repetida`; `ya_cargado` con `cargaId` (CA-SI-4) |
| 7 | Misma referencia en `cargo` y en `favor` del mismo cliente | Ambas se cargan (la unicidad es por tipo) |
| 8 | Abono por caja sin `aplicaciones` a un cliente con saldo inicial y una venta a crédito de `vence` más reciente | Se aplica primero al saldo inicial (CA-SI-3) |
| 9 | Saldo inicial vencido más `fin.dias_gracia` | Advertencia `vencido`; venta a crédito con 428 `fin.credito.autorizar_excedente`; la tarea diaria publica `fin.credito.bloqueado` una sola vez |
| 10 | Cliente con límite menor que su saldo inicial | Advertencia `excede_limite`; aplicado; línea `excedido`; `disponible` 0; no se cambia la línea |
| 11 | Cliente sin línea | Advertencia `sin_linea`; puede abonar; venta a crédito `fin.credito.sin_linea` |
| 12 | Clave inexistente, público en general, sin rol cliente, clave de otra empresa | Error de fila; 404 al consultar una carga ajena |
| 13 | Venta a crédito y abono del mismo cliente concurrentes con la carga | Se serializan por el candado; saldos correctos; sin interbloqueo |
| 14 | Reversa de carga intacta | 428; con autorización de otro AE, documentos `cancelado`, saldos a favor agotados, partidas y carga `revertida`; eventos y bitácora |
| 15 | Reversa con un abono aplicado o un saldo a favor usado | 422 `con_aplicaciones`; tras revertir el abono, procede |
| 16 | Reversa de una partida y recarga de la misma referencia | Procede; la nueva vive y la anterior queda cancelada (CA-SI-4) |
| 17 | Misma `Idempotency-Key` y cuerpo / otro cuerpo; mismo `operacionId` con otra clave | Respuesta guardada / 422 / 409 |
| 18 | Venta a crédito, devolución y cancelación con filas de `documento_venta_id` nulo en la tabla | Pruebas actuales de FIN, VEN y POS en verde |
| 19 | Verificación diaria y `verificar-datos` después de 14 y 16 | Cero diferencias: suma de partidas de cada carga aplicada igual a sus totales; coherencia de `origen_tipo`, `documento_venta_id` y partida |
| 20 | 5,000 filas sobre una base con volumen de cartera | Tiempo registrado en la ficha; sin bloqueos largos a otras cajas (P-SI-2) |
| 21 | Sin `fin.saldo_inicial.cargar`; con `fin.credito.administrar` solamente | 403 en las seis rutas |
| 22 | Empresa o sucursal en el cuerpo o en el archivo | Se ignoran o se rechazan como columna desconocida; se usan las de la sesión |

**Mutaciones que deben morir:** quitar la comprobación de totales; aplicar con una fila en error; omitir el candado del cliente; permitir revertir con aplicaciones vigentes; calcular `vence` con el plazo de la línea; tomar la empresa del cuerpo; dejar un saldo inicial fuera del bloqueo por vencido; quitar `revertida = 0` de la llave `vivo`.

### 14.9 Plan de iteraciones sugerido

Número, programador y fecha los asigna el coordinador. Las dos son **complejas**. Requisitos previos: esta enmienda aprobada; la importación de terceros (`clave_externa` y `ITerceros.BuscarPorClavesExternasAsync`) integrada; ninguna iteración abierta con `Modulos/Finanzas` ni `database/migrations/fin/` reservados.

1. **FIN-SI-1, servidor.** Crea `database/migrations/fin/0003_saldos_iniciales.sql`, `Finanzas.Aplicacion/SaldosIniciales.cs` (lector CSV propio con el patrón de `Inventarios.Aplicacion/Apertura.cs`; un módulo no usa la aplicación de otro; T-SI-3), `Finanzas.Api/RutasDeSaldosIniciales.cs` y `Pruebas/Integracion/Finanzas/SaldosInicialesPruebas.cs`. Modifica `Libro.cs`, `Credito.cs` (insertar `origen_tipo` explícito), `Consultas.cs`, `VerificacionDeDatos.cs`, `Tareas.cs`, `Comun.cs` si ahí viven los eventos, `DeclaracionFinanzas.cs` (permisos, eventos y versión), `TablasDeFinanzas.cs`, `ErroresFinanzas.cs`, `FinanzasModulo.cs`, `TiposDeMotivoDeFinanzas.cs`, `ConsultasCarteraParaReportes.cs` (T-SI-4), las cuentas de arquitectura que cambien y `Modulos/Finanzas/LEEME.md`. Casos 2 a 22. Contrato primero (L5): §14.4 queda congelado al aprobar.
2. **FIN-SI-2, pantalla.** Crea `app/credito/saldos-iniciales.ts`, `saldo-inicial-detalle.ts` y sus pruebas; modifica `rutas.ts`, `rutas.spec.ts`, `permisos.ts`, `comun-fin.ts`, `estado-cuenta.ts`, `por-cobrar.ts` y `datos-de-prueba.ts`. Puede ir en paralelo con FIN-SI-1 sobre un simulador de respuestas (como IT-030), porque sus archivos son disjuntos.
3. **Documentación al cierre** (coordinador o la iteración que la reserve): la lista de §14.11.

La carga real con los datos del cliente la hace el negocio en su servidor, nunca en el repositorio ni en la CI (CL-09).

### 14.10 Preguntas abiertas

**Para el dueño del producto** (ninguna cifra del negocio va al repositorio):

| # | Pregunta | Recomendación | ¿Bloquea? |
|---|---|---|---|
| P-SI-1 | ¿Se guarda el importe original y lo ya abonado en el sistema anterior, o solo el saldo pendiente al corte? | Solo el saldo pendiente; el historial se consulta en el sistema anterior | No: la recomendación ya está en §14.4 |
| P-SI-2 | ¿Cuántos documentos y saldos a favor hay? (dato del negocio, fuera del repositorio) | Tope de 5,000 filas por archivo, en la misma petición, como IMP-P14; con más, varios archivos; medir con el caso 20 | No |
| P-SI-3 | ¿El sistema anterior da, además de los totales, el número de documentos y de saldos a favor? | Sí, y se concilian también las cuentas; si no los da, esos dos campos quedan opcionales | No |
| P-SI-4 | Si son muchos clientes con crédito, ¿hace falta una carga de líneas (límite y plazo) además de la de saldos? | No en esta enmienda: N1 dice uno por uno. Si hace falta, pedirla aparte | No |
| P-SI-5 | ¿Se admite cargar con la operación andando, o solo antes de la primera venta a crédito? | Se admite siempre, con la advertencia `cliente_con_movimientos`; lo recomendado es cargar el día de corte, antes de vender a crédito | No |
| P-SI-6 | Cliente inactivo o bloqueado en TER: ¿se carga su saldo? | Sí, con advertencia: la deuda existe aunque el cliente no compre | No |
| P-SI-7 | Motivos de reversa de un saldo inicial | Que los dé el negocio (como N5); sin ellos no se puede revertir | Sí, para la reversa (no para cargar) |
| P-SI-8 | ¿Quién autoriza la reversa? | Solo el Administrador de empresa, como la reversa de un abono; un segundo AE, salvo que el parámetro de autoautorización lo permita | No |
| P-SI-9 | D-10d «se detiene el crédito nuevo»: ¿con la excepción autorizada de siempre (FR-FIN-002) o sin ninguna excepción mientras el cliente esté excedido por su saldo inicial? | Con la excepción autorizada de siempre: no crea una regla distinta para estos clientes | Sí: cambia R6 |

**Técnicas (coordinador):**
- **T-SI-1.** Columna de origen y tabla de partidas (§14.3) frente a las alternativas descartadas. Recomendación: la de §14.3.
- **T-SI-2.** Versión 2 de `fin.documento_cobrar.registrado` y qué hace el central (V1) con un documento sin venta. Recomendación: versión nueva y el central acepta las dos (NFR-ACT-02); hoy no hay consumidor fuera de FIN.
- **T-SI-3.** Copiar el lector CSV en FIN o moverlo a `Compartido`. Recomendación: copiar, para no tocar un archivo compartido mientras otros módulos lo reservan.
- **T-SI-4.** `ConsultasCarteraParaReportes.cs` (REP) no distingue origen. Recomendación: los reportes de cartera suman los saldos iniciales y exponen el origen como columna.
- **T-SI-5.** Con varias sucursales (V1), la carga se hace una vez por empresa en la sucursal que la aplica; la regla de saldo desactualizado de §8 aplica igual. Recomendación: así, y revisarlo al escribir la sincronización de FIN.

### 14.11 Documentos que cambian al aprobar

`02-requirements/requisitos-funcionales.md` (requisito propio, propuesto FR-FIN-013 «Saldos iniciales de cartera», E1; hoy FR-FIN-003 solo lo cubre de forma indirecta) y `matriz-trazabilidad.md`; `criterios-aceptacion.md` (§14.7); `09-testing/casos-prueba.md` (casos de §14.8) y `09-testing/matriz-trazabilidad.md`; `permisos.md` (dos permisos de §14.5); `04-architecture/catalogo-api.md` (seis rutas, errores, versión 2 del evento y los dos eventos nuevos); `05-data-model/catalogo-tablas.md` y `diccionario-datos.md` (dos tablas y columnas nuevas); `SPEC-TER-001` (contrato `BuscarPorClavesExternasAsync`); `SPEC-SYN-002` §13.2, fila de FIN (evento en versión 2 y eventos nuevos); `10-sdd/checklist-liberacion.md` 8.4 (cómo se concilia: totales de control y resumen por cliente); `06-modules/finanzas/README.md`; y el registro de decisiones (aprobación de la enmienda y respuestas a §14.10). Al aprobarse, el encabezado de esta especificación cambia la fila «Enmienda» y N3 y la pregunta 2 remiten aquí.

**Enmienda DEC-300 D5 (2026-12-23, Ortega; P-10, IT-680, IT-780; sobre §5.1, evento `fin.abono.registrado`):** se **acepta el límite** del evento del abono. Cada fila del libro viaja en un solo evento (§5.1), y el central no lo parte por tramos: un abono aplicado a **más de 886 documentos** supera el tope de 1 MiB del evento (medido en IT-780 con un abono real de FIN: unos 1 182 B por documento) y el aplicador del central lo manda a la **cola de revisión con su motivo**; la operación no se pierde y la sucursal conserva el abono completo. Es poco probable en mostrador. No se parte el evento en tramos (sería un cambio de arquitectura) y no se agrega un tope a `POST /pos/cobros` por esta causa. **Pendiente de Ortega:** si el mostrador debe avisar al cajero al pasar de 886 documentos (hoy no avisa); no se programa sin su decisión.

## 15. Enmienda: descuento por liquidación del adeudo total (DEC-339, 2026-12-29)

| | |
|---|---|
| Estado | **Aprobada** por el dueño del producto el 2026-12-29 (DEC-339): «agrega esta opción de poder otorgar un descuento en porcentaje o en cantidad al liquidar el adeudo total del cliente, con autorización» y «el descuento se aplica como operación financiera interna sin tocar el CFDI» |
| Clasificación | **Compleja** (dinero, autorización, varias tablas, concurrencia; DEC-104): integración .NET, revisor con segunda revisión Opus (DEC-170) y mutaciones (DEC-110) |
| Entrega | Antes del instalador de la fase 2 |
| Iteraciones | IT-1245 (servidor) e IT-1246 (pantalla, después de IT-1245 en `main`) |
| Qué cambia | Agrega a §5.1 «Abono» el descuento por liquidación, el tipo de aplicación `descuento`, una acción de autorización y un permiso. Lo demás de §1 a §14 no cambia; donde esta sección agrega algo, prevalece |

Ningún porcentaje, monto, cliente ni política real entra al repositorio (DEC-126, DEC-128). Los números de los ejemplos son sintéticos. El negocio decide en cada caso, con autorización, si otorga un descuento y de cuánto: no hay porcentaje por omisión, tope configurable ni regla automática.

### 15.1 Alcance

**Incluye:** al cobrar un abono por caja que **liquida por completo** los documentos por cobrar incluidos, otorgar un descuento en porcentaje o en monto sobre el saldo total, con autorización registrada; su reparto entre los documentos; su registro en el libro; su reversa junto con el abono; y su lectura en el abono, el estado de cuenta, el evento y el comprobante.

**No incluye:** descuentos en abonos parciales; descuentos por documento elegidos a mano; intereses o recargos; condonar el adeudo completo (100 %); política o tope de descuentos por rol (pregunta P-DL-4); emitir o modificar CFDI (§15.9; la consulta y el registro en FIS por C7 sí entran, SC-1348-FIN); reportes de cartera con columna de descontado (pregunta P-DL-3); cuentas por pagar.

### 15.2 Reglas

| Id | Regla |
|---|---|
| R-DL-1 | **Solo al liquidar el total.** El abono y el descuento dejan en **cero** todos los documentos incluidos: los de `aplicaciones` o, sin ellas, todos los documentos abiertos del cliente. Con `aplicaciones`, el `importe` de cada una debe ser **igual al saldo vigente** del documento (se liquida completo); el servidor separa lo que es dinero y lo que es descuento (§15.3). Si un documento quedaría con saldo vivo: 422 `fin.abono.descuento_no_liquida` |
| R-DL-2 | **Tipo y valor.** `tipo: "porcentaje"`: `valor` mayor que 0 y menor que 100, con dos decimales como máximo. `tipo: "monto"`: `valor` mayor que 0 y menor que el saldo total, con dos decimales como máximo. Fuera de eso: 422 `core.datos_invalidos` en `abono.descuento.valor` (o en `abono.descuento.tipo`) |
| R-DL-3 | **Cálculo sobre el total** (DEC-142). `S` = suma de los saldos de los documentos incluidos, leídos con los documentos ya bloqueados. Porcentaje: `D = S × valor / 100` con todos los decimales y solo el resultado a centavos, **mitad hacia arriba**. Monto: `D = valor`. Nunca se calcula por documento y se suma |
| R-DL-4 | **Importe a cobrar** `C = S − D`, y debe ser **mayor que cero**: no hay liquidación al 100 % ni condonación total. Si `D` redondeado es 0.00 o `C` es 0.00: 422 `core.datos_invalidos` en `abono.descuento.valor` |
| R-DL-5 | **Lo cobrado debe ser `C` exacto.** El importe del abono (pagos menos cambio, §5.1) debe ser igual a `C`. Menor: 422 `fin.abono.descuento_no_liquida` con `saldoTotal`, `descuento` y `aCobrar` al nivel del error. Mayor: solo con `excedente: "cambio"` y dentro de lo recibido en efectivo; sin `excedente`, 422 `fin.abono.excede_adeudo` (§5.1). Con descuento, `excedente: "saldoFavor"` es 422 `core.datos_invalidos` en `abono.excedente` |
| R-DL-6 | **Reparto proporcional al saldo.** Para cada documento `i`: `d_i = S_i × D / S` truncado a centavos. El sobrante `D − Σ d_i` va **completo al documento más antiguo que lo admita** (`vence`, luego fecha del documento, luego identificador), sin que `d_i` pase de `S_i`; lo que no quepa pasa al siguiente más antiguo. El dinero de cada documento es `a_i = S_i − d_i`. Siempre `Σ d_i = D`, `Σ a_i = C` y cada documento queda en 0.00 |
| R-DL-7 | **Libro** (BR-FIN-004). Por documento, una fila `tipo: "abono"` por `a_i` (si `a_i > 0`) y una fila `tipo: "descuento"` por `d_i` (si `d_i > 0`), ambas con `origen_tipo = 'fin.abono'` y `origen_id = abonoId`. Ningún importe de documento se edita; el saldo es `importe − Σ aplicaciones vigentes`, donde `descuento` resta igual que `abono` |
| R-DL-8 | **Autorización siempre** (BR-CORE-004): con cualquier descuento, aunque sea de un centavo. Ver §15.4 |
| R-DL-9 | **No es dinero de caja.** El descuento no es un pago de POS, no tiene forma de pago, no entra al corte de caja, al efectivo esperado del turno ni a los reportes de cobros. POS solo registra los pagos por `C` |
| R-DL-10 | **Bitácora** (BR-CORE-003): una entrada por abono con descuento: `tipo`, `valor`, `descuento`, `saldoTotal`, `aCobrar`, documentos con su `d_i`, `autorizacionId`, quien autorizó y el motivo (los dos últimos, de la autorización) |
| R-DL-11 | **Idempotencia y eventos** (regla dura 11): como el abono de §5.1, por `abonoId` y `Idempotency-Key`; las filas `descuento` viajan en `fin.abono.registrado` dentro de la misma transacción |
| R-DL-12 | **Aislamiento** (regla dura 4): empresa y sucursal de la sesión; ni el cuerpo ni la autorización aceptan empresa o sucursal. Un documento de otra empresa responde 404 `core.no_existe`; de otro cliente, 422 `fin.abono.documento_no_es_del_cliente` |
| R-DL-14 | **Solo ventas sin facturar (SC-1348-FIN, DEC-349).** Dentro de la transacción, FIN consulta a FIS por C7 (`IFacturacionDeVentas`, `Finanzas.Contratos`) el estado de facturación de la venta de **cada** documento incluido. Si alguno no admite descuento (CFDI timbrado, en factura global timbrada, solicitud pendiente o con resultado incierto, sustituido, cancelación en proceso o venta cancelada), o su estado es desconocido, 422 `fin.abono.descuento_sobre_facturado` con `documentos` y su `motivo`, sin escribir nada. La elegibilidad es por venta completa. FIN no decide si una venta está facturada: usa el estado fiscal de FIS (`admiteDescuento`, que incluye que la venta no esté cancelada en VEN) y comprueba lo comercial propio (documento por cobrar vigente, del cliente, con saldo). Luego registra el descuento en FIS por C7, en la misma transacción; un descuento ≥ importe elegible responde el 422 `fis.descuento.excede_total` que FIS devuelve, tal cual. **Sin implementación de C7 (FIS nunca instalado)** no existe comprobante y la regla se cumple sola; **con FIS instalado pero deshabilitado, o con estado desconocido**, se niega el descuento (falla cerrada, `motivo: "estado_desconocido"`). **Orden de bloqueos (precisa §15.3):** FIN lee sus documentos sin bloqueo, llama a C7 (FIS toma `ven_documento` `FOR UPDATE` y su propia fila), después toma el candado del cliente y los documentos por cobrar y revalida que el conjunto no cambió; es el orden de la cancelación de VEN (`ven_documento` → FIN, `Credito.cs:380`). **La reversa del abono sigue el mismo orden** (precisa §15.7 y `Abonos.cs:437`, `:451`, `:466`): lee el abono sin bloqueo, llama a `RevertirDescuentoAsync` de C7 (FIS toma `ven_documento`), después toma el candado del cliente y los documentos y revalida que el conjunto no cambió. Orden único para abono, reversa y cancelación: `ven_documento` → FIS o cola → FIN. Si FIS rechaza el registro dentro de la transacción (por ejemplo con `BR-FIS-002`), el cliente recibe 422 `fin.abono.descuento_sobre_facturado` con ese `motivo`, no el 409 de FIS. Detalle: IT-1348 §5 y §8. **Precisada por DEC-353:** «la elegibilidad es por venta completa» se reemplaza. El descuento se admite sobre el importe **pendiente de facturación** que da FIS por C7, y un abono ya incluido en una global no lo impide. Si no queda nada pendiente (por ejemplo, una venta nominativa facturada completa desde el origen), responde 422 `fin.abono.descuento_sobre_facturado`. FIN sigue sin decidir lo fiscal. Lo que cambia en los casos está en IT-1348 (en actualización) |
| R-DL-13 | **Núcleo sin giro** (regla dura 2): nada de esto es automotriz, de taller ni fiscal. Este descuento financiero no es el descuento de línea de BR-VEN-007 ni el de la regla dura 7: no toca ventas ni precios |

### 15.3 Cuerpo y cálculo

`POST /pos/cobros`, `documentoTipo: "fin.abono"`:

```
{ documentoTipo: "fin.abono", documentoId: <abonoId>, pagos: [ … por C ],
  autorizacionId?: <id>,
  abono: { terceroId, aplicaciones?: [ { documentoPorCobrarId, importe = saldo } ], excedente?: "cambio",
           observaciones?, descuento?: { tipo: "porcentaje"|"monto", valor } } }
```

`autorizacionId` va al nivel del cobro, no dentro de `descuento`: es donde el interceptor de autorizaciones de la pantalla lo agrega al reenviar con la misma `Idempotency-Key`. Sin `descuento`, `autorizacionId` se ignora y el abono sigue como en §5.1.

**Orden dentro de la transacción** (el de §5.1, más lo nuevo): POS toma el turno (`FOR SHARE`) y valida los pagos; FIN bloquea el candado del cliente y los documentos por identificador (`FOR UPDATE`); calcula `S`, `D`, `C` y el reparto **sobre los saldos ya bloqueados**; comprueba R-DL-1, R-DL-4 y R-DL-5 **antes** de pedir la autorización (no se pide autorización para un cobro que de todos modos falla); pide o consume la autorización (§15.4); inserta el abono, sus filas y el evento. Todo o nada: si falla algo, no queda abono, pago, autorización consumida ni copia.

**Ejemplos sintéticos (casos de prueba):**
- Saldos 500.00 y 300.00 (`S` = 800.00), `monto` 100.00: `d` = 62.50 y 37.50; `C` = 700.00; abono 437.50 y 262.50.
- Los mismos, `porcentaje` 10: `D` = 80.00; `d` = 50.00 y 30.00; `C` = 720.00.
- Tres saldos de 100.00 (`S` = 300.00), `monto` 100.00: `d` = 33.34 (el más antiguo), 33.33 y 33.33.
- Tres saldos de 0.10 (`S` = 0.30), `porcentaje` 15: `D` = 0.045 → 0.05 (no 0.06, que saldría de redondear por documento); `d` = 0.03 (el más antiguo), 0.01 y 0.01; `C` = 0.25.
- Saldo 10.00, `porcentaje` 0.01: `D` = 0.001 → 0.00: 422 `core.datos_invalidos`.

### 15.4 Autorización

- **428** con `accion: "fin.abono.autorizar_descuento"`, `valorSolicitado` = `D`, `unidad: "importe"`, `limiteUsuario: 0`, `motivoRequerido: true` (cuerpo general de SPEC-CORE-002 §5.1). La autorización guarda `documentoTipo: "fin.abono"` y `documentoId` = identificador derivado de la **huella** `abonoId | terceroId | tipo | valor | D | S | documentoId:saldo; …` (documentos en orden de identificador), como en DEC-219 y en la orden de compra. Cambiar cualquiera de esos datos (otro documento, un saldo que bajó mientras tanto, otro valor) pide otra autorización; la vieja responde el error de autorización no válida y no se consume.
- **Detalles** que ve quien autoriza: cliente, saldo total, tipo y valor, descuento, importe a cobrar y número de documentos.
- Es de un solo uso y por su valor exacto; se consume dentro de la transacción del abono. Con la autoautorización apagada (SPEC-CORE-002), quien cobra no se autoriza a sí mismo.

### 15.5 Datos y migración

**Migración `database/migrations/fin/0011_descuento_por_liquidacion.sql`** (aditiva, sin llenado; convenciones de `fin/0001`):
1. `fin_abono_aplicacion`: la verificación `ck_fin_abono_aplicacion_tipo` admite además `'descuento'` (se quita y se vuelve a crear). `ck_fin_abono_aplicacion_compensa` no cambia: una fila `descuento` no lleva `compensa_a_id`; su reversa es una fila `reversa` que sí.
2. `fin_abono`: `descuento_tipo VARCHAR(12) NULL` (`porcentaje`, `monto`), `descuento_valor DECIMAL(14,2) NULL`, `descuento_importe DECIMAL(14,2) NULL`, `descuento_autorizacion_id BINARY(16) NULL` (sin llave foránea a la autorización, como `reversa_autorizacion_id`), con verificaciones: los cuatro nulos o los cuatro presentes; `descuento_importe > 0`; `descuento_tipo IN ('porcentaje', 'monto')`; en porcentaje, `descuento_valor > 0 AND descuento_valor < 100`. `importe` sigue siendo lo cobrado (`C`, mayor que cero; `ck_fin_abono_importe` no cambia).
3. Datos existentes: ninguno cambia. Las filas existentes quedan con nulos.

`05-data-model/diccionario-datos.md` (`fin_abono_aplicacion.tipo` y `fin_abono.descuento_tipo`) y `catalogo-tablas.md` se actualizan al cerrar la iteración. POS no necesita migración: la copia del abono (`pos_abono_cobrado.aplicaciones`, JSON) lleva el descuento de cada documento como campo opcional.

### 15.6 Respuesta, consultas, evento y comprobante

- **201 del cobro** (§5.1): `abono` agrega `descuento?: { tipo, valor, importe, saldoTotal, autorizacionId }`; cada elemento de `abono.aplicaciones` agrega `descuento` (el `d_i` de ese documento, 0 si no hubo) y su `saldoDespues` es el final (0.00). `aplicado` y `abono.importe` siguen siendo solo el dinero (`C`).
- **`GET /fin/abonos` y `GET /fin/abonos/{id}`**: el objeto agrega `descuento?` (la misma forma) y cada aplicación su `tipo` (`abono` o `descuento`). «Aplicado» (dinero) y «descontado» van en campos separados; nunca se suman en `importe`.
- **Estado de cuenta**: movimiento nuevo `tipo: "descuento"` en la columna `abono`, con el folio del abono en `referencia`; su reversa aparece como `reversa`. El saldo corrido lo incluye.
- **Evento `fin.abono.registrado`**: `aplicaciones` incluye las filas `tipo: "descuento"` (`AplicacionDeEvento.tipo` admite `descuento`), y el cuerpo agrega `descuento?: { tipo, valor, importe, autorizacionId }`. El aplicador del central agrega las cuatro columnas de `fin_abono`. `fin.abono.revertido` lleva también las reversas de las filas `descuento`.
- **Comprobante del abono** (`GET /pos/comprobantes/{abonoId}`): un renglón «Descuento por liquidación» con el importe, además de lo abonado en dinero. El texto exacto lo confirma Ortega (P-DL-2).

### 15.7 Reversa, cancelación y devolución

- **Reversa del abono** (§5.1, `POST /pos/reembolsos`, `tipo: "abono"`): es total e incluye las filas `descuento`: una reversa por cada aplicación vigente (`abono` y `descuento`), con `compensa_a_id`, en la misma transacción; cada documento vuelve a su saldo anterior al abono. **Lo que se devuelve por caja es solo `C`**; el 428 de la reversa sigue con `valorSolicitado` = importe del abono (`C`). La autorización del descuento no se reutiliza ni se devuelve.
- **Cancelación de la venta** (`CancelarDocumentoPorCobrarAsync`): las filas `descuento` vigentes del documento también se revierten, pero **no pasan a saldo a favor**: a saldo a favor solo va lo abonado en dinero. Sin esto, la fila de cancelación por `importe − devoluciones` dejaría un saldo negativo. Una reversa posterior del abono salta las filas ya compensadas por la cancelación.
- **Devolución de la venta** (`DeclararAbonosASaldoFavorAsync`): solo lo abonado en dinero puede pasar a saldo a favor. Si VEN pide convertir más que lo abonado vigente menos lo ya declarado y la diferencia se explica por descuentos vigentes del documento, FIN responde 422 `fin.abono.descuento_no_convertible` con `importe` (lo convertible) al nivel del error, sin escribir nada y **sin** repetir la operación (hoy lanzaría «ganada por otra» y la repetiría). Para devolver más, primero se revierte el abono con descuento. La regla definitiva la decide Ortega (P-DL-1).
- **Reversa con comprobante timbrado (SC-1348-FIN, DEC-349):** si FIS responde por C7 que la venta ya se timbró con ese descuento (`fijado_en_comprobante`), la reversa revierte solo lo abonado en dinero; las filas `descuento` de ese documento **quedan vigentes**, porque el CFDI ya las documenta, y el saldo recuperado es el importe del CFDI menos los pagos vigentes. Se registra la incidencia en bitácora y se remite a cobranza; el CFDI y su XML no cambian. Antes del timbrado y sin solicitud de factura, la reversa sigue igual que arriba y revierte también el descuento en FIS. **Con solicitud pendiente o con envío incierto**, la reversa se rechaza con 422 `fin.abono.reversa_bloqueada_por_factura_pendiente` hasta que FIS resuelva: si se timbra, rige el párrafo anterior; si se descarta, la reversa normal.
- **Saldos iniciales** (§14, R9): una fila `descuento` vigente cuenta como «tocada»; la partida no se revierte sin revertir antes el abono.

### 15.8 Errores nuevos

| HTTP | Código | Cuándo |
|---|---|---|
| 422 | `fin.abono.descuento_no_liquida` | Un documento quedaría con saldo vivo, o lo cobrado es menor que `C`. Lleva `saldoTotal`, `descuento` y `aCobrar` |
| 422 | `fin.abono.descuento_no_convertible` | Devolución que pediría pasar a saldo a favor lo descontado (§15.7). Lleva `importe` |
| 422 | `core.datos_invalidos` | `tipo` o `valor` fuera de R-DL-2, `D` en 0.00, `C` en 0.00, o `excedente: "saldoFavor"` con descuento |
| 428 | `requiere-autorizacion` | Descuento sin autorización válida (§15.4) |
| 422 | `fin.abono.descuento_sobre_facturado` (SC-1348-FIN) | Algún documento incluido no admite descuento según C7 (R-DL-14). Lleva `documentos: [ { documentoPorCobrarId, documentoVentaId, motivo } ]`; `motivo` es el código que da FIS (`BR-FIS-002`, `fis.documento.en_factura_global`, `fis.documento.solicitud_pendiente`, `fis.documento.sustituido`, `fis.documento.cancelacion_en_proceso` o `fis.documento.cancelado`) o `estado_desconocido`, y FIN no lo interpreta. El descuento excesivo **no** va aquí |
| 422 | `fis.descuento.excede_total` (SC-1348-FIN; lo devuelve FIS y FIN lo propaga tal cual) | Descuento ≥ importe elegible del documento |
| 422 | `fin.abono.reversa_bloqueada_por_factura_pendiente` (SC-1348-FIN; propuesto) | Reversa del abono mientras la venta tiene una solicitud de factura pendiente o con envío incierto; se puede reintentar cuando FIS la resuelva |

### 15.9 Efecto fiscal acotado (DEC-339, precisada por DEC-347 y DEC-349)

**Texto anterior (DEC-339), sustituido por SC-1348-FIN y conservado como historia:** «Operación financiera interna: no emite, cancela ni modifica CFDI, nota de crédito ni complemento de pago, y FIN no llama a FIS. Pregunta abierta para el contador, no resuelta: si el descuento por liquidación de una venta ya facturada debe reflejarse en un CFDI de egreso o en el complemento de pago.»

**Vigente (SC-1348-FIN, Aprobada (DEC-349, 2026-12-30); DEC-347 y DEC-349, confirmadas por el contador):** el descuento es operación interna: FIN **no emite, cancela ni modifica** CFDI, nota de crédito ni complemento de pago. La pregunta del contador está **resuelta**: una venta ya facturada (CFDI timbrado o en factura global timbrada) **no recibe** descuento (R-DL-14), así que no hay egreso ni complemento por él. **FIN no llama a FIS salvo por el contrato C7**: consulta el estado de facturación y registra o revierte el descuento en FIS, en la misma transacción; no lee tablas de FIS. Una venta sin facturar que recibió el descuento la factura FIS por `Total − D`, con el reparto de SPEC-FIS-001 §6.1 (SC-1348-FIS). PAC solo en modo demo (DEC-295); DEC-310 sigue.

**Precisado por DEC-353 (2026-12-30):**
- El descuento se aplica solo sobre lo **pendiente de facturación**. Lo ya facturado (individual, complemento o global) queda fuera y ningún CFDI timbrado se modifica.
- Además de C7 para el descuento, FIN informa a FIS **cada abono confirmado** y su reversa (§15.13).
- FIN sigue sin emitir, cancelar ni modificar CFDI, y sin calcular impuestos ni declaraciones.

### 15.10 Permisos

| Permiso | Para qué | Roles semilla (`permisos.md`) |
|---|---|---|
| `fin.abono.autorizar_descuento` (nuevo; sin límite) | Autorizar el descuento por liquidación | Administrador de empresa y Gerente de sucursal |

Pedir el descuento solo exige lo del abono (`pos.cobro.registrar` y `fin.abono.registrar`). Lo declara `DeclaracionFinanzas`; `permisos.md` y `catalogo-api.md` se actualizan al cerrar IT-1245. La reversa del abono sigue siendo solo del Administrador de empresa (P-DL-4).

### 15.11 Criterios de aceptación

Propuestos para `02-requirements/criterios-aceptacion.md` (AC-FIN-04 a 07 quedan para §14.7). Cada uno pasa o falla.

- **AC-FIN-08 (liquidación con descuento).** Dado un cliente con documentos de 500.00 y 300.00, un abono de 700.00 con `descuento { monto, 100.00 }` y autorización válida deja ambos documentos en 0.00, con filas `descuento` de 62.50 y 37.50 y filas `abono` de 437.50 y 262.50; con `porcentaje` 15 sobre tres saldos de 0.10 el descuento es 0.05 y el cobro 0.25.
- **AC-FIN-09 (autorización y saldo vivo).** Sin autorización responde 428 `fin.abono.autorizar_descuento` por el importe del descuento y no escribe nada; con una autorización de otro importe, otro cliente u otros documentos tampoco escribe; un descuento que deje saldo vivo, o un cobro menor que el importe a cobrar, responde 422 `fin.abono.descuento_no_liquida`; 100 % responde 422.
- **AC-FIN-10 (reversa).** Revertir el abono con descuento deja cada documento con su saldo anterior, inserta una reversa por cada fila `abono` y `descuento`, y devuelve por caja solo lo cobrado.
- **AC-FIN-11 (fuera de caja y sin CFDI; reformulado por SC-1348-FIN).** Tras el abono con descuento, los pagos del turno y el corte suman solo lo cobrado; FIN **no crea ningún documento fiscal** (comprobante, nota de crédito ni complemento) ni solicitud de factura; sí consulta a FIS y registra el descuento por C7; la bitácora tiene tipo, valor, importe, documentos y autorización. *Texto anterior:* «no se crea ningún documento ni solicitud de FIS».
- **AC-FIN-12 (venta facturada, SC-1348-FIN).** Con un documento cuya venta tiene CFDI timbrado, está en una factura global timbrada o tiene una solicitud pendiente, el abono con descuento responde 422 `fin.abono.descuento_sobre_facturado` y no escribe nada en FIN ni en FIS. Casos completos: IT-1348 §10.

**Mutaciones que deben morir** (DEC-110): omitir la autorización; permitir saldo vivo tras la liquidación; aceptar un cobro distinto de `C`; meter el descuento a los pagos de POS o al corte; repartir mal los centavos (`Σ d_i ≠ D`); calcular el porcentaje por documento y no sobre el total; redondear a la baja; no revertir el descuento con el abono; pasar el descuento a saldo a favor en una cancelación o devolución; ligar la autorización sin los documentos o sin el importe.

### 15.12 Preguntas abiertas

**Para Ortega** (dinero o lo que ve el cliente: esperan respuesta expresa; mientras tanto vale lo marcado como «provisional»):

| # | Pregunta | Recomendación (provisional en IT-1245) | ¿Bloquea? |
|---|---|---|---|
| P-DL-1 | Si el cliente devuelve mercancía de una venta que se liquidó con descuento, ¿cuánto se le da a saldo a favor? | Solo lo abonado en dinero; lo que pase de eso se rechaza (`descuento_no_convertible`) y se resuelve revirtiendo el abono | No: lo provisional no da dinero de más |
| P-DL-2 | Texto del renglón en el comprobante del abono | «Descuento por liquidación» con el importe, y el porcentaje si fue por porcentaje | No para el servidor; sí para cerrar IT-1246 |
| P-DL-3 | ¿Los reportes de cartera deben mostrar una columna de «descontado» en el periodo? | Sí, en una ficha de REP posterior al instalador; hoy el saldo ya baja por el descuento | No |
| P-DL-4 | ¿Debe haber un tope de descuento por rol (límite) o lo autoriza siempre una persona con el permiso, por cualquier importe? | Siempre con autorización y sin tope, como pidió (`limiteUsuario: 0`); si quiere tope, se agrega el límite del permiso | No |

**Para el contador:** la de §15.9, **resuelta** por DEC-347 y DEC-349 (§15.9).

### 15.13 C7 ampliado: evento fiscal por abono (DEC-353 punto 10; no se programa hasta su especificación)

- **Qué.** Cada **aplicación** de un abono **confirmado** (abono + documento de venta, porque un abono se reparte entre varios documentos, R-DL-6), y cada reversa, generan **en la misma transacción** un evento fiscal trazable e idempotente en FIS, por el puerto `IFacturacionDeVentas` de `Finanzas.Contratos`. Se conservan el historial de C6 y las operaciones 1 y 2 de C7 (DEC-349).
- **Contenido mínimo** (DEC-353):
  - identificador del abono y de la venta;
  - fecha e importe del pago;
  - tipo de operación fiscal;
  - distribución por conceptos e impuestos;
  - estado del procesamiento fiscal;
  - relación con el CFDI o complemento que lo incorpore.
- **Propuesta del coordinador** (Ortega todavía no la aprueba): **FIN envía solo hechos neutros**: `RegistrarAbonoAsync(empresaId, sucursalId, abonoId, fecha, formaPago, aplicaciones: [ { documentoVentaId, importe } ], compensaAAbonoId?)`. FIS deriva el tipo de operación y calcula la distribución, el estado y la relación. FIN no conoce términos fiscales (`arquitectura-modular.md` §2 regla 4) ni lee tablas `fis_*`.
- **Idempotencia** por (`abonoId`, `documentoVentaId`): un reintento del cobro no duplica ninguna aplicación fiscal (BR-FIS-002 enmendada).
- **Orden de bloqueos** (DEC-349 punto 4): `ven_documento` → FIS → FIN. **Impacto:** con la operación 3, **todo** abono aplicado a documentos de venta, y no solo el que lleva descuento, toma primero `ven_documento` (por la implementación de C7) y después el candado del cliente y los documentos por cobrar. Eso cambia el orden de §5.1 (hoy FIN bloquea primero sus documentos) y se coordina con IT-1238 (PR 1031) antes de programar.
- **Sin implementación** (FIS nunca instalado): el abono funciona como hoy.
- **Sin FIS, sea no instalado o deshabilitado** (**propuesta del coordinador**): el abono **no** se bloquea y **FIN no guarda ningún estado fiscal**. El abono y sus aplicaciones ya son datos de FIN. Al habilitarse FIS, este recupera por una **consulta idempotente** (por abono + documento), una lectura neutra de `Finanzas.Contratos` que implementa FIN, los abonos desde su fecha de habilitación. Con eso **C5 (SPEC-FIS-001) queda absorbido por C7**. Los abonos anteriores a la habilitación no se incorporan solos: su tratamiento queda **pendiente de validación del contador**. La operación 2 (descuento) conserva su falla cerrada.
- **Saldos iniciales** (§14) y anticipos: quedan fuera de esta sección porque no tienen venta en VEN. Su tratamiento fiscal está **pendiente de validación del contador** y no se supone ninguno.
- **Pendiente de validación del contador:** la reversa de un abono ya incorporado a un complemento de pago o a una global timbrada.
- **Criterios de aceptación y mutaciones:** se escriben en la especificación nueva (DEC-353 punto 13).
