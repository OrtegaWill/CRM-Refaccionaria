# Módulo AUT — Extensión automotriz

Ficha de módulo — 2026-11-29 — Estado: PROPUESTO

| | |
|---|---|
| Clase | Extensión de giro sobre CAT y TER |
| Primera entrega | E1 |
| Ruta base de la API | `/api/v1/aut` |
| Prefijo de permisos | `aut.*` y `cat.producto.consultar` |

## 1. Responsabilidad

Encontrar la parte correcta para un vehículo concreto.

## 2. Alcance

**Incluye:** Taxonomía vehicular; partes de referencia; aplicaciones; vínculo con el catálogo comercial; números alternos y normalización; referencias cruzadas; buscador; navegación por vehículo; ficha de parte; datos de vehículo de la unidad; importación versionada.

**No incluye:** Producto, precio y existencia (CAT, INV). Catálogo licenciado, decodificación de serie y placa, partes usadas: futuro.

## 3. Requisitos y reglas

- Requisitos funcionales: FR-AUT-001 a FR-AUT-014 (`02-requirements`).
- Reglas de negocio: BR-AUT-001 a BR-AUT-009 (`02-requirements/reglas-negocio.md`).

## 4. Entidades

`aut_*` (13 tablas). Lista y responsabilidad de cada una en `05-data-model/catalogo-tablas.md`.

## 5. Servicios que ofrece a otros módulos

Datos de vehículo de una unidad; compatibilidad de un concepto con una configuración.

## 6. Dependencias

CORE, CAT, TER. Opcional: INV. Detalle y consecuencias de deshabilitar en `04-architecture/arquitectura-modular.md` §4.

## 7. Eventos

Publica `aut.catalogo.version_activada`.

## 8. Configuración

Región por defecto; reglas de normalización por marca; sinónimos.

## 9. Pruebas clave

Búsqueda normalizada; compatibilidad solo por aplicaciones; motor obligatorio; versión parcial nunca activa; reimportación sin duplicar.

## 10. Referencias

`08-specifications/catalogos/SPEC-AUT-001-compatibilidad-busqueda.md`. La taxonomía para vehículo pesado está pendiente (DP-08).
