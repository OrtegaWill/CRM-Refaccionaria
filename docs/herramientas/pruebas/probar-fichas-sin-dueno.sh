#!/bin/sh
# Prueba de fichas-sin-dueno.py (IT-1185) con una carpeta de juguete: no lee el repositorio ni consulta GitHub.
# Uso: sh docs/herramientas/pruebas/probar-fichas-sin-dueno.sh
set -eu
aqui=$(cd "$(dirname "$0")" && pwd)
guion="$aqui/../fichas-sin-dueno.py"
T=$(mktemp -d "${TMPDIR:-/tmp}/fichas.XXXXXX")
trap 'rm -rf "$T"' EXIT
PY=python3
"$PY" -c 'pass' 2>/dev/null || PY=python

falla() { echo "FALLA  $1" >&2; cat "$T/salida" "$T/error" >&2 2>/dev/null || true; exit 1; }
tiene() { grep -qF -- "$1" "$T/salida" || falla "$2"; }
no_tiene() { if grep -qF -- "$1" "$T/salida"; then falla "$2"; fi; }
correr() { "$PY" -I "$guion" --entrada "$T/e" "$@" > "$T/salida" 2> "$T/error" || falla "salió con error"; }

mkdir -p "$T/e/fichas" "$T/e/canales"
printf '# IT-901: Citada en un canal\n\n- **Tipo:** simple (acta).\n' > "$T/e/fichas/IT-901.md"
printf '# IT-902: Con rama\n\n- **Tipo:** compleja (dinero).\n' > "$T/e/fichas/IT-902.md"
printf '# IT-903: Sin nada | con barra\n' > "$T/e/fichas/IT-903.md"
printf '# IT-904: Rama de ficha\n\n- Programador asignado: alguien (documento; simple; sin revisor)\n' > "$T/e/fichas/IT-904.md"
printf '# IT-905: Primera de un rango\n' > "$T/e/fichas/IT-905.md"
printf '# IT-906: Segunda de un rango\n' > "$T/e/fichas/IT-906.md"
printf '# IT-90: Prefijo de otras\n' > "$T/e/fichas/IT-90.md"
printf '# IT-907: Solo PR cerrado sin fusionar\n' > "$T/e/fichas/IT-907.md"
printf '# IT-908: Solo PR fusionado\n' > "$T/e/fichas/IT-908.md"
printf '# Revision\n' > "$T/e/fichas/IT-902-revision.md"
printf 'Tu ficha: IT-901.\n' > "$T/e/canales/win-claude.md"
printf '  origin/HEAD -> origin/main\n  origin/iter/IT-902-algo\n  origin/docs/ficha-it-904\n  origin/docs/IT-905-906-fichas\n  origin/docs/reservas-903-904\n' > "$T/e/ramas.txt"
printf '[{"number":7,"state":"OPEN","headRefName":"iter/IT-902-algo"},{"number":8,"state":"CLOSED","headRefName":"iter/IT-907-x"},{"number":9,"state":"MERGED","headRefName":"docs/it-908-x"}]\n' > "$T/e/prs.json"

correr
tiene '| IT-901 | Citada en un canal | simple | win-claude | — | — |' 'ficha citada en un canal'
tiene '| IT-902 | Con rama | compleja | ninguno | origin/iter/IT-902-algo | #7 abierto |' 'ficha con rama y PR'
tiene '| IT-903 | Sin nada \| con barra | — | ninguno | — | — |' 'ficha sin nada'
tiene '| IT-904 | Rama de ficha | simple | ninguno | origin/docs/ficha-it-904 | — |' 'rama docs/ficha-it-nnn'
tiene '| IT-905 | Primera de un rango | — | ninguno | origin/docs/IT-905-906-fichas |' 'rama docs/IT-nnn'
tiene '| IT-906 | Segunda de un rango | — | ninguno | origin/docs/IT-905-906-fichas |' 'rango en la rama'
tiene '| IT-908 | Solo PR fusionado | — | ninguno | — | #9 fusionado |' 'PR fusionado'
no_tiene 'Revision' 'un archivo de revisión no es una ficha'
sed -n '/^## Fichas sin/,$p' "$T/salida" | sed -n 's/^- \(IT-[0-9]*\):.*/\1/p' | tr '\n' ' ' > "$T/sueltas"
[ "$(cat "$T/sueltas")" = 'IT-90 IT-903 IT-907 ' ] || falla "lista final: $(cat "$T/sueltas")"
echo 'PASA   tabla y lista final'

correr --desde 904
no_tiene '| IT-903 |' '--desde quita las menores'
tiene '| IT-904 |' '--desde conserva la mínima'
echo 'PASA   --desde'

correr --sin-gh
tiene '| IT-908 | Solo PR fusionado | — | ninguno | — | ? |' '--sin-gh deja ?'
tiene '(PR sin consultar)' '--sin-gh lo dice en la lista'
echo 'PASA   --sin-gh'

rm "$T/e/prs.json"
correr
tiene '| IT-902 | Con rama | compleja | ninguno | origin/iter/IT-902-algo | ? |' 'sin datos de gh deja ?'
grep -q '^AVISO' "$T/error" || falla 'sin datos de gh debía avisar'
echo 'PASA   sin gh: aviso, ? y código 0'
echo 'RESULTADO: todo pasa'
