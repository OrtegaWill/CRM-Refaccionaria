#!/usr/bin/env bash
# Estado para integrar un pull request: ver-pr.sh <número>...  Dice LISTO solo si todo está en verde sobre el último commit y la rama trae el código de main.
R=repos/OrtegaWill/CRM-Refaccionaria; git fetch -q origin
for p in "$@"; do
  read -r H E D B < <(gh api "$R/pulls/$p" --jq '"\(.head.sha) \(.mergeable_state) \(.draft) \(.base.ref)"')
  runs=$(gh api "$R/actions/runs?head_sha=$H" --jq '.workflow_runs[]|select(.conclusion!="cancelled")|"\(.id) \(.name) \(.status) \(.conclusion)"')
  malos=$(awk '$3!="completed"||$4!="success"{print $2"="$3"/"$4}' <<<"$runs" | tr '\n' ' ')
  falta=$(git diff --name-only "$H...origin/main" 2>/dev/null | grep -vE '^docs/|platform/docs/|^\.claude|^CLAUDE' | wc -l)
  for r in $(awk '$4=="failure"{print $1}' <<<"$runs"); do
    for j in $(gh api "$R/actions/runs/$r/jobs" --jq '.jobs[]|select(.conclusion=="failure")|.id'); do
      gh api "$R/actions/jobs/$j/logs" 2>/dev/null | sed -E 's/\x1b\[[0-9;]*m//g' | grep -oE 'Pruebas\.[A-Za-z0-9_.]+.*\[FAIL\]|error (CS|CA|IDE|WHITESPACE)[A-Z0-9]*:.*|FAIL  .*' | sort -u | cut -c1-200 | head -8
    done
  done
  corridas=$(awk '{print $2}' <<<"$runs" | sort -u | tr '\n' ' ')
  if [ -n "$runs" ] && [ -z "$malos" ] && [ "$E" = clean ] && [ "$D" = false ] && [ "$B" = main ]; then s=LISTO; else s=NO; fi
  echo "$s PR $p ${H:0:7} estado=$E borrador=$D base=$B corridas: $corridas pendientes o rojas: ${malos:-ninguna} archivos de código de main que faltan: $falta"
done
