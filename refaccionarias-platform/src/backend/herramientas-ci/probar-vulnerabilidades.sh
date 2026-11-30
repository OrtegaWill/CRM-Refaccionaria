#!/usr/bin/env bash
# Prueba del guion de vulnerabilidades con salidas simuladas (IT-007 T2). Falla si el guion no falla donde debe
# o falla donde no debe. Se corre en la integracion continua antes de usar el guion con la salida real.
set -u
aqui="$(cd "$(dirname "$0")" && pwd)"
guion="$aqui/revisar-vulnerabilidades.py"
fallos=0

esperar() { # esperar CODIGO MUESTRA
  python3 "$guion" "$aqui/muestras/$2" > /dev/null 2>&1
  local obtenido=$?
  if [ "$obtenido" -ne "$1" ]; then
    echo "FALLA: $2 devolvio $obtenido y se esperaba $1"; fallos=$((fallos + 1))
  else
    echo "ok: $2 -> $obtenido"
  fi
}

esperar 0 sin-vulnerabilidades.json
esperar 1 vulnerabilidad-directa.json
esperar 1 vulnerabilidad-transitiva.json
esperar 2 problema-de-fuente.json
esperar 2 sin-proyectos.json
esperar 2 no-es-json.txt
esperar 2 vacia.txt

# La entrada estandar tambien se acepta
if python3 "$guion" - < "$aqui/muestras/vulnerabilidad-directa.json" > /dev/null 2>&1; then
  echo "FALLA: la entrada estandar con vulnerabilidad no fallo"; fallos=$((fallos + 1))
fi

[ "$fallos" -eq 0 ] && echo "Todas las muestras se comportan como se espera." || { echo "$fallos muestra(s) mal."; exit 1; }
