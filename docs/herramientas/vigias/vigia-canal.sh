#!/bin/bash
# Vigía de un canal (por defecto vps; uso: vigia-canal.sh [vps|lab-refax]): cada 10 min compara de-$C.md (sin la línea Latido) con la base; sale si cambia o si no hay latido en 40 min con estado distinto de LIBRE.
C=${1:-vps}
cd $(git rev-parse --show-toplevel 2>/dev/null || echo /Users/won/CRM-Refaccionaria) || exit 1
leer() { git fetch -q origin canal-$C 2>/dev/null; git show origin/canal-$C:de-$C.md 2>/dev/null; }
huella() { grep -v '^Latido:' | shasum | cut -d' ' -f1; }
base=$(leer | huella)
for i in $(seq 1 200); do
  sleep 600
  txt=$(leer); [ -z "$txt" ] && continue
  h=$(echo "$txt" | huella)
  if [ "$h" != "$base" ]; then echo "CAMBIO en de-$C.md"; echo "$txt" | head -60; exit 0; fi
  lat=$(echo "$txt" | grep '^Latido:' | head -1)
  est=$(echo "$lat" | sed -n 's/.*estado: \([A-Z]*\).*/\1/p')
  ts=$(echo "$lat" | sed -n 's/^Latido: \([0-9T:-]*Z\).*/\1/p')
  if [ -n "$ts" ] && [ "$est" != "LIBRE" ]; then
    edad=$(python3 -c "import datetime as d,sys;t=d.datetime.strptime('$ts','%Y-%m-%dT%H:%MZ');print(int((d.datetime.utcnow()-t).total_seconds()//60))")
    [ "$edad" -gt 40 ] && { echo "SIN LATIDO hace $edad min (estado $est)"; exit 0; }
  fi
done
echo "vigía agotado"
