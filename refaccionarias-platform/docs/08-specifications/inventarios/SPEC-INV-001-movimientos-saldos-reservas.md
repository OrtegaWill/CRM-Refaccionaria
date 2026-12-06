# SPEC-INV-001 — Almacenes, movimientos, saldos, reservas y costo

| | |
|---|---|
| Módulo | INV |
| Entrega | E1 |
| Estado | **Aprobada** el 2026-12-02 por el dueño del producto (DEC-127) |
| Depende de | SPEC-CORE-001, SPEC-CORE-002, SPEC-CAT-001 |
| Decisiones | ADR-006, ADR-011; DEC-044, DEC-045 |

## 1. Objetivo

Ser la única fuente de existencia: todo cambio es un movimiento inmutable con documento de origen; el saldo se deriva; nada se duplica.

## 2. Alcance

Incluye: almacenes y ubicaciones; libro de movimientos; saldo; reservas por documento; costo promedio y valuación; kardex; verificación de saldos; existencias de apertura; existencia negativa controlada; el contrato que usan ventas, compras y taller.

No incluye: conteos, ajustes y traspasos (SPEC-INV-002); lotes y series (V2).

## 3. Requisitos, reglas e historias

| Tipo | Identificadores |
|---|---|
| Requisitos | FR-INV-001 a 007, 011, 012, 014, 017, 019 |
| Reglas | BR-INV-001 a 004, 006, 008 a 012 |
| Historias | US-INV-001 a 006, 011 |
| Casos de uso | UC-INV-01, 02, 03, 06 |
| Criterios de aceptación | AC-INV-01 a 06, 09, 11; CP-INV-50 a 52, 54, 77 a 89 |

## 4. Entidades

`inv_almacen`, `inv_ubicacion`, `inv_producto_almacen`, `inv_movimiento`, `inv_saldo`, `inv_reserva`, `inv_negativo_pendiente`, `inv_verificacion`. Diccionario de datos §5 a §7.

## 5. Contrato para otros módulos

Estas operaciones no son rutas HTTP. Las llaman VEN, COM y TAL dentro de su propia transacción.

| Operación | Entrada | Resultado | Reglas |
|---|---|---|---|
| Consultar disponible | Concepto, almacén | Existencia, reservado, disponible | BR-INV-004 |
| Registrar entrada | Tipo, origen (tipo, documento, línea), concepto, almacén, cantidad, costo unitario | Movimiento | BR-INV-003, 008, 009 |
| Registrar salida | Tipo, origen, concepto, almacén, cantidad; autorización de negativo opcional | Movimiento con el costo promedio vigente | BR-INV-006, 009 |
| Reservar | Origen, concepto, almacén, cantidad, vigencia opcional; ¿admite parcial? | Reserva con cantidad reservada y pendiente | BR-INV-004, 010 |
| Consumir reserva con salida | Origen de la reserva, origen del movimiento, cantidad, tipo | Movimiento; reserva consumida | BR-INV-009 |
| Liberar reserva | Origen; motivo | Reserva liberada | BR-INV-012 |
| Compensar movimiento | Movimiento original; origen del documento que compensa | Movimiento contrario referenciado | BR-INV-001 |

**Identificador de línea de origen**: es el de la unidad más pequeña que puede producir un movimiento. Para una venta, la línea de venta. Para una recepción, la línea de recepción. Para el taller, la **entrega** (no la línea de la orden), porque una línea puede surtirse en varias entregas (SPEC-TAL-003 §8). La reserva, en cambio, se identifica por la línea de la orden.

### 5.1 Contrato detallado (coordinador, DEC-076 A; contrato primero)

Lo fija el coordinador para que la interfaz y el servidor se construyan en paralelo. No cambia el alcance ni las reglas de §6 a §9. Lo que el servidor descubra que no cuadra se reporta como precisión y no se inventa. El diccionario de datos solo detalla `inv_movimiento`, `inv_saldo` e `inv_reserva`; el resto de los objetos (almacén, ubicación, negativo pendiente, apertura) se propone aquí a partir de FR-INV-001 a 007, 011, 012, 014, 017 y 019, y se confirma al escribir el modelo físico. Las dudas están numeradas al final de esta sección (T = técnica, N = de negocio).

