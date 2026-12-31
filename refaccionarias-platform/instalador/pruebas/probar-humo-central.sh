#!/usr/bin/env bash
# IT-1138: prueba de humo-central.sh con systemctl, ss, curl y openssl simulados en PATH (patrón de probar-cortafuegos-linux.sh). No toca servicios ni red del equipo.
# Casos: instalación sana, unidad caída, MySQL y Kestrel fuera de 127.0.0.1, salud con otro modo, /api/x con 200, certificado vencido y a 10 días, sin respaldo, y que ningún secreto salga en la salida.
# IT-1260: con MYSQL_MODO=existente no se exige la unidad -mysql; el puerto se mira si MySQL es de este equipo y da AVISO si es de otro.
# Uso: probar-humo-central.sh [humo-central.sh]
set -euo pipefail
HUMO="${1:-$(cd "$(dirname "$(readlink -f "$0")")" && pwd)/humo-central.sh}"
[ -f "$HUMO" ] || { echo "FALLA  no existe $HUMO" >&2; exit 1; }
T="$(mktemp -d)"; trap 'rm -rf "$T"' EXIT
pasa() { echo "PASA   $*"; }
falla() { echo "FALLA  $*" >&2; [ ! -f "$T/salida.txt" ] || cat "$T/salida.txt" >&2; exit 1; }
SERVICIO="prueba-it1138"; DOMINIO="central.prueba.invalid"
mkdir -p "$T/bin"
cat > "$T/bin/systemctl" <<'SIM'
#!/usr/bin/env bash
# systemctl is-active|is-enabled [--quiet] unidad: falla (3) si la unidad figura en $SIM/caidas.
unidad="${*: -1}"
grep -qxF "$unidad" "$SIM/caidas" 2> /dev/null && exit 3
exit 0
SIM
cat > "$T/bin/ss" <<'SIM'
#!/usr/bin/env bash
cat "$SIM/ss"
SIM
cat > "$T/bin/curl" <<'SIM'
#!/usr/bin/env bash
# Simula el central: -o archivo, -w '%{http_code}' y la URL como último argumento. Anota los argumentos (IT-1267: con qué autoridad se valida).
printf '%s\n' "$*" >> "$SIM/curl.args"
salida=""; url="${*: -1}"
while [ $# -gt 1 ]; do case "$1" in -o) salida="$2"; shift;; esac; shift; done
case "$url" in
  */api/v1/salud) codigo=200; cuerpo="{\"estado\":\"ok\",\"modo\":\"$(cat "$SIM/modo")\"}";;
  */api/x) codigo="$(cat "$SIM/codigo_x")"; cuerpo="{}";;
  *) codigo=200; cuerpo="<!doctype html><html><title>Portal</title></html>";;
esac
[ -z "$salida" ] || printf '%s' "$cuerpo" > "$salida"
printf '%s' "$codigo"
SIM
cat > "$T/bin/openssl" <<'SIM'
#!/usr/bin/env bash
case "$1" in
  s_client) echo "CERTIFICADO-SIMULADO";;
  x509) echo "notAfter=$(LC_ALL=C date -u -d "$(cat "$SIM/dias") days" '+%b %e %H:%M:%S %Y GMT')";;
