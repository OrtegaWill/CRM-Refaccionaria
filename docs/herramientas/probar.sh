#!/usr/bin/env bash
# Pruebas de integración filtradas en el servidor, con turno y con el MySQL compartido (DEC-105, DEC-162).
# Uso, desde el worktree y ya compilado en Release: probar.sh '<filtro>' [segundos, 600 como máximo]
# Toma la primera fila libre, guarda la salida completa en un archivo y solo imprime el resumen y las fallas.
# Córrelo con run_in_background si puede tardar más de 2 minutos; avisa al terminar. Para corridas largas: probar-en-github.sh.
set -u; . "$(dirname "$0")/entorno.sh"
raiz=$(git rev-parse --show-toplevel)/refaccionarias-platform/src/backend; f=${1:?Falta el filtro}; t=${2:-600}; [ "$t" -le 600 ] || t=600
dir=$tmp/pruebas-$(basename "$(git rev-parse --show-toplevel)"); mkdir -p "$dir"; sal=$dir/$(date +%H%M%S).txt
# La cadena del MySQL de pruebas está fuera del repositorio; en la Mac, en ~/.config/plataforma (MySQL mysql-refac).
for e in "${PLATAFORMA_MYSQL_ENV:-}" "$tmp/mysql-pruebas.env" "$HOME/.config/plataforma/mysql-pruebas.env"; do
  if [ -n "$e" ] && [ -f "$e" ]; then . "$e"; break; fi
done
# En la Mac todos comparten el MySQL en memoria mysql-pruebas (puerto 3307): se arranca si falta y nunca se cae a otra instancia.
if [ "$(uname)" = Darwin ]; then
  [ -n "${PLATAFORMA_MYSQL_PRUEBAS:-}" ] || { echo "Falta PLATAFORMA_MYSQL_PRUEBAS (~/.config/plataforma/mysql-pruebas.env). En la Mac no se usa Testcontainers ni otro MySQL." >&2; exit 2; }
  if [ -z "$(docker ps -q -f name='^mysql-pruebas$' 2>/dev/null)" ]; then
    echo "mysql-pruebas no está arriba; arrancándolo…" >&2
    bash "$herramientas/mysql-pruebas.sh" >&2 || { echo "No se pudo arrancar mysql-pruebas." >&2; exit 2; }
  fi
  export PLATAFORMA_MYSQL_PRUEBAS="${PLATAFORMA_MYSQL_PRUEBAS/Port=3306/Port=3307}"
fi
cd "$raiz" || exit 2; ini=$(date +%s)
# IT-1176: carpeta de resultados nueva por corrida, para no contar el .trx de una anterior.
res=$(mktemp -d "$dir/trx.XXXXXX") || exit 2
# Con varias filas a la vez y las pantallas, el sistema mató la base tres veces en 90 minutos (L46): se exige memoria.
for _ in $(seq 1 360); do
  [ "$(memoria_mb)" -ge 1500 ] || { sleep 10; continue; }
  for n in $(seq 1 "$filas"); do
    lock=$(archivo_de_fila "$n")
    esp=$(( $(date +%s) - ini )); antes=$(date +%s)
    candado -n "$lock" timeout "$t" dotnet test Pruebas/Integracion -c Release --no-build --filter "$f" --logger "trx;LogFileName=int.trx" --results-directory "$res" >"$sal" 2>&1; r=$?
    [ $r -eq 75 ] && continue
    echo "$(grep -aE 'Passed!|Failed!|Correctas!|Con error!|No test matches|Ninguna prueba' "$sal" | tail -1 | cut -c1-200) · espera ${esp}s · corrida $(( $(date +%s) - antes ))s · $sal"
    [ $r -eq 124 ] && echo "Se agotó el tiempo ($t s): no cuenta como falla ni como mutación muerta."
    [ $r -eq 0 ] || grep -a -A12 -E '^ *(Failed|Con error) Plataforma|error ' "$sal" | cut -c1-260 | head -60
    # IT-1176: dotnet test sale 0 si el filtro no empareja nada; se suman las ejecutadas del .trx (no depende del idioma). Sin .trx cuenta 0.
    if [ $r -eq 0 ]; then
      ej=$(cat "$res"/*.trx 2>/dev/null | grep -a -o '<Counters [^>]*' | grep -o ' executed="[0-9]*' | grep -o '[0-9]*$' | awk '{s+=$1} END {print s+0}')
      [ "$ej" -gt 0 ] || { echo "No corrió ninguna prueba; usa 'FullyQualifiedName~Clase'; no cuenta como mutación muerta."; r=4; }
    fi
    rm -rf "$res"
    exit $r
  done
  sleep 5
done
echo "No hubo fila libre o memoria en 30 minutos."; exit 3
