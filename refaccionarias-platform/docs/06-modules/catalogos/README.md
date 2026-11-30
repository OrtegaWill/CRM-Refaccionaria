# Módulo CAT — Catálogo comercial

Ficha de módulo — 2026-11-29 — Estado: PROPUESTO

| | |
|---|---|
| Clase | General, base |
| Primera entrega | E1 |
| Ruta base de la API | `/api/v1/cat` |
| Prefijo de permisos | `cat.*` |

## 1. Responsabilidad

Describir lo que la empresa vende y compra —productos, servicios y conceptos— y a qué precio.

## 2. Alcance

**Incluye:** Conceptos y sus tipos; códigos; categorías, marcas, unidades; impuestos por concepto; listas de precios con vigencia; margen mínimo; equivalencias; búsqueda general; importación; historial.

**No incluye:** Compatibilidad vehicular (AUT). Existencias (INV). Costos por proveedor (COM). Claves fiscales (FIS). Reglas de descuento (VEN).

## 3. Requisitos y reglas

- Requisitos funcionales: FR-CAT-001 a FR-CAT-017 (`02-requirements`).
- Reglas de negocio: BR-CAT-001 a BR-CAT-007 (`02-requirements/reglas-negocio.md`).

## 4. Entidades

`cat_*` (15 tablas en E1 y E2). Lista y responsabilidad de cada una en `05-data-model/catalogo-tablas.md`.

## 5. Servicios que ofrece a otros módulos

Consulta de concepto; precio vigente por lista; impuestos del concepto; margen mínimo; búsqueda.

## 6. Dependencias

CORE. Detalle y consecuencias de deshabilitar en `04-architecture/arquitectura-modular.md` §4.

## 7. Eventos

Publica `cat.concepto.creado|actualizado`, `cat.precio.cambiado`.

## 8. Configuración

Precios con impuesto incluido o desglosado; lista de precios por defecto; decimales de cantidad.

## 9. Pruebas clave

Código único; cambio de precio sin efecto en documentos previos; importación todo o nada; servicio sin existencias.

## 10. Referencias

`08-specifications/catalogos/SPEC-CAT-001-conceptos-precios.md`.
