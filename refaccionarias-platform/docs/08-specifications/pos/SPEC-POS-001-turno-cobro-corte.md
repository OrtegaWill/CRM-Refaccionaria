# SPEC-POS-001 — Cajas, turnos, cobro y corte

| | |
|---|---|
| Módulo | POS |
| Entrega | E1 |
| Estado | **Implementada** el 2026-12-04 en lo listado en §14 (construido e integrado en `main`); lo que falta, también en §14. **Aprobada** el 2026-12-02 por el dueño del producto (DEC-133). **No aceptada:** la aceptación es del acta `OLA-POS-2026-12-04` y sigue abierta |
| Depende de | SPEC-CORE-002, SPEC-SYN-001, SPEC-VEN-001 |
| Decisiones | ADR-011; DEC-053 |
| Enmienda DEC-354 (2026-12-30; **Borrador: requiere validación del contador antes del timbrado productivo** y revisión de Ortega; ficha IT-1358, no lanzar) | Tarjeta de débito y de crédito separadas en caja; la `tarjeta` histórica conserva sus cobros. Ver «Enmienda DEC-354» antes de §14 y N2. Mientras no se programe, el comportamiento de hoy no cambia |

## 1. Objetivo

Cobrar rápido cualquier documento y cuadrar el dinero de cada turno.

## 2. Alcance

Incluye: Cajas; turnos con fondo; cobro con varias formas de pago; comprobante e impresión; movimientos de efectivo; arqueo; corte con diferencias; reapertura; pendientes de cobro; atajos.

No incluye: Integración con terminal bancaria (se captura la referencia); tesorería y conciliación (V1).

## 3. Requisitos, reglas e historias

| Tipo | Identificadores |
|---|---|
| Requisitos | FR-POS-001, 004 a 012 |
| Reglas | BR-POS-001 a 005 |
| Historias | US-POS-001 a 007 |
| Casos de uso | UC-POS-01, 02, 03 |
| Criterios de aceptación | AC-POS-01, 02, 03; AC-TAL-10; CP-POS-50 a 55 |

## 4. Entidades y modelo de datos

`pos_caja`, `pos_turno`, `pos_pago`, `pos_movimiento_caja`, `pos_corte`. Diccionario de datos §10. Responsabilidad de cada tabla en `05-data-model/catalogo-tablas.md`; convenciones en `05-data-model/modelo-fisico.md`.

## 5. Contratos de API

Convenciones en `04-architecture/catalogo-api.md` §1.

| Operación | Ruta | Permiso |
|---|---|---|
| Cajas | `GET`, `POST`, `PUT /pos/cajas` | `core.sucursal.administrar` |
| Turnos | `POST /pos/turnos`; `GET /pos/turnos/actual`; `POST /{id}/movimientos`, `/arqueo`, `/corte`, `/reabrir` | `pos.turno.abrir`, `pos.movimiento.registrar`, `pos.corte.realizar`, `pos.turno.reabrir` |
| Pendientes de cobro | `GET /pos/pendientes-cobro` | `pos.cobro.registrar` |
| Venta de mostrador con cobro | `POST /pos/ventas` (líneas, cliente y pagos) | `ven.venta.crear` y `pos.cobro.registrar` |
| Cobros de documentos ya confirmados | `POST /pos/cobros` (documento y pagos) | `pos.cobro.registrar` |
| Reembolsos por cancelación o devolución | `POST /pos/reembolsos` (orquesta a VEN; SPEC-VEN-003) | `pos.cobro.registrar` más autorización |
| Comprobante | `GET /pos/comprobantes/{documentoId}?copia=` | `pos.cobro.registrar` |

### 5.1 Contrato detallado (coordinador, DEC-076 A; contrato primero)

Lo fija el coordinador para que la interfaz y el servidor se construyan en paralelo. No cambia el alcance ni las reglas de §6 a §9. Lo que el servidor descubra que no cuadra se reporta como precisión y no se inventa. Reutiliza sin repetir el contrato de SPEC-VEN-001 §6.1: cuerpo y cálculo de la venta, impuestos y redondeo, autorizaciones, identificadores de la terminal y orden de bloqueo. El diccionario de datos solo detalla `pos_pago`; el resto de los objetos (caja, turno, movimiento, corte, venta en espera) se propone aquí a partir de FR-POS-001 a 012 y se confirma al escribir el modelo físico. Las dudas están numeradas al final (T = técnica, N = de negocio).

**Convenciones comunes**
- **Listas:** `{ datos, pagina, tamano, total }`, con tamaño máximo 200. **`PUT`:** solo las cajas lo tienen y exige `version` (409 `core.version_obsoleta`).
- **Idempotencia (regla dura 11):** toda escritura acepta `Idempotency-Key` (1 a 64 caracteres) con las reglas de SPEC-CORE-002 §5.1 y la advertencia de VEN-001 §6.1: se guarda el primer 2xx o 4xx definitivo, no el 428; una clave nueva por cada intento con cuerpo distinto. Cada cobro, movimiento, arqueo y corte lleva además un identificador que genera la terminal (`pagoId`, `movimientoId`, `arqueoId`, `corteId`; UUID versión 7) y que la base impide repetir: así un reintento con otra clave no duplica dinero (409 con el registro existente).
- **Importes:** dos decimales, moneda en campo aparte (MXN en E1). Positivo es cobro o entrada; el reembolso es un pago con importe negativo.
- **Aislamiento (regla dura 4):** caja, turno, pago, movimiento y corte son de una empresa y una sucursal que salen de la sesión. **Ninguna ruta ni cuerpo acepta `empresaId`, `sucursalId`, `turnoId` ni `cajeroId` en el cobro:** el turno de un cobro es siempre el turno abierto del usuario de la sesión. Un recurso de otra sucursal o empresa responde 404 `core.no_existe`.
- **Dependencias (regla dura 3):** POS llama a VEN por `IConfirmacionVentas`, `IPagosDeDocumento` e `IConsultaDeDocumentos`, y a FIN para abonos; VEN y FIN nunca llaman a POS. POS no lee tablas de VEN.
- **Sin edición ni borrado:** no existe `PUT`, `PATCH` ni `DELETE` sobre pagos, movimientos ni cortes: responden 405 `core.ruta.metodo_no_permitido`. Un pago mal capturado se corrige con un reembolso; un movimiento, con el movimiento contrario; un corte, con la reapertura.
- **Bitácora (BR-CORE-003):** apertura y cierre de turno, reapertura (con motivo), toda diferencia de corte (con su autorización), cada arqueo, cada movimiento de caja, la reimpresión de un comprobante y el alta y cambio de cajas, sin secretos y sin datos de tarjeta.
- **Datos de tarjeta:** no se guardan (§9). La `referencia` es el folio de aprobación de la terminal bancaria, texto de hasta 50 caracteres.
- **Errores comunes:** 400 `core.peticion_mal_formada`; 401; 403 `core.permiso.denegado` y `core.modulo.deshabilitado`; 404 `core.no_existe`; 409 `core.version_obsoleta`; 422 `core.datos_invalidos` con `detalle: [ { campo, mensaje } ]`. Los datos extra (`saldoPorPagar`, `turnoId`) van al nivel del error.
- **Núcleo sin giro (regla dura 2):** nada de este contrato es automotriz, de taller ni fiscal. El documento cobrado viaja como `documentoTipo` y `documentoId` opacos.

