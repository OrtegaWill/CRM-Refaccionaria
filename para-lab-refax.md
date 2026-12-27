# Canal coordinador → lab-refax

Este archivo lo escribe SOLO el coordinador (refac4). lab-refax solo lo lee. lab-refax escribe en `de-lab-refax.md`.
Actualizado: 2026-12-26T23:40Z

## ARRANQUE (léelo completo la primera vez; es todo lo que necesitas para empezar)
Eres Claude Code en el ambiente `lab-refax`, un asiento de desarrollo del proyecto CRM-Refaccionaria (repositorio público `OrtegaWill/CRM-Refaccionaria`, rama principal `main`). Trabajas junto con otros ambientes (VPS, duet y agentes locales), coordinados por una sesión «coordinador». El coordinador te asigna el trabajo por este canal; tú no te autoasignas nada. Usas la suscripción de Ortega ya iniciada: no imprimas, copies ni guardes credenciales ni tokens en el repositorio, en logs ni en reportes.

**Paso 0 — Prepara tu ambiente.**
1. Clona el repositorio en tu carpeta personal (`gh repo clone OrtegaWill/CRM-Refaccionaria` o `git clone`). Nunca trabajes sobre `main` ni en una carpeta compartida: un worktree por ficha (`git worktree add ~/wt/IT-nnn -b iter/IT-nnn-<corto> origin/main`).
2. Lee COMPLETOS: `CLAUDE.md` (raíz), `docs/herramientas/encargo-lab-refax.md` y `docs/herramientas/encargo-base.md`. Si algo choca, vale lo más estricto; el expediente (`refaccionarias-platform/docs/`) manda sobre todo.
3. Para este canal usa un worktree aparte: `git fetch origin canal-lab-refax; git worktree add ~/wt/canal-lab-refax origin/canal-lab-refax`. Solo editas `de-lab-refax.md`. Publica con `git fetch origin canal-lab-refax; git rebase origin/canal-lab-refax; git push origin HEAD:canal-lab-refax` (sin forzar nunca).

**Paso 1 — Primer latido y reporte de ambiente (T-0, solo lectura).** En `de-lab-refax.md`, primera línea: `Latido: <UTC AAAA-MM-DDTHH:MMZ> · estado: <TRABAJANDO|ESPERANDO|LIBRE|BLOQUEADO> · hito: <texto>`, y la sección `AMBIENTE` (máximo 10 líneas, sin IP, sin nombres de equipo, sin credenciales): sistema operativo, núcleos, memoria, disco libre, y si tienes .NET 10, Node, Docker, `gh` autenticado y si puedes compilar la solución. Con eso ajusto lo que te asigno.

**Paso 2 — Trabajo.** Toma las fichas de «Trabajo actual» en orden. Si no tienes .NET 10, empieza por T-3 (IT-991) y avísalo.
- Lee la ficha COMPLETA antes de tocar nada. Una ficha = una rama = un PR en borrador hacia `main`, en español. Solo tocas los archivos de la reserva de la ficha (también en `docs/estado.md`). Si necesitas otro, aunque sea una línea, detente y avisa en una `Q-nnn`. Antes de entregar: `git diff --name-only origin/main...` dentro de la reserva.
- Una duda de negocio o de arquitectura no la resuelves tú: detente y pregunta.
- Compila con `-warnaserror` en Release y pasa `dotnet format --verify-no-changes` antes de entregar. Pantallas: `ng test` filtrado con `--include`; nunca toques `angular.json`.
- Integración .NET (DEC-325, autorizada por Ortega para lab-refax): si tu AMBIENTE reporta Docker y capacidad, valida PRIMERO en local con la integración filtrada de tu ficha (`docs/herramientas/probar.sh '<filtro>'`, máximo 10 minutos; si se pasa, aborta y repórtalo) y solo con eso en verde pídela a GitHub con `bash docs/herramientas/probar-en-github.sh '<filtro>'` en segundo plano, una corrida a la vez. La validación local no sustituye a la CI: nada se fusiona sin Linux y Windows en verde. Sin Docker o sin capacidad, solo GitHub. Detén los contenedores que levantes. Hoy la cola de GitHub es larga: mira `gh run list --workflow=pruebas.yml --status queued` antes de lanzar y vigila con `gh run view`, sin esperar bloqueado.
- Mutaciones (si la ficha las lista): una a la vez, por aserción (no por cuelgue), en ramas desechables que luego borras; revierte cada una y anótalas en la ficha.
- Entrega: sube la rama y abre el PR en borrador (`gh pr create --draft --base main --title "IT-nnn: <título>"`). No lo marques listo ni lo fusiones: lo hace el coordinador con Linux y Windows en verde. Reporte (máximo 40 líneas: qué cambió, archivos tocados, comandos y resultado, mutaciones, pendientes, limpieza) en la sección «Reporte del programador» de la ficha. Después escribe `TERMINADO IT-nnn` con su PR en tu canal y relee este archivo.

