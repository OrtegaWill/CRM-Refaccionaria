# Memoria operativa del proyecto: índice, inicio y cierre de sesión

Creado el 2026-12-07 (auditoría de memoria, `docs/auditoria-memoria-2026-12-07.md`).
Lo mantiene el coordinador. `EXP/` es `refaccionarias-platform/docs/`.
Este archivo **no guarda estado**: dice dónde está cada cosa y en qué orden
leerla. Si algo aquí contradice a `CLAUDE.md` o al expediente, mandan ellos
y se avisa al coordinador.

## 1. Una fuente por tipo de información

| Necesito saber… | Fuente única | Notas de lectura |
|---|---|---|
| Reglas obligatorias, stack, roles, método | `CLAUDE.md` | Punto de entrada. Las precisiones posteriores viven en el registro de decisiones |
| Qué es el producto, alcance y requisitos | `refaccionarias-platform/README.md`, `EXP/02-requirements/` | El README resume las cinco fases |
| Arquitectura, módulos y fronteras | `EXP/04-architecture/arquitectura-modular.md`, `EXP/04-architecture/adr/` (ADR-001 a 017) | |
| Decisiones (DEC-nnn) | `EXP/00-governance/registro-decisiones.md` | Una fila por decisión; la más reciente manda sobre la que dice sustituir |
| Especificaciones y su estado | La fila «Estado» de cada `EXP/08-specifications/<área>/SPEC-…md` | El índice `EXP/08-specifications/README.md` puede ir atrasado: manda la ficha |
| Orden de etapas | `EXP/07-backlog/roadmap.md` | Orden por dependencias, sin fechas |
| Plan y fechas vigentes | `docs/plan-19-dic/resumen.md` y `plan.md` (DEC-237) | Sustituye en fechas a `plan-terminacion.md` y a los planes POS |
| Estado en vivo, última actividad, siguiente paso, pendientes de Ortega | `docs/CHECKPOINT.md` | **La entrada más reciente está al final del archivo** (desde el 2026-12-06 21:10); las secciones de arriba son historial |
| Reservas de archivos de iteraciones abiertas | `docs/estado.md` + ficha de cada iteración | Ver §4, regla 3: comprobar contra `git` |
| Estado por módulo (construido, en curso, aceptado) | `docs/estado-por-modulo.md` | Foto con evidencia; se actualiza al cerrar cada ola |
| Plan técnico de una iteración | `docs/iteraciones/IT-nnn.md` | La ficha de una iteración abierta puede vivir solo en su rama `iter/IT-nnn-*` hasta integrarse |
| Problemas conocidos y deuda | `docs/estado.md` §Cola, `docs/hallazgos/`, `docs/cierre-e1/pendientes-para-cerrar.md` | Sin lista única todavía (hallazgo M-04 de la auditoría): leer las tres |
| Pruebas hechas y pendientes | Por PR: `gh pr checks <n>`; por iteración: su ficha; para cerrar E1: `docs/cierre-e1/estado-del-cierre-e1.md` y `pendientes-para-cerrar.md`; método de CI: DEC-242 | La batería completa la corre la CI (CLAUDE.md, método 6) |
| Lecciones y costos | `docs/lecciones.md` | L1 a L75, más las entradas fechadas sin número |
| Actas internas de aprobación y auditorías | `docs/aceptacion/` | Son del aprobador; **no** son la aceptación de Ortega ni del cliente |
| Cómo compilar, probar y leer la CI | `.claude/skills/pruebas-y-ci/SKILL.md`, `refaccionarias-platform/src/backend/LEEME.md` | |
| Cómo se hace un módulo o una pantalla | Skills `modulo-backend` y `pantalla-frontend` | |
| Guiones del coordinador (lanzar, subir, revisar, integrar) | `docs/herramientas/` | `antes-de-lanzar.sh`, `antes-de-subir.sh`, `antes-de-revisar.sh`, `ver-pr.sh`, `armar-tanda.sh` |
| Roles y carriles de agentes | `.claude/agents/*.md`, `docs/control-uso-sesion.md` (carriles, DEC-180) | `docs/estrategia-agentes.md` es el diseño original: ver §3 |
| Política de productividad y paralelismo (MP-OIR, DEC-249) | `docs/politica-mp-oir.md` | `CLAUDE.md` (Reglas operativas) |

## 2. Mapa de vigencia de `docs/`