**Cajas** (`core.sucursal.administrar` para escribir; la lectura también con `pos.turno.abrir`, para elegir caja al abrir, duda T5)
- **Objeto:** `{ id, clave, nombre, dispositivoId, activa, turnoAbierto, version }`. `dispositivoId` es la PC de SYN asignada a la caja (POS guarda la relación, DEC-094); puede ser nulo. `turnoAbierto` es un lógico, sin decir de quién.
- **Rutas:** `GET /pos/cajas?activa&pagina&tamano`, `GET /{id}`, `POST` `{ clave, nombre, dispositivoId? }` (201 con `Location`) y `PUT /{id}` `{ nombre?, dispositivoId?, activa?, version }`. La `clave` no se edita. Se desactiva con `activa: false`; no se borra.
- **Errores:** 422 `pos.caja.clave_repetida` (única en la sucursal); 422 `pos.caja.dispositivo_ya_asignado` (una PC en una sola caja; duda N4); 422 `pos.caja.dispositivo_no_valido` (la PC no es de la sucursal o está revocada); 422 `pos.caja.con_turno_abierto` (desactivar o cambiar la PC con turno abierto).
- Las cajas reales del negocio y sus claves son valor del negocio pendiente: la migración no siembra ninguna.

**Turnos**
- **Objeto (`Turno`):** `{ id, caja: { id, clave, nombre }, cajero: { id, nombre }, estado: "abierto"|"cerrado", abiertoEn, fondoInicial, cerradoEn, reaperturas, deDiaAnterior, resumen, version }`. `deDiaAnterior` es verdadero si `abiertoEn` cae en un día local anterior al de hoy. `resumen` es `{ cobros, pendientesCapturados }` (conteos, sin dinero) para el cajero; **solo con `pos.corte.autorizar_diferencia`, o con el turno ya `cerrado`, agrega `esperado: [ { formaPagoId, importe } ]`** (corte ciego, abajo).
- **`POST /pos/turnos`** `{ cajaId, fondoInicial }` (`pos.turno.abrir`) responde 201 con `Location`. `fondoInicial` es cero o mayor. Publica `pos.turno.abierto` (cuerpo en «Eventos publicados»).
  - **Errores:** 422 `BR-POS-005` (la caja ya tiene un turno abierto; la llave única de la base lo garantiza aunque dos cajeros abran a la vez); 422 `pos.turno.usuario_con_turno_abierto` (el usuario ya tiene uno; trae `turnoId` y `deDiaAnterior` al nivel del error; duda N4); 422 `pos.caja.inactiva`; 422 `pos.caja.no_corresponde_a_la_terminal` (la PC tiene una caja asignada distinta de `cajaId`); 404 `core.no_existe` (caja de otra sucursal).
- **`GET /pos/turnos/actual`:** el turno abierto del usuario; 404 `pos.turno.no_abierto` si no tiene. Nunca devuelve el de otra persona.
- **`GET /pos/turnos/{id}`** y **`GET /pos/turnos?estado&cajaId&cajeroId&desde&hasta&pagina&tamano`:** el cajero ve solo los suyos; con `pos.corte.autorizar_diferencia` o `rep.caja.consultar` de alcance total se ven los de la sucursal. Los ajenos responden 404 `core.no_existe` (duda T5).
- **Turno de un día anterior (§8):** mientras `deDiaAnterior` sea verdadero, cobrar responde 422 `pos.turno.de_dia_anterior`; movimientos, arqueo y corte siguen permitidos. El corte lo cierra (duda N5).

**Movimientos de caja** (`pos.movimiento.registrar`)
- **`POST /pos/turnos/{id}/movimientos`** `{ movimientoId, tipo: "entrada"|"salida"|"retiro", importe, motivoId, observaciones? }` responde 201. Solo sobre el turno abierto del propio usuario.
- `motivoId` es del catálogo `motivos` de CORE con `tipo: "movimientoCaja"`; sus valores son pendientes del negocio (duda N7).
- **Errores:** 422 `BR-POS-001` (turno cerrado o ajeno); 422 `pos.movimiento.excede_efectivo` (una salida o retiro mayor que el efectivo esperado; no revela el monto); 422 `pos.movimiento.motivo_requerido`; 422 `core.datos_invalidos` (importe no mayor que cero).
- **`GET /pos/turnos/{id}/movimientos`:** `{ id, tipo, importe, motivo: { id, descripcion }, observaciones, creadoPor: { id, nombre }, creadoEn }`. El alta publica `pos.movimiento.registrado` (DEC-139).

**Efectivo esperado y diferencia** (§6.4)
- `efectivoEsperado = fondoInicial + Σ efectivo recibido en pagos positivos − Σ cambio − Σ devoluciones en efectivo (pagos negativos de forma efectivo) + Σ entradas − Σ salidas − Σ retiros`. Para cada forma que no es efectivo, `esperado = Σ pagos − Σ devoluciones` de esa forma.
- **Forma en efectivo y turnos abiertos (DEC-173):** mientras haya turnos de caja abiertos no se puede desactivar una forma de pago de tipo efectivo; se rechaza con un mensaje claro (`core.catalogo.efectivo_con_turnos_abiertos`).
- **Qué forma en efectivo recibe el fondo (DEC-174, por delegación, revisable):** el fondo y los movimientos de efectivo se esperan en la forma en efectivo activa de clave menor; si no hay ninguna activa, en la inactiva. Los cobros se quedan en la forma con que se hicieron.
- **Cambios que alteran la forma en efectivo vigente (DEC-175, por delegación, revisable):** con turnos abiertos se rechazan en alta y edición (cambio de tipo o de clave de la vigente, y crear, reactivar o convertir a efectivo una que pase a ser la vigente). Sin ninguna forma en efectivo previa se permite crear la primera, y cambiar el tipo de un efectivo que no es el vigente se permite.
- `diferencia = declarado − esperado`, con signo (negativo es faltante). Se calcula por forma de pago.

**Corte ciego y arqueo** (FR-POS-007; la propiedad de ser ciego es propuesta, duda N3)
- Mientras el turno está abierto, **el cajero no recibe el esperado ni lo cobrado por forma de pago en ninguna respuesta**: ni en `GET /turnos/actual`, ni en el arqueo, ni en los errores. Solo ve conteos. El esperado y las diferencias los ven quien tiene `pos.corte.autorizar_diferencia` y, una vez cerrado el corte, el propio cajero (AC-POS-02). `rep.caja.consultar` con alcance propio no debe mostrar el esperado de un turno abierto (duda T11).
- **`POST /pos/turnos/{id}/arqueo`** (`pos.corte.realizar`) `{ arqueoId, declarado: [ { formaPagoId, importe } ] }` responde 201 con `{ id, tipo: "arqueo", declaradoEn, declarado }`; con `pos.corte.autorizar_diferencia` agrega `esperado` y `diferencia`. No cierra nada y se puede hacer cuantas veces se quiera; cada uno se guarda y queda en bitácora, porque de otro modo servirían para adivinar el esperado.
- Las formas de pago que el cajero no declara se toman como cero. Los importes declarados son de cero en adelante. Contar por billetes y monedas no forma parte del contrato (duda N3).

