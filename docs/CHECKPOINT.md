# Punto de control del proyecto

Guardado el 2026-11-30 por el coordinador, a petición de Ortega, para pausar el proyecto y retomarlo después. Actualizado el mismo día para incluir el prototipo de interfaz del POS y el cambio de modelo del coordinador, después el ajuste de elevación de tarjetas del prototipo, la aprobación del prototipo (DEC-065) su incorporación al expediente (SC-003), la aceptación del ADR-014 y de la forma de las rutas (DEC-066, DEC-067), y el cierre de IT-003, cambio del ORM (DEC-069).

- Repositorio: `/root/CRM-Refaccionaria` (GitHub `OrtegaWill/CRM-Refaccionaria`, privado).
- Rama `main`: el commit que publica esta actualización, sobre `34ef304`. Igual a `origin/main` al guardarla.
- Este archivo no sustituye a los documentos que cita: los resume y dice dónde están. Si algo aquí contradice al expediente o a `docs/estado.md`, valen ellos.
- `EXP/` es `refaccionarias-platform/docs/`.

## Dónde estamos, en una frase

El expediente de ingeniería está completo y aprobado, la construcción empezó, IT-001 (cimientos del servidor) e IT-003 (cambio del ORM) están aceptadas e integradas, y **no hay ninguna iteración abierta ni ninguna historia de usuario construida todavía**. El prototipo y el Design System están aprobados (DEC-065) y en el expediente (SC-003). El ADR-014 de acceso a datos y la forma de las rutas están decididos (DEC-066, DEC-067). IT-003 cambió el ORM a Entity Framework Core 10 y está integrada (DEC-069). El siguiente paso es planear la iteración de las primeras tablas de CORE.

---

## A. Contexto del proyecto

**Objetivo general.** Plataforma empresarial modular ERP + CRM con núcleo independiente del giro. Primer escenario: refaccionaria con taller automotriz. Cliente de validación: Muelles y Tracto-Refacciones Juquilita. Local-first y on-premise: cada sucursal opera con su propio servidor aunque no haya internet.

**Alcance actual.** Catorce módulos (CORE, SYN, TER, CAT, INV, COM, VEN, POS, FIN, CRM, REP, FIS, AUT, TAL) en cuatro entregas: E1 flujo comercial en una sucursal, E2 taller, V1 y V2. Detalle en `EXP/02-requirements/SRS.md` y `EXP/07-backlog/roadmap.md`.

**Fase.** Las cinco fases de ingeniería (descubrimiento, requisitos, arquitectura, backlog, especificaciones) están aprobadas. El proyecto está en **construcción, Etapa 1 del roadmap (cimientos de E1)**.

**Actividad que se desarrollaba.** Después de cerrar IT-001, Ortega pidió un prototipo de interfaz del POS hecho con Claude Design. Quedó terminado, publicado y en el repositorio (sección B.5), y Ortega lo aprobó (DEC-065): bajo esa línea se diseña todo el sistema. Después se llevó el Design System al expediente y se redactó y aceptó el ADR-014 (DEC-066), junto con la forma de las rutas (DEC-067).

**Relación del prototipo con el resto.** No cambia la arquitectura ni el código. Aprobado, es la referencia visual oficial y entra a la construcción por la iteración de la aplicación web (IT-002), a través de especificaciones aprobadas.

**Relación con las demás fases.** La construcción sigue el método de desarrollo guiado por especificaciones (`EXP/10-sdd/metodologia-sdd.md`): solo se programa lo que tiene especificación Aprobada y plan técnico aprobado. IT-001 cubrió el paso 1 de los ocho del orden de implementación de SPEC-CORE-001. La Etapa 1 completa son las especificaciones SPEC-CORE-001, SPEC-CORE-002 y SPEC-SYN-001.

---

## B. Actividades realizadas

### B.1 Expediente de ingeniería (Fases 1 a 5)

119 documentos en `EXP/`. Índice y guía de lectura: `refaccionarias-platform/README.md`.

