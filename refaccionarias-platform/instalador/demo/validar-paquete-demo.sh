#!/usr/bin/env bash
# IT-1413: comprobación de SOLO LECTURA del paquete DEMO terminado, tal cual se copia a la memoria USB (SPEC-DEMO-001 §7.3, AC-DEMO-10 y 12).
# Uso: validar-paquete-demo.sh <instalacion-demo-<v>-<rid>.{tar.gz|zip}>
# Salidas: 0 todo bien · 1 alguna comprobación falla (una línea «FALLA …» por cada una; sigue con las demás) · 2 uso o falta un programa.
# No se agrega al paquete: la usa quien arma la versión. Trabaja en una carpeta temporal que borra al terminar y no modifica el archivo.
set -uo pipefail
archivo="${1:-}"
[ -n "$archivo" ] && [ $# -eq 1 ] || { echo "Uso: validar-paquete-demo.sh <instalacion-demo-<v>-<rid>.{tar.gz|zip}>" >&2; exit 2; }
[ -f "$archivo" ] || { echo "No existe el archivo: $archivo" >&2; exit 2; }
aqui="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
instalador="$(dirname "$aqui")"
nombre="$(basename "$archivo")"
if [[ "$nombre" =~ ^instalacion-demo-(.+)-(linux-x64|win-x64)\.(tar\.gz|zip)$ ]]; then
  version="${BASH_REMATCH[1]}"; rid="${BASH_REMATCH[2]}"; ext="${BASH_REMATCH[3]}"
else echo "El nombre debe ser instalacion-demo-<versión>-{linux-x64|win-x64}.{tar.gz|zip}: $nombre" >&2; exit 2; fi
case "$rid.$ext" in linux-x64.tar.gz|win-x64.zip) ;; *) echo "El formato ($ext) no corresponde a $rid." >&2; exit 2;; esac
programas="python3 sha256sum gzip cmp"
if [ "$ext" = zip ]; then programas="$programas unzip"; else programas="$programas tar"; fi
for c in $programas; do command -v "$c" > /dev/null || { echo "Falta el programa '$c'." >&2; exit 2; }; done

T="$(mktemp -d)"; trap 'rm -rf "$T"' EXIT
fallas=0
falla() { echo "FALLA $*"; fallas=$((fallas + 1)); }
ok() { echo "ok    $*"; }
permiso() { stat -c %a "$1" 2> /dev/null || stat -f %Lp "$1"; }   # GNU y BSD/macOS
suma() { sha256sum "$1" | cut -d' ' -f1; }

# 1. integridad del archivo
integro=1
if [ "$ext" = zip ]; then unzip -tq "$archivo" > /dev/null 2>&1 || integro=0; else tar -tzf "$archivo" > /dev/null 2>&1 || integro=0; fi
if [ "$integro" = 0 ]; then falla "1 el archivo está dañado o truncado (no se puede leer completo)"; echo "Resultado: $fallas comprobaciones fallaron."; exit 1; fi
ok "1 el archivo se lee completo"
if [ -f "$archivo.sha256" ]; then
  esperada="$(cut -d' ' -f1 "$archivo.sha256")"
  [ "$(suma "$archivo")" = "$esperada" ] && ok "1 la suma de $nombre.sha256 coincide" || falla "1 la suma de $nombre.sha256 NO coincide con el archivo"
else ok "1 (sin $nombre.sha256 junto al archivo: no se compara)"; fi

# extraer
if [ "$ext" = zip ]; then unzip -q "$archivo" -d "$T/x"; else mkdir "$T/x" && tar -xzf "$archivo" -C "$T/x"; fi
# 2. una sola raíz, con el nombre del archivo, y VERSION
n="$(find "$T/x" -mindepth 1 -maxdepth 1 | wc -l | tr -d ' ')"
raiz="$T/x/instalacion-demo-$version-$rid"
if [ "$n" = 1 ] && [ -d "$raiz" ]; then
  ok "2 una sola carpeta raíz, instalacion-demo-$version-$rid"
  [ "$(tr -d '[:space:]' < "$raiz/VERSION" 2> /dev/null)" = "$version" ] && ok "2 VERSION = $version" || falla "2 VERSION no es $version"
else
  falla "2 debe haber una sola carpeta raíz llamada instalacion-demo-$version-$rid (hay $n: $(ls "$T/x" | head -3 | tr '\n' ' '))"
  echo "Resultado: $fallas comprobaciones fallaron."; exit 1
fi

# 3. HUELLA y MANIFIESTO.sha256 recalculados (en una copia: lo extraído no se toca)
cp -R "$raiz" "$T/recalculo"
bash "$instalador/comun/huella.sh" "$T/recalculo" --escribir > /dev/null 2>&1
[ "$(cat "$raiz/HUELLA" 2> /dev/null)" = "$(cat "$T/recalculo/HUELLA")" ] && ok "3 HUELLA = la que recalcula huella.sh" || falla "3 HUELLA no es la que recalcula huella.sh (el contenido cambió después de armarse)"
cmp -s "$raiz/MANIFIESTO.sha256" "$T/recalculo/MANIFIESTO.sha256" && ok "3 MANIFIESTO.sha256 = la lista que recalcula huella.sh" || falla "3 MANIFIESTO.sha256 no es la lista que recalcula huella.sh"

