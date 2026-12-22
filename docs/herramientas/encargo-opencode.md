# Encargo para un agente externo (OpenCode u otro; DEC-247)

Reglas del repositorio para un programador que no es un agente de Claude Code y no tiene contexto previo. Complementa a `docs/herramientas/encargo-base.md` (léelo también); si algo choca, vale lo que diga tu ficha `docs/iteraciones/IT-nnn.md`.

## Antes de empezar
1. Lee `CLAUDE.md` (raíz): reglas duras, regla de exclusividad y método. Luego tu ficha completa. El expediente (`refaccionarias-platform/docs/`) manda sobre todo lo demás.
2. Una duda de negocio o de arquitectura no se resuelve en el código: detente y pregunta al coordinador.

## Rama y worktree
3. Rama `iter/IT-nnn-<corto>` (la que diga la ficha), sobre `origin/main`, en tu **worktree propio**: `git worktree add ~/wt/IT-nnn -b iter/IT-nnn-<corto> origin/main`. Nunca trabajes en `~/CRM-Refaccionaria` (es de la sesión principal) ni en el worktree de otro.
4. Commits con el id de la iteración y el de la especificación (`IT-753 SPEC-SYN-002 §8.3: …`). Nada de `push --force`, `reset --hard`, `rebase` de ramas ajenas ni borrar ramas.

## Reserva
5. Solo tocas los archivos de «Archivos reservados» de tu ficha. Si necesitas otro, **aunque sea una línea, detente y avisa** al coordinador con el archivo y el motivo. Antes de entregar: `git diff --name-only origin/main...` debe quedar dentro de la reserva.

## Compilar y probar
6. **Lo pesado local pasa por `pesado.sh`** (`bash docs/herramientas/pesado.sh <comando…>`, máximo 2 a la vez). Compila en Release con `-warnaserror` y el candado de `encargo-base.md` (regla 2); formato con `dotnet format … --verify-no-changes`.
7. **Las pruebas de integración se piden a GitHub (DEC-298):** con todo subido, `bash docs/herramientas/probar-en-github.sh '<filtro>'` en segundo plano. En local solo compilar, `dotnet format` y unitarias; `bash docs/herramientas/probar.sh '<filtro>'` (una a la vez, 600 s) solo para depurar una falla. Nunca `dotnet test` de Integración sin filtro. **Nunca levantes tu propio MySQL ni Testcontainers en el Mac:** todos comparten `mysql-pruebas` vía `probar.sh`; para volumen o tandas largas, `probar-en-github.sh`.
8. No mates procesos por patrón (`pkill -f`): termina solo los tuyos, por PID. Al terminar, `ps` y `docker ps` sin nada tuyo.

## Secretos y datos
9. Nada de secretos, llaves, contraseñas ni datos reales (nombres, RFC, teléfonos de clientes) en el repositorio: es **público**. Datos de prueba ficticios.
10. **Tu llave de API vive solo fuera del repositorio** (variable de entorno o la configuración de tu herramienta en tu carpeta personal). Nunca en un archivo del worktree, en un commit, en un log copiado ni en el PR. No leas `~/.config/plataforma`, `~/.secrets` ni archivos `.env`.

## Entrega
11. Sube tu rama y abre el PR **en borrador**: `git push -u origin iter/IT-nnn-<corto>` y `gh pr create --draft --base main --title "IT-nnn: <título>" --body-file <archivo>`. No lo marques listo ni lo fusiones: eso lo hace el coordinador con la CI en verde.
12. Escribe tu reporte en la sección «Reporte del programador» de la ficha y devuélvelo también al coordinador: **40 líneas como máximo**: qué cambió, comandos corridos y su resultado, mutaciones muertas (cuál y qué prueba), archivos tocados (= reserva), archivos fuera de reserva que hicieron falta, pendientes y «Limpieza: sin procesos ni contenedores propios».
13. Relevo: si tu contexto se llena, confirma lo hecho, sube la rama y deja una nota de 15 líneas (hecho, falta, trampas, siguiente paso exacto).