| Fase | Contenido | Carpetas |
|---|---|---|
| 1. Descubrimiento | Inventario, diagnóstico, brechas, contradicciones, riesgos, decisiones pendientes | `EXP/00-governance`, `EXP/01-discovery` |
| 2. Requisitos | SRS, 259 requisitos funcionales, 67 no funcionales, 112 reglas, permisos, 66 casos de uso, 73 criterios Gherkin, procesos | `EXP/02-requirements`, `EXP/03-business-processes` |
| 3. Arquitectura | Arquitectura, 13 ADR, catálogo de API, modelo de datos, fichas de 14 módulos | `EXP/04-architecture`, `EXP/05-data-model`, `EXP/06-modules` |
| 4. Backlog | 31 épicas, 157 historias, prioridades, roadmap, Definition of Ready y de Done | `EXP/07-backlog` |
| 5. SDD | 21 especificaciones, pruebas, trazabilidad, método, control de cambios, lista de liberación | `EXP/08-specifications`, `EXP/09-testing`, `EXP/10-sdd` |

### B.2 Reglas de agentes

- Cinco agentes: coordinador, programador-1, programador-2, revisor, aprobador (`.claude/agents/`).
- Regla de exclusividad: los dos programadores nunca trabajan en lo mismo ni en los mismos archivos al mismo tiempo. Texto completo en `CLAUDE.md` y en `docs/estrategia-agentes.md` §2.
- `CLAUDE.md`, `.claude/`, `.gitignore`, la estrategia y las plantillas se movieron de `CRM-Refaccionaria-arranque/` a la raíz del repositorio. En `CRM-Refaccionaria-arranque/docs/` quedan solo los dos documentos fuente de producto.
- Tres guías de reglas en `.claude/skills/` (`reglas-refaccionaria`, `catalogo-partes`, `cfdi-40`): conservan el texto de las fuentes con una nota de vigencia; no se reescribieron regla por regla.

### B.3 Iteración IT-001: estructura de la solución y cimientos del servidor

Ficha completa, con plan, reportes de los tres agentes y pendientes: `docs/iteraciones/IT-001.md`.

Qué se construyó (código en `refaccionarias-platform/src/backend/`, 87 archivos entre código y base de datos):

- Solución `Plataforma.sln` en .NET 10, con versiones de paquetes centralizadas y advertencias como errores.
- `Compartido/`: resultado y error, reloj, identificador global ordenable, declaración de módulo, ejecutor de migraciones.
- `Anfitrion.Sucursal/`: arranque, carga de módulos, correlación, registro de acceso, formato de error, verificación de que toda ruta declara su permiso.
- `Modulos/Core/`: esqueleto de cinco proyectos y la consulta de salud `GET /api/v1/core/salud`.
- `Pruebas/`: unitarias, de arquitectura y de integración con MySQL desechable.
- `refaccionarias-platform/database/migrations/core/`: carpeta de guiones, aún sin guiones de negocio.
- `.github/workflows/backend.yml`: integración continua.
- `refaccionarias-platform/src/backend/LEEME.md`: guía de arranque local.

Qué **no** se construyó: ninguna tabla de negocio, sesión, usuarios, permisos evaluados, aislamiento por empresa y sucursal, aplicación web, anfitrión central ni instalador.

Pruebas y resultados:

| Comprobación | Resultado | Quién lo comprobó |
|---|---|---|
| Compilación Release con advertencias como errores | 0 advertencias | Programador, revisor y aprobador, cada uno por su cuenta |
| Pruebas unitarias | 35 pasan | Revisor, desde copia limpia, commit `9ae1fda` |
| Pruebas de arquitectura | 135 pasan | Revisor, mismo commit |
| Pruebas de integración y migración | 35 pasan | Revisor, mismo commit |
| Los 12 criterios de aceptación de la ficha | Verificados | Revisor (1 a 10 y 12); coordinador leyó el resultado del 11 |
| Integración continua sobre la rama | En verde | Ejecución 46424417806 |
| Integración continua sobre `main` tras la fusión | En verde | Ejecución 46425615309, commit `bb3c0c0` |
| Detección de secretos sobre el historial | Sin hallazgos | Revisor e integración continua |
| Licencias de los 74 paquetes | Ninguna GPL, LGPL ni AGPL | Revisor, leyendo cada licencia |

