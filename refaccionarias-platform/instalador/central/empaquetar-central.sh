#!/usr/bin/env bash
# Arma el paquete del servidor central para Linux (SPEC-INS-002 §2 y §6, IT-714): el ejecutable autocontenido, el portal compilado, las
# migraciones y los guiones de instalación del central. No lleva secretos: un analizador cancela el empaquetado si encuentra alguno.
#
# Uso: empaquetar-central.sh --version <versión> --salida <carpeta> [--servidor <carpeta publicada>] [--portal <carpeta compilada>] [--fuente <refaccionarias-platform>]
# Sin --servidor:  dotnet publish de Anfitrion.Central (Release, linux-x64, autocontenido).
# Sin --portal:    npm ci && npm run build:portal, y toma dist/portal/browser.
# Sale: <salida>/plataforma-central-<versión>-linux-x64.tar.gz y su .sha256 al lado.
# Disposición del paquete (contrato con IT-715): servidor/ portal/ migraciones/ VERSION HUELLA MANIFIESTO.sha256 descargas.txt lib/comun.sh lib/cifrado.sh
# y todo lo que haya en instalador/central/** salvo este guion, con sus subcarpetas (así los guiones nuevos no obligan a editar este).
# Códigos: 0 bien; 1 secreto hallado o fallo al armar; 2 uso incorrecto.
set -euo pipefail

uso() { echo "$1" >&2; exit 2; }
version=""; salida=""; servidor=""; portal=""; fuente=""
while [ $# -gt 0 ]; do
  case "$1" in
    --version|--salida|--servidor|--portal|--fuente)
      [ $# -ge 2 ] || uso "Falta el valor de $1"
      case "$1" in
        --version) version="$2";; --salida) salida="$2";; --servidor) servidor="$2";; --portal) portal="$2";; --fuente) fuente="$2";;
      esac
      shift 2;;
    *) uso "Opción desconocida: $1";;
  esac
done
[[ "$version" =~ ^[0-9A-Za-z][0-9A-Za-z._+-]*$ ]] || uso "--version es obligatoria y solo admite letras, números, . _ + -"
[ -n "$salida" ] || uso "Falta --salida"
[[ "$salida" != -* ]] || uso "--salida no puede empezar con -: $salida"
[ -z "$servidor" ] || [ -f "$servidor/Plataforma.Anfitrion.Central" ] || uso "El servidor no tiene el ejecutable Plataforma.Anfitrion.Central: $servidor"
[ -z "$portal" ] || [ -f "$portal/index.html" ] || uso "El portal no tiene index.html: $portal"
[ -z "$fuente" ] || [ -d "$fuente/database/migrations" ] || uso "--fuente no es una copia de refaccionarias-platform: $fuente"

aqui="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
instalador="$(dirname "$aqui")"
fuente="${fuente:-$(dirname "$instalador")}"
mkdir -p "$salida"; salida="$(cd "$salida" && pwd)"
trabajo="$(mktemp -d)"
trap 'rm -rf "$trabajo"' EXIT
nombre="plataforma-central-$version-linux-x64"
raiz="$trabajo/$nombre"
mkdir -p "$raiz"

echo "== Servidor central (linux-x64, autocontenido)"
if [ -z "$servidor" ]; then
  dotnet publish "$fuente/src/backend/Anfitrion.Central/Plataforma.Anfitrion.Central.csproj" -c Release -r linux-x64 --self-contained true \
    -p:DebugType=None -p:DebugSymbols=false -o "$trabajo/publicado" --nologo -v quiet
  servidor="$trabajo/publicado"
fi
[ -f "$servidor/Plataforma.Anfitrion.Central" ] || { echo "La publicación no tiene el ejecutable Plataforma.Anfitrion.Central: $servidor" >&2; exit 1; }
mkdir -p "$raiz/servidor"; cp -a "$servidor/." "$raiz/servidor/"
chmod 755 "$raiz/servidor/Plataforma.Anfitrion.Central"

echo "== Portal"
if [ -z "$portal" ]; then
  (cd "$fuente/src/frontend" && npm ci && npm run build:portal)
  portal="$fuente/src/frontend/dist/portal/browser"
fi
[ -f "$portal/index.html" ] || { echo "El portal no tiene index.html: $portal" >&2; exit 1; }
mkdir -p "$raiz/portal"; cp -a "$portal/." "$raiz/portal/"

