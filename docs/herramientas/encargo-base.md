# Encargo base (IT-421, P5; DEC-247)

Reglas operativas comunes a todo encargo de programador. El encargo de cada iteración solo trae: **IT-nnn, ficha, reserva, riesgos** y «lee `docs/herramientas/encargo-base.md`». Lo que esté aquí no se repite en el encargo; si el encargo lo contradice, vale el encargo.

## Reglas (cada una con su motivo)

1. **Entorno.** Desde el 2026-12-12 se trabaja en una Mac (8 núcleos, 16 GB): `dotnet` del PATH (10.0.x), sin `flock`, `/proc` ni `/opt/dotnet`; `bash` es 3.2 y `grep` no tiene `-P`. Los guiones de `docs/herramientas/` sirven en Mac y en Linux (`entorno.sh`). Exporta `MSBUILDDISABLENODEREUSE=1` (L61), `DOTNET_gcServer=0`, `UseSharedCompilation=false` y `VITEST_MAX_WORKERS=2` (IT-758). **Lo pesado local pasa por `pesado.sh`** (máximo 2 a la vez en la Mac): `bash docs/herramientas/pesado.sh dotnet build …`, `… ng test …`, `… eslint …`.
2. **Compilar con turno.** `python3 -I docs/herramientas/candado.py -w 900 /tmp/claude-$(id -u)/compilar.lock dotnet build <sln> --configuration Release -warnaserror -m:2 -p:UseSharedCompilation=false` (L32, L61, L66).
3. **Las integraciones .NET se piden a GitHub (DEC-298):** `docs/herramientas/probar-en-github.sh '<filtro>'` desde el worktree, con todo subido y en segundo plano. En local solo compilar, `dotnet format`, unitarias y filtrado de pantallas; `probar.sh '<filtro>'` (una a la vez, 600 s) queda solo para depurar una falla cuando la carga lo permite. Varias integraciones locales a la vez matan el MySQL de pruebas (L64, L65).
4. **Nunca `pkill -f` con un patrón que aparezca en tu propio comando** (mata tu terminal). Termina por PID (`pgrep` aparte, luego `kill <pid>`). Nunca detengas procesos ajenos (L55 y DEC-103).
5. **Carpeta propia `/tmp/claude-$(id -u)/<it>`** para guiones y salidas; nunca el scratchpad compartido (L55). Bórrala al terminar.
6. **Tandas de menos de 285 s.** Si una se agota: no la repitas igual; parte el filtro. **Nunca levantes tu propio MySQL ni Testcontainers en el Mac:** todos comparten `mysql-pruebas` vía `probar.sh` (lo arranca solo); para volumen o tandas largas usa `probar-en-github.sh`. No borres bases `pl_*` ajenas; solo las tuyas (L58, L64).
7. **Antes de entregar, el grupo COMPLETO del módulo y el de sus consumidores** (no solo tus clases): una ficha pasó filtrada y rompió a un consumidor (PR 259, IT-420). Lo largo, a la CI en lo que no cabe en 285 s, y dilo en el reporte.
8. **Formato:** `dotnet format <sln> --verify-no-changes --no-restore` con el código ya compilado (L16, L50).
9. **Release y `-warnaserror`** siempre; hay analizadores que solo fallan en Release (L16).
10. **Entrega limpia:** `git status` sin archivos sueltos; `git diff --name-only main...` dentro de la reserva. Un archivo fuera de ella: detente y avisa (CLAUDE.md, exclusividad).
11. **Sin push ni PR** salvo que el encargo lo diga; el coordinador sube y vigila la CI (DEC-151). Commit con el id de la tarea y el de la especificación.
12. **Mutaciones:** las de la ficha, máximo 6, cada una una vez con su prueba que la mata; una mutación detectada por cuelgue no cuenta (DEC-110, DEC-103).
13. **Secretos y datos reales:** no leas `~/.secrets`, `~/.config/plataforma` ni archivos `.env`; ningún dato real, llave ni nombre de cliente en el repositorio público (DEC-126, DEC-128).
14. **Relevo:** a unas 70 llamadas (~150,000 tokens), confirma, sube a tu rama y entrega una nota de 15 líneas: hecho, falta, trampas, siguiente paso exacto (DEC-151).
15. **Limpieza:** detén lo que levantaste (procesos, contenedores propios), comprueba con `ps`/`docker ps` y reporta «Limpieza: sin procesos ni contenedores propios» (DEC-103).
16. **Reporte final de 25 líneas como máximo:** qué cambió, archivos tocados (= reserva), cómo se comprueba, pendientes, archivos fuera de reserva que hicieron falta, limpieza.

## Resumen de una línea
Mac: dotnet del PATH · lo pesado local pasa por pesado.sh (máx. 2) · compilar con candado y `-m:2` · una integración a la vez · sin `pkill -f` · carpeta propia · tandas < 285 s · grupo completo + consumidores · format sin cambios · Release `-warnaserror` · diff dentro de la reserva · sin push · ≤ 6 mutaciones · sin secretos · relevo a las 70 llamadas · limpieza · reporte ≤ 25 líneas.

## Encargo tipo (propuesta, ~150 palabras; el coordinador decide si lo adopta)

> **IT-nnn — <título>.** Ficha: `docs/iteraciones/IT-nnn.md` (plan aprobado en ella; no te detengas en el paso 0). Rama/worktree: `iter/IT-nnn-<corto>` en `~/wt/IT-nnn`, sobre <base>. Carril: <módulo>.
> **Reserva exacta:** <lista de archivos, incluido el `LEEME.md` del módulo (L63)>. Otro archivo: detente y avisa.
> **Riesgos:** <dinero / concurrencia / contrato / migración, con la regla BR o CP que los cubre y las mutaciones que deben morir, ≤ 6>.
> **Entrega:** compila Release `-warnaserror`, format limpio, grupo completo del módulo y de sus consumidores, sin push ni PR (o: «sube y abre el PR en borrador»).
> Lee `docs/herramientas/encargo-base.md` y síguelo; reporte ≤ 25 líneas.

17. **Frontend: corre también `herramientas/valores-sueltos.prueba.mjs`** (sin colores, tamaños ni sombras escritos a mano fuera de tokens.css; IT-002 criterio 7) además de los specs, `ng lint` y `ng build`. Motivo: IT-428 pasó revisión y falló en la CI por `6px`, `999px` y respaldos de color (L70).
