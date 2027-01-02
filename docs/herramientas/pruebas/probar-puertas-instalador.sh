#!/usr/bin/env bash
# IT-930: prueba de puertas-instalador.sh con un gh simulado (AC-930-1 a AC-930-3). No toca GitHub.
# Uso: probar-puertas-instalador.sh   (opcional: PUERTAS_GUION=<ruta de otra copia del guion>, para mutaciones)
aqui=$(cd "$(dirname "$0")" && pwd)
guion=${PUERTAS_GUION:-$aqui/../puertas-instalador.sh}
work=$(mktemp -d "${TMPDIR:-/tmp}/puertas-XXXXXX")
trap 'rm -rf "$work"' EXIT
mkdir -p "$work/bin"

# IT-1078: el sed de BSD (macOS) exige «;» (o salto de línea) antes de «}»; GNU y busybox no. Este doble exige «;»
# en cualquier máquina, para los sed de esta prueba (y del guion en el sabor bsd, más abajo).
cat > "$work/sed-bsd.sh" <<'EOF'
sed() {
  local a
  for a in "$@"; do
    case "$a" in *[!\;{]\}*) echo "sed (BSD): falta «;» antes de «}»: $a" >&2; return 1 ;; esac
  done
  command sed "$@"
}
EOF
. "$work/sed-bsd.sh"

# gh simulado: responde con los archivos de $FAKE_GH_DIR, ya en la forma que darían --jq.
cat > "$work/bin/gh" <<'EOF'
#!/usr/bin/env bash
d=${FAKE_GH_DIR:?}
case "$1 $2" in
  "auth status") [ -e "$d/sin-auth" ] && exit 1; exit 0 ;;
esac
f=""
case "$1" in
  pr) case "$2" in
        view) f="$d/pr-$3.txt"
              case "$*" in *statusCheckRollup*) f="$d/rollup-$3.txt"
                # JSON crudo: se aplica el filtro --jq que pide el guion con el jq real (así se prueba la traducción de estados).
                if [ -f "$d/rollup-$3.json" ]; then
                  expr=""; prev=""; for a in "$@"; do [ "$prev" = "--jq" ] && expr=$a; prev=$a; done
                  jq -r "$expr" "$d/rollup-$3.json"; exit $?
                fi ;; esac ;;
        checks) [ -e "$d/gh-viejo" ] && { echo "unknown flag: --json" >&2; exit 1; }; f="$d/checks-$3.txt" ;;
        list) f="$d/prs-integra.txt"; case "$*" in *--search*) f="$d/it852.txt" ;; esac ;;
      esac ;;
  api) url=""; for a in "$@"; do case "$a" in repos/*) url=$a ;; esac; done
      case "$url" in
        */compare/*) id=${url##*/compare/}; f="$d/comp-${id%%...*}.txt" ;;
        */branches/*) f="$d/rama.txt" ;;
        */contents/*) id=${url##*/workflows/}; f="$d/yml-${id%%[?]*}" ;;
        */git/trees/*) id=${url##*/trees/}; f="$d/tree-${id%%[?]*}.txt" ;;
        */commits/*) f="$d/commit.txt"; case "$*" in *committer*) f="$d/fecha.txt" ;; esac ;;
        */runs/*/artifacts) id=${url%/artifacts}; id=${id##*/}; f="$d/art-$id.txt" ;;
      esac ;;
  run) case "$2" in
        list) all="$*"; w=${all#*--workflow }; w=${w%% *}
              case "$all" in
                *--branch*) ev=${all#*--event }; ev=${ev%% *}; [ -e "$d/falla-$w" ] && exit 1
                  f="$d/run-$w-$ev.txt"; [ -f "$f" ] || exit 0 ;;
                *) f="$d/$w.txt" ;;
              esac ;;
        view) f="$d/jobs-$3.txt" ;;
      esac ;;
esac
[ -n "$f" ] && [ -f "$f" ] || exit 1
cat "$f"
EOF
chmod +x "$work/bin/gh"

C=1111111111111111111111111111111111111111
verde="$work/verde"; mkdir -p "$verde"
echo "$C" > "$verde/commit.txt"
# PR 855 fusionado con squash: su commit de fusion (mergeCommit) es la cabeza de la rama.
echo "MERGED integra/autorizacion-fase1 $C" > "$verde/pr-855.txt"
echo "$C" > "$verde/rama.txt"
echo "MERGED main" > "$verde/pr-669.txt"
echo 1 > "$verde/it852.txt"
echo "12 MERGED" > "$verde/prs-integra.txt"
printf 'pass\tLinux (ubuntu)\npass\tWindows\n' > "$verde/checks-12.txt"
echo "identical" > "$verde/comp-$C.txt"
echo "2026-01-02T09:00:00Z" > "$verde/fecha.txt"
S=3333333333333333333333333333333333333333   # commit anterior con corrida
X=5555555555555555555555555555555555555555   # otro contenido
FLUJOS="backend frontend instalador instalador-central"
for wf in $FLUJOS; do cp "$aqui/../../../.github/workflows/$wf.yml" "$verde/yml-$wf.yml"; done
P=refaccionarias-platform
ARBOL=".gitattributes .github/workflows/backend.yml .github/workflows/frontend.yml .github/workflows/instalador.yml
  .github/workflows/instalador-central.yml $P/src/backend/x.cs $P/src/frontend/app.ts $P/src/frontend/package.json
  $P/instalador/comun/empaquetar.sh $P/instalador/central/instalar.sh $P/database/migrations/x.sql
  docs/herramientas/descargar-imagen.sh docs/herramientas/grupos-ci.py docs/estado.md
  $P/docs/manual-usuario/guia.md $P/docs/02-requirements/permisos.md"
