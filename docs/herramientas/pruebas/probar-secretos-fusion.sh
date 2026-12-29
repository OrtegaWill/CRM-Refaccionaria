#!/usr/bin/env bash
# IT-1292 (AC-1292-1 y AC-1292-2): la detección de secretos ve también lo escrito en commits de fusión.
# IT-1294 (AC-1294-1 y AC-1294-2, casos 10 a 12): también en las fusiones de 3 o más padres (octopus).
# Extrae el paso del propio flujo y lo ejecuta sobre repositorios temporales que borra al salir.
# Uso: probar-secretos-fusion.sh [secretos.yml]. Necesita Docker.
# Salida: 0 pasan los 12 casos; 1 falla alguno; 2 no se pudo probar (nunca 0). Bash 3.2.
# El valor es falso y se arma por partes al correr: aquí no hay nada que gitleaks marque.
set -u

AQUI="$(cd "$(dirname "$0")" && pwd)"
FLUJO="${1:-$AQUI/../../../.github/workflows/secretos.yml}"
no_probado() { echo "NO VERIFICADO: $1" >&2; exit 2; }

[ -f "$FLUJO" ] || no_probado "no existe el flujo $FLUJO"
command -v git > /dev/null || no_probado "falta git"
command -v docker > /dev/null && docker info > /dev/null 2>&1 || no_probado "falta Docker"

T="$(mktemp -d "${TMPDIR:-/tmp}/psf.XXXXXX")" || no_probado "no se pudo crear el directorio temporal"
trap 'rm -rf "$T"' EXIT

# El bloque `run: |` del paso «Buscar secretos…», sin su sangría.
tr -d '\r' < "$FLUJO" | awk '
  /^[ ]*- name: Buscar secretos/ { paso = 1; next }
  paso && !bloque && /^[ ]*- / { exit }
  paso && !bloque && /^[ ]*run: \|[ ]*$/ { match($0, /^[ ]*/); base = RLENGTH; bloque = 1; next }
  bloque {
    if ($0 ~ /^[ ]*$/) { print ""; next }
    match($0, /^[ ]*/); if (RLENGTH <= base) exit
    if (!sangria) sangria = RLENGTH
    print substr($0, sangria + 1)
  }' > "$T/paso.sh"
grep -q 'docker run' "$T/paso.sh" && grep -q -- '--log-opts=' "$T/paso.sh" || no_probado "no se pudo extraer el paso de $FLUJO"

IMAGEN="$(grep -o 'zricethezav/gitleaks@sha256:[0-9a-f]*' "$T/paso.sh" | head -n 1)"
[ -n "$IMAGEN" ] || no_probado "el paso no fija la imagen de gitleaks por digest"
docker image inspect "$IMAGEN" > /dev/null 2>&1 || docker pull -q "$IMAGEN" > /dev/null || no_probado "no se pudo bajar la imagen de gitleaks"

