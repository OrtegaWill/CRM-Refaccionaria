# Reservas en una corrección de recepción y conteos pendientes — precisión propuesta de SPEC-INV

| | |
|---|---|
| Estado | **Aprobado** el 2026-12-04 (DEC-195) e incorporado como enmienda a SPEC-INV-001 y SPEC-INV-002 (SC-019); vale la enmienda |
| Módulos | INV (y COM solo para traducir un error) |
| Base | Preguntas 26 y 27 de `docs/huecos-pos-2026-12-03.md`; SPEC-INV-001 §5.1 (Compensar, reservas, BR-INV-004 y 006); SPEC-INV-002 §5.1 (conteos) y §7; SPEC-COM-001 §5.1 (corrección de recepción, l. 96); DEC-122 punto 5, DEC-127 punto 1, DEC-129 |
| Fecha | 2026-12-04 |

Dos precisiones independientes; se pueden aprobar por separado. (P*n*) remite a §5. Ningún tope, tolerancia ni motivo del negocio se fija aquí.

## 1. Pregunta 26 — una corrección de recepción a la baja se lleva piezas reservadas

### 1.1 El hueco

Corregir una recepción hacia menos (`POST /com/recepciones/{id}/corregir`) compensa la entrada original con una salida (`IMovimientosPorDocumento.Compensar`). INV valida la **existencia** y no el **disponible** (`ValidaExistencia = true` en `Inventarios.Aplicacion/ContratosEnProceso.cs`, `CompensarAsync`). Ejemplo con números de prueba: existencia 10, reservado 8 para clientes, se corrigen 5 piezas que nunca llegaron. Pasa, deja existencia 5 y reservado 8: disponible −3. Las reservas siguen `activa` sin piezas que las respalden, y nadie se entera hasta que se intenta surtir (y ahí BR-INV-006 pide un negativo).

Hoy solo COM usa una **salida compensatoria** (`Compras.Aplicacion/Correcciones.cs`); VEN y TAL compensan salidas con entradas, que no afectan reservas. La devolución a proveedor ya valida el disponible (SPEC-COM-001 l. 100).

### 1.2 Regla propuesta

**R26-1.** Una compensación que es **salida** no puede dejar la existencia del concepto en el almacén por debajo de lo reservado (BR-INV-004: la reserva aparta existencia). Se mide con el saldo ya bloqueado (`inv_saldo FOR UPDATE`, orden de SPEC-INV-001 §7), así que dos operaciones a la vez no la burlan.

**R26-2.** Si la dejaría por debajo, INV responde `inv.compensacion.afecta_reservas` con, al nivel del error, `existencia`, `reservado`, `disponible`, `faltante` (lo que falta para no tocar reservas) y `reservas: [ { reservaId, origen: { tipo, id, lineaId }, pendiente } ]` (hasta 20, de la más reciente a la más antigua). No escribe nada.

**R26-3.** COM lo traduce a 422 `com.recepcion.correccion_afecta_reservas` con los mismos datos, igual que hoy traduce `BR-INV-006` a `com.recepcion.correccion_sin_existencia`. La corrección completa no se guarda (todo o nada).

**R26-4. Cómo se sigue** (P1): la persona libera o reduce primero las reservas afectadas con la ruta que ya existe, `POST /inv/reservas/{id}/liberar` (permiso `inv.reserva.liberar`, motivo obligatorio, bitácora y evento `inv.reserva.liberada` para que VEN o TAL reaccionen), y después corrige. Esa liberación **es** la autorización registrada que pedía la recomendación de la pregunta 26: con permiso, motivo, usuario y evento, sin agregar otro tipo de autorización a una corrección que ya exige `com.recepcion.autorizar`.

- *Alternativa (si el dueño prefiere no liberar):* un 428 propio, `accion: "inv.reserva.afectar"`, permiso nuevo del mismo nombre, `valorSolicitado` = `faltante`, `unidad: "cantidad"`, `limiteUsuario: 0`; las reservas quedan activas y sin respaldo, y `GET /inv/existencias` y `/inv/reservas` muestran `reservadoSinRespaldo = max(0, reservado − existencia)`. Cuesta más: una segunda autorización en el cuerpo de la corrección (`autorizacionReservasId`, porque DEC-137 liga una por tipo de excepción), un parámetro opcional en `Compensar` y un dato derivado nuevo. No se recomienda.

