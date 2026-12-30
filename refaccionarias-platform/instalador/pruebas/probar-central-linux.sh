#!/usr/bin/env bash
# IT-715 (SPEC-INS-002 §7: CA-1 a CA-7, CA-10, CA-12 y las negativas): instala el central de verdad con el paquete que arma el empaquetador.
# Cambia el sistema (usuarios, unidades de systemd, MySQL, Caddy, cortafuegos): corre SOLO en una máquina desechable, la VM del runner.
# Uso (como administrador): probar-central-linux.sh --paquete <plataforma-central-*.tar.gz>     [--solo-sintaxis: nada de lo anterior]
# Se niega a correr si encuentra ya una instalación con el nombre de prueba, o si la máquina no parece desechable
# (GITHUB_ACTIONS=true, /home/runner o PLATAFORMA_VM_DESECHABLE=1). Entorno opcional: PLATAFORMA_PAQUETE_MYSQL (archivo de MySQL ya bajado).
set -euo pipefail
AQUI="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"; INST="$(dirname "$AQUI")"
PAQUETE_TAR=""; SOLO_SINTAXIS=0
while [ $# -gt 0 ]; do
  case "$1" in
    --paquete) PAQUETE_TAR="${2:?Falta el paquete}"; shift 2;;
    --solo-sintaxis) SOLO_SINTAXIS=1; shift;;
    *) echo "Opción desconocida: $1" >&2; exit 2;;
  esac
done
pasa() { echo "PASA   $*"; }
falla() { echo "FALLA  $*" >&2; exit 1; }

# ---------------------------------------------------------------- CA-11 y pruebas de las funciones puras (corren en cualquier sistema)
for f in "$INST/central/instalar.sh" "$INST/central/lib/central.sh" "$AQUI/probar-central-linux.sh"; do bash -n "$f" || falla "CA-11: bash -n $f"; done
if command -v shellcheck > /dev/null; then
  shellcheck --severity=warning --exclude=SC1091,SC2034,SC2086,SC2155 -x "$INST/central/instalar.sh" "$INST/central/lib/central.sh" "$AQUI/probar-central-linux.sh" \
    || falla "CA-11: shellcheck"
  pasa "CA-11 shellcheck limpio"
else echo "OMITE  CA-11 shellcheck: no está instalado aquí (la CI lo corre)"; fi
pasa "CA-11 bash -n limpio"
# Los guiones del central no escriben las llaves ni las variables fiscales por su texto (DEC-265, DEC-276).
P1="PRIVATE"; P2=" KEY"; F1="Plataforma__Fiscal__"; F2="CfdiExpress__"
if find "$INST/central" -type f ! -name empaquetar-central.sh ! -name .DS_Store -print0 | xargs -0 grep -In -e "$P1$P2" -e "$F1$F2"; then
  falla "DEC-265: un guion de central/ escribe un texto exento solo para comun.sh y cifrado.sh"
fi
pasa "DEC-265 sin textos de llaves ni de variables fiscales en central/"

T="$(mktemp -d)"; chmod 700 "$T"
PID_PY=""; SAMP=""
limpieza_basica() { [ -z "$PID_PY" ] || kill "$PID_PY" 2> /dev/null || true; [ -z "$SAMP" ] || kill "$SAMP" 2> /dev/null || true; rm -rf "$T"; }
trap limpieza_basica EXIT
# shellcheck source=../linux/lib/comun.sh
. "$INST/linux/lib/comun.sh"
# shellcheck source=../central/lib/central.sh
. "$INST/central/lib/central.sh"
# IT-731 (B4, A-B4a): el paquete se copia una vez a una carpeta de root y la huella se calcula y se usa sobre esa copia, no sobre el original.
INS="$INST/central/instalar.sh"
l_cp="$(grep -n '^cp -a "\$PAQUETE_ORIGEN/\." "\$COPIA_PAQUETE/"' "$INS" | head -1 | cut -d: -f1)"; l_as="$(grep -n '^PAQUETE="\$COPIA_PAQUETE"' "$INS" | head -1 | cut -d: -f1)"
l_hu="$(grep -n 'calcular_huella "\$PAQUETE")" = "\$HUELLA"' "$INS" | head -1 | cut -d: -f1)"
{ [ -n "$l_cp" ] && [ -n "$l_as" ] && [ -n "$l_hu" ] && [ "$l_cp" -lt "$l_as" ] && [ "$l_as" -lt "$l_hu" ]; } || falla "A-B4a: la huella debe calcularse sobre la copia (cp, PAQUETE=copia, huella en ese orden)"
[ "$(grep -c 'PAQUETE_ORIGEN' "$INS")" -eq 2 ] || falla "A-B4a: después de copiar, instalar.sh no debe volver a leer el paquete original (PAQUETE_ORIGEN solo en la asignación y la copia)"
grep -q "chmod 700 \"\$COPIA_PAQUETE\"" "$INS" || falla "A-B4a: la copia del paquete debe ser 700"
pasa "A-B4a (estático) la huella y todo lo demás se leen de la copia 700 del paquete"
# IT-735 (estático, corre en cualquier sistema): lo que debe llevar cada refuerzo. Una mutación que quite una línea muere aquí y, en la VM, en las pruebas de IT-735 de abajo.
PL="$INST/central/plantillas"
for k in ProtectSystem=strict ProtectHome=true PrivateDevices=true ProtectKernelTunables=true ProtectKernelModules=true ProtectControlGroups=true RestrictSUIDSGID=true LockPersonality=true; do
  for f in plataforma-central.service endurecimiento-caddy.conf endurecimiento-mysql.conf; do grep -qx "$k" "$PL/$f" || falla "IT-735: $f debe llevar $k"; done
