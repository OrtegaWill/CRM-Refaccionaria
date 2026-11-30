# Metodología del proyecto

Versión 1.0 — 2026-11-29 — Estado: PROPUESTO

## 1. Propósito

Describe cómo se organiza el trabajo desde el análisis hasta la liberación. Une tres piezas que ya existían por separado: las cinco fases de ingeniería [D-15 §5], la estrategia de agentes para construir [D-03] (cinco desde DEC-057) y la aceptación humana por fase pactada con el cliente de validación [D-13].

## 2. Las cinco fases y su estado

| Fase | Resultado | Carpeta | Estado al 2026-11-29 |
|---|---|---|---|
| 1. Descubrimiento | Diagnóstico, brechas, contradicciones, decisiones pendientes | `01-discovery` | Aprobada (DEC-033) |
| 2. Requisitos | SRS, requisitos, reglas, permisos, casos de uso, criterios | `02-requirements`, `03-business-processes` | Entregada, pendiente de aprobación |
| 3. Arquitectura | Arquitectura, modelo de datos, API, ADR | `04-architecture`, `05-data-model`, `06-modules` | Entregada, pendiente de aprobación |
| 4. Backlog | Épicas, historias, prioridades, roadmap | `07-backlog` | Entregada, pendiente de aprobación |
| 5. SDD | Especificaciones, pruebas, método de implementación | `08-specifications`, `09-testing`, `10-sdd` | Entregada, pendiente de aprobación |

Las Fases 2 a 5 se elaboraron de corrido por instrucción del dueño del producto (DEC-034), sobre supuestos de trabajo registrados (DEC-035 a DEC-055). Las fases se aprobaron el 2026-11-30 (DEC-056) y los supuestos se confirmaron ese mismo día (DEC-058).

## 3. Roles

| Rol | Responsabilidad | Quién |
|---|---|---|
| Dueño del producto | Decide alcance, prioridades y reglas de negocio; aprueba fases y especificaciones | Humano |
| Cliente de validación | Aporta datos reales y acepta cada entrega | Humano (Juquilita) |
| Equipo de análisis y arquitectura | Mantiene este expediente | Humano con apoyo de agentes |
| Coordinador, dos programadores, revisor, aprobador | Construcción por iteraciones [D-03]. Los dos programadores nunca trabajan en lo mismo ni en los mismos archivos al mismo tiempo (`10-sdd/metodologia-sdd.md` §4) | Agentes, con supervisión humana |
| Contador o asesor fiscal | Valida lo fiscal antes de liberar el módulo FIS | Humano externo |

## 4. Ciclo de trabajo por entrega

1. El dueño del producto aprueba las especificaciones de la entrega (`08-specifications`).
2. Por cada especificación se sigue el flujo de doce pasos de `10-sdd/flujo-implementacion.md`.
3. Al terminar la entrega se ejecuta `10-sdd/checklist-liberacion.md`.
4. El cliente de validación firma la aceptación con la plantilla existente [D-13].

Mientras se construye una entrega, el análisis prepara y somete a aprobación las especificaciones de la siguiente. Así el compromiso comercial y el método conviven (DEC-035).

## 5. Reglas del método

- Nada se programa sin especificación aprobada (DEC-032).
- Ninguna propuesta se trata como requisito confirmado sin una decisión registrada.
- Las decisiones solo viven en `registro-decisiones.md`; los demás documentos las citan.
- Todo cambio a un documento aprobado pasa por `10-sdd/control-cambios.md`.
- La trazabilidad se mantiene en `09-testing/matriz-trazabilidad.md` y se revisa en cada liberación.
- Las fuentes originales de producto en `CRM-Refaccionaria-arranque/` no se editan; son archivo histórico. Las reglas de agentes que estaban ahí se movieron a la raíz del repositorio el 2026-11-30.

## 6. Qué se aprueba y quién

| Objeto | Aprueba | Evidencia |
|---|---|---|
| Fase del expediente | Dueño del producto | DEC en el registro |
| Decisión de negocio (DP) | Dueño del producto, con el cliente cuando aplique | DEC en el registro |
| ADR | Dueño del producto y responsable técnico | Estado "Aceptado" en el ADR |
| Especificación | Dueño del producto | Campo de aprobación de la especificación |
| Plan técnico de una especificación | Responsable técnico (coordinador con visto bueno humano) | Ficha de iteración |
| Funcionalidad terminada | Revisor y aprobador; después el dueño | Reporte de iteración |
| Entrega | Cliente de validación | Acta de aceptación |

## 7. Calendario

Este expediente no fija fechas. El calendario original (sprint del 26 de noviembre al 9 de diciembre) ya no es alcanzable porque al 29 de noviembre no hay código ni especificaciones aprobadas (C-32, R-01). El roadmap de `07-backlog/roadmap.md` ordena las entregas por dependencia y da tamaños relativos; las fechas las debe fijar el dueño del producto con el cliente.
