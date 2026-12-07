#!/usr/bin/env bash
# Estado para integrar un pull request: ver-pr.sh <número>...  Dice LISTO solo si todo está en verde sobre el último commit y la rama trae el código de main.
R=repos/OrtegaWill/CRM-Refaccionaria; git fetch -q origin
for p in "$@"; do
  grupos=""
  read -r H E D B < <(gh api "$R/pulls/$p" --jq '"\(.head.sha) \(.mergeable_state) \(.draft) \(.base.ref)"')
  runs=$(gh api "$R/actions/runs?head_sha=$H" --jq '.workflow_runs[]|select(.conclusion!="cancelled")|"\(.id) \(.name) \(.status) \(.conclusion)"')
  # Una corrida cancelada se ignora solo si hay otra del mismo flujo; si era la única (por ejemplo, por pasar de su tope), cuenta como pendiente.
  solas=$(gh api "$R/actions/runs?head_sha=$H" --jq '[.workflow_runs[]|{n:.name,c:.conclusion}]|group_by(.n)[]|select(all(.c=="cancelled"))|.[0].n' | tr '\n' ' ')
  malos=$(awk '$3!="completed"||$4!="success"{print $2"="$3"/"$4}' <<<"$runs" | tr '\n' ' ')
  [ -z "$solas" ] || malos="$malos cancelada: $solas"
  # Windows se omite en borrador (DEC-109) y la corrida sale en verde: exige que sus trabajos hayan corrido y pasado en backend, instalador y frontend.
  for r in $(awk '$2=="backend"||$2=="instalador"||$2=="frontend"{print $1":"$2}' <<<"$runs" | sort -t: -k2,2 -k1,1nr | awk -F: '!v[$2]++'); do
    w=$(gh api "$R/actions/runs/${r%%:*}/jobs?per_page=100" --jq '[.jobs[]|select(.name|test("windows";"i"))|.conclusion]|if length==0 then "no-corrió" elif all(.=="success") then "ok" else "sin-pasar" end')
    [ "$w" = ok ] || malos="$malos windows-${r##*:}=$w "
    # DEC-242 (IT-413): el servidor corre solo los grupos de integración que le tocan; LISTO exige además el trabajo de contadores en verde.
    if [ "${r##*:}" = backend ]; then
      c=$(gh api "$R/actions/runs/${r%%:*}/jobs?per_page=100" --jq '([.jobs[]|select(.name|startswith("Servidor: contadores"))|.conclusion]|if length==0 then "no-corrió" elif all(.=="success") then "ok" else "sin-pasar" end)+" "+([.jobs[]|select((.name|startswith("Servidor: integración ("))and .conclusion!="skipped")]|length|tostring)')
      [ "${c% *}" = ok ] || malos="$malos contadores=${c% *} "
      grupos="grupos de integración: ${c##* } "
    fi
  done
  falta=$(git diff --name-only "$H...origin/main" 2>/dev/null | grep -vE '^docs/|platform/docs/|^\.claude|^CLAUDE' | wc -l)
  for r in $(awk '$4=="failure"{print $1}' <<<"$runs"); do
    for j in $(gh api "$R/actions/runs/$r/jobs" --jq '.jobs[]|select(.conclusion=="failure")|.id'); do
      gh api "$R/actions/jobs/$j/logs" 2>/dev/null | sed -E 's/\x1b\[[0-9;]*m//g' | grep -oE 'Pruebas\.[A-Za-z0-9_.]+.*\[FAIL\]|error (CS|CA|IDE|WHITESPACE)[A-Z0-9]*:.*|FAIL  .*' | sort -u | cut -c1-200 | head -8
    done
  done
  corridas=$(awk '{print $2}' <<<"$runs" | sort -u | tr '\n' ' ')
  if [ -n "$runs" ] && [ -z "$malos" ] && [ "$E" = clean ] && [ "$D" = false ] && [ "$B" = main ]; then s=LISTO; else s=NO; fi
  [ "$E" != dirty ] || s="CONFLICTO con main (no corre ninguna prueba hasta resolverlo)"
  echo "$s PR $p ${H:0:7} estado=$E borrador=$D base=$B corridas: $corridas pendientes o rojas: ${malos:-ninguna} archivos de código de main que faltan: $falta $grupos"
done