done
for k in RestrictAddressFamilies='AF_UNIX AF_INET AF_INET6' CapabilityBoundingSet= SystemCallFilter=@system-service; do grep -qxF -- "$k" "$PL/plataforma-central.service" || falla "IT-735: plataforma-central.service debe llevar $k"; done
grep -qx 'CapabilityBoundingSet=CAP_NET_BIND_SERVICE' "$PL/endurecimiento-caddy.conf" && grep -qx 'ReadWritePaths=@ESTADO@' "$PL/endurecimiento-caddy.conf" || falla "IT-735: Caddy debe conservar CAP_NET_BIND_SERVICE y escribir solo su estado"
grep -qx 'ReadWritePaths=@DATOS@' "$PL/endurecimiento-mysql.conf" && grep -qx 'ReadWritePaths=@REGISTRO@' "$PL/endurecimiento-mysql.conf" || falla "IT-735: MySQL debe escribir solo su carpeta de datos y su registro"
! grep -q '^ReadWritePaths=' "$PL/plataforma-central.service" || falla "IT-735: el servicio no escribe en la carpeta de instalación: no debe llevar ReadWritePaths (si algún día escribe, se pone la ruta exacta y se cambia esta prueba)"
grep -q 'escribir_dropin "\$UNIDAD_CADDY" endurecimiento.conf' "$INST/central/lib/central.sh" && grep -q -- '--skip-networking' "$INST/central/lib/central.sh" || falla "IT-735: central.sh debe aplicar el drop-in de Caddy y arrancar MySQL nuevo con --skip-networking"
pasa "IT-735 (estático) las tres plantillas llevan los refuerzos de la ficha y Caddy conserva CAP_NET_BIND_SERVICE"
openssl genpkey -algorithm EC -pkeyopt ec_paramgen_curve:P-256 -out "$T/p256.pem" 2> /dev/null
openssl pkey -in "$T/p256.pem" -pubout -out "$T/publica.pem" 2> /dev/null
openssl genpkey -algorithm RSA -pkeyopt rsa_keygen_bits:2048 -out "$T/rsa.pem" 2> /dev/null
openssl genpkey -algorithm EC -pkeyopt ec_paramgen_curve:P-384 -out "$T/p384.pem" 2> /dev/null
clave_firma_valida "$T/p256.pem" || falla "CA-5: una privada P-256 debe aceptarse"
for malo in publica rsa p384; do ! clave_firma_valida "$T/$malo.pem" || falla "CA-5: '$malo' no debe aceptarse como clave de firma"; done
printf 'x' > "$T/vacio.pem"; ! clave_firma_valida "$T/vacio.pem" || falla "CA-5: un archivo sin llave no debe aceptarse"
[ "$(huella_firma "$T/p256.pem")" = "$(openssl pkey -in "$T/p256.pem" -pubout -outform DER | sha256sum | cut -d' ' -f1)" ] || falla "CA-4: huella_firma"
pasa "CA-5 clave_firma_valida: P-256 sí; pública, RSA, P-384 y basura no"
printf 'a @X@ b @Y@ @X@' > "$T/plantilla.txt"
[ "$(llenar "$T/plantilla.txt" 'X=1&2' 'Y=\3')" = 'a 1&2 b \3 1&2' ] || falla "llenar: debe reemplazar sin interpretar los valores"
pasa "llenar reemplaza marcas sin interpretar valores"
for r in / /usr /opt /var /var/lib /home /root /etc/x //opt/x; do carpeta_prohibida "$r" || falla "revisión 7: '$r' debía estar prohibida como carpeta"; done
for r in /opt/plataforma-central /srv/central; do ! carpeta_prohibida "$r" || falla "revisión 7: '$r' debía permitirse"; done
pasa "revisión 7 --carpeta rechaza rutas del sistema"
[ "$(valor_cnf 'a"b\\c#d')" = '"a\"b\\\\c#d"' ] && ! valor_cnf "$(printf 'a\nb')" > /dev/null || falla "revisión 8: valor_cnf debe escapar y rechazar saltos de línea"
grep -q '^ADMIN_CLAVE_MYSQL=.*unset PLATAFORMA_MYSQL_ADMIN_CONTRASENA' "$INST/central/instalar.sh" || falla "revisión 2: instalar.sh debe sacar la contraseña de administrador del entorno"
! grep -n 'mktemp.*FIRMA_DIR\|\.nueva\.\$\$' "$INST/central/instalar.sh" || falla "revisión 1: la clave de firma no se arma dentro de la carpeta del servicio"
pasa "revisiones 1, 2 y 8 (comprobaciones estáticas y valor_cnf)"
ln -s /etc "$T/enlace"; camino_con_enlaces "$T/enlace/x" && ! camino_con_enlaces "$(cd "$T" && pwd -P)" || falla "revisión 2.º ciclo: camino_con_enlaces"
for r in /. /./etc /tmp/. /opt// /var/lib// /home// /opt/x/../y; do ! ruta_normal "$r" || falla "ruta_normal debía rechazar '$r'"; done
# El USO: instalar.sh de verdad (paquete falso, nada se instala) sale con 2 con cada ruta peligrosa.
mkdir -p "$T/falso/lib" "$T/falso/servidor" "$T/falso/portal"; cp "$INST/central/instalar.sh" "$T/falso/"; cp "$INST/central/lib/central.sh" "$INST/central/lib/autoridad-central.sh" "$INST/linux/lib/comun.sh" "$INST/linux/lib/cifrado.sh" "$T/falso/lib/"
for r in / /. /./etc /tmp/. /opt// /var/lib// /home// /etc/x /usr/x /opt /var/lib; do
  rc=0; "$T/falso/instalar.sh" --red publico --carpeta "$r" --dominio a.test --correo-certificado a@b.co --clave-firma ninguna --operador-correo o@b.co --operador-organizacion-nombre X > /dev/null 2>&1 < /dev/null || rc=$?
  [ "$rc" -eq 2 ] || falla "instalar.sh --carpeta '$r' debía salir con 2 (salió $rc)"
done
rc=0; "$T/falso/instalar.sh" --red publico --carpeta /opt/ok-x --dominio a.test --correo-certificado a@b.co --clave-firma ninguna --operador-correo o@b.co --operador-organizacion-nombre X > /dev/null 2>&1 < /dev/null || rc=$?
[ "$rc" -ne 2 ] || falla "una carpeta válida no debía salir con 2"
pasa "--carpeta peligrosa sale con 2 desde instalar.sh"
# valor_cnf se usa al escribir el .cnf de administrador.
MYSQL_ANF=h; MYSQL_PUERTO=1; MYSQL_ADMIN_USU='u"ser'; ADMIN_CLAVE_MYSQL='pa#ss"\x'; MY_ADMIN="$T/admin.cnf"
escribir_cnf_admin; grep -qxF 'password="pa#ss\"\\x"' "$T/admin.cnf" && grep -qxF 'user="u\"ser"' "$T/admin.cnf" || falla "escribir_cnf_admin debe escapar con valor_cnf"
pasa "escribir_cnf_admin escapa usuario y contraseña"
# ldconfig indexa por el SONAME del archivo real, no por el nombre de un enlace: se mira también el directorio (el cargador sí lo encuentra por nombre).
BIBDIRS="/usr/lib/x86_64-linux-gnu /lib/x86_64-linux-gnu /usr/lib64 /usr/lib"
hay_biblioteca() {  # NOMBRE (libaio.so.1)
  local d b; b="$(ldconfig -p 2> /dev/null || true)"
  grep -qF "$1 " <<< "$b" && return 0
  for d in $BIBDIRS; do [ -e "$d/$1" ] && return 0; done
  return 1
}
( # prueba de hay_biblioteca con un directorio falso; no instala nada
  BIBDIRS="$T/lib-falsa"; mkdir "$BIBDIRS"; ldconfig() { return 1; }
  ! hay_biblioteca libaio.so.1 || falla "hay_biblioteca: no debía encontrarla"
  touch "$BIBDIRS/libaio.so.1t64"; ! hay_biblioteca libaio.so.1 || falla "hay_biblioteca: 1t64 no es libaio.so.1"
  ln -s "$BIBDIRS/libaio.so.1t64" "$BIBDIRS/libaio.so.1"; hay_biblioteca libaio.so.1 || falla "hay_biblioteca: debía ver el enlace"
)
pasa "hay_biblioteca ve el enlace libaio.so.1 aunque ldconfig no lo indexe"
# IT-759 (CI del central): el outbound-proxy del runner en 127.0.0.2:443 no ocupa el puerto; cualquier otro listener sí (ss simulado).
( ss() { printf '%s\n' "$SS_FALSO"; }
  libre() { SS_FALSO="$1"; ! puerto_ocupado 443 && ! puerto_escucha 443; }
  ocupado() { SS_FALSO="$1"; puerto_ocupado 443 && puerto_escucha 443; }
  PROXY='LISTEN 0 4096 127.0.0.2:443 0.0.0.0:* users:(("outbound-proxy",pid=1834,fd=7))'
  libre "$PROXY" || falla "IT-759: el outbound-proxy en 127.0.0.2 no debía ocupar el 443"
  libre "" || falla "IT-759: sin listeners el 443 está libre"
  libre 'LISTEN 0 4096 127.0.0.2:443 0.0.0.0:*' || falla "IT-759: 127.0.0.2 sin proceso visible no debía ocupar el 443"
  ocupado 'LISTEN 0 511 0.0.0.0:443 0.0.0.0:* users:(("nginx",pid=9,fd=6))' || falla "IT-759: un listener real en 0.0.0.0:443 debe ocupar el puerto"
  ocupado 'LISTEN 0 511 *:443 *:* users:(("caddy",pid=9,fd=6))' || falla "IT-759: un listener real en *:443 debe ocupar el puerto"
  ocupado 'LISTEN 0 511 127.0.0.1:443 0.0.0.0:*' || falla "IT-759: 127.0.0.1:443 debe ocupar el puerto"
  ocupado 'LISTEN 0 511 127.0.0.2:443 0.0.0.0:* users:(("apache2",pid=9,fd=6))' || falla "IT-759: otro proceso en 127.0.0.2 debe ocupar el puerto"
  ocupado "$PROXY"$'\n''LISTEN 0 511 0.0.0.0:443 0.0.0.0:* users:(("nginx",pid=9,fd=6))' || falla "IT-759: el proxy no debe esconder a un listener real"
)
pasa "IT-759 puerto_ocupado/puerto_escucha: solo se descuenta el outbound-proxy en 127.0.0.2; todo listener real sigue negando"
# IT-759: sin PLATAFORMA_CENTRAL_BIND el Caddyfile renderizado es idéntico al de siempre; con ella solo se añade default_bind.
( die() { falla "$*"; }; unset PLATAFORMA_CENTRAL_BIND
  base="$(llenar "$INST/central/plantillas/Caddyfile" DOMINIO=d.test TLS=internal PUERTO=5080)"
  [ "$(ligar_caddyfile "$base")" = "$base" ] || falla "IT-759: sin la variable el Caddyfile debe quedar idéntico"
  con="$(PLATAFORMA_CENTRAL_BIND=127.0.0.1 ligar_caddyfile "$base")"
  [ "$(diff <(printf '%s\n' "$base") <(printf '%s\n' "$con") | grep -c '^[<>]')" = 1 ] && grep -qx $'\tdefault_bind 127.0.0.1' <<< "$con" || falla "IT-759: con la variable solo debe añadirse default_bind"
  ( PLATAFORMA_CENTRAL_BIND='1.2.3.4;x' ligar_caddyfile "$base" ) > /dev/null 2>&1 && falla "IT-759: una IP inválida debe negarse"
  true
)
pasa "IT-759 Caddyfile: idéntico sin PLATAFORMA_CENTRAL_BIND; con ella solo agrega default_bind"
# IT-759b: Caddy propio en 127.0.0.1:443 + outbound-proxy en 127.0.0.2:443 no es «otro proceso» (instalar.sh: grep -vx caddy sobre procesos_en_puerto).
( ss() { printf '%s\n' "$SS_FALSO"; }
  C1='LISTEN 0 4096 127.0.0.1:443 0.0.0.0:* users:(("caddy",pid=5,fd=3))'
  P2='LISTEN 0 4096 127.0.0.2:443 0.0.0.0:* users:(("outbound-proxy",pid=1834,fd=7))'
  SS_FALSO="$C1"$'\n'"$P2"; otros="$(procesos_en_puerto 443 | grep -vx caddy || true)"
  [ -z "$otros" ] || falla "IT-759b: Caddy propio más el outbound-proxy no es otro proceso (salió: $otros)"
  SS_FALSO="$C1"$'\n''LISTEN 0 4096 127.0.0.2:443 0.0.0.0:* users:(("nginx",pid=9,fd=6))'; otros="$(procesos_en_puerto 443 | grep -vx caddy || true)"
  [ "$otros" = nginx ] || falla "IT-759b: otro proceso en 127.0.0.2 sí cuenta"
  SS_FALSO="$C1"$'\n''LISTEN 0 4096 0.0.0.0:443 0.0.0.0:* users:(("outbound-proxy",pid=9,fd=6))'; otros="$(procesos_en_puerto 443 | grep -vx caddy || true)"
  [ "$otros" = outbound-proxy ] || falla "IT-759b: el nombre outbound-proxy en otra IP sí cuenta"
)
pasa "IT-759b procesos_en_puerto: Caddy propio + proxy del runner no es otro proceso; cualquier otro sí"
[ "$SOLO_SINTAXIS" = 0 ] || { echo "Solo sintaxis y funciones puras: listo."; exit 0; }

# ---------------------------------------------------------------- el entorno desechable
[ -n "$PAQUETE_TAR" ] && [ -f "$PAQUETE_TAR" ] || { echo "Falta --paquete <tar.gz del central>" >&2; exit 2; }
[ "$(uname -s)" = Linux ] && [ -d /run/systemd/system ] && [ "$(id -u)" -eq 0 ] || { echo "Hace falta Linux con systemd y administrador (la VM del runner)." >&2; exit 2; }
{ [ "${GITHUB_ACTIONS:-}" = true ] || [ "${PLATAFORMA_VM_DESECHABLE:-}" = 1 ]; } || { echo "Esta prueba instala servicios de verdad: use la VM del runner o PLATAFORMA_VM_DESECHABLE=1." >&2; exit 2; }
SV="prueba-central"; C="/opt/prueba-central"; DOM="central.prueba.test"; BD="central"
DOM2="central2.prueba.test"   # IT-1263: el nombre al que se cambia al repetir
[ ! -e "$C" ] && [ ! -e "/etc/systemd/system/$SV.service" ] && ! getent passwd "$SV" > /dev/null || { echo "Ya hay una instalación '$SV': no se pisa." >&2; exit 2; }
for p in 80 443 3306 5080; do puerto_ocupado "$p" && { echo "El puerto $p está ocupado: esta prueba necesita la máquina libre." >&2; exit 2; }; done
# Dependencias del sistema de MySQL: solo aquí, en la VM desechable (el instalador no instala paquetes).
# El MySQL genérico enlaza libaio.so.1 y libnuma.so.1; en Ubuntu 24.04 o más nuevo libaio1t64 entrega libaio.so.1t64 y el enlace lo crea el instalador (IT-1269).
if command -v apt-get > /dev/null; then
  paquetes=()
  hay_biblioteca libaio.so.1 || { if apt-cache show libaio1t64 > /dev/null 2>&1; then paquetes+=(libaio1t64); else paquetes+=(libaio1); fi; }
  hay_biblioteca libnuma.so.1 || paquetes+=(libnuma1)
  if [ ${#paquetes[@]} -gt 0 ]; then
    echo "apt-get: instalando ${paquetes[*]}"
    DEBIAN_FRONTEND=noninteractive apt-get update -qq || falla "apt-get update falló: no se pueden instalar las bibliotecas de MySQL de prueba"
    if ! DEBIAN_FRONTEND=noninteractive apt-get install -y "${paquetes[@]}" > "$T/apt.txt" 2>&1; then tail -5 "$T/apt.txt" >&2; falla "apt-get install falló (${paquetes[*]})"; fi
    tail -5 "$T/apt.txt"
    ldconfig
  fi
  hay_biblioteca libnuma.so.1 || falla "falta la biblioteca libnuma.so.1 después de preparar la VM"
  hay_biblioteca libaio.so.1 || hay_biblioteca libaio.so.1t64 || falla "no hay libaio.so.1 ni libaio.so.1t64 después de preparar la VM"
fi
# IT-1269: donde el paquete trae libaio.so.1t64 (Ubuntu 24.04 o más nuevo), el enlace libaio.so.1 lo crea el instalador, no esta preparación.
LIBAIO=/usr/lib/x86_64-linux-gnu/libaio.so.1
if [ -e "${LIBAIO}t64" ]; then { [ ! -e "$LIBAIO" ] && [ ! -L "$LIBAIO" ]; } || falla "AC-1269: $LIBAIO ya existe antes de instalar"; fi
enlace_libaio() {  # después de instalar
  [ -e "${LIBAIO}t64" ] || return 0
  [ "$(readlink "$LIBAIO")" = libaio.so.1t64 ] || falla "AC-1269: el instalador debía crear $LIBAIO -> libaio.so.1t64"
  pasa "AC-1269 el instalador creó el enlace libaio.so.1 -> libaio.so.1t64"
}
mkdir "$T/pq"; tar -xzf "$PAQUETE_TAR" -C "$T/pq"; PKG="$(find "$T/pq" -mindepth 1 -maxdepth 1 -type d | head -1)"
[ -x "$PKG/instalar.sh" ] || falla "el paquete no trae instalar.sh"
openssl req -x509 -newkey rsa:2048 -nodes -keyout "$T/c.llave" -out "$T/c.crt" -days 2 -subj "/CN=$DOM" -addext "subjectAltName=DNS:$DOM,DNS:$DOM2" 2> /dev/null
COMUN=(--red publico --carpeta "$C" --nombre-servicio "$SV" --dominio "$DOM" --certificado-archivo "$T/c.crt" --llave-certificado-archivo "$T/c.llave")
MYSQL_PKG="${PLATAFORMA_PAQUETE_MYSQL:-}"; [ -z "$MYSQL_PKG" ] || COMUN+=(--paquete-mysql "$MYSQL_PKG")
NUEVA=(--operador-correo operador@prueba.test --operador-organizacion-nombre "Proveedor de prueba" --admin-correo admin@cliente.test --organizacion "Cliente de prueba")
RC=0
# inst ENTRADA ARGS...: corre el instalador con esa entrada estándar; la salida (la terminal) queda en $T/terminal.txt y el código en RC.
inst() { local entrada="$1"; shift; RC=0; printf '%s' "$entrada" | "$PKG/instalar.sh" "${COMUN[@]}" "$@" > "$T/terminal.txt" 2>&1 || RC=$?; }
suma() { ( cd "$1" && find . \( -path ./datos -o -path ./registro -o -path ./descargas -o -path ./mysql -o -path ./caddy-datos \) -prune -o -type f -print0 | LC_ALL=C sort -z | xargs -0 sha256sum | sha256sum | cut -d' ' -f1 ); }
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
trap 'set +e; desmontar; limpieza_basica' EXIT
SSH_ANTES="$( { cat /etc/ssh/sshd_config /etc/ssh/sshd_config.d/* 2> /dev/null || true; } | sha256sum)"

# ---------------------------------------------------------------- negativas (CA-12, segunda mitad, y §10): ninguna crea la carpeta
inst "" "${NUEVA[@]}" --clave-firma generar --certificado-archivo "$T/no-existe.crt"; [ "$RC" -eq 2 ] || falla "uso: un certificado que no existe debe salir con 2 (salió $RC)"
inst "COPIAS HECHAS" --operador-correo o@prueba.test --clave-firma generar; [ "$RC" -eq 2 ] || falla "CA-10 negativa: sin --operador-organizacion-nombre debe salir con 2 (salió $RC)"
inst "COPIAS HECHAS" --operador-correo o@prueba.test --operador-organizacion-nombre X; [ "$RC" -eq 2 ] || falla "negativa: sin --clave-firma debe salir con 2 (salió $RC)"
[ ! -e "$C" ] || falla "negativa: salir con 2 no debe crear la carpeta"
RC=0; env "${F1}${F2}Usuario=x" bash -c 'printf "COPIAS HECHAS" | "$@"' _ "$PKG/instalar.sh" "${COMUN[@]}" "${NUEVA[@]}" --clave-firma generar > "$T/terminal.txt" 2>&1 || RC=$?
[ "$RC" -eq 3 ] && [ ! -e "$C" ] || falla "negativa: con variables fiscales del PAC en el entorno debe salir con 3 sin crear la carpeta (salió $RC)"
pasa "negativa: variables fiscales en el entorno, 3 sin carpeta"
python3 -m http.server 80 --bind 127.0.0.1 > /dev/null 2>&1 & PID_PY=$!
for _ in $(seq 1 20); do puerto_ocupado 80 && break; sleep 0.5; done
inst "COPIAS HECHAS" "${NUEVA[@]}" --clave-firma generar
kill "$PID_PY" 2> /dev/null || true; wait "$PID_PY" 2> /dev/null || true; PID_PY=""
[ "$RC" -eq 3 ] && [ ! -e "$C" ] || falla "negativa: con el 80 ocupado por otro proceso debe salir con 3 sin carpeta (salió $RC)"
pasa "negativa: el 80 ocupado, 3 sin carpeta"
for malo in publica rsa p384; do
  inst "" "${NUEVA[@]}" --clave-firma "archivo:$T/$malo.pem"
  [ "$RC" -eq 3 ] && [ ! -e "$C" ] || falla "CA-5: archivo: con '$malo' debe salir con 3 sin carpeta (salió $RC)"
done
pasa "CA-5 archivo: con pública, RSA y P-384 sale con 3 sin carpeta"
mkdir -p "$T/suc/configuracion"; printf 'SUC_CODIGO=X\n' > "$T/suc/configuracion/parametros-instalacion.env"
RC=0; printf '' | "$PKG/instalar.sh" "${COMUN[@]}" --carpeta "$T/suc" "${NUEVA[@]}" --clave-firma generar > "$T/terminal.txt" 2>&1 || RC=$?
[ "$RC" -eq 3 ] && [ ! -e "$T/suc/servidor" ] || falla "CA-12: el central sobre una carpeta con SUC_CODIGO= debe salir con 3 sin cambios (salió $RC)"
pasa "CA-12 el central se niega sobre una carpeta de sucursal"

# ---------------------------------------------------------------- CA-1 y CA-6: instalación nueva, con la lista de procesos muestreada
( while :; do ps -eo args >> "$T/ps.txt"; sleep 0.2; done ) &
SAMP=$!
inst "COPIAS HECHAS
" "${NUEVA[@]}" --clave-firma generar
kill "$SAMP" 2> /dev/null || true; wait "$SAMP" 2> /dev/null || true; SAMP=""
if [ "$RC" -ne 4 ]; then cat "$T/terminal.txt" >&2; falla "CA-1: la instalación nueva debía salir con 4 (certificado de prueba) y salió $RC"; fi
grep -q 'Certificado de PRUEBA' "$T/terminal.txt" || falla "CA-1: falta el aviso del certificado de prueba"
enlace_libaio
cp "$T/terminal.txt" "$T/terminal-nueva.txt"
VER="curl -sk --max-time 15 --resolve $DOM:443:127.0.0.1"
code() { $VER -o "$T/cuerpo.txt" -w '%{http_code}' "https://$DOM$1"; }
[ "$(code /api/v1/salud)" = 200 ] && grep -q '"modo":"central"' "$T/cuerpo.txt" || falla "CA-1: /api/v1/salud debía dar 200 con modo=central"
[ "$(code /)" = 200 ] && grep -qi '<html' "$T/cuerpo.txt" || falla "CA-1: / debía devolver index.html"
[ "$(code /una/ruta)" = 200 ] && grep -qi '<html' "$T/cuerpo.txt" || falla "CA-1: /una/ruta debía devolver index.html"
[ "$(code /api/x)" = 404 ] || falla "CA-1: /api/x debía dar 404 (dio $(code /api/x))"
CAB="$($VER -I "https://$DOM/")"; grep -qi '^strict-transport-security:' <<< "$CAB" || falla "CA-1: falta HSTS"
REDIR="$(curl -s --max-time 15 --resolve "$DOM:80:127.0.0.1" -D - -o /dev/null "http://$DOM/x" || true)"
# Caddy: "redir ... permanent" responde 301 (redirección permanente); se acepta también 308.
{ grep -qE '^HTTP/[0-9.]+ (301|308)' <<< "$REDIR" && grep -qiF -- "location: https://$DOM/x" <<< "$REDIR"; } || falla "CA-1: el 80 debía redirigir de forma permanente a https. Respuesta real: $REDIR"
# A-B4a: el instalador no deja copias del paquete en /tmp (la copia es de /tmp/tmp.XXXX y lleva instalar.sh).
[ -z "$(find /var/tmp -mindepth 2 -maxdepth 2 -name instalar.sh -path '/var/tmp/plataforma-paquete.*' -print -quit 2> /dev/null)" ] || falla "A-B4a: quedó una copia del paquete en /var/tmp tras instalar"
pasa "CA-1 instalación nueva: 4, salud 200 modo=central, portal, 404 de /api/x, HSTS y redirección"

SEC="$C/secretos"; ENT="$C/configuracion/servidor.env"
secretos=("$(cat "$SEC/mysql-aplicacion.clave")" "$(cat "$SEC/mysql-migracion.clave")" "$(cat "$SEC/mysql-administrador.clave")"
          "$(sed -n 's/^Plataforma__Portal__LlaveDeSecretos=//p' "$ENT")" "$(sed -n 's/^Plataforma__Portal__ClaveAdicional=//p' "$ENT")")
for s in "${secretos[@]}"; do
  [ ${#s} -ge 32 ] || falla "CA-6: un secreto esperado no se generó"
  ! grep -qF -- "$s" "$T/ps.txt" || falla "CA-6: un secreto apareció en la lista de procesos"
done
[ "$(wc -l < "$T/ps.txt")" -gt 50 ] || falla "CA-6: el muestreo de procesos no tomó datos"
pasa "CA-6 ps -eo args cada 0.2 s sin contraseñas ni llaves ($(wc -l < "$T/ps.txt") líneas)"
if command -v gitleaks > /dev/null; then
  mkdir "$T/gl"; for d in configuracion pki lib plantillas; do cp -a "$C/$d" "$T/gl/$d"; done; rm -f "$T/gl/configuracion/servidor.env"
  gitleaks detect --no-git --source "$T/gl" --no-banner --redact > /dev/null 2>&1 || falla "CA-6: gitleaks encontró algo en la carpeta (sin secretos/ ni servidor.env)"
  pasa "CA-6 gitleaks sin hallazgos"
else echo "OMITE  CA-6 gitleaks: no está instalado aquí (la CI lo corre sobre el paquete)"; fi
for d in "$C" "$SEC" "$C/configuracion" "$C/pki"; do [ "$(stat -c %U "$d")" = root ] || falla "revisión 3: $d debe ser de root"; done
for f in "$C"/*; do [ "${f##*/}" = caddy-datos ] || [ "$(stat -c %U "$f")" = root ] || falla "revisión 3: $f debe ser de root"; done
[ -z "$(find "$SEC/firma" -maxdepth 1 -name '.*' ! -name . ! -name ..)" ] && [ -z "$(find "$SEC" -maxdepth 1 -name '.firma*')" ] || falla "revisión 1: quedó un temporal de la clave de firma"
[ "$(stat -c %U "$C/instalar.sh" "$C/descargas.txt")" = "$(printf 'root\nroot')" ] || falla "revisión 3: los archivos de primer nivel deben ser de root"
[ "$(stat -c '%a %U' "$ENT")" = "600 root" ] || falla "CA-7: servidor.env debe ser 600 de root (es $(stat -c '%a %U' "$ENT"))"

# ---------------------------------------------------------------- CA-3
solo_local() { local l; l="$(ss -ltnH | awk '{print $4}' | grep -E ":$1\$" || true)"; [ -n "$l" ] && ! grep -qv '^127\.0\.0\.1:' <<< "$l"; }
solo_local 3306 || falla "CA-3: MySQL debe escuchar solo en 127.0.0.1"
solo_local 5080 || falla "CA-3: Kestrel debe escuchar solo en 127.0.0.1"
for p in 80 443; do escucha="$(ss -ltnpH "sport = :$p" || true)"; grep -q caddy <<< "$escucha" || falla "CA-3: Caddy debe escuchar en el $p"; done
UFW="$(ufw status 2> /dev/null || true)"
if grep -q '^Status: active' <<< "$UFW"; then
  while read -r regla; do
    case "$regla" in 22|22/tcp|80/tcp|443/tcp|OpenSSH|"OpenSSH (v6)"|"22/tcp (v6)"|"80/tcp (v6)"|"443/tcp (v6)") ;; *) falla "CA-3: ufw admite algo más que 80, 443 y SSH: $regla";; esac
  done < <(awk '/ALLOW/{ sub(/[ \t]+ALLOW.*/, ""); print }' <<< "$UFW")
fi
[ "$( { cat /etc/ssh/sshd_config /etc/ssh/sshd_config.d/* 2> /dev/null || true; } | sha256sum)" = "$SSH_ANTES" ] || falla "CA-3: sshd_config cambió"
pasa "CA-3 solo 127.0.0.1 para MySQL y Kestrel, Caddy en 80 y 443, ufw y SSH intactos"

# ---------------------------------------------------------------- IT-735: endurecimiento de las tres unidades
# Puntaje máximo de «systemd-analyze security» (menor = más cerrado) para las tres unidades; EXPOSED empieza en 7.0. Medido en la CI (22.04 y 26.04): servicio 1.8, Caddy 4.9, MySQL 6.8.
EXPOSICION_MAX_CENTRAL="7.0"
dropin="/etc/systemd/system/$SV-caddy.service.d/endurecimiento.conf"; dropin_my="/etc/systemd/system/$SV-mysql.service.d/endurecimiento.conf"
for d in "$dropin" "$dropin_my"; do
  [ -f "$d" ] && [ "$(stat -c '%a %U:%G' "$d")" = "644 root:root" ] || falla "IT-735: falta el drop-in $d o no es 644 de root"
  [ "$(stat -c '%a %U:%G' "$(dirname "$d")")" = "755 root:root" ] || falla "IT-735: $(dirname "$d") debe ser 755 de root"
done
# Las unidades del paquete se escriben una sola vez: el endurecimiento de Caddy y MySQL no está dentro de ellas (nunca se edita la unidad, solo el drop-in).
! grep -q 'ProtectSystem' "/etc/systemd/system/$SV-caddy.service" "/etc/systemd/system/$SV-mysql.service" || falla "IT-735: el endurecimiento debe estar en el drop-in, no en la unidad"
for u in "$SV.service" "$SV-caddy.service" "$SV-mysql.service"; do
  [ "$(systemctl show -p ProtectSystem --value "$u")" = strict ] || falla "IT-735: $u debe tener ProtectSystem=strict (M-2: sin el drop-in, Caddy y MySQL no lo tienen)"
  [ "$(systemctl show -p PrivateDevices --value "$u")" = yes ] || falla "IT-735: $u debe tener PrivateDevices=yes"
done
DI_CADDY="$(systemctl show -p DropInPaths --value "$SV-caddy.service")"; DI_MYSQL="$(systemctl show -p DropInPaths --value "$SV-mysql.service")"
[[ "$DI_CADDY" == *endurecimiento.conf* && "$DI_MYSQL" == *endurecimiento.conf* ]] || falla "IT-735: systemd no cargó los drop-ins"
CAPS="$(systemctl show -p CapabilityBoundingSet --value "$SV-caddy.service")"; { [ "$CAPS" = cap_net_bind_service ] || [ "$CAPS" = 0000000000000400 ]; } || falla "IT-735: Caddy debe quedar solo con CAP_NET_BIND_SERVICE"
# Comprobación sobre el espacio de montajes REAL de cada proceso (nsenter): si no se llega al proceso, la prueba falla, no pasa por vacía.
ns_prueba() {  # unidad, prueba de test(1), ruta: devuelve 0 si la prueba se cumple dentro del servicio
  local pid; pid="$(systemctl show -p MainPID --value "$1")"
  [ -n "$pid" ] && [ "$pid" -gt 1 ] && [ -d "/proc/$pid" ] || falla "IT-735: $1 no tiene proceso principal para comprobar su espacio de montajes"
  if [ "$2" = -w ]; then
    # Escritura REAL, no test -w: en Ubuntu 26.04 test es el de uutils y para root dice «sí» sin mirar el montaje de solo lectura (EROFS).
    nsenter -t "$pid" -m -- sh -c 'if [ -d "$1" ]; then f="$1/.it735-prueba.$$"; : > "$f" && rm -f "$f"; else : >> "$1"; fi' _ "$3" 2> /dev/null
  else
    nsenter -t "$pid" -m -- test "$2" "$3"
  fi
}
# Diagnóstico para el log: lo que systemd dice y lo que ve el proceso (si algo falla abajo, esto explica por qué).
for u in "$SV.service" "$SV-mysql.service" "$SV-caddy.service"; do
  echo "DIAG IT-735 $u: $(systemctl show -p ProtectSystem -p ReadWritePaths -p MainPID "$u" | tr '\n' ' ')"
  echo "DIAG IT-735 $u: $(grep -c . "/proc/$(systemctl show -p MainPID --value "$u")/mountinfo" 2> /dev/null || echo sin-mountinfo) montajes; $(grep -E ' (/|/opt|/opt/prueba-central[^ ]*) ' "/proc/$(systemctl show -p MainPID --value "$u")/mountinfo" 2> /dev/null | awk '{print $5" "$6}' | head -6 | tr '\n' ';')"
done
ns_prueba "$SV.service" -w /tmp || falla "IT-735: el servicio debe poder escribir su /tmp privado (control: si esto falla, nsenter no entró al servicio)"
ns_prueba "$SV.service" -r "$C/servidor" || falla "IT-735: el servicio debe leer su servidor"
! ns_prueba "$SV.service" -w "$C/datos" || falla "IT-735: el servicio no debe poder escribir $C/datos"
! ns_prueba "$SV.service" -w "$C/servidor" || falla "IT-735: el servicio no debe poder escribir $C/servidor"
! ns_prueba "$SV.service" -w /etc || falla "IT-735: el servicio no debe poder escribir /etc (ProtectSystem=strict)"
ns_prueba "$SV-mysql.service" -w "$C/datos/mysql" || falla "IT-735 M-1: MySQL debe poder escribir su carpeta de datos"
ns_prueba "$SV-mysql.service" -w "$C/datos/mysql-error.log" || falla "IT-735 M-1: MySQL debe poder escribir su registro de errores"
! ns_prueba "$SV-mysql.service" -w "$C/mysql" || falla "IT-735: MySQL no debe poder escribir sus programas ($C/mysql)"
! ns_prueba "$SV-mysql.service" -w "$C/secretos" || falla "IT-735: MySQL no debe poder escribir secretos/"
! ns_prueba "$SV-mysql.service" -w /etc || falla "IT-735: MySQL no debe poder escribir /etc"
ns_prueba "$SV-caddy.service" -w "$C/caddy-datos" || falla "IT-735: Caddy debe poder escribir su estado"
! ns_prueba "$SV-caddy.service" -w "$C/pki" || falla "IT-735: Caddy no debe poder escribir pki/"
! ns_prueba "$SV-caddy.service" -w "$C/datos" || falla "IT-735: Caddy no debe poder escribir datos/"
! ns_prueba "$SV-caddy.service" -w /etc || falla "IT-735: Caddy no debe poder escribir /etc"
# M-3: MySQL nuevo arrancó sin red hasta proteger root (lo registra el instalador tras comprobar @@skip_networking=1 y el puerto sin escuchar) y luego volvió a la red local.
grep -q 'MySQL nuevo: arrancó con skip-networking' "$C/registro/instalacion.log" || falla "IT-735 M-3: la instalación nueva no registró el arranque de MySQL sin red"
[ "$(grep -n 'MySQL nuevo: arrancó con skip-networking' "$C/registro/instalacion.log" | wc -l)" -eq 1 ] || falla "IT-735 M-3: el arranque sin red debe registrarse una sola vez"
EXEC_MYSQL="$(systemctl show -p ExecStart --value "$SV-mysql.service")"
[ ! -e "/etc/systemd/system/$SV-mysql.service.d/arranque-nuevo.conf" ] && [[ "$EXEC_MYSQL" != *skip-networking* ]] || falla "IT-735 M-3: MySQL no debe quedarse con --skip-networking (el servidor del central se conecta por 127.0.0.1)"
( umask 077; printf '[client]\nsocket=%s\nuser=root\npassword=%s\n' "$C/datos/mysql/mysql.sock" "$(cat "$C/secretos/mysql-administrador.clave")" > "$T/root.cnf" )
[ "$("$C/mysql/bin/mysql" --defaults-extra-file="$T/root.cnf" -N -e 'SELECT @@skip_networking' 2> /dev/null || echo ERR)" = 0 ] || falla "IT-735 M-3: MySQL quedó con skip_networking activo (o no se pudo leer por el socket)"
# A-2: el puntaje. Informativo mientras EXPOSICION_MAX_CENTRAL esté vacío.
for u in "$SV.service" "$SV-caddy.service" "$SV-mysql.service"; do
  systemd-analyze security --no-pager "$u" > "$T/seg-$u.txt" 2>&1 || true
  echo "MEDICION IT-735 $(grep -o 'Overall exposure level for .*' "$T/seg-$u.txt" | tail -1)"
done
for u in "$SV.service" "$SV-caddy.service" "$SV-mysql.service"; do
  PUNTAJE="$(sed -n 's/.*Overall exposure level for [^:]*: \([0-9][0-9.]*\).*/\1/p' "$T/seg-$u.txt" | tail -1)"
  [ -n "$PUNTAJE" ] || { cat "$T/seg-$u.txt" >&2; falla "A-2: systemd-analyze security no dio un puntaje para $u"; }
  awk -v p="$PUNTAJE" -v m="$EXPOSICION_MAX_CENTRAL" 'BEGIN{exit !(p+0 <= m+0)}' || falla "A-2: la exposición de $u es $PUNTAJE y el máximo es $EXPOSICION_MAX_CENTRAL"
  [ "$u" != "$SV.service" ] || PUNTAJE_SERVICIO="$PUNTAJE"
done
pasa "IT-735 las tres unidades con ProtectSystem=strict, escrituras solo donde deben (nsenter), MySQL nuevo arrancó sin red y volvió a 127.0.0.1; exposición del servicio $PUNTAJE_SERVICIO (máximo $EXPOSICION_MAX_CENTRAL en las tres)"

# ---------------------------------------------------------------- CA-4
CLAVE="$SEC/firma/firma-versiones.pem"
[ "$(stat -c '%a %U' "$CLAVE")" = "400 $SV" ] && [ "$(stat -c '%a %U' "$SEC/firma")" = "700 $SV" ] || falla "CA-4: la clave debe ser 400 y su carpeta 700, del servicio"
! runuser -u nobody -- cat "$CLAVE" > /dev/null 2>&1 || falla "CA-4: otro usuario leyó la clave de firma"
H="$(openssl pkey -in "$CLAVE" -pubout -outform DER | sha256sum | cut -d' ' -f1)"
grep -q "$H" "$T/terminal-nueva.txt" || falla "CA-4: la huella mostrada no es la de openssl"
printf 'datos de prueba' > "$T/datos.bin"
openssl dgst -sha256 -sign "$CLAVE" -out "$T/firma.bin" "$T/datos.bin"
VERIF="$(openssl dgst -sha256 -verify "$C/pki/firma-versiones.pub" -signature "$T/firma.bin" "$T/datos.bin")"; grep -q 'Verified OK' <<< "$VERIF" || falla "CA-4: la pública de pki/ no verifica la firma"
grep -q 'ArchivoDeClaveDeFirma' "$ENT" || falla "CA-4: servidor.env no apunta a la clave de firma"
pasa "CA-4 clave 400 y carpeta 700 del servicio, huella igual a la de openssl, firma verificada con la pública"

# ---------------------------------------------------------------- CA-7
grep -qx 'Plataforma__Migraciones__EjecutarAlArrancar=false' "$ENT" || falla "CA-7: EjecutarAlArrancar debe ser false"
EF="$(systemctl show -p EnvironmentFiles "$SV.service")"; grep -q 'servidor.env' <<< "$EF" && ! grep -q 'migrar.env' <<< "$EF" || falla "CA-7: el servicio no debe cargar migrar.env"
( umask 077; printf '[client]\nhost=127.0.0.1\nport=3306\nuser=central_app\npassword=%s\n' "$(cat "$SEC/mysql-aplicacion.clave")" > "$T/app.cnf" )
MY="$C/mysql/bin/mysql"; [ -x "$MY" ] || MY="$(command -v mysql)"
"$MY" --defaults-extra-file="$T/app.cnf" -e 'SELECT 1' "$BD" > /dev/null 2>&1 || falla "CA-7: central_app no puede conectarse"
for sql in "CREATE TABLE ca7_x (a INT)" "ALTER TABLE core_bitacora ADD COLUMN ca7_x INT" "DROP TABLE core_bitacora" "UPDATE core_bitacora SET id = id" "DELETE FROM core_bitacora"; do
  err="$("$MY" --defaults-extra-file="$T/app.cnf" -e "$sql" "$BD" 2>&1 || true)"
  grep -qi 'denied' <<< "$err" || falla "CA-7: central_app no debía poder: $sql (respuesta: $err)"
done
pasa "CA-7 central_app sin CREATE, ALTER, DROP, UPDATE ni DELETE sobre core_bitacora; el servicio no carga migrar.env"

# ---------------------------------------------------------------- CA-10
journalctl -a --no-pager > "$T/journal.txt" 2>&1 || true
for etiqueta in operador administrador; do
  if [ "$etiqueta" = operador ]; then codigo="$(sed -n 's/.*se muestra una vez): //p' "$T/terminal-nueva.txt" | head -1)"; else codigo="$(sed -n 's/.*se muestra una vez): //p' "$T/terminal-nueva.txt" | sed -n 2p)"; fi
  [ ${#codigo} -ge 8 ] || falla "CA-10: no aparece en la terminal el código de la invitación del $etiqueta"
  ! grep -rqF -- "$codigo" "$C/registro" || falla "CA-10: el código del $etiqueta está en registro/"
  ! grep -qF -- "$codigo" "$T/journal.txt" || falla "CA-10: el código del $etiqueta está en el journal"
done
pasa "CA-10 las dos invitaciones solo en la terminal (ni instalacion.log ni journal)"

# ---------------------------------------------------------------- CA-2
PID_ANTES="$(systemctl show -p MainPID --value "$SV.service")"; PID_CADDY_ANTES="$(systemctl show -p MainPID --value "$SV-caddy.service")"
[ "$PID_CADDY_ANTES" -gt 1 ] || falla "IT-1263 4: Caddy debía estar en marcha antes de repetir"
ANTES="$(suma "$C")"; CLAVE_ANTES="$(sha256sum "$CLAVE")"; ENT_ANTES="$(sha256sum "$ENT" "$SEC/migrar.env")"; LLAVES_ANTES="$(sha256sum "$SEC"/mysql-*.clave)"
inst "" "${NUEVA[@]}" --clave-firma generar
[ "$RC" -eq 4 ] || { cat "$T/terminal.txt" >&2; falla "CA-2: repetir debía salir con 4 y salió $RC"; }
[ "$(suma "$C")" = "$ANTES" ] || falla "CA-2: cambió la suma de los archivos de la carpeta"
[ "$(sha256sum "$CLAVE")" = "$CLAVE_ANTES" ] && [ "$(sha256sum "$ENT" "$SEC/migrar.env")" = "$ENT_ANTES" ] && [ "$(sha256sum "$SEC"/mysql-*.clave)" = "$LLAVES_ANTES" ] \
  || falla "CA-2: cambiaron la clave de firma, las llaves del portal o las contraseñas"
[ "$(systemctl show -p MainPID --value "$SV.service")" = "$PID_ANTES" ] || falla "CA-2: cambió el MainPID del servicio"
[ "$(systemctl show -p MainPID --value "$SV-caddy.service")" = "$PID_CADDY_ANTES" ] || falla "IT-1263 4: repetir sin cambios reinició Caddy (cambió su MainPID)"
pasa "CA-2 repetir con la misma versión no cambia archivos, llaves, clave de firma ni MainPID (tampoco el de Caddy)"

# ---------------------------------------------------------------- IT-1263 criterio 1: repetir con la misma versión y otro --dominio
# salud_de NOMBRE: la salud del central responde por ese nombre. Solo eso distingue el nombre servido (Caddy redirige a https cualquier nombre en el 80).
salud_de() { [ "$(curl -sk --max-time 15 --resolve "$1:443:127.0.0.1" -o "$T/cuerpo.txt" -w '%{http_code}' "https://$1/api/v1/salud" 2> /dev/null || true)" = 200 ] && grep -q '"modo":"central"' "$T/cuerpo.txt"; }
# otro_dominio NUEVO ANTERIOR: repite con --dominio NUEVO; Caddy debe servir NUEVO y dejar de servir ANTERIOR.
otro_dominio() {
  inst "" "${NUEVA[@]}" --clave-firma generar --dominio "$1"
  [ "$RC" -eq 4 ] || { tail -20 "$T/terminal.txt" >&2; falla "IT-1263 1: repetir con --dominio $1 debía salir con 4 y salió $RC"; }
  salud_de "$1" || falla "IT-1263 1: Caddy no sirve el nombre nuevo $1"
  ! salud_de "$2" || falla "IT-1263 1: Caddy sigue sirviendo el nombre anterior $2"
}
salud_de "$DOM" || falla "IT-1263 1: control: $DOM debía responder la salud antes de cambiar"
! salud_de "$DOM2" || falla "IT-1263 1: control: $DOM2 no debía responder la salud antes de cambiar"
otro_dominio "$DOM2" "$DOM"
otro_dominio "$DOM" "$DOM2"
[ "$(suma "$C")" = "$ANTES" ] || falla "IT-1263 1: al volver al nombre original la carpeta debía quedar como antes"
pasa "IT-1263 1 repetir con otro --dominio termina bien y Caddy sirve el nombre nuevo (ida y vuelta)"

# ---------------------------------------------------------------- CA-5: reinstalar, sin copias, reemplazo
for malo in publica rsa p384; do
  inst "" --clave-firma "archivo:$T/$malo.pem"
  [ "$RC" -eq 3 ] && [ "$(suma "$C")" = "$ANTES" ] || falla "CA-5: archivo: con '$malo' sobre lo instalado debe salir con 3 sin cambios (salió $RC)"
done
inst "" --clave-firma "archivo:$T/p256.pem"; [ "$(sha256sum "$CLAVE")" = "$CLAVE_ANTES" ] || falla "CA-5: sin --reemplazar-clave-firma la clave debe conservarse"
rm -f "$C/configuracion/firma-copias-confirmadas"
inst ""; [ "$RC" -eq 4 ] && grep -q 'No se confirmaron las copias' "$T/terminal.txt" || falla "CA-5: sin COPIAS HECHAS debe salir con 4 y avisar (salió $RC)"
inst ""; grep -q 'COPIAS HECHAS' "$T/terminal.txt" && grep -q 'No se confirmaron las copias' "$T/terminal.txt" || falla "CA-5: el aviso debe repetirse en cada corrida"
inst "COPIAS HECHAS
"; [ -e "$C/configuracion/firma-copias-confirmadas" ] || falla "CA-5: con COPIAS HECHAS debe quedar confirmada"
inst "no" --reemplazar-clave-firma --clave-firma "archivo:$T/p256.pem"; [ "$RC" -eq 3 ] && [ "$(sha256sum "$CLAVE")" = "$CLAVE_ANTES" ] || falla "CA-5: un reemplazo sin confirmación debe salir con 3 sin cambios"
inst "REEMPLAZAR
COPIAS HECHAS
" --reemplazar-clave-firma --clave-firma "archivo:$T/p256.pem"
[ "$(huella_firma "$CLAVE")" = "$(huella_firma "$T/p256.pem")" ] && ls "$SEC"/firma/anterior-*.pem > /dev/null 2>&1 || falla "CA-5: el reemplazo confirmado debe poner la clave nueva y guardar la anterior"
[ "$(stat -c '%a' "$CLAVE")" = 400 ] || falla "CA-5: la clave reemplazada debe quedar en 400"
mv "$CLAVE" "$CLAVE.bak"; ln -s "$T/victima" "$CLAVE"
inst "REEMPLAZAR
COPIAS HECHAS
" --reemplazar-clave-firma --clave-firma generar
[ "$RC" -ne 0 ] && [ "$RC" -ne 4 ] && [ ! -e "$T/victima" ] || falla "revisión 1: con la clave como enlace simbólico debe fallar sin escribir al destino (salió $RC)"
rm -f "$CLAVE"; mv "$CLAVE.bak" "$CLAVE"
pasa "CA-5 conserva la clave, repite el aviso sin COPIAS HECHAS y solo reemplaza con confirmación"

# ---------------------------------------------------------------- CA-12, primera mitad: el instalador de sucursal sobre la carpeta del central
mkdir "$T/suc-pkg"; cp -a "$INST/linux/." "$T/suc-pkg/"; mkdir "$T/suc-pkg/servidor" "$T/suc-pkg/wwwroot" "$T/suc-pkg/migraciones"; echo 0.0.0 > "$T/suc-pkg/VERSION"
"$INST/comun/huella.sh" "$T/suc-pkg" --escribir > /dev/null
ANTES_SUC="$(suma "$C")"
RC=0; "$T/suc-pkg/instalar.sh" --sucursal-nombre S --sucursal-codigo S1 --direccion localhost --organizacion O --razon-social R --identificador-fiscal XAXX010101000 \
  --zona-horaria America/Mexico_City --precios-con-impuesto si --admin-nombre-acceso a --admin-nombre A --primera-pc-nombre P --primera-pc-tipo caja --modo 1 --carpeta "$C" \
  < /dev/null > "$T/terminal.txt" 2>&1 || RC=$?
[ "$RC" -eq 3 ] && [ "$(suma "$C")" = "$ANTES_SUC" ] || { cat "$T/terminal.txt" >&2; falla "CA-12: el instalador de sucursal sobre el central debe salir con 3 sin cambios (salió $RC)"; }
pasa "CA-12 el instalador de sucursal se niega sobre la carpeta del central"

# ---------------------------------------------------------------- clave de firma «ninguna»: instalación nueva aparte
if [ -z "$MYSQL_PKG" ]; then ls "$C"/descargas/mysql-*.tar.xz > /dev/null 2>&1 && { cp "$C"/descargas/mysql-*.tar.xz "$T/"; MYSQL_PKG="$(ls "$T"/mysql-*.tar.xz | head -1)"; COMUN+=(--paquete-mysql "$MYSQL_PKG"); }; fi
desmontar
inst "" "${NUEVA[@]}" --clave-firma ninguna
[ "$RC" -eq 4 ] && ! [ -e "$C/secretos/firma/firma-versiones.pem" ] && grep -q 'Sin clave de firma' "$T/terminal.txt" || { cat "$T/terminal.txt" >&2; falla "CA-5: ninguna debe salir con 4 y no crear clave (salió $RC)"; }
pasa "CA-5 --clave-firma ninguna sale con 4 y no deja clave"
echo "Todas las pruebas de IT-715 pasaron."
