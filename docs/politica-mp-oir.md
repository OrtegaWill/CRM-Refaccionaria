# Política maestra de máxima productividad, paralelismo y tokens (MP-OIR)

Emitida por Ortega el 2026-12-07 y registrada en DEC-249. Es política permanente para el coordinador y los agentes.
Este archivo es la versión **operativa y adaptada** (el texto íntegro de Ortega no se copia para no gastar contexto en cada
sesión). Si hay duda de intención, vale el principio rector de abajo.

**Alcance: política global de desarrollo.** Vive también en `~/.claude/CLAUDE.md` (carga automática en cada sesión) y se referencia desde `CLAUDE.md` del proyecto. Al iniciar sesión, el coordinador la lee junto con `docs/README.md` §3.

## Principio rector y orden de prioridad
Maximizar el trabajo útil por unidad de tiempo y de tokens; nunca recortar agentes ni trabajo solo para ahorrar tokens.
Orden: (1) objetivos y especificaciones; (2) calidad, seguridad, estabilidad; (3) trabajo productivo en paralelo;
(4) evitar errores y retrabajo; (5) tokens; (6) operaciones innecesarias.

## Cómo se aplica aquí (equivalencias con lo que ya rige)
| MP-OIR | Ya existía | Qué cambia |
|---|---|---|
| §2 paralelismo, sin tiempos muertos, sin tope arbitrario | DEC-141/181/210, regla de exclusividad (CLAUDE.md), orden de Ortega de no pasar 10 min sin agentes activos | **El tope de agentes deja de ser un número fijo** (antes «4 programadores de servidor»): se fija por medición: se lanza otro programador de servidor mientras la carga sea < 6 y la RAM libre > 2.5 GB y no haya riesgo de OOM del MySQL de pruebas; se vuelve a medir en cada control. Frontend, pruebas y documentación pueden ir en paralelo con el servidor **solo con contrato congelado** y archivos disjuntos |
| §3 tokens: contexto selectivo, encargos mínimos | DEC-151, P5 de DEC-247 (`docs/herramientas/encargo-base.md`) | Sin cambio: el encargo cita ficha, reserva y riesgos y remite a la base común |
| §3.4 modelos por complejidad | DEC-150/170/177 | Sin cambio (Sonnet de base; Opus en dinero, permisos, seguridad, contratos compartidos y concurrencia delicada) |
| §5 niveles de pruebas 1 a 4 | DEC-104, DEC-242 (CI por módulo), P1/P2 de DEC-247 | Nivel 1 = pruebas del cambio durante el desarrollo; **Nivel 2 incluye siempre a los consumidores reales** (lección del PR 259: antes de entregar, el grupo completo del módulo y de quien lo consume); Nivel 3 = grupo completo del módulo al cerrarlo (la CI por módulo lo hace por PR y la suite completa al cerrar módulo); Nivel 4 = suite completa (nocturna o al cerrar ola/versión) |
| §6 prevención de errores | puerta de entrega (P1) | Sin cambio |
| §7 cuellos de botella | turno de CI, `antes-de-subir.sh` | Sin cambio; el coordinador atiende primero lo que bloquea (p. ej. un rojo en `main`) |
| §10 `PROJECT_STATUS.md`, `SESSION_HANDOFF.md` | DEC-246, `docs/README.md`, `docs/CHECKPOINT.md`, `docs/estado-por-modulo.md` | **No se crean archivos con esos nombres** (la auditoría de memoria decidió no duplicar): el estado vive en `docs/estado-por-modulo.md` y el traspaso en la última entrada de `docs/CHECKPOINT.md` |
| §12 métricas sin inventar | P12 de DEC-247 | Sin cambio: solo cifras medibles; las estimaciones se rotulan como tales |
| §14 reportes concisos | DEC-230 (control cada 20 min, máx. 8 líneas) | Sin cambio: el control de Ortega se mantiene |

## Reglas que no cambian (interferencias resueltas a favor de lo existente)
- **Nada se programa sin especificación aprobada y plan aprobado** (DEC-032). El paralelismo no autoriza lanzar sin ficha.
- **Un solo programador por archivo** y una sola integración .NET local a la vez; el límite físico del servidor (8 GB) manda sobre el entusiasmo.
- **Revisión por sesión distinta** y con Opus en dinero/permisos/seguridad (DEC-170); el ciclo 2 lo verifica el coordinador.
- **Nada se fusiona sin Linux y Windows en verde** y sin la comprobación de unión (L62).
- Todo lo que cambie método lo decide Ortega (DEC-108): esta política es su decisión; los ajustes de detalle de arriba son del coordinador.

## Reglas operativas nuevas que salen de la política
1. Antes de lanzar, preguntarse: ¿qué más puede avanzar ahora en paralelo sin tocar los mismos archivos? Si hay respuesta y recursos, se lanza en el mismo turno.
2. Mientras un agente trabaja, el coordinador prepara fichas, contratos y la siguiente iteración (anticipar sin retrabajo).
3. Se reasigna o se parte la tarea de un agente que tarda de más (relevo), sin duplicar trabajo.
4. No se repiten pruebas exitosas sin motivo, y ningún resultado se marca aprobado si no se ejecutó.

5. **Regla de cero agentes inactivos (7-dic, orden de Ortega):** el coordinador nunca deja el equipo sin agentes activos por esperar CI, fusiones o un `main` en verde. Esperar la fusión de un PR **no** bloquea lanzar el siguiente trabajo: lanzar necesita ficha y reserva libre, solo fusionar necesita verde. En cada control de 20 minutos, lo primero que se mira es el número de agentes activos; si es menor que el cupo medido y existe ficha o plan aprobado, se lanza en ese mismo turno. Si no hay ficha, el coordinador la escribe o la delega al programador en el paso 0 con plan preaprobado (P4), y si de verdad no hay trabajo disponible lo dice con el motivo. Una espera sin agentes de más de 10 minutos es una falla del coordinador y se registra en `docs/lecciones.md`.