# 4. demo/
d="$raiz/demo"
if [ -s "$d/demo.sql.gz" ] && gzip -t "$d/demo.sql.gz" 2> /dev/null; then ok "4 demo/demo.sql.gz no vacío y gzip íntegro"; else falla "4 demo/demo.sql.gz falta, está vacío o no es un gzip válido"; fi
if python3 -I -c 'import json,sys; sys.exit(0 if json.load(open(sys.argv[1], encoding="utf-8")).get("formato") == 1 else 1)' "$d/manifiesto-demo.json" 2> /dev/null; then ok "4 demo/manifiesto-demo.json es JSON con formato 1"
else falla "4 demo/manifiesto-demo.json falta, no es JSON o su formato no es 1"; fi
[ -f "$d/LEEME-demo.md" ] && ok "4 demo/LEEME-demo.md" || falla "4 falta demo/LEEME-demo.md"
if [ -d "$d/preparador" ] && [ -n "$(ls -A "$d/preparador" 2> /dev/null)" ]; then ok "4 demo/preparador/ con contenido"; else falla "4 demo/preparador/ falta o está vacío"; fi
if [ "$rid" = linux-x64 ]; then
  [ -f "$raiz/demo/instalar-demo.sh" ] || falla "4 falta demo/instalar-demo.sh"
  [ ! -f "$raiz/demo/instalar-demo.sh" ] || { [ "$(permiso "$raiz/demo/instalar-demo.sh")" = 755 ] && ok "4 demo/instalar-demo.sh con permiso 755" || falla "4 demo/instalar-demo.sh debe tener permiso 755 (tiene $(permiso "$raiz/demo/instalar-demo.sh"))"; }
  # lib/demo-comun.sh se carga con «source», no se ejecuta: empaquetar-demo.sh la copia con el modo del repositorio y no se exige 755.
  [ -f "$raiz/demo/lib/demo-comun.sh" ] && ok "4 demo/lib/demo-comun.sh" || falla "4 falta demo/lib/demo-comun.sh"
  prep="$d/preparador/Plataforma.Herramientas.PreparadorDemo"
  if [ -f "$prep" ] && [ -x "$prep" ]; then ok "4 el preparador es ejecutable"; else falla "4 demo/preparador/Plataforma.Herramientas.PreparadorDemo falta o no es ejecutable"; fi
else
  for f in demo/instalar-demo.ps1 demo/lib/demo-comun.ps1; do
    [ -f "$raiz/$f" ] || { falla "4 falta $f"; continue; }
    [ "$(head -c 3 "$raiz/$f" | od -An -tx1 | tr -d ' \n')" = efbbbf ] && ok "4 $f con BOM UTF-8" || falla "4 $f debe empezar con BOM UTF-8 (Windows PowerShell 5.1 lo necesita)"
  done
fi

# 5. el manifiesto describe lo que viaja
if [ -f "$d/demo.sql.gz" ] && [ -f "$d/manifiesto-demo.json" ]; then
  sv="$(python3 -I -c 'import json,sys; print(json.load(open(sys.argv[1], encoding="utf-8")).get("sha256Volcado",""))' "$d/manifiesto-demo.json" 2> /dev/null)"
  hm="$(python3 -I -c 'import json,sys; print(json.load(open(sys.argv[1], encoding="utf-8")).get("huellaMigraciones",""))' "$d/manifiesto-demo.json" 2> /dev/null)"
  [ -n "$sv" ] && [ "$sv" = "$(suma "$d/demo.sql.gz")" ] && ok "5 sha256Volcado = la suma de demo.sql.gz" || falla "5 sha256Volcado del manifiesto no es la suma de demo.sql.gz"
  [ -d "$raiz/migraciones" ] && [ -n "$hm" ] && [ "$hm" = "$(bash "$instalador/comun/huella.sh" "$raiz/migraciones" 2> /dev/null)" ] && ok "5 huellaMigraciones = la huella de migraciones/" || falla "5 huellaMigraciones del manifiesto no es la huella de migraciones/ (respaldo de otra versión)"
fi

# 6. catálogos del SAT idénticos a los versionados
if [ -f "$raiz/catalogos/catalogos-sat.zip" ] && cmp -s "$raiz/catalogos/catalogos-sat.zip" "$instalador/catalogos/catalogos-sat.zip"; then ok "6 catalogos/catalogos-sat.zip es idéntico al versionado"
else falla "6 catalogos/catalogos-sat.zip falta o no es idéntico al versionado (instalador/catalogos/catalogos-sat.zip)"; fi

# 7. nada que parezca secreto y nombres seguros para la huella en Windows
secretos="$(find "$raiz" \( -name '*.pfx' -o -name '*.key' -o -name '*.pem' -o -name '.env' -o -name '*.env' -o -name 'appsettings.*.json' \) | sed "s|^$raiz/||")"
[ -z "$secretos" ] && ok "7 sin *.pfx, *.key, *.pem, .env ni appsettings.*.json" || falla "7 archivos que podrían ser secretos: $(echo "$secretos" | head -3 | tr '\n' ' ')"
raros="$(find "$raiz" -name '*\\*' | sed "s|^$raiz/||")"
[ -z "$raros" ] && ok "7 sin nombres con barra invertida" || falla "7 nombres con barra invertida (rompen la huella en Windows): $(echo "$raros" | head -3 | tr '\n' ' ')"
salto="$(find "$raiz" -name "*"$'\n'"*" -print0 | tr -cd '\0' | wc -c | tr -d ' ')"
[ "$salto" = 0 ] && ok "7 sin nombres con salto de línea" || falla "7 nombres con salto de línea"

# 8. datos para el acta
echo
echo "Versión: $version · rid: $rid · huella: $(cat "$raiz/HUELLA" 2> /dev/null) · tamaño del archivo: $(wc -c < "$archivo" | tr -d ' ') bytes · archivos: $(find "$raiz" -type f | wc -l | tr -d ' ')"
if [ "$fallas" = 0 ]; then echo "Resultado: el paquete está completo e íntegro."; exit 0; fi
echo "Resultado: $fallas comprobaciones fallaron." ; exit 1