# arbol [ruta cambiada]: el árbol simulado, con otro blob en esa ruta.
arbol() {
  echo "truncated false"
  for r in $ARBOL; do if [ "$r" = "${1:-}" ]; then echo "100644 bbbb $r"; else echo "100644 aaaa $r"; fi; done
}
arbol > "$verde/tree-$C.txt"
# corrida <escenario> <flujo> <evento> <id> <sha> <estado> <conclusión> <creada>  (añade al final: van de nueva a vieja)
corrida() { echo "$4 $5 $6 $7 $8" >> "$work/$1/run-$2.yml-$3.txt"; }
jobs_backend() { printf 'Servidor: compilar una vez (Release) success\nServidor: compilar, analizar y probar success\nServidor: contadores (x) success\nServidor: herramientas de demostración success\nServidor (Windows): compilar success\nServidor: integración (${{ matrix.grupo }}) skipped\n'; }
jobs_frontend() { printf 'Frontend (ubuntu-latest): compilar success\nFrontend (windows-latest): compilar success\n'; }
jobs_instalador() { printf 'Linux: instalar (MySQL instalar) success\nWindows: instalar (pwsh) success\nDemo regenerada skipped\n'; }
jobs_instalador_central() { printf 'Central en Linux: probar-central-linux.sh success\n'; }
n=100
for wf in $FLUJOS; do
  n=$((n + 1))
  echo "$n $C completed success 2026-01-02T10:00:00Z" > "$verde/run-$wf.yml-push.txt"
  "jobs_${wf//-/_}" > "$verde/jobs-$n.txt"
done   # 101 backend, 102 frontend, 103 instalador, 104 central
echo "$C completed success push 900" > "$verde/secretos.yml.txt"
printf '%s completed success workflow_dispatch 901\n%s completed success workflow_dispatch 902\n' "$C" "$C" > "$verde/instalador.txt"
echo "Ubuntu success" > "$verde/jobs-901.txt"; echo "Windows success" > "$verde/jobs-902.txt"
echo "paquete-linux" > "$verde/art-901.txt"; echo "paquete-windows" > "$verde/art-902.txt"

ficha_ok="$work/ficha-ok.md"; printf '# IT-873\nResultado: pasada sin discrepancias abiertas.\nHallazgos: ninguno, ver nota de cierre.\n' > "$ficha_ok"
ficha_mal="$work/ficha-mal.md"; printf '# IT-873\nEstado: pendiente.\n' > "$ficha_mal"

rojo="$work/rojo"; cp -R "$verde" "$rojo"; printf 'pass\tLinux (ubuntu)\nfail\tWindows\n' > "$rojo/checks-12.txt"
abierto="$work/abierto"; cp -R "$verde" "$abierto"; echo "OPEN main" > "$abierto/pr-669.txt"
pendiente="$work/pendiente"; cp -R "$verde" "$pendiente"; printf 'pass\tLinux (ubuntu)\npass\tWindows\npending\tFrontend\n' > "$pendiente/checks-12.txt"
rojootro="$work/rojootro"; cp -R "$verde" "$rojootro"; printf 'pass\tLinux (ubuntu)\npass\tWindows\nfail\tFrontend\n' > "$rojootro/checks-12.txt"
sinfusion="$work/sinfusion"; cp -R "$verde" "$sinfusion"; echo "2222222222222222222222222222222222222222" > "$sinfusion/rama.txt"
abierto855="$work/abierto855"; cp -R "$verde" "$abierto855"; echo "OPEN integra/autorizacion-fase1 -" > "$abierto855/pr-855.txt"
sinmc="$work/sinmc"; cp -R "$verde" "$sinmc"; echo "MERGED integra/autorizacion-fase1 -" > "$sinmc/pr-855.txt"
sinrama="$work/sinrama"; cp -R "$verde" "$sinrama"; rm "$sinrama/rama.txt"
mainavanza="$work/mainavanza"; cp -R "$verde" "$mainavanza"; echo 3 > "$mainavanza/compare.txt"
sinauth="$work/sinauth"; cp -R "$verde" "$sinauth"; touch "$sinauth/sin-auth"

fallos=0
ok() { echo "ok    $1"; }
ko() { echo "FALLO $1"; fallos=$((fallos + 1)); }

