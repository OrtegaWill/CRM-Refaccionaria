# Auditoría integral de la memoria operativa (2026-12-07)

Encargo: misión «Auditoría integral y optimización de la memoria operativa» de Ortega, ejecutada por un agente del
coordinador en la rama `doc/memoria-operativa` (worktree `/root/wt/DOC-memoria`). Corte de lectura: `main` en
`403753e1` y, tras integrar DEC-246, `b5be0a0c`. Solo documentos: no se tocó código, migraciones ni decisiones.
Las cifras se obtuvieron del repositorio con `grep`, `ls` y `git` (sin compilar ni correr pruebas).
Clasificación: **CRÍTICO** (impide continuar bien una sesión), **ALTO** (errores o pérdida importante de
contexto), **MEDIO** (dificulta o duplica), **BAJO** (mejora recomendable).

## 1. Diagnóstico del estado inicial

El proyecto ya tenía un sistema de memoria en el repositorio, con buena base: `CLAUDE.md` como entrada, expediente
`EXP/` con registro de decisiones completo y sin huecos (DEC-001 a DEC-246, una fila por número), 36
especificaciones con su fila «Estado», 17 ADR, fichas por iteración, lecciones L1 a L67, skills y agentes del
proyecto. Las referencias de `CLAUDE.md` y de `.claude/` a archivos existen todas.

El problema no era la falta de documentos sino **dónde está lo vigente**:

- El estado en vivo (`docs/CHECKPOINT.md`, 1,142 líneas) cambió de convención a media vida: arriba en orden inverso
  hasta el 6-dic 15:05 y, desde el 6-dic 21:10, al final. Quien lo lee desde arriba toma un estado de 17 horas antes.
- `docs/estado.md` (cola y reservas, base de la regla de exclusividad) decía «Proyecto en pausa desde el
  2026-11-30» y «Todavía no hay ninguna historia de usuario construida»; las reservas de IT-388 a IT-406 están
  anotadas sin liberar y las de IT-407 en adelante no están.
- No había procedimiento de inicio que apuntara a los archivos reales: `coordinador.md` no lista el checkpoint
  entre sus entradas y `estrategia-agentes.md` §6.3 manda leer `estado.md`, el más atrasado.
- Varias reglas de `CLAUDE.md` y de los agentes quedaron atrás de decisiones posteriores (PAC, modo emergencia,
  número de programadores, sesión por ola).
- Ningún documento respondía «qué módulos están terminados, en curso o pendientes» con evidencia.
- Reglas de trato con Ortega vivían solo en la memoria personal de la sesión del coordinador (fuera del repositorio).

Evidencia contra el código (14 módulos, igual que `CLAUDE.md`): 426 rutas, 116 permisos y 90 migraciones `.sql`
declarados (`Pruebas/Arquitectura/Cuentas/CuentasDe*.cs`, `database/migrations/*/`). Versiones: SDK .NET 10.0.404
(`global.json`), `net10.0`, Angular 22.3, TypeScript 6.0, MySQL 8.4 en la CI.

## 2. Matriz de deficiencias

