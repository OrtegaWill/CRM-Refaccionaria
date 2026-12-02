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
| IT-034 Autorizaciones con nombre y código de la primera PC (encadenada sobre IT-031) | programador-1 | `iter/IT-034-autorizaciones` | `/root/wt/IT-034` | `refaccionarias-platform/src/backend/`, `refaccionarias-platform/database/migrations/` | 2026-12-02 |
| IT-036 Bandeja al final de la operación (encadenada sobre IT-031) | programador-4 | `iter/IT-036-bandeja` | `/root/wt/IT-036` | `src/backend/Compartido/Datos`, `Modulos/Sincronizacion`, sus pruebas y `database/migrations/syn/` | 2026-12-02 |
| IT-037 Módulos y contratos de AUT, VEN, POS, FIN y COM (encadenada sobre IT-031) | programador-3 | `iter/IT-037-modulos` | `/root/wt/IT-037` | Solución, `ModulosDeSucursal.cs`, `Modulos/{Automotriz,Ventas,Caja,Finanzas,Compras}`, `Pruebas/Arquitectura` y las pruebas que cuentan | 2026-12-02 |
| IT-044 Cobro en el servidor (encadenada sobre IT-041) | programador-1 | `iter/IT-044-pos-cobro` | `/root/wt/IT-044` | `Modulos/Caja`, sus pruebas, `migrations/pos`, `migrations/core/0010` y los archivos de CORE de su ficha | 2026-12-02 |
| IT-039 Series de folio desde la primera instalación (encadenada sobre IT-034) | programador-1 | `iter/IT-039-series` | `/root/wt/IT-039` | `src/backend/Modulos/Core` (series y primera configuración), su migración, `instalador/` y el prefijo en `Inventarios` | 2026-12-02 |
| IT-038 Compras y crédito en la interfaz (encadenada sobre IT-033) | programador-5 | `iter/IT-038-com-fin-ui` | `/root/wt/IT-038` | `src/frontend/`: `aplicacion/src/app/{compras,credito}` y `bibliotecas/nucleo/{compras,finanzas}` | 2026-12-02 |
| IT-043 Crédito y abonos en el servidor (encadenada sobre IT-037) | programador-7 | `iter/IT-043-fin-servidor` | `/root/wt/IT-043` | `src/backend/Modulos/Finanzas`, sus pruebas y `database/migrations/fin` | 2026-12-02 |
| IT-042 Cotizaciones, cancelaciones y devoluciones en la interfaz (encadenada sobre IT-038) | programador-2 | `iter/IT-042-cot-dev-ui` | `/root/wt/IT-042` | `src/frontend/`: cotizaciones y devoluciones en `app/ventas`, `nucleo/ventas` y lo compartido, al final | 2026-12-02 |
| IT-040 Venta de mostrador en el servidor (encadenada sobre IT-037) | programador-3 | `iter/IT-040-ven-servidor` | `/root/wt/IT-040` | `src/backend/Modulos/Ventas`, contratos de `Modulos/Catalogo`, sus pruebas y `database/migrations/ven` | 2026-12-02 |
| IT-041 Caja en el servidor, primera parte (encadenada sobre IT-037) | programador-6 | `iter/IT-041-pos-servidor` | `/root/wt/IT-041` | `src/backend/Modulos/Caja`, sus pruebas y `database/migrations/pos` | 2026-12-02 |
| IT-033 Venta de mostrador y caja en la interfaz (encadenada sobre IT-032) | programador-2 | `iter/IT-033-ven-pos-ui` | `/root/wt/IT-033` | En `src/frontend/`: `aplicacion/`, `bibliotecas/`, `herramientas/`, `LEEME.md` | 2026-12-02 |
| IT-035 Hallazgos del aprobador en la interfaz (encadenada sobre IT-033) | programador-2 | `iter/IT-035-hallazgos-ui` | `/root/wt/IT-035` | En `src/frontend/`: `aplicacion/`, `bibliotecas/`, `herramientas/`, `LEEME.md` | 2026-12-02 |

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
| IT-014 Cascarón, tercera parte | programador-2 | Integrada (DEC-098 F); terminal revocada, menú por permisos, cambio de contraseña, sin inactividad; pull request 14 | 2026-11-30 |
| IT-016 Administración de CORE en la interfaz | programador-2 | Integrada (DEC-098 F); usuarios, roles, sucursales y empresa; banderas de IT-015 apagadas; pull request 15 | 2026-11-30 |
| IT-017 SYN-001a en la interfaz (PC con par de claves) | programador-2 | Integrada (DEC-098 F); detrás de `pcConParDeClaves` apagada; pull request 17 | 2026-12-01 |
| IT-015 Política de acceso completa (servidor) | programador-1 | Integrada (pull request 16) | 2026-12-01 |
| IT-019 Windows en CI y banderas de IT-015 | programador-2 | Integrada (pull request 18) | 2026-12-01 |
| IT-020 SPEC-CORE-002 en la interfaz | programador-2 | Integrada (pull request 19); detrás de la bandera `core002` | 2026-12-01 |
| IT-018 SYN-001a en el servidor | programador-1 | Integrada (pull request 20); el servidor arranca en producción con PCs reales | 2026-12-01 |
| IT-021 SPEC-CORE-002 en el servidor y bandeja de salida | programador-1 | Integrada (pull request 23) | 2026-12-01 |
| IT-022 Instalador del servidor de sucursal | programador-2 | Integrada (pull request 22); Linux y Windows | 2026-12-01 |
| IT-023 TER-001 y CAT-001 en el servidor | programador-1 | Integrada (pull request 25), tras 2 ciclos de revisión | 2026-12-02 |
| IT-024 TER-001 y CAT-001 en la interfaz | programador-2 | Integrada (pull request 24), tras 2 ciclos de revisión; `terCat` encendida | 2026-12-02 |
| IT-025 Respaldo programado y restauración | programador-2 | Integrada (pull request 26), tras 2 ciclos de revisión | 2026-12-02 |
| IT-026 Restricción por tipo de PC y pendientes del servidor | programador-1 | Integrada (pull request 27), en 1 ciclo de revisión | 2026-12-02 |
| IT-027 Restauración a prueba de bases con datos | programador-2 | Integrada (pull request 28), en 1 ciclo de revisión | 2026-12-02 |
| IT-028 Cierre de TER y CAT en el servidor | programador-1 | Integrada (pull request 30), tras 2 ciclos de revisión | 2026-12-02 |
| IT-029 Cierre de TER y CAT en la interfaz | programador-2 | Integrada (pull request 29), tras 2 ciclos de revisión | 2026-12-02 |
| IT-030 Inventarios en la interfaz | programador-2 | Integrada (pull request 31); bandera `inv` apagada hasta IT-031 | 2026-12-02 |
| IT-032 Catálogo automotriz en la interfaz | programador-2 | Integrada (pull request 32); bandera `aut` apagada hasta su servidor | 2026-12-02 |