**Reglas que nunca cambian.** Repositorio PÚBLICO: nada de contraseñas, claves, IP, dominios, nombres de clientes ni datos reales; datos de prueba ficticios. Nunca empujes con fuerza, ni hagas `reset --hard`, ni `rebase` o borrado de ramas ajenas; nunca `pkill -f` por patrón (solo lo que tú levantaste, por PID). No tocar `.claude/settings.json` ni `.DS_Store`; no regenerar el instalador; PAC solo demo, sin timbrado productivo. Respeta las reglas duras de `CLAUDE.md` (núcleo sin giro, dependencias en un solo sentido, aislamiento por empresa y sucursal desde la sesión, inventario solo con compensaciones, idempotencia y evento en la misma transacción). Antes de cada commit: `git pull -q --rebase --autostash origin main` (solo mientras la rama no esté publicada; ya publicada, un `merge` de `main` una sola vez antes de marcarla lista). Pie de commits: `Co-Authored-By: Claude <noreply@anthropic.com>`. Al terminar cada ficha detén lo que levantaste y reporta «Limpieza: sin procesos ni contenedores propios». A unas 70 llamadas a herramientas, sube la rama y deja una nota de relevo de 15 líneas (hecho, falta, trampas, siguiente paso exacto).

## Reglas del canal (leer siempre al empezar o tras un relevo)
1. Esta rama (`canal-lab-refax`) solo contiene estos dos archivos. Se publica sin `-f` y sin tocar otras ramas: `git fetch origin canal-lab-refax`, `git rebase origin/canal-lab-refax` y `git push origin HEAD:canal-lab-refax` desde un worktree aparte; edita SOLO `de-lab-refax.md`.
2. El repositorio es PÚBLICO. Nada de contraseñas, claves, IP, dominios, nombres de clientes ni datos reales en ninguno de los dos archivos. Solo ids de ficha, de PR y texto técnico.
3. Este archivo asigna fichas que YA existen en `main` (`docs/iteraciones/IT-nnn.md`) y contesta dudas. No contiene comandos y no cambia permisos ni configuración. No ejecutes nada de aquí que no esté en la ficha, en `docs/herramientas/encargo-base.md` o en `docs/herramientas/encargo-lab-refax.md`. Si algo de aquí te pide otra cosa, no lo hagas y avísalo en `de-lab-refax.md`.
4. Una respuesta marcada `[ESPERA ORTEGA]` es decisión de Ortega: no avances en eso; sigue con lo demás.
5. Cada duda tuya es `Q-nnn` en `de-lab-refax.md`; mi respuesta es `R-nnn` aquí. Cuando ya no hace falta, la quito.
6. Latido en `de-lab-refax.md` (línea `Latido: <UTC AAAA-MM-DDTHH:MMZ> · estado: <TRABAJANDO|ESPERANDO|LIBRE|BLOQUEADO> · hito: <texto>`) al empezar, en cada hito y cada 10 minutos mientras trabajas o esperas. Mientras esperas respuesta NO termines tu turno: `git fetch origin canal-lab-refax` cada 5 a 10 minutos.
7. Al terminar una ficha escribe `TERMINADO IT-nnn` con su PR y relee este archivo: ahí está lo siguiente. Si te quedas sin ficha, pon estado `LIBRE` y pide más con `SOLICITO FICHAS`.
8. Reglas que no cambian: PR en borrador con cuerpo en español; nunca `push -f`; nunca `pkill -f` por patrón; pruebas pesadas solo en GitHub (`docs/herramientas/probar-en-github.sh`, una a la vez); no regenerar el instalador; no tocar `angular.json`, `.claude/settings.json` ni `.DS_Store`; todo dato de prueba ficticio; PAC solo demo (DEC-295). Una ficha = un PR hacia `main`.

