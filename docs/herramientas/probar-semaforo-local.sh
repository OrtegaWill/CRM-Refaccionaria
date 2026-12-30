#!/usr/bin/env bash
# Prueba de semaforo-local.sh (IT-889): tabla de casos con docker y MySQL de mentira; no usa Docker real ni la red.
# Uso, desde la raíz del repositorio: docs/herramientas/probar-semaforo-local.sh     Sale con 1 si un caso no da lo esperado.
# Las mutaciones (DEC-110) que deben morir: quitar el filtro por módulo (caso M1-filtro-modulo), ignorar la carga (C2-carga-alta) o la
# memoria (C3-poca-memoria), imprimir la cadena (S1-clave), olvidar detener el contenedor (L1-limpieza).
set -u
G=$(cd "$(dirname "$0")" && pwd)/semaforo-local.sh
T=$(mktemp -d "${TMPDIR:-/tmp}/semaforo-prueba.XXXXXX"); trap 'rm -rf "$T"' EXIT
CLAVE=CLAVE-FALSA-777; fallas=0
# IT-896 punto 3: la IT esperada se deriva igual que el guion (rama, carpeta o «local»), o por SEMAFORO_PRUEBA_IT; no está fija en «IT-891».
IT=${SEMAFORO_PRUEBA_IT:-$(git branch --show-current 2>/dev/null | grep -oE 'IT-[0-9]+' | head -1)}
[ -n "$IT" ] || IT=$(basename "$(git rev-parse --show-toplevel 2>/dev/null)" | grep -oE 'IT-[0-9]+' | head -1); [ -n "$IT" ] || IT=local
BASE=pruebas_$(printf '%s' "$IT" | tr -c 'A-Za-z0-9\n' _)
printf '0.50 0.50 0.50 1/100 1\n' >"$T/carga-baja"; printf '9.50 8.00 7.00 1/100 1\n' >"$T/carga-alta"
printf 'MemAvailable:    8000000 kB\n' >"$T/mem-ok"; printf 'MemAvailable:     900000 kB\n' >"$T/mem-poca"
# Docker de mentira: registra las órdenes (con la cadena enmascarada) y devuelve el resultado que pide STUB_RC.
cat >"$T/docker" <<'D'
#!/usr/bin/env bash
case "$1" in
  info) exit 0 ;;
  ps) case "$*" in *semaforo-*) echo "${STUB_SEMAFOROS:-}" ;; *mysql-pruebas*) echo "${STUB_MYSQL:-}" ;; esac ;;
  exec) echo "exec $*" >>"$STUB_LOG"  # IT-896 punto 7: MySQL de mentira
        case "$*" in *"-mmin"*) a="$*"; b=${a##*mysql/}; b=${b%% *};printf '%s\n' "${STUB_VIEJAS:-}" | grep -qx -- "$b" && echo "/var/lib/mysql/$b" ;;  # IT-911: antigüedad
          *"df -P"*)f=$STUB_DF; [ -f "$f.2" ] && [ -f "$STUB_LOG.dropped" ] && f=$f.2; cat "$f" ;;
          *"count(*)"*) echo "${STUB_CONEX:-0}" ;; *"information_schema.schemata"*) printf '%s' "${STUB_BASES:-}" ;;
          *B=*) a="$*"; echo "drop ${a#*B=}" | cut -d' ' -f1-2 >>"$STUB_LOG"; : >"$STUB_LOG.dropped" ;; esac ;;
  run) [ "${STUB_RUN_FALLA:-}" = 1 ] && exit 1
       echo "run $*" >>"$STUB_LOG"; printenv SEMAFORO_GRUPOS >>"$STUB_LOG"; echo "env-cadena=$(printenv PLATAFORMA_MYSQL_PRUEBAS | sed -E 's/(Password|Pwd) *=[^;]*/\1=***/Ig')" >>"$STUB_LOG"
       # IT-890: la cadena debe llegar por un archivo montado de solo lectura; el stub anota su modo y su contenido enmascarado.
       for a in "$@"; do case $a in *:/run/cadena:ro) f=${a%%:/run/cadena:ro}; echo "cadena-modo $(ls -l "$f" | cut -c1-10)" >>"$STUB_LOG"; echo "cadena-archivo $f" >>"$STUB_LOG"
         sed -E 's/(Password|Pwd) *=[^;]*/\1=***/Ig' "$f" >>"$STUB_LOG"; echo >>"$STUB_LOG" ;; esac; done
       if [ "${STUB_CADENA_VACIA:-}" = 1 ]; then  # IT-891: ejecuta de verdad la guarda de adentro, con /run/cadena apuntando a un archivo vacío
         for a in "$@"; do case $a in *'[ -s /run/cadena ]'*) bash -c "${a//\/run\/cadena//dev/null}" >"$STUB_OUT" 2>&1; echo $? >"$STUB_OUT.rc" ;; esac; done
       fi
       if [ -n "${STUB_DOTNET:-}" ]; then  # IT-1175: ejecuta de verdad los pasos de adentro con un «dotnet» de mentira
         for a in "$@"; do case $a in *'Pruebas/Integracion'*) c=${a#*$'\n'}; rm -rf "$STUB_OUT.trx"; PATH="$STUB_DOTNET:$PATH" STUB_TRXDIR="$STUB_OUT.trx" bash -c "set -u; ${c//\/tmp\/trx/$STUB_OUT.trx}" >"$STUB_OUT" 2>&1; echo $? >"$STUB_OUT.rc" ;; esac; done
       fi
       echo stubcid ;;
  logs) [ -z "${STUB_CADENA_VACIA:-}${STUB_DOTNET:-}" ] || { cat "$STUB_OUT"; exit 0; }
        if [ "$STUB_RC" = 0 ]; then echo "OK build -warnaserror"; else echo "FALLA build -warnaserror"; [ -z "${STUB_LLENO:-}" ] || echo "The table 'indexes' is full"; fi; [ -z "${STUB_ESPERA:-}" ] || sleep 30 ;;
  wait) [ -z "${STUB_CADENA_VACIA:-}${STUB_DOTNET:-}" ] || { cat "$STUB_OUT.rc"; exit 0; }
        [ -z "${STUB_ESPERA:-}" ] || sleep 30; echo "${STUB_RC:-0}" ;;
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
afirma P1-cadena-no-va-en-las-ordenes bash -c '! grep -qE -- "run .*(-e PLATAFORMA_MYSQL_PRUEBAS|-e PLATAFORMA_DEMO_MYSQL|Password)" "$1"' _ "$T/log"
# IT-890 punto 3: la cadena va por archivo 600 de solo lectura, y se borra al terminar (también si falla).
afirma I3-cadena-por-archivo-montado-ro grep -qE -- 'run .* -v [^ ]*/cadena\.[^ ]*:/run/cadena:ro' "$T/log"
afirma I3-archivo-de-cadena-modo-600 grep -qx 'cadena-modo -rw-------' "$T/log"
afirma I3-el-archivo-trae-la-base-de-la-iteracion grep -q "Database=$BASE" "$T/log"
afirma I3-el-entorno-del-docker-no-trae-la-cadena grep -qx 'env-cadena=' "$T/log"
afirma I3-archivo-borrado-al-terminar bash -c '! ls "$1"/cadena.* >/dev/null 2>&1' _ "$T/tmp"
afirma L1-run-lleva-nombre-unico-con-sufijo-aleatorio grep -qE "^run .* --name semaforo-$IT-[0-9]+-[A-Za-z0-9]{6} " "$T/log"
afirma L1-limpieza-por-nombre-unico grep -qE "^rm -f semaforo-$IT-[0-9]+-[A-Za-z0-9]{6}$" "$T/log"
# IT-896 punto 1: dos corridas con el mismo pid reciclado no comparten nombre (el sufijo cambia por corrida).
n1=$(grep -oE -- '--name [^ ]+' "$T/log" | head -1); caso L1b-segunda-corrida 0 - Caja; n2=$(grep -oE -- '--name [^ ]+' "$T/log" | head -1)
afirma L1-el-nombre-cambia-entre-corridas bash -c '[ -n "$1" ] && [ "$1" != "$2" ]' _ "$n1" "$n2"
afirma P1-base-por-iteracion grep -q "Database=$BASE" "$T/log"
if [ "$(uname)" = Darwin ]; then afirma P1-anfitrion-en-mac grep -q 'Server=host.docker.internal' "$T/log"; else afirma P1-red-anfitrion-en-linux grep -q -- '--network host' "$T/log"; fi
STUB_RC=1 caso N1-no-pasa 1 "NO PASA:" Caja
afirma L1-limpieza-tambien-si-falla grep -qE "^rm -f semaforo-$IT-[0-9]+-[A-Za-z0-9]{6}$" "$T/log"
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
STUB_RUN_FALLA=1 caso I3-run-falla 5 "no arrancó el contenedor" Caja
afirma I3-archivo-borrado-si-run-falla bash -c '! ls "$1"/cadena.* >/dev/null 2>&1' _ "$T/tmp"
# ---- IT-891 punto 1: la cadena no llega al contenedor (archivo vacío adentro) => código 5 con el motivo, no «NO PASA» ni error de conexión ----
STUB_OUT=$T/dentro STUB_CADENA_VACIA=1 caso V1-cadena-no-llego-al-contenedor 5 "la cadena no llegó al contenedor" Caja
# ---- IT-1175: si no corre ninguna prueba de integración no hay PASA. Los .trx simulados traen Counters; el texto de consola no cuenta. ----
mkdir -p "$T/dn"; cat >"$T/dn/dotnet" <<'D'
#!/usr/bin/env bash
case "$*" in "test Pruebas/Integracion"*) ;; *) exit 0 ;; esac
n=0; case "$*" in *"${STUB_CON:-ninguno-empareja}"*) n=3 ;; esac
while [ $# -gt 0 ]; do case $1 in --logger) l=${2#*LogFileName=} ;; --results-directory) d=$2 ;; esac; shift; done
echo "No test matches the given testcase filter / Ninguna prueba coincide"
[ -n "${STUB_SIN_TRX:-}" ] || { mkdir -p "$d"; printf '<ResultSummary>\n  <Counters total="%s" executed="%s" passed="%s" failed="0" />\n</ResultSummary>\n' "$n" "$n" "$n" >"$d/$l"; }
exit "${STUB_DOTNET_RC:-0}"
D
chmod +x "$T/dn/dotnet"; export STUB_OUT=$T/dentro-z
STUB_DOTNET=$T/dn caso Z1-filtro-sin-coincidencias 1 "usa 'FullyQualifiedName~Clase'" '~Clase'
STUB_DOTNET=$T/dn STUB_SIN_TRX=1 caso Z2-sin-trx-cuenta-cero 1 "no corrió ninguna prueba" 'FullyQualifiedName~Nada'
STUB_DOTNET=$T/dn STUB_CON=Clase caso Z3-filtro-con-coincidencias 0 "PASA:" 'FullyQualifiedName~Clase'
STUB_DOTNET=$T/dn STUB_CON=Integracion.Caja. SEMAFORO_ARCHIVOS=$T/todo caso Z4-basta-un-grupo-con-pruebas 0 "PASA:" ""
STUB_DOTNET=$T/dn SEMAFORO_ARCHIVOS=$T/todo caso Z5-todos-los-grupos-en-cero 1 "no corrió ninguna prueba" ""
STUB_DOTNET=$T/dn STUB_DOTNET_RC=1 caso Z6-falla-de-prueba-sigue-siendo-falla 1 "NO PASA: falló" Caja
unset STUB_OUT
# ---- IT-891 punto 2: el arranque barre cadena.* de más de 1 hora, deja las recientes y avisa de contenedores semaforo-* ----
mkdir -p "$T/tmp"; : >"$T/tmp/cadena.vieja"; : >"$T/tmp/cadena.nueva"; python3 -c 'import os,sys,time; t=time.time()-7200; os.utime(sys.argv[1],(t,t)); t=time.time()-1800; os.utime(sys.argv[2],(t,t))' "$T/tmp/cadena.vieja" "$T/tmp/cadena.nueva"
caso K1-barrido-al-arrancar 0 - Caja
afirma K1-borra-cadena-vieja bash -c '[ ! -e "$1/cadena.vieja" ]' _ "$T/tmp"
afirma K1-deja-cadena-reciente test -e "$T/tmp/cadena.nueva"
# IT-896 punto 5: con un contenedor semaforo-* en marcha no se barre nada y se avisa (IT-891 punto 4: el aviso se afirma).
: >"$T/tmp/cadena.vieja"; python3 -c 'import os,sys,time; t=time.time()-7200; os.utime(sys.argv[1],(t,t))' "$T/tmp/cadena.vieja"
STUB_SEMAFOROS=abc123 caso K2-aviso-de-contenedores-semaforo 0 "AVISO: hay contenedores semaforo-* en marcha" Caja
afirma K2-con-contenedor-en-marcha-no-barre test -e "$T/tmp/cadena.vieja"
afirma K2-no-toca-contenedores-ajenos bash -c '! grep -qE "^rm -f semaforo-abc" "$1"' _ "$T/log"
rm -f "$T/tmp/cadena.vieja"
# ---- IT-896 punto 7: MySQL de pruebas lleno. Solo se borran bases pl_<hash> sin conexiones y sin otro trabajo pesado ----
echo 80 >"$T/df80"; echo 10 >"$T/df10"; echo 99 >"$T/df99"
MB=$(printf 'pl_0123abcd_x\npl_deadbeef\n')
mysql() { STUB_MYSQL=1 STUB_DF="$T/$1" STUB_BASES=${STUB_BASES-$MB} STUB_VIEJAS=${STUB_VIEJAS-$MB} caso "$2" "$3" "$4" Caja; }
mysql df10 Q0-bajo-70-no-avisa-ni-borra 0 - ; afirma Q0-no-borra-con-poco-uso bash -c '! grep -q "^drop" "$1"' _ "$T/log"
afirma Q0-no-avisa-con-poco-uso bash -c '! printf "%s" "$1" | grep -q "AVISO: el disco"' _ "$SAL"
rm -f "$T/log.dropped"; mysql df80 Q1-avisa-sobre-70-y-lista 0 "AVISO: el disco de datos del MySQL de pruebas"
afirma Q1-lista-antes-de-borrar bash -c 'printf "%s" "$1" | grep -q "huérfanas a borrar.*pl_0123abcd_x.*pl_deadbeef"' _ "$SAL"
afirma Q1-borra-las-dos-pl bash -c '[ "$(grep -c "^drop" "$1")" = 2 ] && grep -q "^drop pl_0123abcd_x" "$1" && grep -q "^drop pl_deadbeef" "$1"' _ "$T/log"
rm -f "$T/log.dropped"; STUB_BASES=$(printf 'pruebas_IT_1\nmysql\nplx_1234abcd\nPL_0123abcd\npl_0123abcd_x\n') mysql df80 Q2-solo-borra-pl-hash 0 -
afirma Q2-no-borra-bases-que-no-son-pl-hash bash -c '[ "$(grep -c "^drop" "$1")" = 1 ] && grep -q "^drop pl_0123abcd_x" "$1"' _ "$T/log"
rm -f "$T/log.dropped"; STUB_CONEX=3 mysql df80 Q3-con-conexiones-no-borra 0 "conexiones activas"
afirma Q3-no-borra-con-conexiones bash -c '! grep -q "^drop" "$1"' _ "$T/log"
# otro agente corriendo: otro turno de pesado.sh ocupado => no se borra
python3 -I "$(dirname "$G")/candado.py" -n "$T/tmp/pesado2.lock" sleep 60 & ag=$!; sleep 1
rm -f "$T/log.dropped"; mysql df80 Q4-otro-agente-no-borra 0 "otro trabajo pesado en curso"
afirma Q4-no-borra-con-otro-agente bash -c '! grep -q "^drop" "$1"' _ "$T/log"
kill "$ag" 2>/dev/null; wait "$ag" 2>/dev/null
# sigue lleno tras limpiar => 5, sin contenedor de integración
rm -f "$T/log.dropped"; mysql df99 Q5-sigue-lleno-sale-5 5 "NO VERIFICADO: MySQL de pruebas lleno"
afirma Q5-no-arranca-integracion-si-esta-lleno bash -c '! grep -q "^run " "$1"' _ "$T/log"
# la prueba falla con «table is full» => 5, no NO PASA
rm -f "$T/log.dropped"; STUB_LLENO=1 STUB_RC=1 caso Q6-table-is-full-es-5-no-NO-PASA 5 "NO VERIFICADO: MySQL de pruebas lleno" Caja
afirma Q6-no-dice-NO-PASA bash -c '! printf "%s" "$1" | grep -q "^NO PASA"' _ "$SAL"
# sin contenedor MySQL conocido no se hace nada
caso Q7-sin-contenedor-mysql 0 - Caja; afirma Q7-sin-contenedor-no-ejecuta-exec bash -c '! grep -q "^exec" "$1"' _ "$T/log"
# IT-911 punto 2: sin conexiones pero de menos de 10 minutos => no se borra (una corrida recién creada aún no conectó)
rm -f "$T/log.dropped"; STUB_VIEJAS=pl_deadbeef mysql df80 Q8-base-reciente-no-se-borra 0 "menos de 10 minutos"
afirma Q8-solo-borra-la-antigua bash -c '[ "$(grep -c "^drop" "$1")" = 1 ] && grep -q "^drop pl_deadbeef" "$1"' _ "$T/log"
rm -f "$T/log.dropped"; STUB_VIEJAS= mysql df80 Q9-sin-antiguedad-medible-no-borra 0 "no la borro"
afirma Q9-no-borra-sin-antiguedad bash -c '! grep -q "^drop" "$1"' _ "$T/log"
# IT-911 punto 1: con «bash -x» la cadena de conexión no sale por la salida (la prueba exige que el rastreo sí esté activo)
afirma S2-bash-x-no-imprime-la-cadena bash -c 'PLATAFORMA_MYSQL_PRUEBAS="Server=127.0.0.1;Port=3306;User=root;Password=$2;Database=x" PLATAFORMA_TMP="$3" SEMAFORO_DOCKER="$4" STUB_LOG="$5" STUB_RC=0 bash -x "$1" --interno 1 0 "" "$7" >"$6" 2>&1 </dev/null; r=$?; [ $r = 0 ] && grep -q "^+ " "$6" && ! grep -qF "$2" "$6"' _ "$G" "$CLAVE" "$T/tmp" "$T/docker" "$T/log" "$T/x.out" "$T/sal-x"
# ---- IT-891 punto 3: .env de otro dueño (un archivo de root) se dice, no «Falta PLATAFORMA_MYSQL_PRUEBAS» ----
CM=$(dirname "$G")/con-mysql-pruebas.sh
w3() { if [ "$(id -u)" = 0 ]; then echo "salta $1: eres root (IT-896 punto 2: un archivo de root es tuyo; la prueba no tiene sentido)"; else afirma "$@"; fi; }
w3 W3-env-de-otro-dueno-se-dice bash -c 'HOME="$1/casa" PLATAFORMA_MYSQL_PRUEBAS= PLATAFORMA_MYSQL_ENV=/etc/hosts PLATAFORMA_TMP="$1" bash "$2" true >/dev/null 2>"$3"; r=$?; [ $r = 2 ] && grep -q "es de otro dueño" "$3" && ! grep -q "Falta PLATAFORMA" "$3"' _ "$T/tmp" "$CM" "$T/err-dueno"
afirma W3-env-propio-se-usa bash -c 'printf "PLATAFORMA_MYSQL_PRUEBAS=x\n" >"$1/ok.env"; PLATAFORMA_MYSQL_PRUEBAS= PLATAFORMA_MYSQL_ENV="$1/ok.env" PLATAFORMA_TMP="$1" bash "$2" printenv PLATAFORMA_MYSQL_PRUEBAS | grep -qx x' _ "$T/tmp" "$CM"
# ---- IT-890 punto 4: el trap está antes del docker run y detiene lo propio (contenedor por id, archivo, logs) con TERM ----
rm -rf "$T/tmp"/cadena.*; : >"$T/log"
( STUB_ESPERA=1 STUB_LOG="$T/log" STUB_RC=0 PLATAFORMA_TMP="$T/tmp" LOADAVG_FILE="$T/carga-baja" MEMINFO_FILE="$T/mem-ok" SEMAFORO_DOCKER="$T/docker" SEMAFORO_CON_MYSQL="$T/con-mysql" bash "$G" Caja >"$T/sal-term" 2>&1 </dev/null ) & bg=$!
for i in 1 2 3 4 5 6 7 8 9 10; do grep -q '^run ' "$T/log" 2>/dev/null && break; sleep 1; done
# el hijo «--interno» de ESTA corrida (su línea de órdenes lleva la ruta de nuestro temporal), no el de nadie más
pid=$(ps -axo pid=,command= | grep -E -- "^ *[0-9]+ bash [^ ]*semaforo-local.sh --interno" | grep -F -- "$T/tmp" | awk 'NR==1{print $1}')
afirma T4-hay-hijo-interno test -n "$pid"
[ -z "$pid" ] || kill -TERM "$pid"; sleep 3
afirma T4-term-detiene-el-contenedor-propio-por-nombre grep -qE "^rm -f semaforo-$IT-[0-9]+-[A-Za-z0-9]{6}$" "$T/log"
afirma T4-term-borra-el-archivo-de-cadena bash -c '! ls "$1"/cadena.* >/dev/null 2>&1' _ "$T/tmp"
kill "$bg" 2>/dev/null; wait "$bg" 2>/dev/null; pkill -f -- "$T/docker logs" 2>/dev/null
# ---- IT-890 punto 4: carpetas con espacios o comodines no se parten ni se expanden (corre la app completa) ----
F=refaccionarias-platform/src/frontend/aplicacion
printf '%s/src/app/normal/x.ts\n' "$F" >"$T/f-normal"; printf '%s/src/app/mi carpeta/x.ts\n' "$F" >"$T/f-espacio"; printf '%s/src/app/*/x.ts\n' "$F" >"$T/f-glob"
SEMAFORO_SECO=1 SEMAFORO_ARCHIVOS=$T/f-normal caso G0-carpeta-normal-acota 0 "--include=src/app/normal/**/*.spec.ts" ""
SEMAFORO_SECO=1 SEMAFORO_ARCHIVOS=$T/f-espacio caso G1-carpeta-con-espacio 0 "aplicacion: + palabras del giro" ""
afirma G1-sin-include-partido bash -c '! printf "%s" "$1" | grep -q -- "--include"' _ "$SAL"
SEMAFORO_SECO=1 SEMAFORO_ARCHIVOS=$T/f-glob caso G2-carpeta-con-comodin 0 "aplicacion: + palabras del giro" ""
afirma G2-sin-include-expandido bash -c '! printf "%s" "$1" | grep -q -- "--include"' _ "$SAL"
# ---- IT-890 punto 1: entorno.sh con la carpeta temporal ----
EN=$(dirname "$G")/entorno.sh
mkdir -p "$T/abierta"; chmod 777 "$T/abierta"
afirma E-tmp-propia-queda-en-700 bash -c 'PLATAFORMA_TMP="$1" bash -c ". \"$2\"" && [ "$(ls -ld "$1" | cut -c1-10)" = drwx------ ]' _ "$T/abierta" "$EN"
# IT-891 punto 6: se afirma también el estado de salida (1), no solo el texto.
w3 E-tmp-ajena-se-rechaza bash -c 'PLATAFORMA_TMP=/ bash -c ". \"$1\"" 2>"$2"; [ $? = 1 ] && grep -q "no es una carpeta tuya" "$2"' _ "$EN" "$T/err-ajena"
mkdir -p "$T/real"; ln -s "$T/real" "$T/enlace"
afirma E-tmp-enlace-se-rechaza bash -c 'PLATAFORMA_TMP="$1" bash -c ". \"$2\"" 2>"$3"; [ $? = 1 ] && grep -q "no es una carpeta tuya" "$3"' _ "$T/enlace" "$EN" "$T/err-enlace"
# ---- IT-890 punto 2: listo-pr.sh falla cerrado si gh no da la lista de archivos del PR (gh y sleep de mentira) ----
mkdir -p "$T/lp"; LP=$(dirname "$G")/listo-pr.sh
printf '#!/bin/sh\ncase "$*" in *files*) exit 1 ;; *node_id*) echo ID ;; *head.sha*) echo abc1234 ;; *.draft*) echo true ;; *) echo ;; esac\n' >"$T/lp/gh"
printf '#!/bin/sh\nexit 0\n' >"$T/lp/sleep"; chmod +x "$T/lp/gh" "$T/lp/sleep"
lp() { PATH="$T/lp:$PATH" PLATAFORMA_TMP="$T/tmp" bash "$LP" 1 >"$T/lp/sal" 2>&1 </dev/null; }
export -f lp; export LP
afirma L2-sin-lista-de-archivos-es-no-listo bash -c 'lp; r=$?; [ $r = 1 ] && grep -q "NO LISTO: no pude leer la lista" "$1"' _ "$T/lp/sal"
printf '#!/bin/sh\ncase "$*" in *files*) exit 0 ;; *node_id*) echo ID ;; *head.sha*) echo abc1234 ;; *.draft*) echo true ;; *) echo ;; esac\n' >"$T/lp/gh"
afirma L2-lista-vacia-es-no-listo bash -c 'lp; r=$?; [ $r = 1 ] && grep -q "NO LISTO: no pude leer la lista" "$1"' _ "$T/lp/sal"
# ---- IT-891 punto 5: sin gh dice que falta gh (PATH con solo lo que entorno.sh necesita) ----
mkdir -p "$T/sg"; for c in uname mkdir chmod git sed dirname id; do ln -sf "$(command -v $c)" "$T/sg/$c"; done
afirma L3-sin-gh-dice-que-falta-gh bash -c 'PATH="$1" PLATAFORMA_TMP="$2" "$3" "$4" 1 >"$5" 2>&1 </dev/null; r=$?; [ $r = 1 ] && grep -q "no encuentro «gh»" "$5" && ! grep -q "no pude leer la lista" "$5"' _ "$T/sg" "$T/tmp" "$(command -v bash)" "$LP" "$T/sg/sal"
echo; [ "$fallas" -eq 0 ] && echo "TODO PASA" || { echo "$fallas FALLAS"; exit 1; }
