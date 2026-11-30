# Inventario documental

Fase 1 — 2026-11-29

## 1. Qué hay en el repositorio

Repositorio `CRM-Refaccionaria`, un solo commit ("Arranque", 2026-11-29). 44 archivos: 14 con contenido, 3 `.DS_Store` y 27 de metadatos de macOS en `__MACOSX/`. **No hay código fuente, scripts SQL, diagramas, prototipos, PDF, Word ni Excel.**

Todos los documentos están bajo `CRM-Refaccionaria-arranque/`.

| ID | Archivo | Fecha declarada | Fecha de archivo | Tamaño | Qué es | Evaluación |
|---|---|---|---|---|---|---|
| D-01 | `docs/requisitos_sistema_refaccionaria.md` | v1.0, 22 nov 2026 | 28 nov | 1,200 líneas | Visión, arquitectura y requisitos funcionales del "Sistema Integral para Refaccionarias" | Fuente principal de requisitos del ERP comercial. Fue editado después de su fecha sin cambiar la versión (ver §3) |
| D-02 | `docs/funcionalidad-minima-refaccionaria-v2.2.md` | v2.2, 27 nov 2026 | 28 nov | 715 líneas | Lista de módulos M-01 a M-26, opciones por módulo, MVP y olas P0–P6; modelo multi-empresa y dispositivos | Fuente principal de alcance y prioridad. Única fuente del taller. Tiene defectos de estructura (ver §3) |
| D-03 | `docs/estrategia-4-agentes.md` | 25 nov 2026 | 29 nov | 267 líneas | Método de trabajo con Claude Code: 4 agentes, bloques, cierres y aceptación | Proceso, no producto. Revela compromisos comerciales y calendario |
| D-04 | `CLAUDE.md` | 25 nov 2026 | 29 nov | 88 líneas | Instrucciones del repositorio: stack, 11 reglas duras, qué no construir | Resumen de reglas del FRD. Apunta a dos archivos que no existen |
| D-05 | `.claude/skills/reglas-refaccionaria/SKILL.md` | sin fecha (cita v2.2, luego ≥ 27 nov) | 29 nov | 116 líneas | RN-01 a RN-28 resumidas, descuentos, precios, inventario, POS, seguridad | Única copia disponible de las 28 reglas del FRD |
| D-06 | `.claude/skills/catalogo-partes/SKILL.md` | sin fecha (≥ 27 nov) | 29 nov | 86 líneas | Reglas del catálogo M-02 a M-06 y nombres de entidades | Incluye datos del catálogo inicial de Juquilita |
| D-07 | `.claude/skills/cfdi-40/SKILL.md` | sin fecha (≥ 27 nov) | 29 nov | 92 líneas | Reglas de facturación CFDI 4.0 (M-12) | Consistente con D-02 |
| D-08 | `.claude/agents/coordinador.md` | — | 29 nov | 51 líneas | Definición del agente coordinador | Proceso |
| D-09 | `.claude/agents/programador.md` | — | 29 nov | 39 líneas | Definición del agente programador | Proceso |
| D-10 | `.claude/agents/revisor.md` | — | 29 nov | 34 líneas | Definición del agente revisor | Proceso |
| D-11 | `.claude/agents/aprobador.md` | — | 29 nov | 47 líneas | Definición del agente aprobador | Proceso |
| D-12 | `docs/iteraciones/PLANTILLA-IT.md` | — | 29 nov | 35 líneas | Plantilla de ficha de iteración | Reutilizable en la Fase 5 |
| D-13 | `docs/aceptacion/PLANTILLA-ACEPTACION-FASE.md` | — | 29 nov | 24 líneas | Plantilla de acta de aceptación | Contiene nombre del cliente y monto del contrato |
| D-14 | `.gitignore` | — | 29 nov | 7 líneas | Exclusiones de git | No excluye `.DS_Store` ni `__MACOSX` |
| D-15 | Prompt maestro "Ingeniería integral de software y SDD" | 29 nov 2026 | — | — | Directriz del dueño del producto que redefine el producto como plataforma ERP + CRM | **No está guardado en el repositorio**; se recibió en la sesión de trabajo |

## 2. Documentos referenciados que no están en el repositorio

Estos faltantes son el hallazgo documental más importante: las fuentes disponibles son en buena parte resúmenes de documentos que no se pueden consultar.

