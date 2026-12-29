#!/usr/bin/env bash
# Semáforo local antes de subir (IT-889, enmienda de DEC-298): atrapa en la máquina lo barato que si no costaría una corrida de GitHub.
# Uso: semaforo-local.sh [módulo | grupo | filtro | frontend]     sin argumento: los archivos cambiados respecto de origin/main.
#   módulo/grupo: como --modulo de grupos-ci.py (Ventas, ven, «caja», todos). Filtro: algo con «~» (dotnet test --filter). frontend: solo pantallas.
# Servidor: dentro de mcr.microsoft.com/dotnet/sdk:10.0 (Linux) corre dotnet build -warnaserror, dotnet format, unitarias, Arquitectura y las
#   integraciones de los grupos que dicta grupos-ci.py, contra el MySQL compartido (base pruebas_<IT>; la cadena solo viaja por con-mysql-pruebas.sh y
#   se pasa al contenedor por un archivo temporal 600 montado de solo lectura, borrado en el trap: nunca se imprime ni queda en «docker inspect»). Pantallas: ng test con filtro y la prueba de palabras del giro.
# Turnos: pasa por pesado.sh (máximo dos a la vez); se niega con carga > SEMAFORO_CARGA_MAX (6) o < SEMAFORO_MEM_MIN_MB (2048) MB libres.
# Salida: una línea final «PASA: …» o «NO PASA: motivo». Códigos: 0 PASA · 1 NO PASA · 2 uso · 3 sin Docker · 4 no es momento (carga, memoria o turno) · 5 faltan requisitos (cadena MySQL, node_modules).
# Sello (IT-889): guarda alcance (servidor, pantallas, grupos) y solo con el árbol limpio; un filtro libre no sella. Es una barrera blanda, no una garantía.
# NO cubre: Windows, instalador ni instalador-central (siguen solo en GitHub), y no sustituye a GitHub para fusionar.
# Limpieza: solo detiene su contenedor, por su nombre único semaforo-<IT>-<pid>-<sufijo aleatorio> (IT-896: el sufijo evita borrar un contenedor ajeno con pid reciclado).
# MySQL lleno (IT-896): antes de integrar avisa si el disco de datos del MySQL de pruebas pasa de SEMAFORO_MYSQL_AVISO (70 %) y, solo sin otro trabajo pesado ni conexiones a bases pl_*, borra las pl_<hash> huérfanas de más de 10 minutos (las lista antes; IT-911); si sigue >= 95 % sale 5 «MySQL de pruebas lleno».
# Limpieza (cont.): Variables de prueba: SEMAFORO_SECO=1 (plan sin ejecutar), SEMAFORO_DOCKER, SEMAFORO_CON_MYSQL, SEMAFORO_ARCHIVOS.
set -u; . "$(dirname "$0")/entorno.sh"
docker=${SEMAFORO_DOCKER:-docker}; imagen=${SEMAFORO_IMAGEN:-mcr.microsoft.com/dotnet/sdk:10.0}
carga_max=${SEMAFORO_CARGA_MAX:-6}; mem_min=${SEMAFORO_MEM_MIN_MB:-2048}
raiz=$(git rev-parse --show-toplevel 2>/dev/null) || { echo "NO PASA: no estás dentro de un repositorio"; exit 2; }
S=refaccionarias-platform/src/backend; F=refaccionarias-platform/src/frontend
it=$(git -C "$raiz" branch --show-current | grep -oE 'IT-[0-9]+' | head -1); [ -n "$it" ] || it=$(basename "$raiz" | grep -oE 'IT-[0-9]+' | head -1); [ -n "$it" ] || it=local
base=pruebas_$(printf '%s' "$it" | tr -c 'A-Za-z0-9\n' _)
dir=$tmp/semaforo-$it; mkdir -p "$dir"

