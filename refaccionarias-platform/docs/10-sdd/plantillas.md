# Plantillas

Fase 5 — 2026-11-29 — Estado: PROPUESTO

Plantillas para los artefactos del método. Las instrucciones entre corchetes se sustituyen; ningún campo se deja sin llenar: si no aplica, se escribe "No aplica" y por qué.

## 1. Especificación

Archivo: `docs/08-specifications/{carpeta}/SPEC-{MOD}-{nnn}-{nombre}.md`

```markdown
# SPEC-{MOD}-{nnn} — {Nombre de la funcionalidad}

| | |
|---|---|
| Módulo | {código} |
| Entrega | {E1, E2, V1, V2} |
| Estado | {Borrador, En revisión, Aprobada, En construcción, Implementada, Aceptada} |
| Depende de | {especificaciones cuyos contratos usa} |
| Decisiones | {ADR y DEC que la condicionan; supuestos no confirmados} |

## 1. Objetivo
{Una o dos frases: qué problema del negocio resuelve.}

## 2. Alcance
Incluye: {lista}
No incluye: {lista, con la especificación o entrega donde sí está}

## 3. Requisitos, reglas e historias
| Tipo | Identificadores |
| Requisitos | {FR} |
| Reglas | {BR} |
| Historias | {US} |
| Casos de uso | {UC} |
| Criterios de aceptación | {AC y CP} |

## 4. Entidades y modelo de datos
{Tablas propias; columnas que no estén en el diccionario de datos; tablas de otros módulos que se usan por contrato.}

## 5. Contratos
{API: operación, ruta, permiso; cuerpos de petición y respuesta de las operaciones no triviales; errores con el código de la regla. Contratos internos que ofrece y que usa.}

## 6. Flujos
{Pasos o diagrama de secuencia. Qué ocurre dentro de la misma transacción.}

## 7. Validaciones
{Validación, regla y respuesta.}

## 8. Excepciones y recuperación
{Situación y tratamiento. Incluir repetición de la petición, concurrencia y falla a mitad.}

## 9. Seguridad
{Permisos, restricción por dato, autorizaciones, datos sensibles, bitácora.}

## 10. Pruebas
{Por nivel: unitarias, integración, aceptación, concurrencia, rendimiento, interfaz.}

## 11. Plan técnico
{Entidades, contratos de entrada y salida, casos de uso, acceso a datos, rutas (rutas mínimas por módulo, DEC-067), eventos, migraciones, interfaz, archivos de otros módulos que se modifican, orden de implementación.}

## 12. Preguntas abiertas
{Numeradas. Una especificación con preguntas que cambian el diseño no puede aprobarse.}

## 13. Aprobación
| Aprobador | Fecha | Decisión |
```

## 2. Historia de usuario

Fila en `docs/07-backlog/`. Si se usa una herramienta de seguimiento, los mismos campos.

| Campo | Contenido |
|---|---|
| Identificador | `US-{MOD}-{nnn}` |
| Épica y módulo | `EP-{MOD}-{nn}` |
| Historia | Como {actor} quiero {funcionalidad} para {beneficio} |
| Precondiciones, flujo, alternativas, excepciones | Caso de uso `UC-…`, o texto si no existe |
| Requisitos | `FR-…` |
| Reglas | `BR-…` |
| Criterios de aceptación | `AC-…` o Gherkin propio |
| Dependencias | Historias previas |
| Prioridad | Entrega y MoSCoW |
| Complejidad | 2, 3, 5 u 8 |
| Casos de prueba | `CP-…` |
| Estado de aprobación | Pendiente, aprobada |

## 3. Ficha de iteración

Amplía la plantilla existente de las fuentes [D-12]. Archivo: `docs/iteraciones/IT-{nnn}.md`.

