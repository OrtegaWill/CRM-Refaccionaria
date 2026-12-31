#!/usr/bin/env bash
# Renovación del certificado del central en red local (IT-1266; enmienda de SPEC-INS-002 §4.1, CA-19). La corre el temporizador diario como root
# (Persistent=true): con menos de 30 días de vigencia emite otro de 90 con la MISMA autoridad, lo comprueba contra ella, cambia los dos archivos y
# reinicia Caddy (corte de segundos; las sucursales reintentan solas). Si algo falla sale con 1 (la unidad queda fallida) y el certificado vigente queda
# como estaba. En una instalación pública (--red publico) no hace nada. Lo mismo corre a mano: sudo <carpeta>/renovar-certificado-central.sh
set -euo pipefail
CARPETA="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
umask 077
PARAMETROS="$CARPETA/configuracion/parametros-instalacion.env"
guardado() { sed -n "s/^$1=//p" "$PARAMETROS" 2> /dev/null | head -1; }
ALERTAS="$CARPETA/registro/alertas.log"
registrar() { printf '%s %s\n' "$(date -u +%Y-%m-%dT%H:%M:%SZ)" "$*"; }
info() { registrar "$*"; }
die() { registrar "ERROR renovación del certificado: $*" >&2; printf '%s ALERTA renovación del certificado: %s\n' "$(date -u +%Y-%m-%dT%H:%M:%SZ)" "$*" >> "$ALERTAS" 2> /dev/null || true; exit 1; }
aviso() { registrar "AVISO $*" >&2; }

[ "$(id -u)" -eq 0 ] || die "hacen falta permisos de administrador (root)."
[ "$(guardado ROL)" = central ] || die "esta carpeta no es la de un central (ROL=central)."
if [ "$(guardado RED)" != local ]; then info "El central no está en red local (RED=$(guardado RED)): no hay certificado propio que renovar."; exit 0; fi
SERVICIO="$(guardado SERVICIO)"; DOMINIO="$(guardado DOMINIO)"; IP_CENTRAL="$(guardado IP)"
[[ "$SERVICIO" =~ ^[a-z][a-z0-9-]{1,24}$ ]] || die "no se pudo leer el nombre del servicio de $PARAMETROS."
[[ "$DOMINIO" =~ ^[A-Za-z0-9]([A-Za-z0-9.-]*[A-Za-z0-9])?$ ]] || die "no se pudo leer el dominio de $PARAMETROS."
PKI="$CARPETA/pki"; SEC="$CARPETA/secretos"; UNIDAD_CADDY="$SERVICIO-caddy.service"; USUARIO_CADDY="$SERVICIO-caddy"
# shellcheck source=lib/autoridad-central.sh
. "$CARPETA/lib/autoridad-central.sh"
aut_rutas
[ -s "$AUT_CERT" ] && [ -s "$AUT_LLAVE" ] || die "falta la autoridad del central o su llave ($AUT_LLAVE): restáurela del respaldo; no se cambió nada."

if certificado_vigente; then info "El certificado del central tiene más de $CERT_RENOVAR_ANTES_DIAS días de vigencia: no hace falta renovarlo."; exit 0; fi
info "Renovando el certificado del central (menos de $CERT_RENOVAR_ANTES_DIAS días de vigencia, o no coincide con su autoridad, nombre o IP)."
certificado_emitir || die "no se pudo emitir el certificado nuevo; el vigente queda como estaba."
systemctl restart "$UNIDAD_CADDY" || die "el certificado nuevo quedó instalado pero Caddy no reinició: revise 'journalctl -u $UNIDAD_CADDY'."
SERVIDO=""
for _ in $(seq 1 30); do
  SERVIDO="$(timeout 10 openssl s_client -connect 127.0.0.1:443 -servername "$DOMINIO" < /dev/null 2> /dev/null | openssl x509 -noout -fingerprint -sha256 2> /dev/null | cut -d= -f2 || true)"
  [ -z "$SERVIDO" ] || break; sleep 1
done
[ -n "$SERVIDO" ] && [ "$SERVIDO" = "$(openssl x509 -in "$PKI/central.crt" -noout -fingerprint -sha256 | cut -d= -f2)" ] \
  || die "Caddy no sirve el certificado nuevo tras reiniciar: revise 'journalctl -u $UNIDAD_CADDY'."
info "Certificado del central renovado: vence el $(date -u -d "$(openssl x509 -in "$PKI/central.crt" -noout -enddate | cut -d= -f2)" +%F)."
exit 0
