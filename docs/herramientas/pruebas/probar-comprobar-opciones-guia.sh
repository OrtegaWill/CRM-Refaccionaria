#!/usr/bin/env bash
# IT-1415: prueba de comprobar-opciones-guia.py con una raíz de juguete (guía y guiones propios en mktemp; no los reales). Sin root ni red.
# Uso: probar-comprobar-opciones-guia.sh
set -uo pipefail
AQUI="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
HERR="$AQUI/../comprobar-opciones-guia.py"
T="$(mktemp -d)"; trap 'rm -rf "$T"' EXIT
FALLAS=0
pasa() { echo "PASA   $*"; }
falla() { echo "FALLA  $*" >&2; FALLAS=$((FALLAS + 1)); }

# La raíz de juguete repite las rutas de la tabla de la herramienta: un guion bash y uno PowerShell por cada una que usa la guía de la demo.
I="$T/refaccionarias-platform/instalador"
mkdir -p "$I/demo" "$I/linux" "$I/windows" "$I/central" "$T/docs/Demo-BD" "$T/docs/guias"
for r in demo/instalar-demo.sh demo/regenerar-demo.sh demo/empaquetar-demo.sh linux/instalar.sh linux/desinstalar.sh linux/restablecer-limpia.sh central/instalar.sh; do
  printf '#!/usr/bin/env bash\nwhile [ $# -gt 0 ]; do case "$1" in\n  --direccion) x="$2"; shift 2;;\n  --carpeta|--puerto) x="$2"; shift 2;;\n  *) exit 2;; esac; done\n' > "$I/$r"
done
for r in demo/instalar-demo.ps1 windows/instalar.ps1 windows/desinstalar.ps1 windows/restablecer-limpia.ps1; do
  printf '[CmdletBinding()]\nparam(\n    [Parameter(Mandatory)][string]$Direccion,\n    [int]$Puerto = 8443,\n    [string]$Carpeta = "C:\\X"\n)\n' > "$I/$r"
done
# Las demás guías de la tabla existen (vacías) para que la corrida llegue a la de la demo.
: > "$I/demo/LEEME.md"; : > "$I/central/LEEME.md"; : > "$T/docs/guias/instalacion-central-linux.md"; : > "$T/docs/guias/instalacion-sucursal-linux.md"; : > "$T/docs/guias/instalar-sucursal-windows.md"
for r in central/desinstalar.sh central/respaldo.sh; do cp "$I/linux/desinstalar.sh" "$I/$r"; done
cp "$I/linux/instalar.sh" "$I/linux/confiar-pc.sh"; cp "$I/linux/instalar.sh" "$I/linux/respaldo.sh"
printf 'param([string]$Algo)\n' > "$I/windows/confiar-pc.ps1"
GUIA="$T/docs/Demo-BD/guia-instalacion-demo.md"

corre() { OUT="$(python3 -I "$HERR" --raiz "$T" 2>&1)"; RC=$?; }

# 0. todo existe: sale 0 (incluye una opción de cada tipo, en un `…`, en un bloque cercado con continuación y en .ps1)
cat > "$GUIA" <<'MD'
Instale con `sudo ./instalar-demo.sh --direccion mi-servidor --puerto 8443` o en Windows `.\instalar-demo.ps1 -Direccion x -Puerto 8443`.

```
sudo ./instalar.sh --direccion x \
  --carpeta /opt/x
```
Prosa que menciona instalar.sh y luego `--inventada` suelta en otro trozo: no se asocia.
MD
corre
[ "$RC" = 0 ] && [ -z "$OUT" ] && pasa "0 todas las opciones citadas existen: sale 0 sin líneas" || falla "0 debía salir 0 (salió $RC: ${OUT:0:200})"

# 1. una opción que no existe, en bash y en PowerShell: sale 1 con la línea FALTA exacta
cat > "$GUIA" <<'MD'
Linea uno.
Use `sudo ./instalar-demo.sh --direccion x --inexistente` y en Windows `.\instalar-demo.ps1 -Direccion x -Inexistente`.
MD
corre
ESP1="FALTA docs/Demo-BD/guia-instalacion-demo.md:2 instalar-demo.sh --inexistente"
ESP2="FALTA docs/Demo-BD/guia-instalacion-demo.md:2 instalar-demo.ps1 -Inexistente"
if [ "$RC" = 1 ] && [ "$(grep -cxF "$ESP1" <<< "$OUT")" = 1 ] && [ "$(grep -cxF "$ESP2" <<< "$OUT")" = 1 ] && [ "$(wc -l <<< "$OUT" | tr -d ' ')" = 2 ]; then
  pasa "1 --inexistente y -Inexistente: sale 1 con exactamente las dos líneas FALTA esperadas"
else falla "1 debía salir 1 con «${ESP1}» y «${ESP2}» (salió $RC: ${OUT:0:300})"; fi

# 1b. en un bloque cercado, la continuación con «\»
printf '```\nsudo ./instalar.sh --direccion x \\\n  --perdida y\n```\n' > "$GUIA"
corre
[ "$RC" = 1 ] && grep -qxF "FALTA docs/Demo-BD/guia-instalacion-demo.md:2 instalar.sh --perdida" <<< "$OUT" && pasa "1b una opción inexistente en la línea de continuación de un bloque cercado se detecta" || falla "1b debía detectar --perdida (salió $RC: ${OUT:0:200})"

# 1c. mayúsculas de PowerShell: -direccion vale (no distingue)
printf 'Use `.\\instalar-demo.ps1 -direccion x`.\n' > "$GUIA"
corre
[ "$RC" = 0 ] && pasa "1c PowerShell no distingue mayúsculas: -direccion existe" || falla "1c -direccion debía existir (salió $RC: ${OUT:0:200})"

# 2. falta un guion de la tabla: sale 2
rm "$I/demo/regenerar-demo.sh"
corre
[ "$RC" = 2 ] && grep -q "NO EXISTE el guion de la tabla: refaccionarias-platform/instalador/demo/regenerar-demo.sh" <<< "$OUT" && pasa "2 falta un guion de la tabla: sale 2 y lo nombra" || falla "2 debía salir 2 nombrando el guion (salió $RC: ${OUT:0:200})"

# 3. uso
python3 -I "$HERR" --otra > /dev/null 2>&1; [ "$?" = 2 ] && pasa "3 una opción desconocida de la herramienta sale 2" || falla "3 debía salir 2"

if [ "$FALLAS" = 0 ]; then echo "Todas las pruebas de comprobar-opciones-guia pasaron."; exit 0; fi
echo "$FALLAS pruebas fallaron." >&2; exit 1
