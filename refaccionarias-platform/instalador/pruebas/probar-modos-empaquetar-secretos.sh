#!/usr/bin/env bash
# IT-488 (M1): el detector de secretos de empaquetar-demo.sh. Solo los NOMBRES de catálogos del SAT con conteos enteros están exentos; secretos plantados en
# catalogosSat u otra ruta, o un catalogos con un valor no entero, se rechazan. Sin servidor ni Docker.
set -euo pipefail
AQUI="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"; EMP="$(dirname "$AQUI")/demo/empaquetar-demo.sh"
T="$(mktemp -d)"; trap 'rm -rf "${T:?}"' EXIT
falla() { echo "FALLA  $*" >&2; exit 1; }
mkdir -p "$T/plataforma-1.0/migraciones" "$T/prep"; echo 1.0 > "$T/plataforma-1.0/VERSION"; echo "SELECT 1;" > "$T/plataforma-1.0/migraciones/a.sql"; echo x > "$T/prep/x"
tar -C "$T" -czf "$T/plataforma-1.0-linux-x64.tar.gz" plataforma-1.0
printf 'volcado' | gzip > "$T/demo.sql.gz"
HUELLA="$(cd "$T/plataforma-1.0/migraciones" && find . -type f ! -name HUELLA ! -name MANIFIESTO.sha256 -print0 | LC_ALL=C sort -z | xargs -0 sha256sum | sha256sum | cut -d' ' -f1)"
SUMA="$(sha256sum "$T/demo.sql.gz" | cut -d' ' -f1)"
manifiesto() {  # JSON-de-catalogosSat [clave-extra=valor-extra en la raíz]
  python3 -I -c 'import json,sys; m={"huellaMigraciones":sys.argv[1],"sha256Volcado":sys.argv[2],"organizacion":{"nombre":"DEMO"},"catalogosSat":json.loads(sys.argv[3])}
extra=json.loads(sys.argv[4]); m.update(extra); json.dump(m,open(sys.argv[5],"w"))' "$HUELLA" "$SUMA" "$1" "${2:-{\}}" "$T/m.json"
}
armar() { RC=0; "$EMP" --paquete "$T/plataforma-1.0-linux-x64.tar.gz" --volcado "$T/demo.sql.gz" --manifiesto "$T/m.json" --preparador "$T/prep" --salida "$T/salida" > "$T/s.txt" 2>&1 || RC=$?; }
OK='{"filas":5,"catalogos":{"c_ClaveProdServ":5}}'
manifiesto "$OK"; armar; [ "$RC" -eq 0 ] || { cat "$T/s.txt"; falla "un manifiesto con c_ClaveProdServ y conteos enteros debía armarse (rc=$RC)"; }
rechaza() {  # descripción json-catalogosSat [extra]
  manifiesto "$2" "${3:-{\}}"; rm -rf "$T/salida"; armar
  [ "$RC" -ne 0 ] && grep -q "parece un secreto" "$T/s.txt" || { cat "$T/s.txt"; falla "debía rechazarse: $1 (rc=$RC)"; }
  [ ! -e "$T/salida/instalacion-demo-1.0-linux-x64.tar.gz" ] || falla "$1: se armó el paquete a pesar del secreto"
}
rechaza "password dentro de catalogosSat" '{"filas":5,"catalogos":{"c_ClaveProdServ":5},"password":"x"}'
rechaza "valor sk_live_ en catalogosSat.huella" '{"filas":5,"catalogos":{"c_ClaveProdServ":5},"huella":"sk_''live_abcdefghijklmnop"}'
rechaza "catalogos con un valor no entero" '{"filas":5,"catalogos":{"c_ClaveProdServ":"no-es-entero"}}'
rechaza "secreto en otra ruta" "$OK" '{"organizacion":{"nombre":"DEMO","token":"x"}}'
rechaza "valor con llave privada en otra ruta" "$OK" '{"nota":"-----BEGIN RSA ''PRIVATE KEY-----"}'
echo "PASA   el detector de secretos acepta solo los nombres de catálogos del SAT con conteos enteros y rechaza los secretos plantados"
