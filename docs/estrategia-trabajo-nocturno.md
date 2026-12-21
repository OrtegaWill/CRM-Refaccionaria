# Estrategia de trabajo nocturno (21:00 a 09:00, hora de Monterrey)

Vigente desde el 2026-12-20 por orden de Ortega («trabajo intenso de 21:00 a 09:00»). La aplica el coordinador sin humano
presente. Complementa `docs/cola-de-trabajo.md` (qué sigue), `docs/control-uso-sesion.md` (carriles) y
`docs/politica-control-horario.md` (control de cada hora). No cambia ninguna regla dura de `CLAUDE.md`.

## 1. Hechos que mandan
- Equipo: Mac M2 de 16 GB con swap crónico (6.9 de 8.2 GB a las 21:11 del 12-20) y procesos del sistema que disparan la
  carga sin aviso. **Un solo trabajo pesado local a la vez** (compilar, `dotnet test`, `ng test`, Docker de la demo).
  Toda corrida pesada pasa por la fila única con candado (`docs/herramientas/probar.sh`, `candado.py`).
- La CI corre en GitHub (ubuntu y windows) y no usa la Mac. El repositorio es público: los minutos de Actions en
  ejecutores estándar no se cobran; el límite real es la concurrencia (unos 20 trabajos a la vez en la cuenta) y la
  regla DEC-178: **dos corridas completas de servidor en GitHub a la vez como máximo**.
- Flujos programados (UTC−6): `backend` 02:17 y `recorridos` 03:47 diarios; `volumen` los domingos 05:23. Corren solos.

## 2. ¿CI al empujar o por la mañana? Al empujar.
- Se empuja cada rama en cuanto el programador entrega y la CI de Linux corre de inmediato con el PR en borrador
  (DEC-109). Así una falla se corrige esa misma noche, con el agente todavía en contexto.
- Windows se dispara al marcar el PR listo (`gh pr ready`). Se marca **en cuanto el revisor da PASA** (o, si la ficha
  es simple, en cuanto Linux está en verde), no a la mañana: Windows tarda y a las 08:00 se juntaría todo.
- Diferir la CI a la mañana no ahorra nada (no hay cobro) y concentraría las corridas contra el tope de dos,
  justo cuando ya no hay tiempo de corregir. Lo único que «es por la mañana» es la **verificación final** (§6).
- Excepción: si hay dos corridas completas de servidor en curso, la tercera rama espera empujada sin PR o con el PR
  en borrador sin cambios; se abre o se actualiza al liberarse una.
- `instalador-central` con «puerto 443 ocupado» o `digest-mismatch` es infraestructura: `gh run rerun <id> --failed`
  una vez; si vuelve a caer, se anota y se sigue con lo demás.

## 3. Franjas
| Hora | Qué se hace | Agentes a la vez (tope) |
|---|---|---|
| 21:00–21:30 | Arranque: CLAUDE.md, última entrada del checkpoint, `git log`, `gh pr list`, medir; `caffeinate -dims` en segundo plano por 12 h (la Mac no debe dormirse); control de cada hora; lanzar lo primero de la cola | — |
| 21:30–02:00 | Programación principal: un programador de servidor (pesado) y uno ligero (pantallas, instalador que solo prueba en GitHub, documentación). El revisor entra al entregar cada ficha compleja | 3: 1 pesado + 1 ligero + 1 revisor |
| 02:00–05:00 | Igual. Ventana preferida para la corrida Docker de IT-730 A-3/A-4 (~10 min), solo con `antes-de-lanzar.sh` en PASA y la fila de pruebas libre; mientras corre, nadie más compila | 3 (2 mientras corre Docker) |
| 05:00–07:00 | Correcciones de revisión, fusiones con todo en verde, siguiente ficha solo si cabe antes de las 08:00 | 3 |
| 07:00–08:30 | Sin fichas nuevas. Solo correcciones de menos de 45 min, revisiones pendientes y `gh pr ready` de lo revisado | 2 |
| 08:30–09:00 | Paro ordenado (§6) | 0 al terminar |

**Tope por medición, antes de cada lanzamiento:** carga de 1 y 5 minutos ≤ 6, ≥ 2 GB de memoria disponible y swap
que no haya crecido más de 1 GB en la última hora (`antes-de-lanzar.sh` y `sysctl vm.swapusage`). Si no cabe, la ficha
queda en cola con el motivo anotado en el checkpoint. Con carga > 8 sostenida 10 minutos, el ligero se pausa por
`SendMessage` (nunca se matan procesos ajenos).

## 4. Qué se programa de noche y qué se deja a la CI
- **De noche, en la Mac:** código de fichas Aprobadas y la parte filtrada de sus pruebas (una integración .NET a la
  vez, 10 minutos como máximo; filtros de una clase; `ng test` solo de los archivos tocados), `dotnet format` del
  proyecto tocado, mutaciones listadas en la ficha.
