# Análisis del sábado 5 y domingo 6 de dic (y lunes 7) y propuesta de mejora

Fuente: git, GitHub Actions y el registro de la sesión del coordinador. Las cifras de tokens son **estimaciones** a partir
de los reportes de cada agente (no hay medición automática).

## 1. Qué se logró
- 100 PR fusionados del 5 al 7 de dic (75, 23 y 7 por día); 1 217 commits.
- Integrados hoy: SYN-01 y SYN-02 (sincronización), F3 y C4 (finanzas y compras V1-b), TER para CRM, FX1 a FX3 del PAC
  (falso, puerto y adaptador), CI por módulo (DEC-242); en revisión: CR1 (CRM), AV1 (avisos), SYN-03.

## 2. Dónde se perdió rendimiento (con evidencia)
| # | Fallo | Evidencia | Costo |
|---|---|---|---|
| 1 | **CI desperdiciada:** 55 de 193 corridas de backend canceladas (28 %) y 10 en rojo | Marcar «listo para revisión» cancela la corrida en curso (cancel-in-progress); 4 reintentos manuales hoy | 30–60 min de espera por PR y turnos de CI repetidos |
| 2 | **Revisión que encuentra lo que el programador debió verificar:** 7 de 12 iteraciones dieron NO PASA en el ciclo 1 | formato (`dotnet format`), archivo suelto (`nice`) fuera de la reserva, contadores, pruebas faltantes, mutaciones vivas | un ciclo completo de programador + revisor Opus (~250 k tokens) |
| 3 | **El CI por módulo no ve a los consumidores:** la purga de IT-411 rompió pruebas de Transversales (`AC_IT021_3`) y de Sincronizacion que ningún grupo de la rama corrió | PR 259 en rojo, `main` con un fallo latente, PR 263 y 264 bloqueados, IT-420 de rescate | 2 PR bloqueados + 1 iteración extra |
| 4 | **MySQL compartido saturado:** ~2 200 bases huérfanas, OOM-kill al borrar (08:00) y antes (L58, L64, L65) | corridas lentas (421–494 s por tanda), pruebas que se agotan | tiempo, relevos y reintentos |
| 5 | **Relevos por llamadas (DEC-151):** IT-411 tuvo 3 relevos; IT-407, IT-419 también | las mutaciones esperan ~8 min cada una detrás de la cola de pruebas | tokens de re-lectura del contexto |
| 6 | **Prompts de encargo largos y repetidos:** cada lanzamiento lleva ~600 palabras de reglas (SDK, flock, pgrep, pkill, scratchpad…) | 25 lanzamientos hoy | decenas de miles de tokens del coordinador y de cada agente |
| 7 | **Errores repetidos que ya eran lección:** scratchpad compartido pisado (L55), `pkill -f` que mató su terminal, dos integraciones a la vez (`pgrep` que se encuentra a sí mismo) | IT-407/IT-412, IT-411 | ciclos y confusión |
| 8 | **Agente detenido por el verificador del modo automático** | IT-412, ciclo 2 | relevo manual |
| 9 | **Paso 0 que se detiene a esperar aprobación** (IT-419) | el programador entregó solo la ficha | un turno entero |
| 10 | **Subidas artesanales:** cada `sube-NNN.sh` se deriva a mano con python | 12 scripts hoy | llamadas del coordinador |
| 11 | **Archivo sensible subido al repositorio público** por la web (`respuestas_pac…`) | hallazgo C-01 de la auditoría | riesgo de privacidad |
| 12 | **Controles cada 20 min con trabajo repetido** (estado, PR, recursos, relanzar CI) | ~40 controles | tokens del coordinador |

## 3. Propuesta (ordenada por beneficio/esfuerzo)
**P1. «Puerta de entrega» obligatoria para el programador** (`docs/herramientas/antes-de-entregar.sh`). Un solo comando que
falla si: `dotnet format --verify-no-changes` (con el código compilado), Release `-warnaserror`, `git status` no está
limpio, el diff toca algo fuera de la reserva de la ficha, los contadores no cuadran, el grupo **completo** del módulo y de
sus **consumidores** no pasa. El revisor solo recibe ramas que la puerta aprobó. Meta: NO PASA en ciclo 1 de 58 % a ≤ 25 %.

