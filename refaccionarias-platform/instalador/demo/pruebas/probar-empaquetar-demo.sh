#!/usr/bin/env bash
# IT-1412: pruebas de empaquetar-demo.sh sin servidor ni Docker (< 60 s): sus rechazos (volcado, versión, secretos, forma del paquete) y el paquete
# correcto (tar y, si hay zip y unzip, zip). Arma un paquete SINTÉTICO en mktemp. Sin root, sin red. Uso: probar-empaquetar-demo.sh
set -uo pipefail
AQUI="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
DEMO="$(cd "$AQUI/.." && pwd)"
I="$(cd "$DEMO/.." && pwd)"
EMP="$DEMO/empaquetar-demo.sh"
T="$(mktemp -d)"; trap 'rm -rf "$T"' EXIT
FALLAS=0
pasa() { echo "PASA   $*"; }
falla() { echo "FALLA  $*" >&2; FALLAS=$((FALLAS + 1)); }
salta() { echo "SALTA  $*"; }
permiso() { stat -c %a "$1" 2> /dev/null || stat -f %Lp "$1"; }   # GNU y BSD/macOS

# --- entradas sintéticas
V=9.9.9-prueba
raiz_sintetica() {  # carpeta: la raíz de un paquete normal
  mkdir -p "$1/migraciones/core"
  echo "$V" > "$1/VERSION"; echo "select 1;" > "$1/migraciones/core/0001_x.sql"
  bash "$I/comun/huella.sh" "$1" --escribir > /dev/null
}
tar_de() {  # archivo-destino carpeta-con-las-raices
  tar -C "$2" -czf "$1" .
}
mkdir -p "$T/ent" "$T/orig/plataforma-$V-linux-x64"
raiz_sintetica "$T/orig/plataforma-$V-linux-x64"
( cd "$T/orig" && tar -czf "$T/ent/plataforma-$V-linux-x64.tar.gz" "plataforma-$V-linux-x64" )
printf 'insert into x values (1);\n' | gzip -n > "$T/ent/demo.sql.gz"
mkdir -p "$T/prep"; printf '#!/bin/sh\nexit 0\n' > "$T/prep/Plataforma.Herramientas.PreparadorDemo"
SUMA_VOLCADO="$(sha256sum "$T/ent/demo.sql.gz" | cut -d' ' -f1)"
HUELLA_MIG="$(bash "$I/comun/huella.sh" "$T/orig/plataforma-$V-linux-x64/migraciones")"

manifiesto() {  # archivo "expresión python que modifica m" [sha-del-volcado] [huella-de-migraciones]
  python3 -I - "$1" "$2" "${3:-$SUMA_VOLCADO}" "${4:-$HUELLA_MIG}" <<'PY'
import json, sys
m = {"formato": 1, "versionGenerador": "1", "organizacion": {"nombre": "Demo SA"}, "sha256Volcado": sys.argv[3], "huellaMigraciones": sys.argv[4]}
exec(sys.argv[2])
json.dump(m, open(sys.argv[1], "w", encoding="utf-8"))
PY
}

n=0
correr() {  # paquete manifiesto -> deja $RC, $OUT y $SAL (la carpeta de salida de este caso)
  n=$((n + 1)); SAL="$T/sal$n"
  OUT="$(bash "$EMP" --paquete "$1" --volcado "$T/ent/demo.sql.gz" --manifiesto "$2" --preparador "$T/prep" --salida "$SAL" 2>&1)"; RC=$?
}
sin_paquete() { [ -z "$(find "$SAL" -name 'instalacion-demo-*' 2> /dev/null)" ]; }
rechaza() {  # descripcion codigo-esperado texto  (usa $RC $OUT $SAL del último correr)
  if [ "$RC" = "$2" ] && grep -q "$3" <<< "$OUT" && sin_paquete; then pasa "$1 (sale $RC, «$3», sin paquete en --salida)"
  else falla "$1: debía salir $2 con «$3» y sin paquete (salió $RC; ${OUT:0:140}; paquete: $(find "$SAL" -name 'instalacion-demo-*' 2> /dev/null | head -1))"; fi
}
PAQ="$T/ent/plataforma-$V-linux-x64.tar.gz"
SUMA_PAQ="$(sha256sum "$PAQ" | cut -d' ' -f1)"
manifiesto "$T/m-ok.json" 'pass'