| ID | Documento | Quién lo cita | Qué contiene según las citas | Impacto de no tenerlo |
|---|---|---|---|---|
| X-01 | `docs/nexus-autoparts-analisis-frd.pdf` — FRD Nexus Autoparts v1.0, 24 págs., 23 nov 2026 | D-03, D-04, D-05, D-11 | 18 módulos M-01–M-18 y 28 reglas RN-01–RN-28 | **Alto.** Es la fuente original de las reglas. Solo tenemos el resumen de D-05. No se puede verificar el texto exacto de ninguna RN ni la definición de M-14 |
| X-02 | `docs/backlog-mvp-claude-code.md` | D-03, D-04, D-08 | Historias de las épicas E0–E7 del MVP | **Alto.** Existe un backlog previo que la Fase 4 debe absorber, no duplicar |
| X-03 | Plan de sprint de 14 días, 26 nov – 9 dic 2026 | D-03 | Calendario de la Fase 1 comercial | **Alto.** Hoy (29 nov) ese sprint estaría en su día 4 y el repositorio no tiene código |
| X-04 | Propuesta comercial a Juquilita | D-03, D-11, D-13 | Fases 1/2/3, entregables y pagos | **Alto.** Define qué se le prometió al cliente y en qué fase está (o no está) el taller |
| X-05 | Especificación `01-modelo-datos.md` | D-05, D-06, D-07 | Modelo de datos (§4 catálogo, §9 fiscal) | **Alto.** Ya existe un modelo de datos previo con nombres de tablas |
| X-06 | Especificación `02-reglas-transversales.md` | D-05, D-06, D-07 | Reglas transversales (§6 fiscal, §11 catálogo) | Medio |
| X-07 | Especificación `06-integraciones.md` | D-06, D-07 | Integraciones (§1 PAC, §5 catálogo) | Medio. La numeración implica que existen también 03, 04 y 05 |
| X-08 | Plantillas de captura de catálogo (productos, aplicaciones, referencias) | D-02 §14.8, D-06 §6 | Formato de carga de datos de Juquilita | Medio |
| X-09 | Catálogo inicial de Juquilita (389 productos, 386 aplicaciones, 450 cruzadas) | D-06 §6 | Datos reales para pruebas | Medio |
| X-10 | Comparación con SIRE ERP (puntos 1 a 6) | D-02 §6 | Origen de M-19 a M-25 y de nómina | Bajo |
| X-11 | Paquete anterior de agentes (planner, developer, reviewer, explorer) | D-03, D-04 | — | Ninguno: OBSOLETO |
| X-12 | `docs/plan-maestro.md`, `docs/estado.md`, `docs/decisiones.md` | D-03, D-08 | Plan, cola de iteraciones y decisiones | Aún no creados. Su ausencia indica que la "Fase 0" de D-03 no se ha ejecutado |

## 3. Defectos de los documentos fuente

| Documento | Defecto | Consecuencia |
|---|---|---|
| D-01 | Dice v1.0 del 22 nov, pero contiene respuestas escritas dentro de §16 ("promedio ponderado", "2 semanas", "compartido por empresa"), nómina agregada al objetivo y "3 puntos de mostrador". El archivo es del 28 nov | Hay decisiones tomadas sin fecha ni versión. Se registran como "fuente única" |
| D-01 | Falta la sección 9.3 | Posible contenido eliminado |
| D-01 | §2 dice "2 cajas por sucursal, 3 puntos de mostrador, 10 cajas en total"; §18 dice "8 dispositivos" | Dimensionamiento incierto |
| D-02 | Las secciones 12 y 13 aparecen después de la 14; falta la 4.6; el título de §4 dice "M-01 a M-18" | La sección faltante corresponde probablemente a M-14 |
| D-02 | M-14 se menciona en §11 pero no está en la tabla de módulos ni definido en ningún lado | Módulo perdido; D-05 (RN-19, RN-20) sugiere que era Mercado Libre. Ver C-24 |
| D-02 | §6 remite a "ver sección 8" para lo que queda fuera, y §8 trata otro tema | Referencia rota |
| D-02 | Funcionalidades de taller aparecen dentro de módulos marcados como MVP (M-10, M-11, M-12, M-17, M-18) | Alcance del MVP ambiguo. Ver C-06 |
| D-04 | El punto 11 atribuye "una sola fuente de existencia" a RN-05 y RN-06; según D-05 esa regla es RN-19 | Cita equivocada |
| D-04 | Indica leer X-01 y X-02 antes de tocar código; ninguno existe en el repositorio | Instrucción incumplible |
| D-05, D-06, D-08 | Dicen MariaDB; D-01, D-04 y D-15 dicen MySQL | Ver C-02 |
| Repositorio | `__MACOSX/` y `.DS_Store` versionados | Ruido; se recomienda eliminarlos y agregarlos a `.gitignore` |

> **Nota del 2026-11-30 (SC-001).** Después de este inventario se actualizaron en el repositorio de arranque D-03 (ahora `docs/estrategia-agentes.md`), D-04, D-05 a D-07, D-08 a D-11 (el programador pasó a ser `programador-1.md` y se agregó `programador-2.md`) y D-12. Las citas de este expediente a esos documentos se refieren a la versión inventariada aquí, que se conserva en el historial del repositorio (commit `ccb942c`). Los hallazgos de esta sección sobre D-04, D-05, D-06 y D-08 quedaron atendidos por esa actualización, salvo `__MACOSX/` y `.DS_Store`.

## 4. Evaluación de vigencia

No se asumió que el documento más reciente sea el correcto. Criterio aplicado:

1. **D-15 (29 nov)** es la directriz vigente del dueño del producto sobre **visión y estructura** del producto. Lo que D-15 formula como "evalúa" o "analiza" se trata como PROPUESTO, no como requisito.
2. **D-01 y D-02** siguen siendo la fuente de las **funcionalidades** de la refaccionaria. D-15 exige expresamente que ninguna se pierda.
3. Entre D-01 (22 nov) y D-02 (27 nov) no hay evidencia de aprobación de ninguno. D-02 es posterior y más preciso en alcance, pero **omite** funcionalidades de D-01 (compras completas, cuentas por pagar, pedidos) sin declararlas descartadas. Una omisión no se interpretó como descarte.
4. **D-05, D-06 y D-07** son posteriores a D-02 y contienen decisiones fechadas (25 y 26 nov). Se consideran vigentes salvo contradicción.
5. Donde dos fuentes chocan y ninguna tiene evidencia de aprobación, el punto queda CONTRADICTORIO y genera una DP.

## 5. Solicitud de documentos

Para completar el análisis se necesita que el dueño del producto aporte X-01, X-02, X-04 y X-05 a X-07 (o confirme que ya no aplican), y que el prompt maestro D-15 se guarde en `docs/00-governance/`. Ver DP-06.