**Corte** (`POST /pos/turnos/{id}/corte`; `pos.corte.realizar`; BR-POS-003)
- **Cuerpo:** `{ corteId, declarado: [ { formaPagoId, importe } ], observaciones?, autorizacionId?, version }`. Responde 201 con `{ corte, turno, advertencias }`; `corte` es `{ id, tipo: "corte", estado: "vigente", declarado, esperado, diferencia, diferenciaTotal, tolerancia, autorizacionId, realizadoPor, realizadoEn, declaraciones }`. Al cerrar, el cajero ya ve el esperado y las diferencias.
- **Tolerancia:** parámetro `pos.tolerancia_diferencia` (importe, de la sucursal, sin valor sembrado; sin valor se toma 0, de modo que toda diferencia distinta de cero exige autorización; duda N1). Se compara en valor absoluto **por forma de pago**: una forma fuera de tolerancia basta para exigirla, aunque otra compense.
- **No se tantea (DEC-157):** después de una declaración del turno que salió con diferencia, otra distinta exige la misma autorización aunque cuadre, salvo para quien ya tiene el permiso.
- **428 `requiere-autorizacion`:** `accion: "pos.corte.autorizar_diferencia"`, `unidad: "importe"`, `valorSolicitado` = suma del valor absoluto de las diferencias de las formas fuera de tolerancia, `limiteUsuario` = la tolerancia, `motivoRequerido: true`. La autorización se liga a `pos.turno` / `turnoId` y a ese valor exacto (DEC-125): si el cajero vuelve a contar y cambia la diferencia, hay una solicitud nueva. Cada declaración que termina en 428 deja su solicitud como rastro y suma una a `declaraciones` del corte que finalmente se guarde; así un supervisor ve cuántas veces se contó (duda T10). Quien solicita no se autoriza a sí mismo (BR-CORE-011).
- **Efecto, en una sola transacción:** bloquea el turno (`FOR UPDATE`; los cobros lo toman con `FOR SHARE`, de modo que un cobro en vuelo termina antes del corte o encuentra el turno cerrado y responde 422 `BR-POS-001`); calcula el esperado con los pagos y movimientos ya confirmados; guarda el corte y sus renglones por forma; pasa el turno a `cerrado` con `cerradoEn`; bitácora; evento `pos.turno.cerrado` (cuerpo en «Eventos publicados»). Si algo falla, el turno sigue abierto.
- **Advertencia (no bloquea):** `pos.corte.pendientes_de_cobro` con `cantidad` de documentos pendientes de cobro que capturó el mismo cajero (§7).
- **Errores:** 409 `pos.turno.transicion_invalida` (ya cerrado; un `corteId` repetido devuelve el corte existente con 409 `pos.corte.ya_registrado`); 422 `core.autorizacion.no_valida` (autorización vencida, usada o de otro valor); 403 `core.permiso.denegado`; 409 `core.version_obsoleta`.

**Corte del turno de otro cajero** (DEC-149)
- **Quién:** quien tiene `pos.corte.realizar` con alcance de sucursal. Con alcance propio, un turno ajeno sigue respondiendo 404 `core.no_existe`.
- **Cuerpo:** el mismo del corte, más `motivo`, obligatorio si el turno es de otra persona (422 `pos.turno.motivo_requerido`).
- **Reglas:** son las del corte propio. También es a ciegas para quien corta, salvo que tenga `pos.corte.autorizar_diferencia`, y la diferencia fuera de tolerancia exige la misma autorización.
- **Registro:** el turno conserva a su cajero; el corte guarda `realizadoPor` y `motivo`; la bitácora y el evento llevan a los dos. El cajero ve el resultado al volver.
- **Desde qué PC:** cualquiera de la sucursal con caja habilitada, porque la del cajero puede estar apagada.

**Reapertura** (`POST /pos/turnos/{id}/reabrir`; `pos.turno.reabrir`; BR-POS-004)
- **Cuerpo:** `{ motivo, version }`. Responde 200 con el turno en `abierto` y `reaperturas` aumentado en uno. El corte vigente pasa a `anulado` (no se borra; guarda quién, cuándo y por qué); al terminar se hace un corte nuevo.
- **Quién autoriza:** `pos.turno.reabrir` es un permiso de autorizador (administrador y gerente); quien lo tiene reabre directamente con motivo obligatorio y queda en bitácora. No hay 428 porque nadie sin ese permiso puede llamar la ruta (duda T3).
- **Errores:** 409 `pos.turno.transicion_invalida` (no está cerrado); 422 `pos.turno.motivo_requerido`; 422 `BR-POS-005` (la caja ya tiene otro turno abierto); 422 `pos.turno.usuario_con_turno_abierto`; 422 `pos.turno.no_es_el_ultimo` (solo se reabre el último turno cerrado de la caja, para no reordenar el dinero; duda N6).

**Venta de mostrador con cobro** (`POST /pos/ventas`; `ven.venta.crear` y `pos.cobro.registrar`). Es la confirmación de SPEC-VEN-001 §6.1 con cobro; el cuerpo es el de VEN-001 más `pagos`.
- **Cuerpo de `pagos`:** `[ { pagoId, formaPagoId, importe, referencia? } ]`. `formaPagoId` es la **clave** de la forma en el catálogo `formas-pago` de CORE (texto de hasta 20 caracteres, como en el diccionario y en el ejemplo del catálogo; duda T1). `importe` es el que la persona entrega (en efectivo puede ser más que lo que falta) y se pide con dos decimales.
- **Validaciones de POS, antes de llamar a VEN:**
  - turno abierto del usuario (el de la sesión, nunca del cuerpo): 422 `BR-POS-001` (AC-POS-01); con `deDiaAnterior`, 422 `pos.turno.de_dia_anterior`;
  - cada pago: importe mayor que cero y con dos decimales; forma activa (422 `pos.pago.forma_no_valida`); **una sola línea por forma de pago** en un cobro (si se paga con dos tarjetas, se hace en dos cobros); `pagoId` repetido, 422 `core.datos_invalidos`;
  - **pago electrónico sin `referencia`:** 422 `BR-POS-002` con `detalle: [ { campo: "pagos[i].referencia", mensaje } ]`; el pago no se registra ni la venta se confirma (AC-POS-03; en E1 la referencia es la confirmación, FR-POS-010); una referencia que parece número de tarjeta (de 13 a 19 dígitos que pasan la verificación de Luhn) es 422 `pos.pago.referencia_no_valida` (duda T6);
  - `pagos` vacío solo con `aCredito: true`.
  - Cuál forma es efectivo y cuál electrónica y pide referencia sale de atributos del catálogo de formas de pago (duda T1).
- **Cobro y cambio:** POS suma `importePagado` y `importeEnEfectivo` y llama a `IConfirmacionVentas` (VEN-001 §6.1, «Contratos en proceso»). VEN valida contra el total que calculó él y devuelve `total`, `importeACredito` y `cambio`. **El cambio solo sale del efectivo:** si lo entregado excede lo que falta, el exceso debe ser menor o igual al efectivo recibido; un pago electrónico nunca genera cambio.
- **Pagos mixtos y crédito:** con `aCredito: false`, la suma de los pagos debe cubrir el total (422 `ven.documento.pagos_distintos_del_total`); con `aCredito: true`, lo pagado debe ser menor que el total y el resto queda a crédito (VEN-001, 428 de crédito si no alcanza).
- **Qué se guarda:** un renglón de `pos_pago` por cada pago: `importe` es lo entregado, `cambio` la parte devuelta (solo en efectivo; el cambio se asigna al renglón de efectivo) y lo aplicado al documento es `importe − cambio`; `estado: confirmado`; `pagadoTipo: "ven.documento"`; `turnoId` el del usuario. Luego llama a `IPagosDeDocumento.AplicarAsync(documentoId, pagoId, importe − cambio)` por cada pago. Publica `pos.pago.registrado` por cada renglón (cuerpo en «Eventos publicados»).
- **Responde 201** con la respuesta de VEN-001 y, además, `pagos: [ { pagoId, formaPagoId, importe, cambio } ]` y `turnoId`.
- **Todo o nada (BR-VEN-008):** la transacción la abre POS. Si cualquier paso falla (turno, INV, FIN, folio, un pago, un evento), no queda documento, ni salida de inventario, ni pago, ni folio consumido (AC-VEN-04). La impresión del comprobante ocurre después y no afecta el cobro (§8).
- **Pagos duplicados:** un `pagoId` ya registrado, con otra clave de idempotencia, responde 409 `pos.pago.ya_registrado` con `{ pagoId, documentoId, folio }` al nivel del error.