# ---- --verificar-sello <sha> <archivo con la lista de archivos del PR>: lo usa listo-pr.sh. 0 si el sello cubre el alcance que piden esos archivos ----
if [ "${1:-}" = --verificar-sello ]; then
  python3 - "$tmp/semaforo-pasa/$2" "$3" "$herramientas/grupos-ci.py" "$S" "$F" <<'PY'
import json, re, subprocess, sys
sello, lista, grupos, S, F = sys.argv[1:6]
try: kv = [l.rstrip("\n").split("=", 1) for l in open(sello) if "=" in l]
except OSError: print("sin sello para este commit"); sys.exit(1)
hecho = {"grupos": {v for k, v in kv if k == "grupo"}, "servidor": ("servidor", "1") in [tuple(x) for x in kv], "pantallas": ("pantallas", "1") in [tuple(x) for x in kv]}
archivos = open(lista).read()
req = {x["grupo"] for x in json.loads(subprocess.run(["python3", grupos, "--archivos", "-"], input=archivos, capture_output=True, text=True).stdout or "[]")}
fs = archivos.split()
serv = bool(req) or any(f.startswith(S + "/") for f in fs)
pant = any(re.match(re.escape(F) + r"/(aplicacion|portal)/.*\.(ts|html|scss|css|json|mjs)$|" + re.escape(F) + r"/herramientas/.*\.(mjs|json)$", f) for f in fs)
if serv and not hecho["servidor"]: print("el sello no cubre el servidor"); sys.exit(1)
if pant and not hecho["pantallas"]: print("el sello no cubre las pantallas"); sys.exit(1)
falta = req - hecho["grupos"]
if falta: print("el sello no cubre los grupos: " + ", ".join(sorted(falta))); sys.exit(1)
sys.exit(0)
PY
  exit $?
