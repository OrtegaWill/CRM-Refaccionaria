#!/usr/bin/env bash
# IT-1269: en Ubuntu 24.04 o más nuevo el paquete libaio1t64 trae libaio.so.1t64 y MySQL pide libaio.so.1; los instaladores de la sucursal y del
# central crean ese enlace (enlazar_libaio, lib/comun.sh) y no instalan paquetes.
# Uso: probar-libaio-linux.sh             casos con carpetas temporales y comprobaciones de los guiones; no necesita administrador ni toca el sistema.
#      probar-libaio-linux.sh --sistema   sobre la carpeta real del sistema, con libaio1t64 ya instalado; solo en un contenedor o en una VM desechable.
set -euo pipefail
INST="$(cd "$(dirname "$(readlink -f "$0")")/.." && pwd)"
T="$(mktemp -d)"; trap 'rm -rf "$T"' EXIT
FALLAS=0
pasa() { echo "PASA   $*"; }
falla() { echo "FALLA  $*" >&2; FALLAS=$((FALLAS + 1)); }
terminar() { [ "$FALLAS" -eq 0 ] || { echo "$FALLAS comprobaciones fallaron" >&2; exit 1; }; exit 0; }
ARCHIVO_REGISTRO=""
# shellcheck source=../linux/lib/comun.sh
. "$INST/linux/lib/comun.sh"
# Sin la función, cada caso falla por su comprobación y no por «command not found».
declare -F enlazar_libaio > /dev/null || enlazar_libaio() { :; }
# enlazar ARGS...: la llama como el instalador (set -e) y deja el código en RC.
enlazar() { RC=0; ( set -euo pipefail; enlazar_libaio "$@" ) > "$T/salida.txt" 2>&1 || RC=$?; }

if [ "${1:-}" = --sistema ]; then
  [ -e /.dockerenv ] || [ "${PLATAFORMA_VM_DESECHABLE:-}" = 1 ] || { echo "--sistema cambia /usr/lib: use un contenedor o PLATAFORMA_VM_DESECHABLE=1." >&2; exit 2; }
  D=/usr/lib/x86_64-linux-gnu
  # El cargador del sistema la busca por su nombre, como hará con mysqld.
  cargador_la_ve() { [[ "$(LD_PRELOAD=libaio.so.1 /bin/true 2>&1)" != *libaio.so.1* ]]; }
  [ -e "$D/libaio.so.1t64" ] || { echo "Falta $D/libaio.so.1t64: instale libaio1t64 antes de esta prueba." >&2; exit 2; }
  if [ ! -e "$D/libaio.so.1" ] && [ ! -L "$D/libaio.so.1" ] && ! cargador_la_ve; then pasa "AC-1269-8 el paquete no trae libaio.so.1 y el cargador no la encuentra"
  else falla "AC-1269-8 el sistema debía empezar sin libaio.so.1"; fi
  enlazar
  if [ "$RC" -eq 0 ] && [ "$(readlink "$D/libaio.so.1" || true)" = libaio.so.1t64 ] && cargador_la_ve; then pasa "AC-1269-8 el enlace queda creado y el cargador encuentra libaio.so.1"
  else falla "AC-1269-8 libaio.so.1 debía quedar resuelta (salió $RC)"; fi
  terminar
