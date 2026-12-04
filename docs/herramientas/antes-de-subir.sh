#!/usr/bin/env bash
# Antes de subir una rama (DEC-180). Solo lee; no cambia nada.
# No pasa si ya hay LIMITE_BACKEND (2) o más corridas del flujo «backend» sin terminar en otras ramas.
# La propia rama no cuenta. Usa gh run list (el gh instalado es antiguo: --json headBranch,status,name).
# Uso: antes-de-subir.sh [rama]     (por omisión, la rama actual)
# Variables: LIMITE_BACKEND (2), LIMITE_LISTA (50), CORRIDAS_JSON (archivo con una salida de gh run list, para probar).
# Sale con 0 si pasa y con 1 si no pasa.
set -u
rama=${1:-$(git branch --show-current)}; max=${LIMITE_BACKEND:-2}
if [ -n "${CORRIDAS_JSON:-}" ]; then
  json=$(cat "$CORRIDAS_JSON") || { echo "NO PASA: no se pudo leer $CORRIDAS_JSON"; exit 1; }
else
  json=$(gh run list -L "${LIMITE_LISTA:-50}" --json headBranch,status,name) || { echo "NO PASA: no se pudo leer la lista de corridas"; exit 1; }
fi
n=$(printf '%s' "$json" | python3 -c 'import json,sys; r=sys.argv[1]; print(sum(1 for x in json.load(sys.stdin) if x.get("name")=="backend" and x.get("status")!="completed" and x.get("headBranch")!=r))' "$rama" 2>/dev/null) || { echo "NO PASA: la lista de corridas no es JSON válido"; exit 1; }
if [ "$n" -ge "$max" ]; then
  echo "NO PASA: hay $n corridas de backend sin terminar en otras ramas (límite $max); espera antes de subir $rama"
  exit 1
fi
echo "PASA: $n corrida(s) de backend sin terminar en otras ramas (límite $max; $rama no cuenta)"
exit 0
