#!/usr/bin/env bash
# Antes de subir una rama (DEC-180). Solo lee; no cambia nada.
# No pasa si ya hay LIMITE_BACKEND (2) o más corridas del flujo «backend» sin terminar en otras ramas.
# La propia rama no cuenta. Usa gh run list --json headBranch,status,name.
# Uso: antes-de-subir.sh [rama]     (por omisión, la rama actual)
# Variables: LIMITE_BACKEND (2), LIMITE_LISTA (50), CORRIDAS_JSON (archivo con una salida de gh run list, para probar).
# Sale con 0 si pasa y con 1 si no pasa.
# Semáforo local (IT-889, enmienda de DEC-298): después de lo anterior corre semaforo-local.sh sobre los archivos cambiados. NO PASA del semáforo
# es NO PASA aquí (requisito). Sin Docker o sin recursos (códigos 3, 4, 5) solo avisa: esa máquina confía en GitHub. SEMAFORO_LOCAL=0 lo omite
# (así corre también la prueba con CORRIDAS_JSON); SEMAFORO_SCRIPT cambia el guion (pruebas).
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
if [ "${SEMAFORO_LOCAL:-1}" != 0 ] && [ -z "${CORRIDAS_JSON:-}" ]; then
  "${SEMAFORO_SCRIPT:-$(dirname "$0")/semaforo-local.sh}"; s=$?
  case $s in
    0) ;;
    1) echo "NO PASA: el semáforo local falló; corrígelo antes de subir"; exit 1 ;;
    *) echo "AVISO: el semáforo local no pudo correr (código $s); lee arriba. Esta máquina depende de GitHub para ese filtro" ;;
  esac
fi
exit 0
