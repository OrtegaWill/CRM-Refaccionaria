#!/usr/bin/env bash
# IT-1082: descarga una imagen de Docker antes de las pruebas, con reintentos.
# Uso: descargar-imagen.sh <imagen>   (INTENTOS=5 y ESPERA=10 segundos, creciente, por omisión).
set -euo pipefail

imagen="${1:?uso: descargar-imagen.sh <imagen>}"
intentos="${INTENTOS:-5}"
espera="${ESPERA:-10}"

for ((i = 1; i <= intentos; i++)); do
  if docker pull "$imagen"; then
    exit 0
  fi
  echo "::warning::docker pull $imagen falló (intento $i de $intentos)"
  if ((i < intentos)); then
    sleep $((espera * i))
  fi
done

echo "::error::No se pudo descargar $imagen tras $intentos intentos"
exit 1