NO VERIFICADO: la batería de pruebas no se volvió a ejecutar en local sobre `main` después de la fusión; solo corrió la integración continua de GitHub. El fragmento de PowerShell de la guía de arranque nunca se ha ejecutado. No se provocó un error 500 en el servidor real; ese caso lo cubre una prueba de integración.

### B.4 Herramientas instaladas en el servidor de trabajo

| Herramienta | Versión | Nota |
|---|---|---|
| SDK de .NET | 10.0.404 en `/opt/dotnet` | El `dotnet` del sistema es 8.0 y no sirve. Usar `export PATH=/opt/dotnet:$PATH; export DOTNET_ROOT=/opt/dotnet` |
| Docker Compose | 2.40.3 | — |
| GitHub CLI (`gh`) | 2.4.0 | Sesión iniciada como OrtegaWill. Versión antigua: no tiene `gh pr checks --watch` ni `gh run list --branch`; usar `gh run watch <id>` |
| Node | 12.22.9 | **No sirve para Angular actual.** Hay que actualizarlo antes de IT-002 |

Modelo del coordinador: fijado en Claude Opus 5.5 (`claude-opus-5-5`) en `.claude/agents/coordinador.md` y como modelo por omisión del repositorio en `.claude/settings.json` (commit `b7114a7`). Ortega también lo eligió con `/model` como su modelo por omisión.

### B.5 Prototipo de interfaz del POS y Design System

Pedido por Ortega con un prompt de diseño UX/UI completo: POS moderno de escritorio, reutilizable como lenguaje visual de toda la plataforma. Hecho con Claude Design.

- **Prototipo en línea:** https://claude.ai/artifact/Qg9RPA24nNeu3JZafQqd6o (privado: solo lo abre Ortega hasta que lo comparta desde el menú *Share*).
- **En el repositorio:** carpeta `Prototipo/` (commit `be3e961`; ajuste de tarjetas en `e60f605`). Guía de todo el contenido en `Prototipo/README.md`.

| Pantalla | Archivo | Tipo |
|---|---|---|
| POS — escritorio, con las 18 vistas pedidas | `Prototipo/project/Main.dc.html` | Interactivo, claro y oscuro |
| POS — tablet táctil | `Prototipo/project/Tablet.dc.html` | Estático |
| Móvil — precio y existencias | `Prototipo/project/Movil.dc.html` | Estático, oscuro |
| Catálogo de productos | `Prototipo/project/Catalogo.dc.html` | Interactivo |
| Clientes (CRM) | `Prototipo/project/Clientes.dc.html` | Interactivo |
| Design System | `Prototipo/project/DesignSystem.dc.html` | Estático |

| Documento | Contenido |
|---|---|
| `Prototipo/README.md` | Concepto, justificación, vistas, flujos, navegación, responsive, atajos, funciones simuladas, evaluación y segunda iteración, recomendaciones |
| `EXP/04-architecture/diseno-interfaz.md` | Design System normativo, llevado al expediente con SC-003. `Prototipo/design-system/DESIGN-SYSTEM.md` remite a él |
| `Prototipo/design-system/tokens.css` | Tokens en CSS, modo claro y oscuro |
| `Prototipo/GUIA-ANGULAR.md` | Librerías, estructura, atajos, accesibilidad y operación sin conexión en Angular |

Principales decisiones de diseño (APROBADAS con DEC-065):

- Grafito con un solo acento azul; color semántico solo para estados y siempre con texto.
- Contrastes calculados con la fórmula WCAG: todos los pares de texto superan 4.5:1.
- Búsqueda única de 52 px con el ticket fijo a la derecha.
- Venta en efectivo: `F9` y luego Enter.
- `F6` descartado por chocar con el navegador; cobrar pasa a `F9`.
- «Sin internet» no detiene la venta; solo «Sin servidor de sucursal» bloquea el cobro.
- Recomendación técnica: Angular CDK con componentes propios, sin Material, PrimeNG ni Tailwind.

Ajuste posterior, pedido por Ortega (commit `e60f605`, versión 12 del enlace):

