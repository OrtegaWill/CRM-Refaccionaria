# Módulo CRM — Relación con clientes

Ficha de módulo — 2026-11-29 — Estado: PROPUESTO

| | |
|---|---|
| Clase | General, opcional |
| Primera entrega | E1 (seguimiento); V1 (comercial) |
| Ruta base de la API | `/api/v1/crm` |
| Prefijo de permisos | `crm.*` |

## 1. Responsabilidad

Que ningún compromiso con un cliente dependa de la memoria de una persona.

## 2. Alcance

**Incluye:** Interacciones; tareas y recordatorios; historial de relación; seguimiento de cotizaciones y de presupuestos de taller; indicadores básicos. V1: prospectos, oportunidades, embudo, segmentación.

**No incluye:** Datos del cliente (TER). Cotizaciones (VEN). Órdenes (TAL). Envío de mensajes (integración futura).

## 3. Requisitos y reglas

- Requisitos funcionales: FR-CRM-001 a FR-CRM-014 (`02-requirements`).
- Reglas de negocio: BR-CRM-001 a BR-CRM-004 (`02-requirements/reglas-negocio.md`).

## 4. Entidades

`crm_*` (2 tablas en E1 y E2; 4 más después). Lista y responsabilidad de cada una en `05-data-model/catalogo-tablas.md`.

## 5. Servicios que ofrece a otros módulos

Crear una tarea por cuenta de otro módulo; sección de interacciones para la vista única.

## 6. Dependencias

CORE, TER. Opcionales por evento: VEN, TAL. Detalle y consecuencias de deshabilitar en `04-architecture/arquitectura-modular.md` §4.

## 7. Eventos

Escucha `ven.cotizacion.*`, `tal.orden.rechazada|entregada`, `tal.recomendacion.registrada`. Publica `crm.tarea.vencida`.

## 8. Configuración

Días de anticipación del recordatorio; tipos de interacción; qué eventos generan tarea automática.

## 9. Pruebas clave

Tarea con responsable y fecha; funcionamiento sin inventarios ni ventas; cotizaciones por vencer.

## 10. Referencias

`08-specifications/crm/SPEC-CRM-001-seguimiento.md`.