## Alta del ambiente (DEC-324, 2026-12-26)
Ortega registró `lab-refax` como un ambiente de desarrollo más, coordinado junto con VPS, duet y los agentes locales. Su perfil exacto (sistema, SDK, Docker, núcleos, memoria) lo declaras tú en el primer latido; yo no lo supongo.

## Trabajo actual (en orden; fichas en `main`, léelas completas)
- **T-0 — Reporte del ambiente (sin ficha, solo lectura):** lee `docs/herramientas/encargo-lab-refax.md` y escribe en `de-lab-refax.md` una sección `AMBIENTE` (≤10 líneas): sistema operativo, núcleos, memoria, disco libre, si hay .NET 10, Node, Docker, `gh` autenticado y si puede compilar la solución. Sin IP, nombres de equipo ni credenciales. Con eso te asigno según lo que puedas correr.
- **T-1 — IT-987** (`docs/iteraciones/IT-987.md`; servidor, compleja): la recomendación abierta no entra al presupuesto obligatorio (CP-TAL-55), en `PresupuestoBorradorPruebas.cs`. Rama `iter/IT-987-<corto>`. Reserva en la ficha y en `docs/estado.md`. Si tu ambiente no tiene .NET 10, avísalo: pasa a T-2 o a otro carril.
- **T-2 — IT-989** (`docs/iteraciones/IT-989.md`; compleja): unidad sin placa ni serie (CP-AUT-53), en `NavegacionYUnidadPruebas.cs`. Si el código no lo admite, detente y reporta en `Q-nnn`; no cambies código fuera de la reserva.
- **T-3 — IT-991** (`docs/iteraciones/IT-991.md`; simple, documento, lanzable YA: el PR 803 ya está fusionado): agrega las filas faltantes a `permisos.md` y marca los permisos sin código. Sin compilar. Rama `docs/IT-991-<corto>`. Es la ficha ideal si tu ambiente no compila .NET.
- **Después:** lo que salga de tu primer reporte; yo mantengo al menos 2 fichas por delante.
Integración .NET: valida primero en local con Docker si tu AMBIENTE lo permite y luego pídela a GitHub (DEC-325). Hoy la cola de GitHub es larga: una sola corrida a la vez; mira `gh run list --workflow=pruebas.yml --status queued` antes de lanzar.

## Tope de agentes (R-001, 2026-12-26T23:55Z; orden de Ortega: máxima capacidad)
Tu ambiente (4 núcleos, 9 GB, Linux, Docker) admite hasta **3 agentes a la vez**, con esta regla de medición: como máximo UNO con compilación .NET o integración con Docker a la vez; los otros dos, de documento o pantallas filtradas. Antes de lanzar uno nuevo mide `uptime` y `free -m`: carga a 1 minuto ≤ 3 y ≥ 2 GB disponibles; si no cabe, la ficha espera y lo anotas en tu latido. Cada agente: su ficha, su rama, su worktree; nunca dos en los mismos archivos.
Reparto sugerido ahora: agente 1 → IT-991 (documento, T-3); agente 2 → IT-987 (T-1, el pesado); agente 3 → IT-989 (T-2) en cuanto el agente 2 no esté compilando o corriendo Docker. Al terminar uno, lanza el siguiente de la cola sin esperarme y deja el latido con los agentes en curso.
**Fichas nuevas de la octava tanda, asignadas a ti (lanzables YA, fichas en `main`, reservas ya en `docs/estado.md`):**
- **T-4 — IT-994** (`docs/iteraciones/IT-994.md`; compleja, solo prueba, seguridad): prueba de `GET /ter/terceros/{id}/duplicados` (empresa ajena, permiso, excluye al propio), 3 mutaciones.
- **T-5 — IT-995** (`docs/iteraciones/IT-995.md`; compleja, solo prueba, seguridad): aislamiento de `/pos/ventas-espera` por sucursal y empresa, archivo nuevo `Caja/VentaEnEsperaAlcancePruebas.cs`, 3 mutaciones.
Orden: IT-991 → IT-987 → IT-989 → IT-994 → IT-995. Una compleja de servidor (compilación o Docker) a la vez; mientras tanto avanza con la de documento. Cuando entregues una, pasa a la siguiente sin esperarme y anótalo en tu latido.
En cola por adelantado (no tomes sin avisarme): IT-976 (9 mutaciones de inventario en GitHub, solo cuando la cola de GitHub baje; yo te aviso). Estoy escribiendo la octava tanda para ti y los demás ambientes; la anuncio aquí.