```markdown
# IT-{nnn} — {nombre corto}

## Entrada
- Programador asignado: {programador-1 o programador-2; uno solo}
- Rama: {iter/IT-nnn-nombre-corto}
- Especificación: {SPEC-…} en estado Aprobada (fecha de aprobación)
- Historias: {US-…}
- Definition of Ready verificada por: {quién} el {fecha}

## Dependencias revisadas
| Contrato o especificación | Estado |

## Plan técnico
| # | Tarea | Historia | Archivos a crear | Archivos a modificar | Migraciones | Pruebas |
Orden de implementación: {…}
Riesgos: {…}

## Archivos reservados
{Todo archivo o carpeta que la iteración crea o modifica. Exclusivos de su programador mientras la iteración esté abierta.}
Comprobado contra las reservas de la otra iteración abierta: {sí; quién y cuándo}
Ampliaciones de la reserva: {archivo, fecha, autorizó}

## Aprobación del plan
| Responsable técnico | Fecha | Decisión |

## Resultado
| Tarea | Estado | Cambio de código | Pruebas |
Criterios de aceptación: {cumplidos / pendientes}
Lista de verificación del revisor: {sin fallos / lista de fallos}
El cambio toca solo archivos reservados: {sí / no, lista}
Desviaciones respecto de la especificación: {ninguna / solicitud de cambio SC-…}
Documentos actualizados: {…}

## Aprobación de la funcionalidad
| Aprobador | Fecha | Decisión |
| Dueño del producto | Fecha | Decisión |
```

## 4. Registro de decisión de arquitectura (ADR)

Archivo: `docs/04-architecture/adr/ADR-{nnn}-{nombre}.md`

```markdown
# ADR-{nnn}: {Decisión en una frase}

- **Estado**: {Propuesto, Aceptado, Reemplazado por ADR-…}
- **Fecha**: {…}
- **Origen**: {requisitos, decisiones o contradicciones que lo motivan}

## Contexto
## Decisión
## Alternativas consideradas
| Alternativa | Por qué no |
## Consecuencias
```

## 5. Solicitud de cambio

Archivo: `docs/00-governance/cambios/SC-{nnn}.md`. Proceso en `control-cambios.md`.

```markdown
# SC-{nnn} — {Título}

| | |
|---|---|
| Solicita | {quién} |
| Fecha | {…} |
| Tipo | {requisito, regla, arquitectura, datos, API, funcionalidad, corrección de documento} |
| Urgencia | {bloquea una iteración, antes de la próxima entrega, sin urgencia} |

## Qué se pide cambiar y por qué
## Elementos afectados
| Elemento | Identificador | Cambio |
{Requisitos, reglas, casos de uso, criterios, historias, especificaciones, ADR, tablas, operaciones de API, eventos, pruebas, código ya construido, datos ya existentes.}

## Análisis de impacto
- Alcance y entrega: {…}
- Esfuerzo: {…}
- Datos existentes: {requiere migración: sí o no; cuál}
- Compatibilidad: {API, eventos, sucursales con versión anterior}
- Riesgos: {…}

## Alternativas
## Decisión
| Aprueba | Fecha | Decisión | Registro |
{DEC-… cuando cambia una decisión de negocio; ADR-… cuando cambia la arquitectura.}

## Cierre
{Documentos actualizados, con versión. Pruebas ajustadas. Matriz de trazabilidad regenerada.}
```

## 6. Caso de prueba

Fila en `docs/09-testing/casos-prueba.md`.

| Campo | Contenido |
|---|---|
| Identificador | `CP-{MOD}-{nn}`; si automatiza un criterio `AC-{MOD}-{nn}`, lleva el mismo número |
| Título | Qué verifica |
| Verifica | Criterio, regla y requisito |
| Nivel | Unitaria, integración, aceptación, extremo a extremo, seguridad, rendimiento |
| Datos y pasos | Gherkin o referencia al criterio |
| Resultado esperado | Observable |
| Estado | Por automatizar, automatizada, manual |

## 7. Acta de aceptación de entrega

Se conserva la plantilla de las fuentes [D-13]. Se le agregan tres anexos: lista de liberación completa (`checklist-liberacion.md`), matriz de trazabilidad de la entrega y lista de pendientes aceptados con su entrega destino.

## 8. Declaración de módulo

Lo que cada módulo registra ante el núcleo en su primera iteración.

| Campo | Contenido |
|---|---|
| Código y nombre | |
| Dependencias obligatorias | Códigos de módulo |
| Integraciones opcionales | Contratos que usa si están; eventos que escucha |
| Permisos | Código, descripción, si lleva límite, si es de autorizar |
| Parámetros | Clave, tipo, valor por defecto, rango, nivel más bajo de excepción |
| Eventos que publica | Tipo y versión |
| Procesos abiertos | Consulta que indica si hay algo que impida deshabilitarlo |
| Opciones de menú y rutas de interfaz | |
| Tipos de terminal que lo admiten | |
