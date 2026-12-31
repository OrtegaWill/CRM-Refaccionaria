#!/usr/bin/env bash
# IT-1278: el instalador comprueba con ldd también el cliente mysql (y mysqldump), no solo mysqld, y nombra las bibliotecas que faltan (bibliotecas_faltantes,
# lib/comun.sh). No necesita administrador, MySQL ni internet: ldd se simula con una función; no toca el sistema.
set -euo pipefail
INST="$(cd "$(dirname "$(readlink -f "$0")")/.." && pwd)"
T="$(mktemp -d)"; trap 'rm -rf "$T"' EXIT
FALLAS=0
pasa() { echo "PASA   $*"; }
falla() { echo "FALLA  $*" >&2; FALLAS=$((FALLAS + 1)); }
ARCHIVO_REGISTRO=""
# shellcheck source=../linux/lib/comun.sh
. "$INST/linux/lib/comun.sh"
declare -F bibliotecas_faltantes > /dev/null || bibliotecas_faltantes() { :; }

# Una carpeta de MySQL de mentira: cada programa trae, en su archivo, las líneas que el ldd simulado devolverá.
carpeta() {  # nombre  «programa=biblioteca,biblioteca»...
  local d="$T/$1"; shift; mkdir -p "$d/bin"
  local a p bs
  for a in "$@"; do p="${a%%=*}"; bs="${a#*=}"; : > "$d/bin/$p"; [ -z "$bs" ] || tr ',' '\n' <<< "$bs" > "$d/bin/$p"; done
  printf '%s' "$d"
}
ldd() {
  while read -r b; do [ -z "$b" ] || printf '\t%s => not found\n' "$b"; done < "$1"
  printf '\tlibc.so.6 => /lib/x86_64-linux-gnu/libc.so.6 (0x0000)\n'
}
faltan() { ( set -euo pipefail; bibliotecas_faltantes "$1" ) 2>&1; }

d="$(carpeta completa mysqld= mysql= mysqldump=)"; r="$(faltan "$d")"
if [ -z "$r" ]; then pasa "AC-1278-2 con todo en su sitio no dice nada"; else falla "AC-1278-2 no debía faltar nada: «$r»"; fi

d="$(carpeta soloCliente mysqld= mysql=libncurses.so.6)"; r="$(faltan "$d")"
if [ "$r" = libncurses.so.6 ]; then pasa "AC-1278-1 falta una biblioteca solo del cliente mysql y se nombra"; else falla "AC-1278-1 debía decir libncurses.so.6 (dijo «$r»)"; fi

d="$(carpeta soloServidor mysqld=libaio.so.1 mysql=)"; r="$(faltan "$d")"
if [ "$r" = libaio.so.1 ]; then pasa "AC-1278-1 falta una biblioteca solo del servidor y se nombra"; else falla "AC-1278-1 debía decir libaio.so.1 (dijo «$r»)"; fi

d="$(carpeta varias mysqld=libnuma.so.1,libaio.so.1 mysql=libaio.so.1,libncurses.so.6 mysqldump=libncurses.so.6)"; r="$(faltan "$d")"
if [ "$r" = "libaio.so.1 libncurses.so.6 libnuma.so.1" ]; then pasa "AC-1278-1 las de varios programas salen una sola vez y en orden"; else falla "AC-1278-1 salió «$r»"; fi

d="$(carpeta sinDump mysqld= mysql=libncurses.so.6)"; r="$(faltan "$d")"
if [ "$r" = libncurses.so.6 ]; then pasa "un programa que el paquete no trae (mysqldump) se ignora"; else falla "mysqldump ausente no debía afectar (dijo «$r»)"; fi

mkdir -p "$T/vacia"; r="$(faltan "$T/vacia")"
if [ -z "$r" ]; then pasa "una carpeta sin bin/ no dice nada ni falla"; else falla "carpeta vacía: «$r»"; fi

# Los dos instaladores la usan y la comprobación va antes de inicializar MySQL (antes del primer uso del cliente).
for f in linux/instalar.sh central/lib/central.sh; do
  llamada="$(grep -n 'bibliotecas_faltantes "\$mdir"' "$INST/$f" | head -1 | cut -d: -f1 || true)"
  inicio="$(grep -n 'Inicializando la base\|--initialize' "$INST/$f" | head -1 | cut -d: -f1 || true)"
  if [ -n "$llamada" ] && [ -n "$inicio" ] && [ "$llamada" -lt "$inicio" ]; then pasa "AC-1278-1 $f comprueba antes de inicializar (línea $llamada < $inicio)"
  else falla "AC-1278-1 $f debía llamar bibliotecas_faltantes antes de inicializar (llamada=${llamada:-ninguna}, inicio=${inicio:-ninguno})"; fi
  if grep -q 'ldd "\$mdir/bin/mysqld"' "$INST/$f"; then falla "$f aún comprueba solo mysqld"; else pasa "$f ya no comprueba solo mysqld"; fi
done
[ "$FALLAS" -eq 0 ] || { echo "$FALLAS comprobaciones fallaron" >&2; exit 1; }
