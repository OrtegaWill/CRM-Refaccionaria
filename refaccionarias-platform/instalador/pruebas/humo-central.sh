#!/usr/bin/env bash
# IT-1138 (SPEC-INS-002 CA-1 y CA-3; DEC-289 D2): prueba de humo del central DESPUÉS de instalar. Solo lee: no cambia nada del equipo.
# Escribe una línea PASA, FALLA o AVISO por comprobación; sale 0 si nada falla y 1 si algo falla. No imprime contraseñas ni el contenido de secretos/:
# de configuracion/parametros-instalacion.env solo lee las claves SERVICIO, PUERTO_INTERNO, MYSQL_PUERTO y RESPALDO_DESTINO.
# Uso: humo-central.sh --dominio D [--carpeta /opt/plataforma-central] [--nombre-servicio plataforma-central] [--cacert archivo]
set -uo pipefail
CARPETA=/opt/plataforma-central; SERVICIO=""; DOMINIO=""; CACERT=""
uso() { echo "$*" >&2; echo "Uso: humo-central.sh --dominio D [--carpeta C] [--nombre-servicio S] [--cacert archivo]" >&2; exit 2; }
while [ $# -gt 0 ]; do
  case "$1" in
    --carpeta) CARPETA="${2:-}"; shift 2;; --nombre-servicio) SERVICIO="${2:-}"; shift 2;;
    --dominio) DOMINIO="${2:-}"; shift 2;; --cacert) CACERT="${2:-}"; shift 2;;
    *) uso "Opción desconocida: $1";;
  esac
done
[ -n "$DOMINIO" ] || uso "Falta --dominio"
PARAMETROS="$CARPETA/configuracion/parametros-instalacion.env"
[ -f "$PARAMETROS" ] || uso "No hay instalación del central en $CARPETA (falta configuracion/parametros-instalacion.env)"
leer() { grep -m1 "^$1=" "$PARAMETROS" 2> /dev/null | cut -d= -f2- || true; }  # solo las claves pedidas
[ -n "$SERVICIO" ] || SERVICIO="$(leer SERVICIO)"; [ -n "$SERVICIO" ] || SERVICIO=plataforma-central
PUERTO_INTERNO="$(leer PUERTO_INTERNO)"; PUERTO_INTERNO="${PUERTO_INTERNO:-5080}"
MYSQL_PUERTO="$(leer MYSQL_PUERTO)"; MYSQL_PUERTO="${MYSQL_PUERTO:-3306}"
RESPALDO_DESTINO="$(leer RESPALDO_DESTINO)"

FALLAS=0
pasa() { echo "PASA   $*"; }
aviso() { echo "AVISO  $*"; }
falla() { echo "FALLA  $*"; FALLAS=$((FALLAS + 1)); }
T="$(mktemp -d)"; trap 'rm -rf "$T"' EXIT

# 1 y 2. Unidades: activas y habilitadas; temporizadores.
for u in "$SERVICIO.service" "$SERVICIO-mysql.service" "$SERVICIO-caddy.service"; do
  if systemctl is-active --quiet "$u" 2> /dev/null && systemctl is-enabled --quiet "$u" 2> /dev/null; then pasa "unidad $u activa y habilitada"; else falla "unidad $u no está activa y habilitada"; fi
done
if systemctl is-enabled --quiet "$SERVICIO-alerta-certificado.timer" 2> /dev/null; then pasa "temporizador $SERVICIO-alerta-certificado.timer habilitado"; else falla "temporizador $SERVICIO-alerta-certificado.timer no está habilitado"; fi
if [ -n "$RESPALDO_DESTINO" ]; then
  if systemctl is-enabled --quiet "$SERVICIO-respaldo.timer" 2> /dev/null; then pasa "temporizador $SERVICIO-respaldo.timer habilitado"; else falla "temporizador $SERVICIO-respaldo.timer no está habilitado (la instalación tiene destino de respaldo)"; fi