fi
# ---- modo interno: ya con turno y con la cadena en el entorno (lo lanza este mismo guion más abajo) ----
if [ "${1:-}" = --interno ]; then
  shift; hacer_servidor=$1; hacer_pantallas=$2; apps=$3; sal=$4
  ejecutar() { # ejecutar <nombre> <orden…>: salida larga al archivo, solo el resultado a la pantalla
    local n=$1; shift
    if "$@" >>"$sal" 2>&1; then echo "  ok    $n"; else echo "  FALLA $n  (detalle: $sal)"; grep -aE '\[FAIL\]|error (CS|CA|IDE)|Failed |Con error' "$sal" | tail -8 | cut -c1-240; return 1; fi
  }
  if [ "$hacer_servidor" = 1 ]; then
    # IT-911 punto 1: con «bash -x» la cadena no debe imprimirse; se apaga el rastreo antes de tocarla y se restaura tras crear su archivo.
    xtr=0; case $- in *x*) xtr=1; set +x ;; esac
    cadena=${PLATAFORMA_MYSQL_PRUEBAS:-};[ -n "$cadena" ] || { echo "NO VERIFICADO: sin cadena del MySQL de pruebas"; exit 5; }
    mysql_pruebas_limpiar() {  # IT-896 punto 7: solo el contenedor MySQL de pruebas; solo bases pl_<hash> sin conexiones y sin otro trabajo pesado; nunca sudo ni reinicios
      local mc='' n c uso aviso=${SEMAFORO_MYSQL_AVISO:-70} q b busy=0 cupos=${PLATAFORMA_PESADO:-2} otras
      mc=${SEMAFORO_MYSQL_CONTENEDOR:-}
      if [ -z "$mc" ]; then for n in mysql-pruebas plataforma-mysql-pruebas; do [ -z "$("$docker" ps -q -f name="^$n\$" 2>/dev/null </dev/null)" ] || { mc=$n; break; }; done; fi
      [ -n "$mc" ] || return 0
      mq() { "$docker" exec -e Q="$1" "$mc" sh -c 'MYSQL_PWD=$MYSQL_ROOT_PASSWORD mysql -uroot -h127.0.0.1 -N -e "$Q"' 2>/dev/null </dev/null; }
      uso=$("$docker" exec "$mc" sh -c "df -P /var/lib/mysql | awk 'NR==2{gsub(\"%\",\"\",\$5); print \$5}'" 2>/dev/null </dev/null); case $uso in ''|*[!0-9]*) return 0 ;; esac
      [ "$uso" -gt "$aviso" ] || return 0
      echo "AVISO: el disco de datos del MySQL de pruebas ($mc) está al $uso % (límite de aviso $aviso %)"
      # «otro agente corriendo»: algún turno de pesado.sh (aparte del nuestro) o fila de probar.sh ocupados, o cualquier conexión a bases pl_*
      for n in $(seq 1 "$cupos"); do candado -n "$tmp/pesado$n.lock" true; [ $? -ne 75 ] || busy=$((busy+1)); done
      otras=0; for n in $(seq 1 "$filas"); do candado -n "$(archivo_de_fila "$n")" true; [ $? -ne 75 ] || otras=$((otras+1)); done
      if [ "$busy" -gt 1 ] || [ "$otras" -gt 0 ]; then echo "AVISO: hay otro trabajo pesado en curso; no borro bases pl_* ahora"; else
        c=$(mq "select count(*) from information_schema.processlist where db regexp '^pl_[0-9a-f]{8}'")
        if [ "${c:-1}" != 0 ]; then echo "AVISO: hay conexiones activas a bases pl_* (${c:-?}); no borro ninguna"; else
          q="select schema_name from information_schema.schemata where schema_name regexp '^pl_[0-9a-f]{8}[A-Za-z0-9_]*$'"
          local lista; lista=$(mq "$q"); n=0
          if [ -n "$lista" ]; then echo "Bases pl_* huérfanas a borrar (sin conexiones, de corridas terminadas): $(printf '%s' "$lista" | tr '\n' ' ')"; fi
          for b in $lista; do
            [[ $b =~ ^pl_[0-9a-f]{8}[A-Za-z0-9_]*$ ]] || continue
            c=$(mq "select count(*) from information_schema.processlist where db='$b'"); [ "${c:-1}" = 0 ] || continue
            # IT-911 punto 2: sin conexiones no basta (una corrida recién creada aún no conectó). Antigüedad = mtime del directorio de la base en el MySQL
            # (cambia al crear o borrar tablas; aproximación). Más de 10 min o no se mide => no se borra.
            old=$("$docker" exec "$mc" sh -c "find /var/lib/mysql/$b -maxdepth 0 -mmin +10 2>/dev/null" </dev/null)
            [ -n "$old" ] || { echo "AVISO: la base $b tiene menos de 10 minutos o no se pudo medir su antigüedad; no la borro"; continue; }
            "$docker" exec -e B="$b" "$mc" sh -c 'MYSQL_PWD=$MYSQL_ROOT_PASSWORD mysql -uroot -h127.0.0.1 -e "drop database \`$B\`"' >/dev/null 2>&1 </dev/null && n=$((n+1))
          done
          echo "bases pl_* borradas: $n"
        fi
      fi
      uso=$("$docker" exec "$mc" sh -c "df -P /var/lib/mysql | awk 'NR==2{gsub(\"%\",\"\",\$5); print \$5}'" 2>/dev/null </dev/null)
      case $uso in ''|*[!0-9]*) return 0 ;; esac
      [ "$uso" -lt 95 ] || { echo "NO VERIFICADO: MySQL de pruebas lleno ($uso %); libera espacio y vuelve a correr"; return 5; }
    }
    mysql_pruebas_limpiar; [ $? -ne 5 ] || exit 5
    cadena=$(printf '%s' "$cadena" | sed -E 's/(^|;) *(Database|Initial Catalog) *=[^;]*//Ig'); cadena="${cadena%;};Database=$base"
    if [ "$(uname)" = Darwin ]; then  # el contenedor ve el MySQL del anfitrión por este nombre; en Linux comparte la red
      cadena=$(printf '%s' "$cadena" | sed -E 's/(Server|Host|Data Source) *= *(127\.0\.0\.1|localhost)/\1=host.docker.internal/Ig'); red=()
    else red=(--network host); fi
    dentro='set -u; mkdir -p /work && cd /fuente && tar --exclude=bin --exclude=obj --exclude=node_modules -cf - global.json refaccionarias-platform/src/backend refaccionarias-platform/database refaccionarias-platform/docs refaccionarias-platform/instalador | tar -C /work -xf - && cd /work/'$S'
