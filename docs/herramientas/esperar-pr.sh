#!/usr/bin/env bash
# Espera a que no queden verificaciones pendientes en un pull request (máximo 60 min).
. "$(dirname "$0")/entorno.sh"
for i in $(seq 1 60); do
  s=$(gh pr checks "$1" 2>/dev/null)
  if [ -n "$s" ] && ! awk -F'\t' '$2=="pending"{p=1} END{exit !p}' <<<"$s"; then break; fi
  sleep 60
done
echo "PR $1:"; awk -F'\t' '$2!="pass"{print $1"\t"$2}' <<<"$s"
cd "$repo" && bash docs/herramientas/ver-pr.sh "$1"
