# Estrategia 4 agentes — Coordinador, Programador, Revisor, Aprobador
## Sistema Integral para Refaccionarias — Fase 1 completa

Preparado: 25 nov 2026.
Alcance de la estrategia: desde la definición del proyecto hasta la
aceptación de la Fase 1, trabajando por horas con Claude Code.
Fuentes: FRD Nexus Autoparts v1.0 (18 módulos M-01–M-18, RN-01–RN-28),
backlog MVP E0–E7, plan sprint 14 días 26 nov–9 dic 2026, propuesta
comercial a Juquilita (Fase 1/2/3, pagos 50/20/20/10 contra aceptación).

## 0. La idea en una frase

**Una sola sesión manda, tres agentes ejecutan por turnos, todo queda
escrito en el repo, y nada se da por hecho sin una comprobación que
devuelva pasa o falla.**

El error más común es lanzar 4 agentes a programar a la vez. Aquí no:
solo el programador escribe código, y solo una iteración a la vez.

## 1. Los 4 agentes y quién es quién

| Agente | Modelo | Es… | No es… |
|---|---|---|---|
| **Coordinador** | Opus | La **sesión principal** con la que hablas tú. Planifica, asigna, ordena, recibe reportes y cierra. | No escribe código, no revisa en lugar del revisor. |
| **Programador** | Sonnet | Subagente que ejecuta **una iteración** en su worktree/rama. | No se auto-revisa, no decide arquitectura. |
| **Revisor** | Sonnet | Subagente en **sesión distinta** al programador. Verifica contra el criterio de aceptación. | No corrige el código, aunque sepa cómo. |
| **Aprobador** | Opus | Subagente solo en puertas de aceptación. Verifica negocio, demo y pendientes. Prepara la firma humana. | No acepta por el cliente, no activa pagos. |

**Regla de oro:** el coordinador es la sesión principal. Si lo lanzas
como subagente, pierdes el control del sprint. Tú le hablas al
coordinador; el coordinador lanza a los otros tres con la herramienta
Task de Claude Code.

Modelos: Opus para pensar y decidir (coordinador y aprobador, pocas
veces, caro), Sonnet para construir y verificar (programador y revisor,
muchas veces, rápido y barato). No uses Opus para picar código en un
sprint largo: se come el presupuesto y el contexto.

El explorer del pack anterior queda fuera como agente del sprint: sus
lecturas rápidas las hace el coordinador con sesiones cortas de lectura,
no es un quinto agente.

## 2. Flujo completo, de principio a fin

```
DEFINICIÓN (coordinador + tú)
  └─ Lee FRD + backlog + CLAUDE.md
  └─ Crea docs/plan-maestro.md (Fase 1/2/3, iteraciones IT-001…)
  └─ TÚ APRUEBAS EL PLAN. Sin esto, no se programa nada.
        │
ASIGNACIÓN (coordinador)
  └─ Cola en docs/estado.md: Por hacer → En curso → …
  └─ Crea docs/iteraciones/IT-XXX.md (plantilla en este paquete)
  └─ Una iteración a la vez, en su rama iter/IT-XXX
        │
ITERACIÓN (programador, sesión nueva)
  └─ Lee solo su IT-XXX + CLAUDE.md
  └─ Programa, prueba, hace commit por paso que funciona
  └─ Reporte: qué cambió, cómo se comprueba, qué quedó pendiente
        │
REVISIÓN (revisor, sesión distinta)
  └─ Corre las comprobaciones, verifica RN, busca regresiones
  └─ Aprobado → pasa al aprobador
  └─ Rechazado → vuelve al programador con la lista exacta de fallos
        │
APROBACIÓN (aprobador, solo en puerta)
  └─ ¿Se demuestra en 5 min con datos reales? ¿Acerca la Fase 1?
  └─ ¿Qué quedó pendiente y registrado?
  └─ Aceptado → merge a main + tag + estado actualizado
  └─ No aceptado → vuelve al coordinador con la razón de negocio
        │
CIERRE DE SPRINT / FASE (coordinador + tú + Eliseo)
  └─ Demo 30 min, acta de aceptación, pendientes Fase 2
  └─ Retrospectiva: qué frenó, qué se cambia para el siguiente sprint
  └─ Siguiente sprint: el coordinador reordena la cola y repite el ciclo
```

### Estados de una iteración (los únicos que existen)

`Por hacer → En curso → En revisión → En aprobación → Aceptado`
Si algo falla: `Rechazado` vuelve a `En curso` con la lista de fallos.
No existe "casi terminado" ni "terminado sin revisar": si no pasó por
revisor y aprobador, sigue en curso.

### Definición de Terminado (DoD) — por iteración

- [ ] Criterio de aceptación cumplido con comprobación pasa/falla.
- [ ] Build + tests en verde, sin regresión de lo ya aceptado.
- [ ] Reglas RN de la iteración respetadas.
- [ ] Nada fuera de la iteración ni fuera del MVP.
- [ ] Sin secretos ni datos fiscales reales commiteados.
- [ ] Reporte del programador + reporte del revisor escritos en IT-XXX.
- [ ] Merge a main solo después del aprobador, con tag.

