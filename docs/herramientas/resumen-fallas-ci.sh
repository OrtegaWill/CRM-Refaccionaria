#!/usr/bin/env bash
# IT-1139 (DEC-151): resumen corto de las fallas de una corrida de la CI, para no leer el registro completo.
# Uso: resumen-fallas-ci.sh <id-de-corrida> [archivo-de-salida]     (por omisión /tmp/fallas-<id>.txt)
# Por cada trabajo fallido escribe, en 40 líneas como máximo: el trabajo, el paso que falló, las pruebas fallidas (nombre completo y la primera línea de su
# mensaje) y la primera aparición de cada tipo de error (##[error], FALLA de los guiones del instalador, Error:/Exception:, Docker, tiempo agotado).
# Quita códigos ANSI y marcas de tiempo, recorta a 200 caracteres y enmascara lo que siga a password=, pwd=, Contrasena, token o Authorization:.
# En pantalla solo escribe la ruta y el conteo de trabajos fallidos. Solo lee (gh run view); no relanza nada.
set -uo pipefail
[ $# -ge 1 ] && [[ "$1" =~ ^[0-9]+$ ]] || { echo "Uso: resumen-fallas-ci.sh <id-de-corrida> [archivo-de-salida]" >&2; exit 2; }
ID="$1"; SALIDA="${2:-/tmp/fallas-$ID.txt}"
MAX=40
JSON="$(gh run view "$ID" --json jobs 2> /dev/null)" || { echo "No se pudo leer la corrida $ID con gh." >&2; exit 1; }
mapfile -t FALLIDOS < <(jq -r '.jobs[] | select(.conclusion == "failure" or .conclusion == "timed_out") | .name' <<< "$JSON")

enmascarar() {
  sed -E 's/(Authorization:[ ]*)(Bearer |Basic )?[^ ;"]+/\1***/Ig; s/((password|pwd|contrasena|token)[ ]*[=:][ ]*)[^ ;"]+/\1***/Ig'
}

{
  if [ "${#FALLIDOS[@]}" -eq 0 ]; then
    echo "Corrida $ID: sin trabajos fallidos."
  else
    LOG="$(gh run view "$ID" --log-failed 2> /dev/null || true)"
    primero=1
    for trabajo in "${FALLIDOS[@]}"; do
      [ "$primero" = 1 ] || echo
      primero=0
      # Líneas del trabajo: «trabajo<TAB>paso<TAB>marca de tiempo texto»; sin ANSI ni marca de tiempo.
      TXT="$(awk -F'\t' -v j="$trabajo" '$1 == j { p = $2; $1 = ""; $2 = ""; sub(/^\t+/, ""); print p "\t" $0 }' OFS='\t' <<< "$LOG" \
        | sed -E $'s/\x1b\\[[0-9;]*[A-Za-z]//g; s/\t[0-9]{4}-[0-9]{2}-[0-9]{2}T[0-9:.]+Z /\t/')"
      # El paso que falló: el de la lista de pasos de la corrida (siempre disponible); si no, el del registro.
      paso="$(jq -r --arg j "$trabajo" '[.jobs[] | select(.name == $j) | .steps[]? | select(.conclusion == "failure") | .name][0] // empty' <<< "$JSON")"
      [ -n "$paso" ] || paso="$(awk -F'\t' '$2 ~ /##\[error\]/ { print $1; exit }' <<< "$TXT")"
      [ -n "$paso" ] || paso="$(awk -F'\t' 'NF { print $1; exit }' <<< "$TXT")"
      {
        echo "## $trabajo (fallido)"
        echo "Paso: ${paso:-desconocido}"
        [ -n "$TXT" ] || echo "(el registro del trabajo no está disponible todavía: gh solo lo entrega cuando la corrida termina)"
        awk -F'\t' '
          { t = $2; sub(/^[ ]+/, "", t) }
          t ~ /^(Failed|\[FAIL\]) / { print t; pend = 1; next }
          pend && t != "" && t !~ /^Error Message:/ { print "   " t; pend = 0; next }
          t ~ /##\[error\]/ && !visto["error"]++ { print t; next }
          t ~ /^FALLA / && !visto["falla"]++ { print t; next }
          t ~ /DockerImageNotFoundException/ && !visto["docker"]++ { print t; next }
          t ~ /Connect Timeout/ && !visto["conexion"]++ { print t; next }
          t ~ /Command Timeout/ && !visto["comando"]++ { print t; next }
          t ~ /[Tt]imeout/ && !visto["tiempo"]++ { print t; next }
          t ~ /(^|[ .])[A-Za-z]*Exception:/ && !visto["excepcion"]++ { print t; next }
          t ~ /(^|[ ])Error:/ && !visto["errorx"]++ { print t; next }
        ' <<< "$TXT"
      } | enmascarar | cut -c1-200 | head -n "$MAX"
    done
  fi
} > "$SALIDA"
echo "$SALIDA"
echo "Trabajos fallidos: ${#FALLIDOS[@]}"
