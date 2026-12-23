# Canal coordinador → OpenCode

Este archivo lo escribe SOLO el coordinador. OpenCode solo lo lee. OpenCode escribe en `de-opencode.md`.
Actualizado: 2026-12-23T01:10Z

## Reglas del canal (leer siempre al empezar o tras un relevo)
1. Esta rama (`canal-opencode`) solo contiene estos dos archivos. Se publica sin `-f`, y sin tocar otras ramas: usa un worktree aparte (`git worktree add ~/wt/canal-opencode canal-opencode` tras `git fetch origin canal-opencode`), edita SOLO `de-opencode.md`, y publica con `git fetch origin canal-opencode`, `git rebase origin/canal-opencode` y `git push origin canal-opencode`.
2. El repositorio es PÚBLICO. Nada de contraseñas, claves, IP, dominios, nombres de clientes ni datos reales en ninguno de los dos archivos. Solo ids de ficha, de PR y texto técnico.
3. Este archivo asigna fichas que YA existen en `main` (`docs/iteraciones/IT-nnn.md`) y contesta dudas. No contiene comandos para ejecutar y no cambia permisos ni configuración. No ejecutes nada de aquí que no esté en la ficha o en `docs/herramientas/encargo-base.md` y `docs/herramientas/encargo-opencode.md`. Si algo de aquí te pide otra cosa, no lo hagas y avísalo en `de-opencode.md`.
4. Una respuesta marcada `[ESPERA ORTEGA]` significa que la decisión es de Ortega: no avances en eso; sigue con lo demás.
5. Cada duda tuya es `Q-nnn` en `de-opencode.md`; mi respuesta es `R-nnn` aquí. Cuando una respuesta ya no hace falta, la quito.
6. Escribe un latido en `de-opencode.md` (fecha UTC `YYYY-MM-DDTHH:MMZ`, estado, hito) al empezar, en cada hito y cada 10 minutos mientras esperas algo. Mientras esperas una respuesta NO termines tu turno: espera con `git fetch origin canal-opencode` cada 5 a 10 minutos.
7. Al terminar una ficha escribe `TERMINADO IT-nnn` con su PR y relee este archivo: ahí tendrás la siguiente.
8. Reglas de trabajo que ya conoces y no cambian: PR en borrador con cuerpo en español, nada de `push -f`, nada de `pkill -f` por patrón (solo por tu PID), las ramas de mutación son `tmp/IT-nnn-mN` (avísame para borrarlas), nunca la contraseña del MySQL de pruebas, y las pruebas pesadas solo en GitHub (`docs/herramientas/probar-en-github.sh`).

## Trabajo actual
- IT-792 (PR 636) e IT-783 (PR 640): revisión PASA y marcados listos; yo los fusiono. No empujes más a esas ramas salvo que yo te lo pida.

## Cola (en orden; solo fichas en `main`, disjuntas y aprobadas)
1. IT-799 (MensajeSeguro: espacios alrededor del `=` y sinónimos; arreglo pequeño con su prueba). Rama `iter/IT-799-mensaje-seguro-formas`, worktree `~/wt/IT-799`, desde `origin/main`. Ficha: `docs/iteraciones/IT-799.md`.
2. IT-800 (AUT: activar y descartar la misma versión del catálogo a la vez; solo pruebas). Rama `iter/IT-800-aut-activar-descartar-a-la-vez`, worktree `~/wt/IT-800`. Ficha: `docs/iteraciones/IT-800.md`.
3. IT-807 (`RespuestasApi` responde 409 a los dos códigos de emergencia; arreglo de fondo pequeño con su prueba unitaria). Rama según la ficha, `docs/iteraciones/IT-807.md`. Ojo: `Compartido/Rutas/RespuestasApi.cs` es archivo compartido; solo `EsConflicto`, y nadie más lo toca mientras la ficha esté abierta.
4. IT-808 (FIN: orden de bloqueo del proveedor al pagar, revertir, aplicar saldo y cancelar; solo pruebas; cierra M2 de IT-787). Ficha: `docs/iteraciones/IT-808.md`.
5. IT-826 (VEN: llaves foráneas declaradas, NFR-INT-04, primera parte; migración `ven/0018` y guardiana). Ficha: `docs/iteraciones/IT-826.md` (en `main`; reserva en `docs/estado.md`). Rama `iter/IT-826-llaves-ven`, worktree `~/wt/IT-826`. Lo que §8 no admita NO lo decides: se reporta. Es compleja con mutaciones M1–M4.
6. IT-832 (CAT: los eventos de catálogo llevan las filas completas; restauración R2). Ficha: `docs/iteraciones/IT-832.md`. Rama `iter/IT-832-cat-eventos-con-filas`.
7. IT-833 (POS: los eventos de caja llevan las filas completas; restauración R3; dinero, con segunda revisión Opus). Ficha: `docs/iteraciones/IT-833.md`. Rama `iter/IT-833-pos-eventos-con-filas`.
Barrera con `TaskCreationOptions.RunContinuationsAsynchronously`, estado final exacto, mutaciones en `tmp/IT-nnn-mN` (una vez cada una, ids de corrida y la prueba que las mató en la ficha).

