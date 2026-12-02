# Módulo COM — Compras

Ficha de módulo — 2026-11-29 — Estado: PROPUESTO

| | |
|---|---|
| Clase | General |
| Primera entrega | E1 (compra directa); V1 (ciclo completo) |
| Ruta base de la API | `/api/v1/com` |
| Prefijo de permisos | `com.*` |

## 1. Responsabilidad

Abastecer a tiempo y al mejor costo conocido, con entradas de inventario confiables.

## 2. Alcance

**Incluye:** Productos por proveedor; compra directa; recepción total o parcial; devolución a proveedor; historial de costos; sugerencia de resurtido. V1: requisiciones, cotizaciones de proveedor, órdenes con autorización, costos adicionales, compra centralizada y dirigida.

**No incluye:** Proveedores (TER). Cuentas por pagar (FIN).

## 3. Requisitos y reglas

- Requisitos funcionales: FR-COM-001 a FR-COM-013 (`02-requirements`).
- Reglas de negocio: BR-COM-001 a BR-COM-005 (`02-requirements/reglas-negocio.md`).

## 4. Entidades

`com_*` (8 tablas en E1; 7 más en V1). Lista y responsabilidad de cada una en `05-data-model/catalogo-tablas.md`.

## 5. Servicios que ofrece a otros módulos

Consulta de pendientes de recibir; costo por proveedor.

## 6. Dependencias

CORE, TER, INV (para productos). Detalle y consecuencias de deshabilitar en `04-architecture/arquitectura-modular.md` §4.

## 7. Eventos

Publica `com.compra.registrada|actualizada|cancelada|cerrada`, `com.recepcion.registrada|corregida`, `com.devolucion.registrada`.

## 8. Configuración

Tolerancia de recepción; monto de autorización por rol; bodega central activa.

## 9. Pruebas clave

Recepción parcial; recibir de más con autorización; costo promedio tras recepción; devolución limitada a lo recibido.

## 10. Referencias

`08-specifications/compras/SPEC-COM-001-compra-directa.md`.
