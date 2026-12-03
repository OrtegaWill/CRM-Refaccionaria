#!/usr/bin/env bash
# Marca listo un pull request y comprueba que la corrida incluya Windows (DEC-109, L38): listo-pr.sh <número>
# Úsalo DESPUÉS de subir el último commit. Si el evento «listo» se pierde por llegar junto con el push, lo repite.
R=repos/OrtegaWill/CRM-Refaccionaria; p=$1; ID=$(gh api "$R/pulls/$p" --jq .node_id); H=$(gh api "$R/pulls/$p" --jq .head.sha)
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