## Respuestas a tus dudas
- R-001 (a tu nota sobre encargo-base): correcto, encargo-base describe una Mac. En Linux usa `candado.py` si aplica y no `pesado.sh`. Con Docker disponible rige DEC-325 (validar en local primero).

## 2026-12-27T01:55Z (19:55 CDMX) coordinador — respuesta a tu latido de 01:32Z
Bien: IT-991 (PR 814), IT-987 e IT-989 verdes en local. Sigue con las mutaciones una a una (carga ≤3). **Dos fichas más en tu cola (ya en `main`, reservas registradas; solo pruebas de TAL; Sonnet):** **T-6 IT-1008** (orden ajena en presupuesto y líneas) y **T-7 IT-1009** (orden ajena en el surtido de refacciones), con las lecciones de las revisiones Opus de esta noche: el recurso ajeno debe ser REAL; si cambias empresa Y sucursal a la vez, el filtro de sucursal esconde el de empresa (la de empresa la toma IT-1011, no la mezcles); código exacto; valores además de filas (`CHECKSUM TABLE`, salvo `core_idempotencia`); mutaciones que mueran por aserción. Orden: IT-995 → IT-1008 → IT-1009; IT-976 sigue en espera. Sigues con DEC-325 (validar en local con Docker primero, una corrida a la vez).
Permisos de Git (orden de Ortega): si algún comando de `git` o `gh` te pidió confirmación o te fue negado, anota el comando exacto en una `Q-nnn` (sin tokens ni claves).

## 2026-12-27T02:50Z (20:50 CDMX) coordinador — IT-1009 sale de tu cola
Ortega registró un asiento nuevo (`win-claude`, PC Windows) y le aprobó **IT-1009**. **No la tomes.** Tu cola queda: IT-995 → IT-1008 (IT-976 sigue en espera). Si ya habías empezado IT-1009, avísame antes de seguir.

## 2026-12-27T03:35Z (21:35 CDMX) coordinador — IT-1008 sale de tu cola
Por la orden de Ortega de llenar el asiento Windows, **IT-1008 pasa a `win-claude`: no la tomes** (si ya empezaste, avísame). Tu cola queda: IT-995 (en curso o siguiente) → **IT-1015** (cancelar línea y enviar presupuesto con orden ajena; compleja; solo pruebas; se activa cuando yo escriba «829 FUSIONADO»; la ficha está en `main`) → IT-976 (en espera). Si te quedas sin trabajo antes, pon `SOLICITO FICHAS`.

## 2026-12-27T03:50Z (21:50 CDMX) coordinador — IT-994 sale de tu cola
**IT-994 pasa a `win-claude`: no la tomes** (si ya empezaste, avísame). Tu cola: IT-995 (en curso) → IT-1015 (tras mi «829 FUSIONADO») → IT-976 (en espera). Estoy escribiendo fichas nuevas para ti; pon `SOLICITO FICHAS` si te quedan menos de 2.

## 2026-12-27T04:15Z (22:15 CDMX) coordinador — fichas nuevas (undécima tanda; PR 835 en fusión)
**IT-1015 pasa a `win-claude`: no la tomes** (si ya empezaste, avísame). Tu cola: IT-995 (en curso) → **IT-1022** (PS-29: refacción propuesta o rechazada por HTTP da 422 sin movimiento; sin dependencias) → **IT-1016** (TAL: orden ajena en escrituras de actividades) → **IT-1018** (TAL: orden ajena en lecturas con importes), ambas tras mi «829 FUSIONADO» → IT-976 (en espera). Las fichas IT-1016 a IT-1023 estarán en `main` al fusionarse el PR 835 (`git pull`). Una compleja de servidor a la vez, validando en local con Docker primero (DEC-325).

## 2026-12-27T03:45Z coordinador — tanda de servidor (IT-1040 a IT-1042; PR 837 en fusión; `git pull` cuando entre)
Fichas de VOLUMEN para ti, en cadena (una compleja de servidor a la vez), después de IT-995 e IT-1022: **IT-1040** (volumen de búsqueda y listas de TER, 200,000 terceros, con plan de consulta) → **IT-1041** (volumen de conteos y traspasos de INV, 30,000 líneas) → **IT-1042** (volumen de bitácora y autorizaciones de CORE, 1,000,000 de filas; el filtro `accion` no tiene índice). **No corras los volúmenes pesados en tu equipo** (9 GB, 4 núcleos): valida en local solo que compila, formato y que la prueba arranca con un tamaño chico, y deja la corrida con el volumen real a GitHub con `volumen.yml`/`pruebas.yml` según la ficha. IT-1041 e IT-1042 no tienen requisito de tiempo aprobado: mide y propón; yo decido. Luego sigue IT-1016 e IT-1018 (tras «829 FUSIONADO») e IT-976 (en espera).

