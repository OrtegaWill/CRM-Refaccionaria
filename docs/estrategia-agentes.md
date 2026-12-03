# Estrategia de agentes — Coordinador, dos Programadores, Revisor, Aprobador
## Plataforma ERP + CRM modular

Versión del 30 nov 2026. Sustituye a `estrategia-4-agentes.md` del
25 nov 2026 (un solo programador, backlog E0–E7, sprint de 14 días).
Cambios: segundo programador, regla de exclusividad, entrada por
especificaciones aprobadas y alineación con el expediente de
ingeniería (`refaccionarias-platform/docs/`, aquí `EXP/`). Decisión:
DEC-057 del registro de decisiones.

## 0. La idea en una frase

**Una sola sesión manda, cuatro agentes ejecutan, los dos que programan
nunca coinciden en tarea ni en archivo, todo queda escrito en el repo y
nada se da por hecho sin una comprobación que devuelva pasa o falla.**

## 1. Los cinco agentes

| Agente | Modelo | Es… | No es… |
|---|---|---|---|
| **Coordinador** | Sonnet a diario; Opus o Fable para planear | La **sesión principal** con la que hablas tú. Elige la especificación, arma el plan técnico, reparte y reserva, recibe reportes y cierra. | No escribe código, no revisa en lugar del revisor. |
| **Programador 1** | Sonnet | Subagente que ejecuta **una iteración** en su rama y su worktree, sobre sus archivos reservados. | No se auto-revisa, no decide negocio ni arquitectura. |
| **Programador 2** | Sonnet | Igual que el 1, en **otra** iteración, otra rama, otro worktree y otros archivos. | Lo mismo. No es respaldo del 1 ni termina lo que el 1 dejó a medias. |
| **Revisor** | Haiku, Sonnet o Fable, según el riesgo | Subagente en **sesión distinta** a la del programador. Verifica contra la especificación y la Definition of Done. | No corrige el código, aunque sepa cómo. |
| **Aprobador** | Opus | Subagente en las puertas de aceptación. Verifica trazabilidad, negocio, demo y pendientes. Prepara la firma humana. | No acepta por el cliente, no activa pagos. |

**Regla de oro:** el coordinador es la sesión principal. Si lo lanzas
como subagente, pierdes el control. Tú le hablas al coordinador; él
lanza a los otros cuatro.

**Modelos por rol (DEC-150),** para gastar lo menos posible:
- **Coordinador:** Sonnet a diario; Opus o Fable para planear una ola o una decisión difícil.
- **Programadores:** Sonnet; Haiku en tareas simples (DEC-104).
- **Revisor:** Haiku en lo simple y en la lista final; Sonnet en inventario, permisos, folios y concurrencia; Fable solo en dinero, una revisión por módulo.
- **Aprobador:** Opus, por ola o demo, nunca por iteración.

## 2. Regla de exclusividad entre programadores

**Los dos programadores nunca trabajan en lo mismo ni en los mismos
archivos al mismo tiempo.** Es la regla que hace seguro tener dos.

### 2.1 Qué significa

| Nunca | Siempre |
|---|---|
| La misma tarea, historia o iteración asignada a los dos | Una iteración, un programador |
| Los dos editando el mismo archivo, aunque sean partes distintas | Cada iteración declara sus archivos reservados y solo su programador los toca |
| Un programador "arreglando de paso" un archivo que no reservó | Se detiene y avisa al coordinador |
| Los dos en la misma rama o el mismo worktree | Una rama y un worktree por iteración |
| Dos migraciones, o dos cambios al mismo contrato, en paralelo | Los archivos compartidos los tiene uno solo a la vez |
| Paralelismo forzado cuando no hay trabajo disjunto | El segundo programador espera |

### 2.2 Cómo se garantiza

1. **Reserva antes de lanzar.** La ficha de iteración lista los
   archivos que crea y los que modifica. El coordinador los compara con
   las reservas vigentes en `docs/estado.md`. Si coincide un archivo,
   la iteración no se lanza.
