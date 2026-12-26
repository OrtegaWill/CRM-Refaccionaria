#!/usr/bin/env bash
# Marca listo un pull request y comprueba que la corrida incluya Windows (DEC-109, L38): listo-pr.sh <número>
# Úsalo DESPUÉS de subir el último commit. Si el evento «listo» se pierde por llegar junto con el push, lo repite.
# Semáforo local (IT-889): exige el sello que deja semaforo-local.sh al PASAR sobre este commit (SEMAFORO_OMITIR=1 lo salta; sin Docker solo avisa).
. "$(dirname "$0")/entorno.sh"
# IT-891 punto 5: sin gh se dice que falta gh, no que no se pudo leer la lista.
command -v gh >/dev/null 2>&1 || { echo "NO LISTO: no encuentro «gh» (GitHub CLI) en el PATH; instálalo o inicia sesión con gh auth login"; exit 1; }
R=repos/OrtegaWill/CRM-Refaccionaria; p=$1; ID=$(gh api "$R/pulls/$p" --jq .node_id); H=$(gh api "$R/pulls/$p" --jq .head.sha)
# IT-890: falla cerrado. Sin la lista de archivos del PR no se sabe qué debe cubrir el sello: NO LISTO (SEMAFORO_OMITIR=1 sí la salta).
if [ "${SEMAFORO_OMITIR:-}" != 1 ] && { ! gh api --paginate "$R/pulls/$p/files" --jq '.[].filename' >"$tmp/semaforo-pr-$p.txt" 2>/dev/null || [ ! -s "$tmp/semaforo-pr-$p.txt" ]; }; then
  echo "NO LISTO: no pude leer la lista de archivos del PR $p (sin ella no se sabe qué debe cubrir el sello del semáforo); reintenta"; exit 1
fi
if [ "${SEMAFORO_OMITIR:-}" != 1 ] && ! motivo=$("$(dirname "$0")/semaforo-local.sh" --verificar-sello "$H" "$tmp/semaforo-pr-$p.txt"); then
  if command -v docker >/dev/null 2>&1 && docker info >/dev/null 2>&1; then
    echo "NO LISTO: falta un PASA del semáforo local que cubra este PR (${H:0:7}: $motivo); corre docs/herramientas/semaforo-local.sh con todo commiteado (SEMAFORO_OMITIR=1 lo omite; barrera blanda, no garantía)"; exit 1
  fi
  echo "AVISO: sin Docker; no se exige el semáforo local en esta máquina"
fi
m(){ gh api graphql -f query="mutation(\$i:ID!){$1(input:{pullRequestId:\$i}){pullRequest{isDraft}}}" -f i="$ID" >/dev/null; }
for intento in 1 2 3; do
  [ "$(gh api "$R/pulls/$p" --jq .draft)" = false ] && { m convertPullRequestToDraft; sleep 8; }
  antes=$(date -u +%Y-%m-%dT%H:%M:%SZ); m markPullRequestReadyForReview; sleep 35
  id=$(gh api "$R/actions/runs?head_sha=$H" --jq "[.workflow_runs[]|select(.name==\"backend\" and .created_at>=\"$antes\")][0].id // empty")
  [ -n "$id" ] || { echo "intento $intento: no hubo corrida nueva"; continue; }
  w=$(gh api "$R/actions/runs/$id/jobs" --jq '[.jobs[]|select(.name|test("indows"))|(.conclusion // .status)][0]')
  echo "PR $p ${H:0:7}: corrida $id, Windows=$w"; [ "$w" = skipped ] || exit 0
done
exit 1
