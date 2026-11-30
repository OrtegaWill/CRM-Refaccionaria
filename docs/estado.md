# Estado de la construcción

Actualizado: 2026-11-30. Lo mantiene el coordinador. `EXP/` es `refaccionarias-platform/docs/`.

**Proyecto en pausa desde el 2026-11-30.** Punto de control para retomarlo: `docs/CHECKPOINT.md`. Prototipo de interfaz del POS y Design System (`Prototipo/`) aprobados como línea de diseño de toda la plataforma (DEC-065). Design System normativo en el expediente: `refaccionarias-platform/docs/04-architecture/diseno-interfaz.md` (SC-003).

## Dónde estamos

- Etapa 0 del roadmap: supuestos confirmados (DEC-058), ADR aceptados (DEC-059), especificaciones de la Etapa 1 aprobadas (DEC-060).
- Etapa 1 (cimientos): **IT-001 aceptada e integrada** el 2026-11-30 (DEC-064, pull request 1). **IT-003 aceptada e integrada** el mismo día (DEC-069, pull request 2): el servidor corre sobre Entity Framework Core 10. El servidor de sucursal arranca, responde su salud y queda vigilado por pruebas de arquitectura, migraciones repetibles e integración continua. Todavía no hay ninguna historia de usuario construida.

## Iteraciones abiertas y reservas vigentes

Un programador solo toca archivos de una reserva vigente a su nombre. **Delegación vigente (DEC-071):** los planes técnicos que genera el coordinador quedan aprobados y se lanzan sin pedir aprobación; la aceptación final de cada iteración sigue siendo de Ortega.

| Iteración | Programador | Rama | Worktree | Archivos o carpetas reservadas | Desde |
|---|---|---|---|---|---|
| IT-004 Primeras tablas: organización, empresa y sucursal | programador-1 | `iter/IT-004-organizacion` | `/root/wt/IT-004` | Bajo `refaccionarias-platform/src/backend/`: `Compartido/Modulos/`, `Compartido/Migraciones/`, `Compartido/Datos/`, `Anfitrion.Sucursal/ModulosDeSucursal.cs`, `Anfitrion.Sucursal/AnfitrionSucursal.cs`, `Anfitrion.Sucursal/Arranque/`, `Modulos/Core/`, archivos nuevos de `Pruebas/Unitarias/`, `Pruebas/Arquitectura/` (solo si cambia una regla por P4), `Pruebas/Integracion/Anfitrion/`, `Base/`, `Datos/`, `Migraciones/`, `Core/`, `LEEME.md`. Bajo `refaccionarias-platform/`: `database/migrations/core/` | 2026-11-30 |
| IT-002 Estructura de la aplicación web y base del Design System | programador-2 | `iter/IT-002-aplicacion-web` | `/root/wt/IT-002` | `refaccionarias-platform/src/frontend/` (completa, nueva); `.github/workflows/frontend.yml` (nuevo) | 2026-11-30 |

## Iteraciones cerradas

| Iteración | Programador | Resultado | Cierre |
|---|---|---|---|
| IT-001 Estructura de la solución y cimientos del servidor | programador-1 | Aceptada; 12 criterios verificados; 21 pendientes registrados en su ficha | 2026-11-30 |
| IT-003 Cambio del ORM a Entity Framework Core 10 | programador-1 | Aceptada (DEC-069); 11 criterios verificados; EF Core 10.0.15 y Microting 10.0.14; pull request 2 | 2026-11-30 |

## Cola

Orden según SPEC-CORE-001 §11 y las dependencias entre especificaciones. Ninguna de las siguientes tiene ficha todavía.

