#!/usr/bin/env bash
# Antes de lanzar un trabajo pesado (DEC-180). Solo lee; no cambia nada.
# No pasa si la carga de 1 o de 5 minutos supera CARGA_MAX (8), si hay menos de MEM_MIN_MB (2048) disponibles
# o si las filas de pruebas están ocupadas (dos en Linux, DEC-105; una en la Mac).
# Uso: antes-de-lanzar.sh
# Variables: CARGA_MAX, MEM_MIN_MB, LOCK_DIR (la de entorno.sh), LOADAVG_FILE y MEMINFO_FILE (para probar sin tocar el sistema).
# Sale con 0 si pasa y con 1 si no pasa.
set -u
. "$(dirname "$0")/entorno.sh"
# En la Mac el mínimo es el 30 % de 16 GB (docs/cola-de-trabajo.md).
if [ "$(uname)" = Darwin ]; then min_def=4900; else min_def=2048; fi
carga_max=${CARGA_MAX:-8}; mem_min=${MEM_MIN_MB:-$min_def}; dir=${LOCK_DIR:-$tmp}
read -r c1 c5 <<<"$(carga)"
[ -n "${c1:-}" ] || { echo "NO PASA: no se pudo leer la carga"; exit 1; }
mem=$(memoria_mb)
malos=()
awk -v a="$c1" -v b="$c5" -v m="$carga_max" 'BEGIN{exit !(a>m || b>m)}' && malos+=("carga $c1 (1 min) o $c5 (5 min) mayor que $carga_max")
[ "${mem:-0}" -ge "$mem_min" ] || malos+=("memoria disponible ${mem:-?} MB, menos de $mem_min MB")
ocupadas=0
for n in $(seq 1 "$filas"); do
  if [ "$n" -eq 1 ]; then f=$dir/pruebas.lock; else f=$dir/pruebas$n.lock; fi
  # Si el archivo no existe, la fila está libre.
  if [ -e "$f" ] && ! candado -n "$f"; then ocupadas=$((ocupadas+1)); fi
done
[ "$ocupadas" -lt "$filas" ] || malos+=("las filas de pruebas ($filas) están ocupadas (habría espera)")
if [ "${#malos[@]}" -eq 0 ]; then
  echo "PASA: carga $c1/$c5, memoria disponible ${mem} MB, al menos una fila de pruebas libre"
  exit 0
fi
for m in "${malos[@]}"; do echo "NO PASA: $m"; done
exit 1
