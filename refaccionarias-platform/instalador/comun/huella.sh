#!/usr/bin/env bash
# Huella del contenido de una carpeta de paquete (SPEC-INS-001): SHA-256 de la lista ordenada "suma  ruta" de todos los archivos,
# salvo HUELLA y MANIFIESTO.sha256. Dos paquetes con la misma huella son el mismo paquete. Uso: huella.sh <carpeta> [--escribir]
set -euo pipefail
carpeta="${1:?Uso: huella.sh <carpeta> [--escribir]}"
cd "$carpeta"
# En Git Bash (Windows) sha256sum escribe «suma *./ruta» (marca de modo binario); windows/lib/comun.ps1 (Huella-Carpeta) y Linux usan
# dos espacios. Se normaliza la marca y se sigue leyendo en binario: la suma es la de los bytes del archivo (IT-1048).
lista="$(find . -type f ! -name HUELLA ! -name MANIFIESTO.sha256 -print0 | LC_ALL=C sort -z | xargs -0 sha256sum | sed 's/^\([0-9a-f]\{64\}\) \*/\1  /')"
huella="$(printf '%s\n' "$lista" | sha256sum | cut -d' ' -f1)"
if [ "${2:-}" = "--escribir" ]; then
  printf '%s\n' "$lista" > MANIFIESTO.sha256
  printf '%s\n' "$huella" > HUELLA
fi
printf '%s\n' "$huella"
