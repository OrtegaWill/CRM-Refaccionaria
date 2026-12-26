#!/usr/bin/env bash
# Estado para integrar un pull request: ver-pr.sh <número>...  Dice LISTO solo si todo está en verde sobre el último commit y la rama trae el código de main.
R=repos/OrtegaWill/CRM-Refaccionaria; git fetch -q origin
for p in "$@"; do
  grupos=""
  read -r H E D B < <(gh api "$R/pulls/$p" --jq '"\(.head.sha) \(.mergeable_state) \(.draft) \(.base.ref)"')
  runs=$(gh api "$R/actions/runs?head_sha=$H" --jq '.workflow_runs[]|select(.conclusion!="cancelled")|"\(.id) \(.name|gsub(" ";"_")) \(.status) \(.conclusion)"')
  # Una corrida cancelada se ignora solo si hay otra del mismo flujo; si era la única (por ejemplo, por pasar de su tope), cuenta como pendiente.
  solas=$(gh api "$R/actions/runs?head_sha=$H" --jq '[.workflow_runs[]|{n:.name,c:.conclusion}]|group_by(.n)[]|select(all(.c=="cancelled"))|.[0].n' | tr '\n' ' ')
  malos=$(awk '$3!="completed"||$4!="success"{print $2"="$3"/"$4}' <<<"$runs" | tr '\n' ' ')
  [ -z "$solas" ] || malos="$malos cancelada: $solas"
  # IT-421 (P3): si la última corrida de un flujo está cancelada (reintentable) pero otra anterior del MISMO commit pasó en verde, no es roja ni «sin-pasar»: queda pendiente de reintento.
  reint=$(gh api "$R/actions/runs?head_sha=$H" --jq '[.workflow_runs[]|{id,n:.name,c:.conclusion}]|group_by(.n)[]|sort_by(.id)|select(.[-1].c=="cancelled" and any(.[];.c=="success"))|.[0].n' | tr '\n' ' ')
  [ -z "$reint" ] || malos="$malos reintento-pendiente(cancelada, hay corrida anterior en verde): $reint"
  # Windows se omite en borrador (DEC-109) y la corrida sale en verde: exige que sus trabajos hayan corrido y pasado en backend, instalador y frontend.
  # IT-421 (P3): al marcar «listo» corre una corrida propia que solo trae Windows y omite los trabajos de Linux; por eso cada comprobación se hace sobre TODAS las corridas no canceladas del flujo para ese commit (basta una en verde; «skipped» no cuenta).
  for n in backend instalador frontend; do
    ids=$(awk -v n="$n" '$2==n{print $1}' <<<"$runs")
    [ -n "$ids" ] || continue
    jobs=$(for r in $ids; do gh api "$R/actions/runs/$r/jobs?per_page=100" --jq '.jobs[]|[.name,(.conclusion//"en-curso")]|@tsv'; done)
    estado() {  # estado <expresión de nombre> : ok si algún trabajo pasó; sin-pasar si alguno falló o sigue en curso; no-corrió si ninguno corrió
      local m; m=$(awk -F'\t' -v e="$1" 'tolower($1)~tolower(e) && $2!="skipped"{print $2}' <<<"$jobs")
      if grep -qx success <<<"$m"; then echo ok; elif [ -n "$m" ]; then echo sin-pasar; else echo no-corrió; fi
    }
    w=$(estado 'windows')
    # DEC-321: en instalador, si el PR no toca lo que vigila, el trabajo «Filtro» pasó y todos los demás quedaron omitidos, no hay Windows que exigir.
    if [ "$n" = instalador ] && [ "$w" = no-corrió ] && [ "$(estado '^Filtro')" = ok ] \
       && [ -z "$(awk -F'\t' '$1!~/^Filtro/ && $2!="skipped"' <<<"$jobs")" ]; then w=ok; fi
    [ "$w" = ok ] || malos="$malos windows-$n=$w "
    # DEC-242 (IT-413): el servidor corre solo los grupos de integración que le tocan; LISTO exige además el trabajo de contadores en verde.
    if [ "$n" = backend ]; then
      c=$(estado '^Servidor: contadores')
      [ "$c" = ok ] || malos="$malos contadores=$c "
      g=$(awk -F'\t' '$1~/^Servidor: integración \(/ && $2!="skipped"{print $1}' <<<"$jobs" | sort -u | wc -l | tr -d " ")
      grupos="grupos de integración: $g "
    fi
  done
  falta=$(git diff --name-only "$H...origin/main" 2>/dev/null | grep -vE '^docs/|platform/docs/|^\.claude|^CLAUDE' | wc -l | tr -d " ")
  for r in $(awk '$4=="failure"{print $1}' <<<"$runs"); do
    for j in $(gh api "$R/actions/runs/$r/jobs" --jq '.jobs[]|select(.conclusion=="failure")|.id'); do
      gh api "$R/actions/jobs/$j/logs" 2>/dev/null | sed -E $'s/\x1b\\[[0-9;]*m//g' | grep -oE 'Pruebas\.[A-Za-z0-9_.]+.*\[FAIL\]|error (CS|CA|IDE|WHITESPACE)[A-Z0-9]*:.*|FAIL  .*' | sort -u | cut -c1-200 | head -8
    done
  done
  corridas=$(awk '{print $2}' <<<"$runs" | sort -u | tr '\n' ' ')
  if [ -n "$runs" ] && [ -z "$malos" ] && [ "$E" = clean ] && [ "$D" = false ] && [ "$B" = main ]; then s=LISTO; else s=NO; fi
  [ "$E" != dirty ] || s="CONFLICTO con main (no corre ninguna prueba hasta resolverlo)"
  echo "$s PR $p ${H:0:7} estado=$E borrador=$D base=$B corridas: $corridas pendientes o rojas: ${malos:-ninguna} archivos de código de main que faltan: $falta $grupos"
done
