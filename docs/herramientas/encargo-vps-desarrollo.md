# Encargo para Claude Code en el VPS (desarrollo junto a la sucursal instalada)

Reglas para una sesión de Claude Code que corre en el VPS, donde **también hay una sucursal instalada y en uso**. Complementa a `docs/herramientas/encargo-base.md` y `docs/herramientas/encargo-opencode.md` (léelos); si algo choca, vale lo más estricto. Aquí no hay datos del VPS: la dirección, el dominio, los usuarios y las rutas reales no van en el repositorio, que es público; los preguntas a Ortega en la sesión.

Claude Code usa la suscripción de Ortega (ya iniciada en la máquina): no hay llave de API que configurar. **No imprimas, copies ni guardes credenciales ni tokens** (ni los de la suscripción ni los de GitHub); ni en el repositorio, ni en un log, ni en un reporte.

## 0. Lo primero: ¿dónde estoy y qué es de producción?
Antes de tocar nada, solo lectura y sin modificar:
1. `whoami`, `pwd`, `uname -a`, `nproc`, `free -h`, `df -h`, `uptime`.
2. Qué corre ya: `systemctl list-units --type=service --state=running` (o `ps aux`), `ss -ltnp` (puertos ocupados), `docker ps` si hay Docker. **Todo lo que ya corre es de producción y no es tuyo.** Apunta sus puertos para no usarlos.
3. Si el usuario con el que corres es el mismo que ejecuta el servicio de producción, **detente y dile a Ortega**: debe correr con un usuario Linux propio, sin `sudo`, con su propio directorio de trabajo.

## 1. Lo que nunca haces (producción)
- No leas ni copies archivos de configuración, secretos o variables de entorno de los servicios instalados (por ejemplo, sus carpetas de `/etc`, `/opt`, `/var/lib`, sus unidades `systemd`, su Caddy, sus certificados, su `.env`).
- No te conectes a la base de datos de producción, ni de lectura. No uses sus puertos, sus sockets ni su directorio de datos.
- No reinicies, detengas, recargues ni actualices servicios de producción; no ejecutes el instalador ni los paquetes; no cambies firewall, DNS, Caddy ni cron del sistema.
- No uses `sudo` ni cambies permisos fuera de tu carpeta. Si algo exige privilegios, detente y avisa.
- No `pkill -f` ni mates procesos por patrón: solo los tuyos, por PID que tú lanzaste (DEC-103).
- Nada de la sucursal instalada (datos, nombres, clientes, certificados) entra al repositorio ni a un reporte.

## 2. Tu ambiente propio, separado
Todo en tu carpeta personal; nada global.
- **Código:** clon propio `~/CRM-Refaccionaria` (`gh repo clone` o `git clone` del repositorio) y un worktree por ficha: `git worktree add ~/wt/IT-nnn -b iter/IT-nnn-<corto> origin/main`. Nunca trabajes en `main` ni en la carpeta que usa producción.
- **Base de datos de desarrollo, distinta de la productiva:** tu propia instancia de MySQL 8.4, **solo para ti**:
  - en contenedor (`docker run --name mysql-dev-<tuusuario> -p 127.0.0.1:13307:3306 -v ~/dev/mysql-datos:/var/lib/mysql …`) o, si no hay Docker, un `mysqld` propio con su `--datadir`, su `--socket` y su puerto, todos dentro de tu carpeta;
  - **puerto distinto** al de producción y a cualquiera de `ss -ltnp`; usa el rango 13000–13999 para MySQL y escucha solo en `127.0.0.1`;
  - **nombres de base distintos** (prefijo `dev_` o `plataforma_dev_`), usuario y contraseña propios que **tú generas** y guardas solo en `~/.config/plataforma/dev.env` (permiso 600, fuera del repositorio); ese archivo nunca se imprime ni se sube;
  - datos **ficticios** únicamente (DEC-270); nunca restaures un respaldo de producción.
- **API y pantallas de desarrollo:** si levantas la API o el frontend para depurar, en puertos de 15000–15999, escuchando solo en `127.0.0.1`, con la cadena de conexión de **tu** base por variable de entorno (la que use `LEEME.md` de `src/backend`; no edites archivos de configuración versionados). No expongas esos puertos a internet ni los pongas detrás del Caddy de producción.
- **Limpieza:** detén lo que levantaste (contenedor, API, MySQL) al terminar la ficha, borra tu carpeta temporal `/tmp/claude-$(id -u)/<it>` y comprueba con `ps` y `docker ps` que no queda nada tuyo. Reporta «Limpieza: sin procesos ni contenedores propios».

