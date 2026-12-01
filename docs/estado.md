# Estado de la construcción

Actualizado: 2026-11-30. Lo mantiene el coordinador. `EXP/` es `refaccionarias-platform/docs/`.

**Proyecto en pausa desde el 2026-11-30.** Punto de control para retomarlo: `docs/CHECKPOINT.md`. Prototipo de interfaz del POS y Design System (`Prototipo/`) aprobados como línea de diseño de toda la plataforma (DEC-065). Design System normativo en el expediente: `refaccionarias-platform/docs/04-architecture/diseno-interfaz.md` (SC-003).

## Dónde estamos

- Etapa 0 del roadmap: supuestos confirmados (DEC-058), ADR aceptados (DEC-059), especificaciones de la Etapa 1 aprobadas (DEC-060).
- Etapa 1 (cimientos), todas el 2026-11-30: **IT-001** (DEC-064, pull request 1), **IT-003** (DEC-069, pull request 2: Entity Framework Core 10) e **IT-004** (DEC-072, pull request 4: primeras tablas `core_organizacion`, `core_empresa`, `core_sucursal`) aceptadas e integradas. El servidor de sucursal arranca, responde su salud y queda vigilado por pruebas de arquitectura, migraciones repetibles e integración continua. Todavía no hay ninguna historia de usuario construida.

## Iteraciones abiertas y reservas vigentes

**Pausa levantada (DEC-098).** Aceptación por tanda y aprobador según el riesgo. Un programador solo toca archivos de una reserva vigente a su nombre. **Delegación vigente (DEC-071 y DEC-076):** los planes técnicos que genera el coordinador quedan aprobados y se lanzan sin pedir aprobación; lo técnico menor lo decide el coordinador y lo informa (A); una recomendación de negocio sin respuesta en el siguiente mensaje se adopta por omisión, marcada y revisable, salvo dinero, datos reales, lo fiscal o lo que ve el cliente (B); aceptaciones y preguntas van agrupadas por tanda (D). La aceptación final de cada iteración sigue siendo de Ortega, con respuesta expresa.

| Iteración | Programador | Rama | Worktree | Archivos o carpetas reservadas | Desde |
|---|---|---|---|---|---|
| IT-014 Cascarón, tercera parte (terminal revocada, menú por permisos, cambio de contraseña) | programador-2 | `iter/IT-014-cascaron-permisos` | `/root/wt/IT-014` | En `src/frontend/`: `aplicacion/`, `bibliotecas/nucleo/`, `LEEME.md` | 2026-11-30 |

## Iteraciones cerradas

| Iteración | Programador | Resultado | Cierre |
|---|---|---|---|
| IT-001 Estructura de la solución y cimientos del servidor | programador-1 | Aceptada; 12 criterios verificados; 21 pendientes registrados en su ficha | 2026-11-30 |
| IT-003 Cambio del ORM a Entity Framework Core 10 | programador-1 | Aceptada (DEC-069); 11 criterios verificados; EF Core 10.0.15 y Microting 10.0.14; pull request 2 | 2026-11-30 |
| IT-004 Primeras tablas: organización, empresa y sucursal | programador-1 | Aceptada (DEC-072); 13 criterios; `core/0001`; transacción compartida; rutas declaradas una vez; pull request 4 | 2026-11-30 |
| IT-002 Estructura de la aplicación web y base del Design System | programador-2 | Aceptada (DEC-074); 13 criterios; SC-005 opción B; pull request 3 | 2026-11-30 |
| IT-007 Mantenimiento de la integración continua del servidor | programador-2 | Aceptada (DEC-077); pendientes 13–15 de IT-001 resueltos; pull request 6 | 2026-11-30 |
| IT-006 Componentes de interfaz | programador-2 | Aceptada (DEC-078); búsqueda, tabla, panel, diálogo; SC-006; pull request 5 | 2026-11-30 |
| IT-008 Prueba intermitente del registro de acceso | programador-2 | Aceptada (DEC-078); pull request 8 | 2026-11-30 |
| IT-009 Mantenimiento de la integración continua (segunda parte) | programador-2 | Aceptada (DEC-082); gitleaks por rango, digest, acciones por SHA, auditoría npm; pull request 9 | 2026-11-30 |
| IT-005 Usuarios y sesión | programador-1 | Aceptada (DEC-083); tras rechazo, 2.ª revisión y aprobador; pull request 7 | 2026-11-30 |
| IT-010 Componentes de interfaz (segunda parte) | programador-2 | Aceptada (DEC-084); selector, segmentado, pestañas, contador, notificación; pull request 10 | 2026-11-30 |
| IT-012 Cascarón de la aplicación web | programador-2 | Aceptada (DEC-089); sesión en memoria, atajos, conexión, inactividad, paleta, SC-007; pull request 11 | 2026-11-30 |
| IT-013 Cascarón, segunda parte (reautenticación) | programador-2 | Aceptada (DEC-090); estado de reautenticación, confirmación del cierre y pantalla de cambio de contraseña; pull request 12 | 2026-11-30 |
| IT-011 Canal de peticiones, permisos y administración de CORE | programador-1 | Integrada sin esperar a Ortega (DEC-098 F); su aceptación va en bloque con SPEC-CORE-001; pull request 13 | 2026-11-30 |

