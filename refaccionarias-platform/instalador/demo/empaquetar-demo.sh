#!/usr/bin/env bash
# Convierte un paquete normal del instalador en un paquete DEMO (SPEC-DEMO-001 §7.3): le agrega demo/ con el volcado, el manifiesto, el
# preparador publicado y los guiones de la variante, y recalcula HUELLA. No modifica el paquete de origen ni ningún guion del instalador real.
# Uso: empaquetar-demo.sh --paquete plataforma-<v>-<rid>.{tar.gz|zip} --volcado demo.sql.gz --manifiesto manifiesto-demo.json \
#                         --preparador <carpeta publicada> --salida <carpeta>
# Sale: <salida>/instalacion-demo-<v>-<rid>.{tar.gz|zip} con su suma SHA-256. Se niega si el volcado o las migraciones no corresponden al manifiesto.
set -euo pipefail
paquete=""; volcado=""; manifiesto=""; preparador=""; salida=""
while [ $# -gt 0 ]; do
  [ $# -ge 2 ] || { echo "Falta el valor de $1" >&2; exit 2; }
  case "$1" in
    --paquete) paquete="$2";; --volcado) volcado="$2";; --manifiesto) manifiesto="$2";; --preparador) preparador="$2";; --salida) salida="$2";;
    *) echo "Opción desconocida: $1" >&2; exit 2;;
  esac; shift 2
done
for f in "$paquete" "$volcado" "$manifiesto"; do [ -f "$f" ] || { echo "No existe el archivo: $f" >&2; exit 2; }; done
[ -d "$preparador" ] || { echo "No existe la carpeta del preparador: $preparador" >&2; exit 2; }
[ -n "$salida" ] || { echo "Falta --salida" >&2; exit 2; }
aqui="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
instalador="$(dirname "$aqui")"
mkdir -p "$salida"; salida="$(cd "$salida" && pwd)"
trabajo="$(mktemp -d)"; trap 'rm -rf "$trabajo"' EXIT

base="$(basename "$paquete")"
case "$base" in
  plataforma-*-linux-x64.tar.gz) rid=linux-x64; formato=tar; nombre="${base%.tar.gz}";;
  plataforma-*-win-x64.zip) rid=win-x64; formato=zip; nombre="${base%.zip}";;
  *) echo "El nombre del paquete debe ser plataforma-<versión>-{linux-x64.tar.gz|win-x64.zip}" >&2; exit 2;;
esac
# IT-1411: los programas se comprueban antes de extraer nada (sin ellos fallaría a media corrida con «command not found»).
if [ "$formato" = tar ]; then programas="python3 sha256sum tar gzip"; else programas="python3 sha256sum zip unzip"; fi
for c in $programas; do command -v "$c" > /dev/null || { echo "Falta el programa '$c'." >&2; exit 2; }; done
if [ "$formato" = tar ]; then tar -xzf "$paquete" -C "$trabajo"; else unzip -q "$paquete" -d "$trabajo"; fi
# La carpeta raíz del paquete es la única que trae el archivo (no se deduce del nombre del archivo: puede haberse renombrado).
raiz="$(find "$trabajo" -mindepth 1 -maxdepth 1 -type d | head -1)"
[ "$(find "$trabajo" -mindepth 1 -maxdepth 1 | wc -l)" -eq 1 ] && [ -d "$raiz" ] || { echo "El paquete de origen debe traer una sola carpeta raíz." >&2; exit 1; }
[ -f "$raiz/VERSION" ] && [ -d "$raiz/migraciones" ] || { echo "El paquete de origen no tiene la forma esperada." >&2; exit 1; }
version="$(tr -d '[:space:]' < "$raiz/VERSION")"

# Coherencia: el volcado y las migraciones deben ser los del manifiesto (AC-DEMO-12), y el manifiesto no puede llevar secretos (R5).
python3 -I - "$manifiesto" "$volcado" "$raiz/migraciones" <<'PY'
import hashlib, json, os, subprocess, sys
m = json.load(open(sys.argv[1], encoding="utf-8"))
suma = hashlib.sha256(open(sys.argv[2], "rb").read()).hexdigest()
if m.get("sha256Volcado") != suma:
    sys.exit("El volcado no coincide con sha256Volcado del manifiesto.")
