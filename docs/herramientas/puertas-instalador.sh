#!/usr/bin/env bash
# IT-930 (DEC-323): comprueba en solo lectura las puertas para generar el instalador de la fase 1.
# Uso: puertas-instalador.sh [--commit <sha>] [--json] | --rutas <flujo.yml> (imprime sus rutas de push)
# Sale 0 solo si todas las puertas PASAN; 1 si alguna FALLA; 2 si alguna NO VERIFICABLE.
# Solo lee (gh api, gh pr view/list/checks, gh run list/view). No fusiona, no dispara flujos, no genera nada.
# Variables de prueba: PUERTAS_REPO, PUERTAS_FICHA_873 (ruta de IT-873).

R=${PUERTAS_REPO:-OrtegaWill/CRM-Refaccionaria}
aqui=$(cd "$(dirname "$0")" && pwd)
ficha873=${PUERTAS_FICHA_873:-$aqui/../iteraciones/IT-873.md}
NV="NO VERIFICABLE"

arg_commit=""; como_json=0; solo_rutas=""
while [ $# -gt 0 ]; do
  case "$1" in
    --commit) arg_commit=${2:-}; [ -n "$arg_commit" ] || { echo "falta el sha tras --commit" >&2; exit 2; }; shift 2 ;;
    --json) como_json=1; shift ;;
    --rutas) solo_rutas=${2:-}; [ -r "$solo_rutas" ] || { echo "falta el archivo tras --rutas" >&2; exit 2; }; shift 2 ;;
    -h|--help) sed -n '2,6p' "$0"; exit 0 ;;
    *) echo "opción desconocida: $1" >&2; exit 2 ;;
  esac
done

