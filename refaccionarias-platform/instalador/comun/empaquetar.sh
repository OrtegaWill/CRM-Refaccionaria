#!/usr/bin/env bash
# Arma el paquete de una versión (SPEC-INS-001 §2): el servidor publicado de forma autocontenida, la aplicación web compilada,
# los guiones de migración y los guiones de instalación. No lleva secretos: ni contraseñas, ni certificados, ni llaves.
#
# Uso: empaquetar.sh --rid linux-x64|win-x64 --version <versión> --salida <carpeta> [--web <carpeta ya compilada>] [--fuente <refaccionarias-platform>] [--catalogos <zip>] [--solo-verificar-catalogos]
# Catálogos del SAT (SPEC-FIS-001 §6.1 punto 15; DEC-252): por omisión el paquete lleva instalador/catalogos/catalogos-sat.zip, versionado en el repositorio,
# y antes de usarlo se verifica su SHA-256 contra el de instalador/catalogos/ORIGEN.md (si no coincide, se cancela). --catalogos <zip> lo sustituye
# (sin esa verificación: es el ZIP que produce herramientas-ci/catalogos-sat). --solo-verificar-catalogos comprueba el ZIP y termina (para las pruebas).
# Sale: <salida>/plataforma-<versión>-<rid>.tar.gz (Linux) o .zip (Windows), con su suma SHA-256 al lado.
# Requiere el SDK de .NET (global.json), Node (.nvmrc, solo si no se da --web), tar y zip (solo win-x64; en Windows, Git Bash no trae
# zip ni unzip: hay que instalarlos aparte).
set -euo pipefail

rid=""; version=""; salida=""; web=""; fuente=""; catalogos=""; solo_verificar=0
while [ $# -gt 0 ]; do
  case "$1" in
    --rid) rid="$2"; shift 2;;
    --version) version="$2"; shift 2;;
    --salida) salida="$2"; shift 2;;
    --web) web="$2"; shift 2;;
    --fuente) fuente="$2"; shift 2;;
    --catalogos) catalogos="$2"; shift 2;;
    --solo-verificar-catalogos) solo_verificar=1; shift;;
    *) echo "Opción desconocida: $1" >&2; exit 2;;
  esac
done
[ "$solo_verificar" = 1 ] || case "$rid" in linux-x64|win-x64) ;; *) echo "--rid debe ser linux-x64 o win-x64" >&2; exit 2;; esac
[ "$solo_verificar" = 1 ] || [[ "$version" =~ ^[0-9A-Za-z][0-9A-Za-z._+-]*$ ]] || { echo "--version no es válida (letras, números, . _ + -)" >&2; exit 2; }
[ "$solo_verificar" = 1 ] || [ -n "$salida" ] || { echo "Falta --salida" >&2; exit 2; }
[ -z "$catalogos" ] || [ -f "$catalogos" ] || { echo "No existe el ZIP de catálogos: $catalogos" >&2; exit 2; }
# IT-1048: se comprueba antes de publicar; sin zip el paquete de Windows fallaba al final. Git Bash no trae zip ni unzip.
if [ "$solo_verificar" != 1 ] && [ "$rid" = win-x64 ] && ! command -v zip > /dev/null 2>&1; then
  echo "Falta «zip», necesario para el paquete win-x64. Git Bash en Windows no trae zip ni unzip: instálelos y póngalos en el PATH." >&2
  exit 1
fi

aqui="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
instalador="$(dirname "$aqui")"
plataforma="$(dirname "$instalador")"

# AC-454-1 y AC-454-2: sin --catalogos, el ZIP versionado en el repositorio, y solo si su SHA-256 es el que declara ORIGEN.md.
if [ -z "$catalogos" ]; then
  catalogos="$instalador/catalogos/catalogos-sat.zip"
  origen_md="$instalador/catalogos/ORIGEN.md"
  [ -f "$catalogos" ] || { echo "Falta el ZIP de catálogos del SAT versionado: $catalogos (o pase --catalogos <zip>)." >&2; exit 1; }
  [ -f "$origen_md" ] || { echo "Falta $origen_md: sin él no se puede verificar el ZIP de catálogos del SAT." >&2; exit 1; }
  esperado="$(sed -n 's/.*SHA-256 del ZIP: `\([0-9a-f]\{64\}\)`.*/\1/p' "$origen_md" | head -1)"
  [ -n "$esperado" ] || { echo "ORIGEN.md no declara «SHA-256 del ZIP: \`<64 hex en minúscula>\`»." >&2; exit 1; }
  real="$(sha256sum "$catalogos" | cut -d' ' -f1)"
  if [ "$real" != "$esperado" ]; then
    echo "El ZIP de catálogos del SAT no coincide con ORIGEN.md (esperado $esperado, real $real). Se cancela el empaquetado: restáurelo o actualice ORIGEN.md (ver LEEME.md)." >&2
    exit 1
  fi
fi
if [ "$solo_verificar" = 1 ]; then echo "Catálogos del SAT verificados: $catalogos"; exit 0; fi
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

echo "== Catálogos del SAT"
mkdir -p "$raiz/catalogos"
cp "$catalogos" "$raiz/catalogos/catalogos-sat.zip"

echo "== Guiones"
echo "$version" > "$raiz/VERSION"
cp "$instalador/LEEME.md" "$raiz/LEEME.md"
cp "$aqui/descargas.txt" "$raiz/descargas.txt"
if [ "$rid" = linux-x64 ]; then
  mkdir -p "$raiz/lib"
  cp "$instalador/linux/instalar.sh" "$instalador/linux/desinstalar.sh" "$instalador/linux/confiar-pc.sh" "$instalador/linux/confiar-central.sh" "$instalador/linux/respaldo.sh" "$instalador/linux/restaurar.sh" "$instalador/linux/restablecer-limpia.sh" "$instalador/linux/renovar-certificado.sh" "$instalador/linux/renovar-certificado-publico.sh" "$raiz/"
  cp "$instalador/linux/lib/comun.sh" "$instalador/linux/lib/cifrado.sh" "$instalador/linux/lib/red-publica.sh" "$raiz/lib/"
  chmod 755 "$raiz"/*.sh "$raiz/servidor/Plataforma.Anfitrion.Sucursal"
else
  mkdir -p "$raiz/lib"
  cp "$instalador/windows/instalar.ps1" "$instalador/windows/desinstalar.ps1" "$instalador/windows/confiar-pc.ps1" "$instalador/windows/confiar-central.ps1" "$instalador/windows/respaldo.ps1" "$instalador/windows/restaurar.ps1" "$instalador/windows/restablecer-limpia.ps1" "$instalador/windows/renovar-certificado.ps1" "$instalador/windows/autorizar-equipo.ps1" "$raiz/"
  cp "$instalador/windows/lib/comun.ps1" "$instalador/windows/lib/cifrado.ps1" "$instalador/windows/lib/equipo.ps1" "$raiz/lib/"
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