**Si se pierde la respuesta de un cobro**
1. Mismo cuerpo y misma clave: se devuelve el 201 guardado, con el mismo folio, pagos y cambio. La terminal no vuelve a mostrar el diálogo de cobro.
2. Sin la clave: la terminal consulta `GET /ven/documentos/{documentoId}` (VEN-001) para una venta nueva, o **`GET /pos/pagos/{pagoId}`** para un cobro de un documento ya confirmado (`pos.cobro.registrar`; solo pagos del propio turno; 200 con el pago; duda T5). 200 significa que el dinero ya está registrado: imprime el comprobante y no cobra de nuevo. **Un 404 solo no dice que no se registró** (la operación pudo seguir en el servidor tras perderse la respuesta): la terminal sondea la clave de la entrada en **la misma ruta del envío original** (`/pos/ventas`, `/ven/documentos`, `/pos/cobros` o `/pos/reembolsos`, sin cuerpo; SPEC-CORE-002 §5.1, DEC-214). Solo el 400 `core.peticion_mal_formada` de la sonda (o la clave vencida, 24 h) es «no se registró»; el 422 `core.idempotencia.cuerpo_distinto` es «sí existe» y se vuelve a consultar; cualquier otra respuesta es «desconocido» y la entrada se conserva. Si la entrada no dice con certeza a qué ruta salió (entradas de antes de IT-267, o la reversa de un abono anotada como cobro de documento), no se sondea y el 404 queda «desconocido».
3. La terminal escribe en su diario local, **antes** de enviar, la clave, el `documentoId` o `documentoTipo`/`documentoId`, los `pagoId` y, cuando la sabe con certeza, la ruta a la que sale (para la sonda del punto 2). Es lo que permite el punto 2 después de reiniciar el equipo.
4. Un cobro nunca queda a medias: o el pago y la baja del saldo del documento están los dos, o ninguno.

**Cobro de documentos ya confirmados** (`POST /pos/cobros`; `pos.cobro.registrar`)
- **Cuerpo:** `{ documentoTipo, documentoId, pagos: [ { pagoId, formaPagoId, importe, referencia? } ] }`. En E1, `documentoTipo` es `ven.documento` (documento pendiente de cobro, de mostrador o generado por otro módulo) y `fin.abono` (abono a cuenta, cuyo cuerpo define SPEC-FIN-001 §5.1, duda T9); `ven.anticipo` también está implementado (IT-084); las órdenes de servicio llegan en E2 (FR-POS-011) y son documentos `ven.documento` sin cambio de ruta.
- **Efecto para `ven.documento`:** mismas validaciones de turno y de pagos que arriba; lee el documento por `IConsultaDeDocumentos`; calcula `aplicado = min(Σ importe, saldoPorPagar)` y el cambio solo del efectivo; **un cobro menor al saldo es válido y deja el resto pendiente** (§7: «suma no mayor al saldo»; duda N11). Registra los pagos y llama a `IPagosDeDocumento.AplicarAsync`. Un cobro **no mueve inventario** (AC-TAL-10; regla dura 10): `IPagosDeDocumento` no llama a INV.
- **Responde 201:** `{ documentoTipo, documentoId, folio, aplicado, cambio, saldoPorPagar, pagado, pagos, turnoId }`.
- **Dos cajas cobrando el mismo documento:** `AplicarAsync` bloquea la fila del documento (`FOR UPDATE`) y evalúa el saldo ya con el bloqueo. La segunda caja espera, ve el saldo que dejó la primera y, si no le alcanza, recibe 422 `ven.documento.sin_saldo` (saldo cero) o 422 `pos.cobro.excede_saldo` (menos de lo que traía), con `saldoPorPagar` al nivel del error; no se registra nada. No puede cobrarse más que el saldo ni dos veces el mismo importe. La terminal refresca el documento.
- **Errores:** 404 `core.no_existe`; 422 `BR-POS-001`, `BR-POS-002`, `pos.turno.de_dia_anterior`, `pos.pago.forma_no_valida`, `pos.pago.referencia_no_valida`; 422 `ven.documento.cancelado`; 422 `ven.documento.sin_saldo`; 422 `pos.cobro.excede_saldo`; 409 `pos.pago.ya_registrado`; 422 `pos.cobro.documento_tipo_no_valido`.

**Pendientes de cobro** (`GET /pos/pendientes-cobro?q&clienteId&desde&hasta&capturadoPor&pagina&tamano`; `pos.cobro.registrar`)
- Lista, de lo más antiguo a lo más reciente, los documentos `confirmado`, sin crédito y con saldo mayor que cero; los obtiene de `IConsultaDeDocumentos.PendientesDeCobroAsync`. Elemento: `{ documentoTipo, documentoId, folio, cliente: { id, nombre }, vendedor: { id, nombre }, total, saldoPorPagar, creadoEn, origenTipo }`. `q` busca por folio o nombre del cliente. `capturadoPor` lo usa el corte para su advertencia.

**Comprobante** (`GET /pos/comprobantes/{documentoId}?copia=false|true&formato=58|80`; `pos.cobro.registrar`)
- Responde 200 con los datos para imprimir, no un archivo: `{ esCopia, formato, empresa, sucursal, documento: { folio, creadoEn, cliente: { nombre }, moneda, preciosConImpuesto, lineas, subtotal, impuestos, total, unidad? }, pagos: [ { formaPagoId, descripcion, importe, cambio, referencia } ], saldoPorPagar, cajero, caja, leyendas }`. Todo sale de las copias de la venta y de los pagos guardados (BR-VEN-007), nunca del catálogo vivo. No trae costo ni margen.
- `documento.unidad?: { identificador, descripcion }` (IT-754, DEC-296 punto 1): la copia de la unidad guardada en el documento (BR-VEN-007), nunca la unidad viva de TER; se omite (no va `null`) si el documento no tiene unidad. Los comprobantes de abono y de anticipo no cambian.
- `copia=true` fija `esCopia: true` y la plantilla pone la marca de copia; cada llamada con `copia=true` queda en bitácora (`pos.comprobante.reimpreso`). La interfaz pide `copia=false` solo para la primera impresión. La plantilla de 58 y de 80 milímetros es de la interfaz.
- `leyendas` (nombre comercial, aviso, pie) y los datos de la empresa son valor del negocio pendiente (duda N10). Un documento de otra sucursal responde 404.
- **Documento de prueba (provisional; H-06, DEC-224; CP-POS-58):** mientras el negocio no entregue los datos del comprobante, `leyendas` es la lista `["DOCUMENTO DE PRUEBA"]` en el comprobante de venta, de abono, de anticipo y de sus reembolsos, en el original y en la copia. La plantilla la imprime al pie. No hay ajuste que la quite: retirarla se decide cuando se entreguen los datos.

