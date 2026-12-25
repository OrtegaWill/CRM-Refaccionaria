---
name: pruebas-y-ci
description: Comandos exactos y trampas conocidas para compilar, probar y leer la integración continua de la plataforma ERP + CRM. Usar antes de compilar, correr pruebas .NET o de Angular, abrir un pull request o investigar una falla en GitHub Actions. Evita los errores que ya costaron ciclos (lecciones L1 a L22).
---

# Pruebas e integración continua

**Reglas operativas comunes de todo encargo (SDK, candados, tandas, `pkill`, entrega, reporte): `docs/herramientas/encargo-base.md` (IT-421, P5). Léelo antes de empezar; aquí abajo están los comandos.**


## Comandos para probar (DEC-162)

| Cuándo | Comando, desde tu worktree |
|---|---|
| Lo que estás tocando | `docs/herramientas/probar.sh '<filtro>'`: toma turno solo, usa el MySQL compartido y devuelve el resumen y las fallas |
| Corridas largas, una carpeta completa o la regresión | `docs/herramientas/probar-en-github.sh '<filtro 1>' '<filtro 2>' …`: cada filtro en su máquina de GitHub, sin cargar el servidor. Todo debe estar subido |

- Si tarda más de 2 minutos, lánzalo con `run_in_background` y sigue con otra cosa: te avisan al terminar. **No preguntes en bucle:** cada consulta gasta tokens.
- Un tiempo agotado no es una falla ni una mutación muerta.

## Semáforo local antes de subir (IT-889, enmienda de DEC-298)

`docs/herramientas/semaforo-local.sh [módulo|grupo|filtro|frontend]` (sin argumento: los archivos cambiados respecto de `origin/main`). Corre en un contenedor Linux `mcr.microsoft.com/dotnet/sdk:10.0`: `dotnet build -warnaserror`, `dotnet format`, unitarias, Arquitectura y las integraciones de los grupos de `grupos-ci.py`, contra el MySQL compartido (base `pruebas_<IT>`; la cadena solo viaja por `con-mysql-pruebas.sh`, nunca se imprime). Pantallas: `ng test` con filtro y la prueba de palabras del giro. Pasa por `pesado.sh` (máximo dos a la vez) y se niega con carga > 6 o < 2 GB libres. Códigos de salida: `PASA` (0), `NO PASA` (1), uso (2, «NO VERIFICADO»), **sin Docker** (3), no es momento por carga, memoria o turno (4) y faltan requisitos (5, «NO VERIFICADO»: cadena MySQL, node_modules, contenedor que no arranca). Del 2 al 5 no son ni PASA ni NO PASA. `antes-de-subir.sh` lo corre: NO PASA bloquea y del 3 al 5 solo avisa (sin Docker, esa máquina depende de GitHub). **Sello:** un PASA sobre un commit deja un sello con su alcance (modo, servidor, pantallas y grupos cubiertos), solo con el árbol limpio (corre con todo commiteado); un filtro libre (`~…`) nunca sella. `listo-pr.sh` lo verifica con `semaforo-local.sh --verificar-sello <sha> <lista de archivos del PR>`: el alcance debe cubrir los archivos del PR (un sello de `frontend` no cubre servidor; el de otro módulo no cubre el tuyo). `SEMAFORO_OMITIR=1` lo salta. Es una barrera blanda, no una garantía.

- **No cubre:** Windows, `instalador` e `instalador-central` (siguen solo en GitHub) ni sustituye a GitHub para fusionar. Si la máquina no tiene Docker (VPS, OpenCode sin instalarlo), sale con «SIN DOCKER» y no bloquea.
- Su prueba: `docs/herramientas/probar-semaforo-local.sh` (Docker y MySQL de mentira, sin red).

## Servidor (.NET 10)

Desde la raíz del worktree. El SDK lo fija `global.json` (10.0.x). En la Mac es el `dotnet` del PATH; en el servidor Linux anterior, el de `/opt/dotnet` (los guiones lo detectan solos).