| Id | Nivel | Archivo | Problema (evidencia) | Impacto | Solución | Estado |
|---|---|---|---|---|---|---|
| C-01 | CRÍTICO | `docs/respuestas_pac_cfdiexpress` | **Versionado en el repositorio público** (commit `053a8105`, 7-dic 03:51, subido desde la web), aunque DEC-244 dice «respuestas escritas del proveedor, fuera del repositorio» y no está en `.gitignore`. Contiene 2 cadenas con forma de RFC que no son genéricas del SAT, una cifra monetaria y apartados de credenciales y contrato (no se hallaron llaves). No se repite su contenido aquí | Posible exposición de datos del proveedor o fiscales (DEC-126, DEC-128); contradice el registro | Ortega decide: confirmar si los datos son públicos; si no, retirarlo, agregarlo a `.gitignore` y, solo con su autorización, reescribir la historia | **Pendiente de Ortega** |
| C-02 | CRÍTICO | `docs/estado.md` | Encabezado «en pausa» y «sin historias construidas» (30-nov); reservas de 30-nov a 6-dic sin liberar; sin reservas de IT-407 a IT-419 | Una sesión nueva no puede aplicar la regla de exclusividad (CLAUDE.md, regla 3) ni sabe qué está en curso | Aviso de lectura en el encabezado (hecho) y regla de reserva vigente en `docs/README.md` §4. El coordinador debe sanear las secciones vivas | Mitigado; saneo pendiente del coordinador |
| C-03 | CRÍTICO | `docs/CHECKPOINT.md` | Dos convenciones de orden; §H «Instrucciones para retomar» remite a IT-014; la última entrada (04:30) no menciona la integración de PR 259 y 261 ni IT-418 e IT-419, que existen como ramas y worktrees | La sesión nueva retoma desde un punto viejo | Aviso de lectura en el encabezado y procedimiento §3 (leer el final y contrastar con `git` y `gh`) | Mitigado; propuesta de estructura en §3 |
| C-04 | CRÍTICO | `CLAUDE.md`, `.claude/agents/coordinador.md`, `docs/estrategia-agentes.md` | Sin procedimiento de inicio ni de cierre que apunte a los archivos reales; el coordinador no tiene el checkpoint entre sus entradas | Arranque inconsistente según quién retome | `docs/README.md` (nuevo) y parche aclaratorio de `CLAUDE.md` (commit aparte); texto para los agentes en §9 | Resuelto en CLAUDE.md; agentes, propuesta |
| A-01 | ALTO | `CLAUDE.md` | Contradice decisiones posteriores: «El PAC no está elegido» (DEC-244 aprueba SPEC-FIS-002 como diseño con el proveedor); «el modo emergencia no se programa hasta ADR-015 aceptado y su especificación» (ADR-015 aceptado y SPEC-SYN-005 aprobada, DEC-243); «sesión nueva del coordinador en cada ola» (DEC-186 y DEC-246); «cinco agentes / dos programadores» (DEC-141, DEC-181: hasta cuatro programadores de servidor según la última entrada del checkpoint) | Un agente puede negarse a trabajo aprobado o aplicar reglas sustituidas | Texto exacto en §9.1 (toca reglas duras y método: lo decide Ortega) | Propuesta |
| A-02 | ALTO | `.claude/agents/coordinador.md`, `docs/estrategia-agentes.md` | «Dos programadores»; «sesión nueva en cada ola»; «si no existe `estado.md`, créalo»; PAC como dato pendiente; `estrategia-agentes.md` §6.3: «No: más de dos programadores» | Igual que A-01 | Texto en §9.2 | Propuesta |
| A-03 | ALTO | `EXP/02-requirements/permisos.md` | 11 permisos declarados en el código no están en la matriz (`cat.precio.autorizar`, `com.documento_proveedor.registrar` y `.autorizar_diferencia`, `com.requisicion.registrar`, `core.respaldo.consultar`, `fin.cxp.consultar` y `.autorizar_reversa`, `fin.saldo_inicial.cargar` y `.autorizar_reversa`, `ter.tercero.bloquear` e `.inactivar`); sí están en sus especificaciones. 10 de la matriz aún no están en el código (aprobados por construir: DEC-243, SPEC-SYN-005; y `ter.tercero.fusionar`) | La matriz de roles, fuente de BR-CORE-003, no refleja lo construido | Iteración documental del coordinador: completar las filas con los roles que dicen las especificaciones (no se inventan aquí) | Pendiente del coordinador |
| A-04 | ALTO | `EXP/08-specifications/README.md` | Dice «las otras dieciocho siguen en Borrador»; todas las fichas están Aprobadas; falta SPEC-TAL-005 | Una sesión puede creer que no hay nada aprobado | Aviso en el encabezado (hecho); rehacer la tabla | Mitigado |
| A-05 | ALTO | `docs/iteraciones/IT-4nn.md` | El «Estado» de IT-400 a IT-415 sigue «En curso» aunque están integradas; IT-411 dice «sin push ni PR hasta que Ortega lo indique» y se fusionó (PR 259). Las fichas de IT-416 a IT-419 existen solo en sus ramas | No se distingue lo cerrado de lo abierto | Regla de lectura «iteración cerrada = PR fusionado» (`docs/README.md` §4) y paso de cierre 2 | Mitigado |
| A-06 | ALTO | Memoria personal del coordinador (fuera del repositorio) | Reglas sin registro en el repositorio: texto de aceptación listo para copiar; mensajes solo urgentes, decisiones y olas cerradas; no detener otras sesiones de `claude` del servidor (son de Ortega); comandos sin `cd`, `$(…)` ni heredocs (solo en L10); primera instalación en una PC Windows de Ortega; prioridad POS del 3-dic | Una sesión en otra máquina no las tendría | Registrar como DEC (texto en §9.3) | Propuesta |
| A-07 | ALTO | Servidor de trabajo | Disco al 89 % (23 GB libres); `/root/wt` ocupa 80 GB con unos 285 worktrees; 400 ramas ya integradas | Corridas o sesiones que fallen por disco | Limpieza de worktrees integrados (acción destructiva: autorización de Ortega) | Pendiente de Ortega |
| M-01 | MEDIO | `EXP/07-backlog/roadmap.md` | «Estado: PROPUESTO» aunque la Fase 4 se aprobó (DEC-056); sin avance; el plan vigente (`docs/plan-19-dic/`) no aparecía en `CLAUDE.md` | Plan real difícil de encontrar | Aviso en el encabezado (hecho) e índice | Resuelto |
| M-02 | MEDIO | — | Ningún documento daba el estado por módulo con evidencia | Preguntas 5 a 10 sin respuesta directa | `docs/estado-por-modulo.md` (nuevo) | Resuelto |
| M-03 | MEDIO | Registro, DEC-237 y DEC-238 | DEC-237 deja V1-c para una segunda entrega; DEC-238 aprueba V1-c y hay iteraciones V1-c en curso (IT-412, IT-417, IT-418). No es contradicción formal, pero ningún documento dice el alcance vigente al 19-dic | Duda sobre qué entra | Una línea del coordinador o de Ortega que lo fije | Pendiente de Ortega |
| M-04 | MEDIO | `docs/estado.md` §Cola, `docs/hallazgos/` (35), `docs/cierre-e1/pendientes-para-cerrar.md` | Problemas conocidos dispersos; la Cola tiene entradas del 30-nov sin estado | Trabajo duplicado o perdido | No crear `KNOWN_ISSUES.md`: sanear la Cola con columna de estado y que apunte a hallazgos | Propuesta |
| M-05 | MEDIO | `docs/` (39 entradas en la raíz) | Hojas de decisiones y planes vencidos sin marca de histórico | Lectura de material sustituido | Mapa de vigencia en `docs/README.md` §2 | Resuelto |
| M-06 | MEDIO | `refaccionarias-platform/README.md` | «Estado del expediente (2026-11-30)», «21 especificaciones», «13 ADR» (hay 36 y 17) | Cifras viejas | Actualizar las cifras o remitir al índice | Propuesta |
| M-07 | MEDIO | `docs/control-uso-sesion.md` | Título DEC-171 (sin efecto por DEC-210); no decía cómo rotar | Confusión de vigencia | Remisión a DEC-246 en el encabezado (hecho) | Resuelto |
| M-08 | MEDIO | `docs/lecciones.md` | Formato mixto (tabla hasta L24, después lista) | Más costoso de leer | Unificar al cerrar ola | Propuesta |
| B-01 | BAJO | `registro-decisiones.md` | Encabezado «Versión 0.1 — 2026-11-29 … Ninguna fue tomada por el equipo» | Desorienta | Actualizar el encabezado | Propuesta |
| B-02 | BAJO | `CLAUDE.md` | No da versiones (.NET 10.0.404, Angular 22.3, TypeScript 6.0, MySQL 8.4) | Hay que buscarlas | Una línea en «Stack» | Propuesta |
| B-03 | BAJO | Raíz | `CRM-Refaccionaria-arranque/` y `__MACOSX/` (31 archivos) | Ruido | Marcados como históricos en el índice; borrarlos, decisión de Ortega | Propuesta |
| B-04 | BAJO | `.claude/settings.json` | Sin ganchos; el inicio depende de que la sesión lea `CLAUDE.md` | — | Opcional: gancho `SessionStart` que imprima la última entrada del checkpoint (configuración: decide Ortega) | Propuesta |
| B-05 | BAJO | `.claude/skills/pruebas-y-ci` | Una sola mención a la CI por módulo (DEC-242) | — | Revisar la skill al cerrar la ola | Propuesta |

