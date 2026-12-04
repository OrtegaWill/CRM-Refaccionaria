# Marca de copia en el comprobante de reembolso (borrador, IT-179)

Propuesta para el coordinador. Nada aprobado ni programado; sin compilar ni correr pruebas.
Origen: acta POS C7 (`docs/aceptacion/OLA-POS-2026-12-04.md`), `docs/iteraciones/IT-102.md`, pendiente 3 de `docs/plan-pos-2026-12-04.md`, SPEC-POS-001 §14 («Pendiente»).

Rutas abreviadas: `Caja/` = `refaccionarias-platform/src/backend/Modulos/Caja/`; `ventas/` = `refaccionarias-platform/src/frontend/aplicacion/src/app/ventas/`; `nucleo/` = `refaccionarias-platform/src/frontend/bibliotecas/nucleo/`.

## 1. Comportamiento actual (verificado leyendo el código)

| Hecho | Dónde |
|---|---|
| El comprobante trae todos los pagos negativos del documento o anticipo, sin filtrar por operación (`ORDER BY creado_en, id`) | `Caja/Caja.Aplicacion/Comprobantes.cs:79-89` |
| Cada renglón de `reembolsos` usa el mismo DTO que un pago: no lleva identificador, fecha ni operación | `Comprobantes.cs:10`, `:88` |
| La única marca es `esCopia`, del comprobante entero, tomada de `?copia=`; solo con `copia=true` hay bitácora | `Comprobantes.cs:106-110`, `:115`; `Caja/Caja.Api/RutasDeCobros.cs:102-109` |
| La pantalla pone `*** COPIA ***` solo en el encabezado e imprime todos los reembolsos bajo «Reembolsos en caja» | `ventas/impresion.ts:51`, `:119-132` |
| La primera impresión de una operación pide `copia=false` | `ventas/devolucion-panel.ts:429-433`, `cancelacion-panel.ts:230-234`, `documentos.ts:281-285`, `anticipo-detalle.ts:302-314` |
| «Ver el reembolso anterior» solo recuerda `documentoId` y si ya se abrió | `ventas/reembolsos-por-ver.ts:11-15`, `:49`; lo llaman `operacion-de-dinero.ts:49`, `devolucion-panel.ts:859`, `cancelacion-panel.ts:446` |
| `pos_pago` no guarda `operacionId` (solo va en bitácora y en la petición). Los renglones de una operación comparten `turno_id` y `creado_en` | `database/migrations/pos/0001_cajas_turnos_movimientos_cortes_pagos.sql` (`pos_pago`); `Caja/Caja.Aplicacion/Reembolsos.cs:200`, `:206-210` |
| Una cancelación se rechaza si el documento ya tiene un reembolso; la repetición se da en devoluciones parciales de venta o de anticipo | `Reembolsos.cs:83-93` |
| La especificación solo dice que `copia=true` marca el comprobante entero; no dice nada de reembolsos previos | SPEC-POS-001 §5.1 (líneas 149-151), §6 paso 6 (220), §14 (298); FR-POS-005 «reimprimir con marca de copia» |

Resultado: tras la segunda devolución, el ticket pedido con `copia=false` muestra el dinero de la primera y el de la segunda como si ambos se entregaran ahora. Sirve de doble comprobante de un mismo egreso.

## 2. Opciones

| | A. La terminal dice qué pagos son de la operación (recomendada) | B. `operacionId` guardado en el pago |
|---|---|---|
| Petición | `?reembolso={pagoId}` repetido | `?operacionId={id}` |
| Migración | No | Sí: `pos/0007`, columna nula en `pos_pago` y su escritura en `Reembolsar` |
| Datos anteriores | Funciona con cualquiera si se conocen los `pagoId` | Quedan sin operación; sin relleno posible desde POS sin leer la bitácora de CORE |
| Pantalla | Debe llevar `pagoId[]` (ya los tiene en diario, recuperadas y envío) | Solo `operacionId` (también habría que llevarlo a `ReembolsosPorVer`) |
| Costo | S-M | M, y ocupa la reserva de migraciones |

Descartado: que el servidor deduzca «la última» operación (una consulta o reimpresión de una anterior saldría mal) o que registre qué se imprimió (un `GET` no sabe si salió papel).

## 3. Recomendada: A. Contrato exacto

Adición propuesta a SPEC-POS-001 §5.1, bloque «Comprobante» (vale igual para el de anticipo):

> **Reembolsos de una operación.** `GET /pos/comprobantes/{documentoId}?copia=&formato=&reembolso={pagoId}[&reembolso={pagoId}...]`; `pos.cobro.registrar`. `reembolso` es opcional, de 1 a 20 valores: los `pagoId` de los reembolsos de **una** operación.
> - Con el parámetro, **cada** elemento de `reembolsos` trae además `deEstaOperacion` (lógico): `true` en los pedidos, `false` en los demás. La lista sigue completa y en el mismo orden. Los otros campos no cambian.
> - Sin el parámetro, la respuesta es la de hoy: `deEstaOperacion` se omite. `pagos` nunca lo lleva.
> - Un valor que no es UUID: 400 `core.peticion_mal_formada`. Más de 20, repetidos, un id que no sea un pago negativo de ese documento o anticipo en la empresa y sucursal de la sesión, o ids que no compartan turno y momento de registro (dos operaciones mezcladas): 422 `core.datos_invalidos`, `detalle: [ { campo: "reembolso", mensaje } ]`. No se distingue «no existe» de «es de otra sucursal».
> - Un documento inexistente o ajeno sigue siendo 404 `core.no_existe`, antes de mirar `reembolso`.
> - Un 422 no deja bitácora. Con `copia=true` válido, `pos.comprobante.reimpreso` es la de hoy (no se agregan campos).
> - **Impresión:** con `deEstaOperacion` presente, la plantilla imprime primero, bajo «Reembolsos de esta operación», los `true`; después, si hay, bajo la línea `*** COPIA ***` y el título «Otros reembolsos (COPIA)», los `false`, cada descripción en su renglón como hoy. Vale con `copia=false` y con `copia=true`; en este caso además va la marca del encabezado. Sin el campo, la plantilla no cambia. La pantalla no suma importes.
> - La primera impresión de una operación y toda reimpresión que conozca sus `pagoId` mandan `reembolso`. La reimpresión que no los conoce no lo manda y va con `copia=true`.