# con_gh <escenario> [args]: corre el guion con el gh simulado; deja salida y codigo.
con_gh() { salida=$(env FAKE_GH_DIR="$work/$1" PUERTAS_FICHA_873="$ficha_ok" PATH="$work/bin:$PATH" bash "$guion" "${@:2}" 2>&1); codigo=$?; }

# AC-930-2: todo verde sale 0.
con_gh verde
if [ "$codigo" = 0 ] && grep -q 'Todas las puertas pasan' <<<"$salida"; then ok "AC-930-2 todo verde sale 0"
else ko "AC-930-2 todo verde (codigo $codigo)"; echo "$salida"; fi

# AC-930-1: un check rojo sale distinto de 0 y nombra la puerta 4.
con_gh rojo
if [ "$codigo" != 0 ] && grep -Eq 'Puerta 4 +FALLA' <<<"$salida"; then ok "AC-930-1 check rojo nombra la puerta 4"
else ko "AC-930-1 check rojo (codigo $codigo)"; echo "$salida"; fi

# AC-930-1: un PR de la puerta 1 abierto sale distinto de 0 y la nombra.
con_gh abierto
if [ "$codigo" != 0 ] && grep -Eq 'Puerta 1 +FALLA' <<<"$salida"; then ok "AC-930-1 PR abierto nombra la puerta 1"
else ko "AC-930-1 PR abierto (codigo $codigo)"; echo "$salida"; fi

# IT-873 sin marca «Resultado» es FALLA de la puerta 3, no PASA.
salida=$(env FAKE_GH_DIR="$work/verde" PUERTAS_FICHA_873="$ficha_mal" PATH="$work/bin:$PATH" bash "$guion" 2>&1); codigo=$?
if [ "$codigo" != 0 ] && grep -Eq 'Puerta 3 +FALLA' <<<"$salida"; then ok "IT-873 sin resultado es FALLA (puerta 3)"
else ko "IT-873 sin resultado (codigo $codigo)"; fi

# AC-930-3: sin gh (no instalado) dice NO VERIFICABLE, sale 2 y ninguna puerta remota pasa.
salida=$(env -i PATH=/usr/bin:/bin PUERTAS_FICHA_873="$ficha_ok" "$BASH" "$guion" 2>&1); codigo=$?
if [ "$codigo" = 2 ] && grep -q 'NO VERIFICABLE' <<<"$salida" && ! grep -Eq 'Puerta [1245678] +PASA' <<<"$salida"; then ok "AC-930-3 sin gh sale 2, no PASA"
else ko "AC-930-3 sin gh (codigo $codigo)"; echo "$salida"; fi

# AC-930-3: gh instalado pero sin sesion (gh auth status falla) sale 2, no PASA.
salida=$(env FAKE_GH_DIR="$sinauth" PUERTAS_FICHA_873="$ficha_ok" PATH="$work/bin:$PATH" bash "$guion" 2>&1); codigo=$?
if [ "$codigo" = 2 ] && ! grep -Eq 'Puerta [1245678] +PASA' <<<"$salida"; then ok "AC-930-3 gh sin sesion sale 2, no PASA"
else ko "AC-930-3 gh sin sesion (codigo $codigo)"; fi

# Un check pendiente (no Windows ni Linux) impide PASA (AC-930-1).
con_gh pendiente
if [ "$codigo" != 0 ] && grep -Eq 'Puerta 4 +FALLA.*Frontend' <<<"$salida"; then ok "AC-930-1 check pendiente impide PASA"
else ko "AC-930-1 check pendiente (codigo $codigo)"; echo "$salida"; fi

# Un check en rojo distinto de Windows tambien impide PASA (AC-930-1).
con_gh rojootro
if [ "$codigo" != 0 ] && grep -Eq 'Puerta 4 +FALLA.*Frontend' <<<"$salida"; then ok "AC-930-1 check rojo (Frontend) impide PASA"
else ko "AC-930-1 check rojo Frontend (codigo $codigo)"; echo "$salida"; fi

# Puerta 1 (IT-1234): 669 sin fusionar en main es FALLA (AC-930-1).
con_gh abierto
if [ "$codigo" != 0 ] && grep -Eq 'Puerta 1 +FALLA.*669' <<<"$salida"; then ok "AC-930-1 669 abierto impide PASA (puerta 1)"
else ko "AC-930-1 669 abierto (codigo $codigo)"; echo "$salida"; fi

# AC-1234-1: PR 855 fusionado (squash) y rama sin commits propios = PASA de la puerta 1.
con_gh verde
if grep -Eq 'Puerta 1 +PASA' <<<"$salida"; then ok "AC-1234-1 fusionada con squash da PASA (puerta 1)"
else ko "AC-1234-1 fusionada da PASA (codigo $codigo)"; echo "$salida"; fi

# AC-1234-1: main que avanzo despues de la fusion no cuenta como trabajo pendiente de la rama.
con_gh mainavanza
if grep -Eq 'Puerta 1 +PASA' <<<"$salida"; then ok "AC-1234-1 main con avance posterior sigue en PASA (puerta 1)"
else ko "AC-1234-1 main con avance (codigo $codigo)"; echo "$salida"; fi

