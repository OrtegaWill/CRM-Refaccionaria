#!/usr/bin/env bash
# Límite global de trabajo pesado local (IT-758): como máximo PLATAFORMA_PESADO (2) ejecuciones a la vez en esta máquina.
# Uso: pesado.sh <comando…>   p. ej. pesado.sh dotnet build X.sln -c Release -warnaserror
# Espera turno con mensaje. En comandos de Angular (ng test/build/lint, vitest, eslint) agrega --max-workers=2 si no lo traen.
# No sustituye a probar.sh (que ya tiene sus filas) ni a compilar.lock; es el techo común. Compatible con bash 3.2.
set -u; . "$(dirname "$0")/entorno.sh"
[ $# -gt 0 ] || { echo "Uso: pesado.sh <comando…>" >&2; exit 2; }
cupos=${PLATAFORMA_PESADO:-2}; espera=${PLATAFORMA_PESADO_ESPERA:-1800}
cmd=("$@"); texto="$*"
case "$texto" in
  *--max-workers*) ;;
  ng\ test*|ng\ build*|ng\ lint*|npx\ ng\ *|npx\ vitest*|vitest*|npx\ eslint*|eslint*) cmd+=("--max-workers=${VITEST_MAX_WORKERS:-2}") ;;
esac
ini=$(date +%s); avisado=0
while :; do
  for n in $(seq 1 "$cupos"); do
    candado -n "$tmp/pesado$n.lock" bash -c '
      if [ "$2" = 1 ]; then echo "pesado.sh: turno $3 tras $(( $(date +%s) - $4 )) s: $5" >&2; fi
      "${@:6}"; r=$?
      case "$5" in dotnet\ build*|dotnet\ test*|dotnet\ format*) dotnet build-server shutdown >/dev/null 2>&1 ;; esac
      exit $r' _ x "$avisado" "$n" "$ini" "$texto" "${cmd[@]}"
    r=$?
    [ $r -eq 75 ] || exit $r
  done
  if [ $(( $(date +%s) - ini )) -ge "$espera" ]; then echo "pesado.sh: sin turno en ${espera} s" >&2; exit 75; fi
  if [ "$avisado" -eq 0 ]; then echo "pesado.sh: $cupos trabajos pesados en curso; espero turno…" >&2; avisado=1; fi
  sleep 2
done
