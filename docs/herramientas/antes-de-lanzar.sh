#!/usr/bin/env bash
# Antes de lanzar un trabajo pesado (DEC-180). Solo lee; no cambia nada.
# No pasa si la carga de 1 o de 5 minutos supera CARGA_MAX (8), si hay menos de MEM_MIN_MB (2048) disponibles
# o si las dos filas de pruebas (pruebas.lock y pruebas2.lock, DEC-105) están ocupadas.
# Uso: antes-de-lanzar.sh
# Variables: CARGA_MAX, MEM_MIN_MB, LOCK_DIR (/tmp/claude-0), LOADAVG_FILE y MEMINFO_FILE (para probar sin tocar el sistema).
# Sale con 0 si pasa y con 1 si no pasa.
set -u
carga_max=${CARGA_MAX:-8}; mem_min=${MEM_MIN_MB:-2048}; dir=${LOCK_DIR:-/tmp/claude-0}
read -r c1 c5 _ < "${LOADAVG_FILE:-/proc/loadavg}" || { echo "NO PASA: no se pudo leer la carga"; exit 1; }
mem=$(awk '/MemAvailable/{print int($2/1024)}' "${MEMINFO_FILE:-/proc/meminfo}")
malos=()
awk -v a="$c1" -v b="$c5" -v m="$carga_max" 'BEGIN{exit !(a>m || b>m)}' && malos+=("carga $c1 (1 min) o $c5 (5 min) mayor que $carga_max")
[ "${mem:-0}" -ge "$mem_min" ] || malos+=("memoria disponible ${mem:-?} MB, menos de $mem_min MB")
ocupadas=0
for n in "" 2; do
  f=$dir/pruebas$n.lock
  # Si el archivo no existe, la fila está libre. Solo se abre para leer y probar el candado.
  if [ -e "$f" ] && ! ( exec 9<"$f"; flock -n 9 ); then ocupadas=$((ocupadas+1)); fi
done
[ "$ocupadas" -lt 2 ] || malos+=("las dos filas de pruebas están ocupadas (habría espera)")
if [ "${#malos[@]}" -eq 0 ]; then
  echo "PASA: carga $c1/$c5, memoria disponible ${mem} MB, al menos una fila de pruebas libre"
  exit 0
fi
for m in "${malos[@]}"; do echo "NO PASA: $m"; done
exit 1
