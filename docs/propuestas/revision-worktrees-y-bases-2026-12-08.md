# Revisión de worktrees conservados y bases pl_* (2026-12-08)

Solo lectura; nada se borró (DEC-252). Base de comparación: `origin/main` (e2e75a4b). «Equiv.» = `git cherry origin/main HEAD` sin commits propios que falten (todo commit no-merge ya está en main por parche, aunque la rama quedó muy atrás o fue squash). Ninguno tiene sesión de Ortega ni proceso activo; IT-449 e IT-450 no se tocaron.

## Parte A: worktrees en /root/wt

| Worktree | Rama | Delante / atrás | Sin confirmar | PR | Prueba | Clase |
|---|---|---|---|---|---|---|
| IT-036 | iter/IT-036-bandeja | 2 / 4249 | 10 modificados + 2 nuevos (INV, SYN) | #38 fusionado | Rama en remoto. Lo sin confirmar es el trabajo de eventos completos (FotoDeDocumento, EventosCompletosPruebas); main ya lo tiene (commit b6a200a9 «IT-048 e IT-036 integradas») y evolucionó (difieren por antigüedad) | ARCHIVAR (guardar el diff sin confirmar como parche) y luego borrar |
| IT-186 | iter/IT-186-observador-de-procesos | 1 / 2220 | limpio | #117 fusionado | 1 commit = veredicto PASA de 16 líneas (docs/iteraciones/IT-186-revision.md); el código está en el PR | BORRAR |
| IT-413 | iter/IT-413-ci-por-modulo | 1 / 398 | limpio | #254 fusionado | 1 commit = veredicto PASA de 9 líneas; ficha en main (1 línea de diferencia) | BORRAR |
| IT-414 | iter/IT-414-fis-fx1 | 1 / 349 | limpio | #256 fusionado | Commit equiv. en main (650c17ee) | BORRAR |
| IT-228 | iter/IT-228-ter-ruta-importacion | 5 / 1944 | limpio | no | Equiv.: solo fusiones de main; la ruta de importación está en main (8 commits IT-228) | BORRAR |
| IT-231 | iter/IT-231-fin-saldos-iniciales-servidor | 4 / 1714 | limpio | no | Equiv.: solo fusiones; 21 commits IT-231 en main | BORRAR |
| IT-242 | iter/IT-242-ins-inicializacion | 2 / 1864 | limpio | no | Equiv.: solo fusiones; 9 commits IT-242 en main | BORRAR |
| IT-244 | iter/IT-244-pos-turno-devolucion | 26 / 1855 | limpio | no | 13 commits sin equivalente: el ciclo 2 (vencido/404, plazo de 30 s) con 4.ª revisión NO PASA. main registra «IT-244 se cierra sin integrar; IT-250 lleva lo aprobado» (cb269a54) y trae H3-H12 aparte. Es dinero: no se descarta sin rastro | ARCHIVAR (tag `archivo/IT-244-ciclo2` sobre la punta 7bde1df7) y luego borrar |
| IT-266 | iter/IT-266-apr-pos | 2 / 1765 | limpio | no | Equiv.: el acta de la ola POS 2 está en main (4366863e) | BORRAR |
| IT-271 | iter/IT-271-com-aviso-danados | 1 / 1608 | limpio | no | Equiv.: solo fusión; 14 commits IT-271 en main | BORRAR |
| IT-281 | iter/IT-281-fin-saldos-menores | 2 / 1554 | limpio | no | Equiv.: solo fusiones; 7 commits IT-281 en main | BORRAR |
| APR-pos | acta/pos-4dic | 1 / 2836 | limpio | no | Equiv.: el acta OLA-POS-2026-12-04 ya está en main | BORRAR |
| DOC-guia-pos | doc/guia-pos | 1 / 3068 | limpio | no | Equiv.: guía de prueba del POS en main (docs/guia-prueba-pos.md, evolucionada) | BORRAR |
| DOC-traz | docs/trazabilidad-pos | 1 / 2832 | limpio | no | Equiv.: matriz de trazabilidad en main (IT-289 y posteriores) | BORRAR |
| DOC-traz-fis | docs/trazabilidad-fis-crm | 1 / 2792 | limpio | no | Equiv.: ídem | BORRAR |
| UNION-0512 | prueba/union-0512 | 3 / 748 | limpio | no | Solo fusiones de IT-343, IT-363 e IT-365, ya integradas en main («Control: IT-343, IT-363 e IT-365 integradas», 00804d7b); rama de prueba | BORRAR |
| demo-h8 | (HEAD suelto) | 1 / 1576 | limpio | no | Solo la fusión de IT-273, integrada en main (PR #154) | BORRAR |
| demo-rev | (HEAD suelto) | 1 / 1546 | limpio | no | Solo fusión de main; contiene IT-283 (PR #158 en main) | BORRAR |

Totales: BORRAR 16, ARCHIVAR 2 (IT-036 parche, IT-244 tag), SUBIR 0, PREGUNTAR 0.
Notas: ninguna de las 16 ramas BORRAR ni IT-244 existe en el remoto (solo IT-036); se borran con `git worktree remove` y `git branch -D` (`-D` porque los squash no figuran como fusionadas). `/root/wt/IT-031-pendiente.patch` es un archivo suelto, fuera de alcance: no se tocó (PREGUNTAR aparte). Hay además un `stash@{0}` de IT-055 visible desde IT-036 (stash compartido del repositorio, no se toca).

## Parte B: bases en `plataforma-mysql-pruebas`

Contenedor activo desde hace 14 h (todas las bases nacieron en las últimas 14 h; UTC, ahora 13:21). Consultado con `docker exec` y la variable del contenedor, sin mostrar secretos.

| Grupo | Bases | Tamaño | Estado |
|---|---|---|---|
| pl_* con tablas (217 c/u) | 401 | 7 392 MB (≈ 7,2 GB; 18-38 MB c/u) | Última actualización entre 23:xx (ayer) y 07:05 de hoy |
| pl_* vacías (sin tablas) | 10 | 0 MB | Sin actualización |
| demo_* | 0 | 0 | No existen |
| Sistema (mysql, sys, information_schema, performance_schema) | 4 | 788 MB | NO tocar |

- Activas: `processlist` solo muestra 2 conexiones, ninguna sobre una `pl_*`; no hay procesos `dotnet test`/`testhost`; el único contenedor es este MySQL. No se verificó qué `pl_*` usan IT-449 e IT-450 (los nombres son aleatorios por corrida); la más reciente es `pl_3c5e108d_a40aa2333dbc446c` (última actualización 07:05 según `information_schema`, ahora 13:21 por `NOW()` del contenedor; las zonas horarias podrían diferir, así que las edades son aproximadas).
- Huérfanas con más de 24 h sin actualizar: 0 (el contenedor lleva 14 h). Con el criterio estricto no hay nada que borrar todavía.
- Criterio propuesto: borrar las `pl_*` sin conexión abierta y con más de 4 h sin actualizar (o vacías), revalidando justo antes de cada DROP. Hoy: 411 bases (401 + 10 vacías), ≈ 7,2 GB liberables. Lista exacta: `/tmp/claude-0/pl_borrar-2026-12-08.txt` (411 nombres, una por línea; se regenera con `SHOW DATABASES LIKE 'pl\_%'`).
- Riesgo: si IT-449 o IT-450 corren pruebas durante el borrado, sus bases en uso se rompen: por eso la revalidación por base (sin conexiones y sin cambios en 4 h).

## Texto de aceptación (copiar)

> Apruebo, DEC-252: (1) BORRAR los worktrees y sus ramas locales de /root/wt: IT-186, IT-413, IT-414, IT-228, IT-231, IT-242, IT-266, IT-271, IT-281, APR-pos, DOC-guia-pos, DOC-traz, DOC-traz-fis, UNION-0512, demo-h8, demo-rev. (2) ARCHIVAR y luego borrar: IT-036 (guardar su diff sin confirmar como parche en docs/archivo o fuera del repositorio) e IT-244 (tag `archivo/IT-244-ciclo2` en 7bde1df7 subido al remoto). (3) NO tocar IT-449, IT-450 ni IT-031-pendiente.patch. (4) BORRAR de `plataforma-mysql-pruebas` las 411 bases `pl_*` de la lista del documento, solo las que al momento del borrado no tengan conexiones y lleven más de 4 h sin actualizar; no tocar mysql, sys, information_schema ni performance_schema.