**Comprobante de un anticipo** (`GET /pos/comprobantes/{anticipoId}?copia=false|true&formato=58|80`; `pos.cobro.registrar`; IT-100)
- Misma ruta y permiso que el anterior. Responde 200 con `{ esCopia, formato, empresa, sucursal, anticipo: { id, folio, creadoEn, clienteId, clienteNombre, moneda, importe, cambio, origen?: { tipo, id } }, pagos: [ { formaPagoId, descripcion, importe, cambio, referencia } ], reembolsos?, saldoPorPagar, cajero, caja, leyendas }`. No trae `documento`; `saldoPorPagar` es 0, `leyendas` es la de «Documento de prueba» (arriba) y `origen` se omite si el anticipo no lo tiene. `reembolsos` (pagos negativos, con la misma forma que `pagos`) aparece solo si se devolvió dinero. `cajero` y `caja` son los del turno del primer cobro; no se devuelve `turnoId`.
- El bloque `anticipo` sale de la copia que POS guarda al cobrar, en la misma transacción (`pos_anticipo_cobrado`, `pos/0006`); POS no lee las tablas de VEN. `copia=true` queda en bitácora (`pos.comprobante.reimpreso`).
- Responde 404 `core.no_existe` si el anticipo es de otra empresa o sucursal, y también para un anticipo cobrado antes de `pos/0006`, que no tiene copia.

**Reembolsos de una operación** (precisión de «Comprobante» y de «Comprobante de un anticipo», DEC-207; `GET /pos/comprobantes/{documentoId}?copia=&formato=&reembolso={pagoId}[&reembolso={pagoId}...]`; `pos.cobro.registrar`)
- `reembolso` es opcional, de 1 a 20 valores: los `pagoId` de los reembolsos de **una** operación.
- Con el parámetro, **cada** elemento de `reembolsos` trae además `deEstaOperacion` (lógico): `true` en los pedidos, `false` en los demás. La lista sigue completa y en el mismo orden. Los otros campos no cambian.
- Sin el parámetro, la respuesta no cambia: `deEstaOperacion` se omite. `pagos` nunca lo lleva.
- Un valor que no es UUID: 400 `core.peticion_mal_formada`. Más de 20, repetidos, un id que no sea un pago negativo de ese documento o anticipo en la empresa y sucursal de la sesión, o ids que no compartan turno y momento de registro (dos operaciones mezcladas): 422 `core.datos_invalidos`, `detalle: [ { campo: "reembolso", mensaje } ]`. No se distingue «no existe» de «es de otra sucursal».
- Un documento inexistente o ajeno sigue siendo 404 `core.no_existe`, antes de mirar `reembolso`.
- Un 422 no deja bitácora. Con `copia=true` válido, `pos.comprobante.reimpreso` no cambia (no se agregan campos).
- **Impresión:** con `deEstaOperacion` presente, la plantilla imprime primero, bajo «Reembolsos de esta operación», los `true`; después, si hay, bajo la línea `*** COPIA ***` y el título «Otros reembolsos (COPIA)», los `false`, cada descripción en su renglón. Vale con `copia=false` y con `copia=true`; en este caso además va la marca del encabezado. Sin el campo, la plantilla no cambia. La pantalla no suma importes.
- La primera impresión de una operación y toda reimpresión que conozca sus `pagoId` mandan `reembolso`. La reimpresión que no los conoce no lo manda y va con `copia=true`.
- El servidor no sabe cuál es la operación más reciente: confía en la terminal, igual que con `copia=false`. La guarda de mismo turno y momento solo impide mezclar operaciones.
- Caso de prueba: CP-POS-57.

**Reembolsos** (`POST /pos/reembolsos`). El cuerpo y las reglas de cancelar o devolver los define SPEC-VEN-003 §5.1 (ya existe en el expediente; no se contrastó campo por campo en la verificación de §14). Lo que fija POS aquí: el reembolso es un pago con importe negativo, de la forma de pago que corresponda, registrado en el **turno actual de quien atiende** aunque el turno de la venta esté cerrado (§8 de VEN-003); lleva `compensaAId` cuando devuelve un pago concreto; un reembolso en efectivo no puede exceder el efectivo esperado del turno; un reembolso electrónico lleva `referencia`; publica `pos.pago.devuelto`; exige además la autorización de la cancelación o devolución. POS abre la transacción y VEN nunca llama a POS.

**Venta en espera** (`/pos/ventas-espera`; `ven.venta.crear`; tabla `pos_venta_espera`, de POS)
- **Objeto:** `{ id, etiqueta, clienteId, cliente: { id, nombre }, cotizacionId, lineas: [ { lineaId, conceptoId, codigo, nombre, cantidad, precioManual, descuentoManual, cotizacionLineaId } ], creadaPor: { id, nombre }, creadaEn }`. Es el carrito, **sin precios calculados, sin folio y sin efecto en inventario** (UC-VEN-01 FA1); no guarda autorizaciones, que se usan una sola vez.
- **`POST`** `{ id, etiqueta?, clienteId?, cotizacionId?, lineas }` responde 201; **`GET /pos/ventas-espera?pagina&tamano`** y **`GET /{id}`**; **`DELETE /{id}`** recupera: responde 200 con el carrito y lo elimina en la misma operación, de modo que dos terminales no la recuperan a la vez (la segunda recibe 404 `core.no_existe`). Al recuperarla, la terminal llama a `calcular`: los precios son los vigentes de hoy.
- La ve y la recupera cualquier usuario con `ven.venta.crear` de la misma sucursal, para el caso del vendedor que la deja y el cajero que la toma (duda N9). Cuánto dura sin recuperarse es pendiente del negocio.

**Eventos publicados** (sobre y reglas comunes en `catalogo-api.md` §7; completados por DEC-139). Todos en la transacción de la operación, que abre POS.

| Evento | Cuándo se publica | Cuerpo |
|---|---|---|
| `pos.caja.registrada`, `pos.caja.actualizada` | Alta y cada cambio de una caja (también desactivarla o cambiar su PC) | `{ cajaId, clave, nombre, dispositivoId, activa, version, creadoEn }` |
| `pos.turno.abierto` | `POST /pos/turnos` | `{ turnoId, cajaId, cajeroId, estado: "abierto", abiertoEn, fondoInicial, reaperturas, version }` |
| `pos.movimiento.registrado` | `POST /pos/turnos/{id}/movimientos` | `{ movimientoId, turnoId, cajaId, tipo: "entrada"\|"salida"\|"retiro", importe, motivoId, observaciones, creadoEn }` |
| `pos.arqueo.registrado` | `POST /pos/turnos/{id}/arqueo` | `{ arqueoId, turnoId, cajaId, cajeroId, estado: "vigente", declaraciones, formas: [ { formaPagoId, declarado } ], observaciones, creadoEn }`. Sin esperado ni diferencia: el arqueo no los guarda |
| `pos.turno.cerrado` | El corte, al guardar turno, corte y renglones. Una declaración que termina en 428 no publica nada | `{ turnoId, cajaId, cajeroId, estado: "cerrado", abiertoEn, cerradoEn, fondoInicial, reaperturas, version, corteId, diferenciaTotal, autorizada, corte: { estado: "vigente", tolerancia, autorizacionId, declaraciones, observaciones, creadoEn, formas: [ { formaPagoId, declarado, esperado, diferencia } ] } }`. `autorizada` es verdadero si hay `autorizacionId`. `formas` trae todos los renglones guardados |
| `pos.turno.reabierto` | `POST /pos/turnos/{id}/reabrir`, al anular el corte y abrir el turno | `{ turnoId, cajaId, cajeroId, estado: "abierto", cerradoEn, reaperturas, version, corteAnulado: { corteId, estado: "anulado", anuladoPor, anuladoEn, anuladoMotivo } }`. `cerradoEn` es el valor que queda en la fila |
| `pos.pago.registrado` | Por cada renglón de pago positivo, antes de que su módulo lo aplique: venta, cobro, abono o anticipo | `{ pagoId, turnoId, cajaId, documentoTipo, documentoId, formaPagoId, importe, cambio, referencia, estado: "confirmado", compensaAId: null, creadoEn }` |
| `pos.pago.devuelto` | Por cada renglón negativo de `POST /pos/reembolsos` | El mismo cuerpo, con `importe` negativo, `cambio: 0.00`, `compensaAId` con el pago que revierte y el `turnoId` de quien atiende. Es una fila nueva con su propio `pagoId`; el pago original no cambia ni publica |

