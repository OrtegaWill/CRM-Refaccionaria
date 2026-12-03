#!/usr/bin/env bash
# Pruebas de integración filtradas en el servidor, con turno y con el MySQL compartido (DEC-105, DEC-162).
# Uso, desde el worktree y ya compilado en Release: probar.sh '<filtro>' [segundos, 600 como máximo]
# Toma la primera fila libre, guarda la salida completa en un archivo y solo imprime el resumen y las fallas.
# Córrelo con run_in_background si puede tardar más de 2 minutos; avisa al terminar. Para corridas largas: probar-en-github.sh.
set -u; export PATH=/opt/dotnet:$PATH DOTNET_ROOT=/opt/dotnet
raiz=$(git rev-parse --show-toplevel)/refaccionarias-platform/src/backend; f=${1:?Falta el filtro}; t=${2:-600}; [ "$t" -le 600 ] || t=600
dir=/tmp/claude-0/pruebas-$(basename "$(git rev-parse --show-toplevel)"); mkdir -p "$dir"; sal=$dir/$(date +%H%M%S).txt
. /tmp/claude-0/mysql-pruebas.env; cd "$raiz" || exit 2; ini=$(date +%s)
# Dos filas, y solo si hay memoria: con tres y las pantallas a la vez, el sistema mató la base tres veces en 90 minutos (L46).
for _ in $(seq 1 360); do
  [ "$(awk '/MemAvailable/{print int($2/1024)}' /proc/meminfo)" -ge 1500 ] || { sleep 10; continue; }
  for n in "" 2; do
    exec 9>"/tmp/claude-0/pruebas$n.lock"
    if flock -n 9; then
      esp=$(( $(date +%s) - ini )); ini=$(date +%s)
      timeout "$t" dotnet test Pruebas/Integracion -c Release --no-build --filter "$f" >"$sal" 2>&1 9>&-; r=$?
      flock -u 9
      echo "$(grep -aE 'Passed!|Failed!|No test matches' "$sal" | tail -1 | cut -c1-200) · espera ${esp}s · corrida $(( $(date +%s) - ini ))s · $sal"
      [ $r -eq 124 ] && echo "Se agotó el tiempo ($t s): no cuenta como falla ni como mutación muerta."
      [ $r -eq 0 ] || grep -a -A12 -E '^ *Failed Plataforma|error ' "$sal" | cut -c1-260 | head -60
      exit $r
    fi
  done
  sleep 5
done
echo "No hubo fila libre o memoria en 30 minutos."; exit 3
