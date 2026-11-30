# Estado de la construcción

Actualizado: 2026-11-30. Lo mantiene el coordinador. `EXP/` es `refaccionarias-platform/docs/`.

## Dónde estamos

- Etapa 0 del roadmap: supuestos confirmados (DEC-058), ADR aceptados (DEC-059), especificaciones de la Etapa 1 aprobadas (DEC-060).
- Etapa 1 (cimientos): IT-001 **en revisión**: implementada y corregida por programador-1; el revisor no encontró fallos pero su veredicto es "no verificado" porque faltan los criterios 11 y 12.

## Iteraciones abiertas y reservas vigentes

Un programador solo toca archivos de una reserva vigente a su nombre.

| Iteración | Programador | Rama | Worktree | Archivos o carpetas reservadas | Desde |
|---|---|---|---|---|---|
| IT-001 Estructura de la solución y cimientos del servidor — **En revisión** | programador-1 | `iter/IT-001-estructura-backend` | `/root/wt/IT-001` | `refaccionarias-platform/src/backend/**`; `refaccionarias-platform/database/**`; `.github/workflows/backend.yml`; `.gitignore`; `CLAUDE.md` (línea de comandos); `docs/iteraciones/IT-001.md` (solo la sección "Reporte del programador") | 2026-11-30 |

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

1. **Para cerrar IT-001:** autorizar la publicación de la rama `iter/IT-001-estructura-backend` en GitHub (criterio 11) y la instalación de `docker compose` en este servidor (criterio 12).
1. Decidir: reintentos al arrancar con la base caída; código de la salud degradada; tipo del error interno en el catálogo de API.
2. Hecho: SDK de .NET 10 instalado en `/opt/dotnet`.
3. Hecho: `CLAUDE.md`, `.claude/` y plantillas en la raíz del repositorio.
4. Para la aplicación web (IT-002): el servidor de trabajo tiene Node 12, que no sirve para Angular actual.
5. Datos del negocio que no bloquean la Etapa 1 pero sí etapas siguientes: PAC, política de devoluciones, descuentos y márgenes, datos reales del cliente, sistema operativo del servidor de sucursal.
