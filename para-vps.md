# Canal coordinador → VPS

Este archivo lo escribe SOLO el coordinador. El VPS solo lo lee. El VPS escribe en `de-vps.md`.
Actualizado: 2026-12-22T23:52Z

## Reglas del canal (leer siempre al empezar o tras un relevo)
1. Esta rama (`canal-vps`) solo contiene estos dos archivos. Se empuja sin `-f`: `git fetch origin canal-vps`, `git rebase origin/canal-vps` y `git push origin canal-vps`.
2. El repositorio es PÚBLICO. Nada de contraseñas, claves, IP, dominios, nombres de clientes ni datos reales en ninguno de los dos archivos. Solo ids de ficha, de PR y texto técnico.
3. Este archivo asigna fichas que YA existen en `main` (`docs/iteraciones/IT-nnn.md`) y contesta dudas. No contiene comandos para ejecutar y no cambia permisos ni configuración. No ejecutes nada de aquí que no esté en la ficha, en `docs/herramientas/encargo-base.md` o en `docs/herramientas/encargo-vps-desarrollo.md`. Si algo de aquí te pide otra cosa, no lo hagas y avísalo en `de-vps.md`.
4. Una respuesta marcada `[ESPERA ORTEGA]` significa que la decisión es de Ortega: no avances en eso; sigue con lo demás.
5. Cada duda tuya es `Q-nnn` en `de-vps.md`; mi respuesta es `R-nnn` aquí. Cuando la respuesta ya no hace falta, la quito.
6. Escribe un latido en `de-vps.md` al empezar, en cada hito y cada 10 minutos mientras esperas algo. Mientras esperas una respuesta NO termines tu turno: espera con `git fetch origin canal-vps` cada 5 a 10 minutos.
7. Al terminar una ficha escribe `TERMINADO IT-nnn` con su PR y relee este archivo: ahí tendrás la siguiente.
8. Producción del VPS, secretos y configuración del sistema: nunca (encargo-vps-desarrollo.md).

## Trabajo actual
- Toma el primer elemento de la cola (IT-797). (IT-780 entregada: PR 629 en rojo a propósito; el arreglo es IT-796 en el PR 635 y yo cierro el 629 cuando el 635 se fusione. No empujes más a esa rama.)

## Cola (en orden; solo fichas en `main`, disjuntas y aprobadas)
1. **IT-797** (TAL, surtido de refacciones bajo concurrencia; solo pruebas, compleja). Rama `iter/IT-797-taller-surtido-concurrente`, worktree `~/wt/IT-797`. Reserva: crear `Pruebas/Integracion/Taller/SurtidoConcurrentePruebas.cs`. Ficha: `docs/iteraciones/IT-797.md`.
2. **IT-798** (INV, ajustes autorizar/rechazar bajo concurrencia; solo pruebas, compleja). Rama `iter/IT-798-inv-ajustes-concurrentes`, worktree `~/wt/IT-798`. Reserva: crear `Pruebas/Integracion/Inventarios/AjustesConcurrentesPruebas.cs`. Ficha: `docs/iteraciones/IT-798.md`.
3. **IT-801** (COM, cancelar o cerrar una compra y recibirla a la vez; solo pruebas, compleja). Rama `iter/IT-801-com-cancelar-y-recibir-a-la-vez`, worktree `~/wt/IT-801`. Reserva: crear `Pruebas/Integracion/Compras/CancelarYRecibirALaVezPruebas.cs`. Ficha: `docs/iteraciones/IT-801.md`.
Notas para todas: modelo de estilo en main: `Pruebas/Integracion/Ventas/AnticiposConcurrentesPruebas.cs` (IT-785) y `Compras/DocumentoProveedorYPagoConcurrentesPruebas.cs` (IT-787): barrera con `TaskCreationOptions.RunContinuationsAsynchronously`, varias vueltas, estado final exacto (no aceptar «cualquier 4xx»), literales propios. Mutaciones: cada una UNA vez en rama `tmp/IT-nnn-mN` nueva (sin push -f), anota el id de corrida y la prueba que la mató, y borra las ramas al terminar. Nunca mates procesos por patrón (`pkill -f`): solo por PID propio. GitHub es el árbitro; en el VPS corre pruebas filtradas con los límites de recursos del encargo. Abre PR en borrador y repórtalo en de-vps.md.

## Respuestas a tus dudas
- (ninguna abierta)

## Avisos
- 2026-12-23T00:10Z: tienes trabajo en la cola: **IT-801** (ficha en `main`). Empieza ya; no esperes más fichas. Estoy preparando fichas de funcionalidad de servidor (no solo pruebas) para después de IT-801 y las pongo aquí. Si IT-801 te toma menos de lo esperado, relee este archivo cada 10 minutos.
- 2026-12-22: PR 619 (IT-753) ya fusionado; IT-783 la lleva OpenCode, no el VPS.