- Tarjetas y paneles elevados con sombra en dos capas, tomando solo el estilo de tarjeta de `Prototipo/referencias/estilo-tarjetas.jpg` (imagen subida por Ortega desde GitHub).
- Nuevos tokens `--shadow-card`, `--shadow-card-hover`, `--shadow-panel` y `--shadow-panel-r`, en claro y oscuro, registrados en `tokens.css` y en el Design System (hoy `EXP/04-architecture/diseno-interfaz.md` §3.3).
- Se aplica a las tarjetas de operaciones rápidas, de la orden, de caja, de cliente y de cobro; a los contenedores de tablas; a la barra de pestañas (selector segmentado); y a las tarjetas de tablet, móvil, catálogo y clientes. Las tarjetas interactivas suben 2 px al pasar el cursor, sin movimiento con «reducir movimiento».
- El panel de venta en curso y la lista de órdenes de taller llevan solo una sombra lateral, sin esquinas redondeadas ni cambio de posición, para no alterar el layout.
- Sin cambios de colores, bordes, textos, datos, botones ni flujos. NO VERIFICADO visualmente: el coordinador no vio el resultado renderizado.

Verificación del prototipo:

- Hecho: autoevaluación con los diez criterios del prompt y una segunda iteración con cambios. Están documentadas en `Prototipo/README.md` §10.
- NO VERIFICADO:
  - el coordinador nunca vio el prototipo renderizado;
  - no se comprobó visualmente a 1366 × 768;
  - no hubo prueba con usuarios, ni con lector de pantalla, ni con escáner real.
- Todos los datos del prototipo son ficticios y no registra ninguna operación.

---

## C. Actividades terminadas

Terminadas y aprobadas por Ortega:

| Actividad | Decisión |
|---|---|
| Fase 1 del expediente | DEC-033 |
| Fases 2 a 5 del expediente, como línea base | DEC-056 |
| Reglas de agentes con dos programadores y regla de exclusividad | DEC-057, `EXP/00-governance/cambios/SC-001.md` |
| Confirmación de los supuestos DEC-035 a DEC-055 | DEC-058 |
| Aceptación de los trece ADR | DEC-059 |
| Aprobación de SPEC-CORE-001, SPEC-CORE-002 y SPEC-SYN-001 | DEC-060 |
| Plan técnico de IT-001 y decisiones técnicas D1 a D8 | DEC-061 |
| Cambio de proveedor de MySQL a Pomelo (reemplazado por DEC-066) | DEC-062 |
| Salud degradada, error interno y reintentos al arrancar | DEC-063, `EXP/00-governance/cambios/SC-002.md` |
| Iteración IT-001, aceptada e integrada (pull request 1) | DEC-064 |
| ADR-014 y rutas mínimas por módulo | DEC-066, DEC-067, SC-004 |
| Plan de IT-003 y su aceptación e integración (pull request 2) | DEC-068, DEC-069 |
| Prototipo de interfaz del POS y Design System, línea de diseño de toda la plataforma | DEC-065 |
| Design System llevado al expediente: `EXP/04-architecture/diseno-interfaz.md` | SC-003 |

Terminado pero **no** aprobado ni verificado por completo:

- Las otras dieciocho especificaciones están escritas y siguen en **Borrador**.
- Las tres guías de reglas de `.claude/skills/` solo tienen una nota de vigencia.
- Los diagramas Mermaid del expediente nunca se renderizaron: NO VERIFICADO que se dibujen bien.
- El texto de las reglas RN-01 a RN-28 nunca se contrastó contra el FRD, que no está en el repositorio (DEC-039).

Solo planeado, sin hacer: todo lo de la sección F.

---

## D. Estado actual