**P2. Mapa de consumidores para la CI por módulo** (completa DEC-242): `grupos-ci.py` agrega, además de los grupos del módulo
tocado, los de los módulos que lo consumen o comparten tabla (SYN, CORE y contratos disparan Transversales). Evita rojos
latentes como el de la purga.

**P3. CI sin cancelaciones inútiles:** `concurrency` solo cancela por *push* nuevo, no por `ready_for_review`; Windows se
dispara por etiqueta o `workflow_dispatch` después de Linux en verde; `ver-pr.sh` distingue «cancelada» de «roja». Meta:
cancelaciones de 28 % a < 5 %.

**P4. Plan técnico pre-aprobado al lanzar:** el coordinador deja el plan en la ficha antes del encargo («plan aprobado») y el
programador no se detiene en el paso 0; el coordinador revisa la ficha en paralelo y corrige por mensaje.

**P5. Encargo corto con base común:** `docs/herramientas/encargo-base.md` (SDK, `flock`, esperas sin `pgrep` que se
auto-encuentra, prohibido `pkill -f`, carpeta propia, puerta de entrega, reporte) y cada encargo solo trae «IT-nnn, ficha,
reserva, riesgos». Reduce ~70 % del texto de lanzamiento y evita repetir L55 y compañía.

**P6. MySQL de pruebas sano:** cada fixture borra su base al terminar (o `finally`), tope de bases (`pl_*` > 150 → aviso),
limpieza programada en tandas pequeñas con pausa y solo sin conexiones, y Testcontainers por defecto para tandas > 285 s.
Meta: ningún OOM, tandas de 100–200 s.

**P7. Revisión proporcional:** Opus solo en dinero, permisos, seguridad y contratos compartidos; el resto, Sonnet. El revisor
**no repite** lo que ya consta verde en la ficha con el hash de commit; corre solo lo que el programador no corrió, la puerta
de entrega y 3 mutaciones. La CI es el árbitro de la regresión. Meta: −30 % de tokens por revisión.

**P8. Mutaciones acotadas:** la ficha lista ≤ 6 de riesgo real; el programador corre cada una una vez con un script común
(`mutar.py`) y el revisor repite 3. Sin esperas de 8 min: las mutaciones se encolan con el candado y se miden juntas.

**P9. Subidas y fusiones automáticas:** `docs/herramientas/sube.sh IT-nnn "título"` (rama, título y cuerpo desde la ficha) y
`integrar-listo.sh N` (aplica L62: unión + Arquitectura si faltan archivos de código de `main`; fusiona y trae `main` a las
ramas abiertas). Quita ~10 llamadas por PR.

**P10. Control del coordinador en un comando:** `docs/herramientas/control.sh` imprime en una llamada recursos, PR, ramas y
agentes; el ciclo pasa de 20 a 30 min si no hay PR en LISTO ni agentes por entregar. Los avisos de rojo/cancelado se
reintentan solos.

**P11. Higiene del repositorio público:** `.gitignore` y un control de secretos para `docs/respuestas*`, datos fiscales y
contactos; hallazgos de la auditoría (historial del archivo sensible: decide Ortega).

**P12. Medición por ola** (DEC-152): iteraciones, ciclos de revisión, % de CI cancelada, tokens estimados por iteración y por
revisión, tiempo medio de PR a fusión. Se publica en `docs/estado-por-modulo.md`.

## 4. Metas de la siguiente ola
| Indicador | Hoy | Meta |
|---|---|---|
| Revisiones con NO PASA en ciclo 1 | 58 % | ≤ 25 % |
| CI cancelada | 28 % | < 5 % |
| Rojos latentes en `main` por grupos no corridos | 2 en 2 días | 0 |
| Tokens por lanzamiento (texto del encargo) | ~900 palabras | ~150 |
| Tokens por revisión de rutina | ~125 k | ~85 k |
| OOM del MySQL de pruebas | 1 al día | 0 |

## 5. Orden de implementación sugerido
1. P3, P5 y P4 (cambian el método del coordinador; rápidas).
2. P1 y P2 (evitan los ciclos de revisión).
3. P6, P7, P8.
4. P9, P10, P11, P12.
Todo lo que cambie el método de trabajo lo decide Ortega (DEC-108).