**Convenciones comunes**
- **Listas:** `{ datos, pagina, tamano, total }`, con tamaño máximo 200.
- **`PUT`:** exige `version`. Una versión vieja responde 409 `core.version_obsoleta`. Las acciones (`/liberar`) también envían `version`.
- **Idempotencia (regla dura 11):** toda escritura que crea o cambia un documento acepta el encabezado `Idempotency-Key` (1 a 64 caracteres), con las reglas de SPEC-CORE-002 §5.1: misma clave y mismo cuerpo, la respuesta guardada; misma clave con otro cuerpo, 422 `core.idempotencia.cuerpo_distinto`. Un 428 no se guarda bajo la clave. Además de la clave del encabezado, la base impide el duplicado por documento: una línea de origen produce como máximo un movimiento por tipo (BR-INV-009, llave única de `modelo-fisico.md` §4).
- **Fechas y cantidades:** fechas ISO 8601 con zona. Las cantidades son decimales positivos en la unidad de medida del concepto; el signo no viaja, lo da `sentido` (+1 entrada, −1 salida). Los costos e importes llevan dos decimales (BR-CAT-006) y la moneda va en campo aparte. Los enumerados viajan en camelCase.
- **Aislamiento (regla dura 4):** almacenes, saldos, movimientos y reservas son de una empresa y una sucursal que salen de la sesión (BR-CORE-001 y 002); ninguna ruta ni cuerpo acepta `empresaId` ni `sucursalId`. Un recurso de otra sucursal o empresa responde 404 `core.no_existe`.
- **Bitácora (BR-CORE-003):** quedan en bitácora el alta y el cambio de almacenes y ubicaciones, la liberación manual de reservas, las aperturas, los movimientos manuales, **todo saldo recalculado** y toda autorización de negativo, sin secretos. El recálculo deja una entrada por saldo cambiado: entidad `inv_saldo`, acción `recalcular`, valores anteriores y nuevos de existencia, reservado y en tránsito, motivo, usuario y terminal. Sin costos. La verificación no escribe en bitácora: su rastro es la fila de `inv_verificacion`.
- **Eventos (en la misma transacción):** `inv.movimiento.registrado` por cada movimiento; `inv.reserva.creada`, `.consumida` y `.liberada` en cada cambio de estado de una reserva; `inv.saldo.bajo_minimo` al cruzar el mínimo (SPEC-INV-002). **Almacenes, ubicaciones y mínimos también tienen evento** (DEC-139): son datos de la sucursal y los movimientos los citan. Se publican en cada alta y en cada cambio, con el registro completo y su `version`: `inv.almacen.registrado|actualizado`, `inv.ubicacion.registrada|actualizada` e `inv.producto_almacen.actualizado` (mínimo, máximo, punto de reorden y ubicación; también en el alta). Los construye IT-036.
- **Evento del recálculo (enmienda H-40):** `inv.saldo.recalculado`, uno por saldo cambiado, en la misma transacción: `{ saldoId, conceptoId, almacenId, antes: { existencia, reservado, enTransito }, despues: { … }, ultimoMovimientoId, motivo, recalculadoEn }`, cantidades con cuatro decimales. No es un movimiento: quien suma movimientos no lo suma. La verificación no publica evento: no cambia ningún documento ni saldo. El recálculo no publica `inv.movimiento.registrado` ni `inv.saldo.bajo_minimo` (duda V6).
- **Errores comunes:** 400 `core.peticion_mal_formada`; 401; 403 `core.permiso.denegado` y `core.modulo.deshabilitado`; 404 `core.no_existe`; 422 `core.datos_invalidos` con `detalle: [ { campo, mensaje } ]`. Los errores de regla llevan como `codigo` el de la regla (`BR-INV-…`) cuando §8 lo define, y `inv.…` en los demás casos.
- **Sin edición ni borrado de movimientos (regla dura 5, BR-INV-001):** no existe `PUT`, `PATCH` ni `DELETE` sobre `/inv/movimientos`, `/inv/saldos`, `/inv/valuacion` ni `/inv/negativos`: responden 405 `core.ruta.metodo_no_permitido`. Un `DELETE` de almacén, ubicación o reserva también es 405: se desactivan o se liberan. Un error se corrige con un movimiento contrario (operación «Compensar»).
- **La existencia no se escribe (BR-INV-002):** ninguna ruta acepta `existencia`, `reservado` ni `enTransito` como dato de entrada; son derivados.
- **Costo (§10):** `costoUnitario`, `costoPromedio` y todo importe de valuación solo se devuelven a quien tiene `cat.costo.consultar`; sin él los campos se omiten del objeto (no vienen en `null`). Escribir un costo (entradas manuales y apertura) exige el mismo permiso: sin él, 403 `core.permiso.denegado`.
- **Núcleo sin giro (regla dura 2):** nada de este contrato es automotriz, de taller ni fiscal. Los tipos de origen de otros módulos viajan como texto opaco; INV no los interpreta ni lee sus tablas (regla dura 3).
- **Existencia negativa (BR-INV-006, DEC-044):** parámetro `inv.negativo_permitido` (lógico, nivel sucursal, apagado por omisión; el código del parámetro es propuesta, duda T9). Apagado, una salida sin disponible es 422 y **no se ofrece autorización** (AC-INV-06). Encendido, es 428 `requiere-autorizacion`, con `accion: "inv.negativo.autorizar"`, `unidad: "cantidad"`, `motivoRequerido: true` y `valorSolicitado` igual a la cantidad faltante.
- **428 y reenvío:** la ruta solo lo emite en el movimiento manual (§ siguiente). La operación se reenvía con `autorizacionId` y la misma `Idempotency-Key`. Si la autorización no sirve: 422 `core.autorizacion.no_valida`.

**Almacenes** (`core.sucursal.administrar`, §6; la lectura para terminales, duda T3)
- **Objeto:** `{ id, clave, nombre, tipo, activo, version }`. `tipo`: `vendible` o `noVendible`; el segundo es la propuesta de §13.3 y queda **pendiente de confirmar** (duda N3). Los almacenes reales del negocio y sus claves son valor del negocio pendiente: la migración no siembra ninguno.
- **Rutas:** `GET /inv/almacenes?activo&tipo&pagina&tamano`, `GET /inv/almacenes/{id}`, `POST` (201 con `Location`), `PUT /{id}` `{ nombre?, tipo?, activo?, version }`. La `clave` no se edita. Se desactiva con `activo: false`; nunca se borra.
- **Errores:** 422 `inv.almacen.clave_repetida` (única en la sucursal); 422 `inv.almacen.con_existencia` al desactivar con existencia, reservado o en tránsito distintos de cero; 422 `inv.almacen.con_negativos_pendientes` al desactivar con negativos pendientes de regularizar (enmienda C-03, DEC-213).

**Ubicaciones** (mismo permiso)
- **Objeto:** `{ id, almacenId, padreId, nivel: "zona"|"pasillo"|"anaquel"|"nivel"|"posicion", clave, nombre, activo, version }` (FR-INV-001). La jerarquía se arma con `padreId`.
- **Rutas:** `GET /inv/ubicaciones?almacenId&padreId&activo&pagina&tamano`, `POST` (201), `PUT /{id}` con `version`.
- **Errores:** 422 `inv.ubicacion.clave_repetida` (dentro del mismo padre); 422 `inv.ubicacion.ciclo`; 422 `inv.ubicacion.nivel_no_valido` (el nivel no es el siguiente al del padre); 404 `core.no_existe` si el almacén es de otra sucursal.

**Saldos** (`inv.existencia.consultar`)
- **Objeto:** `{ conceptoId, codigo, nombre, almacenId, existencia, reservado, disponible, enTransito, costoPromedio, ultimoMovimientoId }`. `disponible` es `existencia − reservado` y no se guarda (BR-INV-004). `existencia` puede ser negativa solo si hubo autorización.
- **`GET /inv/saldos?conceptoId&almacenId&q&soloConExistencia&pagina&tamano`:** `conceptoId` y `almacenId` son opcionales y se combinan; sin ninguno lista los saldos de la sucursal. Meta: 500 ms con 2 millones de movimientos (§11). Un concepto con `manejaExistencias: false` no tiene saldo.

**Kardex** (`inv.existencia.consultar`)
- **`GET /inv/movimientos?conceptoId&almacenId&desde&hasta&tipo&pagina&tamano`:** `conceptoId` y `almacenId` son obligatorios. De lo más antiguo a lo más reciente (`?orden=-creadoEn` lo invierte). El rango de fechas es opcional.
- **Elemento:** `{ id, creadoEn, tipo, sentido, cantidad, costoUnitario, existenciaResultante, origen: { tipo, id, lineaId }, compensaAId, compensadoPorId, usuario: { id, nombre }, autorizacionId }`. `compensadoPorId` se calcula (la fila no se modifica). El folio del documento de origen no viaja: INV no lee las tablas de otros módulos; la interfaz lo resuelve por la ruta del módulo dueño.
- **`GET /inv/movimientos/{id}`:** el mismo objeto.

