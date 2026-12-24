#!/usr/bin/env bash
# Renovación diaria del certificado del servidor (DEC-314, ADR-018 decisión 9). Lo corre el temporizador de systemd cada día, como root; también a mano:
#   sudo <carpeta>/renovar-certificado.sh
# Si al certificado vigente (pki/servidor.crt) le quedan MENOS de 60 días, emite uno nuevo de 730 días con la misma autoridad local y los
# mismos nombres (pki/servidor.san), con la emisión común del instalador (lib/comun.sh). Si no, no toca nada. NO reinicia el servicio: el
# servicio web toma el archivo nuevo por su cuenta (IT-847). Solo este guion (root) lee la llave de la autoridad; el servicio web nunca.
# Cada corrida deja una línea en registro/renovar-certificado.log. Si falla, sale con código 1 y el certificado vigente queda intacto.
set -euo pipefail
CARPETA="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
# shellcheck source=lib/comun.sh
. "$CARPETA/lib/comun.sh"
[ "$(id -u)" -eq 0 ] || { echo "ERROR: use sudo." >&2; exit 1; }
umask 077
SEC="$CARPETA/secretos"; PKI="$CARPETA/pki"; CA_CRT="$PKI/autoridad-local.crt"
ARCHIVO_REGISTRO="$CARPETA/registro/renovar-certificado.log"
UMBRAL_DIAS=60
# shellcheck source=/dev/null
. "$CARPETA/configuracion/renovar-certificado.conf"   # SERVICIO (el grupo que lee el .pfx)

[ -s "$PKI/servidor.crt" ] && [ -s "$PKI/servidor.pfx" ] && [ -s "$PKI/servidor.san" ] || die "Falta el certificado del servidor o su lista de nombres en $PKI; corra el instalador."
fin="$(openssl x509 -in "$PKI/servidor.crt" -noout -enddate | cut -d= -f2)" || die "No se pudo leer el certificado del servidor."
dias=$(( ( $(date -u -d "$fin" +%s) - $(date -u +%s) ) / 86400 ))
if openssl x509 -in "$PKI/servidor.crt" -noout -checkend $((UMBRAL_DIAS * 86400)) > /dev/null; then
  registrar "renovar-certificado: quedan $dias días (umbral $UMBRAL_DIAS); no se cambió nada."
  echo "Quedan $dias días; no hace falta renovar."
  exit 0
fi
[ -s "$SEC/autoridad-local.key" ] && [ -s "$CA_CRT" ] || die "No se puede renovar: falta la llave o el certificado de la autoridad local (quedan $dias días). El certificado vigente no se tocó."
[ -s "$SEC/certificado.clave" ] || die "No se puede renovar: falta el secreto del .pfx (quedan $dias días). El certificado vigente no se tocó."
san="$(tr -d '\n' < "$PKI/servidor.san")"
cn="$(openssl x509 -in "$PKI/servidor.crt" -noout -subject -nameopt RFC2253 | sed -n 's/^subject=//; s/.*CN=\([^,]*\).*/\1/p')"
[ -n "$san" ] && [ -n "$cn" ] || die "No se pudieron leer los nombres del certificado vigente (quedan $dias días). No se tocó nada."
registrar "renovar-certificado: quedan $dias días (umbral $UMBRAL_DIAS); se emite uno nuevo para $san"
emitir_certificado_servidor_comun "$PKI" "$SEC" "$CA_CRT" "$san" "$cn" "$(cat "$SEC/certificado.clave")" "$SERVICIO" 730 \
  || die "La emisión del certificado nuevo falló (quedan $dias días). El certificado vigente no se tocó."
openssl verify -CAfile "$CA_CRT" "$PKI/servidor.crt" > /dev/null || die "El certificado nuevo no valida contra la autoridad local."
nuevo="$(date -u -d "$(openssl x509 -in "$PKI/servidor.crt" -noout -enddate | cut -d= -f2)" +%F)"
registrar "renovar-certificado: renovado; vigente hasta el $nuevo."
echo "Certificado del servidor renovado; vigente hasta el $nuevo."
