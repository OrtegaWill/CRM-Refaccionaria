#!/usr/bin/env bash
# Prueba de semaforo-local.sh (IT-889): tabla de casos con docker y MySQL de mentira; no usa Docker real ni la red.
# Uso, desde la raíz del repositorio: docs/herramientas/probar-semaforo-local.sh     Sale con 1 si un caso no da lo esperado.
# Las mutaciones (DEC-110) que deben morir: quitar el filtro por módulo (caso M1-filtro-modulo), ignorar la carga (C2-carga-alta) o la
# memoria (C3-poca-memoria), imprimir la cadena (S1-clave), olvidar detener el contenedor (L1-limpieza).
set -u
G=$(cd "$(dirname "$0")" && pwd)/semaforo-local.sh
T=$(mktemp -d "${TMPDIR:-/tmp}/semaforo-prueba.XXXXXX"); trap 'rm -rf "$T"' EXIT
CLAVE=CLAVE-FALSA-777; fallas=0
printf '0.50 0.50 0.50 1/100 1\n' >"$T/carga-baja"; printf '9.50 8.00 7.00 1/100 1\n' >"$T/carga-alta"
printf 'MemAvailable:    8000000 kB\n' >"$T/mem-ok"; printf 'MemAvailable:     900000 kB\n' >"$T/mem-poca"
# Docker de mentira: registra las órdenes (con la cadena enmascarada) y devuelve el resultado que pide STUB_RC.
cat >"$T/docker" <<'D'
#!/usr/bin/env bash
case "$1" in
  info) exit 0 ;;
  run) echo "run $*" >>"$STUB_LOG"; printenv SEMAFORO_GRUPOS >>"$STUB_LOG"; printenv PLATAFORMA_MYSQL_PRUEBAS | sed -E 's/(Password|Pwd) *=[^;]*/\1=***/Ig' >>"$STUB_LOG"; echo stubcid ;;
  logs) if [ "$STUB_RC" = 0 ]; then echo "OK build -warnaserror"; else echo "FALLA build -warnaserror"; fi ;;
  wait) echo "${STUB_RC:-0}" ;;
  rm) echo "$*" >>"$STUB_LOG" ;;