# AC-1234-2: la rama con commits sin fusionar (cabeza distinta de la fusion del 855) es FALLA.
con_gh sinfusion
if [ "$codigo" != 0 ] && grep -Eq 'Puerta 1 +FALLA.*commits sin fusionar' <<<"$salida"; then ok "AC-1234-2 commits sin fusionar son FALLA (puerta 1)"
else ko "AC-1234-2 commits sin fusionar (codigo $codigo)"; echo "$salida"; fi

# AC-1234-2: PR 855 todavia abierto es FALLA.
con_gh abierto855
if [ "$codigo" != 0 ] && grep -Eq 'Puerta 1 +FALLA.*855' <<<"$salida"; then ok "AC-1234-2 PR 855 abierto es FALLA (puerta 1)"
else ko "AC-1234-2 PR 855 abierto (codigo $codigo)"; echo "$salida"; fi

# AC-1234-3: sin commit de fusion legible o sin rama legible no se puede saber: NO VERIFICABLE, nunca PASA.
con_gh sinmc
if [ "$codigo" = 2 ] && grep -Eq 'Puerta 1 +NO VERIFICABLE' <<<"$salida" && ! grep -Eq 'Puerta 1 +PASA' <<<"$salida"; then ok "AC-1234-3 sin commit de fusion es NO VERIFICABLE (puerta 1)"
else ko "AC-1234-3 sin commit de fusion (codigo $codigo)"; echo "$salida"; fi

con_gh sinrama
if [ "$codigo" = 2 ] && grep -Eq 'Puerta 1 +NO VERIFICABLE' <<<"$salida" && ! grep -Eq 'Puerta 1 +PASA' <<<"$salida"; then ok "AC-1234-3 rama sin datos es NO VERIFICABLE (puerta 1)"
else ko "AC-1234-3 rama sin datos (codigo $codigo)"; echo "$salida"; fi

# --- IT-1256: puerta 1 con el 855 fusionado directamente en main ---
M=7777777777777777777777777777777777777777   # commit de fusión en main
H=8888888888888888888888888888888888888888   # cabeza fusionada de la rama
H2=9999999999999999999999999999999999999999  # cabeza con commits posteriores
esc() { rm -rf "${work:?}/$1"; cp -R "$verde" "$work/$1"; }
pmain() { esc "$1"; echo "MERGED main $M $H" > "$work/$1/pr-855.txt"; echo "$H" > "$work/$1/rama.txt"; echo ahead > "$work/$1/comp-$M.txt"; echo ahead > "$work/$1/comp-$H.txt"; }
# caso <nombre> <escenario> <puerta> <PASA|FALLA|NO VERIFICABLE> [texto que debe traer la línea]
caso() {
  con_gh "$2"
  local linea bien=1
  linea=$(grep -E "^Puerta $3 " <<<"$salida")
  grep -Eq "^Puerta $3 +$4 " <<<"$linea" || bien=0
  if [ -n "${5:-}" ]; then grep -qF -- "$5" <<<"$linea" || bien=0; fi
  [ "$4" != "NO VERIFICABLE" ] || [ "$codigo" != 0 ] || bien=0
  [ "$4" != FALLA ] || [ "$codigo" = 1 ] || bien=0
  if [ $bien = 1 ]; then ok "$1"; else ko "$1 (codigo $codigo)"; echo "$salida"; fi
}

# IT-1444: con un gh sin `pr checks --json` (anterior a 2.50) la puerta 4 se arma desde statusCheckRollup, con el mismo resultado. Se prueba con JSON
# crudo y el jq real (si no hay jq, SALTA).
rj() {  # nombre-del-check tipo estado-o-conclusión [status]
  case "$2" in
    CheckRun) printf '{"__typename":"CheckRun","name":"%s","status":"%s","conclusion":"%s"}' "$1" "${4:-COMPLETED}" "$3" ;;
    StatusContext) printf '{"__typename":"StatusContext","context":"%s","state":"%s"}' "$1" "$3" ;;
  esac
}
viejo() {  # escenario check...   (cada check ya en JSON)
  local e="$work/$1"; shift; cp -R "$verde" "$e"; touch "$e/gh-viejo"
  { printf '{"statusCheckRollup":['; local c=0; for x in "$@"; do [ $c = 0 ] || printf ','; printf '%s' "$x"; c=1; done; printf ']}'; } > "$e/rollup-12.json"
}
if command -v jq > /dev/null 2>&1; then
  viejo viejo "$(rj 'Linux (ubuntu)' CheckRun SUCCESS)" "$(rj Windows CheckRun SUCCESS)" "$(rj Lento CheckRun SKIPPED)" "$(rj Neutro CheckRun NEUTRAL)" "$(rj 'ci/externo' StatusContext SUCCESS)"
  viejo viejorojo "$(rj 'Linux (ubuntu)' CheckRun SUCCESS)" "$(rj Windows CheckRun FAILURE)"
  viejo viejopend "$(rj 'Linux (ubuntu)' CheckRun SUCCESS)" "$(rj Windows CheckRun SUCCESS)" "$(rj Frontend CheckRun '' IN_PROGRESS)"
  viejo viejoctx "$(rj 'Linux (ubuntu)' CheckRun SUCCESS)" "$(rj Windows CheckRun SUCCESS)" "$(rj 'ci/externo' StatusContext FAILURE)"
  viejo viejoctxp "$(rj 'Linux (ubuntu)' CheckRun SUCCESS)" "$(rj Windows CheckRun SUCCESS)" "$(rj 'ci/externo' StatusContext PENDING)"
  caso "IT-1444 gh viejo: checks en verde (SUCCESS, SKIPPED, NEUTRAL, estado externo) pasa la puerta 4" viejo 4 PASA
  caso "IT-1444 gh viejo: un check FAILURE falla la puerta 4" viejorojo 4 FALLA Windows
  caso "IT-1444 gh viejo: un check sin terminar falla la puerta 4" viejopend 4 FALLA Frontend
  caso "IT-1444 gh viejo: un estado externo en FAILURE falla la puerta 4" viejoctx 4 FALLA "ci/externo"
  caso "IT-1444 gh viejo: un estado externo PENDING falla la puerta 4" viejoctxp 4 FALLA "ci/externo"
