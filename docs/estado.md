# Estado de la construcción

Actualizado: 2026-11-30. Lo mantiene el coordinador. `EXP/` es `refaccionarias-platform/docs/`.

## Dónde estamos

- Etapa 0 del roadmap: supuestos confirmados (DEC-058), ADR aceptados (DEC-059), especificaciones de la Etapa 1 aprobadas (DEC-060).
- Etapa 1 (cimientos): plan técnico de IT-001 **aprobado el 2026-11-30** (DEC-061). Falta preparar el entorno para lanzarla. No hay código.

## Iteraciones abiertas y reservas vigentes

Ninguna. Un programador solo toca archivos de una reserva vigente a su nombre.

| Iteración | Programador | Rama | Archivos o carpetas reservadas | Desde |
|---|---|---|---|---|
| — | — | — | — | — |

## Reservas previstas (se activan al lanzarse la iteración)

| Iteración | Programador | Rama | Archivos o carpetas | Estado |
|---|---|---|---|---|
| IT-001 Estructura de la solución y cimientos del servidor | programador-1 | `iter/IT-001-estructura-backend` | `refaccionarias-platform/src/backend/**`; `refaccionarias-platform/database/**`; `.github/workflows/backend.yml`; `.gitignore`; `CRM-Refaccionaria-arranque/CLAUDE.md` (línea de comandos) | Plan aprobado; pendiente de lanzar |

## Cola

Orden según SPEC-CORE-001 §11 y las dependencias entre especificaciones. Solo IT-001 tiene ficha.

| # | Iteración | Especificación | Historias | Puede ir en paralelo con |
|---|---|---|---|---|
| 1 | IT-001 Estructura del servidor | SPEC-CORE-001, paso 1 | — | IT-002 |
| 2 | IT-002 Estructura de la aplicación web (por planear) | SPEC-CORE-001, parte del paso 7 | — | IT-001 |
| 3 | Organización, empresa, sucursal; usuarios y sesión (por planear) | SPEC-CORE-001, pasos 2 y 3 | US-CORE-001 (parte), US-CORE-002, US-CORE-003 | Por definir |
| 4 | Permisos, canal de peticiones, aislamiento y roles semilla (por planear) | SPEC-CORE-001, pasos 4 a 6 | US-CORE-004 | Por definir |
| 5 | Cascarón y asistente inicial (por planear) | SPEC-CORE-001, pasos 7 y 8 | US-CORE-001 (cierre) | Por definir |
| 6 | SPEC-SYN-001 y SPEC-CORE-002 (por planear) | — | US-SYN-001 a 004; US-CORE-005 a 012 | Por definir |

## Bloqueos y pendientes para Ortega

1. Hecho: plan de IT-001 y decisiones D1 a D8 aprobados.
2. Instalar en el servidor de trabajo el SDK de .NET 10; hoy solo está el 8.0.
3. Instalar `CLAUDE.md` y `.claude/` en la raíz del repositorio para que los agentes se carguen.
4. Para la aplicación web (IT-002): el servidor de trabajo tiene Node 12, que no sirve para Angular actual.
5. Datos del negocio que no bloquean la Etapa 1 pero sí etapas siguientes: PAC, política de devoluciones, descuentos y márgenes, datos reales del cliente, sistema operativo del servidor de sucursal.