fi
[ $# -eq 0 ] || { echo "Opción no reconocida: $1" >&2; exit 2; }

# ---------------------------------------------------------------- la función
d="$T/falta"; mkdir "$d"; echo real > "$d/libaio.so.1t64"; enlazar "$d"
if [ "$RC" -eq 0 ] && [ "$(readlink "$d/libaio.so.1" || true)" = libaio.so.1t64 ] && [ "$(cat "$d/libaio.so.1")" = real ]; then pasa "AC-1269-1 crea el enlace relativo"
else falla "AC-1269-1 debía quedar libaio.so.1 -> libaio.so.1t64 (salió $RC)"; fi

enlazar "$d"
if [ "$RC" -eq 0 ]; then pasa "AC-1269-2 llamarla dos veces sale 0"; else falla "AC-1269-2 la segunda llamada salió $RC"; fi
d="$T/archivo"; mkdir "$d"; echo real > "$d/libaio.so.1t64"; echo propio > "$d/libaio.so.1"; enlazar "$d"
if [ "$RC" -eq 0 ] && [ ! -L "$d/libaio.so.1" ] && [ "$(cat "$d/libaio.so.1")" = propio ]; then pasa "AC-1269-2 un archivo libaio.so.1 queda intacto"
else falla "AC-1269-2 cambió un archivo libaio.so.1 que ya existía (salió $RC)"; fi
d="$T/otro"; mkdir "$d"; echo real > "$d/libaio.so.1t64"; echo otra > "$d/libaio.so.1.0.1"; ln -s libaio.so.1.0.1 "$d/libaio.so.1"; enlazar "$d"
if [ "$RC" -eq 0 ] && [ "$(readlink "$d/libaio.so.1")" = libaio.so.1.0.1 ]; then pasa "AC-1269-2 un enlace a otra biblioteca queda intacto"
else falla "AC-1269-2 cambió un enlace libaio.so.1 que ya existía (salió $RC)"; fi

d="$T/vacia"; mkdir "$d"; enlazar "$d"
if [ "$RC" -eq 0 ] && [ -z "$(ls -A "$d")" ]; then pasa "AC-1269-3 sin libaio.so.1t64 no crea nada"; else falla "AC-1269-3 sin libaio.so.1t64 no debía crear nada (salió $RC)"; fi
enlazar "$T/no-existe"
if [ "$RC" -eq 0 ] && [ ! -e "$T/no-existe" ]; then pasa "AC-1269-3 sin la carpeta sale 0"; else falla "AC-1269-3 sin la carpeta debía salir 0 (salió $RC)"; fi

d="$T/colgando"; mkdir "$d"; echo real > "$d/libaio.so.1t64"; ln -s no-existe "$d/libaio.so.1"; enlazar "$d"
if [ "$RC" -eq 0 ] && [ "$(readlink "$d/libaio.so.1")" = no-existe ]; then pasa "AC-1269-4 un enlace colgando queda intacto"; else falla "AC-1269-4 cambió un enlace colgando (salió $RC)"; fi

d="$T/sin-permiso"; mkdir "$d"; echo real > "$d/libaio.so.1t64"
RC=0; ( ln() { return 1; }; set -euo pipefail; enlazar_libaio "$d" ) > "$T/salida.txt" 2>&1 || RC=$?
if [ "$RC" -eq 0 ]; then pasa "si no puede crear el enlace sale 0 (el ldd de después da el mensaje)"; else falla "si no puede crear el enlace debía salir 0 (salió $RC)"; fi

# ---------------------------------------------------------------- los instaladores
# La llamada va una sola vez, en el bloque de --mysql instalar y antes de instalar_mysql_local (nunca dentro de esa función).
llamada_en_su_sitio() {
  [ "$(grep -cE '^[[:space:]]*enlazar_libaio([[:space:]]|$)' "$1")" -eq 1 ] || return 1
  awk '/^if \[ "\$MYSQL_MODO" = instalar \]; then$/ {b=1; e=0; next} b && /^(else|fi)$/ {b=0} b && /^  enlazar_libaio$/ {e=1} b && /^  instalar_mysql_local$/ && e {bien=1} END {exit !bien}' "$1"
}
if llamada_en_su_sitio "$INST/linux/instalar.sh"; then pasa "AC-1269-5 la sucursal crea el enlace antes de instalar MySQL"; else falla "AC-1269-5 linux/instalar.sh debe llamar enlazar_libaio antes de instalar_mysql_local"; fi
if llamada_en_su_sitio "$INST/central/instalar.sh"; then pasa "AC-1269-6 el central crea el enlace antes de instalar MySQL"; else falla "AC-1269-6 central/instalar.sh debe llamar enlazar_libaio antes de instalar_mysql_local"; fi

# mensaje_con ARCHIVO TEXTO...: el mensaje de bibliotecas faltantes trae cada texto.
mensaje_con() {
  local m t; m="$(grep -F 'A MySQL le faltan bibliotecas del sistema' "$1")"; shift
  for t in "$@"; do grep -qF -- "$t" <<< "$m" || { echo "  al mensaje le falta «${t}»" >&2; return 1; }; done
}
TEXTOS=("no instala paquetes" "apt-get install -y libaio1t64 libnuma1" "libaio1 libnuma1" "lo crea el instalador")
if mensaje_con "$INST/linux/instalar.sh" "${TEXTOS[@]}"; then pasa "AC-1269-7 el mensaje de la sucursal dice qué instalar y quién crea el enlace"; else falla "AC-1269-7 mensaje de linux/instalar.sh"; fi
if mensaje_con "$INST/central/lib/central.sh" "${TEXTOS[@]}"; then pasa "AC-1269-12 el mensaje del central dice qué instalar y quién crea el enlace"; else falla "AC-1269-12 mensaje de central/lib/central.sh"; fi
terminar