paso() { n=$1; shift; if "$@"; then echo "OK $n"; else echo "FALLA $n"; exit 1; fi; }
paso "build -warnaserror" dotnet build Plataforma.sln --configuration Release -warnaserror -v q
paso "format" dotnet format Plataforma.sln --verify-no-changes
paso "unitarias" dotnet test Pruebas/Unitarias -c Release --no-build
paso "arquitectura" dotnet test Pruebas/Arquitectura -c Release --no-build
i=0; printf "%s\n" "$SEMAFORO_GRUPOS" | while IFS="$(printf "\t")" read -r g f; do [ -n "$g" ] || continue; i=$((i+1)); paso "integracion «${g}»" dotnet test Pruebas/Integracion -c Release --no-build --filter "$f" --logger "trx;LogFileName=int-$i.trx" --results-directory /tmp/trx || exit 1; done || exit 1
# IT-1175: dotnet test sale 0 si el filtro no empareja nada; se suman las ejecutadas de los .trx (no depende del idioma). Sin .trx cuenta 0.
[ -z "$SEMAFORO_GRUPOS" ] || [ "$(cat /tmp/trx/*.trx 2>/dev/null | grep -o "<Counters [^>]*" | grep -o " executed=\"[0-9]*" | grep -o "[0-9]*$" | awk "{s+=\$1} END {print s+0}")" -gt 0 ] || exit 6'
    # IT-890: la cadena viaja en un archivo temporal 600 montado de solo lectura (no en -e: «docker inspect» la mostraría); se borra en el trap.
    # IT-891 punto 2: restos de un «kill -9» anterior (archivos de cadena de más de 1 hora) se barren; los contenedores ajenos solo se avisan, nunca se tocan.
    cfile=$(umask 077; mktemp "$tmp/cadena.XXXXXX") || { echo "NO VERIFICADO: no pude crear el archivo temporal"; exit 5; }
    # IT-896 punto 5: el $tmp lo comparten las corridas del mismo usuario; el barrido solo corre si no hay contenedores semaforo-* en marcha (una corrida larga perdería su .rc).
    if [ -z "$("$docker" ps -q -f name='^semaforo-' 2>/dev/null </dev/null)" ]; then find "$tmp" -maxdepth 1 -name 'cadena.*' -mmin +60 ! -name "${cfile##*/}*" -exec rm -f {} + 2>/dev/null
    else echo "AVISO: hay contenedores semaforo-* en marcha (¿de otra corrida o huérfanos de un kill -9?); no los toco ni barro archivos viejos: revísalos con «docker ps»"; fi
    # IT-896 punto 1: sufijo aleatorio (el de mktemp) en el nombre; «docker rm -f» por nombre nunca alcanza un contenedor ajeno con pid reciclado.
    nombre=semaforo-$it-$$-${cfile##*.}; cid=''; lg=''
    wp=''; limpiar() { [ -z "$wp" ] || kill "$wp" 2>/dev/null; [ -z "$lg" ] || kill "$lg" 2>/dev/null; [ -z "$nombre" ] || "$docker" rm -f "$nombre" >/dev/null 2>&1; rm -f "$cfile" "$cfile.rc"; }  # solo lo propio, por nombre único (también si TERM llega durante «docker run -d», con el id aún vacío)
    trap limpiar EXIT; trap 'exit 130' INT TERM
    printf '%s' "$cadena" >"$cfile"; unset cadena PLATAFORMA_MYSQL_PRUEBAS PLATAFORMA_DEMO_MYSQL; [ "$xtr" = 1 ] && set -x  # IT-911 punto 1: restaura el rastreo
    # IT-891 punto 1: con Docker rootless o userns-remap el root del contenedor puede no leer el archivo 600; sin esta prueba la falla parecería de conexión.
    dentro='[ -s /run/cadena ] || { echo "NO VERIFICADO: la cadena no llegó al contenedor"; exit 5; }; export PLATAFORMA_MYSQL_PRUEBAS=$(cat /run/cadena) PLATAFORMA_DEMO_MYSQL=$(cat /run/cadena); '$dentro
    cid=$("$docker" run -q -d --name "$nombre" ${red[@]+"${red[@]}"} --memory "${SEMAFORO_MEMORIA:-6g}" -e SEMAFORO_GRUPOS \
      -v "$cfile:/run/cadena:ro" -v "$raiz:/fuente:ro" "$imagen" bash -c "$dentro") || { cid=''; echo "NO VERIFICADO: no arrancó el contenedor"; exit 5; }
    : >"$sal"; ( "$docker" logs -f "$cid" >>"$sal" 2>&1 ) & lg=$!
    "$docker" wait "$cid" >"$cfile.rc" & wp=$!; wait "$wp"; wp=''; r=$(cat "$cfile.rc")  # en segundo plano: así TERM/INT interrumpen la espera y corre el trap
    wait "$lg" 2>/dev/null; lg=''; rm -f "$cfile" "$cfile.rc"
    grep -aE '^(OK|FALLA) ' "$sal" | sed 's/^OK /  ok    /; s/^FALLA /  FALLA /'
    [ "$r" != 5 ] || { grep -a 'NO VERIFICADO' "$sal" | tail -1; exit 5; }
    [ "$r" != 6 ] || exit 6
    [ "$r" = 0 ] || { ! grep -aq 'is full' "$sal" || { echo "NO VERIFICADO: MySQL de pruebas lleno (la prueba falló con «table is full»)"; exit 5; }; echo "  (detalle: $sal)"; grep -aE '\[FAIL\]|error (CS|CA|IDE)|Failed |Con error' "$sal" | tail -8 | cut -c1-240; exit 1; }
  fi
  if [ "$hacer_pantallas" = 1 ]; then
    cd "${SEMAFORO_FRONTEND:-$raiz/$F}" || exit 2
    [ -d node_modules ] || { echo "NO VERIFICADO: pantallas sin node_modules (npm ci en $F)"; exit 5; }
    set -f; while IFS= read -r a; do [ -n "$a" ] || continue; ejecutar "ng test ${a%%:*}" npx ng test "${a%%:*}" --no-watch ${a#*:} || exit 1; done <<<"$apps"; set +f
    ejecutar "palabras del giro" npx vitest run --config herramientas/vitest.config.mjs herramientas/palabras-giro.prueba.mjs --max-workers=2 || exit 1
  fi
  exit 0
fi

# Sello para listo-pr.sh: solo con el árbol sin cambios (el sello es del commit).
sellar() {  # sellar <modo>: el sello guarda el alcance (servidor, pantallas, grupos). Solo con árbol limpio; un filtro libre nunca sella. Barrera blanda, no garantía.
  [ -z "$(git -C "$raiz" status --porcelain)" ] || return 0
  mkdir -p "$tmp/semaforo-pasa"
  { echo "modo=$1"; echo "servidor=$hacer_servidor"; echo "pantallas=$hacer_pantallas"
    printf '%s\n' "${texto_grupos:-}" | while IFS=$'\t' read -r g _; do [ -n "$g" ] && echo "grupo=$g"; done; } >"$tmp/semaforo-pasa/$(git -C "$raiz" rev-parse HEAD)"
}
# ---- selección ----
arg=${1:-}; declare -a SEMAFORO_GRUPOS_ARGS=(); lista=''; hacer_servidor=1; hacer_pantallas=0; apps=""
case "$arg" in
  frontend) hacer_servidor=0; hacer_pantallas=1; apps=$'aplicacion:\nportal:\n'  ;;
  *"~"*) SEMAFORO_GRUPOS_ARGS=(--ninguno) ;;
  "") ;;
  *) SEMAFORO_GRUPOS_ARGS=(--modulo "$arg") ;;
