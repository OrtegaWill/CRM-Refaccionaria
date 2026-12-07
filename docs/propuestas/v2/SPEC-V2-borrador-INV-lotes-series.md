# SPEC-INV-0xx — Lotes y números de serie

| | |
|---|---|
| Módulo | INV (control); CAT (marca del producto); COM y VEN pasan el dato por contrato |
| Entrega | V2 |
| Estado | **Borrador, pospuesta** (DEC-243: DV2-19 = B, se pospone hasta que un cliente lo pida; SC-035). No se traslada al expediente ni se programa; DV2-20 a DV2-23 quedan sin efecto. Texto original: **Borrador — no rige nada** (2026-12-06). Número por asignar. **FR-INV-018 está PROPUESTO** y sin evidencia de necesidad en el primer escenario: antes de aprobar, confirmar que se construye (DV2-19) |
| Depende de | SPEC-INV-001, SPEC-INV-002, SPEC-CAT-001, SPEC-COM-001, SPEC-VEN-001, SPEC-VEN-003 |
| Decisiones | ADR-006 (libro de movimientos), BR-INV-001 a 009; supuestos: DV2-19 a DV2-23 |

## 1. Objetivo

Saber qué lote o qué número de serie entró, dónde está y a quién se vendió, en los productos que lo requieran, sin cambiar cómo se calcula la existencia.

## 2. Alcance

Incluye: marca por producto (`ninguno`, `lote`, `serie`); captura en recepción de compra, ajuste de entrada y conteo; captura en la salida por venta y en devolución; saldo por lote; estado por serie; consulta de trazabilidad.

No incluye: caducidades y alertas (DV2-21); garantías por serie (TAL, V1 o posterior); etiquetas impresas; costo por lote (el costo sigue promedio por sucursal, BR-INV-008).

## 3. Requisitos, reglas e historias

| Tipo | Identificadores |
|---|---|
| Requisitos | FR-INV-018 |
| Reglas | BR-INV-001 a 009; propuestas RP-INV-L1 a L4 (§7) |
| Historias | US-INV-030 dividida en 030a (lotes) y 030b (series), propuestas |
| Criterios | AC-V2-14 a 20 (propuestos) |

## 4. Entidades y modelo de datos

| Tabla | Contenido (además de id, empresa, sucursal, creado_por, creado_en) |
|---|---|
| `cat_producto_detalle` (existe) | `control_trazabilidad` (`ninguno`, `lote`, `serie`), por omisión `ninguno` |
| `inv_lote` | `producto_id`, `clave`, `caducidad` (nula; DV2-21); único (empresa, producto, clave) |
| `inv_serie` | `producto_id`, `numero`, `estado` (`enAlmacen`, `vendida`, `devuelta`, `baja`), `almacen_id`; único (empresa, producto, numero) (DV2-22) |
| `inv_movimiento_detalle` | Solo inserción: `movimiento_id`, `lote_id` o `serie_id`, `cantidad` (1 en serie); la suma por movimiento = cantidad del movimiento |
| `inv_saldo_lote` | Derivado: `almacen_id`, `lote_id`, `existencia`; se actualiza en la misma transacción que el movimiento |

El saldo del producto (`inv_saldo`) no cambia de cálculo: el detalle es una división del mismo movimiento, no otro libro. El estado de la serie se deriva del último detalle y se guarda en la misma transacción.

## 5. Contratos

- Las operaciones de INV que crean movimientos (entrada por compra, salida por venta, devolución, ajuste, conteo, traspaso) aceptan `detalle?: [ { lote?, caducidad?, serie?, cantidad } ]`. COM y VEN lo pasan sin interpretarlo.
- Lecturas: `GET /inv/lotes?productoId&almacenId`, `GET /inv/series?productoId&estado&numero`, `GET /inv/trazabilidad?serie=|lote=` (`inv.existencia.consultar`).
- Errores: 422 `inv.detalle.requerido`; 422 `inv.detalle.no_cuadra` (suma distinta de la cantidad); 422 `inv.serie.duplicada`; 422 `inv.serie.no_disponible` (no está en ese almacén); 422 `inv.lote.sin_existencia`; 409 `inv.control.no_cambiable`.
- Eventos de movimiento llevan el `detalle` (campo opcional nuevo).

## 6. Flujos

Entrada: recepción → por cada línea controlada se capturan lotes o series → un movimiento con su detalle → saldo del producto y del lote en la misma transacción. Salida por venta: la línea pide lote o serie según DV2-20 → la reserva sigue siendo por cantidad (BR-INV-004) → la salida lleva el detalle. Devolución: la serie debe ser una vendida en ese documento; el lote, uno que salió en él.

## 7. Validaciones (reglas propuestas)

| Id | Regla |
|---|---|
| RP-INV-L1 | Un movimiento de un producto controlado no se confirma sin detalle que sume su cantidad |
| RP-INV-L2 | Una serie solo existe una vez por empresa y producto, y solo está en un almacén a la vez |
| RP-INV-L3 | La marca de control no cambia si el producto tiene existencia o reservas en alguna sucursal (DV2-23) |
| RP-INV-L4 | Un error se compensa con un movimiento contrario con su propio detalle; el detalle tampoco se edita (BR-INV-001) |

## 8. Excepciones y recuperación

Repetición: BR-INV-009 aplica igual (un movimiento por tipo de efecto y línea). Concurrencia: bloqueo de fila del saldo del lote y de la serie dentro de la transacción (ADR-011). Saldo de lote distinto de la suma de detalles: verificación diaria, se reconcilia, no se corrige a mano (BR-INV-002).

## 9. Seguridad

Cambiar la marca de control: `cat.producto.administrar` con bitácora. Sin datos sensibles nuevos.

## 10. Pruebas

Integración por cada operación con detalle; compensación; devolución de serie ajena; concurrencia de dos ventas de la misma serie; verificación diaria. Mutaciones en RP-INV-L1, L2 y en la actualización de saldo por lote (inventario, DEC-110). Volumen: 50 000 series de un producto.

## 11. Plan técnico

(1) CAT: columna de control (migración CAT). (2) INV: tablas, detalle en las operaciones, verificación. (3) COM y VEN: pasar el detalle (reservas aparte). (4) Pantallas de captura con lector. Compleja (inventario).

## 12. Preguntas abiertas

DV2-19 a DV2-23. Técnica T-01: impacto en las operaciones de INV ya construidas para el taller (consumo por orden): pasar el detalle cuando el producto esté controlado.

## 13. Aprobación

| Aprobador | Fecha | Decisión |
|---|---|---|
| Ortega | — | Pendiente |
