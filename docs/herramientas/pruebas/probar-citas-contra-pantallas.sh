#!/bin/sh
# Prueba de citas-contra-pantallas.py (IT-1430) con una carpeta de juguete: no lee el repositorio.
# Uso: sh docs/herramientas/pruebas/probar-citas-contra-pantallas.sh
set -eu
aqui=$(cd "$(dirname "$0")" && pwd)
guion="$aqui/../citas-contra-pantallas.py"
T=$(mktemp -d "${TMPDIR:-/tmp}/citas.XXXXXX")
trap 'rm -rf "$T"' EXIT
PY=python3
"$PY" -c 'pass' 2>/dev/null || PY=python

falla() { echo "FALLA  $1" >&2; cat "$T/salida" "$T/error" >&2 2>/dev/null || true; exit 1; }
tiene() { grep -qF -- "$1" "$T/salida" || falla "$2"; }
no_tiene() { if grep -qF -- "$1" "$T/salida"; then falla "$2"; fi; }
correr() { "$PY" -I "$guion" --fuentes "$T/src" "$@" > "$T/salida" 2> "$T/error" || falla "salio con error"; }
codigo() { c=0; "$PY" -I "$guion" "$@" > "$T/salida" 2> "$T/error" || c=$?; echo "$c"; }

mkdir -p "$T/src/app" "$T/docs"
printf "const t = 'Cambie su contrase\303\261a';\n<p>Guardar cambios ahora</p>\n" > "$T/src/app/a.ts"
printf 'Folio ${folio} registrado con exito\nRol \302\253${rol}\302\273 creado ya\nTexto largo de ejemplo para truncar bien\n' > "$T/src/app/b.html"
printf "const x = 'Texto solo en una prueba';\n" > "$T/src/app/c.spec.ts"

cat > "$T/docs/m.md" <<'EOF'
Uno: «Guardar cambios ahora».
Dos: «Cambia tu contraseña».
Tres: «Folio {folio} registrado con exito».
Cuatro: «Rol «Cajero» creado ya».
Cinco: «Texto largo de ejemplo… y algo que no existe».
Seis: «abc».
Siete: «Texto solo en una prueba».
EOF

correr "$T/docs/m.md"
no_tiene 'm.md:1:' 'idéntica no se lista'
echo 'PASA   (a) cita idéntica no se lista'
tiene 'm.md:2: «Cambia tu contraseña»' 'cita en tú se lista con ruta:línea'
echo 'PASA   (b) cita en tú se lista'
no_tiene 'm.md:3:' 'folio contra plantilla'
echo 'PASA   (c) {folio} contra ${folio}'
no_tiene 'm.md:4:' 'anidada contra plantilla'
echo 'PASA   (d) cita anidada contra plantilla'
no_tiene 'm.md:5:' 'truncada compara el principio'
echo 'PASA   (e) cita truncada'
tiene 'Citas: 6 revisadas, 2 sin coincidencia.' 'conteo: la de 3 caracteres no cuenta'
echo 'PASA   (f) cita de 3 caracteres no cuenta en N'
tiene 'm.md:7: «Texto solo en una prueba»' 'un spec no es fuente'
echo 'PASA   (i) un *.spec.ts no es fuente'

[ "$(codigo --estricto --fuentes "$T/src" "$T/docs/m.md")" = 1 ] || falla "--estricto con faltantes debe salir 1"
printf 'Solo: «Guardar cambios ahora».\n' > "$T/docs/ok.md"
[ "$(codigo --estricto --fuentes "$T/src" "$T/docs/ok.md")" = 0 ] || falla "--estricto sin faltantes debe salir 0"
[ "$(codigo --fuentes "$T/src" "$T/docs/m.md")" = 0 ] || falla "sin --estricto sale 0"
echo 'PASA   (g) --estricto'
[ "$(codigo --fuentes "$T/src" "$T/docs/no-existe.md")" = 2 ] || falla "ruta inexistente debe salir 2"
[ "$(codigo --fuentes "$T/src")" = 2 ] || falla "sin ruta debe salir 2"
echo 'PASA   (h) ruta inexistente'

mkdir -p "$T/ex/docs/manual-usuario" "$T/ex/docs/otro"
for f in manual-usuario/GUIA-DE-ESTILO.md manual-usuario/PLANTILLA-CAPITULO.md manual-usuario/README.md manual-usuario/otro.md otro/README.md; do
  printf 'Falta: «Frase que no existe en pantallas»\n' > "$T/ex/docs/$f"
done
correr "$T/ex/docs"
tiene 'manual-usuario/otro.md:1:' 'otro.md del manual sí se revisa'
tiene 'otro/README.md:1:' 'README.md fuera del manual sí se revisa'
no_tiene 'GUIA-DE-ESTILO.md' 'la guía de estilo se excluye al recorrer'
no_tiene 'PLANTILLA-CAPITULO.md' 'la plantilla se excluye al recorrer'
no_tiene 'manual-usuario/README.md' 'el índice del manual se excluye al recorrer'
tiene 'Citas: 2 revisadas, 2 sin coincidencia.' 'el resumen cuenta solo las 2 no excluidas'
correr "$T/ex/docs/manual-usuario/GUIA-DE-ESTILO.md"
tiene 'GUIA-DE-ESTILO.md:1:' 'una RUTA explícita sí se revisa'
echo 'PASA   (j) exclusión de convenciones del manual'