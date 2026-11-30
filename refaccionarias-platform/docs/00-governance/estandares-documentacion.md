# Estándares de documentación

Versión 0.2 — 2026-11-29 — Estado: aprobado con la Fase 1 (DEC-033); la versión 0.2 agrega los identificadores de las Fases 2 a 5

## 1. Estados de clasificación

Todo hallazgo, decisión, requisito o regla lleva exactamente uno de estos estados:

| Estado | Significado | Quién puede asignarlo |
|---|---|---|
| CONFIRMADO | Está escrito en una fuente y ninguna otra fuente lo contradice, o el dueño del producto lo aprobó expresamente | Análisis (con evidencia) o dueño del producto |
| PROPUESTO | Lo sugiere el equipo de análisis o el prompt maestro como algo a evaluar; no es requisito | Análisis |
| PENDIENTE | Hace falta una decisión o un dato del negocio | Análisis |
| CONTRADICTORIO | Dos o más fuentes dicen cosas incompatibles | Análisis |
| OBSOLETO | Fue válido y una fuente posterior lo reemplazó de forma explícita | Análisis (con evidencia de reemplazo) |
| DESCARTADO | Una fuente lo excluye expresamente del producto | Análisis (con evidencia) o dueño del producto |

Reglas:

- Un elemento PROPUESTO nunca pasa a CONFIRMADO sin aprobación del dueño del producto registrada en `registro-decisiones.md`.
- "Fuente única" se anota cuando algo está CONFIRMADO por un solo documento; es evidencia más débil.
- La fecha de un documento no decide por sí sola cuál fuente gana (ver `inventario-documental.md` §4).

## 2. Identificadores

| Prefijo | Qué identifica | Dónde vive |
|---|---|---|
| D-nn | Documento fuente existente | `01-discovery/inventario-documental.md` |
| X-nn | Documento referenciado que no está en el repositorio | idem |
| DEC-nnn | Decisión recuperada o tomada | `00-governance/registro-decisiones.md` |
| CAP-nnn | Capacidad funcional ya definida en las fuentes (línea base a preservar) | `01-discovery/requerimientos-existentes.md` |
| C-nn | Contradicción | `01-discovery/matriz-contradicciones.md` |
| G-AREA-nn | Brecha (CORE, ERP, CRM, TAL) | `01-discovery/analisis-brechas.md`, `analisis-taller.md` |
| R-nn | Riesgo | `01-discovery/riesgos.md` |
| DP-nn | Decisión pendiente | `01-discovery/decisiones-pendientes.md` |
| M-nn, RN-nn, E-n | Identificadores **de las fuentes** (módulos v2.2, reglas del FRD, épicas del backlog). Se conservan tal cual para trazabilidad | fuentes |
| FR-MOD-nnn, NFR-ÁREA-nn, BR-MOD-nnn, UC-MOD-nn, AC-MOD-nn, ACT-nn | Requisitos, reglas, casos de uso, criterios de aceptación, actores | `02-requirements` |
| ADR-nnn | Decisión de arquitectura | `04-architecture/adr` |
| EP-MOD-nn, US-MOD-nnn | Épicas e historias | `07-backlog` |
| SPEC-MOD-nnn | Especificación | `08-specifications` |
| CP-MOD-nn, PI-ÁREA-nn, PS-nn | Casos de prueba, pruebas de integración y de seguridad | `09-testing` |
| SC-nnn | Solicitud de cambio | `00-governance/cambios` (se crea con la primera) |

Códigos de módulo propuestos: CORE, TER (terceros: clientes y proveedores), CAT, INV, COM, VEN, POS, FIN, CRM, FIS (fiscal México), AUT (extensión automotriz), TAL, SYN (sincronización y dispositivos), REP. Ver `propuesta-modularizacion.md`.

## 3. Cita de fuentes

Formato: `[D-02 §3.7]` = documento D-02, sección 3.7. Cuando la fuente es el prompt maestro del 2026-11-29 se cita `[D-15 §n]`.

## 4. Reglas de redacción

- Español, frases completas, sin abreviaturas no definidas en el glosario.
- Cada tabla de hallazgos incluye fuente, estado e impacto.
- No se crean archivos vacíos ni secciones "por completar".
- Ningún documento afirma que algo está aprobado sin referencia a una DEC.
