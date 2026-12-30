#!/usr/bin/env bash
# IT-1264 (enmienda de SPEC-INS-002, DEC-342; CA-13, CA-14, CA-18, CA-22, CA-24 y los casos de falla de §8.5): el central en red local (--red local) con su
# autoridad propia y su certificado, sin ACME y sin puerto 80. Instala el central de verdad con el paquete que arma el empaquetador.
# Cambia el sistema (usuarios, unidades de systemd, MySQL, Caddy, /etc/hosts): corre SOLO en una máquina desechable, la VM del runner.
# Uso (como administrador): probar-central-red-local.sh --paquete <plataforma-central-*.tar.gz>
# Se niega a correr si la máquina no parece desechable (GITHUB_ACTIONS=true o PLATAFORMA_VM_DESECHABLE=1). Entorno opcional: PLATAFORMA_PAQUETE_MYSQL.
set -euo pipefail
AQUI="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"; INST="$(dirname "$AQUI")"
PAQUETE_TAR=""
while [ $# -gt 0 ]; do
  case "$1" in
    --paquete) PAQUETE_TAR="${2:?Falta el paquete}"; shift 2;;
    *) echo "Opción desconocida: $1" >&2; exit 2;;
  esac
done
pasa() { echo "PASA   $*"; }
falla() { echo "FALLA  $*" >&2; exit 1; }
[ -n "$PAQUETE_TAR" ] && [ -f "$PAQUETE_TAR" ] || { echo "Falta --paquete <tar.gz del central>" >&2; exit 2; }
[ "$(uname -s)" = Linux ] && [ -d /run/systemd/system ] && [ "$(id -u)" -eq 0 ] || { echo "Hace falta Linux con systemd y administrador (la VM del runner)." >&2; exit 2; }
{ [ "${GITHUB_ACTIONS:-}" = true ] || [ "${PLATAFORMA_VM_DESECHABLE:-}" = 1 ]; } || { echo "Esta prueba instala servicios de verdad: use la VM del runner o PLATAFORMA_VM_DESECHABLE=1." >&2; exit 2; }
T="$(mktemp -d)"; chmod 700 "$T"
limpieza_basica() { rm -rf "$T"; }
trap limpieza_basica EXIT
# shellcheck source=../linux/lib/comun.sh
. "$INST/linux/lib/comun.sh"
# shellcheck source=../central/lib/central.sh
. "$INST/central/lib/central.sh"
SV="prueba-central-rl"; C="/opt/prueba-central-rl"; DOM="central-rl.prueba.test"
[ ! -e "$C" ] && [ ! -e "/etc/systemd/system/$SV.service" ] && ! getent passwd "$SV" > /dev/null || { echo "Ya hay una instalación '$SV': no se pisa." >&2; exit 2; }
for p in 80 443 3306 5080; do puerto_ocupado "$p" && { echo "El puerto $p está ocupado: esta prueba necesita la máquina libre." >&2; exit 2; }; done
if command -v apt-get > /dev/null; then
  paquetes=()
  { ldconfig -p | grep -q 'libaio.so.1 ' || [ -e /usr/lib/x86_64-linux-gnu/libaio.so.1t64 ]; } || { if apt-cache show libaio1t64 > /dev/null 2>&1; then paquetes+=(libaio1t64); else paquetes+=(libaio1); fi; }
  ldconfig -p | grep -q 'libnuma.so.1 ' || paquetes+=(libnuma1)
  if [ ${#paquetes[@]} -gt 0 ]; then
    DEBIAN_FRONTEND=noninteractive apt-get update -qq || falla "apt-get update falló"
    DEBIAN_FRONTEND=noninteractive apt-get install -y "${paquetes[@]}" > "$T/apt.txt" 2>&1 || { tail -5 "$T/apt.txt" >&2; falla "apt-get install falló (${paquetes[*]})"; }
    ldconfig
  fi
fi
HOSTS_COPIA="$T/hosts.copia"; cp /etc/hosts "$HOSTS_COPIA"
desmontar() {
  set +e
  systemctl disable --now "$SV-caddy.service" "$SV.service" "$SV-mysql.service" > /dev/null 2>&1
  rm -f "/etc/systemd/system/$SV.service" "/etc/systemd/system/$SV-caddy.service" "/etc/systemd/system/$SV-mysql.service"
  rm -rf "/etc/systemd/system/$SV-caddy.service.d" "/etc/systemd/system/$SV-mysql.service.d"; systemctl daemon-reload
  if [ -f "$C/configuracion/cortafuegos.abierto" ]; then
    while read -r gestor puerto _; do [ "$gestor" = ufw ] && ufw delete allow "$puerto/tcp" > /dev/null 2>&1; done < "$C/configuracion/cortafuegos.abierto"
  fi
  userdel "$SV" 2> /dev/null; userdel "$SV-db" 2> /dev/null; userdel "$SV-caddy" 2> /dev/null
  rm -rf "$C"
}
trap 'set +e; desmontar; cat "$HOSTS_COPIA" > /etc/hosts; limpieza_basica' EXIT
printf '127.0.0.1 %s\n' "$DOM" >> /etc/hosts
mkdir "$T/pq"; tar -xzf "$PAQUETE_TAR" -C "$T/pq"; PKG="$(find "$T/pq" -mindepth 1 -maxdepth 1 -type d | head -1)"
[ -x "$PKG/instalar.sh" ] && [ -f "$PKG/lib/autoridad-central.sh" ] && [ -f "$PKG/plantillas/Caddyfile-local" ] || falla "el paquete no trae instalar.sh, lib/autoridad-central.sh y plantillas/Caddyfile-local"
BASE_ARGS=(--carpeta "$C" --nombre-servicio "$SV" --clave-firma ninguna --operador-correo operador@prueba.test --operador-organizacion-nombre "Proveedor de prueba")
MYSQL_PKG="${PLATAFORMA_PAQUETE_MYSQL:-}"; [ -z "$MYSQL_PKG" ] || BASE_ARGS+=(--paquete-mysql "$MYSQL_PKG")
RC=0
inst() { RC=0; printf '' | "$PKG/instalar.sh" "${BASE_ARGS[@]}" "$@" > "$T/terminal.txt" 2>&1 || RC=$?; }
sin_carpeta() { [ ! -e "$C" ] || falla "$1: no debía crearse la carpeta de la instalación"; }
suma() { ( cd "$1" && find . \( -path ./datos -o -path ./registro -o -path ./descargas -o -path ./mysql -o -path ./caddy-datos -o -path ./configuracion/cortafuegos.abierto \) -prune -o -type f -print0 | LC_ALL=C sort -z | xargs -0 sha256sum | sha256sum | cut -d' ' -f1 ); }
espera() {  # NOMBRE CODIGO ARGS...: instalar.sh con esos argumentos debe salir con CODIGO y no crear la carpeta
  local nombre="$1" codigo="$2"; shift 2
  inst "$@"; [ "$RC" -eq "$codigo" ] || { cat "$T/terminal.txt" >&2; falla "$nombre: debía salir con $codigo y salió $RC"; }
  sin_carpeta "$nombre"
}

# ---------------------------------------------------------------- CA-13 (parte): la comprobación final en local usa la autoridad, nunca -k
(
  RED=local; CERT_MODO=autoridad; DOMINIO="$DOM"; PKI=/ruta/pki; TMP_MYSQL="$T"; UNIDAD=u.service; UNIDAD_CADDY=c.service; UNIDAD_MYSQL=m.service; MYSQL_MODO=instalar
  systemctl() { return 0; }; esperar_salud_interna() { return 0; }
  codigo_http() { printf '%s\n' "$*" >> "$T/opciones.txt"; printf '<html>{"modo":"central"}' > "$1"; printf 200; }
  : > "$T/opciones.txt"; verificar_instalacion || exit 1
  grep -q -- '--cacert /ruta/pki/autoridad-central.crt' "$T/opciones.txt" || exit 2
  ! grep -qE -- '(^| )-k( |$)' "$T/opciones.txt" || exit 3
) || falla "CA-13: en local la comprobación final debe usar --cacert con la autoridad y nunca -k (código $?)"
pasa "CA-13 la comprobación final en local valida con la autoridad y no usa -k"

# ---------------------------------------------------------------- casos de falla (§8.5): ninguno cambia nada
espera "sin --red" 2 --dominio "$DOM"
# Una restauración (restaurar.sh) devuelve los parámetros del respaldo y corre instalar.sh en una carpeta sin VERSION: ahí no se exige --red (se toma la guardada).
mkdir -p "$T/restaurada/configuracion"; printf 'ROL=central\nRED=publico\n' > "$T/restaurada/configuracion/parametros-instalacion.env"
RC=0; "$PKG/instalar.sh" --carpeta "$T/restaurada" --nombre-servicio "$SV" --dominio "$DOM" > "$T/terminal.txt" 2>&1 < /dev/null || RC=$?
[ "$RC" -eq 2 ] && ! grep -q -- '--red' "$T/terminal.txt" && grep -q -- '--correo-certificado' "$T/terminal.txt" || { cat "$T/terminal.txt" >&2; falla "restauración: con parámetros del respaldo no debía pedirse --red (salió $RC)"; }
pasa "una carpeta restaurada (parámetros del respaldo, sin VERSION) no exige --red: toma la guardada"
espera "--red desconocido" 2 --red nube --dominio "$DOM"
espera "local con IP en --dominio" 2 --red local --dominio 10.1.2.3
espera "local con localhost" 2 --red local --dominio localhost
espera "local con .local" 2 --red local --dominio central.local
espera "local con --correo-certificado" 2 --red local --dominio "$DOM" --correo-certificado a@b.co
espera "publico con --ip" 2 --red publico --dominio a.prueba.test --correo-certificado a@b.co --ip 10.1.2.3
espera "local con --ip pública" 3 --red local --dominio "$DOM" --ip 8.8.8.8
espera "local con --ip que no es de este equipo" 3 --red local --dominio "$DOM" --ip 10.254.253.252
printf '127.0.0.1 privado.prueba.test\n' >> /etc/hosts
espera "publico con un dominio que resuelve a una IP privada (instalación nueva)" 3 --red publico --dominio privado.prueba.test --correo-certificado a@b.co
grep -q "IP privada" "$T/terminal.txt" || falla "el 3 de un dominio privado debía decir que la IP es privada"
pasa "§8.5 los casos de falla salen con 2 o 3 y no crean nada"

# ---------------------------------------------------------------- CA-13: instalación local
inst --red local --dominio "${DOM^^}" --mysql instalar   # IT-1345: con mayúsculas; el central lo normaliza a minúsculas
[ "$RC" -eq 4 ] || { tail -25 "$T/terminal.txt" >&2; falla "CA-13: la instalación local debía salir con 4 (solo los avisos sin clave de firma y sin respaldo) y salió $RC"; }
extra="$(grep '^AVISO:' "$T/terminal.txt" | grep -v 'Sin clave de firma\|Sin destino de respaldo\|sshd\|SSH\|unattended' || true)"
[ -z "$extra" ] || falla "CA-13: avisos inesperados: $extra"
! grep -q 'Certificado de PRUEBA' "$T/terminal.txt" || falla "CA-13: el certificado de la autoridad no es de prueba y no debía avisarlo"
AUT="$C/pki/autoridad-central.crt"; CRT="$C/pki/central.crt"
[ -s "$AUT" ] && [ -s "$CRT" ] || falla "CA-13: faltan la autoridad o el certificado"
grep -qx "DOMINIO=$DOM" "$C/configuracion/parametros-instalacion.env" || falla "IT-1345: el dominio dado con mayúsculas debía guardarse en minúsculas"
CAC=(--cacert "$AUT" --resolve "$DOM:443:127.0.0.1")
cuerpo="$(curl -sS --max-time 20 "${CAC[@]}" "https://$DOM/api/v1/salud")" || falla "CA-13: la salud no responde validada con la autoridad (sin -k)"
grep -q '"modo":"central"' <<< "$cuerpo" || falla "CA-13: la salud no dice modo=central"
[ "$(curl -sS -o /dev/null -w '%{http_code}' --max-time 20 "${CAC[@]}" "https://$DOM/")" = 200 ] || falla "CA-13: el portal no responde 200"
! curl -sS -o /dev/null --max-time 20 --resolve "$DOM:443:127.0.0.1" "https://$DOM/api/v1/salud" 2> /dev/null || falla "CA-13: sin la autoridad la conexión debía fallar (el sistema no la conoce)"
grep -q '^RED=local$' "$C/configuracion/parametros-instalacion.env" && grep -q '^CERTIFICADO=autoridad$' "$C/configuracion/parametros-instalacion.env" || falla "CA-13: los parámetros deben guardar RED=local"
pasa "CA-13 --red local instala sin ACME, la salud da 200 con modo=central validada con la autoridad (sin -k)"

# ---------------------------------------------------------------- CA-14: la autoridad limita nombres e IP (con OpenSSL)
openssl x509 -in "$AUT" -noout -text > "$T/aut.txt"
grep -q 'X509v3 Name Constraints: critical' "$T/aut.txt" || falla "CA-14: la restricción de nombres debe ser crítica"
grep -q 'CA:TRUE, pathlen:0' "$T/aut.txt" || falla "CA-14: pathlen:0"
[ "$(openssl x509 -in "$AUT" -noout -enddate | cut -d= -f2 | xargs -I{} date -u -d {} +%s)" -gt "$(( $(date +%s) + 3000 * 86400 ))" ] || falla "CA-14: la autoridad debe valer unos 10 años"
emitir_de_prueba() {  # SAN NOMBRE_ARCHIVO: certificado de la autoridad (con su llave, solo en esta prueba) para ese SAN
  openssl ecparam -name prime256v1 -genkey -noout -out "$T/$2.llave" 2> /dev/null
  openssl req -new -key "$T/$2.llave" -subj "/CN=x" -out "$T/$2.csr" 2> /dev/null
  printf 'subjectAltName=%s\nbasicConstraints=CA:FALSE\nextendedKeyUsage=serverAuth\n' "$1" > "$T/$2.ext"
  openssl x509 -req -in "$T/$2.csr" -CA "$AUT" -CAkey "$C/secretos/autoridad/autoridad-central.llave" -CAcreateserial -CAserial "$T/$2.serie" -days 2 -sha256 -extfile "$T/$2.ext" -out "$T/$2.crt" 2> /dev/null
}
emitir_de_prueba "DNS:$DOM" bueno; openssl verify -CAfile "$AUT" -purpose sslserver "$T/bueno.crt" > /dev/null 2>&1 || falla "CA-14: un certificado para el nombre del central debía validar"
emitir_de_prueba "DNS:otro.prueba.test" otro_nombre; ! openssl verify -CAfile "$AUT" -purpose sslserver "$T/otro_nombre.crt" > /dev/null 2>&1 || falla "CA-14: un certificado para otro nombre NO debía validar"
emitir_de_prueba "DNS:sub.$DOM" subdominio; ! openssl verify -CAfile "$AUT" -purpose sslserver "$T/subdominio.crt" > /dev/null 2>&1 || falla "CA-14: un subdominio del nombre NO debía validar (solo el nombre exacto)"
emitir_de_prueba "IP:192.0.2.77" otra_ipv4; ! openssl verify -CAfile "$AUT" -purpose sslserver "$T/otra_ipv4.crt" > /dev/null 2>&1 || falla "CA-14: un certificado para una IPv4 NO debía validar (sin --ip todas están excluidas)"
emitir_de_prueba "IP:2001:db8::77" otra_ipv6; ! openssl verify -CAfile "$AUT" -purpose sslserver "$T/otra_ipv6.crt" > /dev/null 2>&1 || falla "CA-14: un certificado para una IPv6 NO debía validar"
pasa "CA-14 la autoridad (crítica, pathlen 0, 10 años) valida su nombre y rechaza un subdominio, otro nombre, una IPv4 y una IPv6"

# ---------------------------------------------------------------- CA-18: en local nada escucha en el 80 y el cortafuegos no lo abre
! ss -ltnpH 'sport = :80' | grep -q caddy || falla "CA-18: Caddy escucha en el 80"
ss -ltnpH 'sport = :443' | grep -q caddy || falla "CA-18: Caddy debía escuchar en el 443"
! grep -qE ' 80( |$)' "$C/configuracion/cortafuegos.abierto" 2> /dev/null || falla "CA-18: el cortafuegos abrió el 80"
! grep -q ':80' "$C/proxy/Caddyfile" || falla "CA-18: el Caddyfile menciona el puerto 80"
pasa "CA-18 en local Caddy solo escucha en el 443 y no se abrió el 80"

# ---------------------------------------------------------------- CA-22: la llave de la autoridad
LL="$C/secretos/autoridad/autoridad-central.llave"
[ "$(stat -c '%a %U' "$LL")" = "600 root" ] || falla "CA-22: la llave de la autoridad debe ser 600 de root (es $(stat -c '%a %U' "$LL"))"
for u in "$SV" "$SV-caddy"; do
  ! runuser -u "$u" -- cat "$LL" > /dev/null 2>&1 || falla "CA-22: la cuenta $u lee la llave de la autoridad"
done
[ "$(stat -c '%a %U:%G' "$C/secretos/certificado.llave")" = "640 root:$SV-caddy" ] || falla "CA-22: la llave del certificado debe ser 640 de root y de Caddy"
! grep -rIl -e 'BEGIN [A-Z ]*PRIVATE' "$T/terminal.txt" "$C/registro" "$C/proxy" "$C/configuracion/parametros-instalacion.env" 2> /dev/null | grep -q . || falla "CA-22: una llave privada aparece en la salida, el registro o la configuración"
! ps -eo args | grep -F 'autoridad-central.llave' | grep -vq grep || falla "CA-22: la llave aparece en los argumentos de un proceso"
pasa "CA-22 la llave de la autoridad es 600 de root, no la leen el servicio ni Caddy y no aparece en la salida ni en el registro"

# ---------------------------------------------------------------- repetir: no cambia nada; --mostrar-autoridad solo lee; --red y nombre ajenos se niegan
ANTES="$(suma "$C")"
inst --red local --dominio "$DOM" --mysql instalar
[ "$RC" -eq 4 ] || { tail -20 "$T/terminal.txt" >&2; falla "repetir: debía salir con 4 y salió $RC"; }
[ "$(suma "$C")" = "$ANTES" ] || falla "repetir: la instalación cambió archivos, llaves o contraseñas"
inst --mostrar-autoridad
[ "$RC" -eq 0 ] || { cat "$T/terminal.txt" >&2; falla "--mostrar-autoridad debía salir con 0 y salió $RC"; }
HUELLA_ESPERADA="$(openssl x509 -in "$AUT" -noout -fingerprint -sha256 | cut -d= -f2)"
[ "$(grep -E '^ +[0-9A-F]{2}(:[0-9A-F]{2}){7}$' "$T/terminal.txt" | tr -d ' ' | paste -sd: -)" = "$HUELLA_ESPERADA" ] || { cat "$T/terminal.txt" >&2; falla "--mostrar-autoridad no muestra la huella completa en cuatro renglones"; }
[ "$(suma "$C")" = "$ANTES" ] || falla "--mostrar-autoridad cambió algo"
inst --red publico --dominio "$DOM" --correo-certificado a@b.co; [ "$RC" -eq 3 ] || falla "repetir con otro --red sin --cambiar-red debía salir con 3 y salió $RC"
grep -q -- '--cambiar-red' "$T/terminal.txt" || falla "el 3 de otro --red debe decir que use --cambiar-red"
inst --red local --dominio otro-nombre.prueba.test; [ "$RC" -eq 3 ] || { tail -8 "$T/terminal.txt" >&2; falla "repetir con un nombre que la autoridad no admite debía salir con 3 y salió $RC"; }
[ "$(suma "$C")" = "$ANTES" ] || falla "los 3 cambiaron algo"
pasa "repetir no cambia nada, --mostrar-autoridad solo lee, y otro --red o nombre se niegan con 3"

# ---------------------------------------------------------------- --ip: la autoridad admite solo esa IPv4 y el central responde también por https://IP
desmontar
IPLOCAL=""
for a in $(ip -o -4 addr show | awk '{print $4}' | cut -d/ -f1); do if ip_es_privada "$a"; then IPLOCAL="$a"; break; fi; done
if [ -n "$IPLOCAL" ]; then
  inst --red local --dominio "$DOM" --ip "$IPLOCAL" --mysql instalar
  [ "$RC" -eq 4 ] || { tail -25 "$T/terminal.txt" >&2; falla "--ip: la instalación debía salir con 4 y salió $RC"; }
  # IT-1340: la CI puede atar Caddy a una sola IPv4 (PLATAFORMA_CENTRAL_BIND: el ejecutor trae un proxy en 127.0.0.2:443 que choca con 0.0.0.0:443). Entonces la IP de
  # la red no escucha y curl, que a una IP no le manda SNI, haría que Caddy buscara el sitio por la dirección local (127.0.0.1) y fallara. Se conecta a la dirección en que
  # Caddy sí escucha y se manda SNI = la IP con openssl: se sigue exigiendo HTTP 200 y un certificado válido PARA ESA IP con la autoridad (y ninguna otra: sin almacén del sistema).
  salud_por_ip() {  # IP [IP_A_VALIDAR] -> código HTTP de GET https://IP/api/v1/salud, validado con la autoridad; vacío si la conexión o el certificado fallan
    if [ -z "${PLATAFORMA_CENTRAL_BIND:-}" ]; then curl -sS -o /dev/null -w '%{http_code}' --max-time 20 --cacert "$AUT" "https://$1/api/v1/salud" 2> /dev/null || true; return; fi
    printf 'GET /api/v1/salud HTTP/1.1\r\nHost: %s\r\nConnection: close\r\n\r\n' "$1" \
      | timeout 20 openssl s_client -connect "$PLATAFORMA_CENTRAL_BIND:443" -servername "$1" -CAfile "$AUT" -no-CApath -no-CAstore -verify_ip "${2:-$1}" -verify_return_error -quiet 2> /dev/null \
      | head -1 | awk '{print $2}' || true
  }
  [ "$(salud_por_ip "$IPLOCAL")" = 200 ] || falla "--ip: https://IP debía responder 200 validado con la autoridad"
  # El certificado que sirve Caddy NO es válido para otra IP: validar contra otra debe fallar (si no, la comprobación de arriba no probaría el certificado de la IP).
  [ -z "${PLATAFORMA_CENTRAL_BIND:-}" ] || [ -z "$(salud_por_ip "$IPLOCAL" 192.0.2.77)" ] || falla "--ip: la conexión validada contra otra IP debía fallar"
  emitir_de_prueba "IP:$IPLOCAL" su_ip; openssl verify -CAfile "$AUT" -purpose sslserver "$T/su_ip.crt" > /dev/null 2>&1 || falla "--ip: un certificado para la IP dada debía validar"
  emitir_de_prueba "IP:192.0.2.77" otra_ip; ! openssl verify -CAfile "$AUT" -purpose sslserver "$T/otra_ip.crt" > /dev/null 2>&1 || falla "--ip: otra IPv4 NO debía validar"
  emitir_de_prueba "IP:2001:db8::77" ip6; ! openssl verify -CAfile "$AUT" -purpose sslserver "$T/ip6.crt" > /dev/null 2>&1 || falla "--ip: una IPv6 NO debía validar"
  emitir_de_prueba "DNS:otro.prueba.test" nombre2; ! openssl verify -CAfile "$AUT" -purpose sslserver "$T/nombre2.crt" > /dev/null 2>&1 || falla "--ip: otro nombre NO debía validar"
  grep -q "^IP=$IPLOCAL\$" "$C/configuracion/parametros-instalacion.env" || falla "--ip: los parámetros deben guardar la IP"
  pasa "--ip: la autoridad admite solo esa IPv4, el central responde por https://IP y se rechazan otra IPv4, una IPv6 y otro nombre"
else echo "OMITE  --ip: esta máquina no tiene una IPv4 privada"; fi

# ---------------------------------------------------------------- CA-24: un central anterior, sin RED, se repite como publico, sin cambios
desmontar
# Un ufw simulado (activo; recuerda lo que se le abre y lo que se le cierra): con él el instalador abre y, al pasar a local, cierra el 80 de verdad.
mkdir -p "$T/bin"; : > "$T/ufw.estado"; : > "$T/ufw.log"
cat > "$T/bin/ufw" <<UFW
#!/bin/sh
case "\$1" in
  status) echo "Status: active";;
  show) cat "$T/ufw.estado";;
  allow) echo "ufw allow \$2 comment '\$4'" >> "$T/ufw.estado"; echo "allow \$2" >> "$T/ufw.log";;
  delete) grep -vF "ufw allow \$3 " "$T/ufw.estado" > "$T/ufw.nuevo"; cat "$T/ufw.nuevo" > "$T/ufw.estado"; echo "delete \$3" >> "$T/ufw.log";;
