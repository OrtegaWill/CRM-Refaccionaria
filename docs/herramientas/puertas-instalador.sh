#!/usr/bin/env bash
# IT-930 (DEC-323): comprueba en solo lectura las puertas para generar el instalador de la fase 1.
# Uso: puertas-instalador.sh [--commit <sha>] [--json]
# Sale 0 solo si todas las puertas PASAN; 1 si alguna FALLA; 2 si alguna NO VERIFICABLE.
# Solo lee (gh api, gh pr view/list/checks, gh run list/view). No fusiona, no dispara flujos, no genera nada.
# Variables de prueba: PUERTAS_REPO, PUERTAS_FICHA_873 (ruta de IT-873).

R=${PUERTAS_REPO:-OrtegaWill/CRM-Refaccionaria}
aqui=$(cd "$(dirname "$0")" && pwd)
ficha873=${PUERTAS_FICHA_873:-$aqui/../iteraciones/IT-873.md}
NV="NO VERIFICABLE"

arg_commit=""; como_json=0
while [ $# -gt 0 ]; do
  case "$1" in
    --commit) arg_commit=${2:-}; [ -n "$arg_commit" ] || { echo "falta el sha tras --commit" >&2; exit 2; }; shift 2 ;;
    --json) como_json=1; shift ;;
    -h|--help) sed -n '2,6p' "$0"; exit 0 ;;
    *) echo "opción desconocida: $1" >&2; exit 2 ;;
  esac
done

NUM=(); EST=(); DET=()
res() { NUM+=("$1"); EST+=("$2"); DET+=("$3"); }
esc() { printf '%s' "$1" | sed -e 's/\\/\\\\/g' -e 's/"/\\"/g'; }

gh_ok=0
if command -v gh >/dev/null 2>&1 && gh auth status >/dev/null 2>&1; then gh_ok=1; fi

