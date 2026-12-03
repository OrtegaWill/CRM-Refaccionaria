#!/usr/bin/env bash
# Arma el paquete de una versión (SPEC-INS-001 §2): el servidor publicado de forma autocontenida, la aplicación web compilada,
# los guiones de migración y los guiones de instalación. No lleva secretos: ni contraseñas, ni certificados, ni llaves.
#
# Uso: empaquetar.sh --rid linux-x64|win-x64 --version <versión> --salida <carpeta> [--web <carpeta ya compilada>] [--fuente <refaccionarias-platform>] [--catalogos <zip>]
# --catalogos: el ZIP de los catálogos del SAT que produce herramientas-ci/catalogos-sat (SPEC-FIS-001 §6.1 punto 15); toda versión que se entrega lo lleva.
# Sale: <salida>/plataforma-<versión>-<rid>.tar.gz (Linux) o .zip (Windows), con su suma SHA-256 al lado.
# Requiere el SDK de .NET (global.json), Node (.nvmrc, solo si no se da --web), tar y zip.
set -euo pipefail

rid=""; version=""; salida=""; web=""; fuente=""; catalogos=""
while [ $# -gt 0 ]; do
  case "$1" in
    --rid) rid="$2"; shift 2;;
    --version) version="$2"; shift 2;;
    --salida) salida="$2"; shift 2;;
    --web) web="$2"; shift 2;;
    --fuente) fuente="$2"; shift 2;;
    --catalogos) catalogos="$2"; shift 2;;
    *) echo "Opción desconocida: $1" >&2; exit 2;;
  esac
done
case "$rid" in linux-x64|win-x64) ;; *) echo "--rid debe ser linux-x64 o win-x64" >&2; exit 2;; esac
[[ "$version" =~ ^[0-9A-Za-z][0-9A-Za-z._+-]*$ ]] || { echo "--version no es válida (letras, números, . _ + -)" >&2; exit 2; }
[ -n "$salida" ] || { echo "Falta --salida" >&2; exit 2; }
[ -z "$catalogos" ] || [ -f "$catalogos" ] || { echo "No existe el ZIP de catálogos: $catalogos" >&2; exit 2; }

aqui="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
instalador="$(dirname "$aqui")"
plataforma="$(dirname "$instalador")"
# --fuente: otra copia de refaccionarias-platform de donde tomar servidor, migraciones y aplicación web (por omisión, esta).
fuente="${fuente:-$plataforma}"
backend="$fuente/src/backend"
frontend="$fuente/src/frontend"
mkdir -p "$salida"; salida="$(cd "$salida" && pwd)"
trabajo="$(mktemp -d)"
trap 'rm -rf "$trabajo"' EXIT
nombre="plataforma-$version-$rid"
raiz="$trabajo/$nombre"
mkdir -p "$raiz"

echo "== Servidor ($rid, autocontenido)"
dotnet publish "$backend/Anfitrion.Sucursal/Plataforma.Anfitrion.Sucursal.csproj" -c Release -r "$rid" --self-contained true \
  -p:DebugType=None -p:DebugSymbols=false -o "$raiz/servidor" --nologo -v quiet

echo "== Aplicación web"
if [ -z "$web" ]; then
  (cd "$frontend" && npm ci && npm run build && npm run salida)
  web="$frontend/dist/aplicacion/browser"
fi
[ -f "$web/index.html" ] || { echo "La aplicación web no tiene index.html: $web" >&2; exit 1; }
cp -a "$web" "$raiz/wwwroot"

echo "== Migraciones"
cp -a "$fuente/database/migrations" "$raiz/migraciones"

if [ -n "$catalogos" ]; then
  echo "== Catálogos del SAT"
  mkdir -p "$raiz/catalogos"
  cp "$catalogos" "$raiz/catalogos/catalogos-sat.zip"
else
  echo "AVISO: sin --catalogos el paquete no lleva los catálogos del SAT; no sirve para entregar una versión." >&2
fi

echo "== Guiones"
echo "$version" > "$raiz/VERSION"
cp "$instalador/LEEME.md" "$raiz/LEEME.md"
cp "$aqui/descargas.txt" "$raiz/descargas.txt"
if [ "$rid" = linux-x64 ]; then
  mkdir -p "$raiz/lib"
  cp "$instalador/linux/instalar.sh" "$instalador/linux/desinstalar.sh" "$instalador/linux/confiar-pc.sh" "$instalador/linux/respaldo.sh" "$instalador/linux/restaurar.sh" "$raiz/"
  cp "$instalador/linux/lib/comun.sh" "$instalador/linux/lib/cifrado.sh" "$raiz/lib/"
  chmod 755 "$raiz"/*.sh "$raiz/servidor/Plataforma.Anfitrion.Sucursal"
else
  mkdir -p "$raiz/lib"
  cp "$instalador/windows/instalar.ps1" "$instalador/windows/desinstalar.ps1" "$instalador/windows/confiar-pc.ps1" "$instalador/windows/respaldo.ps1" "$instalador/windows/restaurar.ps1" "$raiz/"
  cp "$instalador/windows/lib/comun.ps1" "$instalador/windows/lib/cifrado.ps1" "$raiz/lib/"
fi

# Ninguna llave, certificado, contraseña ni archivo de entorno puede viajar en el paquete.
if find "$raiz" \( -name '*.pfx' -o -name '*.key' -o -name '*.pem' -o -name '.env' -o -name '*.env' -o -name 'appsettings.*.json' \) | grep -q .; then
  find "$raiz" \( -name '*.pfx' -o -name '*.key' -o -name '*.pem' -o -name '.env' -o -name '*.env' -o -name 'appsettings.*.json' \) >&2
  echo "El paquete contiene archivos que podrían ser secretos; se cancela." >&2
  exit 1
fi

"$aqui/huella.sh" "$raiz" --escribir > /dev/null
if [ "$rid" = linux-x64 ]; then
  tar -C "$trabajo" --owner=0 --group=0 -czf "$salida/$nombre.tar.gz" "$nombre"
  paquete="$salida/$nombre.tar.gz"
else
  (cd "$trabajo" && zip -qr "$salida/$nombre.zip" "$nombre")
  paquete="$salida/$nombre.zip"
fi
(cd "$salida" && sha256sum "$(basename "$paquete")" > "$(basename "$paquete").sha256")
echo "Paquete: $paquete"