**Movimiento manual** (`inv.movimiento.registrar`)
- **`POST /inv/movimientos`** responde 201 con `Location` y el movimiento.
  - **Cuerpo:** `{ tipo, conceptoId, almacenId, cantidad, costoUnitario?, motivoId, observaciones?, autorizacionId? }`.
  - `motivoId` es del catálogo `motivos` de CORE (BR-INV-003); sus valores son pendientes del negocio (duda N4).
  - `costoUnitario` es obligatorio en entradas y se ignora en salidas, que toman el costo promedio vigente.
  - Los `tipo` admitidos son los que no nacen de un documento de otro módulo; el conjunto exacto está pendiente (duda T2).
  - El origen del movimiento es el propio registro manual: `origen.tipo: "inv.manual"`, `origen.id` y `origen.lineaId` los genera el servidor.
  - **Errores:**
    - 422 `BR-CAT-005` (el concepto no maneja existencias);
    - 404 `core.no_existe` (almacén inactivo o de otra sucursal);
    - 422 `core.datos_invalidos` (cantidad no mayor que cero, costo negativo);
    - 422 `BR-INV-003` (falta el motivo o el motivo no es del catálogo);
    - 422 `inv.movimiento.costo_requerido` (entrada sin costo);
    - 422 `BR-INV-006` (salida sin disponible y parámetro apagado; `detalle` trae el disponible);
    - 428 `requiere-autorizacion` (salida sin disponible y parámetro encendido, `accion: "inv.negativo.autorizar"`);
    - 403 `core.permiso.denegado` (costo sin `cat.costo.consultar`, o autorización sin `inv.negativo.autorizar`).
  - **Efecto:** el flujo de §7; con autorización, registra el negativo pendiente (`inv_negativo_pendiente`) y guarda `autorizacionId` en el movimiento.
- No hay ruta HTTP para compensar: la compensación la piden VEN, COM y TAL por el contrato en proceso, y los ajustes los hace SPEC-INV-002.

**Existencias de apertura** (`inv.movimiento.registrar`; el costo exige además `cat.costo.consultar`)
- **`POST /inv/aperturas`:** multiparte con `archivo`, o JSON con `lineas`; en ambos casos `almacenId` y `simular` (`true` o `false`, obligatorio, sin valor por omisión, como en CAT).
  - **Líneas:** `[ { conceptoId | codigo, cantidad, costoUnitario } ]`.
  - **Formato del archivo, columnas, tamaño máximo y número máximo de filas:** valor del negocio pendiente; la plantilla no está en el repositorio (duda N6).
  - **Proceso:** carga, validación completa y reporte por fila. Con `simular: false` y sin errores se aplica todo en una sola transacción (una entrada `entrada_apertura` por línea); con errores, nada.
  - **Responde 201** `{ id, estado: "simulada"|"aplicada", almacenId, totalFilas, filasCorrectas, filasConError, movimientosCreados, errores: [ { fila, columna, codigo, mensaje } ], creadoPor, creadoEn }`; máximo 100 errores en la respuesta.
  - **Errores:** 422 `inv.apertura.con_errores` (aplicación real con errores; no aplica nada); 422 `inv.apertura.archivo_no_valido`; 422 `inv.apertura.concepto_con_movimientos` (una apertura solo entra a un concepto sin movimientos en ese almacén; propuesta, duda T5); y por fila `BR-CAT-005`, `inv.movimiento.costo_requerido`, `core.datos_invalidos`.
  - **Origen:** `origen.tipo: "inv.apertura"`, con un identificador de carga generado por el servidor; no hay tabla propia de apertura (duda T5).

**Reservas** (consulta `inv.existencia.consultar`; liberar `inv.reserva.liberar`; duda T3)
- **Objeto:** `{ id, conceptoId, almacenId, cantidad, cantidadConsumida, pendiente, vigenteHasta, estado: "activa"|"consumida"|"liberada", origen: { tipo, id, lineaId }, liberadaMotivo, creadaPor: { id, nombre }, creadaEn, version }`. `pendiente` es `cantidad − cantidadConsumida` y solo cuenta para `reservado` mientras la reserva está `activa`.
- **`GET /inv/reservas?conceptoId&almacenId&estado&origenTipo&origenId&vencidas&pagina&tamano`:** por omisión, solo `activa`. Responde «quién tiene reservado qué» (FR-INV-006).
- **`POST /inv/reservas/{id}/liberar`:** `{ motivo, version }`; responde 200 con la reserva en `liberada`. Libera lo pendiente; lo ya consumido no se revierte. Publica `inv.reserva.liberada` para que el módulo dueño del documento reaccione.
  - **Errores:** 422 `inv.reserva.motivo_requerido`; 409 `inv.reserva.transicion_invalida` (ya consumida o liberada).
- **Estados:** `activa` → `consumida` (cuando `pendiente` llega a cero) o `liberada`. La liberación por vencimiento la hace la tarea programada con motivo `vencida` (BR-INV-012). Las reservas de órdenes de servicio no llevan vigencia (diccionario §7).
- **No hay `POST` de reserva por HTTP:** reservar es solo el contrato en proceso.

**Negativos pendientes** (`inv.existencia.consultar`)
- **`GET /inv/negativos?estado&conceptoId&almacenId&pagina&tamano`:** `estado`: `pendiente` (por omisión) o `regularizado`.
- **Objeto (propuesto, duda T6):** `{ id, conceptoId, almacenId, cantidad, cantidadRegularizada, movimientoId, autorizacionId, estado, creadoEn, regularizadoEn }`.
- **Regularización:** la hace la siguiente entrada del concepto en ese almacén, dentro de su transacción (§7); no hay ruta para regularizar a mano.

**Valuación** (`cat.costo.consultar`)
- **`GET /inv/valuacion?almacenId&fecha&conceptoId&categoriaId&pagina&tamano`:** `fecha` es obligatoria; `almacenId` omitido suma los almacenes de la sucursal.
- **Responde** la lista estándar `{ datos, pagina, tamano, total }` más `fecha`, `moneda` y `valorTotal`; cada elemento es `{ conceptoId, codigo, nombre, almacenId, existencia, costoPromedio, valor }`, calculado con los movimientos hasta `fecha`. Una existencia negativa se valúa y se señala con `negativa: true`. Cómo se obtiene el costo promedio a una fecha pasada, duda T4.
- **Errores:** 422 `core.datos_invalidos` si la fecha es futura.