**R26-5.** No cambia: lo que deja la existencia bajo cero sigue siendo `BR-INV-006` sin autorización en una corrección (SPEC-COM-001 l. 96). El costo de la salida compensatoria sigue al promedio vigente (DEC-122 punto 5).

### 1.3 Contrato afectado

- `Inventarios.Contratos.IMovimientosPorDocumento.Compensar`: misma firma; nuevo error posible `inv.compensacion.afecta_reservas` solo cuando compensa una entrada.
- `catalogo-api.md`: códigos `inv.compensacion.afecta_reservas` y `com.recepcion.correccion_afecta_reservas`.
- Sin migración y sin evento nuevo.

### 1.4 Casos de prueba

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

## 2. Pregunta 27 — dos conteos cerrados del mismo producto aplican la diferencia dos veces

### 2.1 El hueco

La regla «un producto no puede estar en dos conteos **abiertos** del mismo almacén» (SPEC-INV-002 §7, `inv.conteo.producto_en_otro_conteo`) solo mira `abierto` (`Inventarios.Aplicacion/Conteos.cs`, al abrir y al agregar un producto no esperado en la captura). Secuencia: el conteo A se cierra con diferencia −3 y queda esperando autorización; se abre B del mismo producto (A ya no está abierto), su foto todavía no tiene el ajuste de A y también cierra en −3. Se autorizan los dos: −6 por una sola falta.

### 2.2 Reglas propuestas

**R27-1 (al abrir y al agregar en la captura).** `inv.conteo.producto_en_otro_conteo` cuenta también los conteos `cerrado` (cerrados y sin autorizar ni cancelar) del mismo almacén y producto. El error trae `conteoId` y su `estado` al nivel del error, para que la pantalla diga «autorice o cancele el conteo F primero». Al agregar un producto en la captura se toma el mismo bloqueo del almacén que al abrir (`inv_almacen FOR UPDATE`), para que la regla no dependa de la suerte.

**R27-2 (al autorizar, red de seguridad).** Antes de generar el ajuste, por cada línea a autorizar: si existe un movimiento `ajuste_conteo` del mismo producto y almacén, **de otro conteo**, registrado después de la apertura de este, responde 422 `inv.conteo.ajuste_posterior` con `lineas: [ { lineaId, conceptoId, codigo, conteoId, folio } ]` y no autoriza nada. La persona puede autorizar las demás con `lineaIds` (las excluidas se descartan sin ajuste, como hoy) o cancelar y volver a contar. Autorizar toma el bloqueo del almacén, de modo que dos autorizaciones del mismo almacén no se cruzan. Esto cubre los conteos que ya estén así en la base antes del cambio.

**R27-3.** No se agrega la regla «no cerrar si hay otro cerrado» que proponía la pregunta 27 (P2): con R27-1 ese estado ya no puede nacer, y para los anteriores al cambio R27-2 detiene el daño en el único paso que mueve inventario, sin desperdiciar un conteo que ya se hizo.

**R27-4.** No cambia: lo no contado no se ajusta (DEC-127 punto 1); `diferencia = contado − (foto + movimientos durante)`; movimientos de venta o compra entre el cierre y la autorización no afectan la diferencia (es un delta).

### 2.3 Contrato afectado

- `POST /inv/conteos` y `POST /inv/conteos/{id}/capturar`: `inv.conteo.producto_en_otro_conteo` también por conteos `cerrado`; se agrega `estado` al error.
- `POST /inv/conteos/{id}/autorizar`: nuevo 422 `inv.conteo.ajuste_posterior`.
- Sin migración (los índices `ix_inv_conteo_almacen_id_estado` e `inv_movimiento` por origen bastan; confirmar con volumen). Sin evento nuevo.

### 2.4 Casos de prueba

| # | Caso | Resultado esperado |
|---|---|---|
| 27-1 | A cerrado sin autorizar; abrir B con el mismo producto | 422 `producto_en_otro_conteo` con `conteoId` de A y `estado: "cerrado"` |
| 27-2 | A cerrado; capturar en B (abierto con otros productos) un producto no esperado que está en A | Mismo 422 |
| 27-3 | A autorizado o cancelado; abrir B | Pasa; la foto de B ya trae el ajuste de A |
| 27-4 | Datos previos: A y B cerrados del mismo producto (insertados por la prueba); autorizar A y luego B | A pasa; B 422 `ajuste_posterior` en esa línea; B con `lineaIds` sin ella pasa y solo ajusta las demás |
| 27-5 | Autorizar A y B a la vez (datos previos) | Uno pasa; el otro recibe `ajuste_posterior`; la existencia cambia una sola vez |
| 27-6 | Conteo con ventas entre el cierre y la autorización | Diferencia igual a la del cierre (regresión) |
| 27-7 | Dos almacenes distintos con el mismo producto | Independientes |