echo "== Migraciones y guiones"
cp -a "$fuente/database/migrations" "$raiz/migraciones"
echo "$version" > "$raiz/VERSION"
cp "$instalador/comun/descargas.txt" "$raiz/descargas.txt"
# Todo lo de instalador/central salvo este guion, con sus subcarpetas.
while IFS= read -r -d '' f; do
  rel="${f#"$aqui"/}"
  [ "$rel" != "empaquetar-central.sh" ] || continue
  mkdir -p "$raiz/$(dirname "$rel")"; cp -p "$f" "$raiz/$rel"
done < <(find "$aqui" -type f ! -name '.DS_Store' -print0)
# Las bibliotecas comunes van sin editar; si el central trajera una con el mismo nombre habría dos versiones y se cancela.
mkdir -p "$raiz/lib"
for b in comun.sh cifrado.sh; do
  [ ! -e "$raiz/lib/$b" ] || { echo "instalador/central/lib/$b choca con la biblioteca común linux/lib/$b" >&2; exit 1; }
  cp -p "$instalador/linux/lib/$b" "$raiz/lib/$b"
done
find "$raiz" -type f -name '*.sh' -exec chmod 755 {} +

echo "== Análisis de secretos (SPEC-INS-002 §6)"
hallazgos=0
# Enlaces simbólicos: find -type f no los ve y cp -a y tar los conservan, así que uno podría apuntar a una llave. Se rechaza todo enlace.
enlaces="$(find "$raiz" -type l -print)"
if [ -n "$enlaces" ]; then
  echo "secreto: el paquete no admite enlaces simbólicos (podrían apuntar a una llave); enlaces:" >&2
  printf '%s\n' "$enlaces" | sed "s|^$trabajo/||" >&2
  hallazgos=1
fi
# Por nombre: certificados, llaves, entornos y configuración por ambiente. Los .pfx/.p12 binarios con otro nombre no se detectan (límite declarado).
nombres="$(find "$raiz" -type f \( -iname '*.pem' -o -iname '*.key' -o -iname '*.pfx' -o -iname '*.p12' -o -iname '*.cer' -o -iname '*.env' -o -iname '.env' -o -iname 'appsettings.*.json' \) -print)"
if [ -n "$nombres" ]; then
  echo "secreto: el paquete llevaría archivos de secretos por su nombre:" >&2
  printf '%s\n' "$nombres" | sed "s|^$trabajo/||" >&2
  hallazgos=1
fi
# Por contenido (texto; los binarios no se leen). Solo lib/comun.sh y lib/cifrado.sh, copias sin editar de linux/lib, están exentos: nombran esas
# variables para escribir la unidad de systemd y rechazar llaves pegadas. grep: 0 hallazgo, 1 limpio, 2 o más error de lectura (se cancela).
contenido=""
while IFS= read -r -d '' f; do
  rc=0; grep -Iq -e 'PRIVATE KEY' -e 'Plataforma__Fiscal__CfdiExpress__' -e 'Plataforma__Secretos__ArchivoDeLlave' "$f" 2> /dev/null || rc=$?
  case "$rc" in
    0) contenido="$contenido$f"$'\n';;
    1) ;;
    *) echo "No se pudo leer $f para buscar secretos (grep rc=$rc)" >&2; exit 1;;
  esac
done < <(find "$raiz" -type f ! -path "$raiz/lib/comun.sh" ! -path "$raiz/lib/cifrado.sh" -print0)
if [ -n "$contenido" ]; then
  echo "secreto: archivos con una llave privada o con variables de secretos (DEC-276):" >&2
  printf '%s' "$contenido" | sed "s|^$trabajo/||" >&2
  hallazgos=1
fi
if [ "$hallazgos" = 1 ]; then
  echo "Se cancela el empaquetado: no se deja ningún paquete en $salida." >&2
  exit 1
fi

echo "== Huella y paquete"
"$instalador/comun/huella.sh" "$raiz" --escribir > /dev/null
paquete="$salida/$nombre.tar.gz"
# IT-731 (B4): dueño 0/0 numérico, sin nombres ni ids de quien arma el paquete. GNU tar (Linux) usa --owner/--group; bsdtar (macOS) usa --uid/--gid.
if grep -q 'GNU tar' <<< "$(tar --version 2> /dev/null || true)"; then propiedad=(--owner=0 --group=0 --numeric-owner); else propiedad=(--uid 0 --gid 0 --numeric-owner); fi
COPYFILE_DISABLE=1 tar "${propiedad[@]}" -C "$trabajo" -czf "$trabajo/$nombre.tar.gz" "$nombre"
(cd "$trabajo" && sha256sum "$nombre.tar.gz" > "$nombre.tar.gz.sha256")
mv "$trabajo/$nombre.tar.gz" "$paquete"; mv "$trabajo/$nombre.tar.gz.sha256" "$paquete.sha256"
echo "Paquete: $paquete"