2. **Registro.** `docs/estado.md` tiene la tabla de iteraciones
   abiertas:

   | Iteración | Programador | Rama | Archivos o carpetas reservadas | Desde |
   |---|---|---|---|---|

3. **Archivos compartidos por naturaleza.** Migraciones, registro de
   módulos, arranque de la aplicación, rutas, contratos entre módulos
   y archivos de dependencias del proyecto se reservan completos para
   una iteración. Si las dos los necesitan, van en serie.
4. **Contratos.** Si una iteración consume un contrato que la otra
   crea o cambia, no van en paralelo: primero se integra el contrato.
5. **Fuera de la reserva.** El programador que necesita otro archivo
   se detiene y lo pide. El coordinador amplía la reserva si está
   libre y lo anota en la ficha; si lo tiene el otro, el cambio espera.
6. **Integración en serie.** Las ramas se integran de una en una. La
   que queda abierta se actualiza con la principal antes de su revisión.
7. **Verificación.** El revisor compara los archivos del cambio con la
   reserva. Un archivo fuera de la reserva es rechazo.
8. **Liberación.** La reserva se libera al integrar la rama o al
   devolver la iteración a la cola.

### 2.3 Qué conviene poner en paralelo

- Módulos distintos sin contrato pendiente entre ellos (por ejemplo,
  terceros y catálogo en la etapa de datos maestros).
- Dentro de un módulo, solo si los archivos son disjuntos y ninguna de
  las dos iteraciones lleva migración.
- Nunca: la primera iteración de un módulo junto con otra del mismo
  módulo; el contrato de inventarios junto con ventas, que lo consume.

El orden de dependencias está en `EXP/04-architecture/arquitectura-modular.md`
y `EXP/07-backlog/roadmap.md`.

## 3. Flujo completo

```
SELECCIÓN (coordinador + tú)
  └─ Lee docs/estado.md, el roadmap y el estado de las especificaciones
  └─ Elige una o dos especificaciones APROBADAS con Definition of Ready
  └─ Sin especificación aprobada no se programa nada
        │
PLAN Y RESERVA (coordinador)
  └─ Ficha docs/iteraciones/IT-nnn.md por iteración: tareas, archivos, pruebas
  └─ Comprueba que las reservas de las dos fichas no coinciden
  └─ Registra las reservas en docs/estado.md
  └─ EL RESPONSABLE TÉCNICO APRUEBA EL PLAN
        │
ITERACIÓN (programador 1 y, si hay trabajo disjunto, programador 2)
  └─ Cada uno: sesión nueva, su rama, su worktree, solo su ficha
  └─ Prueba primero, luego código; commit por paso que funciona
  └─ ¿Necesita un archivo no reservado? Se detiene y avisa
  └─ Reporte: qué cambió, archivos tocados, cómo se comprueba
        │
REVISIÓN (revisor, sesión distinta, una iteración a la vez)
  └─ Archivos dentro de la reserva, criterios, seguridad, Definition of Done
  └─ Aprobado → pasa al aprobador
  └─ Rechazado → vuelve a SU programador con la lista exacta de fallos
        │
APROBACIÓN (aprobador)
  └─ Trazabilidad, especificación al día, demo en 5 min, pendientes
  └─ Aceptado → integrar a la principal, liberar reservas, actualizar estado
  └─ No aceptado → vuelve al coordinador con la razón de negocio
        │
CIERRE DE ETAPA / ENTREGA (coordinador + tú + el representante del cliente)
  └─ Demo, acta de aceptación, pendientes
  └─ Retrospectiva: qué frenó y qué se cambia
```

Es el flujo de doce pasos de `EXP/10-sdd/flujo-implementacion.md`,
visto por agente.

### Estados de una iteración (los únicos que existen)