# 0. control: el manifiesto base se acepta (si no, los rechazos de abajo no probarían nada)
correr "$PAQ" "$T/m-ok.json"
if [ "$RC" = 0 ]; then pasa "0 (control) el manifiesto y el paquete sintéticos se aceptan"; else falla "0 el control debía salir 0 (salió $RC; ${OUT:0:200})"; fi

# 1. volcado distinto
manifiesto "$T/m1.json" 'pass' "$(printf '%064d' 1)"
correr "$PAQ" "$T/m1.json"; rechaza "1 volcado distinto del sha256Volcado" 1 "El volcado no coincide"

# 2. migraciones de otra versión
manifiesto "$T/m2.json" 'pass' "$SUMA_VOLCADO" "$(printf '%064d' 2)"
correr "$PAQ" "$T/m2.json"; rechaza "2 huellaMigraciones de otra carpeta" 1 "respaldo de otra versión"

# 3. claves con forma de secreto
for clave in contrasenaInicial token llaveApi; do
  manifiesto "$T/m3.json" "m['$clave'] = 'x'"
  correr "$PAQ" "$T/m3.json"; rechaza "3 clave «${clave}»" 1 "parece un secreto"
done

# 4. valor con forma de llave privada
manifiesto "$T/m4.json" "m['organizacion']['nombre'] = '-----BEGIN PRIVATE KEY-----'"
correr "$PAQ" "$T/m4.json"; rechaza "4 valor «-----BEGIN PRIVATE KEY» en organizacion.nombre" 1 "valor que parece un secreto"

# 5. nombres de catálogos del SAT: solo con enteros
manifiesto "$T/m5a.json" "m['catalogosSat'] = {'catalogos': {'c_ClaveProdServ': 10}}"
correr "$PAQ" "$T/m5a.json"
if [ "$RC" = 0 ]; then pasa "5a catalogosSat.catalogos con {c_ClaveProdServ: 10} (entero) se acepta (IT-488)"; else falla "5a debía aceptarse (salió $RC; ${OUT:0:160})"; fi
manifiesto "$T/m5b.json" "m['catalogosSat'] = {'catalogos': {'c_ClaveProdServ': '10'}}"
correr "$PAQ" "$T/m5b.json"; rechaza "5b con {c_ClaveProdServ: \"10\"} (texto) se rechaza" 1 "parece un secreto"

# 6. dos carpetas raíz
mkdir -p "$T/dos/a" "$T/dos/b"; raiz_sintetica "$T/dos/a"; raiz_sintetica "$T/dos/b"
tar_de "$T/ent/plataforma-$V-dos-linux-x64.tar.gz" "$T/dos"
correr "$T/ent/plataforma-$V-dos-linux-x64.tar.gz" "$T/m-ok.json"; rechaza "6 paquete con dos carpetas raíz" 1 "una sola carpeta raíz"

# 7. archivo que podría ser secreto
cp -a "$T/orig" "$T/pem"; mkdir -p "$T/pem/plataforma-$V-linux-x64/config"; echo x > "$T/pem/plataforma-$V-linux-x64/config/servidor.pem"
( cd "$T/pem" && tar -czf "$T/ent/plataforma-$V-pem-linux-x64.tar.gz" "plataforma-$V-linux-x64" )
correr "$T/ent/plataforma-$V-pem-linux-x64.tar.gz" "$T/m-ok.json"; rechaza "7 paquete con config/servidor.pem" 1 "podrían ser secretos"

# 8. nombre de paquete que no es plataforma-<v>-{linux-x64.tar.gz|win-x64.zip}
cp "$PAQ" "$T/ent/paquete-cualquiera.tar.gz"
correr "$T/ent/paquete-cualquiera.tar.gz" "$T/m-ok.json"; rechaza "8 nombre de paquete que no es plataforma-<v>-…" 2 "debe ser plataforma"