# En Git Bash de Windows, Docker necesita la ruta de Windows y sin la conversión automática de argumentos.
if command -v cygpath > /dev/null 2>&1; then
  docker() {
    local a args
    args=()
    for a in "$@"; do
      case "$a" in *:/repo) a="$(cygpath -m "${a%:/repo}"):/repo" ;; esac
      args[${#args[@]}]="$a"
    done
    MSYS_NO_PATHCONV=1 command docker "${args[@]}"
  }
  export -f docker
fi

# Repositorios de juguete sin la configuración ni los ganchos de quien prueba.
export GIT_CONFIG_GLOBAL=/dev/null GIT_CONFIG_NOSYSTEM=1
export GIT_AUTHOR_NAME=prueba GIT_AUTHOR_EMAIL=prueba@ejemplo.invalid
export GIT_COMMITTER_NAME=prueba GIT_COMMITTER_EMAIL=prueba@ejemplo.invalid

AZAR="$(LC_ALL=C tr -dc 'a-zA-Z0-9' < /dev/urandom 2> /dev/null | head -c 31)"
[ "${#AZAR}" -eq 31 ] || no_probado "no se pudo generar el valor falso"
FALSO="gh""p_FALSO${AZAR}"

g() { git -C "$REPO" -c core.autocrlf=false -c commit.gpgsign=false -c core.hooksPath=/dev/null "$@"; }
confirmar() { g add -A && g commit -q -m "$1" || no_probado "git no pudo confirmar ($1)"; }

# main con un archivo y la rama `iter` que sale de ahí.
nuevo_repo() {
  REPO="$T/$1"
  git init -q "$REPO" || no_probado "git init"
  g symbolic-ref HEAD refs/heads/main
  printf 'linea base\n' > "$REPO/comun.txt"
  confirmar base
  g branch iter
}

# Caso 1: el valor en un commit normal de la rama.
nuevo_repo normal
g checkout -q iter
printf 'clave = %s\n' "$FALSO" > "$REPO/nuevo.txt"
confirmar valor
NORMAL_BASE="$(g rev-parse main)"; NORMAL_CABEZA="$(g rev-parse HEAD)"

# Casos 2 y 4: el valor aparece solo al resolver un conflicto.
nuevo_repo conflicto
g checkout -q iter; printf 'linea de la rama\n' > "$REPO/comun.txt"; confirmar rama
g checkout -q main; printf 'linea de main\n' > "$REPO/comun.txt"; confirmar principal
g checkout -q iter
g merge -q --no-ff main > /dev/null 2>&1 && no_probado "la fusión del caso 2 debía tener conflicto"
printf 'clave = %s\n' "$FALSO" > "$REPO/comun.txt"
confirmar fusion
CONFLICTO_BASE="$(g rev-parse main)"; CONFLICTO_CABEZA="$(g rev-parse HEAD)"

# Casos 3 y 5: un archivo agregado dentro de una fusión sin conflicto.
nuevo_repo agregado
g checkout -q iter; printf 'rama\n' > "$REPO/rama.txt"; confirmar rama
g checkout -q main; printf 'main\n' > "$REPO/principal.txt"; confirmar principal
g checkout -q iter
g merge -q --no-ff --no-commit main > /dev/null 2>&1 || no_probado "la fusión del caso 3 no debía tener conflicto"
printf 'clave = %s\n' "$FALSO" > "$REPO/colado.txt"
confirmar fusion
AGREGADO_BASE="$(g rev-parse main)"; AGREGADO_CABEZA="$(g rev-parse HEAD)"

# main trae un valor ya exceptuado en .gitleaksignore (huella con el SHA del commit original).
traer_exceptuado() {
  g checkout -q main
  printf 'clave = %s\n' "$FALSO" > "$REPO/viejo.txt"
  confirmar "valor exceptuado"
  printf '%s:viejo.txt:github-pat:1\n' "$(g rev-parse HEAD)" > "$REPO/.gitleaksignore"
  confirmar excepcion
}

# Casos 6 y 8: fusión limpia que lo trae.
nuevo_repo limpia
g checkout -q iter; printf 'rama\n' > "$REPO/rama.txt"; confirmar rama
traer_exceptuado
g checkout -q iter
g merge -q --no-ff -m fusion main > /dev/null 2>&1 || no_probado "la fusión del caso 6 no debía tener conflicto"
LIMPIA_BASE="$(g rev-parse main)"; LIMPIA_CABEZA="$(g rev-parse HEAD)"

# Caso 7: lo mismo, con un conflicto bien resuelto (sin valores).
nuevo_repo resuelta
g checkout -q iter; printf 'linea de la rama\n' > "$REPO/comun.txt"; confirmar rama
g checkout -q main; printf 'linea de main\n' > "$REPO/comun.txt"; confirmar principal
traer_exceptuado
g checkout -q iter
g merge -q --no-ff main > /dev/null 2>&1 && no_probado "la fusión del caso 7 debía tener conflicto"
printf 'linea de la rama\nlinea de main\n' > "$REPO/comun.txt"
confirmar fusion
RESUELTA_BASE="$(g rev-parse main)"; RESUELTA_CABEZA="$(g rev-parse HEAD)"

# main, `iter` y otras dos ramas, cada una con su archivo; deja la fusión de 3 padres sin confirmar en `iter`.
preparar_pulpo() {
  nuevo_repo "$1"
  g checkout -q iter; printf 'rama\n' > "$REPO/rama.txt"; confirmar rama
  g checkout -q -b uno main; printf 'uno\n' > "$REPO/uno.txt"; confirmar uno
  g checkout -q -b dos main; printf 'dos\n' > "$REPO/dos.txt"; confirmar dos
  g checkout -q iter
  g merge -q --no-ff --no-commit uno dos > /dev/null 2>&1 || no_probado "la fusión de 3 padres no debía tener conflicto"
}

confirmar_pulpo() {
  confirmar fusion
  [ -n "$(g rev-list --min-parents=3 HEAD)" ] || no_probado "la fusión no salió de 3 padres"
}

# Casos 10 y 11: un valor escrito solo en la fusión de 3 padres.
preparar_pulpo pulpo
printf 'clave = %s\n' "$FALSO" > "$REPO/colado.txt"
confirmar_pulpo
PULPO_BASE="$(g rev-parse main)"; PULPO_CABEZA="$(g rev-parse HEAD)"

# Caso 12: fusión de 3 padres sin valores.
preparar_pulpo pulpolimpio
confirmar_pulpo
PULPOLIMPIO_BASE="$(g rev-parse main)"; PULPOLIMPIO_CABEZA="$(g rev-parse HEAD)"

FALLAS=0
# caso <número> <halla|nada|rojo> <repo> <evento> <base> <cabeza> <descripción>
caso() {
  local numero="$1" debe="$2" repo="$3" evento="$4" base="$5" cabeza="$6" codigo=0 bien=0
  local registro="$T/caso$1.log"
  mkdir -p "$T/runner$numero"
  (cd "$T/$repo" && EVENTO="$evento" BASE="$base" CABEZA="$cabeza" GITHUB_SHA="$cabeza" \
    RUNNER_TEMP="$T/runner$numero" bash -e "$T/paso.sh") > "$registro" 2>&1 || codigo=$?
  case "$debe" in
    halla) [ "$codigo" -ne 0 ] && grep -q 'leaks found: [0-9]' "$registro" && bien=1 ;;
    nada) [ "$codigo" -eq 0 ] && grep -q 'no leaks found' "$registro" && ! grep -q 'failed to scan' "$registro" && bien=1 ;;
    rojo) [ "$codigo" -ne 0 ] && grep -q 'failed to scan Git repository' "$registro" && bien=1 ;;
  esac
  if [ "$bien" -eq 1 ]; then
    echo "PASA  caso $numero ($debe): $7"
  else
    echo "FALLA caso $numero ($debe): $7 [salió $codigo]"
    grep -E 'leaks found|failed to scan|ERR' "$registro" | tail -n 3 | sed 's/^/      /'
    FALLAS=$((FALLAS + 1))
  fi
}