## 3. Estructura documental propuesta (sin duplicar)

| Rol sugerido por la misión | Se cubre con | Decisión |
|---|---|---|
| Punto de entrada | `CLAUDE.md` | Se mantiene; se le agrega la sección de inicio y cierre (parche aclaratorio) |
| PROJECT_CONTEXT | `refaccionarias-platform/README.md` + `EXP/` | No se crea: ya existe |
| PROJECT_STATUS | `docs/estado-por-modulo.md` (foto por ola) + última entrada de `docs/CHECKPOINT.md` (en vivo) | Se crea solo el primero |
| SESSION_HANDOFF | Nota de relevo al final de `docs/CHECKPOINT.md` | No se crea; propuesta: separar el historial |
| DECISIONS | `EXP/00-governance/registro-decisiones.md` | No se crea |
| KNOWN_ISSUES | `docs/estado.md` §Cola y `docs/hallazgos/` | No se crea; se propone sanear la Cola |
| ROADMAP | `EXP/07-backlog/roadmap.md` (orden) + `docs/plan-19-dic/` (fechas) | No se crea |
| Índice y procedimientos | `docs/README.md` | Se crea |

Propuesta de estructura para el checkpoint (la aplica el coordinador cuando convenga, sin perder historia):
mover las entradas anteriores al 7-dic a `docs/checkpoint-historial/2026-12.md` y dejar en `docs/CHECKPOINT.md`
solo: (1) una cabecera fija «Ahora» de diez líneas (integrado hasta, en CI, en curso con worktree, siguiente paso,
pendientes de Ortega), reescrita en cada cambio de estado; (2) las entradas del día, al final. Igual para
`docs/estado.md`: una tabla única de iteraciones abiertas (iteración, programador, rama, worktree, reservas) que se
reescribe y no se apila.

