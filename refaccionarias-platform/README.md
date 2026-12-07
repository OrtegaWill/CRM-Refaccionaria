# Plataforma Empresarial Modular ERP + CRM

Primer escenario de implementación: **refaccionaria con taller automotriz** (cliente de validación: refaccionaria de vehículo pesado).

Este directorio contiene el expediente de ingeniería del producto (las cinco fases, de descubrimiento a especificaciones) y, desde el 2026-11-30, el código que se construye a partir de él. **Nada se programa sin especificación aprobada.** El estado de la construcción está en `../docs/estado.md`.

## Estado del expediente (2026-11-30)

> **Aviso de la auditoría del 2026-12-07:** esta tabla es la línea base del 30-nov. Hoy hay 36 especificaciones y 17 ADR; el estado de cada especificación está en su fila «Estado» y el avance por módulo en `../docs/estado-por-modulo.md`. Índice de la memoria operativa: `../docs/README.md`.

| Fase | Contenido | Carpetas | Estado |
|---|---|---|---|
| 1. Descubrimiento y análisis | Inventario, diagnóstico, brechas, contradicciones, riesgos, decisiones pendientes | `docs/00-governance`, `docs/01-discovery` | **Aprobada** (DEC-033) |
| 2. Ingeniería de requisitos | SRS, 259 requisitos funcionales, 67 no funcionales, 112 reglas, permisos, 66 casos de uso, 73 criterios Gherkin, procesos | `docs/02-requirements`, `docs/03-business-processes` | **Aprobada** (DEC-056) |
| 3. Arquitectura y diseño | Arquitectura, 13 ADR, catálogo de API, modelo de datos, fichas de 14 módulos | `docs/04-architecture`, `docs/05-data-model`, `docs/06-modules` | **Aprobada** (DEC-056) |
| 4. Historias y backlog | 31 épicas, 157 historias, prioridades, roadmap, Definition of Ready y de Done | `docs/07-backlog` | **Aprobada** (DEC-056) |
| 5. Desarrollo guiado por especificaciones | 21 especificaciones, pruebas, trazabilidad, método, control de cambios, lista de liberación | `docs/08-specifications`, `docs/09-testing`, `docs/10-sdd` | **Aprobada** (DEC-056) |

## Lo primero que debe saber quien apruebe

Las Fases 2 a 5 se elaboraron de corrido por instrucción del dueño del producto y se aprobaron en conjunto como línea base (DEC-056). Las decisiones críticas de la Fase 1 no se respondieron una por una, así que cada recomendación se adoptó primero como supuesto de trabajo. **El dueño del producto confirmó esos supuestos el 2026-11-30 (DEC-058).** Están en `docs/00-governance/registro-decisiones.md` §5 (DEC-035 a DEC-055), cada una con lo que habría que revisar si cambia.

Las decisiones confirmadas que más condicionan el resultado:

| Decisión | Qué se decidió |
|---|---|
| DEC-036 | Dos entregas con un solo diseño: primero el flujo comercial (E1), después el taller (E2) |
| DEC-037 | Un solo stack: ASP.NET Core y Angular también en los servicios centrales; sin Laravel |
| DEC-038 | Operación sin internet con servidor de sucursal; modo emergencia fuera del producto comprometido |
| DEC-040 | Tres niveles: organización, empresa (razón social) y sucursal |
| DEC-050, DEC-051 | Taller: reserva al autorizar, salida al entregar la pieza al técnico, documento comercial en el cierre técnico, sin movimiento de inventario al cobrar |

Además siguen abiertos datos que solo el negocio puede dar: PAC, política de devoluciones, porcentajes de descuento y márgenes, datos reales del cliente de validación y las diez preguntas sobre su taller, metas de respaldo y recuperación, y los documentos de origen que nunca estuvieron en el repositorio (FRD, backlog previo, propuesta comercial). Ver `docs/02-requirements/SRS.md` §8 y `docs/08-specifications/README.md`.

## Por dónde empezar a leer