lista = subprocess.run("find . -type f ! -name HUELLA ! -name MANIFIESTO.sha256 -print0 | LC_ALL=C sort -z | xargs -0 sha256sum | sha256sum | cut -d' ' -f1",
                       shell=True, cwd=sys.argv[3], capture_output=True, text=True, check=True).stdout.strip()
if m.get("huellaMigraciones") != lista:
    sys.exit("La huella de migraciones del manifiesto no es la de este paquete (respaldo de otra versión).")
def claves(x):
    if isinstance(x, dict):
        for k, v in x.items():
            yield str(k).lower()
            yield from claves(v)
    elif isinstance(x, list):
        for v in x:
            yield from claves(v)
# IT-488: SOLO «catalogosSat.catalogos» (nombres de catálogos del SAT como c_ClaveProdServ, con su conteo de filas ENTERO) se excluye del escaneo de nombres; el resto de
# catalogosSat y todo lo demás se escanea. Además se rechazan valores de texto con forma de secreto, en cualquier ruta.
def sin_nombres_de_catalogos(x):
    sat = x.get("catalogosSat")
    if isinstance(sat, dict) and isinstance(sat.get("catalogos"), dict) and all(isinstance(v, int) and not isinstance(v, bool) for v in sat["catalogos"].values()):
        x = dict(x); sat = dict(sat); sat["catalogos"] = {}; x["catalogosSat"] = sat
    return x
import re
def valores(x):
    if isinstance(x, dict):
        for v in x.values():
            yield from valores(v)
    elif isinstance(x, list):
        for v in x:
            yield from valores(v)
    elif isinstance(x, str):
        yield x
for k in claves(sin_nombres_de_catalogos(m)):
    if any(p in k for p in ("contrase", "password", "secreto", "llave", "token", "clave", "activacion")):
        sys.exit("El manifiesto contiene un campo que parece un secreto: " + k)
for v in valores(m):
    if re.search(r"sk_(live|test)_|-----BEGIN [A-Z ]*PRIVATE KEY|AKIA[0-9A-Z]{16}|ghp_[A-Za-z0-9]{20}|xox[bp]-", v):
        sys.exit("El manifiesto contiene un valor que parece un secreto.")
PY

echo "== Carpeta demo/"
d="$raiz/demo"
mkdir -p "$d/lib" "$d/preparador"
cp "$volcado" "$d/demo.sql.gz"; cp "$manifiesto" "$d/manifiesto-demo.json"
cp -a "$preparador/." "$d/preparador/"
if [ "$rid" = linux-x64 ]; then
  cp "$aqui/instalar-demo.sh" "$d/"; cp "$aqui/lib/demo-comun.sh" "$d/lib/"
  chmod 755 "$d/instalar-demo.sh"; find "$d/preparador" -maxdepth 1 -type f -name 'Plataforma.Herramientas.PreparadorDemo' -exec chmod 755 {} \;
else
  cp "$aqui/instalar-demo.ps1" "$d/"; cp "$aqui/lib/demo-comun.ps1" "$d/lib/"
fi
cp "$aqui/LEEME.md" "$d/LEEME-demo.md"

# Ninguna llave, certificado ni archivo de entorno puede viajar (como en el empaquetador real).
if find "$raiz" \( -name '*.pfx' -o -name '*.key' -o -name '*.pem' -o -name '.env' -o -name '*.env' -o -name 'appsettings.*.json' \) | grep -q .; then
  find "$raiz" \( -name '*.pfx' -o -name '*.key' -o -name '*.pem' -o -name '.env' -o -name '*.env' -o -name 'appsettings.*.json' \) >&2
  echo "El paquete contiene archivos que podrían ser secretos; se cancela." >&2; exit 1
fi

"$instalador/comun/huella.sh" "$raiz" --escribir > /dev/null
nuevo="instalacion-demo-$version-$rid"
mv "$raiz" "$trabajo/$nuevo"
if [ "$formato" = tar ]; then
  tar -C "$trabajo" --owner=0 --group=0 -czf "$salida/$nuevo.tar.gz" "$nuevo"; resultado="$salida/$nuevo.tar.gz"
else
  (cd "$trabajo" && zip -qr "$salida/$nuevo.zip" "$nuevo"); resultado="$salida/$nuevo.zip"
fi
(cd "$salida" && sha256sum "$(basename "$resultado")" > "$(basename "$resultado").sha256")
echo "Paquete DEMO: $resultado"