esac
D
cat >"$T/con-mysql" <<D
#!/usr/bin/env bash
export PLATAFORMA_MYSQL_PRUEBAS="Server=127.0.0.1;Port=3306;User=root;Password=$CLAVE;Database=x"; exec "\$@"
D
printf '#!/bin/sh\nexit 0\n' >"$T/npx"; mkdir -p "$T/front/node_modules"
chmod +x "$T/docker" "$T/con-mysql" "$T/npx"
caso() {  # caso <id> <código esperado> <texto que debe aparecer o «-»> <argumentos…>; entorno: STUB_RC, carga, memoria, DOCKER
  local id=$1 cod=$2 txt=$3; shift 3
  : >"$T/log"
  local sal; sal=$(STUB_LOG="$T/log" STUB_RC=${STUB_RC:-0} PLATAFORMA_TMP="$T/tmp" LOADAVG_FILE=${CARGA:-$T/carga-baja} MEMINFO_FILE=${MEM:-$T/mem-ok} \
    SEMAFORO_DOCKER=${DOCKER:-$T/docker} SEMAFORO_CON_MYSQL="$T/con-mysql" bash "$G" "$@" 2>&1 </dev/null); local r=$?
  if [ "$r" = "$cod" ] && { [ "$txt" = - ] || printf '%s' "$sal" | grep -qF -- "$txt"; }; then echo "pasa  $id: código $r"
  else echo "FALLA $id: esperado código $cod con «${txt}», obtenido $r:"; printf '%s\n' "$sal" | tail -5 | sed 's/^/        /'; fallas=$((fallas+1)); fi
  SAL=$sal
}
afirma() { # afirma <id> <comando…>: pasa si el comando sale con 0
  local id=$1; shift; if "$@"; then echo "pasa  $id"; else echo "FALLA $id"; fallas=$((fallas+1)); fi
}
export GIT_DIR_IGNORED=1
caso P1-pasa 0 "PASA:" Caja
afirma P1-sin-clave-en-pantalla bash -c '! printf "%s" "$1" | grep -qF "$2"' _ "$SAL" "$CLAVE"
afirma S1-clave-no-en-ordenes-ni-archivos bash -c '! grep -rqF "$1" "$2" "$3"' _ "$CLAVE" "$T/tmp" "$T/log"
afirma P1-cadena-por-nombre grep -qE -- 'run .* -e PLATAFORMA_MYSQL_PRUEBAS( |$)' "$T/log"
afirma L1-limpieza-por-id grep -qx 'rm -f stubcid' "$T/log"
afirma P1-base-por-iteracion grep -q 'Database=pruebas_IT_889' "$T/log"
if [ "$(uname)" = Darwin ]; then afirma P1-anfitrion-en-mac grep -q 'Server=host.docker.internal' "$T/log"; else afirma P1-red-anfitrion-en-linux grep -q -- '--network host' "$T/log"; fi
STUB_RC=1 caso N1-no-pasa 1 "NO PASA:" Caja
afirma L1-limpieza-tambien-si-falla grep -qx 'rm -f stubcid' "$T/log"
caso M1-filtro-modulo 0 - Caja
afirma M1-filtro-modulo-incluye-caja grep -q 'Integracion.Caja\.' "$T/log"
afirma M1-filtro-modulo-excluye-otros bash -c '! grep -q "Integracion.Ventas\.\|Integracion.Inventarios\." "$1"' _ "$T/log"
caso M2-filtro-literal 0 - 'FullyQualifiedName~Integracion.Caja.Una'
afirma M2-filtro-literal-exacto grep -q 'Integracion.Caja.Una' "$T/log"
caso M3-modulo-desconocido 2 "no es un módulo" Inexistente
CARGA=$T/carga-alta caso C2-carga-alta 4 "NO ES MOMENTO: carga" Caja
afirma C2-carga-alta-no-arranca-contenedor bash -c '! grep -q "^run " "$1"' _ "$T/log"
MEM=$T/mem-poca caso C3-poca-memoria 4 "NO ES MOMENTO: memoria" Caja
DOCKER=/no/existe/docker caso D1-sin-docker 3 "SIN DOCKER" Caja
DOCKER=/no/existe/docker SEMAFORO_SECO=1 caso D2-frontend-no-pide-docker 0 "pantallas=1" frontend
mkdir -p "$T/sin-node"; DOCKER=/no/existe/docker SEMAFORO_FRONTEND="$T/sin-node" caso D3-frontend-sin-node-modules 5 "sin node_modules" frontend
printf 'docs/estado.md\nrefaccionarias-platform/src/frontend/aplicacion/LEEME.md\n' >"$T/docs"
SEMAFORO_ARCHIVOS=$T/docs caso A1-solo-documentos 0 "nada que probar" ""
: >"$T/vacio"; SEMAFORO_ARCHIVOS=$T/vacio caso A2-sin-cambios 0 "sin archivos cambiados" ""
printf 'refaccionarias-platform/src/backend/Modulos/Caja/Caja.Api/X.cs\n' >"$T/caja"
SEMAFORO_ARCHIVOS=$T/caja caso A3-archivos-de-caja 0 "PASA" ""
esperados() { python3 "$(dirname "$G")/grupos-ci.py" --archivos "$1" 2>/dev/null | python3 -c 'import json,sys; [print(x["filtro"]) for x in json.load(sys.stdin)]'; }
sale() { while IFS= read -r f; do grep -qF -- "$f" "$T/log" || return 1; done < <(esperados "$1"); [ -n "$(esperados "$1")" ]; }
afirma A3-archivos-de-caja-corre-lo-que-dicta-grupos-ci sale "$T/caja"
printf 'refaccionarias-platform/src/backend/Compartido/X.cs\n' >"$T/todo"
SEMAFORO_ARCHIVOS=$T/todo caso A4-compartido-corre-todos 0 "PASA" ""
afirma A4-compartido-corre-lo-que-dicta-grupos-ci sale "$T/todo"
afirma A4-compartido-incluye-mas-de-un-grupo bash -c '[ "$(grep -c FullyQualifiedName "$1")" -gt 3 ]' _ "$T/log"
# Sello (barrera blanda): se prueba en un clon limpio del HEAD (rama IT-889-x); el guion bajo prueba es el del árbol de trabajo.
CL=$T/IT-889; git clone -q --shared "$(git rev-parse --show-toplevel)" "$CL" 2>/dev/null && git -C "$CL" checkout -q -b herr/IT-889-x
verif() { ( cd "$CL" && PLATAFORMA_TMP="$T/tmp" bash "$G" --verificar-sello "$(git rev-parse HEAD)" "$1" >"$T/motivo" 2>&1 ); }
sello() { rm -rf "$T/tmp/semaforo-pasa"; ( cd "$CL" && STUB_LOG="$T/log" STUB_RC=0 PATH="$T:$PATH" SEMAFORO_FRONTEND="$T/front" PLATAFORMA_TMP="$T/tmp" LOADAVG_FILE="$T/carga-baja" MEMINFO_FILE="$T/mem-ok" SEMAFORO_DOCKER="$T/docker" SEMAFORO_CON_MYSQL="$T/con-mysql" bash "$G" "$@" >"$T/sal" 2>&1 </dev/null ); }
export -f verif; export G CL T
printf 'refaccionarias-platform/src/backend/Modulos/Caja/Caja.Api/X.cs\n' >"$T/pr-caja"; printf 'refaccionarias-platform/src/frontend/aplicacion/src/app/x.ts\n' >"$T/pr-front"
sello Caja;  afirma E1-sello-modulo-cubre-un-pr-de-caja verif "$T/pr-caja"
afirma E1-sello-modulo-no-cubre-pantallas bash -c '! verif "$1"; grep -q "pantallas" "$2"' _ "$T/pr-front" "$T/motivo"
sello Compras; afirma E3-sello-de-compras-no-cubre-caja bash -c '! verif "$1"' _ "$T/pr-caja"
sello frontend; afirma E4-sello-frontend-no-cubre-servidor bash -c '! verif "$1"' _ "$T/pr-caja"
afirma E4-sello-frontend-no-cubre-servidor-motivo grep -q "servidor" "$T/motivo"
sello 'FullyQualifiedName~x'; afirma E5-filtro-trivial-no-sella bash -c '! ls "$1"/semaforo-pasa/* >/dev/null 2>&1' _ "$T/tmp"
rm -rf "$T/tmp/semaforo-pasa"; ( cd "$CL" && STUB_RC=1 STUB_LOG="$T/log" PLATAFORMA_TMP="$T/tmp" LOADAVG_FILE="$T/carga-baja" MEMINFO_FILE="$T/mem-ok" SEMAFORO_DOCKER="$T/docker" SEMAFORO_CON_MYSQL="$T/con-mysql" bash "$G" Caja >/dev/null 2>&1 </dev/null )
afirma E2-sin-sello-si-no-pasa bash -c '! ls "$1"/semaforo-pasa/* >/dev/null 2>&1' _ "$T/tmp"
echo dirty >"$CL/sucio.txt"; sello Caja; afirma E6-arbol-sucio-no-sella bash -c '! ls "$1"/semaforo-pasa/* >/dev/null 2>&1' _ "$T/tmp"; rm -f "$CL/sucio.txt"
sello Caja; afirma E7-docs-solo-lo-cubre-cualquier-sello bash -c 'printf "docs/estado.md\n" >"$1"; verif "$1"' _ "$T/pr-docs"
AS=$(dirname "$G")/antes-de-subir.sh
printf '#!/bin/sh\nexit %s\n' 0 >"$T/sem0"; printf '#!/bin/sh\nexit 1\n' >"$T/sem1"; printf '#!/bin/sh\nexit 3\n' >"$T/sem3"; chmod +x "$T"/sem[013]
printf '[]' >"$T/corridas.json"
for c in "0|0|PASA" "1|1|NO PASA: el semáforo" "3|0|AVISO"; do
  s=${c%%|*}; r=${c#*|}; r=${r%%|*}; txt=${c##*|}
  # sin CORRIDAS_JSON gh sería real: se da una lista vacía por un «gh» de mentira
  printf '#!/bin/sh\necho "[]"\n' >"$T/gh"; chmod +x "$T/gh"
  o=$(PATH="$T:$PATH" SEMAFORO_SCRIPT="$T/sem$s" bash "$AS" ramaX </dev/null 2>&1); rc=$?
  [ "$rc" = "$r" ] && printf '%s' "$o" | grep -qF -- "$txt" && echo "pasa  F1-antes-de-subir con semáforo $s: código $rc" || { echo "FALLA F1-antes-de-subir con semáforo $s: código $rc"; fallas=$((fallas+1)); }
done
echo; [ "$fallas" -eq 0 ] && echo "TODO PASA" || { echo "$fallas FALLAS"; exit 1; }