`Por hacer → En curso → En revisión → En aprobación → Aceptado`
Si algo falla: `Rechazado` vuelve a `En curso` con la lista de fallos,
con el mismo programador. No existe "casi terminado" ni "terminado sin
revisar".

### Definición de Terminado

La vigente es `EXP/07-backlog/definition-of-done.md`. Se le agrega, por
la regla de exclusividad: el cambio solo toca archivos reservados y la
reserva quedó liberada en `docs/estado.md`.

### Cuándo está completa una entrega

- **E1:** en una sucursal se puede vender, cobrar, facturar y cuadrar
  inventario solo con el sistema, con demo en vivo y acta firmada.
- **E2:** el taller opera de la recepción a la entrega, con consumo de
  refacciones y documento comercial sin duplicar.

No es "el código está en GitHub": es "el negocio lo usa".

## 4. Antes de la primera iteración

Etapa 0 del roadmap, sin construcción. Ya está hecho: supuestos
confirmados (DEC-058), ADR aceptados (DEC-059) y especificaciones de
la Etapa 1 aprobadas (DEC-060): SPEC-CORE-001, SPEC-CORE-002 y
SPEC-SYN-001. Las otras dieciocho siguen en Borrador. Falta: elegir
PAC y obtener los datos reales del cliente.

Primera instrucción al coordinador:

> Eres el coordinador. Lee CLAUDE.md, el roadmap y el índice de
> especificaciones. Dime qué especificaciones están aprobadas, qué
> bloquea a las demás y qué necesitas de mí. Crea docs/estado.md con la
> cola y la tabla de reservas. No lances programadores hasta que haya
> una especificación aprobada y un plan técnico aprobado.

## 5. Cómo se asignan las tareas

El coordinador no asigna por chat suelto. Cada iteración es una ficha
(`docs/iteraciones/PLANTILLA-IT.md`):

- Una especificación, o una parte de ella, por ficha. Si es muy
  grande, se parte antes de asignarla, no durante.
- La ficha dice: programador, entrada, objetivo, alcance, reglas y
  criterios, plan técnico, **archivos reservados**, datos necesarios.
- Cada programador recibe solo su ficha, `CLAUDE.md` y la
  especificación que cita. No recibe el expediente completo ni la
  ficha del otro.

## 6. Cómo se trabaja por horas sin perder la memoria

### 6.1 La memoria vive en el repo, no en la sesión

| Capa | Qué es | Quién la escribe |
|---|---|---|
| Expediente | Requisitos, arquitectura, especificaciones, decisiones | Análisis; cambios por solicitud de cambio |
| Operación | `docs/estado.md`, `docs/iteraciones/IT-nnn.md`, `docs/aceptacion/` | Coordinador; cada agente su reporte en la ficha |
| Sesión | Historial de la sesión principal | Se recupera con `/resume` |
| Git | Una rama por iteración; etiquetas por día y por entrega | Programadores (commit) y coordinador (integración y etiquetas) |

Si algo no está en un commit publicado, no existe.

### 6.2 Ritmo por bloques

Bloques de **90 minutos** con punto de control al final:

- **Bloque:** los programadores ejecutan; el revisor verifica lo que
  vaya terminando.
- **Punto de control (10 min):** commit y push de cada rama,
  `docs/estado.md` al día con reservas, siguiente ficha lista. Si el
  contexto pasa del 70 %, `/compact` **después** del punto de control.
- **Pausa de decisión (tú):** el coordinador te dice en 10 líneas:
  hecho, en curso (quién y en qué archivos), bloqueado, próximo paso.

### 6.3 Sesiones largas

- **Sí:** una sesión principal viva todo el día, con Remote Control.
- **Sí:** sesión nueva de programador por iteración.
- **Sí:** dos programadores a la vez, cada uno en su worktree, cuando
  hay dos iteraciones con archivos disjuntos.
- **No:** dos programadores en lo mismo o en los mismos archivos.
  Nunca, tampoco "solo un momento".
