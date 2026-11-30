# Estado de la construcción

Actualizado: 2026-11-30. Lo mantiene el coordinador. `EXP/` es `refaccionarias-platform/docs/`.

**Proyecto en pausa desde el 2026-11-30.** Punto de control para retomarlo: `docs/CHECKPOINT.md`. Prototipo de interfaz del POS y Design System (`Prototipo/`) aprobados como línea de diseño de toda la plataforma (DEC-065). Design System normativo en el expediente: `refaccionarias-platform/docs/04-architecture/diseno-interfaz.md` (SC-003).

## Dónde estamos

- Etapa 0 del roadmap: supuestos confirmados (DEC-058), ADR aceptados (DEC-059), especificaciones de la Etapa 1 aprobadas (DEC-060).
- Etapa 1 (cimientos), todas el 2026-11-30: **IT-001** (DEC-064, pull request 1), **IT-003** (DEC-069, pull request 2: Entity Framework Core 10) e **IT-004** (DEC-072, pull request 4: primeras tablas `core_organizacion`, `core_empresa`, `core_sucursal`) aceptadas e integradas. El servidor de sucursal arranca, responde su salud y queda vigilado por pruebas de arquitectura, migraciones repetibles e integración continua. Todavía no hay ninguna historia de usuario construida.

## Iteraciones abiertas y reservas vigentes

Un programador solo toca archivos de una reserva vigente a su nombre. **Delegación vigente (DEC-071 y DEC-076):** los planes técnicos que genera el coordinador quedan aprobados y se lanzan sin pedir aprobación; lo técnico menor lo decide el coordinador y lo informa (A); una recomendación de negocio sin respuesta en el siguiente mensaje se adopta por omisión, marcada y revisable, salvo dinero, datos reales, lo fiscal o lo que ve el cliente (B); aceptaciones y preguntas van agrupadas por tanda (D). La aceptación final de cada iteración sigue siendo de Ortega, con respuesta expresa.

| Iteración | Programador | Rama | Worktree | Archivos o carpetas reservadas | Desde |
|---|---|---|---|---|---|
| IT-005 Usuarios y sesión | programador-1 | `iter/IT-005-usuarios-sesion` | `/root/wt/IT-005` | Bajo `refaccionarias-platform/src/backend/`: `Modulos/Core/`, `Anfitrion.Sucursal/Arranque/`, `Anfitrion.Sucursal/AnfitrionSucursal.cs`, `Pruebas/Unitarias/Core/`, `Pruebas/Integracion/Core/`, `Datos/`, `Base/`, `Migraciones/`, `desarrollo/.env.ejemplo`, `LEEME.md`. Bajo `refaccionarias-platform/`: `database/migrations/core/` | 2026-11-30 |
| IT-006 Componentes de interfaz: búsqueda, tabla, panel lateral y diálogo | programador-2 | `iter/IT-006-componentes-ui` | `/root/wt/IT-006` | `refaccionarias-platform/src/frontend/` (completa); `.github/workflows/frontend.yml` | 2026-11-30 (en revisión, pull request 5) |
| IT-007 Mantenimiento de la integración continua del servidor | programador-2 | `iter/IT-007-ci-servidor` | `/root/wt/IT-007` | `.github/workflows/backend.yml`; en `src/backend/`: `Pruebas/Arquitectura/LicenciasPruebas.cs`, `Pruebas/Arquitectura/Reglas/LicenciasDePaquetes.cs`, `Pruebas/Arquitectura/Reglas/licencias-revisadas.json` (nuevo), `herramientas-ci/` (nueva) | 2026-11-30 (en revisión, pull request 6) |
| IT-008 Prueba intermitente del registro de acceso | programador-2 | `iter/IT-008-prueba-intermitente` | `/root/wt/IT-008` | `src/backend/Pruebas/Integracion/Anfitrion/` | 2026-11-30 |

## Iteraciones cerradas

| Iteración | Programador | Resultado | Cierre |
|---|---|---|---|
| IT-001 Estructura de la solución y cimientos del servidor | programador-1 | Aceptada; 12 criterios verificados; 21 pendientes registrados en su ficha | 2026-11-30 |
| IT-003 Cambio del ORM a Entity Framework Core 10 | programador-1 | Aceptada (DEC-069); 11 criterios verificados; EF Core 10.0.15 y Microting 10.0.14; pull request 2 | 2026-11-30 |
| IT-004 Primeras tablas: organización, empresa y sucursal | programador-1 | Aceptada (DEC-072); 13 criterios; `core/0001`; transacción compartida; rutas declaradas una vez; pull request 4 | 2026-11-30 |
| IT-002 Estructura de la aplicación web y base del Design System | programador-2 | Aceptada (DEC-074); 13 criterios; SC-005 opción B; pull request 3 | 2026-11-30 |