## Cola

Orden según SPEC-CORE-001 §11 y las dependencias entre especificaciones. Ninguna de las siguientes tiene ficha todavía.

| # | Iteración | Especificación | Historias | Puede ir en paralelo con |
|---|---|---|---|---|
| 2b | Espera de la base con reintentos acotados al arrancar; silenciar el ruido de registro de la salud con la base caída; modo «solo verificar» al arrancar en producción (ADR-014, D5); de IT-003: cadena mal escrita dentro del mensaje agrupado, salida limpia en lugar del código 134 y comentario largo en `VerificadorArranque.cs` (por planear; DEC-063, SC-002, DEC-066) | SPEC-CORE-001, paso 1 | — | Por definir |
| 3b | **IT-005 Usuarios y sesión** (ficha `docs/iteraciones/IT-005.md`; plan aprobado por delegación, DEC-071; **en curso**). Tokens opacos con resumen, PBKDF2, bloqueo por intentos, puerto de dispositivo con implementación solo de desarrollo | SPEC-CORE-001, paso 3 | US-CORE-002, US-CORE-003 (servidor) | Iteración de interfaz |
| 4s | **Servidores en paralelo:** COM-001 y AUT-001, conforme se libere capacidad del servidor | IT-037 | — | Entre ellos, IT-040 e IT-041 |
| 4u | **Portal central y sincronización:** SPEC-SYN-002, 003 y 004 aprobadas (DEC-140). **No se programan hasta V1** | V1 | — | — |
| 4v | **Privilegios de la base por tabla:** dos cuentas, una para migrar y otra para operar, y la segunda sin UPDATE ni DELETE en `inv_movimiento` y `core_bitacora` (`modelo-fisico.md` §6). Hoy la aplicación tiene todos los privilegios sobre su base | IT-031 | — | Antes de usarse con el negocio |
| 4y | **Zona horaria por sucursal:** hoy vive en la empresa (`core_empresa.zona_horaria`), y dos sucursales de la misma empresa pueden estar en zonas distintas | IT-034 | — | Antes de la segunda sucursal (V1) |
| 4g | **Al integrar IT-015:** encender `contrasenaInicialGeneradaPorServidor` y `verificarParaDesbloquear`, y repetir la demo (condición del aprobador de IT-016); pedir `q` en `GET /core/usuarios` para la búsqueda. **Guía del largo de contraseña en el cliente** (C2 del aprobador de IT-014): al integrarse IT-015, decidir si la interfaz vuelve a validar de 4 a 8 o deja solo el mensaje del servidor | IT-015 | — | Menos de 1 hora; puede ir en IT-016 si IT-015 llega antes |
| 4h | **Al integrar IT-018** (condiciones del aprobador de IT-017): C1, demo de punta a punta con la bandera encendida; C2, dudas de §5 resueltas en el servidor; C3, encender `pcConParDeClaves` en producción, con dueño y fecha, antes de cualquier despliegue | IT-018 | — | — |
| 4i | **Instalador de sucursal con HTTPS local** (ADR-016 §10; C4): servidor, base, aplicación y certificado local de confianza en cada PC, para Windows y Linux. **Bloquea la demo con el cliente y E1** | ADR-016; NFR-COM-02 | — | Por planear |
| 4x | **Corte de un turno ajeno:** si un cajero se va sin cortar, nadie más puede cerrar su turno. Recomendación: que lo haga el supervisor con permiso, motivo y bitácora | Decisión de Ortega | — | IT-044 |
| 4w | **PC de la caja validada contra SYN** (T8 de SPEC-POS-001): falta el contrato en SYN | SPEC-POS-001, aprobada | — | IT-036 |
| 4l | **AUT-001 en el servidor** | AUT-001, aprobada (DEC-127) | — | IT-031 |
| 4s | **Servidor de VEN-001 y POS-001,** con programador-1 al terminar IT-031. En paralelo, con el tercer programador: AUT-001, FIN-001 y COM-001 | Aprobadas (DEC-133) | — | IT-033 |
| 4q | **Archivos de la empresa visibles en todas sus sucursales** (imágenes y documentos) | IT-028 | — | Antes de la segunda sucursal (V1) |
| 4m | **Tercer programador,** recomendado a Ortega el 2026-12-01: reservas por módulo en el backend, ajuste de `CLAUDE.md` y decisión registrada. Si en la primera ola agota el límite de uso sin ganar velocidad, se regresa a dos | IT-031 integrada | — | Aceptado (DEC-128); falta ajustar `CLAUDE.md` y las reservas por módulo |
| 4p | **Instalar sobre un MySQL existente** (menores de IT-027): avisar y pedir confirmación si la base ya tiene datos de otra sucursal o de otra aplicación; no cambiar la contraseña de un usuario que ya existe; limpiar también si llega una señal del sistema. **Mientras tanto, con el cliente se usa el MySQL que pone el instalador** | IT-027 | — | Antes de usar `--mysql existente` con un cliente |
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