- **No:** más de dos programadores. El servidor de trabajo no da para
  más y el reparto disjunto tampoco.
- **No:** una sesión gigante para todo el día.
- **No:** dejar a un programador más de 90 min sin punto de control.
- **Sí:** al retomar, primera instrucción: `Lee docs/estado.md. Dime
  en qué estamos, qué reservas hay abiertas, qué sigue y qué necesitas
  de mí.`

### 6.4 Instrucciones tipo

- Empezar el día: `Lee docs/estado.md y el roadmap. Dime en qué
  estamos, qué sigue hoy y qué necesitas de mí.`
- Lanzar una iteración: `Ejecuta IT-nnn con el programador que
  corresponda. Al terminar, revisor y aprobador. Actualiza el estado.`
- Lanzar dos: `Ejecuta IT-nnn e IT-mmm en paralelo, una por
  programador. Antes confirma que sus archivos reservados no coinciden.`
- Estado: `Dame el estado en 10 líneas: hecho, en curso con programador
  y reservas, bloqueado y próximo paso. Sin código.`
- Cerrar el día: `Haz push, etiqueta el día, actualiza docs/estado.md
  y deja lista la siguiente iteración.`

## 7. Cierre y aceptación

Una etapa termina cuando el coordinador presenta el paquete y tú lo
aceptas, no cuando se acaban los días.

1. El coordinador congela la cola: solo se cierran iteraciones en curso.
2. El aprobador corre la demo completa y arma el acta en
   `docs/aceptacion/` (plantilla en esa carpeta).
3. Demo ante ti, y ante el representante del cliente si es cierre de entrega.
4. Acta: aceptado, aceptado con pendientes o no aceptado, con la lista
   exacta de pendientes.
5. Retrospectiva escrita por el coordinador.

La liberación de una entrega sigue `EXP/10-sdd/checklist-liberacion.md`.
La firma es humana: Ortega y el representante del cliente. Ningún agente firma por el cliente
ni activa un pago. No se empieza una entrega sobre otra sin aceptar.

La propuesta comercial vigente con el cliente tiene tres fases que no
coinciden con las entregas E1 y E2, y no incluye el taller. Esa
conciliación está pendiente con el cliente (`EXP/07-backlog/roadmap.md`).

## 8. Errores que matan este modelo

| Error | Cómo se evita |
|---|---|
| Los dos programadores en la misma tarea | Una iteración, un programador, registrado en `docs/estado.md` |
| Los dos programadores en el mismo archivo | Reserva de archivos antes de lanzar; el revisor rechaza lo que sale de la reserva |
| "Solo era una línea" en un archivo ajeno | El programador se detiene y avisa; no hay excepción por tamaño |
| Dos migraciones en paralelo | Los archivos compartidos los tiene una sola iteración |
| El programador se auto-revisa | Revisor en sesión distinta, nunca el mismo agente |
| El revisor corrige el código | Devuelve la lista de fallos; si corrige, ya no puede revisar |
| El aprobador cambia el alcance | Acepta o no lo de la ficha; lo extra va a pendientes |
| El coordinador programa | Su salida es decisión, ficha y estado |
| Programar sin especificación aprobada | Paso 1 del flujo: sin especificación Aprobada no hay iteración |
| Sesión gigante de 8 horas | Sesión nueva por iteración y punto de control cada 90 min |
| "Sigue" sin leer el estado | La primera instrucción del día siempre lee `docs/estado.md` |

## 9. Lista de arranque

- [ ] `CLAUDE.md` y `.claude/` de este paquete en la raíz del repositorio de construcción.
- [ ] `docs/iteraciones/` y `docs/aceptacion/` creados; `docs/estado.md` con cola y tabla de reservas.
- [ ] Un worktree por programador.
- [ ] Sesión principal abierta como coordinador.
- [ ] Al menos una especificación en estado Aprobada.
- [ ] Datos reales del cliente de validación (catálogo, precios, inventario) en mano.
