# Estado de la construcción

Actualizado: 2026-11-30. Lo mantiene el coordinador. `EXP/` es `refaccionarias-platform/docs/`.

## Dónde estamos

- Etapa 0 del roadmap: supuestos confirmados (DEC-058), ADR aceptados (DEC-059), especificaciones de la Etapa 1 aprobadas (DEC-060).
- Etapa 1 (cimientos): IT-001 **aceptada con condiciones por el aprobador**. Revisada sin fallos, doce criterios verificados, pull request 1 con integración continua en verde. El programador-1 está aplicando las correcciones C7 y C8; después, nueva revisión e integración continua, y aceptación de Ortega.

## Iteraciones abiertas y reservas vigentes

Un programador solo toca archivos de una reserva vigente a su nombre.

| Iteración | Programador | Rama | Worktree | Archivos o carpetas reservadas | Desde |
|---|---|---|---|---|---|
| IT-001 Estructura de la solución y cimientos del servidor — **En curso (correcciones C7 y C8 tras la aprobación con condiciones)** | programador-1 | `iter/IT-001-estructura-backend` | `/root/wt/IT-001` | `refaccionarias-platform/src/backend/**`; `refaccionarias-platform/database/**`; `.github/workflows/backend.yml`; `.gitignore`; `CLAUDE.md` (línea de comandos); `docs/iteraciones/IT-001.md` (solo la sección "Reporte del programador") | 2026-11-30 |

## Cola

Orden según SPEC-CORE-001 §11 y las dependencias entre especificaciones. Solo IT-001 tiene ficha.

| # | Iteración | Especificación | Historias | Puede ir en paralelo con |
|---|---|---|---|---|
| 1 | IT-001 Estructura del servidor (en curso) | SPEC-CORE-001, paso 1 | — | IT-002 |
| 2 | IT-002 Estructura de la aplicación web (por planear) | SPEC-CORE-001, parte del paso 7 | — | IT-001 |
| 2a | ADR-014 "Acceso a datos y migraciones" (documento; lo redacta el coordinador, lo acepta el responsable técnico) | — | — | Cualquiera |
| 2b | Espera de la base con reintentos acotados al arrancar; silenciar el ruido de registro de la salud con la base caída (por planear; DEC-063, SC-002) | SPEC-CORE-001, paso 1 | — | Por definir |
| 3 | Organización, empresa, sucursal; usuarios y sesión (por planear). **Requiere antes:** ADR-014, formato del identificador en la base y forma de las rutas | SPEC-CORE-001, pasos 2 y 3 | US-CORE-001 (parte), US-CORE-002, US-CORE-003 | Por definir |
| 4 | Permisos, canal de peticiones, aislamiento y roles semilla (por planear). Incluye el formato de error en 404 y 405 | SPEC-CORE-001, pasos 4 a 6 | US-CORE-004 | Por definir |
| 5 | Cascarón y asistente inicial (por planear) | SPEC-CORE-001, pasos 7 y 8 | US-CORE-001 (cierre) | Por definir |
| 6 | SPEC-SYN-001 y SPEC-CORE-002 (por planear) | — | US-SYN-001 a 004; US-CORE-005 a 012 | Por definir |
| — | Mantenimiento de la integración continua: licencias declaradas en archivo, paso de vulnerabilidades, acciones obsoletas y fijadas por etiqueta (por planear) | — | — | Por definir |
| — | Instalador de sucursal: ruta de migraciones, TLS, servicio del sistema (por planear; depende del sistema operativo, NFR-COM-02) | — | — | Por definir |

El detalle de cada pendiente está en `docs/iteraciones/IT-001.md`, sección "Pendientes y deuda".

## Bloqueos y pendientes para Ortega

1. **Aceptar IT-001** cuando terminen C7 y C8 y vuelva a pasar la revisión y la integración continua.
2. **Decidir antes de la iteración 3:**
   - la forma de las rutas: rutas mínimas, como están hoy, o controladores, como dicen las especificaciones;
   - si la opción de arrancar sin migrar puede existir en producción;
   - el ADR-014, incluido qué hacer si Pomelo 10 no llega a tiempo.
3. Para la aplicación web (IT-002): el servidor de trabajo tiene Node 12, que no sirve para Angular actual.
4. Datos del negocio que no bloquean la Etapa 1 pero sí etapas siguientes: PAC, política de devoluciones, descuentos y márgenes, datos reales del cliente, sistema operativo del servidor de sucursal.

Hecho: plan y decisiones D1 a D8 (DEC-061); SDK de .NET 10 en `/opt/dotnet`; reglas de agentes en la raíz; `docker compose` y `gh` instalados; rama publicada y pull request 1 abierto; proveedor de MySQL (DEC-062); salud degradada, error interno y reintentos (DEC-063).