else echo "SALTA jq no está instalado: no se prueba la puerta 4 con gh viejo"; fi
viejosin="$work/viejosin"; cp -R "$verde" "$viejosin"; touch "$viejosin/gh-viejo"
caso "IT-1444 gh viejo sin poder leer nada: NO VERIFICABLE" viejosin 4 "NO VERIFICABLE" "no se pudieron leer los checks"

pmain m-ok;                                                   caso "p1 855 en main pasa" m-ok 1 PASA
pmain m-squash; echo diverged > "$work/m-squash/comp-$H.txt"; caso "p1 squash: la rama es lo fusionado" m-squash 1 PASA
pmain m-adel; echo "$H2" > "$work/m-adel/rama.txt"; echo ahead > "$work/m-adel/comp-$H2.txt"
caso "p1 rama movida a algo que ya está en main pasa" m-adel 1 PASA
pmain m-rama; echo "$H2" > "$work/m-rama/rama.txt"; echo diverged > "$work/m-rama/comp-$H2.txt"
caso "p1 rama con commits posteriores falla" m-rama 1 FALLA "commits sin fusionar"
for st in diverged behind; do
  pmain m-fuera; echo $st > "$work/m-fuera/comp-$M.txt";      caso "p1 fusión fuera de main falla ($st)" m-fuera 1 FALLA "no está en main"
done
pmain m-nc; rm "$work/m-nc/comp-$M.txt";                      caso "p1 sin comparar la fusión" m-nc 1 "NO VERIFICABLE"
pmain m-raro; echo "" > "$work/m-raro/comp-$M.txt";           caso "p1 comparación vacía" m-raro 1 "NO VERIFICABLE"
pmain m-nch; echo "$H2" > "$work/m-nch/rama.txt";             caso "p1 sin comparar la rama" m-nch 1 "NO VERIFICABLE"
pmain m-abierto; echo "OPEN main - $H" > "$work/m-abierto/pr-855.txt";     caso "p1 855 abierto a main falla" m-abierto 1 FALLA 855
pmain m-cerrado; echo "CLOSED main - $H" > "$work/m-cerrado/pr-855.txt";   caso "p1 855 cerrado sin fusionar falla" m-cerrado 1 FALLA 855
pmain m-base; echo "MERGED otra $M $H" > "$work/m-base/pr-855.txt";        caso "p1 855 con otra base falla" m-base 1 FALLA 855
pmain m-669; echo "OPEN main" > "$work/m-669/pr-669.txt";                  caso "p1 855 en main y 669 abierto falla" m-669 1 FALLA 669
pmain m-sinmc; echo "MERGED main - $H" > "$work/m-sinmc/pr-855.txt";       caso "p1 sin commit de fusión" m-sinmc 1 "NO VERIFICABLE"
pmain m-sinrama; rm "$work/m-sinrama/rama.txt";                            caso "p1 sin rama" m-sinrama 1 "NO VERIFICABLE"