esac
if [ -z "$arg" ]; then
  if [ -n "${SEMAFORO_ARCHIVOS:-}" ]; then lista=$(cat "$SEMAFORO_ARCHIVOS")
  else lista=$({ git -C "$raiz" diff --name-only origin/main...HEAD; git -C "$raiz" diff --name-only HEAD; git -C "$raiz" ls-files --others --exclude-standard; } 2>/dev/null | sort -u); fi
  [ -n "$lista" ] || { echo "PASA: sin archivos cambiados respecto de origin/main"; sellar archivos; exit 0; }
  SEMAFORO_GRUPOS_ARGS=(--archivos -)
  grupos_json=$(printf '%s\n' "$lista" | python3 "$herramientas/grupos-ci.py" --archivos - 2>/dev/null) || { echo "NO PASA: grupos-ci.py no pudo clasificar los archivos"; exit 2; }
  [ "$grupos_json" = "[]" ] && hacer_servidor=0
  # el servidor también corre si cambió código del servidor (build, formato, unitarias, Arquitectura) aunque no haya grupos de integración
  printf '%s\n' "$lista" | grep -q "^$S/" && hacer_servidor=1
  for a in aplicacion portal; do
    d=$(printf '%s\n' "$lista" | grep -E "^$F/$a/.*\.(ts|html|scss|css|json|mjs)$" | sed -E "s|^$F/$a/||; s|/[^/]*$||" | sort -u | head -8)
    [ -n "$d" ] || continue; hacer_pantallas=1
    # IT-890: sin globos ni división por espacios; una carpeta con espacios o comodines hace que corra la app completa (más lento, nunca menos).
    inc=""; set -f; IFS=$'\n'
    for x in $d; do case $x in *[[:space:]*?[]*|*\\*) inc=""; break ;; esac; inc="$inc --include=$x/**/*.spec.ts"; done
    unset IFS; set +f; apps="$apps"$'\n'"$a:$inc"
  done
  printf '%s\n' "$lista" | grep -qE "^$F/herramientas/.*\.(mjs|json)$" && hacer_pantallas=1