## Cola

Orden según SPEC-CORE-001 §11 y las dependencias entre especificaciones. Ninguna de las siguientes tiene ficha todavía.

| # | Iteración | Especificación | Historias | Puede ir en paralelo con |
|---|---|---|---|---|
| 2b | Espera de la base con reintentos acotados al arrancar; silenciar el ruido de registro de la salud con la base caída; modo «solo verificar» al arrancar en producción (ADR-014, D5); de IT-003: cadena mal escrita dentro del mensaje agrupado, salida limpia en lugar del código 134 y comentario largo en `VerificadorArranque.cs` (por planear; DEC-063, SC-002, DEC-066) | SPEC-CORE-001, paso 1 | — | Por definir |
| 3b | **IT-005 Usuarios y sesión** (ficha `docs/iteraciones/IT-005.md`; plan aprobado por delegación, DEC-071; **en curso**). Tokens opacos con resumen, PBKDF2, bloqueo por intentos, puerto de dispositivo con implementación solo de desarrollo | SPEC-CORE-001, paso 3 | US-CORE-002, US-CORE-003 (servidor) | Iteración de interfaz |
| 3c | **IT-006 Componentes de interfaz** (ficha `docs/iteraciones/IT-006.md`; plan aprobado por delegación, DEC-071; **en curso**). Búsqueda, tabla de datos con lista virtual, panel lateral y diálogo; pendientes menores de IT-002 | Design System; SPEC-CORE-001, paso 7 (componentes) | — | IT-005 |
| 4 | Permisos, canal de peticiones, aislamiento y roles semilla (por planear). Incluye el formato de error en 404 y 405, las rutas de administración y la operación de baja definitiva de sucursal (DEC-075) | SPEC-CORE-001, pasos 4 a 6 | US-CORE-004 | Por definir |
| 5 | Cascarón y asistente inicial (por planear) | SPEC-CORE-001, pasos 7 y 8 | US-CORE-001 (cierre) | Por definir |
| 6 | SPEC-SYN-001 y SPEC-CORE-002 (por planear) | — | US-SYN-001 a 004; US-CORE-005 a 012 | Por definir |
| — | **IT-007 Mantenimiento de la integración continua del servidor** (ficha `docs/iteraciones/IT-007.md`; delegación DEC-071; **en curso**, programador-2). Pendientes 13 a 15 de IT-001 | — | — | IT-005, IT-006 |
| — | Instalador de sucursal: ruta de migraciones, TLS, servicio del sistema (por planear; depende del sistema operativo, NFR-COM-02) | — | — | Por definir |

El detalle de cada pendiente está en `docs/iteraciones/IT-001.md`, sección "Pendientes y deuda".

## Bloqueos y pendientes para Ortega

1. **Resuelto el 2026-11-30:** ADR-014 aceptado (DEC-066) y su cambio de ORM construido en IT-003 (DEC-069): Entity Framework Core 10 con el proveedor de Microting; arrancar sin migrar es «solo verificar» en producción; identificador en `BINARY(16)`. Rutas mínimas por módulo (DEC-067, SC-004). Siguiente paso: planear la iteración 3.
2. Para la aplicación web (IT-002): **resuelto** el 2026-11-30, Node 26.13.1 LTS instalado en `/opt/node` con autorización de Ortega (el Node 12 del sistema queda sin uso).
3. Datos del negocio que no bloquean la Etapa 1 pero sí etapas siguientes: PAC, política de devoluciones, descuentos y márgenes, datos reales del cliente, sistema operativo del servidor de sucursal.

4. Limpieza: borrar los worktrees `/root/wt/IT-001` y `/root/wt/IT-003` y las ramas `iter/IT-001-estructura-backend` e `iter/IT-003-orm-ef10`, locales y en GitHub.

Hecho: IT-001 aceptada e integrada (DEC-064); plan y decisiones D1 a D8 (DEC-061); SDK de .NET 10 en `/opt/dotnet`; reglas de agentes en la raíz; `docker compose` y `gh` instalados; rama publicada y pull request 1 abierto; proveedor de MySQL (DEC-062); salud degradada, error interno y reintentos (DEC-063).
