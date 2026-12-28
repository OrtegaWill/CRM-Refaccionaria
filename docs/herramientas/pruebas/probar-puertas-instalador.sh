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
echo "MERGED integra/autorizacion-fase1" > "$verde/pr-716.txt"
echo "MERGED main" > "$verde/pr-669.txt"
echo 0 > "$verde/compare.txt"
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
atrasada="$work/atrasada"; cp -R "$verde" "$atrasada"; echo 3 > "$atrasada/compare.txt"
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

# Puerta 1: 669 sin fusionar en main es FALLA (AC-930-1); integra atrasada con codigo de main es FALLA.
con_gh abierto
if [ "$codigo" != 0 ] && grep -Eq 'Puerta 1 +FALLA.*669' <<<"$salida"; then ok "AC-930-1 669 abierto impide PASA (puerta 1)"
else ko "AC-930-1 669 abierto (codigo $codigo)"; echo "$salida"; fi

con_gh atrasada
if [ "$codigo" != 0 ] && grep -Eq 'Puerta 1 +FALLA.*atrasada' <<<"$salida"; then ok "AC-930-1 integra atrasada impide PASA (puerta 1)"
else ko "AC-930-1 integra atrasada (codigo $codigo)"; echo "$salida"; fi

# Modo --json: la puerta 4 en falla aparece con su estado.
con_gh rojo --json
if grep -q '"puerta":4,"estado":"FALLA"' <<<"$salida"; then ok "modo --json entrega la puerta 4 en FALLA"
else ko "modo --json"; echo "$salida"; fi

# IT-1078: el grep del sistema no basta (GNU acepta «\|» en BRE y BSD no). Una funcion grep falsa,
# cargada solo en el guion por BASH_ENV, simula cada sabor sin depender de la maquina.
cat > "$work/grep-falso.sh" <<'EOF'
grep() {
  local a ere=0 alt=0 args
  for a in "$@"; do
    case "$a" in -*E*) ere=1 ;; *'\|'*) alt=1 ;; esac
  done
  if [ "$ere" = 0 ] && [ "$alt" = 1 ]; then
    [ "$GREP_SABOR" = bsd ] && return 1   # BSD: «\|» no es alternancia, no hay coincidencia
    args=()
    for a in "$@"; do args[${#args[@]}]=${a//\\\|/|}; done   # GNU: «\|» si alterna
    command grep -E "${args[@]}"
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
  con_sabor $sabor linrojo "$ficha_ok"; espera "IT-1078 [$sabor] puerta 7 Linux en falla impide PASA" no0 7 FALLA
  con_sabor $sabor verde "$ficha_abierta"; espera "IT-1078 [$sabor] puerta 3 hallazgo sin ficha es FALLA" no0 3 FALLA
  con_sabor $sabor verde "$ficha_disc"; espera "IT-1078 [$sabor] puerta 3 discrepancia abierta es FALLA" no0 3 FALLA
  con_sabor $sabor verde "$ficha_atendida"; espera "IT-1078 [$sabor] puerta 3 hallazgo con ficha pasa" 0 3 PASA
done

echo "---"
if [ "$fallos" = 0 ]; then echo "PASAN todas las pruebas de puertas-instalador"; exit 0; fi
echo "FALLAN $fallos pruebas"; exit 1
