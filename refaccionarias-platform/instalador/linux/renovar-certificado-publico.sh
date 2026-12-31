#!/usr/bin/env bash
# Convierte el certificado público que el emisor (Caddy, solo por el puerto 80) dejó en su carpeta en pki/servidor.pfx, que el servidor toma sin
# reiniciar y entrega con su cadena completa (IT-1268, CA-34; SPEC-INS-001, enmienda DEC-342 §6.2). Lo corre el instalador al emitir por primera vez y
# el temporizador cada hora, como root; también a mano: sudo <carpeta>/renovar-certificado-publico.sh
# Solo adopta un certificado que (1) trae llave y es pareja del certificado, (2) vale para el dominio, (3) no ha vencido y (4) vence después del
# vigente. Si no, deja el vigente tal cual. Si al vigente le quedan menos de 14 días, sale con 1 y deja una línea en registro/alertas.log: el
# servidor no avisa por sí solo y el certificado vencido no debe servirse en silencio. Cada corrida deja una línea en registro/renovar-certificado.log.
set -euo pipefail
CARPETA="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
# shellcheck source=lib/comun.sh
. "$CARPETA/lib/comun.sh"
[ "$(id -u)" -eq 0 ] || { echo "ERROR: use sudo." >&2; exit 1; }
umask 077
SEC="$CARPETA/secretos"; PKI="$CARPETA/pki"
ARCHIVO_REGISTRO="$CARPETA/registro/renovar-certificado.log"
ALERTAS="$CARPETA/registro/alertas.log"
DIAS_DE_ALERTA=14
# shellcheck source=/dev/null
. "$CARPETA/configuracion/emisor.conf"   # SERVICIO, DOMINIO

alerta() { printf '%s ALERTA certificado público (%s): %s\n' "$(date -u +%FT%TZ)" "$DOMINIO" "$*" >> "$ALERTAS"; }
dias_de() { local fin; fin="$(openssl x509 -in "$1" -noout -enddate | cut -d= -f2)" || return 1; echo $(( ( $(date -u -d "$fin" +%s) - $(date -u +%s) ) / 86400 )); }
fin_de() { date -u -d "$(openssl x509 -in "$1" -noout -enddate | cut -d= -f2)" +%s; }
# Si algo falla: el vigente queda, y si ya está cerca del vencimiento se avisa.
falla() {
  local mensaje="$1" quedan=""
  if [ -s "$PKI/servidor.crt" ]; then quedan="$(dias_de "$PKI/servidor.crt" || true)"; fi
  registrar "renovar-certificado-publico: $mensaje (al vigente le quedan ${quedan:-?} días; no se cambió nada)."
  echo "ERROR: $mensaje" >&2
  if [ -n "$quedan" ] && [ "$quedan" -lt "$DIAS_DE_ALERTA" ]; then alerta "$mensaje; al certificado vigente le quedan $quedan días"; fi
  exit 1
}

# El certificado más reciente del dominio en la carpeta del emisor (puede haber de más de una autoridad si se cambió el emisor).
candidato=""
while IFS= read -r f; do
  [ -z "$candidato" ] || [ "$f" -nt "$candidato" ] && candidato="$f"
done < <(find "$CARPETA/emisor/datos/certificates" -type f -name "$DOMINIO.crt" 2> /dev/null)
if [ -z "$candidato" ]; then
  falla "el emisor no tiene todavía un certificado de $DOMINIO (revise: journalctl -u $SERVICIO-emisor)"
fi
llave="${candidato%.crt}.key"
[ -s "$llave" ] || falla "falta la llave del certificado emitido"
[ -s "$SEC/certificado.clave" ] || falla "falta el secreto del .pfx"

# 1) llave y certificado son pareja; 2) vale para el dominio; 3) no venció.
[ "$(openssl x509 -in "$candidato" -noout -pubkey 2> /dev/null | sha256sum)" = "$(openssl pkey -in "$llave" -pubout 2> /dev/null | sha256sum)" ] \
  || falla "la llave no es la pareja del certificado emitido"
verifica="$(openssl x509 -in "$candidato" -noout -checkhost "$DOMINIO" 2> /dev/null || true)"
grep -q 'does match' <<< "$verifica" || falla "el certificado emitido no vale para $DOMINIO"
openssl x509 -in "$candidato" -noout -checkend 0 > /dev/null 2>&1 || falla "el certificado emitido ya venció"

# 4) vence después del vigente (nunca se cambia por uno igual o más viejo).
if [ -s "$PKI/servidor.crt" ] && [ -s "$PKI/servidor.pfx" ]; then
  if [ "$(fin_de "$candidato")" -le "$(fin_de "$PKI/servidor.crt")" ]; then
    quedan="$(dias_de "$PKI/servidor.crt")"
    registrar "renovar-certificado-publico: nada nuevo (quedan $quedan días)."
    if [ "$quedan" -lt "$DIAS_DE_ALERTA" ]; then
      alerta "el emisor no ha renovado y al certificado vigente le quedan $quedan días (revise: journalctl -u $SERVICIO-emisor)"
      echo "ERROR: al certificado vigente le quedan $quedan días y el emisor no ha renovado." >&2
      exit 1
    fi
    exit 0
  fi
fi

# La hoja y sus intermedios (lo que trae el archivo del emisor) más la llave, en un PFX nuevo; se verifica abriéndolo antes de cambiarlo.
( trap 'rm -f "$PKI/.publico.pfx" "$PKI/.publico.clave"' EXIT
  printf '%s' "$(cat "$SEC/certificado.clave")" > "$PKI/.publico.clave"
  openssl pkcs12 -export -inkey "$llave" -in "$candidato" -out "$PKI/.publico.pfx" -passout "file:$PKI/.publico.clave" 2> /dev/null || exit 1
  contenido="$(openssl pkcs12 -in "$PKI/.publico.pfx" -passin "file:$PKI/.publico.clave" -nokeys 2> /dev/null || true)"
  grep -q 'BEGIN CERTIFICATE' <<< "$contenido" || exit 1
  chown root:"$SERVICIO" "$PKI/.publico.pfx"; chmod 640 "$PKI/.publico.pfx"
  cp "$candidato" "$PKI/.servidor.crt.nuevo"; chmod 644 "$PKI/.servidor.crt.nuevo"
  mv -f "$PKI/.publico.pfx" "$PKI/servidor.pfx"      # primero el PFX, que es lo que el servidor vigila
  mv -f "$PKI/.servidor.crt.nuevo" "$PKI/servidor.crt"
) || falla "no se pudo armar el servidor.pfx con el certificado emitido"
registrar "renovar-certificado-publico: adoptado el certificado de $DOMINIO; vence el $(date -u -d "$(openssl x509 -in "$PKI/servidor.crt" -noout -enddate | cut -d= -f2)" +%F)."
echo "Certificado público de $DOMINIO adoptado; vigente hasta el $(date -u -d "$(openssl x509 -in "$PKI/servidor.crt" -noout -enddate | cut -d= -f2)" +%F)."
