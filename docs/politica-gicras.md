# Política GICRAS: gestión del contexto y rotación de sesiones (por eventos)

Emitida por Ortega el 2026-12-07; registrada en DEC-250. **Se combina con DEC-246** (rotar al cerrar módulo, fase o hito;
nunca a mitad de una operación crítica) y con `docs/README.md` §5 y §6. Es política global: está también en
`~/.claude/CLAUDE.md` y se referencia desde `CLAUDE.md`. Este archivo es la versión operativa.

## 1. La revisión es por eventos, no por reloj
No se consulta «¿ya toca nueva sesión?» de forma constante. El coordinador hace **una evaluación breve** (estado verde,
amarillo, naranja o rojo) solo cuando ocurre alguno de estos eventos:
1. después de una compactación del contexto;
2. después de una integración importante (cierre de PR de módulo, de ola o de hito);
3. en un cambio de objetivo;
4. con varios errores repetidos (la misma falla o lección repetida 2 o más veces);
5. al terminar un bloque de trabajo extenso (una ola, una tanda de 4 o más iteraciones, un incidente largo);
6. cuando la herramienta avise de un límite de contexto.
El control de agentes cada 20 minutos (DEC-230) **no** es un evento de evaluación: solo informa. Sin evento, no hay evaluación.

## 2. Estados y acción
| Estado | Señales | Acción |
|---|---|---|
| VERDE | instrucciones presentes, sin repeticiones, seguimiento claro | continuar |
| AMARILLO | contexto extenso, cambios frecuentes de tema, alguna repetición | consolidar resultados de agentes, actualizar `docs/CHECKPOINT.md` y `docs/estado.md`; evaluar compactar |
| NARANJA | análisis repetidos, instrucciones omitidas, contradicciones, cerca del límite | verificar que la causa sea el contexto; actualizar documentos de continuidad; preparar el relevo; no empezar actividades grandes que queden a medias |
| ROJO | errores ya resueltos que reaparecen, decisiones perdidas, control de agentes perdido | suspender lo no esencial, consolidar, escribir la nota de relevo y recomendar el cambio de inmediato |
Porcentajes (solo si la herramienta los da; si no, no se inventan): 0-50 % normal; 50-65 % vigilar; 65-75 % evaluar el traspaso;
75-85 % considerar nueva sesión; más de 85 % priorizar el relevo ordenado. Un porcentaje solo no obliga a rotar si la sesión
sigue precisa y hay una operación crítica en curso (DEC-246). Una sesión deteriorada puede rotar con porcentaje bajo.

## 3. Primero descartar causas técnicas
Antes de culpar al contexto: error de código, especificación incompleta, documentación vieja, contratos incompatibles,
configuración, herramienta. Un relevo no esconde un problema técnico real.

## 4. Alternativas
A continuar · B compactar (conservando decisiones, pendientes, agentes activos e instrucciones permanentes) · C preparar el
relevo (documentos al día) · D cambiar de sesión. No se rota por rutina, por horario ni tras cada tarea o agente.

## 5. Relevo (cierre y arranque)
- **Cierre:** `docs/README.md` §6 (nota de 15 líneas al final de `docs/CHECKPOINT.md`: hecho, en curso, pendiente, archivos,
  errores abiertos, pruebas que faltan, agentes y su identificador, decisiones que no se tocan, siguiente paso exacto, lo que no
  debe repetirse). Antes: git limpio o explicado, PR y agentes activos listados, ningún proceso crítico a medias.
- **Nombre de la sesión nueva (obligatorio):** al hacer un relevo, el coordinador le deja a Ortega **el nombre exacto de la
  sesión siguiente** en el mensaje final, con el formato `coordinador-AAAAMMDD-HHMM-<tema>` (ejemplo:
  `coordinador-20261207-1800-v1c-cr2`), lo registra en la nota de relevo del CHECKPOINT y le da **la instrucción exacta para
  continuar** (abrir una sesión con ese nombre y el texto de arranque: «Lee CLAUDE.md, docs/README.md §3 y la última entrada de
  docs/CHECKPOINT.md y continúa desde el siguiente paso»). Claude Code no permite crear ni cerrar sesiones por cuenta propia:
  ese paso es manual de Ortega.
- **Arranque de la sesión nueva:** `docs/README.md` §3 (doce pasos). Presenta un resumen breve del estado recuperado y las
  discrepancias antes de continuar, y no repite lo ya hecho.

## 6. Equivalencias con los archivos que propone GICRAS
| GICRAS | Aquí (no se crean duplicados) |
|---|---|
| SESSION_HANDOFF.md | última entrada de `docs/CHECKPOINT.md` |
| PROJECT_STATUS.md | `docs/estado-por-modulo.md` y `docs/estado.md` |
| KNOWN_ISSUES.md | problemas conocidos de `docs/estado.md` |
| DECISIONS.md | `refaccionarias-platform/docs/00-governance/registro-decisiones.md` |
| PROJECT_CONTEXT.md | `CLAUDE.md` y `docs/README.md` |

## 7. Coordinación de agentes en el relevo
La nota lista, por agente: identificador, iteración, rama, estado y qué sigue. La sesión nueva comprueba con `git`, `gh pr list`
y la lista de agentes si siguen vivos antes de suponerlo, y no relanza lo que está en curso.

## 8. Reportes
Solo cuando un evento cambie el estado a amarillo o peor: una línea «ESTADO DEL CONTEXTO: …» con señales, riesgo y acción.
En verde no se reporta.