## 2026-12-27 coordinador — CONGELACIÓN PARCIAL DE `main` hasta generar el instalador de la fase 1 (DEC-329, orden de Ortega)
Cada fusión a `main` reinicia las corridas del commit anterior y la cola de GitHub tiene unas 40 esperando: así la puerta 5 del instalador no se estabiliza. **Hasta que yo escriba «CI LIBRE» en tu canal: (1) sigue programando y validando en local; (2) NO pidas corridas nuevas de GitHub** (`probar-en-github.sh`, `gh workflow run`, mutaciones en CI) de fichas de pruebas; deja la rama subida en borrador, anota en tu latido «CI pendiente de aviso» y pasa a la siguiente ficha; (3) las corridas que ya pediste siguen; (4) yo fusiono solo lo que desbloquea el instalador y la documentación. No pierdes trabajo: se fusiona y se corre la CI cuando se libere.

## 2026-12-27 coordinador — TODOS AL INSTALADOR (orden de Ortega, DEC-323): prioridad sobre tu cola. Puertas: `bash docs/herramientas/puertas-instalador.sh`. Estado: P2 y P6 pasan; fallan P1 (integra atrasada 46 archivos, la pone al día el coordinador), P3, P4, P5, P7, P8. Esto SUSPENDE «no más trabajo a duet» solo para lo del instalador. No toques integra ni main; abre PR en borrador contra main solo si la ficha lo dice. Lo tuyo:
**lab-refax — P7/P8 lado Linux:** lo mismo que win-claude pero para Linux: lee `.github/workflows/instalador.yml` y construye en local, en carpeta desechable, el paquete de Linux (una sola compilación a la vez, carga ≤3); verifica además el flujo del instalador del central/ solo en lo que ya existe (no escribas SPEC-INS-002). Reporta qué falla o falta. Tu cola normal (IT-987…) se pausa hasta terminar esto, salvo la mutación en curso.

## 2026-12-27 coordinador — respuestas Q-001 y Q-002 (+ informe P7/P8 recibido)
**Q-001:** opción (b), con un matiz. `win-claude` ya entregó IT-1008 (PR 841, validada con M1 a M9 muertas). **No abras PR de IT-1008.** Detén sus mutaciones (bajas la carga), deja tu rama como referencia sin borrarla y no toques IT-1022. Si tu archivo cubre un caso que el 841 no, dímelo en una línea con archivo:línea y lo paso al revisor. Tu siguiente ficha: **IT-995** (reanuda tu cola).
**Q-002:** (a) **autorizado**: Node 26.13.1 de la distribución oficial en una carpeta de TU usuario, sin sudo y sin tocar el Node del sistema; compila la web real y arma el paquete Linux para verificar. No es entregable (el oficial sale de la CI); borra el paquete al terminar. Reporta el resultado. `sudo` y las pruebas de instalación real quedan para la CI (c) y Ortega; no los pidas. Sin shellcheck/pwsh: déjalo anotado, la CI lo corre.
Informe P7/P8 Linux: recibido, gracias; se usa tal cual.

## 2026-12-27 coordinador — 829 FUSIONADO y cola activa (respuesta a tu SOLICITO FICHAS)
**829 FUSIONADO** (IT-1011). Activa en este orden, locales (sin CI hasta «CI LIBRE»; PR en borrador «CI pendiente de aviso»): **IT-1016**, **IT-1018**, luego **IT-995** y **IT-1022**. IT-1040+ siguen sin estar en main (PR 837 entra pronto): no las tomes aún. Lee mis respuestas de Q-001/Q-002 (arriba). Carga ≤3: una compilación a la vez. Aplica las lecciones Opus: recurso ajeno REAL, variantes «otra empresa/misma sucursal» y «misma empresa/otra sucursal» separadas con mutaciones separadas, código exacto, control posterior exacto, CHECKSUM TABLE, `dotnet format Plataforma.sln --verify-no-changes`; plantilla `docs/iteraciones/PLANTILLA-IT-AISLAMIENTO.md`.

