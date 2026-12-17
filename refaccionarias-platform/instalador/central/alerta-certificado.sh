#!/usr/bin/env bash
# Revisa el certificado que SIRVE Caddy y avisa si vence en 14 días o menos, o si no se puede leer (SPEC-INS-002 §2, IT-717).
# Lo corre el temporizador de la alerta (corre sin privilegios extra). Sale con 1 para que la unidad quede fallida y se vea en systemctl.
# A-3 (V1): el aviso queda solo en registro/alertas.log y en la salida de error (journal).
set -euo pipefail
CARPETA="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
umask 077
PARAMETROS="$CARPETA/configuracion/parametros-instalacion.env"
DOMINIO="$(sed -n 's/^DOMINIO=//p' "$PARAMETROS" 2> /dev/null | head -1)"
ALERTAS="$CARPETA/registro/alertas.log"
UMBRAL=1209600   # 14 días en segundos

alerta() {  # texto: una línea con fecha en alertas.log y en la salida de error
  local linea; linea="$(date -u +%Y-%m-%dT%H:%M:%SZ) ALERTA $*"
  printf '%s\n' "$linea" >&2
  printf '%s\n' "$linea" >> "$ALERTAS" 2> /dev/null || true
  exit 1
}

[[ "$DOMINIO" =~ ^[A-Za-z0-9]([A-Za-z0-9.-]*[A-Za-z0-9])?$ ]] || alerta "no se pudo leer el dominio de la instalación en $PARAMETROS."
CERT="$(timeout 30 openssl s_client -connect 127.0.0.1:443 -servername "$DOMINIO" < /dev/null 2> /dev/null | openssl x509 2> /dev/null || true)"
[ -n "$CERT" ] || alerta "no se pudo leer el certificado que sirve el central para $DOMINIO (¿Caddy está detenido?)."
VENCE="$(printf '%s\n' "$CERT" | openssl x509 -noout -enddate 2> /dev/null | cut -d= -f2 || true)"
FECHA="$(date -u -d "$VENCE" +%F 2> /dev/null || printf '%s' "${VENCE:-desconocida}")"
if ! printf '%s\n' "$CERT" | openssl x509 -noout -checkend "$UMBRAL" > /dev/null 2>&1; then
  alerta "el certificado de $DOMINIO vence el $FECHA (14 días o menos). Renuévelo (ver LEEME)."
fi
exit 0