esac
SIM
chmod 755 "$T"/bin/*
export PATH="$T/bin:$PATH"
[ "$(command -v systemctl)" = "$T/bin/systemctl" ] && [ "$(command -v curl)" = "$T/bin/curl" ] || falla "los simulados no quedaron primero en PATH"

SECRETO="clave-falsa-$(date +%s%N)-$$"
nuevo() {  # instalación sana simulada, con respaldo
  export SIM="$T/caso"; rm -rf "$SIM"; mkdir -p "$SIM/plataforma/configuracion" "$SIM/plataforma/secretos"
  printf 'ROL=central\nSERVICIO=%s\nDOMINIO=%s\nPUERTO_INTERNO=5080\nMYSQL_PUERTO=3306\nRESPALDO_DESTINO=/mnt/respaldos\nCLAVE_FALSA=%s\n' "$SERVICIO" "$DOMINIO" "$SECRETO" > "$SIM/plataforma/configuracion/parametros-instalacion.env"
  printf '%s\n' "$SECRETO" > "$SIM/plataforma/secretos/clave-mysql"
  : > "$SIM/caidas"; echo central > "$SIM/modo"; echo 404 > "$SIM/codigo_x"; echo 60 > "$SIM/dias"
  printf 'LISTEN 0 4096 127.0.0.1:5080 0.0.0.0:*\nLISTEN 0 151 127.0.0.1:3306 0.0.0.0:*\nLISTEN 0 4096 *:80 *:*\nLISTEN 0 4096 *:443 *:*\n' > "$SIM/ss"
}
corre() { bash "$HUMO" --carpeta "$SIM/plataforma" --nombre-servicio "$SERVICIO" --dominio "$DOMINIO" > "$T/salida.txt" 2>&1; }
debe_fallar() {  # texto que debe aparecer en una línea FALLA
  if corre; then falla "$1: debía salir distinto de 0"; fi
  [ "$(grep -E '^FALLA' "$T/salida.txt" | grep -cF -- "$2" || true)" -gt 0 ] || falla "$1: no hay una línea FALLA que nombre «$2»"
}

nuevo; corre || falla "AC-1138-1: la instalación sana debía salir 0"
! grep -q '^FALLA' "$T/salida.txt" || falla "AC-1138-1: hay FALLA en una instalación sana"
[ "$(grep -c '^PASA' "$T/salida.txt")" -ge 8 ] || falla "AC-1138-1: se esperaban al menos 8 PASA"
pasa "instalación sana: todo PASA y sale 0"

# IT-1260: MySQL existente. Van antes de los casos de unidad y puertos para que cada mutación muera en su criterio.
existente() {  # anfitrión (vacío: sin la clave) -> instalación sana con MySQL existente y por tanto sin la unidad -mysql
  nuevo; echo "$SERVICIO-mysql.service" > "$SIM/caidas"
  echo 'MYSQL_MODO=existente' >> "$SIM/plataforma/configuracion/parametros-instalacion.env"
  [ -z "$1" ] || echo "MYSQL_ANFITRION=$1" >> "$SIM/plataforma/configuracion/parametros-instalacion.env"
}
sin_falla_de_unidad() {  # ninguna línea FALLA nombra la unidad de MySQL
  [ "$(grep -E '^FALLA' "$T/salida.txt" | grep -cF -- '-mysql.service' || true)" -eq 0 ] || falla "$1: hay una FALLA de la unidad -mysql"
}
AVISO_REMOTO='AVISO  MySQL está en otro equipo: no se comprueba su puerto'

for anfitrion in 127.0.0.1 localhost ::1; do
  existente "$anfitrion"; [ "$anfitrion" != ::1 ] || sed -i 's/127.0.0.1:3306/[::1]:3306/' "$SIM/ss"
  corre || falla "AC-1260-1 ($anfitrion): debía salir 0"
  ! grep -q '^FALLA' "$T/salida.txt" || falla "AC-1260-1 ($anfitrion): hay FALLA"
done
pasa "AC-1260-1: MySQL existente en este equipo, sin unidad -mysql: sale 0"

for anfitrion in 127.0.0.1 localhost ::1 ""; do
  existente "$anfitrion"; sed -i 's/127.0.0.1:3306/0.0.0.0:3306/' "$SIM/ss"
  debe_fallar "AC-1260-2 expuesto ($anfitrion)" "puerto 3306"; sin_falla_de_unidad "AC-1260-2 expuesto ($anfitrion)"
  existente "$anfitrion"; sed -i '/:3306/d' "$SIM/ss"
  debe_fallar "AC-1260-2 sin escuchar ($anfitrion)" "puerto 3306"; sin_falla_de_unidad "AC-1260-2 sin escuchar ($anfitrion)"
done
pasa "AC-1260-2: MySQL existente local expuesto o sin escuchar: FALLA del puerto y no de la unidad"

existente db.prueba.invalid; sed -i '/:3306/d' "$SIM/ss"
corre || falla "AC-1260-3: debía salir 0"
! grep -q '^FALLA' "$T/salida.txt" || falla "AC-1260-3: hay FALLA con MySQL en otro equipo"
grep -qxF "$AVISO_REMOTO" "$T/salida.txt" || falla "AC-1260-3: falta «$AVISO_REMOTO»"
pasa "AC-1260-3: MySQL en otro equipo: AVISO y sale 0"

for modo in instalar ""; do
  nuevo; echo "$SERVICIO-mysql.service" > "$SIM/caidas"
  [ -z "$modo" ] || echo "MYSQL_MODO=$modo" >> "$SIM/plataforma/configuracion/parametros-instalacion.env"
  debe_fallar "AC-1260-4 (modo ${modo:-sin clave})" "$SERVICIO-mysql.service"
done
pasa "AC-1260-4: con MySQL instalado por el guion (o sin la clave), la unidad caída es FALLA"

for unidad in "$SERVICIO.service" "$SERVICIO-caddy.service"; do
  existente 127.0.0.1; echo "$unidad" >> "$SIM/caidas"; debe_fallar "AC-1260-5 $unidad" "$unidad"
done
existente 127.0.0.1; sed -i 's/127.0.0.1:5080/0.0.0.0:5080/' "$SIM/ss"; debe_fallar "AC-1260-5 Kestrel" "puerto 5080"
pasa "AC-1260-5: con MySQL existente, el resto de las comprobaciones sigue fallando"

nuevo; echo "$SERVICIO-mysql.service" > "$SIM/caidas"; debe_fallar "unidad caída" "$SERVICIO-mysql.service"; pasa "unidad de MySQL caída: FALLA nombrándola"

nuevo; sed -i 's/127.0.0.1:3306/0.0.0.0:3306/' "$SIM/ss"; debe_fallar "AC-1138-2 MySQL" "3306"; pasa "AC-1138-2: MySQL en 0.0.0.0 FALLA nombrando el puerto"
nuevo; sed -i 's/127.0.0.1:5080/*:5080/' "$SIM/ss"; debe_fallar "AC-1138-2 Kestrel" "5080"; pasa "AC-1138-2: Kestrel fuera de 127.0.0.1 FALLA nombrando el puerto"
nuevo; sed -i '/:3306/d' "$SIM/ss"; debe_fallar "MySQL sin escuchar" "3306"; pasa "MySQL sin escuchar: FALLA"
nuevo; sed -i '/:443 /d' "$SIM/ss"; debe_fallar "Caddy sin 443" "443"; pasa "Caddy sin 443: FALLA"

nuevo; echo sucursal > "$SIM/modo"; debe_fallar "salud con otro modo" "modo"; pasa "salud con modo distinto de central: FALLA"
nuevo; echo 200 > "$SIM/codigo_x"; debe_fallar "AC-1138-3" "/api/x"; pasa "AC-1138-3: /api/x con 200 FALLA"

nuevo; echo -1 > "$SIM/dias"; debe_fallar "AC-1138-4 vencido" "vencido"; pasa "AC-1138-4: certificado vencido FALLA"
nuevo; echo 10 > "$SIM/dias"; corre || falla "AC-1138-4: a 10 días debía salir 0"
[ "$(grep -E '^AVISO' "$T/salida.txt" | grep -ci 'certificado' || true)" -gt 0 ] || falla "AC-1138-4: a 10 días debía dar AVISO del certificado"
! grep -q '^FALLA' "$T/salida.txt" || falla "AC-1138-4: a 10 días no puede haber FALLA"
pasa "AC-1138-4: certificado a 10 días da AVISO y sale 0"

nuevo; sed -i '/^RESPALDO_DESTINO/d' "$SIM/plataforma/configuracion/parametros-instalacion.env"; corre || falla "sin respaldo debía salir 0"
[ "$(grep -E '^AVISO' "$T/salida.txt" | grep -ci 'sin respaldo programado' || true)" -gt 0 ] || falla "sin respaldo: falta el AVISO «sin respaldo programado»"
pasa "sin respaldo: AVISO y sale 0"
nuevo; echo "$SERVICIO-respaldo.timer" > "$SIM/caidas"; debe_fallar "respaldo caído" "$SERVICIO-respaldo.timer"; pasa "temporizador de respaldo caído (con destino): FALLA"
nuevo; echo "$SERVICIO-alerta-certificado.timer" > "$SIM/caidas"; debe_fallar "alerta caída" "$SERVICIO-alerta-certificado.timer"; pasa "temporizador de alerta del certificado caído: FALLA"

# IT-1267 (CA-18): red local. El certificado se valida con la autoridad de la instalación y con ninguna otra; el 80 no escucha; sin la autoridad o con el 80 abierto, FALLA.
local_sano() {  # instalación sana en red local: RED=local, autoridad presente y solo el 443
  nuevo; echo 'RED=local' >> "$SIM/plataforma/configuracion/parametros-instalacion.env"
  mkdir -p "$SIM/plataforma/pki"; echo 'AUTORIDAD-SIMULADA' > "$SIM/plataforma/pki/autoridad-central.crt"
  sed -i '/:80 /d' "$SIM/ss"
}
local_sano; corre || falla "CA-18 local sano: debía salir 0"
! grep -q '^FALLA' "$T/salida.txt" || falla "CA-18 local sano: hay FALLA"
[ "$(grep -c -- "--cacert $SIM/plataforma/pki/autoridad-central.crt" "$SIM/curl.args")" -ge 3 ] || falla "CA-18: curl debía validar con la autoridad de la instalación (--cacert pki/autoridad-central.crt) en las tres peticiones"
[ "$(grep -c -- '--capath ' "$SIM/curl.args")" -ge 3 ] || falla "CA-18: curl debía usar una carpeta de autoridades vacía (--capath) y no el almacén del sistema"
pasa "CA-18: en red local, sin el 80, valida con la autoridad de la instalación (--cacert y --capath vacío) y sale 0"
local_sano; echo 'LISTEN 0 4096 *:80 *:*' >> "$SIM/ss"; debe_fallar "CA-18 con el 80" "puerto 80"; pasa "CA-18: en red local con el 80 escuchando, FALLA"
local_sano; rm "$SIM/plataforma/pki/autoridad-central.crt"; debe_fallar "CA-18 sin autoridad" "autoridad"; pasa "CA-18: en red local sin el archivo de la autoridad, FALLA"
nuevo; echo 'RED=publico' >> "$SIM/plataforma/configuracion/parametros-instalacion.env"; corre || falla "RED=publico con el 80 debía salir 0"
! grep -q -- '--capath' "$SIM/curl.args" || falla "RED=publico no debe fijar la autoridad ni el --capath"
pasa "RED=publico (y sin la clave, como arriba): el 80 se exige y se usa el almacén del sistema"

# AC-1138-5: ninguna salida (de un caso sano ni de uno que falla) trae el texto de un secreto.
nuevo; corre || true; ! grep -qF "$SECRETO" "$T/salida.txt" || falla "AC-1138-5: la salida trae un secreto (caso sano)"
nuevo; echo "$SERVICIO.service" > "$SIM/caidas"; corre || true; ! grep -qF "$SECRETO" "$T/salida.txt" || falla "AC-1138-5: la salida trae un secreto (caso con falla)"
pasa "AC-1138-5: la salida no trae secretos"
echo "El humo del central cumple AC-1138-1 a AC-1138-5 y AC-1260-1 a AC-1260-5"