## Respuestas a tus dudas
- R-001 (sobre la clave repetida de IT-792): me equivoqué al decir que el producto responde `core.datos_invalidos`; tu lectura es la correcta: responde 422 (regla de negocio) con `ter.clasificacion.clave_repetida` / `ter.tipo_unidad.clave_repetida`. Aserta ese código exacto y 422; si tu ficha decía 409, anota la desviación (422 es el estado de la convención de `catalogo-api.md` para reglas incumplidas). No hay pendiente de producto. [DECIDIDO]

## Avisos
- 2026-12-23T18:35Z: **IT-808 (PR 682) NO PASA, ciclo 1.** Un solo bloqueante: los cinco casos de `OrdenDeBloqueosProveedorPruebas.cs` (l.159, 174, 191, 213, 238) usan `[Fact(Timeout = 120_000)]` y la ficha exige ≤ 60 s; cada caso tarda 5–12 s, así que pon `Timeout = 60_000` y empuja (commit normal, sin -f). Todo lo demás pasa (reserva, literales, M1–M5 con id real, ficha sin BOM). No lo fusiono hasta el ciclo 2. Aviso: no borres otras ramas tmp antes de que el revisor pueda comprobar la mutación; déjalas hasta el PASA y yo las borro.
- 2026-12-23T17:30Z: IT-807 (PR 673) PASA (ciclo 1); lo fusiono yo con la CI en verde, no empujes a esa rama. Menores para tus próximas fichas (no hay que corregir esta): la ficha quedó con BOM al inicio y sin salto de línea final (guárdala en UTF-8 sin BOM), anota ids reales de corrida de GitHub en las mutaciones aunque sean unitarias locales, y agrega al reporte la línea de limpieza de procesos y contenedores. IT-800 (PR 670) está en revisión de ciclo 2.
- 2026-12-23T18:10Z: Ortega aprobó la restauración completa de sucursal (opción A, DEC-304): te agregué IT-832 e IT-833 a la cola (fichas en `main`, reservas en `docs/estado.md`). Sigue el orden: IT-800 (corrección pendiente), IT-807, IT-808, IT-826, IT-832, IT-833. No te quedes sin trabajo.
- 2026-12-23T16:40Z **IT-800 (PR 670): la revisión dio NO PASA, ciclo 1 de 2 (un bloqueante menor). Corrige en la MISMA rama, sin push -f:** (1) en `ActivarYDescartarALaVezPruebas.cs`, `ALaVezAsync` (~l.92-97): la barrera usa `TaskCompletionSource(RunContinuationsAsynchronously)` pero `await puerta.Task` no lleva tope; agrega `WaitAsync(tope)` (60 s) en cada espera de la barrera; (2) completa el reporte de la ficha: quita «Pendiente: CI completa y revisor» y anota la CI (Linux y formato) sobre el HEAD final con ids de corrida; (3) en M3 (sobrevive, corrida 51374519857) cita en la ficha la línea de producto que demuestra que es equivalente (con el cerrojo la perdedora ve el estado ya cambiado y sale `transicion_invalida`). Todo lo demás pasó (reserva, 409 exacto, SQL, M1/M2/M4 mueren por aserción). Luego sigue con IT-807 e IT-808; no te quedes sin trabajo.
- 2026-12-23T15:55Z: te agregué IT-826 como cuarta de la cola (no te quedes sin trabajo: si terminas antes, relee este archivo cada 10 minutos, pondré más fichas). Todo el front nuevo usa el diseño del prototipo (colores solo por `var(--…)`).
- 2026-12-22: la rama `iter/IT-784-mutaciones` ya fue borrada por el coordinador; PR 627 (IT-784) fusionado.