elif [ "$hacer_servidor" = 1 ] && [[ "$arg" != *"~"* ]]; then
  python3 "$herramientas/grupos-ci.py" --modulo "$arg" >/dev/null 2>&1 || { echo "NO PASA: «${arg}» no es un módulo ni un grupo conocido"; exit 2; }
fi
# Grupos como texto «nombre<TAB>filtro» por línea (no es secreto); el interno solo los lee.
if [[ "$arg" == *"~"* ]]; then SEMAFORO_GRUPOS_FILTRO=$arg; texto_grupos=$(printf 'filtro\t%s' "$arg")
elif [ "$hacer_servidor" = 1 ]; then
  texto_grupos=$(printf '%s\n' "${lista:-}" | python3 "$herramientas/grupos-ci.py" "${SEMAFORO_GRUPOS_ARGS[@]}" 2>/dev/null | python3 -c 'import json,sys; print("\n".join(x["grupo"]+"\t"+x["filtro"] for x in json.load(sys.stdin)))') || { echo "NO PASA: grupos-ci.py falló"; exit 2; }
fi
export SEMAFORO_GRUPOS=${texto_grupos:-}
plan="servidor=$hacer_servidor pantallas=$hacer_pantallas base=$base"
[ "$hacer_servidor" = 0 ] && [ "$hacer_pantallas" = 0 ] && { echo "PASA: nada que probar en local (solo documentos o fuera de alcance: Windows e instalador corren en GitHub)"; sellar archivos; exit 0; }

