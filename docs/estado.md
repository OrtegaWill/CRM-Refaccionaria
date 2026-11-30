# Estado de la construcción

Actualizado: 2026-11-30. Lo mantiene el coordinador. `EXP/` es `refaccionarias-platform/docs/`.

## Dónde estamos

- Etapa 0 del roadmap: supuestos confirmados (DEC-058), ADR aceptados (DEC-059), especificaciones de la Etapa 1 aprobadas (DEC-060).
- Etapa 1 (cimientos): IT-001 **en aprobación**: implementada y corregida por programador-1; revisada sin fallos, con los doce criterios verificados. Pull request 1 abierto, integración continua en verde.

## Iteraciones abiertas y reservas vigentes

Un programador solo toca archivos de una reserva vigente a su nombre.

| Iteración | Programador | Rama | Worktree | Archivos o carpetas reservadas | Desde |
|---|---|---|---|---|---|
| IT-001 Estructura de la solución y cimientos del servidor — **En aprobación** | programador-1 | `iter/IT-001-estructura-backend` | `/root/wt/IT-001` | `refaccionarias-platform/src/backend/**`; `refaccionarias-platform/database/**`; `.github/workflows/backend.yml`; `.gitignore`; `CLAUDE.md` (línea de comandos); `docs/iteraciones/IT-001.md` (solo la sección "Reporte del programador") | 2026-11-30 |

## Cola

Orden según SPEC-CORE-001 §11 y las dependencias entre especificaciones. Solo IT-001 tiene ficha.

| # | Iteración | Especificación | Historias | Puede ir en paralelo con |
|---|---|---|---|---|
| 1 | IT-001 Estructura del servidor | SPEC-CORE-001, paso 1 | — | IT-002 |
| 2 | IT-002 Estructura de la aplicación web (por planear) | SPEC-CORE-001, parte del paso 7 | — | IT-001 |
| 2b | Espera de la base con reintentos acotados al arrancar (por planear; DEC-063, SC-002) | SPEC-CORE-001, paso 1 | — | Por definir |
| 3 | Organización, empresa, sucursal; usuarios y sesión (por planear) | SPEC-CORE-001, pasos 2 y 3 | US-CORE-001 (parte), US-CORE-002, US-CORE-003 | Por definir |
| 4 | Permisos, canal de peticiones, aislamiento y roles semilla (por planear) | SPEC-CORE-001, pasos 4 a 6 | US-CORE-004 | Por definir |
| 5 | Cascarón y asistente inicial (por planear) | SPEC-CORE-001, pasos 7 y 8 | US-CORE-001 (cierre) | Por definir |
| 6 | SPEC-SYN-001 y SPEC-CORE-002 (por planear) | — | US-SYN-001 a 004; US-CORE-005 a 012 | Por definir |

## Bloqueos y pendientes para Ortega

1. **Para cerrar IT-001:** rama `iter/IT-001-estructura-backend` publicada en GitHub y `docker compose` instalado (2026-11-30). El criterio 12 ya pasa; solo falta el 11, que depende del pull request.
1. Hecho: decididos los reintentos al arrancar, la salud degradada y el tipo del error interno (DEC-063, SC-002).
1. **Abrir un pull request** de `iter/IT-001-estructura-backend` hacia `main` en GitHub: la integración continua solo corre con un pull request, y este servidor no tiene acceso a la API de GitHub para abrirlo ni para leer el resultado.
2. Hecho: SDK de .NET 10 instalado en `/opt/dotnet`.
3. Hecho: `CLAUDE.md`, `.claude/` y plantillas en la raíz del repositorio.
4. Para la aplicación web (IT-002): el servidor de trabajo tiene Node 12, que no sirve para Angular actual.
5. Datos del negocio que no bloquean la Etapa 1 pero sí etapas siguientes: PAC, política de devoluciones, descuentos y márgenes, datos reales del cliente, sistema operativo del servidor de sucursal.