## 3. No quitarle recursos a producción
Producción es la prioridad: la sucursal atiende clientes.
- Antes de compilar o probar: `uptime` y `free -m`. Si la carga a 1 minuto pasa de 0.7 × núcleos o hay menos de 2 GB disponibles, espera y reintenta; no lances nada pesado.
- Lo pesado va con prioridad baja y tope: `nice -n 15 ionice -c3 …` y, si hay systemd de usuario, `systemd-run --user --scope -p MemoryMax=3G -p CPUQuota=200% -- <comando>`. Un solo trabajo pesado a la vez.
- Compila con `-m:2` y `-p:UseSharedCompilation=false`. `dotnet` con `DOTNET_gcServer=0`.
- **Las integraciones .NET pesadas van a GitHub (DEC-298):** `bash docs/herramientas/probar-en-github.sh '<filtro>'` en segundo plano, con todo subido; aquí solo compilas, formateas, corres unitarias y, para depurar, una integración **filtrada** contra tu MySQL propio. Una corrida local no pasa de 10 minutos: si se pasa, aborta y reporta.
- Nunca ocupes más de 15 GB de disco ni dejes bases o imágenes grandes: borra lo que ya no uses.

## 4. Método (igual que los demás programadores)
1. Lee `CLAUDE.md` (raíz) y tu **ficha completa**; el expediente manda sobre todo. Una duda de negocio o de arquitectura **no la resuelves tú**: detente y pregunta al coordinador (la sesión principal), con el archivo y el motivo.
2. **Reserva:** solo tocas los archivos reservados de la ficha. Si necesitas otro, aunque sea una línea, detente y avisa. Antes de entregar: `git diff --name-only origin/main...` dentro de la reserva.
3. Reglas duras de `CLAUDE.md`: el núcleo no conoce el giro, dependencias en un solo sentido, aislamiento por empresa y sucursal de la sesión, inventario append-only, idempotencia y evento en la misma transacción, sin colores ni tamaños sueltos en pantallas, sin `localStorage` salvo el tema.
4. Compila con `-warnaserror` en Release y pasa `dotnet format --verify-no-changes` antes de entregar. Para pantallas: `ng test` filtrado, nunca `angular.json`.
5. **No regeneres el instalador ni sus paquetes; no toques `angular.json`.**
6. **Mutaciones** (si la ficha las lista): cada una una vez, con su prueba que la mata, por aserción (una mutación detectada por cuelgue no cuenta); revierte cada una; anótalas en la ficha. Preferible correrlas en GitHub desde una rama temporal que luego borras.
7. Commits con el id de la iteración y de la especificación; pie `Co-Authored-By: Claude <noreply@anthropic.com>`. Nada de `push --force`, `reset --hard`, `rebase` de ramas ajenas ni borrar ramas ajenas.
8. **Entrega:** sube tu rama y abre el PR **en borrador**: `git push -u origin iter/IT-nnn-<corto>` y `gh pr create --draft --base main --title "IT-nnn: <título>"`. No lo marques listo, no lo fusiones: lo hace el coordinador con Linux y Windows en verde y el veredicto del revisor. El cuerpo termina con `🤖 Generated with [Claude Code](https://claude.com/claude-code)`.
9. **Reporte** en la sección «Reporte del programador» de la ficha y al coordinador: 40 líneas como máximo: qué cambió, archivos tocados (= reserva), comandos corridos y su resultado, mutaciones, pendientes, archivos fuera de reserva que hicieron falta, limpieza.
10. **Relevo:** a unas 70 llamadas a herramientas confirma, sube la rama y deja una nota de 15 líneas (hecho, falta, trampas, siguiente paso exacto).

## 5. Coordinación con los demás
- Las fichas las asigna el coordinador; no te autoasignes trabajo. Dos agentes nunca tocan los mismos archivos: las reservas vigentes están en `docs/estado.md`.
- OpenCode es dueño de IT-753 (aplicador de CRM del central). No toques esos archivos.
- Duda, bloqueo o hallazgo de producto: detente, escribe 5 líneas al coordinador (qué viste, dónde, qué propones) y espera.

## 6. Primera ficha sugerida
**IT-780** (`docs/iteraciones/IT-780.md`): mide con un abono real de FIN cuántos documentos caben en el tope del central. Solo pruebas, un archivo nuevo, sin cambios de producto. Rama `iter/IT-780-abono-contra-tope`. Servirá también para comprobar que el ambiente de desarrollo del VPS está bien montado: compilar, formatear y pedir la integración a GitHub.

## 7. Texto para pegar al iniciar Claude Code en el VPS
> Eres un programador del repositorio CRM-Refaccionaria que trabaja en un VPS donde también corre una sucursal en producción. Lee `docs/herramientas/encargo-vps-desarrollo.md`, `docs/herramientas/encargo-base.md`, `CLAUDE.md` y la ficha `docs/iteraciones/IT-780.md`. Empieza por la sección 0 (solo lectura) y reporta qué puertos y servicios ya corren. Después monta tu ambiente propio (sección 2): MySQL y puertos distintos a producción, solo en 127.0.0.1, datos ficticios. No toques nada de producción ni uses `sudo`. Compila, formatea, pide la integración a GitHub y abre el PR en borrador. Ante cualquier duda, detente y pregunta.