**Verificación y recálculo de saldos** (§9, FR-INV-005; enmienda H-40, DEC-232, SC-028)
- No hay ruta para editar saldos. El recálculo no recibe cantidades: las obtiene del origen (BR-INV-002) y nunca inserta, edita ni borra un movimiento, una reserva o un traspaso (BR-INV-001).
- **Qué se compara**, por producto y almacén de la sucursal de la sesión: `existencia` contra la suma de `sentido × cantidad` de los movimientos; `reservado` contra lo pendiente de las reservas `activa`; `enTransito` contra lo enviado hacia ese almacén menos lo recibido, dañado y liberado de sus traspasos. Un par con suma distinta de cero y sin fila de saldo también es una diferencia.
- **Resultado guardado:** `diferencias` es el total real; `detalle` guarda como máximo 100. La tarea diaria recorre toda sucursal con saldos o con movimientos.
- **`GET /inv/verificaciones/ultima`** (`inv.existencia.consultar`): 200 `{ verificacion, datos }`. `verificacion`: `{ id, iniciadaEn, terminadaEn, saldosRevisados, diferencias }`, o `null` si la sucursal nunca se ha verificado (entonces `datos` va vacío). Cada elemento: `{ conceptoId, codigo, nombre, almacenId, almacenNombre, detectado: { existencia, sumaDeMovimientos, reservado, sumaDeReservas, enTransito, sumaDeTransito }, vigente: { …mismos campos… }, persiste }`. `vigente` se calcula al consultar; `persiste` es falso si ese par ya coincide. Sin costos.
- **`POST /inv/verificaciones`** (`inv.saldo.recalcular`): sin cuerpo; verifica ahora la sucursal de la sesión, guarda la fila y responde 201 con el objeto de la consulta anterior. No cambia ningún saldo.
- **`POST /inv/verificaciones/recalcular`** (`inv.saldo.recalcular`): `{ lineas: [ { conceptoId, almacenId } ], motivo }`; de 1 a 100 líneas sin repetir; `motivo` obligatorio, hasta 200 caracteres. En una sola transacción: bloquea las filas de saldo en el orden de §7, **vuelve a sumar con el bloqueo tomado** y deja `existencia`, `reservado`, `enTransito` y `ultimoMovimientoId` (el último por secuencia) iguales al origen. Crea la fila de saldo si falta. Funciona también en un almacén desactivado. No toca el costo promedio, los negativos pendientes ni los documentos.
- **Respuesta:** 200 `{ lineas: [ { conceptoId, codigo, nombre, almacenId, recalculado, antes, despues, disponibleNegativo } ] }`; `antes` y `despues` son `{ existencia, reservado, enTransito }`. Una línea que ya coincidía responde `recalculado: false` y no escribe nada, ni bitácora ni evento.
- **Idempotencia:** los dos `POST` aceptan `Idempotency-Key` con las reglas de §5.1.
- **Errores** (todo o nada): 422 `core.datos_invalidos` (líneas o motivo); 404 `core.no_existe` (producto, almacén o par sin saldo ni origen, o de otra sucursal o empresa); 422 `inv.verificacion.producto_en_conteo`, con `conteoId`, `folio` y `estado`, si cambiaría la `existencia` de un producto que está en un conteo `abierto` o `cerrado` de ese almacén (se cancela el conteo y después se recalcula); 422 `inv.verificacion.origen_inconsistente` si lo calculado para reservado o en tránsito resulta negativo (se revisa el origen; no se fuerza); 401; 403.

**Contrato en proceso (§5)**

No es HTTP. Lo llaman VEN, COM y TAL **dentro de la transacción del documento que los llama** (ADR-005); INV nunca abre ni cierra una transacción propia, publica sus eventos en la del llamador (regla dura 11) y no depende de ellos (regla dura 3: INV nunca consulta a COM, a VEN ni a TAL).
- **Tipos:** `OrigenDocumento { tipo, documentoId, lineaId }` y `ResultadoMovimiento { movimientoId, tipo, sentido, cantidad, costoUnitario, existenciaResultante, yaExistia }`. `tipo` de origen es un texto `modulo.entidad` que pone el llamador (por ejemplo `ven.documento_linea`, `com.recepcion_linea`, `tal.entrega_refaccion`; la lista se cierra con cada módulo, duda T8).
- **Idempotencia en proceso:** la clave natural es `(origen.tipo, documentoId, lineaId, tipo de movimiento)` (BR-INV-009). Si ya existe, devuelve el movimiento con `yaExistia: true` y no vuelve a tocar el saldo. Si el reenvío trae otro concepto, otro almacén u otra cantidad: 422 `inv.movimiento.origen_con_datos_distintos`.
- **Errores:** son excepciones de regla con el mismo `codigo` que en HTTP; el canal las traduce. La autorización de negativo se señala con una excepción `AutorizacionRequerida`, que el canal del llamador traduce a 428; la operación completa del llamador se revierte y se reenvía con `autorizacionId`.
- **Sin INV habilitado:** VEN y COM no operan existencias; TAL usa su implementación nula (SPEC-TAL-003). El contrato solo se ofrece si el módulo INV está habilitado.

