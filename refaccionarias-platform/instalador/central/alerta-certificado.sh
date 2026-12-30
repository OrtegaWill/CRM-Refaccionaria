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

# IT-1266 (enmienda §4.1): en red local la alerta también mira la AUTORIDAD propia: a 180 días o menos hay que rotarla y visitar cada sucursal. No cambia la de 14
# días del certificado; el aviso de la autoridad no corta la revisión del certificado (ambos quedan en alertas.log) y la unidad queda fallida.
AUT_ALERTADA=0
if [ "$(sed -n 's/^RED=//p' "$PARAMETROS" 2> /dev/null | head -1)" = local ] && [ -s "$CARPETA/pki/autoridad-central.crt" ]; then
  if ! openssl x509 -in "$CARPETA/pki/autoridad-central.crt" -noout -checkend 15552000 > /dev/null 2>&1; then   # 180 días
    AUT_FECHA="$(date -u -d "$(openssl x509 -in "$CARPETA/pki/autoridad-central.crt" -noout -enddate | cut -d= -f2)" +%F 2> /dev/null || echo desconocida)"
    linea="$(date -u +%Y-%m-%dT%H:%M:%SZ) ALERTA la autoridad del central vence el $AUT_FECHA (180 días o menos). Rótela: --preparar-autoridad, agréguela en cada sucursal con confiar-central y luego --activar-autoridad."
    printf '%s\n' "$linea" >&2; printf '%s\n' "$linea" >> "$ALERTAS" 2> /dev/null || true; AUT_ALERTADA=1
  fi
fi

[[ "$DOMINIO" =~ ^[A-Za-z0-9]([A-Za-z0-9.-]*[A-Za-z0-9])?$ ]] || alerta "no se pudo leer el dominio de la instalación en $PARAMETROS."
CERT="$(timeout 30 openssl s_client -connect 127.0.0.1:443 -servername "$DOMINIO" < /dev/null 2> /dev/null | openssl x509 2> /dev/null || true)"
[ -n "$CERT" ] || alerta "no se pudo leer el certificado que sirve el central para $DOMINIO (¿Caddy está detenido?)."
VENCE="$(printf '%s\n' "$CERT" | openssl x509 -noout -enddate 2> /dev/null | cut -d= -f2 || true)"
FECHA="$(date -u -d "$VENCE" +%F 2> /dev/null || printf '%s' "${VENCE:-desconocida}")"
if ! printf '%s\n' "$CERT" | openssl x509 -noout -checkend "$UMBRAL" > /dev/null 2>&1; then
  alerta "el certificado de $DOMINIO vence el $FECHA (14 días o menos). Renuévelo (ver LEEME)."
fi
exit "$AUT_ALERTADA"
