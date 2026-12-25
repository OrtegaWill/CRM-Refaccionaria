#!/usr/bin/env bash
# Fase 0: órdenes al servidor de prueba desde Linux o Mac. Se corre EN LA COMPUTADORA DEL SERVIDOR (solo 127.0.0.1).
#   ./servidor-admin.sh estado
#   ./servidor-admin.sh movil ios|android     # .p12 de prueba del teléfono; contraseña en pantalla, no se guarda
#   ./servidor-admin.sh revocar <huella>
#   ./servidor-admin.sh reactivar [huella]
#   ./servidor-admin.sh renovar
set -euo pipefail
B="http://127.0.0.1:${PUERTO_HTTP:-8080}/api/admin"
case "${1:-}" in
  estado)    curl -fsS "$B/estado"; echo ;;
  revocar)   curl -fsS -X POST "$B/revocar?huella=${2:?falta la huella}"; echo ;;
  reactivar) curl -fsS -X POST "$B/reactivar?huella=${2:-todas}"; echo ;;
  renovar)   curl -fsS -X POST "$B/renovar"; echo ;;
  movil)
    r=$(curl -fsS -X POST "$B/movil?plataforma=${2:?ios o android}")
    echo; echo "Certificado de prueba creado EN MEMORIA del servidor. Ábrelo en el teléfono antes de 5 minutos (una sola vez):"
    printf '%s' "$r" | python3 -c 'import json,sys; j=json.load(sys.stdin); [print("   "+d) for d in j["direcciones"]]; print(); print("CONTRASEÑA (no se guarda):  "+j["contrasena"]); print("Primeros 8 de la huella: "+j["huella"][:8])'
    ;;
  *) sed -n '2,7p' "$0"; exit 2 ;;
esac