- `documentoTipo` y `documentoId` son `pagado_tipo` y `pagado_id`. `formaPagoId` es la clave (DEC-137). `referencia` es el folio de aprobación, nunca un número de tarjeta.
- **Corte ciego:** lo esperado de un turno abierto no viaja en ningún evento. Aparece por primera vez en `pos.turno.cerrado`.
- La venta en espera no tiene evento: no es un hecho, es un carrito. La reimpresión queda solo en bitácora.
- Con estos eventos se recalcula el esperado de §5.1 (fondo, pagos, cambio, devoluciones, entradas, salidas y retiros) y debe dar el del corte.

**Permisos y parámetros.** Permisos de POS (los declara el módulo, como en IT-018; de `permisos.md`): `pos.turno.abrir`, `pos.cobro.registrar`, `pos.movimiento.registrar`, `pos.corte.realizar`, `pos.corte.autorizar_diferencia`, `pos.turno.reabrir`; más `core.sucursal.administrar`, `ven.venta.crear` y `rep.caja.consultar` ya existentes. Parámetro propuesto (el código no está en el expediente): `pos.tolerancia_diferencia`.

**Pendientes del contrato**
- **T1.** El catálogo `formas-pago` de CORE solo tiene `{ clave, descripcion, activo, version }`, y POS necesita saber cuál es efectivo (cambio, esperado) y cuál pide referencia. Recomendación: agregar `tipo` (`efectivo`, `electronico`, `otro`) y `requiereReferencia`, como CORE hizo con `motivos`; el ejemplo de `catalogo-api.md` §5 usa la clave («efectivo») como `formaPagoId`, el diccionario dice «Clave» y CORE usa id: la clave es la que viaja.
- **T2.** Columnas y tablas nuevas para el modelo físico: `pos_pago.cambio`; `pos_caja.dispositivo_id`; `pos_turno.reaperturas`; `pos_corte.tipo` (`arqueo` o `corte`), `estado` (`vigente` o `anulado`) y `declaraciones`, con una tabla hija por forma (`pos_corte_forma`); `pos_movimiento_caja.tipo`. Un turno abierto por caja y un turno abierto por usuario como llaves únicas.
- **T3.** La reapertura sin 428 (el que la ejecuta es el autorizador). Recomendación: aceptar; si se quiere que un supervisor la pida y el gerente la apruebe con sus credenciales en la misma terminal, la ruta pasaría a `pos.turno.abrir` y la acción a 428.
- **T4.** (cerrada por DEC-139) La reapertura, el movimiento y el arqueo sí tienen evento: sin ellos, la caja de una sucursal no cuadra en el central.
- **T5.** Rutas que no están en §5 y se agregan: `GET /pos/turnos/{id}`, `GET /pos/turnos`, `GET /pos/turnos/{id}/movimientos`, `GET /pos/pagos/{pagoId}` y la lectura de cajas con `pos.turno.abrir`. Se suman a `catalogo-api.md` §5 al cerrar la iteración.
- **T6.** Evitar que se guarde un número de tarjeta como referencia: rechazar lo que parece uno. Recomendación: sí; es una regla técnica de protección (§9).
- **T7.** `IConfirmacionVentas` recibe sumas (`importePagado`, `importeEnEfectivo`) y no las formas de pago, porque VEN no las conoce. Recomendación: así.
- **T8.** La relación PC-caja la guarda POS (DEC-094) y SYN guarda la PC; POS valida que la PC exista por un contrato de SYN que aún no está definido para este uso.
- **T9.** SPEC-FIN-001 no tiene contrato detallado: la firma de `ICredito` y el cuerpo del abono por caja los fija su §5.1. Hasta entonces `POST /pos/cobros` solo se construye para `ven.documento`.
- **T10.** (sustituida por DEC-153: la respuesta no dice el importe ni las formas a quien corta) El 428 de la diferencia le dice al cajero que hay una diferencia y de cuánto; con recuentos podría adivinar el esperado. Recomendación: aceptar y dejar el rastro de cada declaración; el supervisor ve cuántas hubo.
- **T11.** `rep.caja.consultar` con alcance propio (`P`) para el cajero no debe mostrar el esperado de un turno abierto; lo verifica SPEC-REP-001.
- **N1.** Tolerancia de diferencia al cerrar (DP-24): cuánto se perdona antes de pedir al supervisor, y si es por forma de pago o por el total. Recomendación: por forma de pago, y mientras no se dé el número, cero: toda diferencia pasa por el supervisor.
- **N2.** Formas de pago reales del mostrador y cuáles piden referencia de la terminal bancaria (efectivo, tarjeta de débito y crédito, transferencia, cheque, vales, dólares). Recomendación: que las dé el negocio; ninguna se siembra.
  - *Precisada por DEC-354 (2026-12-30, borrador):* Ortega decidió separar tarjeta de débito y de crédito. Sigue «ninguna se siembra» para formas del negocio: el catálogo SAT propone la clave, el negocio da de alta y activa sus formas y el contador valida la correspondencia. El renglón de prueba `tarjeta` de `core/0005` se trata como dice la enmienda. No se borra el texto anterior.
- **N3.** Corte ciego: ¿el cajero cuenta sin saber cuánto debería haber? Recomendación: sí, también en los arqueos de en medio, y sin contar por billetes y monedas en E1.
- **N4.** ¿Un cajero puede tener dos turnos abiertos y una PC servir a varias cajas? Recomendación: no; un turno por cajero y por caja, y a cada PC una caja si el negocio quiere fijarla.
- **N5.** Si el negocio cierra después de medianoche, un turno que cruza el día obligaría al corte al día siguiente (§8). Recomendación: mantener la regla del expediente; si molesta, un parámetro de horas máximas.
- **N6.** Quién reabre un turno cerrado y hasta cuándo. Recomendación: administrador o gerente, con motivo, y solo el último turno de esa caja.
- **N7.** Retiros y salidas: motivos válidos y si uno grande necesita autorización del jefe. Recomendación: motivos del negocio; sin tope hasta que lo den. **Precisión parcial (provisional; H-05, DEC-224):** sin dato real, los retiros llevan autorización. **Precisado (DEC-234, IT-380; provisional):** el permiso `pos.movimiento.autorizar_retiro` (Administrador de empresa, Gerente de sucursal y Supervisor; no el Cajero) autoriza los movimientos de tipo `retiro` y `salida`; la `entrada` no lo necesita. Quien lo tiene los registra con el propio acto, sin pedir a otra persona, como el corte con `pos.corte.autorizar_diferencia`, que no basta (no autoriza retiros). Sin el permiso: 403 `core.permiso.denegado` con `permiso`, sin guardar nada; el intento queda en bitácora (`pos_movimiento_caja`/`rechazar`, causa `core.permiso.denegado`). Bitácora y evento `pos.movimiento.registrado` llevan `autorizadoPor` en retiros y salidas. Sin topes (no se inventan). Los motivos siguen pendientes.
- **N8.** ¿Se rechaza una referencia de la terminal bancaria que ya se capturó en otro cobro? Recomendación: no bloquear; el supervisor la ve en el reporte de caja.
- **N9.** Venta en espera: ¿cuánto tiempo dura y quién la puede recuperar? Recomendación: cualquiera de la sucursal con permiso de vender; la duración la da el negocio.
- **N10.** Texto del comprobante: nombre comercial, leyendas, pie y qué datos de la empresa van; logotipo.
- **N11.** ¿Se permite cobrar un documento de contado en partes (abonos sin crédito)? Recomendación: sí, como dice §7; el documento sigue en pendientes hasta que llegue a cero.
- **N12.** Vendedor y cajero separados (DP-08): el contrato admite los dos flujos; lo que el cliente haga decide qué pantallas se usan primero.
- **N13.** Modelo de impresora y cajón del cliente (§12.3) y cuándo se abre el cajón (al cobrar en efectivo). Recomendación: probar con el equipo real al llegar al paso 3 del orden.
- **N14.** Fondo inicial: ¿lo fija el negocio o lo declara quien abre? Recomendación: lo declara quien abre, queda registrado y se compara en el corte.