| Operación | Firma (entrada → salida) | Efecto y reglas | Errores |
|---|---|---|---|
| **Consultar existencia** (`IExistencias`) | `Consultar(conceptoId, almacenId)` y `ConsultarVarios(almacenId, conceptoIds[])` → `{ conceptoId, almacenId, existencia, reservado, disponible, enTransito, costoPromedio }` | Lectura sin bloqueo; un concepto sin saldo devuelve ceros. Un concepto que no maneja existencias no se consulta (el llamador ya lo sabe por CAT). El costo es para quien el llamador autorice con `cat.costo.consultar`; INV no lo filtra | 404 `core.no_existe` (almacén) |
| **Registrar entrada** (`IMovimientosPorDocumento`) | `RegistrarEntradas(entradas[])`; cada una: `origen, tipo, conceptoId, almacenId, cantidad, costoUnitario` → `ResultadoMovimiento[]` | Una sola transacción, bloqueo de saldos en orden de identificador (§7); recalcula el costo promedio; regulariza negativos pendientes. Tipos: `entrada_compra`, `entrada_devolucion_cliente`, `entrada_devolucion_taller`, `entrada_traspaso`, `entrada_apertura` | `BR-CAT-005`; `core.datos_invalidos` (cantidad, costo); `inv.movimiento.origen_con_datos_distintos` |
| **Registrar salida** | `RegistrarSalidas(salidas[])`; cada una: `origen, tipo, conceptoId, almacenId, cantidad, autorizacionId?` → `ResultadoMovimiento[]` | Valida disponible; el costo es el promedio vigente; todo o nada. Tipos: `salida_venta`, `salida_merma`, `salida_devolucion_proveedor`, `salida_traspaso`, `salida_consumo_orden` | `BR-CAT-005`; `BR-INV-006` (sin disponible, parámetro apagado); `AutorizacionRequerida` (encendido, sin `autorizacionId`); `core.autorizacion.no_valida` |
| **Reservar** (`IReservas`) | `Reservar(origen, conceptoId, almacenId, cantidad, vigenteHasta?, admiteParcial)` → `{ reservaId, cantidadReservada, cantidadNoReservada, estado }` | `cantidad` es el **total objetivo** de la línea. Si no existe, la crea; si existe `activa`, `liberada` o `consumida`, la lleva al total (reactivando la liberada o la consumida), de modo que repetirla sea idempotente y completar una reserva parcial sea volver a llamarla (duda T10). **Consumida (K1 de SPEC-TAL-001 §F, SPEC-TAL-003 T1; precisa DEC-122 punto 1):** se trata como la liberada: con el objetivo mayor que lo consumido se reactiva y toma la diferencia; si no hay nada que tomar (con `admiteParcial`), sigue `consumida`, con pendiente cero, `cantidadReservada` igual a lo consumido y sin error; con el objetivo igual a lo consumido no cambia nada; menor, `core.datos_invalidos`. `cantidadReservada` es siempre el total de la línea, consumido incluido. Sin `admiteParcial`, si no hay disponible: 422 `BR-INV-004` y no reserva nada. Con `admiteParcial`, reserva el disponible y devuelve lo no reservado. No toca la existencia (BR-INV-004). Publica `inv.reserva.creada` al crear o reactivar | `BR-CAT-005`; `BR-INV-004`; `core.datos_invalidos` (objetivo menor que lo consumido); `inv.movimiento.origen_con_datos_distintos` (otro concepto o almacén) |
| **Reservar sin sesión** (`IReservasDesatendidas`, K3; SPEC-TAL-003 T5) | `Reservar(empresaId, sucursalId, origen, conceptoId, almacenId, cantidad)` → igual que `Reservar` | Para la tarea programada del módulo dueño del documento, que toma empresa y sucursal de sus propias filas, nunca de una petición. Siempre con `admiteParcial`, sin vigencia y sin usuario, como la tarea de reservas vencidas; por lo demás, las reglas de `Reservar`. El almacén debe ser de esa empresa y sucursal. Dentro de la transacción de quien la usa | `core.datos_invalidos` (empresa o sucursal vacías); los de `Reservar` |
| **Consumir reserva con salida** | `ConsumirReserva(origenReserva, origenMovimiento, tipo, cantidad)` → `ResultadoMovimiento` | Salida contra la reserva: el origen de la reserva es la línea de la orden y el del movimiento es la entrega (§5). Se permite una cantidad parcial; no puede exceder `pendiente`. Valida **existencia**, no disponible (lo reservado ya es de quien consume); si la existencia física no alcanza, aplica BR-INV-006. Suma `cantidadConsumida`; con `pendiente` cero, la reserva pasa a `consumida`. **El movimiento guarda la reserva (`reserva_id`, enmienda H-37, DEC-224)**: repetir el origen del movimiento con la misma reserva devuelve el movimiento ya hecho; con otra reserva (aunque sea del mismo producto, almacén y cantidad) o sin ella, `inv.movimiento.origen_con_datos_distintos` y la otra reserva no se toca. Lo más restrictivo: un movimiento anterior sin `reserva_id` tampoco coincide | `inv.reserva.no_existe`; `inv.reserva.transicion_invalida`; `inv.reserva.excede_pendiente`; `BR-INV-006` |
| **Liberar reserva** | `LiberarReserva(origenTipo, origenId, lineaId?, motivo)` → `{ liberadas }` | Sin `lineaId`, libera todas las reservas activas del documento (cotización cancelada, orden cancelada). Libera lo pendiente (BR-INV-012). Repetirla no falla: devuelve 0 liberadas | `inv.reserva.motivo_requerido` |
| **Compensar movimiento** | `Compensar(movimientoOriginalId, origenQueCompensa, tipo, cantidad?)` → `ResultadoMovimiento` | Crea el movimiento contrario con `compensa_a_id` (BR-INV-001). Sin `cantidad`, compensa el resto. Se permite compensar por partes; lo compensado acumulado no puede exceder lo original. Una entrada compensatoria se registra al costo del original; una salida compensatoria, al costo promedio vigente (duda T11). El tipo lo pone el llamador (`entrada_devolucion_cliente`, `entrada_devolucion_taller`, etc.) | `inv.movimiento.no_existe`; `inv.compensacion.excede_original`; `BR-INV-006` (si compensar una entrada deja el saldo bajo cero) |
| **Consultar movimientos de un documento** (`IMovimientosPorDocumento`) | `PorOrigen(origen)` → `ResultadoMovimiento[]` | Lectura para que VEN y TAL calculen lo cancelable o devolvible; nunca devuelve movimientos de otra sucursal | — |
| **Consultar reserva** | `ConsultarReserva(origen)` → `{ reservaId, cantidad, cantidadConsumida, pendiente, estado }` o nada | Lectura; TAL la usa para saber cuánto falta por surtir | — |
| **Consultar reservas de documentos** (`IReservas`, K2; SPEC-TAL-003 T2) | `ConsultarDeDocumentos(origenTipo, documentoIds[])` → diccionario por **línea de origen** de `{ reservaId, cantidad, cantidadConsumida, pendiente, estado }` | Lectura sin bloqueo, de la empresa y sucursal de la sesión, en cualquier estado. Un solo método para un documento, una lista que junta muchos o un tablero; consulta por lotes de 500 documentos. Una línea sin reserva no aparece; sin documentos, vacío | — |

**Origen de la reserva y del movimiento:** la reserva se identifica por la línea de la orden o del documento; el movimiento, por la unidad que lo produce (la línea de venta, la línea de recepción, la entrega del taller), como en §5.