### Definición de Terminado — Fase 1 completa

La Fase 1 está completa cuando, en 1 sucursal, se puede **vender,
facturar y cuadrar inventario solo con el sistema**, con demo en vivo
ante Eliseo y acta firmada. Eso es E0–E7 del backlog. No es "el código
está en GitHub": es "el mostrador lo usa".

## 3. Fase 0 — Definición del proyecto (día 0–1)

Primera instrucción al coordinador (copiar y pegar en Claude Code,
en la raíz del repo, en plan mode):

> Eres el coordinador del Sistema Integral para Refaccionarias.
> Lee CLAUDE.md, docs/nexus-autoparts-analisis-frd.pdf y
> docs/backlog-mvp-claude-code.md. Arma docs/plan-maestro.md con
> Fase 1 (E0–E7), Fase 2 y Fase 3 de la propuesta, una iteración por
> historia, cada una con objetivo, archivos, reglas RN, criterio de
> aceptación verificable y comando de comprobación. No escribas código
> hasta que yo apruebe el plan. Si falta un dato, apúntalo como pregunta
> abierta, no lo inventes.

Entregables de esta fase: `docs/plan-maestro.md` aprobado, cola de
iteraciones IT-001… en `docs/estado.md`, y la lista de preguntas abiertas
(catálogo, PAC/CFDI, datos reales) con dueño y fecha. El coordinador
también deja por escrito qué **no** es Fase 1: portal, sincronización,
Mercado Libre, usados, crédito, IA por WhatsApp.

## 4. Cómo se asignan las tareas

El coordinador no asigna por chat suelto. Cada tarea es una ficha:

- Archivo: `docs/iteraciones/IT-XXX.md` (plantilla en este paquete).
- Una historia del backlog por ficha. Si una historia es muy grande,
  el coordinador la parte en dos fichas antes de asignarla, no durante.
- La ficha dice: objetivo, alcance sí/no, RN, archivos que toca,
  criterio de aceptación, datos necesarios y comando de comprobación.
- El programador recibe solo su ficha + CLAUDE.md. No recibe todo el
  plan maestro: si lo lee entero en cada sesión, el contexto se llena
  y el trabajo se vuelve lento y caro.

Orden de la cola (Fase 1): E0 fundación → E1 catálogo → E2 búsqueda →
E3 precios → E4 inventario → E5 POS → E6 CFDI → E7 administración.
Solo se cambia el orden con una razón escrita en `docs/decisiones.md`.

## 5. Cómo se trabaja por horas sin perder la memoria

Este es el punto que rompe los sprints largos si no se cuida.

### 5.1 La memoria vive en el repo, no en la sesión

| Capa | Qué es | Quién la escribe |
|---|---|---|
| Repo | `CLAUDE.md`, `plan-maestro.md`, `estado.md`, `decisiones.md`, `IT-XXX.md` | Coordinador al cerrar cada iteración |
| Sesión | Historial de la sesión principal en el VPS | Se recupera con `/resume` / `--continue` |
| Git | Ramas por iteración, tags diarios `dia-01`, `dia-02`…, tag `v0.1-mvp` | Programador (commit) + coordinador (merge/tag) |

Si algo no está commiteado y pusheado, no existe.

### 5.2 Ritmo de trabajo por bloques

Trabaja en bloques de **90 minutos** con checkpoint al final de cada uno:

- **Bloque:** programador ejecuta, revisor verifica.
- **Checkpoint (10 min):** commit + push, `docs/estado.md` actualizado,
  siguiente iteración ya creada como ficha. Si el contexto está por
  encima del 70%, el coordinador hace `/compact` **después** del
  checkpoint, nunca antes.
- **Pausa de decisión (tú):** al final de cada bloque, el coordinador
  te dice en 10 líneas: hecho, en curso, bloqueado, próximo paso.
  Tú dices "sigue", corriges o paras. No dejes 4 horas sin esa revisión:
  es cuando un agente se va por el camino equivocado.

Horario tipo (ajustable, pero fijo una vez elegido):
09:00 revisión → 09:15–13:00 bloques 1–2 → 13:00 corte y push →
15:00–18:00 bloques 3–4 + tu prueba de 10 min → 19:00 cierre con
resumen y tag del día.

### 5.3 Sesiones largas: qué hacer y qué no hacer

- **Sí:** una sesión principal (coordinador) viva todo el día en tmux
  en el VPS + Remote Control para hablarle desde laptop, móvil, iPad o Mac.
- **Sí:** una sesión nueva de programador por iteración. Sesión nueva =
  contexto limpio = menos errores y menos costo.
- **No:** una sola sesión gigante para todo el día. A las 3–4 horas el
  contexto se llena, empieza a olvidar reglas RN y a inventar.
- **No:** dos programadores sobre los mismos archivos a la vez.
  En HostGator NVMe 8, máximo 2 en paralelo y en módulos distintos.