# ---- requisitos: Docker, carga y memoria ----
if [ "$hacer_servidor" = 1 ]; then
  command -v "$docker" >/dev/null 2>&1 || { echo "SIN DOCKER: no hay «${docker}» en esta máquina; el semáforo local necesita Docker (no es PASA ni NO PASA)"; exit 3; }
  "$docker" info >/dev/null 2>&1 </dev/null & di=$!; esp=0   # sin «timeout» (no viene en la Mac): se vigila hasta 20 s
  while kill -0 $di 2>/dev/null && [ $esp -lt 20 ]; do sleep 1; esp=$((esp+1)); done
  if kill -0 $di 2>/dev/null; then kill $di 2>/dev/null; rc=1; else wait $di; rc=$?; fi
  [ $rc -eq 0 ] || { echo "SIN DOCKER: «${docker}» no responde (¿Docker Desktop apagado?); no es PASA ni NO PASA"; exit 3; }
fi
c1=$(carga | awk '{print $1}'); alto=$(awk -v c="$c1" -v m="$carga_max" 'BEGIN{print (c+0>m+0)?1:0}')
[ "$alto" = 0 ] || { echo "NO ES MOMENTO: carga $c1 > $carga_max; espera y vuelve a correr (no es PASA ni NO PASA)"; exit 4; }
mb=$(memoria_mb); [ "${mb:-0}" -ge "$mem_min" ] || { echo "NO ES MOMENTO: memoria libre ${mb:-0} MB < $mem_min MB; espera (no es PASA ni NO PASA)"; exit 4; }
if [ "${SEMAFORO_SECO:-}" = 1 ]; then
  echo "PLAN: $plan"; printf '%s\n' "$SEMAFORO_GRUPOS" | while IFS=$'\t' read -r g f; do [ -n "$g" ] && echo "PLAN grupo: $g :: $f"; done
  [ "$hacer_pantallas" = 1 ] && echo "PLAN pantallas: ${apps:-ninguna app} + palabras del giro"
  echo "PASA (seco): nada se ejecutó"; exit 0
fi

# ---- ejecución con turno; la cadena del MySQL la pone con-mysql-pruebas.sh, solo para el hijo ----
sal=$dir/$(date +%H%M%S).txt; echo "semáforo $it: $plan · salida completa en $sal"
con=${SEMAFORO_CON_MYSQL:-$herramientas/con-mysql-pruebas.sh}; [ "$hacer_servidor" = 1 ] || con=env
"$herramientas/pesado.sh" "$con" bash "$0" --interno "$hacer_servidor" "$hacer_pantallas" "$apps" "$sal" ; r=$?
case $r in
  0) echo "PASA: $plan"
     if [[ "$arg" == *"~"* ]]; then :; elif [ -z "$arg" ]; then sellar archivos; elif [ "$arg" = frontend ]; then sellar frontend; else sellar modulo; fi
     exit 0 ;;
  75) echo "NO ES MOMENTO: sin turno de pesado.sh; vuelve a correr (no es PASA ni NO PASA)"; exit 4 ;;
  5) echo "NO VERIFICADO: faltan requisitos (código 5); lee arriba. No es PASA ni NO PASA"; exit 5 ;;
  2) echo "NO VERIFICADO: uso o clasificación inválidos (código 2); lee arriba"; exit 2 ;;
  6) echo "NO PASA: no corrió ninguna prueba de integración (el filtro no empareja ninguna); usa 'FullyQualifiedName~Clase' · detalle en $sal"; exit 1 ;;
  *) echo "NO PASA: falló una comprobación; detalle en $sal"; exit 1 ;;
esac
