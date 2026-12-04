#!/usr/bin/env bash
# Espera a que no queden verificaciones pendientes en un pull request (máximo 60 min).
for i in $(seq 1 60); do
  s=$(gh pr checks "$1" 2>/dev/null)
  if [ -n "$s" ] && ! grep -qP '\tpending\t' <<<"$s"; then break; fi
  sleep 60
done
echo "PR $1:"; grep -vP '\tpass\t' <<<"$s" | cut -f1,2
cd /root/CRM-Refaccionaria && bash docs/herramientas/ver-pr.sh "$1"
