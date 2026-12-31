#!/usr/bin/env bash
# IT-1413: pruebas de validar-paquete-demo.sh. Arma con empaquetar-demo.sh un paquete DEMO sintético y comprueba que el validador da 0 sobre él y 1,
# con la línea «FALLA» correcta, sobre copias alteradas. Sin root, sin Docker, sin red. Portable (bash 3.2 y BSD). Uso: probar-validar-paquete-demo.sh
set -uo pipefail
AQUI="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
DEMO="$(cd "$AQUI/.." && pwd)"
I="$(cd "$DEMO/.." && pwd)"
VAL="$DEMO/validar-paquete-demo.sh"
T="$(mktemp -d)"; trap 'rm -rf "$T"' EXIT
FALLAS=0
pasa() { echo "PASA   $*"; }
falla() { echo "FALLA  $*" >&2; FALLAS=$((FALLAS + 1)); }
salta() { echo "SALTA  $*"; }

# --- paquete sintético (mismo armado que probar-empaquetar-demo.sh, IT-1412; más los catálogos del SAT para el punto 6)
V=9.9.9-prueba
RAIZ0="$T/orig/plataforma-$V-linux-x64"
mkdir -p "$RAIZ0/migraciones/core" "$RAIZ0/catalogos" "$T/ent" "$T/prep" "$T/sal"
echo "$V" > "$RAIZ0/VERSION"; echo "select 1;" > "$RAIZ0/migraciones/core/0001_x.sql"
cp "$I/catalogos/catalogos-sat.zip" "$RAIZ0/catalogos/catalogos-sat.zip"
bash "$I/comun/huella.sh" "$RAIZ0" --escribir > /dev/null
( cd "$T/orig" && tar -czf "$T/ent/plataforma-$V-linux-x64.tar.gz" "plataforma-$V-linux-x64" )
printf 'insert into x values (1);\n' | gzip -n > "$T/ent/demo.sql.gz"
printf '#!/bin/sh\nexit 0\n' > "$T/prep/Plataforma.Herramientas.PreparadorDemo"
python3 -I - "$T/ent/m.json" "$(shasum -a 256 "$T/ent/demo.sql.gz" 2> /dev/null | cut -d' ' -f1 || true)" "$(bash "$I/comun/huella.sh" "$RAIZ0/migraciones")" <<'PY'
import hashlib, json, sys
suma = hashlib.sha256(open(sys.argv[1].replace("m.json", "demo.sql.gz"), "rb").read()).hexdigest()
json.dump({"formato": 1, "versionGenerador": "1", "organizacion": {"nombre": "Demo SA"}, "sha256Volcado": suma, "huellaMigraciones": sys.argv[3]}, open(sys.argv[1], "w", encoding="utf-8"))
PY
bash "$DEMO/empaquetar-demo.sh" --paquete "$T/ent/plataforma-$V-linux-x64.tar.gz" --volcado "$T/ent/demo.sql.gz" --manifiesto "$T/ent/m.json" --preparador "$T/prep" --salida "$T/sal" > /dev/null 2>&1 \
  || { echo "No se pudo armar el paquete sintético con empaquetar-demo.sh" >&2; exit 1; }
BUENO="$T/sal/instalacion-demo-$V-linux-x64.tar.gz"
NOMBRE="instalacion-demo-$V-linux-x64"

valida() { OUT="$(bash "$VAL" "$1" 2>&1)"; RC=$?; }

# 0. el paquete bueno: sale 0 y dice el resumen
valida "$BUENO"
if [ "$RC" = 0 ] && ! grep -q '^FALLA' <<< "$OUT" && grep -q "Versión: $V · rid: linux-x64 · huella: [0-9a-f]\{64\}" <<< "$OUT"; then pasa "0 el paquete DEMO sintético sale 0, sin FALLA y con el resumen (versión, rid, huella)"
else falla "0 el paquete bueno debía salir 0 (salió $RC): $(grep -E '^FALLA|Resultado' <<< "$OUT" | head -3 | tr '\n' ' ')"; fi