## 4. Archivos actualizados

| Archivo | Cambio |
|---|---|
| `CLAUDE.md` | Commit aparte, revertible: archivos de operación completos y sección «Inicio y cierre de sesión» que remite a `docs/README.md` y DEC-246. No cambia reglas |
| `docs/CHECKPOINT.md` | Solo un aviso de lectura bajo el título |
| `docs/estado.md` | Encabezado: quita «en pausa» y avisa dónde están las reservas vigentes. Contenido vivo intacto |
| `docs/control-uso-sesion.md` | Remisión a DEC-246 |
| `EXP/08-specifications/README.md` | Aviso de estado real en el encabezado |
| `EXP/07-backlog/roadmap.md` | Estado del encabezado (DEC-056) y remisión al plan vigente |

## 5. Archivos nuevos

| Archivo | Propósito y por qué no basta uno existente |
|---|---|
| `docs/README.md` | Índice de una fuente por tipo, mapa de vigencia de `docs/`, procedimiento de inicio (12 pasos), rotación (DEC-246), cierre (13 pasos), reglas de interpretación y de calidad. No guarda estado, así que no compite con el checkpoint |
| `docs/estado-por-modulo.md` | Estado verificable por módulo (cifras del código, integrado, en curso, pendiente, aceptado). Ningún archivo lo tenía; se actualiza por ola, no cada 20 minutos |
| `docs/auditoria-memoria-2026-12-07.md` | Este informe |