| Vigentes (se consultan) | Históricos (solo para rastrear una decisión) |
|---|---|
| `CHECKPOINT.md`, `estado.md`, `iteraciones/`, `lecciones.md`, `plan-19-dic/`, `cierre-e1/`, `propuestas/` (borradores para Ortega), `borradores/`, `herramientas/`, `guias/` (guías del operador: configuración inicial, lista de verificación, prueba del central, portal), `hallazgos/`, `enmiendas/`, `aceptacion/`, `guia-*.md`, `procedimiento-caida-del-servidor.md`, `cuestionario-*.md`, `notas-de-version-E1.md`, `estado-por-modulo.md`, `cola-de-trabajo.md` (CLAUDE.md), `politica-control-horario.md` (CLAUDE.md), `estrategia-avance.md` y `estrategia-trabajo-nocturno.md` (citadas por la cola), `pendientes-por-construir.md` y `pendientes-por-modulo-y-plan-de-reparto-2026-12-22.md` (citadas por la cola), `preparacion-instalacion-prueba.md` (IT-1339), `relevo-refac4.md` (relevo más reciente), `cola-manual-usuario-2026-12-28.md`, `cola-licencias-emision-2026-12-28.md`, `cola-taller-encendido-2026-12-28.md` y `guion-aceptacion-ortega-2026-12-23.md` (por confirmar con el coordinador) | `hoja-de-decisiones-2026-12-04.md`, `hoja-decisiones-2026-12-05.md`, `hoja-decisiones-2026-12-05-manana.md`, `plan-pos-2026-12-03.md`, `plan-pos-2026-12-04.md`, `pendientes-conciliados-2026-12-15.md` (sustituido por el plan del 22-dic), `relevo-refac3.md` (sustituido por el relevo más reciente), `cola-noche-infra-2026-12-28.md`, `cola-noche-servidor-2026-12-28.md` (noche del 28-dic, ya cerrada), `huecos-pos-2026-12-03.md`, `precisiones-pendientes-2026-12-03.md`, `pendientes-e1-2026-12-05.md`, `plan-terminacion.md` (fechas sustituidas por `plan-19-dic/`), `analisis-sesion-2026-12-04.md`, `aprobaciones-dec-215.md`, `relevo-refac.md`, `plan-aceleracion.md` |

Con reservas: `estrategia-agentes.md` (diseño de dos programadores; hoy el
número lo fija el coordinador, DEC-141 y DEC-181), `control-uso-sesion.md`
(lo de cuotas quedó sin efecto por DEC-210; siguen carriles y límites del
servidor), `configuracion-optimizada.md` (plantilla para otro proyecto, no
instrucción de este). `CRM-Refaccionaria-arranque/` y `__MACOSX/` en la raíz
son el paquete de arranque original: no se usan como entrada.

## 3. Procedimiento de inicio de sesión

Obligatorio antes de modificar nada. Coordinador: los doce pasos. Programador,
revisor o aprobador: pasos 1, 6, 7 y 9 sobre su ficha y su worktree.

1. Leer `CLAUDE.md`.
2. Leer este archivo (§1 y §2) para saber dónde está cada cosa.
3. Contexto del producto: `refaccionarias-platform/README.md` (solo si la sesión no lo conoce).
4. Estado: `docs/estado-por-modulo.md` y la **última** entrada de `docs/CHECKPOINT.md` (`tail -40 docs/CHECKPOINT.md`).
5. Traspaso: la nota de relevo más reciente del coordinador en `docs/CHECKPOINT.md` (busca «relevo» o «estado» con la fecha más alta). Confirmar el último punto que declara contra `git` (paso 9) y no repetir lo que la nota dice que ya se hizo o se descartó.
6. Especificaciones de la actividad: la ficha `docs/iteraciones/IT-nnn.md` y las secciones de la SPEC que cita.
7. Decisiones aplicables: buscar en el registro los DEC que cita la ficha y los diez más recientes (`grep -n '^| DEC-' EXP/00-governance/registro-decisiones.md | tail -10`).
8. Pendientes y problemas: «Pendientes de Ortega» de la última entrada del checkpoint y `docs/estado.md` §Bloqueos.
9. Estado real del repositorio:
   - `git log --oneline -15 main` desde la raíz del repositorio (qué se integró de verdad);
   - `gh pr list --state open` (qué espera CI o integración);
   - `git worktree list | grep /root/wt/IT-` y, por cada iteración que el checkpoint da «en curso», `git log -3 --oneline iter/IT-nnn-*`.
10. Cambios sin confirmar: `git status --short` en el worktree propio (y en el principal si eres coordinador).
11. Siguiente actividad autorizada: la que dice la última entrada del checkpoint (si `git` muestra integraciones o ramas posteriores a esa entrada, se toma la cola que la entrada declara y se descuenta lo ya integrado), solo si su especificación está Aprobada y su ficha existe (regla dura 1). Si el checkpoint y `git` discrepan, manda `git` y se registra la discrepancia (ver §4).
12. Resumen breve a quien te lanzó (o a Ortega): qué está integrado, qué está en curso y por quién, qué sigue y qué necesitas. Sin repetir investigación ya hecha.

## 4. Reglas de interpretación (para no equivocarse al retomar)

