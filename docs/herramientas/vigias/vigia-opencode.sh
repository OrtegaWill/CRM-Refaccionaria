#!/bin/bash
# Vigía OpenCode: cada 10 min. Sale si cambia de-opencode.md (sin la línea Latido) o si pasan >60 min sin ningún push al archivo.
# Tras avisar de silencio NO se relanza: el coordinador no insiste ni consulta hasta que Ortega lo indique.
# Raíz del clon (IT-1186): PLATAFORMA_REPO; si no está definida, el clon de este guion y, si el guion es una copia fuera del clon, el de la carpeta actual.
r=${PLATAFORMA_REPO:-}
[ -n "$r" ] || r=$(git -C "$(dirname "${BASH_SOURCE[0]:-$0}")" rev-parse --show-toplevel 2>/dev/null)
[ -n "$r" ] || r=$(git rev-parse --show-toplevel 2>/dev/null)
if [ -z "$r" ] || [ ! -d "$r/docs/herramientas" ]; then echo "vigia-opencode: no encuentro el clon de la plataforma; define PLATAFORMA_REPO=<raíz del clon> o lánzalo desde el clon" >&2; exit 2; fi
cd "$r" || exit 1
leer() { git fetch -q origin canal-opencode 2>/dev/null; git show origin/canal-opencode:de-opencode.md 2>/dev/null; }
huella() { grep -v '^Latido:' | shasum | cut -d' ' -f1; }
base=$(leer | huella)
for i in $(seq 1 300); do
  sleep 600
  txt=$(leer); [ -z "$txt" ] && continue
  h=$(echo "$txt" | huella)
  if [ "$h" != "$base" ]; then echo "CAMBIO en de-opencode.md"; echo "$txt" | head -60; exit 0; fi
  est=$(echo "$txt" | grep '^Latido:' | head -1 | sed -n 's/.*estado: \([A-Z]*\).*/\1/p')
  cola=$(git show origin/canal-opencode:para-opencode.md | grep -c -E '^(1\.|- IT-)')
  ult=$(git log -1 --format=%ct origin/canal-opencode -- de-opencode.md)
  edad=$(( ( $(date +%s) - ult ) / 60 ))
  if [ "$edad" -gt 60 ] && { [ "$est" != "LIBRE" ] || [ "$cola" -gt 0 ]; }; then echo "OPENCODE SIN RESPUESTA hace $edad min: avisar a Ortega y NO insistir"; exit 0; fi
done
echo "vigía agotado"