**Permisos de INV** (los declara el módulo, como en IT-018): `inv.existencia.consultar` (empresa y sucursal), `inv.movimiento.registrar`, `inv.reserva.liberar`, `inv.negativo.autorizar` (de `permisos.md`), `inv.saldo.recalcular` (enmienda H-40; solo «Administrador de empresa»), más `core.sucursal.administrar` y `cat.costo.consultar` ya existentes. Todos con alcance de sucursal.

**Pendientes del contrato**
- **T1.** `catalogo-api.md` §4 no lista `/inv/aperturas`, `/inv/negativos`, `/inv/valuacion` ni `/inv/ubicaciones` con su permiso; se agregan al catálogo al cerrar la iteración.
- **T2.** Tipos admitidos en el movimiento manual: el diccionario no tiene un tipo de entrada manual ni de ajuste positivo (solo `salida_merma` y `ajuste_conteo`). Mientras no se resuelva, el manual admite `salida_merma` y las entradas quedan para el ajuste de SPEC-INV-002.
- **T3.** Permiso de lectura de almacenes y reservas para una terminal de venta.
- **T4.** Costo promedio a una fecha pasada: `inv_movimiento` no guarda el costo promedio resultante.
- **T5.** Apertura sin tabla propia; condición «solo a conceptos sin movimientos».
- **T6.** Columnas de `inv_negativo_pendiente` y de `inv_verificacion` (no están en el diccionario).
- **T7.** Resuelta por la enmienda H-40.
- **T8.** Catálogo de `origen.tipo`.
- **T9.** Código del parámetro de existencia negativa.
- **T10.** `Reservar` como «llevar al total objetivo» y reactivación de una reserva liberada (la llave única es por línea y no por estado).
- **T11.** Costo de las compensaciones.
- **N1 y N2.** Las de §13 (costeo y venta en negativo). **N3** almacén no vendible, **N4** motivos de movimiento, **N6** formato de la apertura; **N5** reservada para la lista de almacenes reales del cliente.

## 6. API

| Operación | Ruta | Permiso |
|---|---|---|
| Almacenes y ubicaciones | `GET`, `POST`, `PUT /inv/almacenes`, `/inv/ubicaciones` | `core.sucursal.administrar` |
| Saldos | `GET /inv/saldos?conceptoId=&almacenId=` | `inv.existencia.consultar` |
| Kardex | `GET /inv/movimientos?conceptoId=&almacenId=&desde=&hasta=` | `inv.existencia.consultar` |
| Movimiento manual | `POST /inv/movimientos` | `inv.movimiento.registrar` |
| Existencias de apertura | `POST /inv/aperturas` (archivo o líneas) | `inv.movimiento.registrar` |
| Reservas | `GET /inv/reservas?conceptoId=`; `POST /inv/reservas/{id}/liberar` | `inv.reserva.liberar` |
| Negativos pendientes | `GET /inv/negativos` | `inv.existencia.consultar` |
| Valuación | `GET /inv/valuacion?almacenId=&fecha=` | `cat.costo.consultar` |
| Última verificación y sus diferencias | `GET /inv/verificaciones/ultima` | `inv.existencia.consultar` |
| Verificar ahora | `POST /inv/verificaciones` | `inv.saldo.recalcular` |
| Recalcular saldos | `POST /inv/verificaciones/recalcular` | `inv.saldo.recalcular` |

## 7. Flujo de una salida

1. Bloquea la fila de saldo del concepto y almacén (varios conceptos: en orden de identificador).
2. Busca un movimiento con el mismo origen, línea y tipo. Si existe, lo devuelve y termina (BR-INV-009).
3. Calcula disponible. Si no alcanza: rechaza con `BR-INV-006`, o, con parámetro encendido y autorización válida, continúa y registra el negativo pendiente.
4. Inserta el movimiento con costo unitario igual al costo promedio vigente y con la existencia resultante.
5. Actualiza el saldo.
6. Publica `inv.movimiento.registrado` en la bandeja de salida.

Entrada: igual, y en el paso 4 recalcula el costo promedio: `(existencia × costo promedio + cantidad × costo de entrada) ÷ (existencia + cantidad)`. Si la existencia previa es cero o negativa, el costo promedio pasa a ser el de la entrada. Una entrada que cubre un negativo pendiente lo regulariza.

## 8. Validaciones

| Validación | Respuesta |
|---|---|
| El concepto maneja existencias | 422 `BR-CAT-005` |
| Almacén activo y de la sucursal de la sesión | 404 |
| Cantidad mayor que cero | 422 |
| Costo no negativo en entradas | 422 |
| Reserva no mayor que el disponible, salvo que admita parcial | 422 `BR-INV-004` |
| Movimiento manual con motivo del catálogo y documento propio | 422 `BR-INV-003` |

## 9. Excepciones y recuperación

| Situación | Tratamiento |
|---|---|
| Solicitud repetida | Devuelve el movimiento existente |
| Dos operaciones sobre el mismo saldo | La segunda espera el bloqueo; al obtenerlo recalcula el disponible |
| Saldo distinto de su origen | La verificación (diaria o pedida a mano) lo registra en `inv_verificacion`; la diferencia se ve en Existencias. Quien tiene `inv.saldo.recalcular` recalcula con motivo (§5.1). Queda en bitácora y publica `inv.saldo.recalculado`. Nunca se edita un movimiento ni se escribe una cantidad a mano |
| Reserva vencida | La tarea programada la libera y publica el evento |
| Restauración de respaldo | La verificación corre antes de reabrir la operación |

## 10. Seguridad

No existe operación para modificar o borrar movimientos; la cuenta de base de datos de la aplicación no tiene esos privilegios sobre `inv_movimiento`. El costo y la valuación exigen `cat.costo.consultar`. La autorización de negativo exige `inv.negativo.autorizar`.

## 11. Pruebas

| Nivel | Casos |
|---|---|
| Unitarias | Costo promedio (incluidos existencia cero y negativa); disponible; estados de la reserva |
| Integración | Idempotencia con 100 repeticiones concurrentes; última pieza con dos transacciones; reserva y consumo; liberación por vencimiento; negativo autorizado y regularización; compensación |
| Propiedad | Para cualquier secuencia aleatoria de operaciones, saldo = suma de movimientos y reservado = suma de reservas activas pendientes |
| Rendimiento | Consulta de existencia en 500 ms o menos con 2 millones de movimientos (NFR-REN-04) |
| Aceptación | AC-INV-01 a 06, 09, 11 |

## 12. Plan técnico

Rutas relativas a `src/backend/Modulos/Inventarios/`.