# IT-1256: rutas de `on.push.paths` de un flujo (entrada: el .yml). Solo entiende literales, «*» y «/**» final;
# cualquier otra cosa (lista en línea, «!», paths-ignore, sin paths) devuelve 1: no se adivina.
rutas_push() {
  awk '
    function item(t) {
      sub(/^-[ ]+/, "", t); sub(/[ ]+#.*$/, "", t); sub(/[ ]+$/, "", t)
      if (t ~ /^\047.*\047$/ || t ~ /^".*"$/) t = substr(t, 2, length(t) - 2)
      if (t !~ /^[A-Za-z0-9_.\/*-]+$/) { mal = 1; return }
      u = t; sub(/\/[*][*]$/, "", u)
      if (u ~ /[*][*]/) { mal = 1; return }
      print t; n++
    }
    { sub(/\r$/, "") }
    /^[ ]*(#|$)/ { next }
    { ind = match($0, /[^ ]/) - 1; txt = substr($0, ind + 1) }
    ind == 0 { en_on = (txt ~ /^on:[ ]*(#.*)?$/); en_push = 0; en_paths = 0; next }
    !en_on { next }
    en_push && ind <= ind_push { en_push = 0; en_paths = 0 }
    !en_push && txt ~ /^push:/ {
      if (txt !~ /^push:[ ]*(#.*)?$/) mal = 1
      en_push = 1; ind_push = ind; next
    }
    !en_push { next }
    en_paths && ind >= ind_paths && txt ~ /^- / { item(txt); next }
    en_paths && ind > ind_paths { mal = 1; next }
    { en_paths = 0 }
    txt ~ /^paths-ignore:/ { mal = 1; next }
    txt ~ /^paths:/ { if (txt !~ /^paths:[ ]*(#.*)?$/) mal = 1; en_paths = 1; ind_paths = ind }
    END { if (mal || !n) exit 1 }
  '
}

# Dependencias que un flujo lee y no están en sus `paths` (IT-1256): sin ellas habría falsos verdes.
rutas_extra() {
  echo '.gitattributes'
  case "$1" in
    backend)
      echo 'refaccionarias-platform/docs/02-requirements/permisos.md'   # RolesDeOrigenPruebas
      echo 'refaccionarias-platform/instalador/**'                      # pruebas de firma y de la demo
      echo 'refaccionarias-platform/src/frontend/package.json'          # versión en la demo
      echo 'docs/herramientas/descargar-imagen.sh' ;;                   # backend.yml
    frontend)
      echo 'refaccionarias-platform/docs/manual-usuario/**'             # comprobar-manual.prueba.mjs
      echo 'refaccionarias-platform/docs/02-requirements/permisos.md' ;;
  esac
}

# Trabajos (inicio del nombre) que una corrida debe tener en éxito para contar como verde.
trabajos_obligatorios() {
  case "$1" in
    backend) printf '%s\n' 'Servidor: compilar una vez' 'Servidor: compilar, analizar' 'Servidor: contadores' \
               'Servidor: herramientas de demostración' 'Servidor (Windows)' ;;
    frontend) printf '%s\n' 'Frontend (ubuntu-latest)' 'Frontend (windows-latest)' ;;
    instalador) printf '%s\n' 'Linux:' 'Windows:' ;;
    instalador-central) printf '%s\n' 'Central en Linux:' ;;
  esac
}

# ¿main contiene el commit $1? 0 sí, 1 no, 2 no se puede saber.
en_main() {
  local s
  s=$(gh api "repos/$R/compare/$1...main?per_page=1" --jq .status 2>/dev/null) || return 2
  case "$s" in ahead|identical) return 0 ;; behind|diverged) return 1 ;; *) return 2 ;; esac
}

if [ -n "$solo_rutas" ]; then
  rutas_push < "$solo_rutas" || { echo "no se entienden las rutas de $solo_rutas" >&2; exit 2; }
  exit 0
fi

tmp=$(mktemp -d "${TMPDIR:-/tmp}/puertas-XXXXXX") || { echo "sin carpeta temporal" >&2; exit 2; }
trap 'rm -rf "$tmp"' EXIT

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

# Puerta 1: la autorizacion fase 1 esta integrada: el PR 855 MERGED y el PR 669 MERGED en main.
# El 855 pudo fusionarse en integra/autorizacion-fase1 o directamente en main (IT-1256):
#  - base integra/autorizacion-fase1: la cabeza de la rama debe ser su commit de fusion;
#  - base main: su commit de fusion debe estar en main, y la rama no puede tener commits posteriores
#    sin fusionar (cabeza igual a la que se fusiono, o ya contenida en main).
# mergeCommit.oid lo da GitHub con squash, merge o rebase. Si no se puede saber, NO VERIFICABLE.
p1() {
  [ "$gh_ok" = 1 ] || { res 1 "$NV" "sin gh autenticado"; return; }
  local r855 r669 est base moid fusionada head malas=""
  r855=$(gh pr view 855 --repo "$R" --json state,baseRefName,mergeCommit,headRefOid \
           --jq '.state + " " + .baseRefName + " " + (.mergeCommit.oid // "-") + " " + (.headRefOid // "-")' 2>/dev/null) \
    || { res 1 "$NV" "no se pudo leer el PR 855"; return; }
  r669=$(gh pr view 669 --repo "$R" --json state,baseRefName --jq '.state + " " + .baseRefName' 2>/dev/null) \
    || { res 1 "$NV" "no se pudo leer el PR 669"; return; }
  read -r est base moid fusionada <<<"$r855"
  [ "$r669" = "MERGED main" ] || malas="$malas PR 669 ($r669);"
  if [ "$est" != MERGED ] || { [ "$base" != integra/autorizacion-fase1 ] && [ "$base" != main ]; }; then
    malas="$malas PR 855 ($est $base);"
  fi
  if [ -n "$malas" ]; then res 1 FALLA "sin fusionar como debe:$malas"; return; fi
  [ ${#moid} -eq 40 ] || { res 1 "$NV" "el PR 855 no da el commit de fusión"; return; }
  head=$(gh api "repos/$R/branches/integra/autorizacion-fase1" --jq .commit.sha 2>/dev/null) \
    || { res 1 "$NV" "no se pudo leer la rama integra/autorizacion-fase1"; return; }
  [ ${#head} -eq 40 ] || { res 1 "$NV" "la rama integra/autorizacion-fase1 sin cabeza legible"; return; }
  if [ "$base" = main ]; then
    en_main "$moid"
    case $? in
      1) res 1 FALLA "el commit de fusión del PR 855 (${moid:0:7}) no está en main"; return ;;
      2) res 1 "$NV" "no se pudo comparar la fusión del PR 855 con main"; return ;;
    esac
    if [ "$head" != "$fusionada" ]; then
      en_main "$head"
      case $? in
        1) res 1 FALLA "integra/autorizacion-fase1 tiene commits sin fusionar (cabeza ${head:0:7})"; return ;;
        2) res 1 "$NV" "no se pudo comparar la rama integra/autorizacion-fase1 con main"; return ;;
      esac
    fi
    res 1 PASA "PR 855 fusionado en main (${moid:0:7}); la rama no tiene commits propios pendientes; PR 669 en main"
    return
  fi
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
  hall=$(grep -n -iE 'hallazgo|discrepancia[s]* abiert' "$ficha873" | grep -ivE 'IT-|ficha|nota|sin discrepancia|ninguno' | head -1)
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
  if [ -z "$lin" ]; then
    # IT-1444: un gh anterior a 2.50 no tiene `pr checks --json`; se arma lo mismo (bucket y nombre) desde statusCheckRollup.
    lin=$(gh pr view "$pr" --repo "$R" --json statusCheckRollup --jq '.statusCheckRollup[] | (if .__typename == "StatusContext" then (if .state == "SUCCESS" then "pass" elif .state == "PENDING" or .state == "EXPECTED" then "pending" else "fail" end) elif .status != "COMPLETED" then "pending" elif .conclusion == "SUCCESS" then "pass" elif .conclusion == "SKIPPED" or .conclusion == "NEUTRAL" then "skipping" else "fail" end) + "\t" + (.name // .context)' 2>/dev/null)
  fi
  [ -n "$lin" ] || { res 4 "$NV" "no se pudieron leer los checks del PR $pr"; return; }
  malos=$(printf '%s\n' "$lin" | awk -F'\t' '$1!="pass" && $1!="skipping" {print $2}' | head -3 | tr '\n' ';')
  if [ -n "$malos" ]; then res 4 FALLA "PR $pr ($est) con checks sin pasar: $malos"; return; fi
  if ! printf '%s\n' "$lin" | awk -F'\t' '$1=="pass" && $2 ~ /[Ww]indows/ {w=1} $1=="pass" && $2 ~ /[Ll]inux|[Uu]buntu/ {l=1} END {exit !(w && l)}'; then
    res 4 FALLA "PR $pr ($est) sin check de Linux y Windows en verde"; return
  fi
  res 4 PASA "PR $pr ($est) integra/autorizacion-fase1 -> main con Linux y Windows en verde"
}

# Puerta 5 (IT-1256): cada flujo tiene una corrida en verde en main que cubre el contenido del commit, y nada
# posterior la contradice. «Cubre»: las rutas del flujo (sus paths leídos en el commit, más las extra) son
# idénticas en el commit de la corrida y en el evaluado. Ante la duda, FALLA o NO VERIFICABLE.

# Lista «modo blob ruta» del árbol de $1, guardada en $tmp. 1 si no se puede leer entera.
arbol() {
  [ -f "$tmp/arbol-$1" ] && return 0
  gh api "repos/$R/git/trees/$1?recursive=1" \
    --jq '"truncated " + (.truncated | tostring), (.tree[] | select(.type != "tree") | .mode + " " + .sha + " " + .path)' \
    > "$tmp/parcial" 2>/dev/null </dev/null || return 1
  [ "$(head -n 1 "$tmp/parcial")" = "truncated false" ] || return 1
  mv "$tmp/parcial" "$tmp/arbol-$1"
}
filtrar() {
  RE="$2" awk 'NR > 1 { p = $0; sub(/^[^ ]+ [^ ]+ /, "", p); if (p ~ ENVIRON["RE"]) print }' "$tmp/arbol-$1"
}
# ¿El commit $1 tiene, en las rutas $2 (expresión), lo mismo que el evaluado? 0 sí, 1 no, 2 no se sabe.
equivale() {
  [ "$1" = "$commit" ] && return 0
  arbol "$1" && arbol "$commit" || return 2
  local a b
  a=$(filtrar "$1" "$2") || return 2
  b=$(filtrar "$commit" "$2") || return 2
  [ -n "$b" ] || return 2
  [ "$a" = "$b" ]
}
trabajos_de() { gh run view "$1" --repo "$R" --json jobs --jq '.jobs[] | .name + " " + (.conclusion // "-")' 2>/dev/null </dev/null; }
# ¿Los trabajos $2 traen en éxito todos los obligatorios del flujo $1?
cumple_trabajos() {
  local pref linea hay
  while IFS= read -r pref; do
    hay=0
    while IFS= read -r linea; do
      case "$linea" in "$pref"*) hay=1; [ "${linea##* }" = success ] || return 1 ;; esac
    done <<<"$2"
    [ $hay = 1 ] || return 1
  done <<<"$(trabajos_obligatorios "$1")"
}

p5() {
  [ "$gh_ok" = 1 ] || { res 5 "$NV" "sin gh autenticado"; return; }
  [ -n "$commit" ] || { res 5 "$NV" "no se resolvió el commit"; return; }
  local wf ev yml rutas re fecha runs jobs n parado visto id sha st co creada verde rojo malos="" bien=""
  en_main "$commit"
  case $? in
    1) res 5 FALLA "el commit ${commit:0:7} no está en main"; return ;;
    2) res 5 "$NV" "no se pudo comparar ${commit:0:7} con main"; return ;;
  esac
  fecha=$(gh api "repos/$R/commits/$commit" --jq .commit.committer.date 2>/dev/null) || fecha=""
  case "$fecha" in [0-9][0-9][0-9][0-9]-*T*Z) ;; *) res 5 "$NV" "sin fecha del commit ${commit:0:7}"; return ;; esac
  for wf in backend frontend instalador instalador-central; do
    yml=$(gh api -H "Accept: application/vnd.github.raw" "repos/$R/contents/.github/workflows/$wf.yml?ref=$commit" 2>/dev/null) \
      || { res 5 "$NV" "no se pudo leer $wf.yml en ${commit:0:7}"; return; }
    rutas=$(printf '%s\n' "$yml" | rutas_push) || { res 5 "$NV" "no se entienden las rutas de $wf.yml"; return; }
    re="^($(printf '%s\n%s\n' "$rutas" "$(rutas_extra "$wf")" \
      | sed -e 's|[.]|[.]|g' -e 's|/[*][*]$|/@@|' -e 's|[*]|[^/]*|g' -e 's|@@$|.*|' | tr '\n' '|' | sed 's/|$//'))\$"
    verde=""; rojo=""
    # Por evento: el push del servidor omite la integración, así que su verde no borra un rojo de la programada.
    for ev in push schedule workflow_dispatch; do
      runs=$(gh run list --repo "$R" --workflow "$wf.yml" --branch main --event "$ev" --limit 100 \
               --json databaseId,headSha,status,conclusion,createdAt \
               --jq '.[] | (.databaseId | tostring) + " " + .headSha + " " + .status + " " + (if (.conclusion // "") == "" then "-" else .conclusion end) + " " + .createdAt' 2>/dev/null) \
        || { res 5 "$NV" "no se pudo leer la CI de $wf"; return; }
      n=0; parado=0; visto=0
      while read -r id sha st co creada; do
        [ -n "$id" ] || continue
        n=$((n + 1))
        equivale "$sha" "$re"
        case $? in
          2) res 5 "$NV" "no se pudo comparar ${sha:0:7} con ${commit:0:7} ($wf)"; return ;;
          1) # otro contenido: si la corrida es anterior al commit, ya no quedan equivalentes más atrás
             if [[ "$creada" < "$fecha" ]]; then parado=1; break; fi
             continue ;;
        esac
        if [ "$st" != completed ]; then rojo="$rojo $id ($ev, $st en ${sha:0:7})"; visto=1; break; fi
        case "$co" in
          success|cancelled)
            jobs=$(trabajos_de "$id") || { res 5 "$NV" "no se pudieron leer los trabajos de la corrida $id"; return; }
            if [ "$co" = success ]; then
              cumple_trabajos "$wf" "$jobs" || continue   # con trabajos omitidos no cuenta
              verde="$id ($ev en ${sha:0:7})"; visto=1; break
            fi
            if printf '%s\n' "$jobs" | grep -E ' (failure|timed_out)$' >/dev/null; then
              rojo="$rojo $id ($ev, cancelada con fallos en ${sha:0:7})"; visto=1; break
            fi ;;
          skipped) ;;
          *) rojo="$rojo $id ($ev, $co en ${sha:0:7})"; visto=1; break ;;
        esac
      done <<<"$runs"
      if [ $visto = 0 ] && [ $parado = 0 ] && [ $n -ge 100 ]; then
        res 5 "$NV" "historia incompleta de $wf ($ev): 100 corridas sin llegar al contenido de ${commit:0:7}"; return
      fi
    done
    if [ -n "$rojo" ]; then malos="$malos $wf: rojo o sin terminar$rojo;"
    elif [ -z "$verde" ]; then malos="$malos $wf: sin corrida en verde que cubra;"
    else bien="$bien $wf $verde;"; fi
  done
  if [ -n "$malos" ]; then res 5 FALLA "CI de main no cubre ${commit:0:7}:$malos"
  else res 5 PASA "CI de main cubre ${commit:0:7}:$bien"; fi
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
    printf '%s\n' "$jobs" | grep -iE 'linux.* success$|ubuntu.* success$' >/dev/null && l=1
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