## 6. Flujos

1. Apertura: caja, fondo inicial; un turno abierto por caja.
2. Venta de mostrador con cobro: POS orquesta. En una sola transacción valida el turno, pide a VEN confirmar el documento (`Ventas.Contratos.IConfirmacionVentas`), registra los pagos y le informa a VEN el importe pagado (`IPagosDeDocumento`). POS depende de VEN; VEN no conoce a POS (diagrama en SPEC-VEN-001 §7).
3. Cobro de documentos ya confirmados (órdenes de servicio, abonos, anticipos, ventas pendientes de cobro): registra los pagos en el turno e informa al módulo dueño del documento por su contrato.
4. Efectivo esperado = fondo + cobros en efectivo − cambio − devoluciones en efectivo + entradas − retiros.
5. Corte: el cajero declara por forma de pago; el sistema compara; sobre la tolerancia requiere autorización; el turno queda cerrado.
6. Comprobante: se genera del documento confirmado con sus copias de datos; la reimpresión lleva la marca de copia.

## 7. Validaciones

- Sin turno abierto no se cobra.
- Pago electrónico con referencia.
- Importe de cada pago mayor que cero; suma no mayor al saldo del documento, salvo efectivo con cambio.
- Retiro no mayor al efectivo esperado.
- Corte con documentos pendientes de cobro capturados por el mismo cajero: advertencia.

## 8. Excepciones y recuperación

- Turno abierto de un día anterior: se avisa y se exige corte antes de cobrar.
- Reapertura: autorización; el corte anterior queda anulado con registro y se hace uno nuevo.
- Falla de impresión: no afecta al cobro.

## 9. Seguridad

El cajero ve y opera solo su turno. Diferencias y reaperturas en bitácora. No se guardan datos de tarjetas.

## 10. Pruebas

Unitarias: efectivo esperado; cambio. Integración: un turno por caja en concurrencia; pago mixto; cobro de documento de otro origen sin inventario; corte con diferencia dentro y fuera de tolerancia; reapertura. Interfaz: venta y cobro solo con teclado. Aceptación: AC-POS-01, 02, 03.

## 11. Plan técnico

| Elemento | Detalle |
|---|---|
| Entidades | `Caja`, `Turno`, `Pago`, `MovimientoCaja`, `Corte` |
| Contratos | Ofrece `Pos.Contratos.ITurnos` (consulta), que se construye cuando tenga consumidor (DEC-194, SC-018). Usa `Ventas.Contratos.IConfirmacionVentas`, `IPagosDeDocumento`; `Finanzas.Contratos` para abonos (opcional) |
| Casos de uso | `AbrirTurno`, `ConfirmarVentaConCobro`, `RegistrarCobro`, `RegistrarMovimientoCaja`, `HacerArqueo`, `CerrarTurno`, `ReabrirTurno`, `ConsultarPendientesDeCobro`, `GenerarComprobante` |
| Rutas (DEC-067) | grupo `Cajas`, grupo `Turnos`, grupo `Cobros`, grupo `Comprobantes` |
| Eventos | `pos.caja.registrada`, `.actualizada`; `pos.turno.abierto`, `.cerrado`, `.reabierto`; `pos.movimiento.registrado`; `pos.arqueo.registrado`; `pos.pago.registrado`, `.devuelto` |
| Migraciones | Cinco tablas; llave de un turno abierto por caja; formas de pago; parámetro de tolerancia |
| Interfaz | Apertura; diálogo de cobro con atajos; lista de pendientes; movimientos; corte; plantilla de comprobante de 58 y 80 milímetros |
| Orden | 1) cajas y turno; 2) venta de mostrador con cobro sobre los contratos de VEN; 3) comprobante e impresión con el equipo real; 4) movimientos; 5) arqueo y corte; 6) reapertura; 7) pendientes de cobro |

## 12. Preguntas abiertas

1. ¿Vendedor y cajero separados? (DP-08).
2. Formas de pago y tolerancia de diferencias (DP-24).
3. Modelo de impresora y cajón del cliente: probar pronto.

## 13. Aprobación

| Aprobador | Fecha | Decisión |
|---|---|---|
| Dueño del producto | 2026-12-02 | Aprobada (DEC-133) |

**Dudas para la aprobación:** al final de SPEC-VEN-001. Las técnicas están resueltas en DEC-131 y SC-015.

**Aprobada (DEC-133, Ortega, 2026-12-02),** con las recomendaciones de negocio. Los datos del cliente siguen pendientes y van como parámetros.

## Enmienda aprobada: navegador sin espacio para el diario de cobros (DEC-195, SC-020, 2026-12-04)

**Aprobada** por el dueño del producto. Prevalece sobre el texto anterior de esta especificación donde difiera.

- Cuando el navegador no tenga espacio, se **bloquean todas las operaciones de caja que mueven dinero y usan el diario** (cobros en cualquier forma de pago, anticipos, devoluciones de dinero, retiros y depósitos), **hasta que haya espacio** (DEC-196).
- Texto de DEC-195: se bloquea el cobro en efectivo y dinero. Se relaciona con el diario local que la terminal escribe antes de enviar (§5.1, «Si se pierde la respuesta de un cobro», punto 3): sin él, al perderse la respuesta no se sabe si el cobro quedó registrado.
- Caso de prueba: CP-POS-56.

## Enmienda DEC-354: tarjeta de débito y de crédito (2026-12-30)

**Borrador: requiere validación del contador antes del timbrado productivo** y revisión de Ortega de los «Cambios propuestos por área» de DEC-354. No se programa (regla dura 1): ficha IT-1358, «No lanzar». No cambia BR-POS-001 a BR-POS-005.