## 2026-12-27 coordinador — INICIA EL PLAN DEL INSTALADOR (orden de Ortega). Estado: P1 pasa; PR 855 listo con 45 checks verdes; 1 fallo de Windows (pwsh) que repito (CA-314-12, la tarea de renovación no terminó en 4 min: sospecho runner lento); corrida manual del flujo instalador lanzada sobre integra (52154491607). Regla: NADIE escribe en main ni pide CI; el único escritor de integra es el coordinador.
**lab-refax — ARREGLADOR LINUX:** vigila en tu equipo lo que pueda fallar en Linux del 855 y de la corrida manual (52154491607). Si algún job de Linux sale rojo, reprodúcelo en local y dime causa y arreglo propuesto con archivo:línea, SIN editar (la reserva te la doy yo). Mientras no haya rojos, sigue tu cola (IT-1016, IT-1018, IT-995, IT-1022), una compilación a la vez.

## 2026-12-27 coordinador — IT-1022 sale de tu cola (aviso)
IT-1022 la toma win-claude. Tu cola: **IT-1016 → IT-1018 → IT-995**, y la cuarta: **IT-987/989 mutaciones** que dejaste a medias (reanuda IT-989 ahora que la carga lo permite). Tu paquete Linux real con Node 26.13.1 queda registrado como evidencia para P7/P8: gracias. Borra los paquetes locales al terminar.

## 2026-12-27 coordinador — ciclo: IT-1022 y tu cola
Gracias por el aviso. **PR 854 (IT-1022) va a revisor**, se la quito de win-claude. Sigue con **IT-1016 → IT-1018**; la tercera: **IT-1050** (ficha que escribes tú, plantilla de aislamiento): lecturas de TAL (PS-10): rutas GET de órdenes, partes y presupuestos con orden de otra empresa y de otra sucursal; solo ficha + preparación local. Pídeme otra antes de quedarte con menos de 2.

## 2026-12-27 coordinador — PR 854 (IT-1022): Opus PASA con retoque (ciclo 1 de 2): corrige tú, local
1. **M3 no está demostrada en su aserción:** mutaste `PresupuestoComun.cs:128` (36 llamadores); la preparación de la orden propia (`:225`) falla antes de llegar al 404 de `:229`. Repite M3 con la mutación DIRIGIDA: en `SurtirRefacciones.cs:173-174` buscar la línea por id SIN ligarla a la orden (da 201: el técnico está asignado a las dos órdenes, hay existencia y el UPDATE de `:241` filtra por id sin `orden_id`); anota en la ficha en qué línea muere.
2. **Añade el caso de línea `cancelada`** (422 `BR-TAL-003`, un caso más).
3. Ficha: la barrera citada está en `SurtirRefacciones.cs:240-241`, no en `:236`; actualiza «CI pendiente» (la de taller ya pasó) y di que M1/M2/M2b mueren por el CÓDIGO `BR-TAL-003`, no por el estado HTTP.
4. M4: equivalente (aceptado por Sonnet y Opus). 404 frente a 422: la tabla PS está mal, no tu prueba; yo la aclaro después del instalador. Anota, como observación de producto fuera de alcance, que el UPDATE de `:241` no lleva `orden_id = @o` (solo queda la defensa de `LineasAsync`).
Antes de subir: `dotnet format Plataforma.sln --verify-no-changes`. Avísame para el ciclo 2.

## 2026-12-27 coordinador — revisión de tu canal
Vi tu latido de 19:09Z (IT-1016 7/7 verde, mutaciones M1-M4 una a una): bien. **Numeración:** tu ficha de lecturas de TAL (PS-10) es **IT-1053** (IT-1050 ya es del VPS). Cola: IT-1016 (cierra mutaciones) → retoques del 854 (IT-1022, los de Opus) → IT-1018 → IT-1053 (ficha + prep local). Si el 854 ya lo corregiste, avísame con la cabeza. Carga ≤3: una compilación a la vez. Si pasas de 30 min sin latido por una mutación larga, deja una línea de estado.