Nada se eliminó ni se trasladó.

## 6. Instrucciones definitivas de inicio de sesión

`docs/README.md` §3, en resumen: `CLAUDE.md` → `docs/README.md` → (contexto del producto si hace falta) →
`docs/estado-por-modulo.md` y la **última** entrada del checkpoint → nota de relevo y confirmar su último punto →
ficha y especificación de la actividad → DEC citados y los diez últimos → pendientes de Ortega → estado real
(`git log -15 main`, `gh pr list`, worktrees de lo «en curso») → `git status` → siguiente actividad autorizada →
resumen breve. Si documento y código discrepan, se registra la evidencia antes de cambiar nada.

## 7. Instrucciones definitivas de cierre y de rotación

Rotación: DEC-246 (`docs/README.md` §5). Cierre: `docs/README.md` §6, trece pasos que terminan en una entrada al
final del checkpoint con motivo de la rotación, último punto exacto, siguiente paso exacto y lo que no debe
repetirse; reservas liberadas en `estado.md`; decisiones al registro; estado por módulo al cerrar ola.

## 8. Resultado de la prueba de continuidad

Dos vueltas con un agente de solo lectura nuevo, sin contexto, limitado a la rama (`32162100` en la segunda),
con 25 preguntas (las 24 de la misión y «cuándo y cómo rotar»).

| Vuelta | Respondidas | Parciales | No se puede | Correcciones entre vueltas |
|---|---|---|---|---|
| 1 | 15 | 10 | 0 | Este informe no estaba en la rama aún (se citaba); el paso 9 apuntaba a una ruta fija; faltaba dónde buscar pruebas y la regla de la siguiente actividad con checkpoint atrasado; cifras viejas en `refaccionarias-platform/README.md` |
| 2 | 16 | 8 | 1 (19, punto exacto de interrupción) | — (máximo de dos vueltas) |

Lo que **sí** recupera una sesión nueva: qué es, alcance, arquitectura, versiones, módulos, qué está en curso
(cruzando `git` y `gh` como manda §3), pendientes por módulo, especificaciones aprobadas, decisiones, restricciones,
agentes, criterio de terminado y **cuándo y cómo rotar (DEC-246), respondida en las dos vueltas**.

Lo que **no** recupera, y por qué:
- **Punto exacto de interrupción (19) y siguiente actividad única (20):** la última entrada del checkpoint es de las
  04:30 y va atrás de `git` (no registra PR 259, 261 ni 262, ni IT-418 e IT-419). Es contenido vivo del coordinador:
  se resuelve con la primera nota de relevo bajo DEC-246 (`docs/README.md` §6).
- **Lista única de errores y de pruebas pendientes (15, 17):** dispersa (M-04).
- **Alcance vigente al 19-dic (2):** M-03, decisión de Ortega.
- Hallazgo nuevo de la prueba: `docs/CHECKPOINT.md` §H «Instrucciones para retomar» todavía remite a IT-014 (se suma a C-03).
- `docs/estado-por-modulo.md` quedó atrás en minutos: PR 262 (IT-416) se integró después de su corte. Es esperado
  en una foto por ola; el procedimiento §3 obliga a cruzarla con `git`.
- La sesión nueva señaló el choque entre `CLAUDE.md` (relevo a las 70 llamadas, DEC-151, y sesión nueva por ola) y
  DEC-246. El relevo por llamadas es de los agentes y no del coordinador, pero el texto se presta a confusión: va en §9.1.

## 9. Pendientes que requieren a Ortega (texto propuesto)

### 9.1 `CLAUDE.md` (reglas duras y método)

- Regla dura 9, sustituir «El PAC no está elegido: no inventarlo.» por: «El proveedor de timbrado y el diseño de su
  integración están aprobados (DEC-244, SPEC-FIS-002 como diseño); el timbrado real sigue excluido hasta que Ortega
  lo autorice: no inventar credenciales, claves SAT ni datos fiscales.»