```bash
R=refaccionarias-platform/src/backend
dotnet build $R/Plataforma.sln --configuration Release -warnaserror      # como la CI: hay reglas que solo fallan en Release (L16)
dotnet format $R/Plataforma.sln --verify-no-changes
dotnet test $R/Pruebas/Unitarias --configuration Release --filter "FullyQualifiedName~Core"
dotnet test $R/Pruebas/Arquitectura --configuration Release
```

**Integración,** solo en tareas complejas, una corrida a la vez y solo las clases afectadas:

```bash
docs/herramientas/probar.sh 'FullyQualifiedName~PreciosPruebas'   # toma el turno, usa el MySQL de pruebas y corta a los 600 s
dotnet build-server shutdown                                       # al terminar (L19)
```

- **MySQL compartido:** lo levanta el coordinador. Antes de probar, `probar.sh` carga el archivo que apunta `PLATAFORMA_MYSQL_PRUEBAS` (en la Mac, `~/.config/plataforma/mysql-pruebas.env`, contenedor `mysql-refac`); no copies ni imprimas su contenido. Las clases que usan `SET GLOBAL` van sin la variable. Si está levantado, apunta la variable a él y cada corrida usa una base propia. Sin la variable, Testcontainers, como en la CI. Comprueba al menos una vez sin la variable.
- **Si la corrida llega a 10 minutos, se aborta y se reporta.** No se deja corriendo ni se repite igual.
- **Candado ocupado más de 5 minutos: sube y que lo pruebe la CI** (L28). En local, solo la clase que estás escribiendo.
- **Toda prueba que pueda colgarse lleva su propio `Timeout`.** Una mutación detectada por cuelgue no cuenta.
- **Con `uptime` por encima de 8,** no corras baterías: usa la CI.

### Turno para compilar (L32)

El equipo lo comparten todos: compilar, formatear y probar van por turno. `candado.py` sustituye a `flock` (macOS no lo trae).

```bash
T="nice -n 10 python3 -I docs/herramientas/candado.py -w 900 /tmp/claude-$(id -u)/compilar.lock"
$T dotnet build $R/Plataforma.sln --configuration Release -warnaserror -m:3      # compila solo el proyecto que tocas mientras escribes
$T dotnet format $R/Plataforma.sln --verify-no-changes --no-restore              # una vez, al final
docs/herramientas/probar.sh '<filtro>'                                           # pruebas: turno propio, con --no-build
```

- En la Mac hay **un solo trabajo pesado a la vez** (`docs/cola-de-trabajo.md`); en el servidor Linux había dos filas de pruebas.
- Las pruebas van siempre con `--no-build`: se compila antes, en su turno. Nunca se toma un candado dentro del otro.
- En el frontend, `ng test`, `ng lint`, `ng build` y `npm run verificar` usan el mismo turno de compilar.
- `dotnet format` y `npm run verificar` corren una sola vez, al final: la CI los repite.

## Frontend (Angular, Node 26)

Desde `refaccionarias-platform/src/frontend`:

- `npm run verificar` es la batería completa (lint, pruebas, herramientas, licencias, formato, compilación y salida).
- Las pruebas de `bibliotecas/` se filtran con `--include "../../bibliotecas/…"`. Con `**/` no se encuentran y parece que pasaron.
- **Carga inicial por debajo de 500 kB:** por encima, la CI falla. Lo pesado va en `@ui/pesados` y en carga diferida; el arranque no importa los barriles `@ui` ni `@nucleo`.
- **Las banderas de `entorno.ts` se verifican como texto** en `herramientas/`: `ng test` sustituye ese archivo por el de desarrollo (L4).

## Trampas que ya nos costaron

