#!/usr/bin/env bash
# IT-930: prueba de puertas-instalador.sh con un gh simulado (AC-930-1 a AC-930-3). No toca GitHub.
# Uso: probar-puertas-instalador.sh   (opcional: PUERTAS_GUION=<ruta de otra copia del guion>, para mutaciones)
aqui=$(cd "$(dirname "$0")" && pwd)
guion=${PUERTAS_GUION:-$aqui/../puertas-instalador.sh}
work=$(mktemp -d "${TMPDIR:-/tmp}/puertas-XXXXXX")
trap 'rm -rf "$work"' EXIT
mkdir -p "$work/bin"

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
        view) f="$d/pr-$3.txt" ;;
        checks) f="$d/checks-$3.txt" ;;
        list) f="$d/prs-integra.txt"; case "$*" in *--search*) f="$d/it852.txt" ;; esac ;;
      esac ;;
  api) case "$2" in
        */compare/*) f="$d/compare.txt" ;;
        */branches/*) f="$d/rama.txt" ;;
        */commits/*) f="$d/commit.txt" ;;
        */runs/*/artifacts) id=${2%/artifacts}; id=${id##*/}; f="$d/art-$id.txt" ;;
      esac ;;
  run) case "$2" in
        list) all="$*"; w=${all#*--workflow }; w=${w%% *}
              case "$*" in *--branch*) f="$d/main-$w.txt" ;; *) f="$d/$w.txt" ;; esac ;;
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
for wf in backend frontend instalador instalador-central; do echo "$C completed success" > "$verde/main-$wf.txt"; done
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
salida=$(env -i PATH=/usr/bin:/bin PUERTAS_FICHA_873="$ficha_ok" bash "$guion" 2>&1); codigo=$?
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

# Modo --json: la puerta 4 en falla aparece con su estado.
con_gh rojo --json
if grep -q '"puerta":4,"estado":"FALLA"' <<<"$salida"; then ok "modo --json entrega la puerta 4 en FALLA"
else ko "modo --json"; echo "$salida"; fi

echo "---"
if [ "$fallos" = 0 ]; then echo "PASAN todas las pruebas de puertas-instalador"; exit 0; fi
echo "FALLAN $fallos pruebas"; exit 1
