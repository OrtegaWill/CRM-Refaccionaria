#!/usr/bin/env bash
# AC-454-1 y AC-454-2 (IT-454, DEC-252, SPEC-FIS-001 §6.1 punto 15): el empaquetador usa por omisión el ZIP de catálogos del SAT versionado y se cancela si
# su SHA-256 no coincide con ORIGEN.md. Rápida: usa --solo-verificar-catalogos (no publica el servidor). Literales propios (L4).
set -euo pipefail
aqui="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
instalador="$(dirname "$aqui")"
T="$(mktemp -d)"; trap 'rm -rf "$T"' EXIT
pasa() { echo "PASA   $*"; }
falla() { echo "FALLA  $*" >&2; exit 1; }

copia() { rm -rf "$T/i"; mkdir -p "$T/i/comun" "$T/i/catalogos"; cp "$instalador/comun/empaquetar.sh" "$T/i/comun/"; cp "$instalador/catalogos/catalogos-sat.zip" "$instalador/catalogos/ORIGEN.md" "$T/i/catalogos/"; }

# El ZIP versionado es el del SAT que se declaró: 17 catálogos y la huella del original del 2026-12-04.
m="$(python3 -I -c 'import json,sys,zipfile; print(json.dumps(json.loads(zipfile.ZipFile(sys.argv[1]).read("manifiesto.json"))))' "$instalador/catalogos/catalogos-sat.zip")"
[ "$(python3 -I -c 'import json,sys; m=json.loads(sys.argv[1]); print(len(m["catalogos"]), m["sha256"])' "$m")" = "17 5BAFA2F154AD5C9145DF4CF3A264D74393DA1C63F408801AE4817C28D23609EF" ] || falla "el manifiesto del ZIP versionado no declara 17 catálogos y la huella del original"
pasa "el ZIP versionado trae 17 catálogos y declara la huella del original"
grep -q '5BAFA2F154AD5C9145DF4CF3A264D74393DA1C63F408801AE4817C28D23609EF' "$instalador/catalogos/ORIGEN.md" || falla "ORIGEN.md no declara la huella del original"

copia
salida="$("$T/i/comun/empaquetar.sh" --solo-verificar-catalogos 2>&1)" || falla "con el ZIP íntegro la verificación falló: $salida"
pasa "AC-454-1: sin --catalogos se usa el ZIP versionado y su huella coincide con ORIGEN.md"

copia; printf 'x' >> "$T/i/catalogos/catalogos-sat.zip"
if salida="$("$T/i/comun/empaquetar.sh" --solo-verificar-catalogos 2>&1)"; then falla "AC-454-2: con el ZIP alterado no se negó"; fi
grep -q 'no coincide con ORIGEN.md' <<< "$salida" || falla "AC-454-2: el mensaje no es claro: $salida"
pasa "AC-454-2: con el ZIP alterado el empaquetado se cancela con un mensaje claro"

copia; rm "$T/i/catalogos/catalogos-sat.zip"
if "$T/i/comun/empaquetar.sh" --solo-verificar-catalogos > "$T/s.txt" 2>&1; then falla "sin el ZIP versionado no se negó"; fi
grep -q 'Falta el ZIP de catálogos del SAT' "$T/s.txt" || falla "sin ZIP el mensaje no es claro"
pasa "sin el ZIP versionado el empaquetado se cancela"

copia; sed -i 's/SHA-256 del ZIP/Otra cosa/' "$T/i/catalogos/ORIGEN.md"
if "$T/i/comun/empaquetar.sh" --solo-verificar-catalogos > "$T/s.txt" 2>&1; then falla "sin la huella en ORIGEN.md no se negó"; fi
pasa "sin la huella declarada en ORIGEN.md el empaquetado se cancela"

copia; printf 'x' >> "$T/i/catalogos/catalogos-sat.zip"; cp "$instalador/catalogos/catalogos-sat.zip" "$T/otro.zip"
"$T/i/comun/empaquetar.sh" --solo-verificar-catalogos --catalogos "$T/otro.zip" > /dev/null 2>&1 || falla "--catalogos no anuló el ZIP versionado"
pasa "--catalogos anula el ZIP versionado"
echo "Todo bien."
