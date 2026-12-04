# Módulo INV — Inventarios

Ficha de módulo — 2026-11-29 — Estado: PROPUESTO

| | |
|---|---|
| Clase | General |
| Primera entrega | E1 |
| Ruta base de la API | `/api/v1/inv` |
| Prefijo de permisos | `inv.*` |

## 1. Responsabilidad

Saber cuánto hay, dónde y a qué costo, con movimientos que nunca se pierden, se editan ni se duplican.

## 2. Alcance

**Incluye:** Almacenes y ubicaciones; movimientos; saldos; reservas por documento; mínimos y máximos; conteos; ajustes y mermas; kardex; costo promedio y valuación; traspasos; existencia negativa controlada; rotación.

**No incluye:** Compras (COM). Decidir cuándo reservar o surtir: lo decide el módulo que llama. Lotes y series (V2).

## 3. Requisitos y reglas

- Requisitos funcionales: FR-INV-001 a FR-INV-020 (`02-requirements`).
- Reglas de negocio: BR-INV-001 a BR-INV-012 (`02-requirements/reglas-negocio.md`).

## 4. Entidades

`inv_*` (15 tablas en las migraciones `inv/0001` a `0004`). Lista y responsabilidad de cada una en `05-data-model/catalogo-tablas.md`.

## 5. Servicios que ofrece a otros módulos

Consultar disponible; reservar, consumir reserva y liberar; registrar entrada o salida referida a un documento y línea; compensar un movimiento.

## 6. Dependencias

CORE, CAT. Detalle y consecuencias de deshabilitar en `04-architecture/arquitectura-modular.md` §4.

## 7. Eventos

Publica `inv.movimiento.registrado`, `inv.reserva.creada|consumida|liberada`, `inv.saldo.bajo_minimo`, `inv.almacen.registrado|actualizado`, `inv.ubicacion.registrada|actualizada`, `inv.producto_almacen.actualizado` y los de conteos, ajustes y traspasos (SPEC-INV-002).

## 8. Configuración

Permitir existencia negativa (por sucursal, apagado); almacén por defecto de venta; tolerancia de conteo.

## 9. Pruebas clave

Movimiento inmutable; saldo igual a suma de movimientos; última pieza en concurrencia; idempotencia por línea; reserva y disponible; costo promedio; conteo con autorización de otra persona.

## 10. Referencias

`08-specifications/inventarios/`; ADR-006.

## 11. Estado de construcción (2026-12-04, `f8b90896`)

Verificado leyendo código, migraciones y fichas; sin compilar ni correr pruebas. No es aceptación del cliente. Detalle de pruebas en `09-testing/matriz-trazabilidad.md`.

- Construido: almacenes y ubicaciones, movimientos con compensación, saldos, reservas, existencia negativa controlada, conteos, ajustes, traspasos, kardex, costo promedio y valuación.
- Desde el PR 109: las correcciones respetan lo reservado y no se abre un conteo sobre otro sin autorizar (IT-160); ajustes y traspasos sin respuesta no se duplican (IT-167 e IT-174: identificador propio y consulta).
- Parámetros hallados en código: `inv.negativo_permitido`, `inv.almacen_no_vendible`.
- Pendiente: lo de V1 y V2 y la reserva desde la orden de servicio (E2, sin TAL).