## Cola

Orden según SPEC-CORE-001 §11 y las dependencias entre especificaciones. Ninguna de las siguientes tiene ficha todavía.

| # | Iteración | Especificación | Historias | Puede ir en paralelo con |
|---|---|---|---|---|
| 2b | Espera de la base con reintentos acotados al arrancar; silenciar el ruido de registro de la salud con la base caída; modo «solo verificar» al arrancar en producción (ADR-014, D5); de IT-003: cadena mal escrita dentro del mensaje agrupado, salida limpia en lugar del código 134 y comentario largo en `VerificadorArranque.cs` (por planear; DEC-063, SC-002, DEC-066) | SPEC-CORE-001, paso 1 | — | Por definir |
| 3b | **IT-005 Usuarios y sesión** (ficha `docs/iteraciones/IT-005.md`; plan aprobado por delegación, DEC-071; **en curso**). Tokens opacos con resumen, PBKDF2, bloqueo por intentos, puerto de dispositivo con implementación solo de desarrollo | SPEC-CORE-001, paso 3 | US-CORE-002, US-CORE-003 (servidor) | Iteración de interfaz |
| 4p | **Política de acceso del negocio** (DEC-085, SC-008), por planear después de IT-011 porque comparte CORE: contraseñas de 4 a 8 caracteres sin nombre de usuario ni comunes y sin repetir la última; contraseña temporal de 48 horas; 3 bloqueos en un día obligan a desbloqueo del administrador; acceso de 10 horas sin renovación más allá; informar los intentos restantes y una ruta que solo verifique la contraseña para desbloquear (DEC-088 b); la ruta de cambio de contraseña (hasta entonces, toda cuenta nueva nace con `debe_cambiar_contrasena = 1` y queda detenida en la pantalla de cambio); la vida del acceso pasa de 12 h de prueba a 10 h; DEC-099 (8 a 11): alcance de toda la empresa para administrar, impedimentos de baja siempre, reactivar reinicia los intentos, restablecer contraseña con temporal de 48 h; **primero la regla de los usuarios huérfanos (A del aprobador) antes de la ruta para restablecer contraseñas**; el alcance de la asignación con control de escalada; menores de IT-011: los huérfanos sembrados y el usuario inalcanzable cuando su creador deja la empresa; el nombre de acceso repetido que revela existencia | SPEC-CORE-001 §8, §9 y §12 | US-CORE-002, US-CORE-003 | Iteración de interfaz |
| 4s | **SYN-001a, terminales por par de claves** (DEC-094, SC-010, ADR-016): PCs, activación, prueba de posesión, validación en el canal, suspender y revocar, tipos de terminal, administración y comando de la primera PC; HTTPS local. Sustituye la terminal de desarrollo. Después, SYN-001b (bandeja de salida) tras SPEC-CORE-002 | SPEC-SYN-001 (con SC-010) | US-SYN-001 a 004 | Ninguno (ADR-016 firmado y tipos de terminal confirmados, DEC-095); se lanza al terminar la pausa |
| 4e | **Modo emergencia** (DEC-093, SC-009): ADR-015, que acepta Ortega; definir la entrega; especificación propia; ajustes a SPEC-SYN-001 | ADR-015 | — | Diseño; depende del central (V1) y de la sincronización |
| 4c | **Cascarón, segunda parte** (DEC-088 a; la reautenticación la entrega IT-013). **Lo primero, antes de que el POS maneje dinero:** la terminal revocada (403) no descarta lo capturado: la pantalla queda bloqueada con el aviso de terminal no autorizada (DEC-090). Y la carrera de cierre (la sesión revive si se cierra con la reautenticación en vuelo; viene de `desbloquear`). Retirar el bloqueo por inactividad y su servicio; el bloqueo manual se queda (DEC-092). Le quedan además los menores del revisor de IT-013: la carrera de cierre con la reautenticación en vuelo, el vencimiento inmediato sin cabecera `Date`, las pruebas de M23, M24 y M27, y la bandera de cambio de contraseña. Por planear después de IT-012: al vencer la sesión, reautenticación sin perder lo capturado; mostrar intentos restantes al desbloquear; menú real con `GET /core/sesiones/permisos` (IT-011); servir la aplicación desde el servidor de sucursal; **pantalla de cambio de contraseña obligatorio** cuando el servidor marque `debeCambiarContrasena` (DEC-085, 1; hoy la marca se recibe y no se usa), que depende de la ruta de cambio de contraseña de 4p; nota en el LEEME de que `ng serve` escucha en `localhost` y no en `127.0.0.1` | SPEC-CORE-001, paso 7 | US-CORE-003 | Política de acceso |
| 4w | **Integración continua en Windows** (NFR-COM-02, DEC-085): compilar y probar el servidor en un ejecutor Windows y verificar la zona horaria IANA con `InvariantGlobalization` | — | — | Cualquiera sin `.github/` en común |
| 4 | Permisos, canal de peticiones, aislamiento y roles semilla (por planear). Incluye el formato de error en 404 y 405, las rutas de administración y la operación de baja definitiva de sucursal (DEC-075) | SPEC-CORE-001, pasos 4 a 6 | US-CORE-004 | Por definir |
| 5 | Cascarón y asistente inicial (por planear) | SPEC-CORE-001, pasos 7 y 8 | US-CORE-001 (cierre) | Por definir |
| 6 | SPEC-SYN-001 y SPEC-CORE-002 (por planear) | — | US-SYN-001 a 004; US-CORE-005 a 012 | Por definir |
| — | **IT-007 Mantenimiento de la integración continua del servidor** (ficha `docs/iteraciones/IT-007.md`; **aceptada e integrada**, DEC-077). Pendientes 13 a 15 de IT-001 | — | — | IT-005, IT-006 |
| — | Instalador de sucursal: ruta de migraciones, TLS, servicio del sistema (por planear; depende del sistema operativo, NFR-COM-02) | — | — | Por definir |