- **Decisión de Ortega:** se separan las opciones de tarjeta de débito y de crédito en caja y se conserva el detalle de todas las formas de cada cobro y de cada abono (`pos_pago`, un renglón por forma), aunque el CFDI lleve una sola.
- **Formas (propuesta del coordinador):** «Tarjeta de débito» y «Tarjeta de crédito», `tipo` electrónico y `requiereReferencia` (BR-POS-002, T6 sin cambio). Las da de alta y las activa el negocio en el catálogo de formas de CORE (N2); su clave SAT la propone el catálogo (`28` y `04`, DEC-354 punto 1) y la correspondencia vive en FIS (`fis_forma_pago`), nunca en POS: POS no conoce claves fiscales (regla dura 2).
- **Datos ya capturados: no se convierten; elección humana si es necesario** (decisión de Ortega en el PR 1259; sustituye lo aprobado antes, que asignaba `04` a los históricos). Los `pos_pago` existentes conservan `forma_pago_id = 'tarjeta'` y no se convierten a débito ni a crédito, porque no hay evidencia de cuál fue. Si un cobro histórico decide la forma de una global, FIS usa la clave ya configurada para `tarjeta` o, si no es inequívoca, pide al responsable elegir `04` o `28` (SPEC-FIS-001, punto 12). POS no guarda claves fiscales.
- **Desactivación (autorizada por Ortega) y orden de despliegue:** `tarjeta` (valor de prueba de `core/0005`) se desactiva para operaciones **nuevas**, sin borrarla ni renombrarla, **solo después** de que el negocio dé de alta «Tarjeta de débito» y «Tarjeta de crédito». **Riesgo:** tiene `empresa_id NULL` y es el valor por omisión de toda empresa sin forma propia con esa clave (`FormasDePagoConsulta.cs:16`); desactivarla antes deja sin tarjeta a todas. Es un paso de despliegue; su orden y una eventual siembra de la correspondencia `04` siguen como decisiones de Ortega (IT-1358).
- **Corte y reportes:** las dos tarjetas son dos formas: se declaran, se comparan con su tolerancia (N1) y se reportan por separado. Un turno abierto antes del cambio que tenga cobros con `tarjeta` la sigue mostrando como forma propia hasta su corte.
- **Una línea por forma:** sigue la regla de §5.1; como débito y crédito ya son formas distintas, un mismo cobro admite una de cada una.
- **Casos de prueba propuestos:** CP-POS-60 (la caja ofrece débito y crédito, cada una pide referencia y el corte las separa; una venta 300.00 débito + 300.00 crédito + 400.00 efectivo guarda tres renglones); CP-POS-61 (tras el paso de despliegue, `tarjeta` no se ofrece para cobros nuevos, 422 `pos.pago.forma_no_valida`; los cobros históricos y sus cortes leen igual que antes, byte a byte en `pos_pago`, sin conversión a débito ni a crédito; sin débito y crédito dados de alta, `tarjeta` sigue activa).

## 14. Estado de implementación (2026-12-04)

Esta sección no cambia alcance, contratos ni reglas. Describe lo que se verificó: código en `origin/main` (`0aa9b524` al redactar; no se compiló ni se corrieron pruebas), migraciones `database/migrations/pos/0001` a `0006`, y los PR 88 a 109 integrados. Las fichas `docs/iteraciones/IT-1xx.md` no sirven de evidencia de estado: su línea «Estado» sigue diciendo «en curso».

**Construido e integrado**
- Rutas (`src/backend/Modulos/Caja/Caja.Api/`, nombre de módulo en código: `Caja`): cajas (`RutasDeCajas.cs`), turnos con movimientos, arqueo, corte y reapertura (`RutasDeTurnos.cs`), cobros, venta con cobro, pagos y comprobantes (`RutasDeCobros.cs`), reembolsos (`RutasDeReembolsos.cs`) y ventas en espera, con recuperación por `DELETE` (`RutasDeVentasEnEspera.cs`).
- Eventos publicados por búsqueda en el código: `pos.caja.registrada` y `.actualizada`, `pos.turno.abierto`, `.cerrado` y `.reabierto`, `pos.movimiento.registrado`, `pos.arqueo.registrado`, `pos.pago.registrado`, `pos.pago.devuelto`; reimpresión en bitácora (`pos.comprobante.reimpreso`).
- Tablas: `pos_caja`, `pos_turno`, `pos_pago`, `pos_movimiento_caja`, `pos_corte` (`0001`), con `0002` a `0006` (motivo de corte, abonos cobrados, huella de intento, índice de reportes y `pos_anticipo_cobrado`).
- Errores de §5.1 presentes en el código (búsqueda por código): `pos.caja.dispositivo_ya_asignado`, `pos.movimiento.excede_efectivo`, `pos.turno.usuario_con_turno_abierto`, `pos.turno.motivo_requerido`, `pos.pago.forma_no_valida`, `pos.turno.transicion_invalida`, `pos.corte.ya_registrado`, `pos.turno.no_es_el_ultimo`, `pos.pago.ya_registrado`, `pos.pago.referencia_no_valida`, `pos.cobro.excede_saldo`, `pos.turno.de_dia_anterior`, `pos.corte.pendientes_de_cobro`, y `core.catalogo.efectivo_con_turnos_abiertos` (DEC-173).
- Parámetro `pos.tolerancia_diferencia` (código; sin valor sembrado).
- Atajos de la pantalla de venta: `F2`, `F3`, `F4` (consulta precio, IT-164, PR 109), `F8`, `F9`, `Alt+C` (venta a crédito), `Alt+G` (guardar cotización) y `Alt+U` (facturar; DEC-201, IT-166, PR 110). El comprobante de reembolso se sigue ofreciendo en la misma sesión al cerrar sin imprimir (IT-166, PR 110).
- Enmienda DEC-195 y DEC-196 (diario sin espacio, IT-156, IT-159 y IT-164, PR 108 y 109): las pruebas de `CP-POS-56` están en la interfaz (cuatro archivos `*.spec.ts` de `src/frontend/aplicacion/src/app/ventas/` y `credito/`). En el servidor no se encontró el identificador `CP-POS-56`.
- Pruebas de `CP-POS-50` a `CP-POS-55`, `AC-POS-02` y `AC-POS-04`: ver la matriz de pruebas (`refaccionarias-platform/docs/09-testing/matriz-trazabilidad.md`, sección de verificación de POS).
- Anticipos (`pos_anticipo_cobrado`, comprobante de anticipo, IT-100 a IT-103) e IT-111 (reembolso tras recargar; commit `a67c6dd9` contenido en `main` por el PR 96).

**Pendiente (no construido o no verificado)**
- §11 `Pos.Contratos.ITurnos`: no existe en el código. El contrato que hay de consulta es `IConsultasCaja` (`Caja.Contratos`). Su nombre y su namespace no coinciden con lo escrito aquí; el §11 pide construirlo cuando tenga consumidor (DEC-194, SC-018).
- Cobro de órdenes de servicio (FR-POS-011): es de E2 (TAL), no construido.
- Impresora EC-PM-80250 por USB a 80 mm, lector y cajón: sin probar con el equipo real (N13, acta C5). El cajón no se abre al cobrar en efectivo (DEC-136).
- Preguntas T y N de §5.1 y §12 que el negocio todavía no contesta (formas de pago, tolerancia, textos del comprobante, quién reabre y hasta cuándo, entre otras). Ninguna se siembra.
- Recorrido de `CP-POS-55` en navegador real: no hecho; hoy la prueba corre con servidor simulado.

**CI:** `backend` y `frontend` en verde en `main` sobre `113ca0e1` (merge del PR 109; comprobado por el coordinador el 2026-12-04).

**No se verificó en esta redacción:** el cuerpo de reembolsos contra SPEC-VEN-003 §5.1 campo por campo; la legibilidad del comprobante en papel.

## Nota DEC-359 (2026-12-30; borrador)

Pregunta 33 del cuestionario: no se admite fecha anterior. Al capturar una venta anotada en papel durante una caída, el cajero puede indicar la referencia y la fecha de la nota (dato informativo que no cambia la fecha de la venta); si esa fecha es de un mes anterior al de la captura, la pantalla avisa: «Esta venta se registra en el mes de hoy.» El aviso no bloquea y no cambia la fecha. El modo emergencia sigue esperando ADR-015 (DEC-093). Ficha IT-1365.
