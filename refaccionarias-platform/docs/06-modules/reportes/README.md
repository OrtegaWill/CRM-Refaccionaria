# Módulo REP — Reportes y analítica

Ficha de módulo — 2026-11-29 — Estado: PROPUESTO

| | |
|---|---|
| Clase | Transversal de lectura |
| Primera entrega | E1 |
| Ruta base de la API | `/api/v1/rep` |
| Prefijo de permisos | `rep.*` |

## 1. Responsabilidad

Dar información para decidir, sin modificar datos.

## 2. Alcance

**Incluye:** Reportes operativos de ventas, inventario, caja, cartera y márgenes; exportación; indicadores de taller (E2) y de CRM; consolidado y tablero ejecutivo (V1).

**No incluye:** Analítica avanzada y pronósticos (futuro). No guarda copias de datos en E1 ni E2.

## 3. Requisitos y reglas

- Requisitos funcionales: FR-REP-001 a FR-REP-012 (`02-requirements`).
- Reglas de negocio: BR-REP-001 (`02-requirements/reglas-negocio.md`).

## 4. Entidades

`rep_exportacion`. Lista y responsabilidad de cada una en `05-data-model/catalogo-tablas.md`.

## 5. Servicios que ofrece a otros módulos

Ninguno hacia otros módulos.

## 6. Dependencias

CORE. Lee las consultas publicadas por cada módulo habilitado. Detalle y consecuencias de deshabilitar en `04-architecture/arquitectura-modular.md` §4.

## 7. Eventos

No publica.

## 8. Configuración

Tamaño a partir del cual un reporte se genera en segundo plano.

## 9. Pruebas clave

Cada reporte contra un conjunto de datos conocido; omisión de costos sin permiso; reporte no disponible con módulo deshabilitado.

## 10. Referencias

`08-specifications/administracion/SPEC-REP-001-reportes-operativos.md`.
