#!/usr/bin/env bash
# Prueba de probar-en-github.sh con un `gh` simulado: sin red y sin lanzar corridas (IT-1190, IT-1197).
# Uso: bash docs/herramientas/probar-probar-en-github.sh [guion-a-probar]
# Necesita git y python3, como el guion probado.
set -u
guion=${1:-$(cd "$(dirname "$0")" && pwd)/probar-en-github.sh}
T=$(mktemp -d "${TMPDIR:-/tmp}/pg.XXXXXX") || exit 2
trap 'rm -rf "$T"' EXIT
mkdir "$T/bin"

cat > "$T/bin/gh" <<'FIN'
#!/usr/bin/env bash
# gh simulado. SIM_GH=exige|sin, SIM_CORRIDA=success|failure, SIM_PASADAS=n, SIM_TRABAJOS=n, SIM_LOG=vacio|falla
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
    .*) jq=$a ;;
  esac
done
case $ruta in
  */dispatches) cat >/dev/null ;;
  */workflows/pruebas.yml/runs*) echo 1 ;;
  */jobs\?*) [ "$SIM_TRABAJOS" = 0 ] || echo "7 $SIM_CORRIDA" ;;
  */jobs/7/logs)
    [ "${SIM_LOG:-}" != falla ] || { echo "HTTP 500" >&2; exit 1; }
    [ "${SIM_LOG:-}" != vacio ] || exit 0
    if [ "$SIM_GH" = exige ] && [ "$permite" = 0 ]; then
      echo "the response contains terminal escape sequences; pass --allow-escape-sequences to output it anyway" >&2
      exit 1
    fi
    f=0; res=Passed; [ "$SIM_CORRIDA" = success ] || { f=1; res=Failed; }
    printf '2026-01-01T00:00:00.0Z \033[36;1mecho\033[0m\n'
    # ESC suelto, que no es `ESC[..m`: solo lo quita el `s/\x1b//g`.
    printf '2026-01-01T00:00:00.0Z FILTRO: Clase\033(B\n'
    if [ "$f" = 1 ]; then
      printf '2026-01-01T00:00:00.0Z Prueba.cs(1,1): error CS0103: no existe\n'
      printf '2026-01-01T00:00:00.0Z   Failed Plataforma.Pruebas.X.Caso [1 s]\n'
    fi
    printf '2026-01-01T00:00:00.0Z %s!  - Failed:     %s, Passed:    %s, Skipped: 0, Total: %s, Duration: 1 s - x.dll\n' "$res" "$f" "$SIM_PASADAS" "$SIM_PASADAS" ;;
  */runs/1) if [ "$jq" = .status ]; then echo completed; else echo "$SIM_CORRIDA"; fi ;;
  *) echo "ruta no simulada: $ruta" >&2; exit 1 ;;
esac
FIN
printf '#!/usr/bin/env bash\nexit 0\n' > "$T/bin/sleep"
chmod +x "$T/bin/gh" "$T/bin/sleep"

# Repositorio desechable con la rama ya subida a un remoto local.
g() { git -C "$T/repo" -c user.name=p -c user.email=p@ejemplo.invalid -c commit.gpgsign=false "$@"; }
git init -q --bare "$T/remoto.git" && git init -q "$T/repo" && g checkout -q -b rama &&
  g commit -q --allow-empty -m x && g remote add origin "$T/remoto.git" && g push -q origin rama || exit 2

fallas=0
caso() { # nombre gh corrida pasadas trabajos codigo texto...
  (cd "$T/repo" && PATH="$T/bin:$PATH" SIM_GH=$2 SIM_CORRIDA=$3 SIM_PASADAS=$4 SIM_TRABAJOS=$5 bash "$guion" Clase) > "$T/sal" 2>&1
  r=$?
  local nombre=$1 codigo=$6 ok=1 t
  [ "$r" = "$codigo" ] || ok=0
  shift 6
  for t; do grep -q -- "$t" "$T/sal" || ok=0; done
  ! grep -q $'\x1b' "$T/sal" || ok=0   # ningún ESC llega a la salida
  if [ "$ok" = 1 ]; then echo "bien  $nombre"
  else echo "FALLA $nombre (salida $r, esperada $codigo)"; sed 's/^/      /' "$T/sal"; fallas=$((fallas+1)); fi
}
for gh in exige sin; do
  caso "$gh: verde con pruebas sale 0"   $gh success 14 1 0 'success · FILTRO: Clase.* · Passed!'
  caso "$gh: corrida roja sale 1"        $gh failure 13 1 1 'failure · FILTRO: Clase.* · Failed! .*Failed: *1,' \
    '^  Failed Plataforma\.Pruebas\.X\.Caso' 'error CS0103'
  caso "$gh: verde con 0 pruebas sale 1" $gh success 0  1 1 'No corrió ninguna prueba'
  caso "$gh: corrida sin trabajos sale 1" $gh success 14 0 1 'no devolvió trabajos'
  for log in vacio falla; do
    SIM_LOG=$log caso "$gh: registro ilegible ($log) sale 1" $gh success 14 1 1 'trabajo 7: no pude leer el registro'
  done
done
echo "fallas: $fallas"
[ "$fallas" = 0 ]
