#!/usr/bin/env bash
# Prueba de ver-pr.sh con un `gh` simulado: sin red (IT-1196).
# Uso: bash docs/herramientas/probar-ver-pr.sh [guion-a-probar]
# Necesita git. Compatible con bash 3.2.
set -u
guion=${1:-$(cd "$(dirname "$0")" && pwd)/ver-pr.sh}
T=$(mktemp -d "${TMPDIR:-/tmp}/vp.XXXXXX") || exit 2
trap 'rm -rf "$T"' EXIT
mkdir "$T/bin"

cat > "$T/bin/gh" <<'FIN_GH'
#!/usr/bin/env bash
# gh simulado. SIM_GH=exige|sin, SIM_CORRIDA=success|failure, SIM_FALLA=|registro|vacio|trabajos
permite=0; ruta=""; jq=""
for a in "$@"; do
  case $a in
    --help) echo "  -X, --method string   The HTTP method"
            [ "$SIM_GH" = exige ] && echo "      --allow-escape-sequences   Allow printing terminal escape sequences"
            exit 0 ;;
    --allow-escape-sequences)
      [ "$SIM_GH" = exige ] || { echo "unknown flag: $a" >&2; exit 1; }
      permite=1 ;;
    repos/*) ruta=$a ;;
    .*|\[*) jq=$a ;;
  esac
done
case $ruta in
  */pulls/*) echo "abc1234def clean false main" ;;
  */actions/runs\?head_sha=*)
    case $jq in .workflow_runs*) echo "1 pruebas completed $SIM_CORRIDA" ;; esac ;;
  */runs/1/jobs*)
    [ "$SIM_FALLA" != trabajos ] || { echo "HTTP 500" >&2; exit 1; }
    echo 7 ;;
  */jobs/7/logs)
    [ "$SIM_FALLA" != registro ] || { echo "HTTP 500" >&2; exit 1; }
    [ "$SIM_FALLA" != vacio ] || exit 0
    if [ "$SIM_GH" = exige ] && [ "$permite" = 0 ]; then
      echo "the response contains terminal escape sequences; pass --allow-escape-sequences to output it anyway" >&2
      exit 1
    fi
    printf '2026-01-01T00:00:00.0Z \033[31m  Pruebas.Unitarias.Clase.Caso\033 [FAIL]\033[0m\n' ;;
  *) echo "ruta no simulada: $ruta" >&2; exit 1 ;;
esac
FIN_GH
chmod +x "$T/bin/gh"

# Repositorio desechable con un remoto local, para el `git fetch` del guion.
git init -q --bare "$T/remoto.git" && git init -q "$T/repo" && git -C "$T/repo" remote add origin "$T/remoto.git" || exit 2

fallas=0
caso() { # nombre gh corrida falla codigo texto... (cada texto debe salir; ningún ESC)
  local nombre=$1 r t bien=1
  (cd "$T/repo" && PATH="$T/bin:$PATH" SIM_GH=$2 SIM_CORRIDA=$3 SIM_FALLA=$4 bash "$guion" 1) > "$T/sal" 2>&1
  r=$?
  [ "$r" = "$5" ] || bien=0
  shift 5
  for t in "$@"; do grep -q -- "$t" "$T/sal" || bien=0; done
  ! grep -q $'\x1b' "$T/sal" || bien=0
  if [ "$bien" = 1 ]; then echo "bien  $nombre"
  else echo "FALLA $nombre (salida $r)"; sed 's/^/      /' "$T/sal"; fallas=$((fallas+1)); fi
}
for gh in exige sin; do
  caso "$gh: verde dice LISTO"               $gh success ""       0 '^LISTO PR 1'
  caso "$gh: roja muestra la prueba que falla" $gh failure ""     0 'Pruebas\.Unitarias\.Clase\.Caso \[FAIL\]' '^NO PR 1'
  caso "$gh: registro ilegible lo dice"      $gh failure registro 1 'no pude leer el registro del trabajo 7' '^NO PR 1.*registro-ilegible: trabajo-7'
  caso "$gh: registro vacío lo dice"         $gh failure vacio    1 'no pude leer el registro del trabajo 7'
  caso "$gh: trabajos ilegibles lo dice"     $gh failure trabajos 1 'no pude leer los trabajos de la corrida 1' 'registro-ilegible: corrida-1'
done
echo "fallas: $fallas"
[ "$fallas" = 0 ]