- **A la CI:** la batería completa de servidor y de pantallas, Windows, los instaladores (Linux, Windows, central,
  demo), recorridos y volumen. Las fichas del instalador de Windows se prueban **solo** en GitHub: son el trabajo
  ideal para el carril ligero porque no cargan la Mac.
- **Nunca de noche:** dos `dotnet test` o un `dotnet test` con `ng test` a la vez; Docker de la demo con otra corrida.

## 5. Relevo y decisiones sin humano
- Cada agente: relevo a las 70 llamadas o unos 150,000 tokens con nota de 15 líneas; el reemplazo recibe un encargo
  corto que remite a la ficha (DEC-151). El que repite su reporte se detiene y se reemplaza (L6).
- Corrección tras revisión: agente nuevo, salvo que el autor lleve menos de 150,000 tokens.
- Dos ciclos de revisión como máximo; al segundo NO PASA, el coordinador decide: aceptar con menores anotados (solo si
  no es seguridad), o estacionar la ficha («espera a Ortega») y lanzar la siguiente de la cola.
- Dudas de negocio: hasta el 2026-12-26, la recomendación de la ficha por delegación (DEC-265), registrada. Lo excluido
  de la delegación (abajo, §8) se estaciona y va al informe de la mañana; no detiene el resto.
- El coordinador escribe el checkpoint en cada cambio de estado real (reporte, PR abierto o fusionado, ficha lanzada)
  con un solo commit; tras compactar, relee la última entrada antes de actuar (DEC-250).
- Al recibir cada reporte: `ps` y `docker ps` para confirmar que el agente no dejó procesos ni contenedores.

## 6. Cierre a las 09:00
1. 08:30: `SendMessage` a cada agente activo: terminar el paso en curso, commit y push de su rama, reporte. Nadie queda
   a mitad de una migración, una fusión o una corrida Docker; si una está corriendo, se espera a que termine.
2. 08:40: verificación final de CI: `docs/herramientas/ver-pr.sh <n>` de cada PR abierto; resultado de `backend`
   (02:17) y `recorridos` (03:47) de la noche; fusionar solo lo que diga `LISTO PR <n>`.
3. 08:50: `ps`, `docker ps` (bajar solo lo que levantó el coordinador; `mysql-pruebas` es compartido y no se toca),
   detener `caffeinate`, quitar los worktrees de ramas ya fusionadas.
4. 09:00: entrada nueva al final de `docs/CHECKPOINT.md`: fusionado, PR abiertos con su estado en Linux y Windows,
   fichas estacionadas y por qué, decisiones tomadas por delegación, preguntas para Ortega, siguiente paso exacto y lo
   que no debe repetirse. Commit y push a `main`.

## 7. Controles
- Control de cada hora (silencioso): medir, `gh pr list`, estado de CI, agentes vivos, lanzar lo que quepa.
- Antes de lanzar un pesado: `antes-de-lanzar.sh`. Antes de revisar: `antes-de-revisar.sh` (rama unida a `main`).
  Antes de subir: `antes-de-subir.sh`. Se respeta su resultado.
- Por la mañana, si los datos lo piden: `medir-agentes.py` contra la línea base de `docs/lecciones.md` (DEC-152).

## 8. Qué NO hacer de noche
- Aceptar por Ortega o por el cliente; firmar; activar pagos; PAC o timbrado real; usar datos reales del cliente;
  inventar precios, existencias, compatibilidades o políticas.
- Tocar secretos, la clave de firma, producción, la VPS del central, DNS o el dominio; poner un dominio o una IP en el
  repositorio.
- Regenerar el instalador o los paquetes 2026.12.17.2; editar `angular.json`; relajar pruebas del central.
- Programar algo sin especificación Aprobada o con un cambio de especificación sin aprobar (IT-732, IT-727c, DEC-292,
  autorización de terminales de DEC-277).
- Acciones destructivas de git (forzar push, borrar ramas remotas, reescribir `main`).
- Dos programadores de servidor en el mismo módulo a la vez, o una reserva que choque (`docs/estado.md`).

## 9. Riesgos
| Riesgo | Señal | Respuesta |
|---|---|---|
| La Mac se duerme o se reinicia | sin avance, agentes muertos | `caffeinate`; al volver, releer el checkpoint y relanzar desde la rama empujada |
| Swap llena / carga del sistema | carga > 8, swap libre < 0.5 GB | pausar el ligero, esperar 15 min, no lanzar |
| CI intermitente | mismo job cae y pasa al reintentar | un reintento; si se repite, lección y ficha |
| Cola de GitHub llena | > 2 corridas de servidor | empujar sin abrir PR; abrir al liberarse |
| Revisión atascada | 2 ciclos NO PASA | estacionar y seguir con la cola |
| Choque de archivos | `antes-de-revisar.sh` marca FUERA | detener; ampliar reserva solo si está libre |