# --- IT-1256: puerta 5 ---
# anterior <escenario> <ruta cambiada> [flujos]: la corrida de esos flujos es de S, que difiere de C en esa ruta.
anterior() {
  esc "$1"; arbol "$2" > "$work/$1/tree-$S.txt"
  local wf
  for wf in ${3:-$FLUJOS}; do sed -i.bak "s/ $C .*/ $S completed success 2026-01-01T10:00:00Z/" "$work/$1/run-$wf.yml-push.txt"; done
}
# fallan <nombre> <ruta> <flujos que deben fallar, en orden>: tabla de rutas y extras (AC-1256-2 a 4).
fallan() {
  anterior tabla "$2"
  con_gh tabla
  local linea got="" wf
  linea=$(grep -E '^Puerta 5 ' <<<"$salida")
  for wf in $FLUJOS; do case "$linea" in *" $wf: sin corrida"*) got="$got $wf" ;; esac; done
  got=${got# }
  if [ "$got" = "$3" ] && { [ -n "$3" ] || grep -Eq '^Puerta 5 +PASA' <<<"$linea"; }; then ok "$1"
  else ko "$1: fallan «${got}», se esperaba «$3»"; echo "$salida"; fi
}
T="backend frontend instalador instalador-central"
fallan "AC-1256-2 solo docs/estado.md" docs/estado.md ""
anterior solodocs docs/estado.md
caso "AC-1256-2 nombra la corrida y el commit que cubre" solodocs 5 PASA "frontend 102 (push en 3333333)"
fallan "AC-1256-3 src/frontend" $P/src/frontend/app.ts "frontend instalador instalador-central"
fallan "AC-1256-3 src/backend" $P/src/backend/x.cs "backend instalador instalador-central"
fallan "AC-1256-3 migraciones" $P/database/migrations/x.sql "backend instalador instalador-central"
fallan "AC-1256-3 instalador/central" $P/instalador/central/instalar.sh "backend instalador instalador-central"
fallan "AC-1256-3 el propio flujo" .github/workflows/frontend.yml "frontend"
fallan "AC-1256-4 extra: manual" $P/docs/manual-usuario/guia.md "frontend"
fallan "AC-1256-4 extra: permisos.md" $P/docs/02-requirements/permisos.md "backend frontend"
fallan "AC-1256-4 extra: .gitattributes" .gitattributes "$T"
fallan "AC-1256-4 extra: descargar-imagen.sh" docs/herramientas/descargar-imagen.sh "backend"
fallan "AC-1256-4 extra: package.json" $P/src/frontend/package.json "$T"

esc sched; corrida sched backend schedule 111 $C completed failure 2026-01-02T09:30:00Z
caso "AC-1256-5 rojo de la programada no lo borra un push verde" sched 5 FALLA " 111 (schedule, failure"
for co in timed_out startup_failure action_required; do
  esc otro; corrida otro frontend push 112 $C completed $co 2026-01-02T11:00:00Z
  sed -i.bak -e '1{h;d;}' -e '2{G;}' "$work/otro/run-frontend.yml-push.txt"
  caso "AC-1256-5 $co posterior falla" otro 5 FALLA " 112 (push, $co"
done
esc viejo; arbol $P/src/backend/x.cs > "$work/viejo/tree-$X.txt"
corrida viejo backend schedule 113 $X completed failure 2026-01-01T09:00:00Z
corrida viejo backend workflow_dispatch 114 $X completed failure 2026-01-02T12:00:00Z
caso "AC-1256-6 rojo de otro contenido no cuenta" viejo 5 PASA
for st in in_progress queued; do
  esc curso; corrida curso instalador schedule 115 $C $st - 2026-01-02T11:00:00Z
  caso "AC-1256-7 corrida $st sobre el mismo contenido" curso 5 FALLA " 115 (schedule, $st"