# alteradas: copia del bueno, se altera, se vuelve a empacar con el mismo nombre; opcional recalcular HUELLA para aislar la causa
n=0
alterado() {  # descripcion "snippet sobre \$P" recalcular(0|1) patron-esperado [patron-que-NO-debe-estar]
  local desc="$1" snip="$2" rehuella="$3" patron="$4" no="${5:-}"
  n=$((n + 1)); local d="$T/a$n"; mkdir -p "$d"; tar -xzf "$BUENO" -C "$d"
  local P="$d/$NOMBRE"; eval "$snip"
  [ "$rehuella" = 0 ] || bash "$I/comun/huella.sh" "$P" --escribir > /dev/null
  [ -d "$P" ] || P="$(find "$d" -mindepth 1 -maxdepth 1 -type d | head -1)"
  ( cd "$d" && tar -czf "$d/$NOMBRE.tar.gz" "$(basename "$P")" )
  ( cd "$d" && sha256sum "$NOMBRE.tar.gz" > "$NOMBRE.tar.gz.sha256" )   # la suma correcta del archivo alterado: aísla la causa de cada caso
  [ -z "${SUMA_MAL:-}" ] || { echo "$SUMA_MAL  $NOMBRE.tar.gz" > "$d/$NOMBRE.tar.gz.sha256"; }
  valida "$d/$NOMBRE.tar.gz"
  if [ "$RC" = 1 ] && grep -q "$patron" <<< "$OUT" && { [ -z "$no" ] || ! grep -q "$no" <<< "$OUT"; }; then pasa "$desc: sale 1 con «${patron}»"
  else falla "${desc}: debía salir 1 con «${patron}»${no:+ y sin «${no}»} (salió $RC): $(grep -E '^FALLA|Resultado' <<< "$OUT" | head -4 | tr '\n' ' ')"; fi
}
alterado "un byte cambiado en demo.sql.gz" 'printf "\001" | dd of="$P/demo/demo.sql.gz" bs=1 seek=12 conv=notrunc 2> /dev/null' 0 "^FALLA 3 HUELLA"
alterado "HUELLA cambiada" 'printf "%064d\n" 7 > "$P/HUELLA"' 0 "^FALLA 3 HUELLA"
SUMA_MAL="$(printf '%064d' 9)" alterado "el .sha256 no es el del archivo" ':' 0 "^FALLA 1 la suma"
alterado "instalar-demo.sh sin permiso de ejecución" 'chmod 644 "$P/demo/instalar-demo.sh"' 0 "^FALLA 4 demo/instalar-demo.sh debe tener permiso 755" "^FALLA 3"
alterado "LEEME-demo.md borrado (HUELLA recalculada)" 'rm "$P/demo/LEEME-demo.md"' 1 "^FALLA 4 falta demo/LEEME-demo.md" "^FALLA 3"
alterado "un x.pem agregado (HUELLA recalculada)" 'echo x > "$P/x.pem"' 1 "^FALLA 7 archivos que podrían ser secretos" "^FALLA 3"
alterado "raíz renombrada" 'mv "$P" "$d/otra-raiz"; P="$d/otra-raiz"' 0 "^FALLA 2 debe haber una sola carpeta raíz"
alterado "catalogos-sat.zip distinto (HUELLA recalculada)" 'echo x >> "$P/catalogos/catalogos-sat.zip"' 1 "^FALLA 6 catalogos/catalogos-sat.zip" "^FALLA 3"
# sha256Volcado que no es el de demo.sql.gz, con HUELLA recalculada
alterado "demo.sql.gz de otro contenido (HUELLA recalculada)" 'printf "otro\n" | gzip -n > "$P/demo/demo.sql.gz"' 1 "^FALLA 5 sha256Volcado" "^FALLA 3"

# archivo truncado (integridad, punto 1)
head -c 200 "$BUENO" > "$T/trunc.bin"; mkdir "$T/tr"; cp "$T/trunc.bin" "$T/tr/$NOMBRE.tar.gz"
valida "$T/tr/$NOMBRE.tar.gz"
if [ "$RC" = 1 ] && grep -q "^FALLA 1 el archivo está dañado" <<< "$OUT"; then pasa "archivo truncado: sale 1 con «FALLA 1 el archivo está dañado»"; else falla "archivo truncado debía salir 1 con «FALLA 1» (salió $RC: ${OUT:0:150})"; fi

# uso y nombre
bash "$VAL" > /dev/null 2>&1; [ "$?" = 2 ] && pasa "sin argumento sale 2" || falla "sin argumento debía salir 2"
cp "$BUENO" "$T/cualquiera.tar.gz"; bash "$VAL" "$T/cualquiera.tar.gz" > /dev/null 2>&1; [ "$?" = 2 ] && pasa "un nombre que no es instalacion-demo-… sale 2" || falla "nombre inválido debía salir 2"

# win-x64 (zip)
if command -v zip > /dev/null 2>&1 && command -v unzip > /dev/null 2>&1; then
  mkdir -p "$T/w/plataforma-$V-win-x64"; cp -R "$RAIZ0/." "$T/w/plataforma-$V-win-x64/"; rm -f "$T/w/plataforma-$V-win-x64/HUELLA" "$T/w/plataforma-$V-win-x64/MANIFIESTO.sha256"
  bash "$I/comun/huella.sh" "$T/w/plataforma-$V-win-x64" --escribir > /dev/null
  ( cd "$T/w" && zip -qr "$T/ent/plataforma-$V-win-x64.zip" "plataforma-$V-win-x64" )
  mkdir "$T/salw"; bash "$DEMO/empaquetar-demo.sh" --paquete "$T/ent/plataforma-$V-win-x64.zip" --volcado "$T/ent/demo.sql.gz" --manifiesto "$T/ent/m.json" --preparador "$T/prep" --salida "$T/salw" > /dev/null 2>&1
  valida "$T/salw/instalacion-demo-$V-win-x64.zip"
  if [ "$RC" = 0 ]; then pasa "win-x64 (zip) sale 0 (los .ps1 con BOM, sin instalar-demo.sh)"
  else falla "win-x64 (zip) debía salir 0 (salió $RC): $(grep -E '^FALLA' <<< "$OUT" | head -3 | tr '\n' ' ')"; fi
else salta "win-x64: sin zip o sin unzip en este equipo"; fi

if [ "$FALLAS" = 0 ]; then echo "Todas las pruebas de validar-paquete-demo.sh pasaron."; exit 0; fi
echo "$FALLAS pruebas fallaron." >&2; exit 1