- **No:** dejar al programador más de 90 min sin checkpoint. Si se
  cae la sesión, se pierde lo no commiteado.
- **Sí:** al retomar al día siguiente, primera instrucción:
  `Lee docs/estado.md y docs/plan-maestro.md. Dime en qué estamos,
  qué sigue hoy y qué necesitas de mí.` Nunca empieces con "sigue"
  a ciegas.

### 5.4 Instrucciones tipo para ti (copiar y pegar)

- Empezar el día: `Lee docs/estado.md y docs/plan-maestro.md. Dime en
  qué estamos, qué sigue hoy según el plan y qué necesitas de mí.`
- Lanzar iteración: `Ejecuta la iteración IT-XXX con el programador en
  su rama. Al terminar, que el revisor la verifique y el aprobador
  prepare la aceptación. Actualiza docs/estado.md.`
- Estado desde el móvil: `Dame el estado en 10 líneas: hecho, en
  curso, bloqueado y próximo paso. Sin código.`
- Probar: `Dime la URL y el usuario de prueba para probar [POS /
  búsqueda / factura] y qué debo verificar en 5 minutos.`
- Cerrar el día: `Haz push, crea el tag dia-XX, actualiza
  docs/estado.md y deja lista la siguiente iteración para mañana.`

## 6. Cierre de sprint y aceptación

Un sprint termina solo cuando el coordinador presenta el paquete y
tú lo aceptas. No termina porque se acabaron los días.

### Cierre de sprint (cada 14 días o al terminar la cola)

1. El coordinador congela la cola: nada nuevo entra en los últimos
   2 días, solo se cierran iteraciones en curso.
2. El aprobador corre la demo completa (vender → cobrar → facturar →
   corte → inventario cuadra) y arma `docs/aceptacion/SPRINT-X.md`.
3. Demo de 30 min ante ti (y ante Eliseo si es cierre de fase).
4. Acta: aceptado / aceptado con pendientes / no aceptado, con la
   lista exacta de pendientes.
5. Retrospectiva de 30 min (coordinador la escribe): qué frenó el
   sprint, qué se cambia para el siguiente, qué decisión se toma.
   Sin retrospectiva, el siguiente sprint repite los mismos frenos.

### Aceptación de Fase 1 (la que activa el pago)

La propuesta a Juquilita paga por fase contra aceptación (50% anticipo,
20% Fase 1, 20% Fase 2, 10% Fase 3). Por eso el aprobador prepara
`docs/aceptacion/FASE-1-aceptacion.md` (plantilla en este paquete) con
demo, evidencias, tag y pendientes. La firma es humana: Ortega y
Eliseo. Ningún agente firma por el cliente ni activa un pago.

Si la fase no se acepta, el coordinador escribe qué falta, en qué
iteración y en cuántos días, y eso abre el siguiente sprint. No se
empieza la Fase 2 con la Fase 1 sin aceptar: se construye encima de
algo que no está aceptado y el día 20 todo se cae.

## 7. Qué sigue después de la Fase 1

Con la Fase 1 aceptada, el ciclo se repite sin cambiar de método:

- **Fase 2 — Operación comercial:** traspasos, disponibilidad en red,
  cotización, catálogo público. El coordinador reordena la cola con
  las historias que quedaron fuera del MVP.
- **Fase 3 — Central y sincronización:** portal Laravel, sincronización
  multi-sucursal. Aquí el coordinador vuelve a planear antes de
  programar: es otra arquitectura, no otra iteración.
- **Piloto:** criterio de salida del FRD: 2 semanas vendiendo,
  facturando y cuadrando inventario solo con el sistema en el mostrador
  real. El piloto no es Fase 2: es la prueba de que la Fase 1 aguanta.

## 8. Errores que matan este modelo (y cómo evitarlos)

| Error | Cómo se evita |
|---|---|
| El programador se auto-revisa | Revisor siempre en sesión distinta, nunca el mismo agente |
| El revisor corrige el código | Devuelve la lista de fallos; si corrige, ya no puede revisar |
| El aprobador cambia el alcance | Solo acepta o no acepta lo de la ficha; lo extra va a pendientes |
| El coordinador programa | Su única salida es decisión + ficha + estado; si escribe código, se para el sprint |
| Sesión gigante de 8 horas | Sesión nueva por iteración + checkpoint cada 90 min |
| "Sigue" sin leer el estado | Primera instrucción del día siempre lee `estado.md` |
| Empezar Fase 2 sin aceptar Fase 1 | El aprobador bloquea la cola hasta la firma humana |

## 9. Checklist de arranque

- [ ] Repo con `CLAUDE.md`, FRD y backlog en `docs/`.
- [ ] `.claude/agents/` de este paquete copiado a la raíz (sustituye el pack anterior).
- [ ] `docs/iteraciones/` y `docs/aceptacion/` creados.
- [ ] Sesión principal abierta como coordinador (Opus), en tmux + Remote Control.
- [ ] `docs/plan-maestro.md` aprobado por ti antes de programar.
- [ ] Datos reales de Juquilita (muestra de catálogo, precios, inventario) en mano.
