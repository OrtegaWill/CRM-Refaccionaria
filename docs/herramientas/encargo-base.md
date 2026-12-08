# Encargo base (IT-421, P5; DEC-247)

Reglas operativas comunes a todo encargo de programador. El encargo de cada iteración solo trae: **IT-nnn, ficha, reserva, riesgos** y «lee `docs/herramientas/encargo-base.md`». Lo que esté aquí no se repite en el encargo; si el encargo lo contradice, vale el encargo.

## Reglas (cada una con su motivo)

1. **SDK de /opt/dotnet.** `export PATH=/opt/dotnet:$PATH DOTNET_ROOT=/opt/dotnet MSBUILDDISABLENODEREUSE=1`. El `dotnet` del sistema es el 8 y los nodos reutilizables de MSBuild retienen el candado (L61).
2. **Compilar con turno.** `flock -o -w 900 /tmp/claude-0/compilar.lock dotnet build <sln> --configuration Release -warnaserror -m:2 -p:UseSharedCompilation=false`. El servidor tiene 4 núcleos compartidos; sin turno se estorban (L32, L61, L66).
3. **Una sola integración .NET local a la vez.** Antes de probar: `timeout 120 bash -c 'while pgrep -f "^dotnet test" >/dev/null; do sleep 10; done'`, y la corrida va con `flock -o /tmp/claude-0/pruebas.lock timeout 600 dotnet test … --no-build`. Varias a la vez matan el MySQL compartido (L64, L65).
4. **Nunca `pkill -f` con un patrón que aparezca en tu propio comando** (mata tu terminal). Termina por PID (`pgrep` aparte, luego `kill <pid>`). Nunca detengas procesos ajenos (L55 y DEC-103).
5. **Carpeta propia `/tmp/claude-0/<it>`** para guiones y salidas; nunca el scratchpad compartido (L55). Bórrala al terminar.
6. **Tandas de menos de 285 s.** Si una se agota: no la repitas igual; usa Testcontainers (sin la variable `PLATAFORMA_MYSQL_PRUEBAS`) o parte el filtro. No borres bases `pl_*` ajenas; solo las tuyas (L58, L64).
7. **Antes de entregar, el grupo COMPLETO del módulo y el de sus consumidores** (no solo tus clases): una ficha pasó filtrada y rompió a un consumidor (PR 259, IT-420). Lo largo, a la CI en lo que no cabe en 285 s, y dilo en el reporte.
8. **Formato:** `dotnet format <sln> --verify-no-changes --no-restore` con el código ya compilado (L16, L50).
9. **Release y `-warnaserror`** siempre; hay analizadores que solo fallan en Release (L16).
10. **Entrega limpia:** `git status` sin archivos sueltos; `git diff --name-only main...` dentro de la reserva. Un archivo fuera de ella: detente y avisa (CLAUDE.md, exclusividad).
11. **Sin push ni PR** salvo que el encargo lo diga; el coordinador sube y vigila la CI (DEC-151). Commit con el id de la tarea y el de la especificación.
12. **Mutaciones:** las de la ficha, máximo 6, cada una una vez con su prueba que la mata; una mutación detectada por cuelgue no cuenta (DEC-110, DEC-103).
13. **Secretos y datos reales:** no leas `/root/.secrets`; ningún dato real, llave ni nombre de cliente en el repositorio público (DEC-126, DEC-128).
14. **Relevo:** a unas 70 llamadas (~150,000 tokens), confirma, sube a tu rama y entrega una nota de 15 líneas: hecho, falta, trampas, siguiente paso exacto (DEC-151).
15. **Limpieza:** detén lo que levantaste (procesos, contenedores propios), comprueba con `ps`/`docker ps` y reporta «Limpieza: sin procesos ni contenedores propios» (DEC-103).
16. **Reporte final de 25 líneas como máximo:** qué cambió, archivos tocados (= reserva), cómo se comprueba, pendientes, archivos fuera de reserva que hicieron falta, limpieza.

## Resumen de una línea
SDK /opt/dotnet · compilar con candado y `-m:2` · una integración a la vez · sin `pkill -f` · carpeta propia · tandas < 285 s · grupo completo + consumidores · format sin cambios · Release `-warnaserror` · diff dentro de la reserva · sin push · ≤ 6 mutaciones · sin secretos · relevo a las 70 llamadas · limpieza · reporte ≤ 25 líneas.

## Encargo tipo (propuesta, ~150 palabras; el coordinador decide si lo adopta)

> **IT-nnn — <título>.** Ficha: `docs/iteraciones/IT-nnn.md` (plan aprobado en ella; no te detengas en el paso 0). Rama/worktree: `iter/IT-nnn-<corto>` en `/root/wt/IT-nnn`, sobre <base>. Carril: <módulo>.
> **Reserva exacta:** <lista de archivos, incluido el `LEEME.md` del módulo (L63)>. Otro archivo: detente y avisa.
> **Riesgos:** <dinero / concurrencia / contrato / migración, con la regla BR o CP que los cubre y las mutaciones que deben morir, ≤ 6>.
> **Entrega:** compila Release `-warnaserror`, format limpio, grupo completo del módulo y de sus consumidores, sin push ni PR (o: «sube y abre el PR en borrador»).
> Lee `docs/herramientas/encargo-base.md` y síguelo; reporte ≤ 25 líneas.

17. **Frontend: corre también `herramientas/valores-sueltos.prueba.mjs`** (sin colores, tamaños ni sombras escritos a mano fuera de tokens.css; IT-002 criterio 7) además de los specs, `ng lint` y `ng build`. Motivo: IT-428 pasó revisión y falló en la CI por `6px`, `999px` y respaldos de color (L70).