caso 1 halla normal pull_request "$NORMAL_BASE" "$NORMAL_CABEZA" "valor en un commit normal, PR"
caso 2 halla conflicto pull_request "$CONFLICTO_BASE" "$CONFLICTO_CABEZA" "valor al resolver un conflicto, PR"
caso 3 halla agregado pull_request "$AGREGADO_BASE" "$AGREGADO_CABEZA" "archivo agregado en una fusión, PR"
caso 4 halla conflicto push "" "$CONFLICTO_CABEZA" "valor al resolver un conflicto, push"
caso 5 halla agregado push "" "$AGREGADO_CABEZA" "archivo agregado en una fusión, push"
caso 6 nada limpia pull_request "$LIMPIA_BASE" "$LIMPIA_CABEZA" "fusión limpia que trae un exceptuado, PR"
caso 7 nada resuelta pull_request "$RESUELTA_BASE" "$RESUELTA_CABEZA" "conflicto bien resuelto que trae un exceptuado, PR"
caso 8 nada limpia push "" "$LIMPIA_CABEZA" "fusión limpia que trae un exceptuado, push"
INEXISTENTE="$(printf '%040d' 0 | tr 0 d)"
caso 9 rojo normal pull_request "$INEXISTENTE" "$NORMAL_CABEZA" "BASE inexistente (git falla), PR"
caso 10 halla pulpo pull_request "$PULPO_BASE" "$PULPO_CABEZA" "valor solo en una fusión de 3 padres, PR"
caso 11 halla pulpo push "" "$PULPO_CABEZA" "valor solo en una fusión de 3 padres, push"
caso 12 nada pulpolimpio pull_request "$PULPOLIMPIO_BASE" "$PULPOLIMPIO_CABEZA" "fusión de 3 padres sin valores, PR"

if [ "$FALLAS" -ne 0 ]; then
  echo "NO PASA: $FALLAS de 12 casos fallan."
  exit 1
fi
echo "PASA: 12 de 12 casos."
