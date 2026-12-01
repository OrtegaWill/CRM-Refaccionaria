# Módulo CORE — Núcleo empresarial

Ficha de módulo — 2026-11-29 — Estado: PROPUESTO

| | |
|---|---|
| Clase | Transversal, siempre activo |
| Primera entrega | E1 |
| Ruta base de la API | `/api/v1/core` |
| Prefijo de permisos | `core.*` |

## 1. Responsabilidad

Dar a todos los módulos organización, identidad, permisos, autorizaciones, auditoría, configuración, folios, archivos y avisos, sin conocer el giro.

## 2. Alcance

**Incluye:** Organización, empresas y sucursales; usuarios, sesiones, roles y permisos; autorización de excepciones; bitácora; parámetros; catálogos generales; series de folios; habilitación de módulos; archivos; avisos; tareas programadas; idempotencia; respaldo.

**No incluye:** Almacenes, cajas, bahías, técnicos, unidades de medida, marcas: pertenecen a sus módulos. Licenciamiento y configuración por versiones: V1.

## 3. Requisitos y reglas

- Requisitos funcionales: FR-CORE-001 a FR-CORE-023 (`02-requirements`).
- Reglas de negocio: BR-CORE-001 a BR-CORE-013 (`02-requirements/reglas-negocio.md`).

## 4. Entidades

`core_*` (25 tablas en E1 y E2). Lista y responsabilidad de cada una en `05-data-model/catalogo-tablas.md`.

## 5. Servicios que ofrece a otros módulos

Contexto de operación, permisos, autorizaciones, bitácora, parámetros, folios, archivos, avisos, módulos habilitados, tareas, idempotencia, publicación de eventos.

## 6. Dependencias

Ninguna. Detalle y consecuencias de deshabilitar en `04-architecture/arquitectura-modular.md` §4.

## 7. Eventos

Publica: ninguno de negocio. Ofrece el mecanismo de eventos a los demás.

## 8. Configuración

Política de contraseña; intentos antes de bloqueo; (sin minutos de inactividad, DEC-092); permitir autoautorización; vigencia de una autorización; retención de bitácora.

## 9. Pruebas clave

Aislamiento por empresa y sucursal; folios consecutivos en concurrencia; autorización por tercero; bitácora inmutable; habilitación con dependencias; prueba de que el núcleo no menciona el giro.

## 10. Referencias

`04-architecture/arquitectura-core.md`; `08-specifications/core/`.