- **Última actividad ejecutada:** IT-003, cambio del ORM a Entity Framework Core 10.0.15 con Microting 10.0.14. Programador, revisor y aprobador; aceptada por Ortega (DEC-069); pull request 2 fusionado (`14d63c2`). Antes: ADR-014 y rutas (DEC-066, DEC-067, `9c3f101`).
- **Commits desde el cierre de IT-001** (`bb3c0c0`), todos en `origin/main`:
  - `b7114a7`: modelo del coordinador;
  - `be3e961`: prototipo;
  - `34ef304`: punto de control;
  - `075df6c`: punto de control con el prototipo;
  - `95d5741`, `4c2ff9b`, `3cf94ad`: Ortega sube la imagen de referencia `Prototipo/referencias/estilo-tarjetas.jpg` desde GitHub;
  - `e60f605`: elevación de tarjetas del prototipo;
  - `7118618`: punto de control con ese ajuste;
  - `6f5fc08`: aprobación del prototipo (DEC-065);
  - `3d03c55`: Design System en el expediente (SC-003);
  - `9c3f101`: ADR-014 y rutas mínimas (DEC-066, DEC-067, SC-004);
  - `5773993`: plan de IT-003 (DEC-068);
  - `db46612`, `ea505a0` y la fusión `14d63c2`: IT-003 (pull request 2);
  - el commit de esta actualización.
- **Últimos archivos modificados:** este archivo, `docs/estado.md`, `docs/iteraciones/IT-003.md`, DEC-069, `EXP/09-testing/matriz-trazabilidad.md` y `EXP/05-data-model/estrategia-migraciones.md` §3.1. En código (IT-003): 12 archivos de `refaccionarias-platform/src/backend/` (paquetes, `Compartido/Configuracion/`, `CoreModulo.cs`, `VerificadorArranque.cs`, pruebas y `LEEME.md`).
- **Últimos entregables:**
  - el prototipo (`Prototipo/` y el enlace de la sección B.5);
  - en código, el servidor de sucursal de IT-001 sobre Entity Framework Core 10 (IT-003), en `refaccionarias-platform/src/backend/`.
- **Iteraciones abiertas:** ninguna. **Reservas de archivos vigentes:** ninguna. **Agentes trabajando:** ninguno.
- **Pull requests abiertos:** ninguno. El 1 y el 2 están fusionados.

Cabos sueltos al guardar:

1. **Limpieza pendiente.** Siguen existiendo y ya no se usan: los worktrees `/root/wt/IT-001` y `/root/wt/IT-003`, las ramas locales y remotas `iter/IT-001-estructura-backend` e `iter/IT-003-orm-ef10`, y la rama local `expediente-ingenieria` (ya fusionada a `main`). El coordinador intentó borrar el worktree y la rama de la iteración y el sistema de permisos lo bloqueó; requiere que Ortega lo haga o lo autorice expresamente.
2. **Pregunta sin responder:** si se planean IT-002 (aplicación web) y la iteración de reintentos al arrancar.
3. **ADR-003 sin tocar:** la serie 8.4 de MySQL quedó fijada en ADR-014 (D6), como debía.
4. **Corrección del coordinador:** al proponer la forma de las rutas dijo que las tres especificaciones aprobadas no mencionaban controladores; sí los mencionaban. Por eso su cambio pasó por SC-004.

No hay ningún proceso a medias ni nada sin commit.

---

## E. Decisiones y acuerdos

Registro completo y vigente: `EXP/00-governance/registro-decisiones.md` (69 decisiones, DEC-001 a DEC-069).

### CONFIRMADO o APROBADO