| Elemento | A crear |
|---|---|
| Entidades | `Almacen`, `Ubicacion`, `ProductoAlmacen`, `Movimiento` (sin métodos de cambio), `Saldo`, `Reserva`, `NegativoPendiente`; tipo `TipoMovimiento` |
| Contratos | `Inventarios.Contratos`: `IExistencias`, `IMovimientosPorDocumento`, `IReservas`; tipo `OrigenDocumento` (tipo, documento, línea) |
| Casos de uso | `RegistrarEntrada`, `RegistrarSalida`, `Reservar`, `ConsumirReserva`, `LiberarReserva`, `CompensarMovimiento`, `CargarApertura`, `VerificarSaldos`, `LiberarReservasVencidas`, `ConsultarVerificacion`, `RecalcularSaldos` |
| Acceso a datos | Repositorio de saldo con lectura bloqueante; repositorio de movimientos de solo inserción |
| Rutas (DEC-067) | grupo `Almacenes`, grupo `Saldos`, grupo `Movimientos`, grupo `Reservas`, grupo `Valuacion` |
| Tareas programadas | Verificación diaria de saldos; liberación de reservas vencidas |
| Eventos | `inv.movimiento.registrado`, `inv.reserva.creada`, `.consumida`, `.liberada`, `inv.saldo.bajo_minimo`, `inv.almacen.registrado`, `.actualizado`, `inv.ubicacion.registrada`, `.actualizada`, `inv.producto_almacen.actualizado`, `inv.saldo.recalculado` |
| Migraciones | Las ocho tablas; llaves únicas del modelo físico §4; restricciones de verificación; permisos; parámetro de negativo |
| Interfaz | Consulta de existencia; kardex; carga de apertura; lista de reservas; lista de negativos; administración de almacenes. En Existencias, «Verificación de saldos» (enmienda H-40): fecha de la última verificación, cuántos saldos revisó y cuántas diferencias halló; por diferencia, producto, almacén, valor guardado y valor según el origen. Con `inv.saldo.recalcular`: verificar ahora, marcar líneas, escribir el motivo, confirmar viendo antes y después, y recalcular. Si hay más diferencias que las mostradas, lo dice. Estado «nunca verificada», estado sin diferencias, errores en español con enlace al conteo que estorba. Todo operable con teclado |
| Pruebas | Las de la sección 11 |

Orden: 1) almacenes; 2) movimiento y saldo con bloqueo; 3) idempotencia; 4) costo; 5) contrato para otros módulos; 6) reservas; 7) apertura; 8) kardex y valuación; 9) verificación; 10) negativo.

## 13. Preguntas abiertas

1. Método de costeo: se especifica promedio ponderado (DEC-045); confirmar.
2. Venta en negativo: parámetro apagado (DEC-044); confirmar.
3. ¿Un almacén "no vendible" para dañados y devoluciones? La especificación lo prevé como tipo de almacén.

## 14. Aprobación

| Aprobador | Fecha | Decisión |
|---|---|---|
| Dueño del producto | 2026-12-02 | Aprobada (DEC-127) |

## Dudas para la aprobación (2026-12-01)

**Técnicas, de INV-001 e INV-002:** resueltas por el coordinador en DEC-122 y SC-013.

**De negocio, para Ortega,** con la recomendación del coordinador:
1. Lo que no se contó en un conteo: no se ajusta ni se toma como cero.
2. Faltantes o daños en un traspaso: se registran como merma, con autorización.
3. Almacenes que tiene el cliente: dato del cliente. Si solo hay uno, los traspasos esperan.
4. Almacén «no vendible» para dañados y devoluciones: sí, como tipo de almacén.
5. Existencia inicial: plantilla propia, como la del catálogo (DEC-116), con cantidad y costo.
6. Días sin venta para considerar un producto «sin movimiento»: dato del negocio.
7. Datos que no se inventan: topes de ajuste por rol y tolerancia de conteo, motivos de merma y ajuste, mínimos y máximos.

El promedio ponderado y la venta en negativo apagada ya están confirmados (DEC-044, DEC-045 y DEC-058).

**Resueltas (DEC-127, Ortega, 2026-12-02):** las recomendaciones de las reglas de negocio quedan aceptadas. Los datos que debe dar el cliente siguen pendientes y se programan como parámetros, sin valores inventados.
**Precisión de costo (SC-013):** el costo promedio vive en `inv_costo`, una fila por sucursal y concepto, y no en `inv_saldo`. El promedio se calcula con la existencia de **todos los almacenes de la sucursal**. Los costos unitarios se guardan y viajan con 4 decimales (`modelo-fisico.md` §2); los importes, con 2. La entrada de un traspaso usa el costo de su salida. Orden de bloqueo: primero `inv_costo` y después `inv_saldo`, siempre por identificador.

## Precisiones del contrato (DEC-129, 2026-12-02)

Salen de construir las pantallas (IT-030). **Prevalecen sobre §5.1** de INV-001 e INV-002 donde difieran.

1. **Cuerpos.** Almacén: `POST { clave, nombre, tipo }`. Ubicación: `POST { almacenId, padreId?, nivel, clave, nombre }` y `PUT { nombre?, activo?, version }`. La clave no se edita.
2. **Código y nombre del producto** (`codigo`, `nombre`) viajan en reservas, negativos, productos-almacén, resurtido, sin movimiento y líneas de ajuste, en la misma consulta.
3. **Personas:** siempre `{ id, nombre }` (`abiertoPor`, `solicitadoPor`, `autorizadoPor`, `contadoPor[]` y las demás).
4. **Conteo:** `GET /inv/conteos/{id}?q&pagina&tamano` agrega `pagina`, `tamano` y `totalLineas`. `q` busca por código, código de barras o nombre dentro del conteo, sin pedir `cat.producto.consultar`.
5. **Existencia inicial:**
   - `GET /inv/aperturas/plantilla` da un CSV con BOM: `codigo,cantidad,costo_unitario`.
   - Aplicar exige la `huella` de la simulación, como en CAT: 422 `inv.apertura.simulacion_requerida` y `inv.apertura.simulacion_obsoleta`.
   - Acepta UTF-8 y Windows-1252, con 5,000 filas por archivo como máximo.
6. **Motivos:** leer `GET /core/catalogos/motivos` solo pide sesión. Crear y editar siguen con `core.parametro.editar`.
7. **Traspaso:** enviar pide `inv.traspaso.solicitar`; rechazar, `inv.traspaso.autorizar`; cerrar, `inv.traspaso.recibir`. Cada `recibir` es **incremental**.
8. **Datos extra de un error** (`disponible`, `conteoId`) van al nivel del error, no dentro de `detalle`.
9. **Movimiento manual:** admite `entrada_ajuste`, `salida_ajuste` y `salida_merma`.
   - **No es un atajo del ajuste.** Quien no tenga `inv.ajuste.autorizar` con límite suficiente recibe 428 con `accion: "inv.ajuste.autorizar"`.
   - La autorización se liga a tipo, producto, almacén, cantidad y, en entradas, al costo (BR-CORE-004, BR-INV-005).