El detalle de cada pendiente está en `docs/iteraciones/IT-001.md`, sección "Pendientes y deuda".

## Bloqueos y pendientes para Ortega

1. **Resuelto el 2026-11-30:** ADR-014 aceptado (DEC-066) y su cambio de ORM construido en IT-003 (DEC-069): Entity Framework Core 10 con el proveedor de Microting; arrancar sin migrar es «solo verificar» en producción; identificador en `BINARY(16)`. Rutas mínimas por módulo (DEC-067, SC-004). Siguiente paso: planear la iteración 3.
2. Pendientes de herramientas del frontend (de IT-009): `auditoria.mjs` usa `new URL().pathname`, que falla con rutas con espacios o en Windows, y la caducidad de las excepciones se mide en hora universal. Se atienden en el próximo cambio de `herramientas/`. Regla para fusionar IT-005: siempre con un commit de fusión, nunca con rebase, porque `.gitleaksignore` depende del SHA `b94facb`.
3. Para la aplicación web (IT-002): **resuelto** el 2026-11-30, Node 26.13.1 LTS instalado en `/opt/node` con autorización de Ortega (el Node 12 del sistema queda sin uso).
3. Datos del negocio que no bloquean la Etapa 1 pero sí etapas siguientes: PAC, política de devoluciones, descuentos y márgenes, datos reales del cliente, sistema operativo del servidor de sucursal.

4. Limpieza: borrar los worktrees `/root/wt/IT-001` y `/root/wt/IT-003` y las ramas `iter/IT-001-estructura-backend` e `iter/IT-003-orm-ef10`, locales y en GitHub.

Hecho: IT-001 aceptada e integrada (DEC-064); plan y decisiones D1 a D8 (DEC-061); SDK de .NET 10 en `/opt/dotnet`; reglas de agentes en la raíz; `docker compose` y `gh` instalados; rama publicada y pull request 1 abierto; proveedor de MySQL (DEC-062); salud degradada, error interno y reintentos (DEC-063).