- **Método:** nada se programa sin especificación Aprobada y plan técnico aprobado (DEC-032). Cinco agentes con regla de exclusividad (DEC-057). La aceptación final es humana.
- **Entregas:** E1 flujo comercial, E2 taller, con un solo diseño (DEC-036).
- **Arquitectura** (14 ADR aceptados: DEC-059 y, el ADR-014, DEC-066): monolito modular; Angular, ASP.NET Core y MySQL 8 por sucursal; mismo código en modo central, sin Laravel (DEC-037); identificador global; contratos y eventos entre módulos; inventario como libro de movimientos; orden de servicio, consumo y documento comercial como tres objetos separados (DEC-050, DEC-051).
- **Organización:** tres niveles: organización, empresa, sucursal (DEC-040).
- **Técnicas de la construcción** (DEC-061, DEC-062, DEC-066, DEC-069): .NET 10; MySQL 8.4; **Entity Framework Core 10.0.15 con `Microting.EntityFrameworkCore.MySql` 10.0.14 (MIT), construido en IT-003**, que reemplaza a Pomelo 9 porque la versión 9 del ORM quedó sin soporte el 10 de noviembre de 2026 (verificado) y Pomelo no ha publicado la 10 (verificado en NuGet); un contexto de datos por módulo con transacción compartida; identificador `BINARY(16)`; arrancar sin migrar = «solo verificar» en producción; migrar todos los módulos; migraciones como guiones SQL por módulo con ejecutor propio; xUnit, pruebas de arquitectura y MySQL desechable; GitHub Actions; detección de secretos; solución `Plataforma.sln` con código en español.
- **API** (DEC-063, DEC-067): la salud responde 200 con estado `ok` o `degradado`; el error no controlado usa el tipo `error-interno`; las rutas son rutas mínimas por módulo, declaradas una sola vez con su permiso.
- **Diseño de interfaz** (DEC-065, SC-003): el Design System, hoy en `EXP/04-architecture/diseno-interfaz.md`, y la referencia visual de `Prototipo/` son la línea de diseño de toda la plataforma: tokens, componentes, patrones, atajos y Angular CDK con componentes propios.

### DESCARTADO

- Laravel para el portal central (DEC-037).
- Modo emergencia sin servidor de sucursal, fuera del producto comprometido (DEC-038).
- Proveedor de MySQL de Oracle, por su licencia GPL-2.0 (DEC-062).
- Reparto anterior de agentes planner, developer, reviewer, explorer (DEC-023).
- Los nombres de módulo M-01 a M-26: sustituidos por los catorce módulos.

### PROPUESTO (aún sin decisión de Ortega)

- 45 requisitos funcionales, 29 reglas de negocio y 39 requisitos no funcionales que propuso el análisis sin una decisión detrás, sobre todo cifras de rendimiento y respaldo y funciones de CRM. Conteo en `EXP/02-requirements/SRS.md` §7.
- Las dieciocho especificaciones en Borrador.

### PENDIENTE

Decisiones técnicas: ninguna pendiente. Las cuatro que bloqueaban la iteración 3 quedaron resueltas el 2026-11-30 (DEC-066, DEC-067).

Datos del negocio (no bloquean la Etapa 1; sí etapas siguientes):

- PAC (DP-15). Sin él no puede aprobarse SPEC-FIS-001.
- Política de devoluciones (DP-20).
- Porcentajes de descuento, límites por rol y márgenes (DP-26).
- Datos reales del cliente y las diez preguntas sobre su taller (DP-08; `EXP/01-discovery/analisis-taller.md` §9).
- Metas de respaldo y recuperación (DP-23).
- Sistema operativo del servidor de sucursal (NFR-COM-02).
- Licenciamiento (DP-27), nombre del producto (DP-28), comisiones (DP-29), módulo M-14 (DP-31).
- Documentos de origen que nunca estuvieron en el repositorio: FRD, backlog previo, propuesta comercial (DEC-039).
- Conciliar con el cliente el taller y el calendario: la propuesta comercial vigente no incluye el taller y su sprint del 26 nov al 9 dic ya no es alcanzable.

Parámetros de las especificaciones aprobadas, por definir antes de liberar: política de contraseña, minutos de inactividad, segundo factor para administradores, autoautorización, plazo de conservación de la bitácora, tipos de terminal.

---

## F. Pendientes, por prioridad

La cola vigente está en `docs/estado.md`, sección "Cola". Los 21 pendientes de IT-001, con dónde se atiende cada uno, están en `docs/iteraciones/IT-001.md`, sección "Pendientes y deuda".

