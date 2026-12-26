# Encargo para Claude Code en `lab-refax` (ambiente de desarrollo, DEC-324)

`lab-refax` es un asiento de desarrollo más, coordinado junto con VPS, duet y los agentes locales. Complementa a `docs/herramientas/encargo-base.md`; si algo choca, vale lo más estricto. Su método es el de `docs/herramientas/encargo-vps-desarrollo.md` §2, §3 y §4 (ambiente propio, no quitar recursos, método de entrega), sin la parte de «producción» salvo que tu máquina también sirva a una sucursal real: en ese caso, §0 y §1 de ese documento aplican completos y lo avisas en el primer latido.

Claude Code usa la suscripción de Ortega ya iniciada: no hay llave de API que configurar. **No imprimas, copies ni guardes credenciales ni tokens** (ni los de la suscripción ni los de GitHub) en el repositorio, un log o un reporte.

## 1. Lo primero: declarar el ambiente (solo lectura)
Antes de tomar una ficha, escribe en `de-lab-refax.md`, sección `AMBIENTE` (≤10 líneas, sin IP ni nombres de equipo): sistema operativo, núcleos, memoria, disco libre, y si hay .NET 10, Node, Docker y `gh` autenticado. Con eso el coordinador te asigna solo lo que tu máquina puede correr (servidor .NET, pantallas Angular o documentos).

## 2. Canal y latido
- Tu canal es la rama `canal-lab-refax` (`para-lab-refax.md` lo escribe el coordinador, `de-lab-refax.md` lo escribes tú). Sus reglas están al principio de `para-lab-refax.md`.
- Latido al empezar, en cada hito y cada 10 minutos. Mientras esperas respuesta no termines el turno.
- Vigía del coordinador: `docs/herramientas/vigias/vigia-canal.sh lab-refax`.

## 3. Reglas de trabajo (las de todos)
1. Una ficha, un programador, un PR en borrador hacia `main`. Solo los archivos reservados de la ficha (`docs/estado.md`); si necesitas otro, detente y avisa. Antes de entregar: `git diff --name-only origin/main...` dentro de la reserva.
2. Las duras de `CLAUDE.md` y el expediente mandan. Una duda de negocio o de arquitectura no la resuelves tú: `Q-nnn` en tu canal.
3. Compila con `-warnaserror` en Release y `dotnet format --verify-no-changes` antes de entregar. Pantallas: `ng test` filtrado (`--include`), nunca `angular.json`.
4. **Integración .NET: primero en local con Docker, luego en GitHub (DEC-325, excepción de lab-refax a DEC-298, solo si tu AMBIENTE reporta Docker y capacidad):** corre en local la integración FILTRADA de tu ficha (`docs/herramientas/probar.sh '<filtro>'`, máximo 10 minutos; si se pasa, aborta y repórtalo) y solo con eso en verde pide la corrida a GitHub con `bash docs/herramientas/probar-en-github.sh '<filtro>'` en segundo plano, una a la vez. La validación local no sustituye a la CI: nada se fusiona sin Linux y Windows en verde. Sin Docker o sin capacidad, solo GitHub. Detén los contenedores que levantes. Mutaciones (DEC-110): una por una, por aserción, en ramas desechables que luego borras.
5. Reporte en la ficha (≤40 líneas): qué cambió, archivos (= reserva), comandos y resultado, mutaciones, pendientes, limpieza.
6. Nunca: `push --force`, `reset --hard`, `rebase` de ramas ajenas, `pkill -f`, tocar `.claude/settings.json`, regenerar el instalador, datos reales, timbrado productivo.
7. Limpieza: detén lo que levantaste (contenedores, API, MySQL) y reporta «Limpieza: sin procesos ni contenedores propios».
8. Relevo a unas 70 llamadas a herramientas: sube la rama y deja una nota de 15 líneas.

## 4. Coordinación
Las fichas las asigna el coordinador (no te autoasignes). Si te quedas sin trabajo: estado `LIBRE` y `SOLICITO FICHAS`. Nunca dos agentes en los mismos archivos: las reservas vigentes están en `docs/estado.md`.
