# Módulo SYN — Dispositivos y sincronización

Ficha de módulo — 2026-11-29 — Estado: PROPUESTO

| | |
|---|---|
| Clase | Transversal |
| Primera entrega | E1 (dispositivos, bandeja de salida); V1 (sincronización) |
| Ruta base de la API | `/api/v1/syn` |
| Prefijo de permisos | `syn.*` |

## 1. Responsabilidad

Controlar desde qué terminales se opera y mover hechos entre sucursal y servicios centrales sin perder ni duplicar.

## 2. Alcance

**Incluye:** Terminales, enrolamiento local, validación por petición, estado de conexión, bandeja de salida; en V1: envío, recepción, cola de revisión, distribución por versión, monitoreo, consola central.

**No incluye:** Operación sin servidor local (V2). Modo emergencia (fuera del producto comprometido).

## 3. Requisitos y reglas

- Requisitos funcionales: FR-SYN-001 a FR-SYN-015 (`02-requirements`).
- Reglas de negocio: BR-SYN-001 a BR-SYN-007 (`02-requirements/reglas-negocio.md`).

## 4. Entidades

`syn_*` (3 tablas en E1; 4 más en V1). Lista y responsabilidad de cada una en `05-data-model/catalogo-tablas.md`.

## 5. Servicios que ofrece a otros módulos

Validación de dispositivo; lectura y despacho de la bandeja de salida.

## 6. Dependencias

CORE. Detalle y consecuencias de deshabilitar en `04-architecture/arquitectura-modular.md` §4.

## 7. Eventos

Escribe en la bandeja los eventos de todos los módulos. **Hoy no publica eventos propios:** los de las PCs llegan con la sincronización (V1, SPEC-SYN-002 §13.3).

## 8. Configuración

Días de retención de eventos **enviados** (lo no enviado nunca se purga, DEC-139); intervalo de envío; tipos de terminal y módulos que admiten.

## 9. Pruebas clave

Terminal no autorizada; código vencido o reutilizado; enrolamiento sin internet; evento escrito en la misma transacción; en V1: reenvío sin duplicar tras 72 horas sin conexión.

## 10. Referencias

`04-architecture/arquitectura-sincronizacion.md`; `08-specifications/administracion/SPEC-SYN-001-dispositivos.md`.