commit=""
if [ "$gh_ok" = 1 ]; then
  commit=$(gh api "repos/$R/commits/${arg_commit:-main}" --jq .sha 2>/dev/null) || commit=""
  [ ${#commit} -eq 40 ] || commit=""
fi

# Puerta 1: el PR 855 (base integra/autorizacion-fase1) esta MERGED, el PR 669 esta MERGED en main, y la
# rama integra/autorizacion-fase1 no tiene commits propios sin fusionar: su cabeza es el commit de fusion
# del PR 855 (mergeCommit.oid lo da GitHub tanto con squash como con merge o rebase). Si la rama
# tiene commits despues de esa fusion, FALLA. Si no se puede saber, NO VERIFICABLE. No se compara
# contra main: que main haya avanzado no es trabajo pendiente de la rama.
p1() {
  [ "$gh_ok" = 1 ] || { res 1 "$NV" "sin gh autenticado"; return; }
  local r855 r669 est base moid head malas=""
  r855=$(gh pr view 855 --repo "$R" --json state,baseRefName,mergeCommit \
           --jq '.state + " " + .baseRefName + " " + (.mergeCommit.oid // "-")' 2>/dev/null) \
    || { res 1 "$NV" "no se pudo leer el PR 855"; return; }
  r669=$(gh pr view 669 --repo "$R" --json state,baseRefName --jq '.state + " " + .baseRefName' 2>/dev/null) \
    || { res 1 "$NV" "no se pudo leer el PR 669"; return; }
  read -r est base moid <<<"$r855"
  [ "$r669" = "MERGED main" ] || malas="$malas PR 669 ($r669);"
  if [ "$est" != MERGED ] || [ "$base" != integra/autorizacion-fase1 ]; then
    malas="$malas PR 855 ($r855);"
  fi
  if [ -n "$malas" ]; then res 1 FALLA "sin fusionar como debe:$malas"; return; fi
  [ ${#moid} -eq 40 ] || { res 1 "$NV" "el PR 855 no da el commit de fusión"; return; }
  head=$(gh api "repos/$R/branches/integra/autorizacion-fase1" --jq .commit.sha 2>/dev/null) \
    || { res 1 "$NV" "no se pudo leer la rama integra/autorizacion-fase1"; return; }
  [ ${#head} -eq 40 ] || { res 1 "$NV" "la rama integra/autorizacion-fase1 sin cabeza legible"; return; }
  if [ "$head" != "$moid" ]; then
    res 1 FALLA "integra/autorizacion-fase1 tiene commits sin fusionar: cabeza ${head:0:7} distinta de la fusión del 855 (${moid:0:7})"
    return
  fi
  res 1 PASA "PR 855 fusionado en integra/autorizacion-fase1 (${moid:0:7}); la rama no tiene commits propios pendientes; PR 669 en main"
}

# Puerta 2: IT-852 parte B fusionada (PR fusionado con «IT-852» y «parte B» en el título).
p2() {
  [ "$gh_ok" = 1 ] || { res 2 "$NV" "sin gh autenticado"; return; }
  local n
  n=$(gh pr list --repo "$R" --state merged --search 'IT-852 in:title' --json title \
        --jq '[.[] | select(.title | test("parte B"; "i"))] | length' 2>/dev/null) \
    || { res 2 "$NV" "no se pudo consultar gh pr list"; return; }
  if [ "$n" -ge 1 ] 2>/dev/null; then res 2 PASA "IT-852 parte B fusionada ($n PR)"
  else res 2 FALLA "no hay PR fusionado de IT-852 parte B (título con «IT-852» y «parte B»)"; fi
}

# Puerta 3: IT-873 con resultado y sin hallazgos ni discrepancias abiertas sin ficha o nota.
p3() {
  if [ ! -r "$ficha873" ]; then res 3 "$NV" "no existe $ficha873"; return; fi
  local linea hall
  linea=$(grep -i -m1 'resultado' "$ficha873")
  if [ -z "$linea" ]; then res 3 FALLA "IT-873 sin marca «Resultado» (la pasada final no está hecha)"; return; fi
  case "$linea" in *[Pp]endiente*) res 3 FALLA "IT-873: el resultado está pendiente"; return ;; esac
  hall=$(grep -n -i 'hallazgo\|discrepancia[s]* abiert' "$ficha873" | grep -i -v 'IT-\|ficha\|nota\|sin discrepancia\|ninguno' | head -1)
  if [ -n "$hall" ]; then res 3 FALLA "IT-873 hallazgo o discrepancia sin ficha ni nota: línea ${hall%%:*}"
  else res 3 PASA "IT-873 con resultado y sin discrepancias abiertas"; fi
}

# Puerta 4: el PR único integra/autorizacion-fase1 -> main con Linux y Windows en verde.
p4() {
  [ "$gh_ok" = 1 ] || { res 4 "$NV" "sin gh autenticado"; return; }
  local prs n pr est lin malos
  prs=$(gh pr list --repo "$R" --base main --head integra/autorizacion-fase1 --state all \
          --json number,state --jq '.[] | (.number | tostring) + " " + .state' 2>/dev/null) \
    || { res 4 "$NV" "no se pudo consultar gh pr list"; return; }
  n=$(printf '%s\n' "$prs" | grep -c '[0-9]')
  if [ "$n" != 1 ]; then res 4 FALLA "PR de integra/autorizacion-fase1 a main: $n (debe haber uno)"; return; fi
  read -r pr est <<<"$(printf '%s\n' "$prs" | grep '[0-9]')"
  lin=$(gh pr checks "$pr" --repo "$R" --json bucket,name --jq '.[] | .bucket + "\t" + .name' 2>/dev/null)
  [ -n "$lin" ] || { res 4 "$NV" "no se pudieron leer los checks del PR $pr"; return; }
  malos=$(printf '%s\n' "$lin" | awk -F'\t' '$1!="pass" && $1!="skipping" {print $2}' | head -3 | tr '\n' ';')
  if [ -n "$malos" ]; then res 4 FALLA "PR $pr ($est) con checks sin pasar: $malos"; return; fi
  if ! printf '%s\n' "$lin" | awk -F'\t' '$1=="pass" && $2 ~ /[Ww]indows/ {w=1} $1=="pass" && $2 ~ /[Ll]inux|[Uu]buntu/ {l=1} END {exit !(w && l)}'; then
    res 4 FALLA "PR $pr ($est) sin check de Linux y Windows en verde"; return
  fi
  res 4 PASA "PR $pr ($est) integra/autorizacion-fase1 -> main con Linux y Windows en verde"
}

# Puerta 5: última corrida de backend, frontend, instalador e instalador-central en main, en el commit.
p5() {
  [ "$gh_ok" = 1 ] || { res 5 "$NV" "sin gh autenticado"; return; }
  [ -n "$commit" ] || { res 5 "$NV" "no se resolvió el commit"; return; }
  local wf out sha st co malos=""
  for wf in backend frontend instalador instalador-central; do
    out=$(gh run list --repo "$R" --workflow "$wf" --branch main --limit 1 --json headSha,status,conclusion \
            --jq 'if length == 0 then "" else .[0].headSha + " " + .[0].status + " " + (.[0].conclusion // "-") end' 2>/dev/null) \
      || { res 5 "$NV" "no se pudo leer la CI de $wf"; return; }
    if [ -z "$out" ]; then malos="$malos $wf (sin corridas);"; continue; fi
    read -r sha st co <<<"$out"
    if [ "$sha" != "$commit" ] || [ "$st" != completed ] || [ "$co" != success ]; then
      malos="$malos $wf ($st/$co en ${sha:0:7});"
    fi
  done
  if [ -n "$malos" ]; then res 5 FALLA "CI de main no verde en ${commit:0:7}:$malos"
  else res 5 PASA "CI de main en verde en ${commit:0:7}: backend, frontend, instalador, instalador-central"; fi
}

# Puerta 6: secretos.yml en verde sobre el commit.
p6() {
  [ "$gh_ok" = 1 ] || { res 6 "$NV" "sin gh autenticado"; return; }
  [ -n "$commit" ] || { res 6 "$NV" "no se resolvió el commit"; return; }
  local out linea st co
  out=$(gh run list --repo "$R" --workflow secretos.yml --limit 100 --json headSha,status,conclusion,event,databaseId \
          --jq '.[] | .headSha + " " + .status + " " + (.conclusion // "-") + " " + .event + " " + (.databaseId | tostring)' 2>/dev/null) \
    || { res 6 "$NV" "no se pudo leer la corrida de secretos.yml"; return; }
  linea=$(printf '%s\n' "$out" | grep "^$commit " | head -1)
  if [ -z "$linea" ]; then res 6 FALLA "sin corrida de secretos.yml en ${commit:0:7}"; return; fi
  read -r _ st co _ _ <<<"$linea"
  if [ "$st" = completed ] && [ "$co" = success ]; then res 6 PASA "secretos.yml en verde en ${commit:0:7}"
  else res 6 FALLA "secretos.yml en ${commit:0:7}: $st/$co"; fi
}

# Puerta 7: flujo instalador corrido a mano (workflow_dispatch) en éxito, en Linux y en Windows, sobre el commit.
ids_ok=""
p7() {
  [ "$gh_ok" = 1 ] || { res 7 "$NV" "sin gh autenticado"; return; }
  [ -n "$commit" ] || { res 7 "$NV" "no se resolvió el commit"; return; }
  local out ids id jobs w=0 l=0 falta=""
  out=$(gh run list --repo "$R" --workflow instalador --limit 100 --json headSha,status,conclusion,event,databaseId \
          --jq '.[] | .headSha + " " + .status + " " + (.conclusion // "-") + " " + .event + " " + (.databaseId | tostring)' 2>/dev/null) \
    || { res 7 "$NV" "no se pudo leer la corrida de instalador"; return; }
  ids=$(printf '%s\n' "$out" | awk -v c="$commit" '$1==c && $3=="success" && $4=="workflow_dispatch" {print $5}')
  if [ -z "$ids" ]; then res 7 FALLA "sin corrida manual exitosa de instalador en ${commit:0:7}"; return; fi
  for id in $ids; do
    jobs=$(gh run view "$id" --repo "$R" --json jobs --jq '.jobs[] | .name + " " + (.conclusion // "-")' 2>/dev/null) \
      || { res 7 "$NV" "no se pudieron leer los trabajos de la corrida $id"; return; }
    printf '%s\n' "$jobs" | grep -i 'windows.* success$' >/dev/null && w=1
    printf '%s\n' "$jobs" | grep -i 'linux.* success$\|ubuntu.* success$' >/dev/null && l=1
  done
  [ $l = 1 ] || falta="Linux"
  [ $w = 1 ] || falta="$falta${falta:+ y }Windows"
  if [ -z "$falta" ]; then ids_ok=$ids; res 7 PASA "instalador a mano en Linux y Windows (corridas $(echo "$ids" | tr '\n' ' '))"
  else res 7 FALLA "instalador a mano sin éxito en: $falta"; fi
}

# Puerta 8: commit exacto y paquetes (artefactos) de las corridas listos para el aviso por duet.
p8() {
  [ "$gh_ok" = 1 ] || { res 8 "$NV" "sin gh autenticado"; return; }
  [ -n "$commit" ] || { res 8 "$NV" "no se resolvió el commit"; return; }
  if [ -z "$ids_ok" ]; then
    if [ "${EST[6]}" = "$NV" ]; then res 8 "$NV" "no verificable: la puerta 7 no se pudo leer"
    else res 8 FALLA "sin corridas de instalador en éxito que tengan paquetes"; fi
    return
  fi
  local id arts nombres="" falta=""
  for id in $ids_ok; do
    arts=$(gh api "repos/$R/actions/runs/$id/artifacts" --jq '.artifacts[].name' 2>/dev/null) \
      || { res 8 "$NV" "no se pudieron leer los paquetes de la corrida $id"; return; }
    if [ -z "$arts" ]; then falta="$falta $id;"; else nombres="$nombres $id: $(printf '%s' "$arts" | tr '\n' ' ');"; fi
  done
  if [ -n "$falta" ]; then res 8 FALLA "corridas sin paquetes:$falta"
  else res 8 PASA "commit $commit; paquetes por corrida:$nombres"; fi
}

p1; p2; p3; p4; p5; p6; p7; p8

falla=0; nv=0
for ((i = 0; i < ${#NUM[@]}; i++)); do
  case "${EST[$i]}" in FALLA) falla=1 ;; "$NV") nv=1 ;; esac
done

if [ "$como_json" = 1 ]; then
  printf '{"commit":"%s","puertas":[' "$(esc "${commit:-${arg_commit:-main}}")"
  for ((i = 0; i < ${#NUM[@]}; i++)); do
    [ $i -gt 0 ] && printf ','
    printf '{"puerta":%s,"estado":"%s","detalle":"%s"}' "${NUM[$i]}" "$(esc "${EST[$i]}")" "$(esc "${DET[$i]}")"
  done
  printf ']}\n'
else
  echo "Puertas DEC-323 (instalador fase 1) · commit ${commit:-sin resolver}"
  for ((i = 0; i < ${#NUM[@]}; i++)); do
    printf 'Puerta %s  %-16s %s\n' "${NUM[$i]}" "${EST[$i]}" "${DET[$i]}"
  done
fi

if [ $falla = 1 ]; then echo "NO SE GENERA: hay puertas que fallan." >&2; exit 1; fi
if [ $nv = 1 ]; then echo "NO SE GENERA: hay puertas no verificables." >&2; exit 2; fi
echo "Todas las puertas pasan." >&2
exit 0