| Síntoma | Causa |
|---|---|
| Cientos de fallas con «Unable to cast Guid to Byte[]» | Algo abrió la base sin `GuidFormat=Binary16` y fijó el formato para todo el proceso (L18, L21). Busca un anfitrión de prueba sin cadena de conexión |
| Una clase sola pasa y la batería falla | Estado compartido en el proceso |
| Falla solo en Windows | Zonas IANA sin ICU, excepciones de criptografía distintas (`PlatformNotSupportedException`), rutas con `\\`, `.ps1` sin BOM |
| Falla sin que cambie el código, y siempre desde cierta hora | Una prueba mezcla el reloj fijo del escenario con el real (L25): todo anfitrión o comando usa el mismo `IReloj` |
| Prueba aleatoria que falla a veces | El dato generado puede chocar con el esperado: usa valores fuera del alfabeto |
| El workflow falla sin ningún job | Error de esquema: valida con actionlint antes de subir (L15) |
| gitleaks marca una llave de prueba | Las llaves se generan al correr, nunca literales. Está en la historia aunque la borres |

**Pruebas de contrato:** con literales propios, nunca con la constante que usa el código (L4).

## GitHub

Comandos que funcionan también con el `gh` antiguo del servidor Linux (sin `--branch` ni `--json jobs`):

```bash
gh pr create --draft …                                   # siempre en borrador; Windows corre al marcarlo listo
gh pr checks <n>                                         # ¿corresponde a tu último commit?
gh pr view <n> --json commits --jq '.commits[-1].oid[0:7]'
gh run list --limit 15 --json databaseId,headBranch,headSha,name,status,conclusion
gh api repos/OrtegaWill/CRM-Refaccionaria/actions/runs/<run>/jobs --jq '.jobs[] | select(.conclusion=="failure") | "\(.id) \(.name)"'
gh api repos/OrtegaWill/CRM-Refaccionaria/actions/jobs/<job>/logs | grep -E "\[FAIL\]|Failed!|error (CS|CA)"
```

- **Una sola espera de CI en segundo plano por pull request** (L11).
- **Marca listo antes de subir el último commit,** o Windows se omite (L14). Lo hace el coordinador.
- **CI por módulo (DEC-242, IT-413).** `compilar` compila una vez y los demás trabajos prueban con `--no-build`. Siempre corren `construir-y-probar` (formato, unitarias, Arquitectura), `contadores` (Arquitectura y las clases que cuentan rutas, permisos, series, módulos y cuentas) y Windows al quitar el borrador. De los 16 grupos de integración, solo los del módulo que tocas y los de los módulos que dependen de él; Core, Compartido, Anfitrion, la solución, `.github`, el instalador o una ruta desconocida corren todos. La suite completa corre de noche en `main` y a mano: `gh workflow run backend.yml --ref <rama> -f modulo=<Módulo|grupo|vacío>`.
- **Los grupos y sus filtros viven en `docs/herramientas/grupos-ci.py`** (ya no en `backend.yml`). ¿Qué correría tu rama? `git diff --name-only origin/main... | python3 docs/herramientas/grupos-ci.py --archivos -`. Al agregar un grupo o un módulo se cambia ahí y se corre `docs/herramientas/probar-grupos-ci.sh`. Un módulo nuevo entra solo en `modulos` (L41).
- **La CI detecta CA2026 y tu compilación local no:** usa `JsonElement.Parse(x)`, nunca `JsonDocument.Parse(x).RootElement` (L43).
- **Pruebas de «no se filtra el importe»:** importe con decimales distintivos (2417.63), nunca un entero corto, que puede salir dentro de un identificador (L42).
- **Una mutación que no compila corre el binario anterior** y parece que sobrevivió: comprueba que el build terminó bien.
- **Actualiza tu rama con `git merge origin/main`,** nunca con rebase ni push forzado.

## Antes de reportar

1. Compilación Release, pruebas filtradas, Arquitectura y formato en verde, y todo subido. No esperes la CI: la vigila el coordinador (DEC-151).
2. `ps` y `docker ps` sin nada tuyo; copias temporales borradas con `rm -rf "/tmp/claude-$(id -u)/<carpeta>"`.
3. Nunca uses `pkill -f` con un patrón que aparezca en tu propio comando: mata tu terminal.
4. Nunca detengas lo que no levantaste. Las otras sesiones de `claude` son de Ortega.
