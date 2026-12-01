#!/usr/bin/env bash
# Arma un paquete de Linux con el servidor SIMULADO (para probar los guiones sin compilar el servidor real). Solo uso local.
# Uso: crear-paquete-simulado.sh <versión> <salida.tar.gz>
set -euo pipefail
version="${1:?versión}"; salida="${2:?salida}"
aqui="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"; instalador="$(dirname "$aqui")"; plataforma="$(dirname "$instalador")"
t="$(mktemp -d)"; trap 'rm -rf "$t"' EXIT
r="$t/plataforma-$version-linux-x64"; mkdir -p "$r/servidor" "$r/wwwroot" "$r/lib"
cp "$aqui/simulado/servidor-simulado.py" "$r/servidor/Plataforma.Anfitrion.Sucursal"; chmod 755 "$r/servidor/Plataforma.Anfitrion.Sucursal"
printf '<!doctype html><html><body><app-raiz>Plataforma simulada</app-raiz></body></html>\n' > "$r/wwwroot/index.html"
cp -a "$plataforma/database/migrations" "$r/migraciones"
echo "$version" > "$r/VERSION"
cp "$instalador/linux/instalar.sh" "$instalador/linux/desinstalar.sh" "$instalador/linux/confiar-pc.sh" "$r/"; cp "$instalador/linux/lib/comun.sh" "$r/lib/"
cp "$instalador/comun/descargas.txt" "$r/"
"$instalador/comun/huella.sh" "$r" --escribir > /dev/null
tar -C "$t" -czf "$salida" "plataforma-$version-linux-x64"