else
  aviso "sin respaldo programado: la instalación no tiene destino de respaldo"
fi

# 3. Salud, portal y ruta inexistente (CA-1), por el nombre de la instalación y sin salir a internet.
pide() {  # ruta -> código en $codigo y cuerpo en $T/cuerpo
  local opciones=(-sS --max-time 20 --resolve "$DOMINIO:443:127.0.0.1")
  [ -z "$CACERT" ] || opciones+=(--cacert "$CACERT")
  codigo="$(curl "${opciones[@]}" -o "$T/cuerpo" -w '%{http_code}' "https://$DOMINIO$1" 2> /dev/null || true)"; codigo="${codigo:-000}"
}
pide /api/v1/salud
if [ "$codigo" = 200 ] && grep -q '"modo":"central"' "$T/cuerpo" 2> /dev/null; then pasa "GET /api/v1/salud responde 200 con modo central"
else falla "GET /api/v1/salud no responde 200 con \"modo\":\"central\" (código $codigo; modo distinto o sin servicio)"; fi
pide /
if [ "$codigo" = 200 ] && grep -qi '<html' "$T/cuerpo" 2> /dev/null; then pasa "GET / entrega el portal (HTML)"; else falla "GET / no entrega el portal (código $codigo)"; fi
pide /api/x
if [ "$codigo" = 404 ]; then pasa "GET /api/x responde 404"; else falla "GET /api/x debía responder 404 y respondió $codigo"; fi

# 4. Puertos (CA-3): MySQL y Kestrel solo en el equipo; Caddy en 80 y 443.
ESCUCHA="$(ss -ltnH 2> /dev/null || true)"
solo_local() {  # puerto nombre
  local dirs
  dirs="$(printf '%s\n' "$ESCUCHA" | awk '{print $4}' | grep -E ":$1\$" || true)"
  if [ -z "$dirs" ]; then falla "puerto $1 ($2) no está escuchando"; return; fi
  if [ -n "$(printf '%s\n' "$dirs" | grep -vE '^(127\.0\.0\.1|\[::1\]):' || true)" ]; then falla "puerto $1 ($2) escucha fuera de 127.0.0.1: $(printf '%s' "$dirs" | tr '\n' ' ')"; else pasa "puerto $1 ($2) escucha solo en el equipo"; fi
}
solo_local "$MYSQL_PUERTO" MySQL
solo_local "$PUERTO_INTERNO" Kestrel
for p in 80 443; do
  if [ "$(printf '%s\n' "$ESCUCHA" | awk '{print $4}' | grep -cE ":$p\$" || true)" -gt 0 ]; then pasa "puerto $p (Caddy) escuchando"; else falla "puerto $p (Caddy) no está escuchando"; fi
done

# 5. Certificado que sirve Caddy: vencido FALLA; con 14 días o menos, AVISO (el umbral de alerta-certificado.sh).
VENCE="$(timeout 30 openssl s_client -connect 127.0.0.1:443 -servername "$DOMINIO" < /dev/null 2> /dev/null | openssl x509 -noout -enddate 2> /dev/null | cut -d= -f2- || true)"
FIN="$(LC_ALL=C date -u -d "$VENCE" +%s 2> /dev/null || true)"
if [ -z "$FIN" ]; then falla "no se pudo leer el certificado que sirve Caddy para $DOMINIO"
else
  dias=$(( (FIN - $(date -u +%s)) / 86400 ))
  if [ "$FIN" -le "$(date -u +%s)" ]; then falla "certificado de $DOMINIO vencido el $VENCE"
  elif [ "$dias" -le 14 ]; then aviso "certificado de $DOMINIO vence en $dias días (14 o menos): renuévelo"
  else pasa "certificado de $DOMINIO vigente ($dias días)"; fi
fi

if [ "$FALLAS" -gt 0 ]; then echo "El central NO pasa el humo: $FALLAS falla(s)." >&2; exit 1; fi
echo "El central pasa el humo."