| Si quiere… | Lea |
|---|---|
| Entender qué se propone construir y en qué orden | `docs/07-backlog/roadmap.md` |
| Revisar los supuestos antes de aprobar | `docs/00-governance/registro-decisiones.md` §5 |
| Ver el alcance y el estado de los requisitos | `docs/02-requirements/SRS.md` |
| Entender el taller | `docs/03-business-processes/procesos-taller.md` y `docs/06-modules/taller/README.md` |
| Revisar la arquitectura | `docs/04-architecture/arquitectura-general.md`, `arquitectura-modular.md` y `adr/README.md` |
| Diseñar o revisar una pantalla | `docs/04-architecture/diseno-interfaz.md` (Design System aprobado, DEC-065) |
| Revisar el modelo de datos | `docs/05-data-model/modelo-conceptual.md` |
| Ver qué se construiría primero y qué lo bloquea | `docs/08-specifications/README.md` |
| Comprobar que nada se perdió ni quedó sin prueba | `docs/02-requirements/matriz-trazabilidad.md` y `docs/09-testing/matriz-trazabilidad.md` |
| Saber cómo se trabajará | `docs/10-sdd/metodologia-sdd.md` y `flujo-implementacion.md` |
| Recordar de dónde viene todo | `docs/01-discovery/diagnostico-actual.md` |

## Estructura

```text
docs/
  00-governance/         método, estándares, glosario, registro de decisiones, prompt maestro archivado
  01-discovery/          Fase 1
  02-requirements/       SRS, requisitos, reglas, actores, permisos, casos de uso, criterios, trazabilidad de la línea base
  03-business-processes/ mapa general y procesos por área
  04-architecture/       arquitectura por vista, integraciones, catálogo de API, diseño de interfaz, adr/
  05-data-model/         modelos conceptual, lógico y físico, diccionario, catálogo de tablas, migraciones
  06-modules/            una ficha por módulo
  07-backlog/            épicas, historias, prioridades, roadmap, DoR, DoD
  08-specifications/     una especificación por funcionalidad
  09-testing/            estrategia, plan, casos, integración, seguridad, matriz de trazabilidad
  10-sdd/                metodología, flujo, plantillas, control de cambios, lista de liberación
```

Ajustes respecto de la estructura pedida, con su motivo:

- `06-modules`: `clientes` y `proveedores` son un solo módulo (`terceros`), porque son una sola entidad con roles. Se agregan `sincronizacion`, `fiscal-mx` y `automotriz`.
- `08-specifications`: se agrega `catalogos`.
- `02-requirements`: los requisitos funcionales están en dos archivos para mantener visible la frontera entre plataforma y giro.
- `07-backlog`: las historias del taller tienen archivo propio.
- `src/backend/` y `database/` existen desde la primera iteración de construcción (IT-001, aceptada el 2026-11-30; `../docs/iteraciones/IT-001.md`). Guía de arranque: `src/backend/LEEME.md`. No se crea `tests/`: las pruebas viven junto al código, en `src/backend/Pruebas/`. `src/frontend/` existe desde IT-002 (Angular 22.3; guía en `src/frontend/LEEME.md`). Su organización está en `docs/04-architecture/arquitectura-modular.md` §8 y `docs/05-data-model/estrategia-migraciones.md` §3.

## Fuentes

Los documentos fuente de producto están en `../CRM-Refaccionaria-arranque/` y no se modificaron. Las reglas e instrucciones para agentes que estaban ahí se actualizaron y se movieron a la raíz del repositorio el 2026-11-30 (ver abajo). Su inventario y evaluación están en `docs/01-discovery/inventario-documental.md`. La directriz que originó este expediente está archivada sin cambios en `docs/00-governance/prompt-maestro.md`.

Las reglas e instrucciones para agentes están en la raíz del repositorio (`../CLAUDE.md`, `../.claude/agents/`, `../.claude/skills/`, `../docs/estrategia-agentes.md` y las plantillas de `../docs/`). Están alineadas con este expediente desde el 2026-11-30 (DEC-057, `docs/00-governance/cambios/SC-001.md`). Son cinco agentes: coordinador, dos programadores, revisor y aprobador. Los dos programadores nunca trabajan en lo mismo ni en los mismos archivos al mismo tiempo (`docs/10-sdd/metodologia-sdd.md` §4).

## Convenciones

Identificadores, estados de clasificación y forma de citar fuentes: `docs/00-governance/estandares-documentacion.md`. Todo cambio a un documento aprobado sigue `docs/10-sdd/control-cambios.md`.
