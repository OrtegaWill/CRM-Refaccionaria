# Metodología de desarrollo guiado por especificaciones (SDD)

Fase 5 — 2026-11-29 — Estado: PROPUESTO

## 1. Idea central

La especificación aprobada es la fuente de verdad. El código es su implementación y las pruebas son su forma ejecutable. Cuando el código y la especificación no coinciden, uno de los dos está mal y se corrige por un cambio controlado; no se deja la diferencia.

Consecuencias prácticas:

1. Nada se programa sin especificación aprobada (DEC-032).
2. Una duda de negocio durante la programación no la resuelve quien programa: regresa a la especificación.
3. Una funcionalidad no está terminada hasta que su especificación refleja lo construido.

## 2. Jerarquía de documentos

```mermaid
flowchart TD
    D[Decisiones del dueño del producto: registro-decisiones] --> R[Requisitos FR y NFR, reglas BR]
    R --> U[Casos de uso y criterios de aceptación]
    A[ADR y arquitectura] --> S
    M[Modelo de datos y catálogo de API] --> S
    U --> H[Historias de usuario]
    H --> S[Especificación SPEC]
    S --> P[Plan técnico de la iteración]
    P --> T[Tareas]
    T --> C[Código]
    S --> X[Pruebas]
    C --> X
```

Ante una contradicción entre documentos, manda el de más arriba, y la contradicción se registra y se corrige. Una especificación no puede contradecir una regla de negocio ni un ADR aceptado; si necesita hacerlo, primero se cambia la regla o se reemplaza el ADR.

## 3. Qué es una especificación

Una especificación cubre una funcionalidad que puede construirse, probarse y aceptarse por sí misma: suele agrupar de tres a diez historias del mismo módulo. Tiene las trece secciones de la plantilla (`plantillas.md` §1): objetivo, alcance, requisitos y reglas, entidades, contratos, flujos, validaciones, excepciones, seguridad, pruebas, plan técnico, preguntas abiertas y aprobación.

Estados de una especificación:

```mermaid
stateDiagram-v2
    [*] --> Borrador
    Borrador --> EnRevision: sin preguntas abiertas que bloqueen
    EnRevision --> Borrador: observaciones
    EnRevision --> Aprobada: aprueba el dueño del producto
    Aprobada --> EnConstruccion: entra a una iteración
    EnConstruccion --> Implementada: cumple Definition of Done
    Implementada --> Aceptada: aceptación de la entrega
    Aprobada --> Borrador: cambio aprobado que la reabre
    Implementada --> Borrador: cambio aprobado que la reabre
```

De las veintiuna especificaciones de `08-specifications`, las tres de la Etapa 1 están **Aprobadas** (DEC-060) y las otras dieciocho en **Borrador**.

## 4. Integración con la estrategia de agentes

La estrategia existente [D-03] se conserva para construir, ampliada a cinco agentes: se agrega un segundo programador (DEC-057, SC-001). El SDD le da la entrada formal que le faltaba y fija qué puede decidir cada uno.

| Rol [D-03] | En SDD | No puede |
|---|---|---|
| Coordinador | Toma una especificación aprobada, verifica la Definition of Ready, elabora el plan técnico de la iteración, lo divide en tareas, lo reparte entre los dos programadores y reserva los archivos de cada iteración | Cambiar alcance, reglas o contratos; asignar a los dos programadores la misma tarea o archivos que coincidan |
| Programador 1 y Programador 2 | Cada uno implementa las tareas y las pruebas de su iteración, en su propia rama, siguiendo la especificación | Resolver ambigüedades de negocio; tocar archivos fuera de su reserva; trabajar en lo mismo que el otro programador |
| Revisor | Comprueba la Definition of Done contra la especificación, y que el cambio no salió de los archivos reservados; devuelve la lista exacta de fallos | Corregir código |
| Aprobador | Decide si la iteración se aprueba, verifica trazabilidad y que la especificación esté al día | Aceptar en nombre del cliente |
| Humanos | El dueño del producto aprueba especificaciones y cambios; el responsable técnico aprueba planes técnicos y ADR; el cliente acepta entregas | — |

### Regla de exclusividad entre programadores

**Los dos programadores nunca trabajan en lo mismo ni en los mismos archivos al mismo tiempo.**