done
# cancelada <escenario> <trabajos> [sin verde anterior]
cancelada() {
  esc "$1"; echo "116 $C completed cancelled 2026-01-02T11:00:00Z" > "$work/$1/nueva"
  [ -n "${3:-}" ] || cat "$work/$1/run-backend.yml-push.txt" >> "$work/$1/nueva"
  mv "$work/$1/nueva" "$work/$1/run-backend.yml-push.txt"; printf '%b' "$2" > "$work/$1/jobs-116.txt"
}
cancelada can1 ""
caso "AC-1256-8 cancelada sin trabajos no contradice" can1 5 PASA "backend 101"
cancelada can2 'Servidor: contadores (x) failure\nServidor (Windows): y cancelled\n'
caso "AC-1256-8 cancelada con un trabajo fallido falla" can2 5 FALLA "cancelada con fallos"
cancelada can3 "" solo
caso "AC-1256-8 solo canceladas no cubre" can3 5 FALLA "backend: sin corrida"
esc pr; mv "$work/pr/run-backend.yml-push.txt" "$work/pr/run-backend.yml-pull_request.txt"
caso "AC-1256-9 el verde de pull_request no cubre" pr 5 FALLA "backend: sin corrida"
esc disp; mv "$work/disp/run-instalador.yml-push.txt" "$work/disp/run-instalador.yml-workflow_dispatch.txt"
caso "AC-1256-9 la corrida manual sí cubre" disp 5 PASA "instalador 103 (workflow_dispatch"
for wf_id in backend:101 frontend:102 instalador:103 instalador-central:104; do
  wf=${wf_id%:*}; id=${wf_id#*:}
  esc omit; sed -i.bak '1s/success$/skipped/' "$work/omit/jobs-$id.txt"
  caso "AC-1256-10 $wf con un trabajo obligatorio omitido" omit 5 FALLA "$wf: sin corrida"
done
esc omit2; grep -v '^Windows' "$verde/jobs-103.txt" > "$work/omit2/jobs-103.txt"
caso "AC-1256-10 sin el trabajo de Windows no cubre" omit2 5 FALLA "instalador: sin corrida"

nv() { caso "AC-1256-11 $1" "$2" 5 "NO VERIFICABLE"; }
esc n1; rm "$work/n1/yml-frontend.yml";                                  nv "sin el flujo" n1
esc n2; printf 'on:\n  push:\n    branches: [main]\n' > "$work/n2/yml-frontend.yml";            nv "sin paths" n2
esc n3; printf "on:\n  push:\n    paths:\n      - 'a/**'\n      - '!a/b'\n" > "$work/n3/yml-frontend.yml";  nv "con negación" n3
esc n4; printf "on:\n  push:\n    paths-ignore:\n      - 'docs/**'\n" > "$work/n4/yml-frontend.yml";         nv "paths-ignore" n4
esc n5; printf "on:\n  push:\n    paths: ['a/**']\n" > "$work/n5/yml-frontend.yml";                          nv "lista en línea" n5
esc n6; printf "on:\n  push:\n    paths:\n      - 'a/**/b'\n" > "$work/n6/yml-frontend.yml";                nv "** en medio" n6
anterior n7 docs/estado.md; sed -i.bak 's/truncated false/truncated true/' "$work/n7/tree-$S.txt";          nv "árbol truncado" n7
anterior n8 docs/estado.md; rm "$work/n8/tree-$S.txt";                                                       nv "sin árbol" n8
esc n9; touch "$work/n9/falla-backend.yml";                                                                   nv "sin lista de corridas" n9
esc n10; rm "$work/n10/jobs-102.txt";                                                                         nv "sin trabajos" n10
esc n11; rm "$work/n11/comp-$C.txt";                                                                          nv "sin comparar con main" n11
esc n12; rm "$work/n12/fecha.txt";                                                                            nv "sin fecha del commit" n12
esc n13; arbol $P/src/frontend/app.ts > "$work/n13/tree-$X.txt"; : > "$work/n13/run-frontend.yml-push.txt"
for i in $(seq 1 100); do corrida n13 frontend push $((200 + i)) $X completed success 2026-01-03T10:00:00Z; done
nv "100 corridas posteriores de otro contenido: historia incompleta" n13
esc fuera; echo diverged > "$work/fuera/comp-$C.txt";  caso "AC-1256-14 commit que no está en main" fuera 5 FALLA "no está en main"

# AC-1256-12: rutas leídas de los flujos reales (literales propios, L4).
rutas() { bash "$guion" --rutas "$aqui/../../../.github/workflows/$1.yml" | tr '\n' ' '; }
r() {
  local got; got=$(rutas "$1")
  if [ "$got" = "$2 " ]; then ok "AC-1256-12 rutas de $1"; else ko "AC-1256-12 rutas de $1: $got"; fi
}
r backend "$P/src/backend/** $P/database/** .github/workflows/backend.yml docs/herramientas/grupos-ci.py"
r frontend "$P/src/frontend/** .github/workflows/frontend.yml"
r instalador "$P/instalador/** $P/database/migrations/** $P/src/backend/** $P/src/frontend/** .github/workflows/instalador.yml"
r instalador-central "$P/instalador/central/** $P/instalador/comun/** $P/instalador/linux/lib/** $P/instalador/pruebas/probar-*central*.sh $P/instalador/pruebas/probar-red-local-extremo.sh $P/instalador/pruebas/humo-central.sh $P/instalador/linux/confiar-central.sh $P/src/backend/** $P/src/frontend/** $P/database/migrations/** .github/workflows/instalador-central.yml"

# AC-1256-13: que la 5 pase con corridas de un commit anterior no relaja la 6 ni la 7.
anterior s67 docs/estado.md; echo "$S completed success push 900" > "$work/s67/secretos.yml.txt"
printf '%s completed success workflow_dispatch 901\n' "$S" > "$work/s67/instalador.txt"
caso "AC-1256-13 la 5 pasa" s67 5 PASA
caso "AC-1256-13 la 6 sigue pidiendo el commit" s67 6 FALLA
caso "AC-1256-13 la 7 sigue pidiendo el commit" s67 7 FALLA

# Modo --json: la puerta 4 en falla aparece con su estado.
con_gh rojo --json
if grep -q '"puerta":4,"estado":"FALLA"' <<<"$salida"; then ok "modo --json entrega la puerta 4 en FALLA"
else ko "modo --json"; echo "$salida"; fi

# IT-1078: el grep del sistema no basta (GNU acepta «\|» en BRE y BSD no). Una funcion grep falsa,
# cargada solo en el guion por BASH_ENV, simula cada sabor sin depender de la maquina. En «bsd», «\|» vale
# como «|» literal (no alterna, tambien con -v); en «gnu», alterna.
cat > "$work/grep-falso.sh" <<'EOF'
[ "$GREP_SABOR" != bsd ] || . "${BASH_ENV%/*}/sed-bsd.sh"
grep() {
  local a ere=0 alt=0 args
  for a in "$@"; do
    case "$a" in -*E*) ere=1 ;; *'\|'*) alt=1 ;; esac
  done
  if [ "$ere" = 0 ] && [ "$alt" = 1 ]; then
    args=()
    for a in "$@"; do args[${#args[@]}]=${a//\\\|/|}; done
    if [ "$GREP_SABOR" = bsd ]; then command grep "${args[@]}"; else command grep -E "${args[@]}"; fi
    return
  fi
  command grep "$@"
}
EOF

linsolo="$work/linsolo"; cp -R "$verde" "$linsolo"; echo "Linux success" > "$linsolo/jobs-901.txt"
linrojo="$work/linrojo"; cp -R "$verde" "$linrojo"; echo "Linux failure" > "$linrojo/jobs-901.txt"
ficha_abierta="$work/ficha-abierta.md"; printf '# IT-873\nResultado: pasada hecha.\nHallazgo: el folio se repite.\n' > "$ficha_abierta"
ficha_disc="$work/ficha-disc.md"; printf '# IT-873\nResultado: pasada hecha.\nDiscrepancias abiertas: el saldo no cuadra.\n' > "$ficha_disc"
ficha_atendida="$work/ficha-atendida.md"; printf '# IT-873\nResultado: pasada hecha.\nHallazgo: folio repetido, ver IT-900.\n' > "$ficha_atendida"

# con_sabor <gnu|bsd> <escenario> <ficha>
con_sabor() {
  salida=$(env BASH_ENV="$work/grep-falso.sh" GREP_SABOR="$1" FAKE_GH_DIR="$work/$2" PUERTAS_FICHA_873="$3" \
    PATH="$work/bin:$PATH" bash "$guion" 2>&1); codigo=$?
}
# espera <nombre> <codigo: 0|no0> <puerta> <PASA|FALLA>
espera() {
  local bien=0
  if [ "$2" = 0 ]; then [ "$codigo" = 0 ] && bien=1; else [ "$codigo" != 0 ] && bien=1; fi
  if [ "$bien" = 1 ] && grep -Eq "Puerta $3 +$4" <<<"$salida"; then ok "$1"
  else ko "$1 (codigo $codigo)"; echo "$salida"; fi
}

for sabor in gnu bsd; do
  con_sabor $sabor linsolo "$ficha_ok"; espera "IT-1078 [$sabor] puerta 7 acepta Linux sin Ubuntu" 0 7 PASA
  con_sabor $sabor verde "$ficha_ok"; espera "IT-1078 [$sabor] puerta 7 acepta Ubuntu sin Linux" 0 7 PASA
  con_sabor $sabor linrojo "$ficha_ok"; espera "IT-1078 [$sabor] puerta 7 Linux en falla impide PASA" no0 7 FALLA
  con_sabor $sabor verde "$ficha_abierta"; espera "IT-1078 [$sabor] puerta 3 hallazgo sin ficha es FALLA" no0 3 FALLA
  con_sabor $sabor verde "$ficha_disc"; espera "IT-1078 [$sabor] puerta 3 discrepancia abierta es FALLA" no0 3 FALLA
  con_sabor $sabor verde "$ficha_atendida"; espera "IT-1078 [$sabor] puerta 3 hallazgo con ficha pasa" 0 3 PASA
done

# IT-1078: lo que GNU acepta y BSD (macOS) o bash 3.2 no. Sin contar comentarios.
gnuismos() {
  sed 's/^[[:space:]]*#.*$//' "$1" | LC_ALL=C grep -nE '\\[|+?<>bswdBSW]|grep +-[a-zA-Z]*P|sed +-[a-zA-Z]*r|sed +-i +|date +-d|readlink +-[a-z]*f|stat +-c|find .*-printf|xargs +-r|mapfile|readarray|declare +-A|\$\{[A-Za-z_]+(,,|\^\^)|\$[A-Za-z_][A-Za-z0-9_]*[^[:print:][:space:]]'
}
cat > "$work/muestra.sh" <<'EOF'
grep -i 'a\|b' f
grep 'a\+' f
grep -oP 'a' f
sed -i 's/a/b/' f
sed -r 's/(a)/b/' f
date -d yesterday
readlink -f x
echo "«$x»"
EOF
n=$(gnuismos "$work/muestra.sh" | wc -l)
if [ $((n)) = 8 ]; then ok "IT-1078 la revisión de GNU-ismos señala las 8 líneas de muestra"
else ko "IT-1078 revisión de GNU-ismos: señaló $((n)) de 8"; gnuismos "$work/muestra.sh"; fi
hallados=$(gnuismos "$guion")
if [ -z "$hallados" ]; then ok "IT-1078 el guion no usa GNU-ismos"
else ko "IT-1078 GNU-ismos en el guion"; echo "$hallados"; fi

echo "---"
if [ "$fallos" = 0 ]; then echo "PASAN todas las pruebas de puertas-instalador"; exit 0; fi
echo "FALLAN $fallos pruebas"; exit 1