esac
UFW
chmod +x "$T/bin/ufw"; export PATH="$T/bin:$PATH"
openssl req -x509 -newkey rsa:2048 -nodes -keyout "$T/c.llave" -out "$T/c.crt" -days 2 -subj "/CN=$DOM" -addext "subjectAltName=DNS:$DOM" 2> /dev/null
inst --red publico --dominio "$DOM" --certificado-archivo "$T/c.crt" --llave-certificado-archivo "$T/c.llave" --mysql instalar
[ "$RC" -eq 4 ] || { tail -25 "$T/terminal.txt" >&2; falla "CA-24: la instalación publico debía salir con 4 y salió $RC"; }
grep -q '^RED=publico$' "$C/configuracion/parametros-instalacion.env" || falla "CA-24: los parámetros deben guardar RED=publico"
ss -ltnpH 'sport = :80' | grep -q caddy || falla "CA-24: en publico Caddy debía escuchar en el 80 (redirección)"
sed -i '/^RED=/d;/^IP=/d' "$C/configuracion/parametros-instalacion.env"   # así quedó un central anterior a la enmienda
CADDY1="$(sha256sum "$C/proxy/Caddyfile" "$C/pki/central.crt" | cut -d' ' -f1 | paste -sd,)"
inst --dominio "$DOM" --certificado-archivo "$T/c.crt" --llave-certificado-archivo "$T/c.llave" --mysql instalar
[ "$RC" -eq 4 ] || { tail -25 "$T/terminal.txt" >&2; falla "CA-24: repetir un central sin RED debía salir con 4 y salió $RC"; }
[ "$(sha256sum "$C/proxy/Caddyfile" "$C/pki/central.crt" | cut -d' ' -f1 | paste -sd,)" = "$CADDY1" ] || falla "CA-24: un central sin RED cambió su Caddyfile o su certificado"
grep -q '^RED=publico$' "$C/configuracion/parametros-instalacion.env" || falla "CA-24: sin RED debía contar como publico"
grep -q 'http://' "$C/proxy/Caddyfile" || falla "CA-24: el Caddyfile debía seguir siendo el de publico (con la redirección del 80)"
inst --red local --dominio "$DOM" --mysql instalar; [ "$RC" -eq 3 ] || falla "CA-24: pasar a local sin --cambiar-red debía salir con 3 y salió $RC"
# --cambiar-red de publico a local: se crea la autoridad con el mismo nombre, Caddy deja el 80 y la salud responde validada con la autoridad.
inst --red local --cambiar-red --dominio "$DOM" --mysql instalar
[ "$RC" -eq 4 ] || { tail -25 "$T/terminal.txt" >&2; falla "--cambiar-red: de publico a local debía salir con 4 y salió $RC"; }
grep -q '^RED=local$' "$C/configuracion/parametros-instalacion.env" && [ -s "$C/pki/autoridad-central.crt" ] || falla "--cambiar-red: faltan RED=local o la autoridad"
! ss -ltnpH 'sport = :80' | grep -q caddy || falla "--cambiar-red: de publico a local Caddy no debía seguir en el 80"
grep -q '^delete 80/tcp$' "$T/ufw.log" || { cat "$T/ufw.log" >&2; falla "--cambiar-red: de publico a local el instalador debía cerrar el 80 en el cortafuegos"; }
! grep -qE '^ufw 80 ' "$C/configuracion/cortafuegos.abierto" || falla "--cambiar-red: el 80 no debía seguir anotado como abierto"
grep -qE '^ufw 443 ' "$C/configuracion/cortafuegos.abierto" || falla "--cambiar-red: el 443 debía seguir abierto y anotado"
[ "$(curl -sS -o /dev/null -w '%{http_code}' --max-time 20 --cacert "$C/pki/autoridad-central.crt" --resolve "$DOM:443:127.0.0.1" "https://$DOM/api/v1/salud")" = 200 ] || falla "--cambiar-red: la salud debía responder 200 validada con la autoridad"
pasa "--cambiar-red de publico a local crea la autoridad, deja el 80 y responde validado con ella"
# cerrar_puerto_publico con un ufw y un firewalld simulados: cierra solo lo anotado por este instalador y deja lo demás.
( mkdir -p "$T/bin-unidad"; printf '#!/bin/sh\necho "ufw $*" >> "%s"\n' "$T/cmd.txt" > "$T/bin-unidad/ufw"; printf '#!/bin/sh\necho "firewall-cmd $*" >> "%s"\n' "$T/cmd.txt" > "$T/bin-unidad/firewall-cmd"; chmod +x "$T/bin-unidad/ufw" "$T/bin-unidad/firewall-cmd"
  PATH="$T/bin-unidad:$PATH"; CONF="$T/conf"; SERVICIO=s; mkdir -p "$CONF"; : > "$T/cmd.txt"
  printf 'ufw 80 s\nufw 443 s\nfirewalld 80 s publica\nfirewalld 443 s publica\n' > "$CONF/cortafuegos.abierto"
  cerrar_puerto_publico 80 > /dev/null
  grep -q 'ufw delete allow 80/tcp' "$T/cmd.txt" && grep -q 'firewall-cmd --permanent --zone=publica --remove-port=80/tcp' "$T/cmd.txt" && ! grep -q '443' "$T/cmd.txt" || exit 1
  [ "$(paste -sd, "$CONF/cortafuegos.abierto")" = "ufw 443 s,firewalld 443 s publica" ] || exit 2 ) || falla "cerrar_puerto_publico debía cerrar solo el 80 anotado y dejar el 443 (código $?)"
pasa "cerrar_puerto_publico cierra solo el 80 que abrió este instalador y deja el 443 (ufw y firewalld simulados)"
# Y de local a publico (con el certificado de prueba por archivo): vuelve el Caddyfile con la redirección del 80.
inst --red publico --cambiar-red --dominio "$DOM" --certificado-archivo "$T/c.crt" --llave-certificado-archivo "$T/c.llave" --mysql instalar
[ "$RC" -eq 4 ] || { tail -25 "$T/terminal.txt" >&2; falla "--cambiar-red: de local a publico debía salir con 4 y salió $RC"; }
grep -q '^RED=publico$' "$C/configuracion/parametros-instalacion.env" && grep -q 'http://' "$C/proxy/Caddyfile" || falla "--cambiar-red: de local a publico faltan RED=publico o la redirección del 80"
ss -ltnpH 'sport = :80' | grep -q caddy || falla "--cambiar-red: de local a publico Caddy debía volver a escuchar en el 80"
[ "$(grep -c "^allow 80/tcp$" "$T/ufw.log")" -ge 2 ] || { cat "$T/ufw.log" >&2; cat "$T/ufw.estado" >&2; tail -15 "$T/terminal.txt" >&2; falla "--cambiar-red: de local a publico el instalador debía volver a abrir el 80"; }
pasa "--cambiar-red de local a publico restaura el Caddyfile publico y el 80"
# Al repetir uno ya instalado no se exige IP pública (se conserva la regla de hoy): con ACME y un dominio que resuelve a una IP privada NO sale con 3.
RC=0; printf '' | timeout 60 "$PKG/instalar.sh" "${BASE_ARGS[@]}" --dominio "$DOM" --correo-certificado a@b.co --mysql instalar > "$T/terminal.txt" 2>&1 || RC=$?
{ [ "$RC" -ne 3 ] && ! grep -q 'IP privada' "$T/terminal.txt"; } || { tail -5 "$T/terminal.txt" >&2; falla "CA-24: al repetir no debía exigirse una IP pública (salió $RC)"; }
pasa "CA-24 al repetir un central ya instalado no se exige IP pública"
pasa "CA-24 un central sin RED se repite como publico con el mismo Caddyfile y certificado; pasar a local exige --cambiar-red"
echo "Todas las pruebas de IT-1264 (local) pasaron."