**Mutaciones que deben morir:** quitar `cerrado` de la consulta de R27-1; comparar el `ajuste_conteo` posterior sin excluir el del propio conteo; omitir el bloqueo del almacén al autorizar.

## 3. Fichas de iteración propuestas

Número y programador los asigna el coordinador. Ambas **complejas** (inventario y concurrencia, DEC-104). Son disjuntas entre sí salvo `ErroresInventarios.cs`: si van en paralelo, ese archivo es de una sola y la otra pide ampliación; recomendado, **una sola iteración** con las dos.

### Ficha INV-RC-1 — Corrección de recepción que respeta reservas (pregunta 26)

- **Archivos a modificar:** `src/backend/Modulos/Inventarios/Inventarios.Aplicacion/ContratosEnProceso.cs` (`CompensarAsync`: validar disponible en la salida compensatoria y armar el error con reservas), `Inventarios.Dominio/ErroresInventarios.cs`; `src/backend/Modulos/Compras/Compras.Aplicacion/Correcciones.cs` (traducción), `Compras.Dominio/ErroresCompras.cs`; `src/frontend/aplicacion/src/app/compras/correccion-formulario.ts` (mensaje con las reservas y enlace a «Reservas») y `correccion-devolucion.spec.ts`.
- **Archivos a crear:** `src/backend/Pruebas/Integracion/Inventarios/CompensacionConReservasPruebas.cs`, `src/backend/Pruebas/Integracion/Compras/CorreccionConReservasPruebas.cs`.
- **Documentación (al cierre):** precisión al final de SPEC-INV-001 y SPEC-COM-001; `catalogo-api.md` (códigos).
- **Pruebas:** 26-1 a 26-7; integración filtrada a `Inventarios` y `Compras`.

### Ficha INV-RC-2 — Conteos pendientes (pregunta 27)

- **Archivos a modificar:** `src/backend/Modulos/Inventarios/Inventarios.Aplicacion/Conteos.cs` (apertura, captura y autorización), `Inventarios.Dominio/ErroresInventarios.cs`; `src/frontend/aplicacion/src/app/inventarios/conteo-nuevo.ts`, `conteo-detalle.ts` y `conteos.spec.ts` (mensajes y exclusión de líneas).
- **Archivos a crear:** `src/backend/Pruebas/Integracion/Inventarios/ConteosPendientesPruebas.cs` (no se toca `ConteosPruebas.cs`).
- **Documentación (al cierre):** precisión al final de SPEC-INV-002; `catalogo-api.md`.
- **Pruebas:** 27-1 a 27-7.

**Espera (las dos):** IT-142 tiene reservado `Modulos/Inventarios` y `Compras`. Se lanzan cuando se integre.

## 4. Lo que habría que actualizar si se aprueba

Precisiones al final de SPEC-INV-001 (Compensar), SPEC-INV-002 (§5.1 conteos y §7) y SPEC-COM-001 (corrección); `catalogo-api.md` (tres códigos); `docs/huecos-pos-2026-12-03.md` preguntas 26 y 27 como resueltas; registro de decisiones.

## 5. Preguntas para el dueño

| # | Pregunta | Recomendación |
|---|---|---|
| P1 | Si corregir una recepción deja reservas sin piezas, ¿se libera primero la reserva o se autoriza dejarla sin respaldo? | Liberar primero (R26-4): las piezas no existen, la reserva no se puede cumplir y el cliente o la orden se enteran por el evento. La liberación ya tiene permiso, motivo y bitácora |
| P2 | ¿Se impide abrir un segundo conteo del producto mientras otro espera autorización, o solo cerrarlo? | Impedir abrirlo (R27-1) y revisar al autorizar (R27-2): evita contar en balde y cubre lo ya existente |
| P3 (decidida, DEC-196: no bloquea) | ¿Un ajuste manual (merma o ajuste) hecho entre el cierre y la autorización de un conteo del mismo producto también puede duplicar la falta? | Sí puede, pero también puede ser una merma real distinta. Recomendación: no bloquear ni cambiar nada ahora (fuera de las fichas); si se quiere, un aviso posterior en la pantalla de autorización con los ajustes hechos después del cierre |