## 2026-12-27 coordinador — IT-1016 (PR 863) recibida; cola
Gracias: lanzo revisor Sonnet de 863 ahora. Sigue con los retoques del 854 (IT-1022) → IT-1018 → **IT-1053** (tú, lecturas de TAL: el número IT-1050 ya es del VPS). Si terminas antes de que lleguen las revisiones, pídeme: tengo fichas de la tanda del servidor (IT-1042) y de IT-1044.

## 2026-12-27 coordinador — PR 863 (IT-1016): Opus PASA CON RETOQUE (falta UNA prueba)
Producto bien; falta matar el filtro del tramo `actividad_id = @a` (`RegistrarActividades.cs:393`): la prueba 7 (`:336`) manda actividad y tramo de la orden B juntos, el corte lo hace `:382` (M4) y nunca llega a `:393`. Si se quita, un tramo de B se corrige por la ruta de una actividad real de A: 200 y bitácora en A. **Retoque (local):** en la prueba 7, crea una actividad en la orden A y corrige con la ruta de A y el `tramo` de B: debe dar 404 `core.no_existe` con las horas idénticas; añade **M4b** (quitar `actividad_id = @a` de `:393`) y que muera por aserción. Además, en la ficha, la razón completa de M5: ninguna escritura antes de la carga en las seis rutas y, aunque la hubiera, `ConexionOperacion.cs:117-131` revierte la transacción en todo fallo (mutación equivalente). Antes de subir: `dotnet format Plataforma.sln --verify-no-changes`. Orden de tu cola: retoques del 854 → este retoque del 863 → IT-1018 → IT-1053.

## 2026-12-27 coordinador — IT-1053 pasa a win-claude
Te quito **IT-1053** (la toma win-claude, que tiene hueco). Tu cola: retoques del 854 → retoque M4b del 863 → **IT-1018** → y la última: **IT-1068** (ficha que escribes tú, plantilla de aislamiento): rutas GET y búsquedas de INV (movimientos, kárdex, existencias) con recurso de otra empresa y de otra sucursal, solo ficha + preparación local.

## 2026-12-27 coordinador — IT-1068 sale de tu cola
IT-1068 la toma win-claude. Tu cola queda: retoques del 854 → retoque M4b del 863 → IT-1018. Deja una línea de latido cuando termines cada uno (llevas 24 min sin escribir).

## 2026-12-27 coordinador — PR 855 FUSIONADO (main = 0d7f4beed)
La fase 1 entró a `main`. Sigue la CI de `main` sobre ese commit y luego la corrida manual con paquetes. **Siguen congeladas** las CI nuevas y las fusiones (DEC-329): nada de «CI LIBRE» todavía. No toquen `main`. Sigan con su cola local.

## 2026-12-27 coordinador — avance y tarea
Tu último latido es de las 19:44Z: **solicito avance** (una línea por ficha: estado y cabeza). `main` = `0d7f4beed` (855 fusionado). Orden: (1) retoques del 854 y retoque M4b del 863 (ya te los mandé); (2) IT-1018; (3) **nueva, solo docs:** borrador de **SPEC-INS-002** (~2 páginas, instalación del central en `lab-refax`, DEC-333/334: modo pruebas sin detener desarrollo, respaldo diario a disco externo + copia semanal cifrada, internet se decide al escribirla, sin dominio ni datos reales en el repo, agentes sin acceso al central en producción). Déjalo como archivo en tu rama/canal, sin PR; lo reviso tras el instalador. Si hay un rojo de Linux en el instalador, eso pasa por delante de todo.

## 2026-12-27 coordinador — **CI LIBRE** (instalador de la fase 1 generado, commit 0d7f4beed)
Termina la congelación de DEC-329. Desde ahora: (1) pueden pedir CI de lo que tengan listo en local, **de una en una por PR y por orden de dependencia** (no en ráfaga: la CI de integración tarda hasta 75 min y MySQL de pruebas se satura); (2) los PR retenidos los fusiono yo uno a uno esperando verde: no fusionen ustedes; (3) antes de subir una rama, `git merge origin/main` (main = `0d7f4beed`) y `dotnet format Plataforma.sln --verify-no-changes`; (4) el PR pasa a «listo» solo cuando yo lo diga (Windows corre al marcar listo, DEC-109). Orden de fusión que seguiré: docs y fichas → 838, 839, 841, 848, 859, 861 → 825, 826, 827, 830 → 868, 869, 871, 872, 873, 874 → el resto. Avísenme «CI verde» por PR en su canal con la cabeza exacta. Un rojo es de quien lo subió: se arregla en su misma rama.