1. Una tarea, una historia y una iteración tienen un solo programador.
2. La ficha de iteración declara los archivos reservados: los que crea y los que modifica. Mientras la iteración está abierta, solo su programador los toca.
3. El coordinador no lanza una iteración cuyos archivos reservados coincidan con los de otra iteración abierta. Las reservas vigentes se llevan en el archivo de estado de la construcción.
4. Cada programador trabaja en su propia rama y su propia copia de trabajo.
5. El programador que necesita un archivo no reservado se detiene y avisa al coordinador; no lo edita.
6. Los archivos compartidos por naturaleza (migraciones, registro de módulos, arranque de la aplicación, rutas, contratos entre módulos, dependencias del proyecto) los tiene una sola iteración a la vez. Una iteración que consume un contrato no corre en paralelo con la que lo crea o lo cambia.
7. Si no hay una segunda iteración con archivos disjuntos, el segundo programador espera.
8. Las ramas se integran de una en una; la que sigue abierta se actualiza con la rama principal antes de su revisión.
9. El revisor rechaza la iteración cuyo cambio toque archivos fuera de su reserva.

La ficha de iteración existente [D-12] se mantiene; su campo de entrada pasa de "historia del backlog" a "especificación y tareas", y se le agregan el programador asignado y los archivos reservados (`plantillas.md` §3).

Las reglas del archivo de instrucciones del repositorio de arranque [D-04], las definiciones de los agentes [D-08 a D-11], la estrategia [D-03], la plantilla de iteración [D-12] y las tres guías de reglas [D-05 a D-07] se actualizaron el 2026-11-30 (SC-001): cinco agentes, regla de exclusividad, los catorce módulos en lugar de M-nn, un solo motor de base de datos, sin Laravel, el taller en la segunda entrega y las especificaciones aprobadas como entrada. Las guías de reglas conservan su texto de origen con una nota de vigencia que remite a este expediente; no se reescribieron regla por regla. Desde el 2026-11-30 esos archivos están en la raíz del repositorio (`CLAUDE.md`, `.claude/`, `docs/`), donde también se llevan el estado de la construcción (`docs/estado.md`) y las fichas de iteración (`docs/iteraciones/`).

## 5. Reglas del método

1. **Una especificación, un módulo dueño.** Lo que necesita de otros módulos lo pide por contrato y lo declara en "Depende de".
2. **Los contratos entre módulos se especifican antes que sus usos.** Por eso SPEC-INV-001 precede a SPEC-VEN-001 y esta a SPEC-TAL-004.
3. **Los criterios de aceptación se escriben antes del código** y se convierten en pruebas que fallan antes de implementarse.
4. **Los valores de negocio no se inventan.** Si falta un porcentaje, un plazo o una política, la historia no está lista (Definition of Ready); puede construirse con un valor de prueba solo si es un parámetro.
5. **Lo propuesto no se convierte en confirmado por construirse.** El estado de un requisito cambia solo con una decisión registrada.
6. **Todo identificador viaja con su artefacto**: las pruebas llevan el identificador del criterio o la regla; los mensajes de error, el de la regla; los cambios de código, el de la tarea y la especificación.
7. **El plan técnico de la especificación es una guía; el de la iteración es el compromiso.** El coordinador puede ajustar nombres y orden; no puede ajustar contratos ni reglas.

## 6. Trazabilidad

Cadena obligatoria [D-15 §5.4]:

**Requisito → Regla de negocio → Historia → Especificación → Tarea → Código → Prueba**

| Eslabón | Dónde se registra | Quién lo mantiene |
|---|---|---|
| Requisito → regla | Columna Reglas de los catálogos de requisitos | Análisis |
| Requisito → historia | Columna FR de las historias | Análisis |
| Historia → especificación | Sección 3 de cada especificación | Análisis |
| Especificación → tarea | Ficha de iteración | Coordinador |
| Tarea → código | Mensaje de cada cambio: identificador de tarea y de especificación | Programador |
| Código → prueba | Nombre o etiqueta de la prueba con el identificador del criterio, regla o caso | Programador |
| Todo junto | `09-testing/matriz-trazabilidad.md` | Aprobador, en cada iteración |

La matriz se genera a partir de los documentos y, durante la construcción, de las etiquetas de las pruebas; no se llena a mano.

## 7. Qué se mide

| Medida | Para qué |
|---|---|
| Especificaciones aprobadas frente a historias listas | Saber si el análisis va por delante de la construcción |
| Historias devueltas por no cumplir la Definition of Ready | Calidad de las especificaciones |
| Cambios solicitados a especificaciones en construcción | Estabilidad de los requisitos |
| Requisitos de la entrega sin prueba | Riesgo de la liberación |
| Diferencias encontradas entre especificación y código en la revisión | Disciplina del método |

## 8. Documentos relacionados

`flujo-implementacion.md`, `plantillas.md`, `control-cambios.md`, `checklist-liberacion.md`, `../07-backlog/definition-of-ready.md`, `../07-backlog/definition-of-done.md`, `../00-governance/metodologia-proyecto.md`.