10. **Lector en el conteo:** cada lectura suma una pieza en la pantalla; escribir una cantidad la reemplaza. Al servidor viaja el total, que reemplaza lo anterior. *Aplicada con la autorización de DEC-128; la puede cambiar Ortega.*

## Enmienda aprobada: corrección de recepción que respeta reservas (DEC-195, SC-019, 2026-12-04)

**Aprobada** por el dueño del producto. Prevalece sobre el texto anterior de esta especificación donde difiera.

### El hueco

Corregir una recepción hacia menos (`POST /com/recepciones/{id}/corregir`) compensa la entrada original con una salida (`IMovimientosPorDocumento.Compensar`). INV valida la **existencia** y no el **disponible** (`ValidaExistencia = true` en `Inventarios.Aplicacion/ContratosEnProceso.cs`, `CompensarAsync`). Ejemplo con números de prueba: existencia 10, reservado 8 para clientes, se corrigen 5 piezas que nunca llegaron. Pasa, deja existencia 5 y reservado 8: disponible −3. Las reservas siguen `activa` sin piezas que las respalden, y nadie se entera hasta que se intenta surtir (y ahí BR-INV-006 pide un negativo).

Hoy solo COM usa una **salida compensatoria** (`Compras.Aplicacion/Correcciones.cs`); VEN y TAL compensan salidas con entradas, que no afectan reservas. La devolución a proveedor ya valida el disponible (SPEC-COM-001 l. 100).

### Regla

**R26-1.** Una compensación que es **salida** no puede dejar la existencia del concepto en el almacén por debajo de lo reservado (BR-INV-004: la reserva aparta existencia). Se mide con el saldo ya bloqueado (`inv_saldo FOR UPDATE`, orden de SPEC-INV-001 §7), así que dos operaciones a la vez no la burlan.

**R26-2.** Si la dejaría por debajo, INV responde `inv.compensacion.afecta_reservas` con, al nivel del error, `existencia`, `reservado`, `disponible`, `faltante` (lo que falta para no tocar reservas) y `reservas: [ { reservaId, origen: { tipo, id, lineaId }, pendiente } ]` (hasta 20, de la más reciente a la más antigua). No escribe nada.

**R26-3.** COM lo traduce a 422 `com.recepcion.correccion_afecta_reservas` con los mismos datos, igual que hoy traduce `BR-INV-006` a `com.recepcion.correccion_sin_existencia`. La corrección completa no se guarda (todo o nada).

**R26-4. Cómo se sigue:** la persona libera o reduce primero las reservas afectadas con la ruta que ya existe, `POST /inv/reservas/{id}/liberar` (permiso `inv.reserva.liberar`, motivo obligatorio, bitácora y evento `inv.reserva.liberada` para que VEN o TAL reaccionen), y después corrige. Esa liberación **es** la autorización registrada que pedía la recomendación de la pregunta 26: con permiso, motivo, usuario y evento, sin agregar otro tipo de autorización a una corrección que ya exige `com.recepcion.autorizar`.

**R26-5.** No cambia: lo que deja la existencia bajo cero sigue siendo `BR-INV-006` sin autorización en una corrección (SPEC-COM-001 l. 96). El costo de la salida compensatoria sigue al promedio vigente (DEC-122 punto 5).

### Contrato afectado

- `Inventarios.Contratos.IMovimientosPorDocumento.Compensar`: misma firma; nuevo error posible `inv.compensacion.afecta_reservas` solo cuando compensa una entrada.
- `catalogo-api.md`: códigos `inv.compensacion.afecta_reservas` y `com.recepcion.correccion_afecta_reservas`.
- Sin migración y sin evento nuevo.

### Casos de prueba

| # | Caso | Resultado esperado |
|---|---|---|
| 26-1 | Existencia 10, reservado 8; corregir 5 | 422 `com.recepcion.correccion_afecta_reservas`, `faltante` 3 y las reservas; nada escrito (ni recepción correctiva, ni movimiento, ni bitácora, ni evento) |
| 26-2 | Igual, corregir 2 | Pasa; disponible 0 |
| 26-3 | Liberar una reserva de 3 y corregir 5 | Pasa; `inv.reserva.liberada` y luego `com.recepcion.corregida` |
| 26-4 | Parte ya vendida: existencia 3, reservado 0; corregir 5 | Sigue `com.recepcion.correccion_sin_existencia` (sin cambio) |
| 26-5 | Corrección y una reserva nueva del mismo producto a la vez | Se serializan por el saldo; nunca disponible negativo sin que una de las dos falle |
| 26-6 | Corrección de piezas dañadas en almacén no vendible con reserva | Misma regla |
| 26-7 | Devolución y cancelación de una venta (compensación de salidas) | Sin cambio (regresión) |

**Mutaciones que deben morir:** comparar contra existencia en lugar de existencia − reservado; leer el saldo sin bloqueo; aplicar la regla a compensaciones que son entradas.

La traducción en COM (R26-3) falta anotarla en SPEC-COM-001, y los códigos en `catalogo-api.md`.

## Enmienda aprobada: no se desactiva un almacén con negativos pendientes (C-03, DEC-213, 2026-12-04)

Un almacén con existencia en cero puede conservar un negativo sin regularizar (BR-INV-006). Desactivado, ese negativo impide deshabilitar el módulo y solo se resuelve reactivándolo.

- **R-C03-1.** `PUT /inv/almacenes/{id}` con `activo: false` responde 422 `inv.almacen.con_negativos_pendientes` si el almacén tiene algún negativo `pendiente`, de la empresa y la sucursal de la sesión. No escribe nada. Se revisa después de `inv.almacen.con_existencia`, con la fila del almacén bloqueada.
- **R-C03-2.** El mensaje dice cuáles faltan: código, nombre y cantidad sin regularizar (hasta 10 artículos y «y N más»). Al nivel del error van `total` (artículos) y `negativos: [ { conceptoId, codigo, nombre, pendiente } ]` (hasta 20, por código). Sin costos.
- **R-C03-3.** Se resuelve como siempre: una entrada regulariza el negativo; después se deja la existencia en cero y se desactiva.