| # | Actividad | Depende de | Bloqueo |
|---|---|---|---|
| 0 | Recomendado, sin bloqueo: cronometrar una venta en el prototipo con dos o tres cajeros del cliente y validar los atajos en las cajas reales (`EXP/04-architecture/diseno-interfaz.md` §7 y §10) | — | Acceso a cajeros y cajas del cliente |
| 1 | Planear la iteración de las primeras tablas (fila 5), con el resto del ADR-014: migrar todos los módulos (D4), transacción compartida y prueba de modelo contra esquema (D2), doble declaración de rutas (DEC-067) y, como criterio obligatorio, probar que cada contexto usa la cadena normalizada | — | Ninguno |
| 3 | Planear y ejecutar la iteración de reintentos al arrancar con la base caída (cola 2b). Incluye el modo «solo verificar» (ADR-014, D5) y los menores de IT-003: mensaje agrupado para la cadena mal escrita, salida limpia en lugar del código 134, comentario largo | — | Ninguno |
| 4 | Planear y ejecutar IT-002, estructura de la aplicación web, con programador-2. Incluye tokens y componentes base del Design System aprobado (`Prototipo/GUIA-ANGULAR.md` §2.1; DEC-065) | Actualizar Node en el servidor | Node 12 no sirve |
| 5 | Iteración 3: organización, empresa, sucursal, usuarios y sesión (primeras tablas; US-CORE-001 en parte, US-CORE-002, US-CORE-003) | 1 | — |
| 6 | Iteración 4: permisos, canal de peticiones, aislamiento, roles semilla (US-CORE-004); formato de error en 404 y 405 | 5 | — |
| 7 | Iteración 5: cascarón y asistente inicial (cierra US-CORE-001) | 4 y 6 | — |
| 8 | SPEC-SYN-001 y SPEC-CORE-002 | 6 | — |
| 9 | Mantenimiento de la integración continua: licencias declaradas en archivo, paso de vulnerabilidades, acciones obsoletas | — | Ninguno |
| 10 | Aprobar las especificaciones de la Etapa 2 (terceros, catálogo, automotriz) | Datos del negocio | DP-26, DP-08 |
| 11 | Instalador de sucursal | Sistema operativo del servidor | NFR-COM-02 |
| 12 | Limpieza del worktree y de las ramas que ya no se usan | — | Autorización de Ortega |

Las actividades 3 y 4 pueden correr en paralelo, una por programador: sus archivos no coinciden.

---

## G. Continuación del trabajo