- «Qué NO construir», sustituir el paréntesis del modo emergencia por: «(El modo emergencia está aprobado para V2:
  ADR-015 y SPEC-SYN-005, DEC-243.)»
- «Agentes», primera línea: «Cinco tipos de agente; el número de programadores en paralelo lo fija el coordinador
  (DEC-141, DEC-181) dentro de los límites físicos del servidor.»
- «Método de trabajo», punto 13: sustituir «Relevo a las 70 llamadas» por «Relevo de un agente a las 70 llamadas» y
  «y sesión nueva del coordinador en cada ola» por «y rotación de la sesión del coordinador según DEC-246».
- «Stack», agregar: «Versiones: SDK .NET 10.0.404 (`global.json`), Angular 22, TypeScript 6, MySQL 8.4 en la CI.»

### 9.2 Agentes

- `coordinador.md` «Entradas»: agregar al principio «`docs/README.md` (índice e inicio de sesión) y la última
  entrada de `docs/CHECKPOINT.md`»; sustituir «Si no existe, tu primer trabajo es crearlo» por «Si no refleja las
  ramas abiertas, sanéalo antes de lanzar»; en DEC-151, sustituir «sesión nueva en cada ola» por «rotación según
  DEC-246»; en «Reglas», quitar «PAC» de los datos pendientes; «Dos programadores» → «Programadores».
- `estrategia-agentes.md` §6.3: marcar como sustituidas «No: más de dos programadores» (DEC-141, DEC-181) y la
  instrucción de retomar con `estado.md` (sustituida por `docs/README.md` §3).

### 9.3 Reglas de la memoria personal que deberían registrarse como DEC

> Registra como decisión, con fecha de hoy, las reglas de trato que ya aplica el coordinador: (1) toda petición de
> aceptación termina con el texto exacto listo para copiar; (2) a Ortega solo se le escribe con detalle por algo
> urgente, una decisión suya o una ola cerrada; el estatus lo pide él; (3) las otras sesiones de `claude` del
> servidor son de Ortega y nunca se detienen; (4) los comandos van sin `cd`, `$(…)` ni heredocs, con guiones en el
> scratchpad; (5) la primera instalación de prueba es en una PC con Windows de Ortega. No acepto con esto ningún
> otro punto.

(La prioridad POS del 3-dic parece vencida por el plan del 19-dic: confirmar si sigue.)

### 9.4 Otros

- C-01: decidir qué se hace con `docs/respuestas_pac_cfdiexpress` (y si se reescribe la historia).
- A-07: autorizar la limpieza de worktrees y ramas ya integradas.
- M-03: fijar en una línea el alcance vigente al 19-dic (¿V1-c entra?).
- B-03 y B-04: borrar el paquete de arranque y `__MACOSX/`; gancho `SessionStart` opcional.

Para el coordinador (no requieren a Ortega): sanear `estado.md` (C-02), completar `permisos.md` (A-03), rehacer la
tabla del índice de especificaciones (A-04), cifras de `refaccionarias-platform/README.md` (M-06) y la estructura
del checkpoint (§3).

## 10. Conclusión

**Preparación documental: suficiente para orientarse, no todavía para retomar sin preguntar.** Con los cambios
de esta rama, una sesión nueva entra por `CLAUDE.md`, encuentra el índice, sabe qué leer, qué vale más que qué y
cuándo rotar, y reconstruye lo que está en curso desde `git`. **No se declara cumplido el criterio de aceptación de la
misión**, porque la prueba no fue del todo satisfactoria: falta el punto exacto de interrupción. Para cerrarlo hace
falta, en este orden: (1) que el coordinador escriba la primera nota de relevo bajo DEC-246 al final del checkpoint y
sanee `docs/estado.md` (C-02, C-03); (2) que Ortega decida C-01, A-01, A-06, A-07 y M-03; (3) repetir la prueba de §8.
