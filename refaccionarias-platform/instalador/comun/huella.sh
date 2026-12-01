#!/usr/bin/env bash
# Huella del contenido de una carpeta de paquete (SPEC-INS-001): SHA-256 de la lista ordenada "suma  ruta" de todos los archivos,
# salvo HUELLA y MANIFIESTO.sha256. Dos paquetes con la misma huella son el mismo paquete. Uso: huella.sh <carpeta> [--escribir]
set -euo pipefail
carpeta="${1:?Uso: huella.sh <carpeta> [--escribir]}"
cd "$carpeta"
lista="$(find . -type f ! -name HUELLA ! -name MANIFIESTO.sha256 -print0 | LC_ALL=C sort -z | xargs -0 sha256sum)"
huella="$(printf '%s\n' "$lista" | sha256sum | cut -d' ' -f1)"
if [ "${2:-}" = "--escribir" ]; then
  printf '%s\n' "$lista" > MANIFIESTO.sha256
  printf '%s\n' "$huella" > HUELLA
fi
printf '%s\n' "$huella"