0. **En paralelo:** el prototipo está aprobado (DEC-065, https://claude.ai/artifact/Qg9RPA24nNeu3JZafQqd6o). El Design System ya está en el expediente (`EXP/04-architecture/diseno-interfaz.md`, SC-003); falta usarlo como base de IT-002. Todo cambio visual posterior se pide con solicitud de cambio y actualiza en el mismo cambio el documento, `tokens.css` y la referencia visual de `Prototipo/project/`, que se publica en el mismo enlace.
1. **Qué sigue.** Planear la iteración de las primeras tablas de CORE: organización, empresa, sucursal, usuarios y sesión (SPEC-CORE-001, pasos 2 y 3). Toma el siguiente número libre, IT-004. Incluye el resto del trabajo del ADR-014 (D2 y D4), la doble declaración de rutas y la prueba de que el contexto usa la cadena normalizada.
2. **Por qué a continuación.** Es la primera iteración con valor para el negocio. Los bloqueos técnicos ya están resueltos: ORM con soporte (IT-003), formato del identificador y forma de las rutas.
3. **Qué se necesita.**
   - `EXP/08-specifications/core/SPEC-CORE-001-organizacion-acceso.md`, pasos 2 y 3.
   - `EXP/04-architecture/adr/ADR-014-acceso-datos-migraciones.md`, D2 y D4.
   - `docs/iteraciones/IT-003.md`, «Reporte del aprobador» (pendientes), y `docs/iteraciones/IT-001.md`, «Pendientes y deuda».
   - `docs/iteraciones/PLANTILLA-IT.md`.
4. **Resultado esperado.** Ficha `docs/iteraciones/IT-004.md` con plan técnico, decisiones, archivos reservados y criterios de aceptación, presentada a Ortega.
5. **Cuándo está terminada.** Ortega aprueba el plan técnico y se lanza al programador.

En paralelo, si Ortega lo autoriza: planear IT-002 y la iteración de reintentos, cada una con su ficha y sus archivos reservados.

---

## H. Instrucciones para retomar

Pegar esto en una conversación nueva, abierta en `/root/CRM-Refaccionaria`:

```text
Retomamos el proyecto de la plataforma ERP + CRM. Actúa como coordinador.

Antes de hacer nada, lee en este orden:
1. docs/CHECKPOINT.md
2. docs/estado.md
3. CLAUDE.md
4. docs/iteraciones/IT-001.md, secciones "Reporte del aprobador" y "Pendientes y deuda"; y docs/iteraciones/IT-003.md, "Reporte del aprobador"
5. Prototipo/README.md

Después comprueba el estado real y dime si coincide con el punto de control:
- git status, git log --oneline -5, git worktree list, git branch -a
- gh pr list --state all
- que no haya iteraciones abiertas ni reservas vigentes en docs/estado.md

Dime en 10 líneas: en qué estamos, qué quedó pendiente, qué decisiones
esperan mi respuesta y cuál es el siguiente paso. No programes ni lances
agentes hasta que yo te lo indique.

El prototipo de interfaz y el Design System (Prototipo/) están
aprobados (DEC-065): son la línea de diseño de toda la plataforma.

El Design System normativo está en el expediente:
refaccionarias-platform/docs/04-architecture/diseno-interfaz.md (SC-003).

El ADR-014 (acceso a datos y migraciones) y la forma de las rutas están
aceptados (DEC-066, DEC-067). IT-003 cambió el ORM a Entity Framework
Core 10 y está integrada (DEC-069).

Frente abierto:
Planear la iteración de las primeras tablas de CORE (IT-004), con el resto
del trabajo del ADR-014 y los pendientes de IT-003.
```

Reglas y criterios que deben conservarse al retomar:

- Nada se programa sin especificación Aprobada y plan técnico aprobado. El coordinador nunca escribe código de producto.
- Los dos programadores nunca trabajan en lo mismo ni en los mismos archivos al mismo tiempo; cada iteración reserva sus archivos en `docs/estado.md`.
- Orden de cada iteración: programador → revisor (sesión distinta) → aprobador → aceptación de Ortega → fusión.
- Lo que no se pudo comprobar se reporta como "no verificado", nunca como aprobado.
- El núcleo no conoce el giro. Las dependencias van en un solo sentido: POS → VEN, COM → INV, TAL → VEN e INV, CRM → TER.
- No inventar precios, existencias, compatibilidades, políticas, PAC ni claves SAT.
- Nunca commitear secretos, credenciales ni datos fiscales o personales reales.
- Commit y push solo cuando Ortega lo pide. Lo aprobado del expediente solo cambia por solicitud de cambio (`EXP/10-sdd/control-cambios.md`).
- Ningún paquete con licencia GPL: el producto se licencia e instala en servidores de clientes.
- Usar el SDK de `/opt/dotnet`, no el del sistema.

---

## Documentos de referencia

| Para saber… | Leer |
|---|---|
| Estado y cola de la construcción | `docs/estado.md` |
| Todo sobre IT-001 | `docs/iteraciones/IT-001.md` |
| El Design System (reglas) | `EXP/04-architecture/diseno-interfaz.md` |
| El prototipo de interfaz (referencia visual) | `Prototipo/README.md` |
| Reglas de los agentes | `CLAUDE.md`, `.claude/agents/`, `docs/estrategia-agentes.md` |
| Decisiones | `EXP/00-governance/registro-decisiones.md` |
| Solicitudes de cambio | `EXP/00-governance/cambios/SC-001.md`, `SC-002.md` |
| Qué se construye y en qué orden | `EXP/07-backlog/roadmap.md` |
| Estado de cada especificación | `EXP/08-specifications/README.md` |
| Método y flujo de doce pasos | `EXP/10-sdd/metodologia-sdd.md`, `EXP/10-sdd/flujo-implementacion.md` |
| Cómo levantar el servidor | `refaccionarias-platform/src/backend/LEEME.md` |
| Plantillas | `docs/iteraciones/PLANTILLA-IT.md`, `docs/aceptacion/PLANTILLA-ACEPTACION-FASE.md`, `EXP/10-sdd/plantillas.md` |