| # | Iteración | Especificación | Historias | Puede ir en paralelo con |
|---|---|---|---|---|
| 2 | **IT-002 Estructura de la aplicación web y base del Design System** (ficha `docs/iteraciones/IT-002.md`; plan aprobado, DEC-071; **en curso**). Angular 22, tokens, tema, fuentes, cinco componentes base y marco del cascarón. programador-2 | SPEC-CORE-001, parte del paso 7; DEC-065 | — | IT-004 (sin archivos en común) |
| 2b | Espera de la base con reintentos acotados al arrancar; silenciar el ruido de registro de la salud con la base caída; modo «solo verificar» al arrancar en producción (ADR-014, D5); de IT-003: cadena mal escrita dentro del mensaje agrupado, salida limpia en lugar del código 134 y comentario largo en `VerificadorArranque.cs` (por planear; DEC-063, SC-002, DEC-066) | SPEC-CORE-001, paso 1 | — | Por definir |
| 3 | **IT-004 Primeras tablas: organización, empresa y sucursal** (ficha `docs/iteraciones/IT-004.md`; plan aprobado, DEC-070; **en curso**). Incluye el resto del ADR-014 (D2, D4), rutas declaradas una vez (DEC-067) y la cadena normalizada en el contexto real (pendiente de IT-003). Sin rutas de administración hasta que haya sesión y permisos | SPEC-CORE-001, paso 2 | US-CORE-001 (parte) | IT-002 (no 2b) |
| 3b | IT-005 Usuarios y sesión (por planear). Decisiones previas: token de terminal sin SYN-001, formato de tokens, derivación de contraseñas | SPEC-CORE-001, paso 3 | US-CORE-002, US-CORE-003 | Por definir |
| 4 | Permisos, canal de peticiones, aislamiento y roles semilla (por planear). Incluye el formato de error en 404 y 405 | SPEC-CORE-001, pasos 4 a 6 | US-CORE-004 | Por definir |
| 5 | Cascarón y asistente inicial (por planear) | SPEC-CORE-001, pasos 7 y 8 | US-CORE-001 (cierre) | Por definir |
| 6 | SPEC-SYN-001 y SPEC-CORE-002 (por planear) | — | US-SYN-001 a 004; US-CORE-005 a 012 | Por definir |
| — | Mantenimiento de la integración continua: licencias declaradas en archivo, paso de vulnerabilidades, acciones obsoletas y fijadas por etiqueta (por planear) | — | — | Por definir |
| — | Instalador de sucursal: ruta de migraciones, TLS, servicio del sistema (por planear; depende del sistema operativo, NFR-COM-02) | — | — | Por definir |

El detalle de cada pendiente está en `docs/iteraciones/IT-001.md`, sección "Pendientes y deuda".

## Bloqueos y pendientes para Ortega

1. **Resuelto el 2026-11-30:** ADR-014 aceptado (DEC-066) y su cambio de ORM construido en IT-003 (DEC-069): Entity Framework Core 10 con el proveedor de Microting; arrancar sin migrar es «solo verificar» en producción; identificador en `BINARY(16)`. Rutas mínimas por módulo (DEC-067, SC-004). Siguiente paso: planear la iteración 3.
2. Para la aplicación web (IT-002): **resuelto** el 2026-11-30, Node 26.13.1 LTS instalado en `/opt/node` con autorización de Ortega (el Node 12 del sistema queda sin uso).
3. Datos del negocio que no bloquean la Etapa 1 pero sí etapas siguientes: PAC, política de devoluciones, descuentos y márgenes, datos reales del cliente, sistema operativo del servidor de sucursal.

4. Limpieza: borrar los worktrees `/root/wt/IT-001` y `/root/wt/IT-003` y las ramas `iter/IT-001-estructura-backend` e `iter/IT-003-orm-ef10`, locales y en GitHub.

Hecho: IT-001 aceptada e integrada (DEC-064); plan y decisiones D1 a D8 (DEC-061); SDK de .NET 10 en `/opt/dotnet`; reglas de agentes en la raíz; `docker compose` y `gh` instalados; rama publicada y pull request 1 abierto; proveedor de MySQL (DEC-062); salud degradada, error interno y reintentos (DEC-063).