1. **Discrepancia documento contra código:** no se asume cuál es correcto. Se reúne la evidencia (`git log`, archivo y línea) y se registra antes de cambiar nada: en la ficha si es de una iteración, si no en la entrada del checkpoint.
2. **Iteración cerrada = PR fusionado en `main`.** El campo «Estado» de una ficha puede quedar atrasado; `git log --merges main | grep IT-nnn` manda. `git branch --no-merged` no sirve como prueba: muchas ramas entran por tandas o encadenadas.
3. **Reserva vigente:** la anotada en `docs/estado.md` o en la ficha **y** cuya rama no esté integrada. Si una iteración está en curso y su reserva no aparece en `estado.md`, se toma la de su ficha y se avisa al coordinador.
4. **Aceptado:** solo lo que Ortega o el cliente aceptaron por escrito (decisión registrada). Integrado, revisado o con acta del aprobador **no** es aceptado.
5. **Decisión vigente:** la fila más reciente del registro que trata el tema. Si `CLAUDE.md` o un archivo de agente dice otra cosa, manda el registro y se avisa (CLAUDE.md, «Fuente de verdad»).

## 5. Cuándo rotar de sesión (DEC-246 y GICRAS, DEC-250)

> Evaluación por eventos y nombre de la sesión nueva en cada relevo: `docs/politica-gicras.md`.

La regla es DEC-246 del registro; aquí solo se resume para aplicarla. No se
rota por tiempo. Se prefiere rotar al cerrar un módulo, fase o hito. Hacia
60-70 % de contexto se evalúa preparar el traspaso; sobre 80 % se prioriza el
cierre ordenado. También se rota ante pérdida de contexto, análisis repetidos,
contradicciones o degradación. **Nunca** a mitad de una implementación crítica
u operación que no quede consistente (por ejemplo: una integración o tanda a
medias, una migración sin terminar, un PR a medio fusionar). Lo decide el
coordinador y lo justifica en una línea en la nota de relevo. Rotar exige
completar antes el procedimiento de cierre (§6) y la sesión nueva entra por el
de inicio (§3). DEC-246 es posterior a DEC-186 (sesión sin cerrar hasta que
Ortega lo indique) y a DEC-151 (sesión nueva por ola): en lo que se
contradigan, vale DEC-246.

## 6. Procedimiento de cierre de sesión (o de relevo)

El coordinador, antes de cerrar o rotar (§5), al pasar de unas 70 llamadas o al pedirlo Ortega:

1. Actividades: una entrada fechada **al final** de `docs/CHECKPOINT.md` con integrados (PR y rama), en CI, en curso (iteración, agente, worktree) y siguiente paso concreto.
2. Estado de tareas: «Estado» de las fichas que cambiaron (integrada con su PR, en revisión, devuelta).
3. Archivos modificados: los dice el PR; en la entrada basta el número de PR o el commit.
4. Pruebas: resultado de la CI por PR (verde, roja y causa) en la ficha; no se escribe «verde» sin `gh pr checks`.
5. Errores: falla nueva o deuda en `docs/estado.md` §Cola (o en `docs/hallazgos/` si es grande) con evidencia.
6. Decisiones: cada una en `EXP/00-governance/registro-decisiones.md`, con su texto literal si viene de Ortega.
7. Estado de módulos: al cerrar una ola, actualizar `docs/estado-por-modulo.md`.
8. Actividades incompletas: listarlas en la entrada con su worktree y lo que falta.
9. Siguiente tarea: una sola, concreta, con su ficha.
10. Traspaso: si la sesión se cierra o se releva, nota de relevo de 15 líneas como entrada final del checkpoint, con: motivo de la rotación (DEC-246), último punto exacto, siguiente paso exacto y **lo que no debe repetirse** (análisis ya hechos, caminos descartados).
11. Estado del proyecto: liberar en `docs/estado.md` las reservas de lo integrado y anotar las nuevas.
12. Otros documentos afectados: lecciones (`docs/lecciones.md`) y, si cambió el estado de una especificación, su fila «Estado» y el índice `EXP/08-specifications/README.md`.
13. Referencias: que los archivos citados existan (`ls`) y commit de documentación con push (lo hace el coordinador).

Una funcionalidad no está terminada porque compile: necesita su criterio de
aceptación verificado, la CI en verde en Linux y Windows y, si es compleja,
el revisor (EXP/07-backlog/definition-of-done.md).

## 7. Calidad de la documentación

- Una fuente por tipo de información (§1). Lo demás apunta, no copia.
- Cada documento de estado lleva fecha de corte y, si cita cifras, el comando o el commit que las da.
- Se distingue lo comprobado de lo estimado: «(est.)» o «no verificado».
- Nada se borra del historial: un documento sustituido se marca en su encabezado («Sustituido por …») y en el §2 de este archivo.
- Ningún dato real del cliente, montos, RFC, llaves ni contraseñas (DEC-126, DEC-128). Las rutas de secretos se citan sin su contenido.
- Lectura eficiente: primero este índice y la última entrada del checkpoint; después solo lo de la tarea.