Servidor: en `Comprobantes.cs` la consulta de la línea 81 agrega `id, turno_id, creado_en`; `ObtenerAsync` recibe la lista; `PagoDeComprobanteDto` gana `bool? DeEstaOperacion = null` con `JsonIgnore(WhenWritingNull)`. La ruta lee los valores repetidos de la consulta.

Pantalla: `PosServicio.comprobante` y `abrirComprobante` aceptan `reembolsoPagoIds?`; los paneles pasan los de la operación (envío o recuperada); `ReembolsosPorVer.recordar(documentoId, pagoIds)` los guarda en memoria (solo identificadores, nada nuevo en el navegador; IT-012). Si hay una operación nueva del mismo documento, se queda la última. En `anticipo-detalle`, «Reimprimir comprobante de reembolso» de algo anterior queda sin parámetro y con `copia=true`.

Límite aceptado: el servidor no sabe cuál es la operación «nueva»; confía en la terminal, igual que hoy confía en `copia=false`. La guarda de mismo turno y momento solo impide mezclar operaciones.

## 4. Migración

**No** con la opción A. La B exige `pos/0007`.

## 5. Archivos a reservar (una iteración; compleja, DEC-104: dinero y contrato)

- SPEC-POS-001 (§5.1 y la línea de «Pendiente» de §14) y matriz `09-testing/matriz-trazabilidad.md`.
- `Caja/Caja.Aplicacion/Comprobantes.cs`, `Caja/Caja.Api/RutasDeCobros.cs`, `Caja/LEEME.md`.
- `src/backend/Pruebas/Integracion/Caja/ReembolsosPruebas.cs` y `AnticipoPorCajaPruebas.cs`.
- `nucleo/pos/pos.tipos.ts`, `pos.servicio.ts`, `pos.servicio.spec.ts`.
- `ventas/comprobante.ts`, `impresion.ts`, `reembolsos-por-ver.ts`, `operacion-de-dinero.ts`, `devolucion-panel.ts`, `cancelacion-panel.ts`, `documentos.ts`, `anticipo-detalle.ts`.
- `ventas/comprobante.spec.ts`, `devolucion-panel.spec.ts`, `cancelacion-panel.spec.ts`, `documentos.spec.ts`, `anticipo-comprobante.spec.ts`, `anticipos-en-paneles.spec.ts`.

Sin cambios en arranque, rutas de Angular, contratos entre módulos ni dependencias. El coordinador debe cruzar la lista con las reservas vigentes de `docs/estado.md` antes de lanzarla. Si no se quiere partir entre dos programadores, un solo programador: primero servidor, luego pantalla.

## 6. Pruebas (identificador propuesto: CP-POS-57, o el siguiente libre)

Integración (el reloj de prueba debe avanzar entre operaciones):
1. Dos devoluciones parciales; con los ids de la segunda, solo ellos vienen `true` y la primera `false`; con los de la primera, al revés.
2. Operación con dos formas de pago: sus dos renglones `true`.
3. Sin `reembolso`: ningún renglón trae `deEstaOperacion` (comprobar el JSON crudo, con literales propios, L4).
4. 422: pago positivo; reembolso de otro documento; de otra sucursal; mezcla de dos operaciones; repetido; 21 valores. 400: valor que no es UUID.
5. `copia=false` con `reembolso` no deja bitácora; `copia=true` deja una; un 422 con `copia=true`, ninguna.
6. Anticipo con dos devoluciones: igual que 1.

Pantalla:
7. Texto en 58 y 80 mm: lo de la operación antes de la marca, lo demás después; sin `false` no hay bloque de copia; sin el campo, texto idéntico al actual; ningún renglón pasa de 32 o 48 columnas.
8. Cada punto de impresión (devolución, cancelación, recuperada en documentos y anticipo, «Ver el reembolso anterior») pide exactamente los `pagoId` de su operación; la reimpresión antigua del anticipo no manda ninguno y va con `copia=true`.
9. El servicio manda `reembolso` repetido, y no lo manda con lista vacía o ausente.

## 7. Mutaciones que deben morir (DEC-110: dinero y contrato)

- M1: marcar todos los reembolsos `deEstaOperacion: true`.
- M2: devolver solo los pedidos (se pierde el resto de la lista).
- M3: quitar el filtro de importe negativo, de documento o de sucursal al validar los ids.
- M4: quitar la guarda de mismo turno y momento.
- M5: en la plantilla, imprimir los `false` sin la línea `*** COPIA ***`.
- M6: en un panel, dejar de pasar los `pagoId` al abrir el comprobante.
- M7: emitir `deEstaOperacion` cuando no se pidió `reembolso`.

## 8. Por decidir (coordinador)

- Aprobar la precisión de §5.1 (la clasificó él: «precisión del coordinador»).
- Mostrar los anteriores marcados (propuesto) u omitirlos del papel. Se propone mostrarlos: no se pierde información y no pueden pasar por entrega nueva.