# 9. paquete correcto (tar): se usa la salida del control (caso 0)
S0="$T/sal1"; R="$S0/instalacion-demo-$V-linux-x64.tar.gz"
if [ -f "$R" ] && [ -f "$R.sha256" ] && ( cd "$S0" && sha256sum -c "$(basename "$R").sha256" > /dev/null 2>&1 ); then pasa "9a sale instalacion-demo-$V-linux-x64.tar.gz con su .sha256 (sha256sum -c lo acepta)"
else falla "9a no salió el paquete o su suma no cuadra"; fi
mkdir "$T/des"; tar -xzf "$R" -C "$T/des" 2> /dev/null
[ "$(find "$T/des" -mindepth 1 -maxdepth 1 | wc -l | tr -d ' ')" = 1 ] && [ -d "$T/des/instalacion-demo-$V-linux-x64" ] && pasa "9b una sola raíz instalacion-demo-$V-linux-x64/" || falla "9b la raíz del paquete no es la esperada"
P9="$T/des/instalacion-demo-$V-linux-x64"
[ "$(cat "$P9/HUELLA" 2> /dev/null)" = "$(bash "$I/comun/huella.sh" "$P9")" ] && pasa "9c HUELLA igual a huella.sh recalculada" || falla "9c HUELLA no coincide con la recalculada"
faltan=""; for f in demo/demo.sql.gz demo/manifiesto-demo.json demo/instalar-demo.sh demo/lib/demo-comun.sh demo/LEEME-demo.md demo/preparador; do [ -e "$P9/$f" ] || faltan="$faltan $f"; done
[ -z "$faltan" ] && pasa "9d están demo/{demo.sql.gz,manifiesto-demo.json,instalar-demo.sh,lib/demo-comun.sh,LEEME-demo.md,preparador/}" || falla "9d faltan:$faltan"
[ "$(permiso "$P9/demo/instalar-demo.sh")" = 755 ] && [ "$(permiso "$P9/demo/preparador/Plataforma.Herramientas.PreparadorDemo")" = 755 ] && pasa "9e instalar-demo.sh y el preparador con permiso 755" || falla "9e permisos distintos de 755"
mkdir "$T/orig2"; tar -xzf "$PAQ" -C "$T/orig2"
[ "$(sha256sum "$PAQ" | cut -d' ' -f1)" = "$SUMA_PAQ" ] && [ "$(bash "$I/comun/huella.sh" "$T/orig2/plataforma-$V-linux-x64")" = "$(cat "$T/orig2/plataforma-$V-linux-x64/HUELLA")" ] && [ -z "$(find "$T/orig2" -path '*/demo*')" ] && pasa "9f el paquete de origen no cambió (misma suma, sin demo/, su HUELLA sigue valiendo)" || falla "9f el paquete de origen cambió"

# 10. paquete correcto (zip)
if command -v zip > /dev/null 2>&1 && command -v unzip > /dev/null 2>&1; then
  mkdir -p "$T/zorig"; cp -a "$T/orig/plataforma-$V-linux-x64" "$T/zorig/plataforma-$V-win-x64"
  ( cd "$T/zorig" && zip -qr "$T/ent/plataforma-$V-win-x64.zip" "plataforma-$V-win-x64" )
  correr "$T/ent/plataforma-$V-win-x64.zip" "$T/m-ok.json"
  RZ="$SAL/instalacion-demo-$V-win-x64.zip"
  if [ "$RC" = 0 ] && [ -f "$RZ" ] && [ -f "$RZ.sha256" ]; then
    mkdir "$T/zdes"; unzip -q "$RZ" -d "$T/zdes"; PZ="$T/zdes/instalacion-demo-$V-win-x64"
    if [ -f "$PZ/demo/instalar-demo.ps1" ] && [ -f "$PZ/demo/lib/demo-comun.ps1" ] && [ ! -e "$PZ/demo/instalar-demo.sh" ]; then pasa "10 (zip) trae instalar-demo.ps1 y lib/demo-comun.ps1 y no instalar-demo.sh"
    else falla "10 (zip) los guiones de la variante no son los de Windows"; fi
  else falla "10 (zip) debía salir 0 y dejar el .zip con su .sha256 (salió $RC; ${OUT:0:160})"; fi
else salta "10 sin zip o sin unzip en este equipo: no se prueba el paquete de Windows"; fi

if [ "$FALLAS" = 0 ]; then echo "Todas las pruebas de empaquetar-demo.sh pasaron."; exit 0; fi
echo "$FALLAS pruebas fallaron." >&2; exit 1
