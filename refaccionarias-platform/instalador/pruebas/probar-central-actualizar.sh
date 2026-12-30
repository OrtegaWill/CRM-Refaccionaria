#!/usr/bin/env bash
# IT-716 (SPEC-INS-002 §4.1 punto 1, CA-2 después de actualizar y CA-8): actualiza el central de verdad con paquetes derivados del que arma el empaquetador.
# Cambia el sistema (usuarios, unidades de systemd, MySQL, Caddy, cortafuegos): corre SOLO en una máquina desechable, la VM del runner.
# Uso (como administrador): probar-central-actualizar.sh --paquete <plataforma-central-*.tar.gz>     [--solo-sintaxis: nada de lo anterior]
# Se niega a correr si encuentra ya una instalación con el nombre de prueba, o si la máquina no parece desechable
# (GITHUB_ACTIONS=true o PLATAFORMA_VM_DESECHABLE=1). Entorno opcional: PLATAFORMA_PAQUETE_MYSQL (archivo de MySQL ya bajado).
# Las versiones 2 a 8 se derivan del paquete: copiar, cambiar VERSION, agregar migraciones/core/91xx_*.sql y recalcular la huella.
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

# ---------------------------------------------------------------- sintaxis, shellcheck, textos prohibidos y funciones puras (corren en cualquier sistema)
for f in "$INST/central/lib/actualizar.sh" "$AQUI/probar-central-actualizar.sh"; do bash -n "$f" || falla "bash -n $f"; done
if command -v shellcheck > /dev/null; then
  shellcheck --severity=warning --exclude=SC1091,SC2034,SC2086,SC2155 -x "$INST/central/lib/actualizar.sh" "$AQUI/probar-central-actualizar.sh" || falla "shellcheck"
  pasa "11 shellcheck limpio"
else echo "OMITE  11 shellcheck: no está instalado aquí (la CI lo corre)"; fi
pasa "11 bash -n limpio"
P1="PRIVATE"; P2=" KEY"; F1="Plataforma__Fiscal__"; F2="CfdiExpress__"
if find "$INST/central" -type f ! -name empaquetar-central.sh ! -name .DS_Store -print0 | xargs -0 grep -In -e "$P1$P2" -e "$F1$F2"; then
  falla "DEC-265: un guion de central/ escribe un texto exento solo para comun.sh y cifrado.sh"
fi
pasa "11 DEC-265 sin textos de llaves ni de variables fiscales en central/"

T="$(mktemp -d)"; chmod 700 "$T"
PID_SAMP=""; PID_BG=""; MONTADO=""
limpieza_basica() {
  [ -z "$PID_SAMP" ] || kill "$PID_SAMP" 2> /dev/null || true
  [ -z "$PID_BG" ] || kill "$PID_BG" 2> /dev/null || true
  [ -z "$MONTADO" ] || umount "$MONTADO" 2> /dev/null || true
  rm -rf "$T"
}
trap limpieza_basica EXIT
# shellcheck source=../linux/lib/comun.sh
. "$INST/linux/lib/comun.sh"
# shellcheck source=../central/lib/central.sh
. "$INST/central/lib/central.sh"
# shellcheck source=../central/lib/actualizar.sh
. "$INST/central/lib/actualizar.sh"
# El archivo de parámetros se escribe con el mismo texto, byte a byte, que instalar.sh (si no, CA-2 cambiaría la suma en cada corrida).
RED=publico; IP_CENTRAL=""; SERVICIO=s1; BASE=b1; DOMINIO=d.test; CORREO_CERT=c@d.co; CERT_MODO=acme; PUERTO_INTERNO=5080; MYSQL_MODO=instalar; MYSQL_ANF=127.0.0.1
MYSQL_PUERTO=3306; RESP_DESTINO=/x; RESP_HORA=02:00; RESP_DIAS=14
orig="$(sed -n '/^escribir_si_cambia "\$PARAMETROS" 600 root:root "ROL=central/,/|| true$/p' "$INST/central/instalar.sh" | sed '1s/^.*root:root "//; $s/" || true$//')"
[ -n "$orig" ] || falla "no se encontró el texto de los parámetros en instalar.sh"
esperado="$(eval "printf '%s' \"$orig\"")"
[ "$(act_texto_parametros)" = "$esperado" ] || falla "act_texto_parametros difiere del texto que escribe instalar.sh"
[ "$(act_texto_parametros | head -1)" = "ROL=central" ] && [ "$(act_texto_parametros | wc -l)" -eq 14 ] || falla "act_texto_parametros: forma inesperada"
pasa "1 los parámetros se escriben con el mismo texto que instalar.sh"
# Estáticas (revisión ciclo 1): se verifica que el servicio se detuvo antes de volcar y que el centinela se escribe antes que la marca.
grep -q '! systemctl is-active --quiet "\$UNIDAD" || die "No se pudo detener' "$INST/central/lib/actualizar.sh" || falla "actualizar.sh debe comprobar que el servicio se detuvo antes de volcar"
[ "$(grep -n 'act_poner "\$CARPETA/HUELLA" "actualizacion-en-curso"' "$INST/central/lib/actualizar.sh" | head -1 | cut -d: -f1)" -lt "$(grep -n 'act_poner "\$MARCA"' "$INST/central/lib/actualizar.sh" | head -1 | cut -d: -f1)" ] || falla "actualizar.sh: el centinela debe escribirse antes que la marca"
pasa "1 comprobaciones estáticas: parada verificada y centinela antes que la marca"
# IT-731 (B3, A-B3): el respaldo previo de la marca solo puede ser <respaldos>/<fecha>-<hora>-v<versión>.sql.gz.
RESP=/x/respaldos
act_respaldo_valido "$RESP/20261218-101010-v1.2.3-b.sql.gz" || falla "A-B3: un respaldo previo legítimo debía aceptarse"
for malo in /etc/passwd "$RESP/../../etc/passwd" "$RESP/20261218-101010-v1.sql.gz/../../x" "$RESP/a/20261218-101010-v1.sql.gz" "$RESP/20261218-101010-v1..2.sql.gz" \
            "$RESP/passwd" "$RESP/-20261218-101010-v1.sql.gz" "/x/respaldos2/20261218-101010-v1.sql.gz" ""; do
  ! act_respaldo_valido "$malo" || falla "A-B3: debía rechazarse el respaldo previo '$malo'"
done
pasa "A-B3 act_respaldo_valido acepta solo <respaldos>/<fecha>-<hora>-v<versión>.sql.gz"
[ "$SOLO_SINTAXIS" = 0 ] || { echo "Solo sintaxis y funciones puras: listo."; exit 0; }

# ---------------------------------------------------------------- el entorno desechable
[ -n "$PAQUETE_TAR" ] && [ -f "$PAQUETE_TAR" ] || { echo "Falta --paquete <tar.gz del central>" >&2; exit 2; }
[ "$(uname -s)" = Linux ] && [ -d /run/systemd/system ] && [ "$(id -u)" -eq 0 ] || { echo "Hace falta Linux con systemd y administrador (la VM del runner)." >&2; exit 2; }
{ [ "${GITHUB_ACTIONS:-}" = true ] || [ "${PLATAFORMA_VM_DESECHABLE:-}" = 1 ]; } || { echo "Esta prueba instala servicios de verdad: use la VM del runner (GITHUB_ACTIONS=true) o PLATAFORMA_VM_DESECHABLE=1." >&2; exit 2; }
SV="prueba-central"; C="/opt/prueba-central"; DOM="central.prueba.test"; BD="central"
[ ! -e "$C" ] && [ ! -e "/etc/systemd/system/$SV.service" ] && ! getent passwd "$SV" > /dev/null || { echo "Ya hay una instalación '$SV': no se pisa." >&2; exit 2; }
for p in 80 443 3306 5080; do puerto_ocupado "$p" && { echo "El puerto $p está ocupado: esta prueba necesita la máquina libre." >&2; exit 2; }; done
# ldconfig indexa por el SONAME del archivo real, no por el nombre de un enlace: se mira también el directorio (el cargador sí lo encuentra por nombre).
BIBDIRS="/usr/lib/x86_64-linux-gnu /lib/x86_64-linux-gnu /usr/lib64 /usr/lib"
hay_biblioteca() {  # NOMBRE (libaio.so.1)
  local d b; b="$(ldconfig -p 2> /dev/null || true)"
  grep -qF "$1 " <<< "$b" && return 0
  for d in $BIBDIRS; do [ -e "$d/$1" ] && return 0; done
  return 1
}
# Dependencias del sistema de MySQL: solo aquí, en la VM desechable (el instalador no instala paquetes). Si no se instalan, es falla.
if command -v apt-get > /dev/null; then
  paquetes=()
  hay_biblioteca libaio.so.1 || { if apt-cache show libaio1t64 > /dev/null 2>&1; then paquetes+=(libaio1t64); else paquetes+=(libaio1); fi; }
  hay_biblioteca libnuma.so.1 || paquetes+=(libnuma1)
  if [ ${#paquetes[@]} -gt 0 ]; then
    echo "apt-get: instalando ${paquetes[*]}"
    DEBIAN_FRONTEND=noninteractive apt-get update -qq > "$T/apt.txt" 2>&1 || { tail -5 "$T/apt.txt" >&2; falla "apt-get update falló"; }
    DEBIAN_FRONTEND=noninteractive apt-get install -y "${paquetes[@]}" > "$T/apt.txt" 2>&1 || { tail -5 "$T/apt.txt" >&2; falla "apt-get install ${paquetes[*]} falló"; }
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
mkdir "$T/pq"; tar -xzf "$PAQUETE_TAR" -C "$T/pq"; PKG1="$(find "$T/pq" -mindepth 1 -maxdepth 1 -type d | head -1)"
[ -x "$PKG1/instalar.sh" ] && [ -f "$PKG1/lib/actualizar.sh" ] || falla "el paquete no trae instalar.sh y lib/actualizar.sh"
VER1="$(tr -d '[:space:]' < "$PKG1/VERSION")"
openssl req -x509 -newkey rsa:2048 -nodes -keyout "$T/c.llave" -out "$T/c.crt" -days 2 -subj "/CN=$DOM" -addext "subjectAltName=DNS:$DOM" 2> /dev/null
COMUN=(--red publico --carpeta "$C" --nombre-servicio "$SV" --dominio "$DOM" --certificado-archivo "$T/c.crt" --llave-certificado-archivo "$T/c.llave")
MYSQL_PKG="${PLATAFORMA_PAQUETE_MYSQL:-}"; [ -z "$MYSQL_PKG" ] || COMUN+=(--paquete-mysql "$MYSQL_PKG")
NUEVA=(--operador-correo operador@prueba.test --operador-organizacion-nombre "Proveedor de prueba" --admin-correo admin@cliente.test --organizacion "Cliente de prueba")

# variante ORIGEN VERSION SALIDA [archivo=contenido...]: copia el paquete, cambia la versión, agrega migraciones y recalcula la huella.
variante() {
  local origen="$1" version="$2" salida="$3" par; shift 3
  rm -rf "$salida"; mkdir -p "$(dirname "$salida")"; cp -a "$origen" "$salida"
  echo "$version" > "$salida/VERSION"
  for par in "$@"; do printf '%s\n' "${par#*=}" > "$salida/migraciones/core/${par%%=*}"; done
  "$INST/comun/huella.sh" "$salida" --escribir > /dev/null
}
RC=0
# inst PAQUETE ENTRADA ARGS...: corre el instalador de ese paquete con esa entrada estándar; la salida queda en $T/terminal.txt y el código en RC.
inst() { local pq="$1" entrada="$2"; shift 2; RC=0; printf '%s' "$entrada" | "$pq/instalar.sh" "${COMUN[@]}" "$@" > "$T/terminal.txt" 2>&1 || RC=$?; }
espera_rc() { [ "$RC" -eq "$1" ] || { tail -30 "$T/terminal.txt" >&2; falla "$2 (salió $RC y se esperaba $1)"; }; }
suma() { ( cd "$1" && find . \( -path ./datos -o -path ./registro -o -path ./descargas -o -path ./mysql -o -path ./caddy-datos -o -path ./respaldos -o -path ./previa \) -prune -o -type f -print0 | LC_ALL=C sort -z | xargs -0 sha256sum | sha256sum | cut -d' ' -f1 ); }
vh() { printf '%s %s' "$(tr -d '[:space:]' < "$C/VERSION")" "$(tr -d '[:space:]' < "$C/HUELLA")"; }
vh_de() { printf '%s %s' "$(tr -d '[:space:]' < "$1/VERSION")" "$(tr -d '[:space:]' < "$1/HUELLA")"; }
pid_servicio() { systemctl show -p MainPID --value "$SV.service"; }
desmontar() {
  set +e
  systemctl disable --now "$SV-caddy.service" "$SV.service" "$SV-mysql.service" "$SV-respaldo.timer" > /dev/null 2>&1
  rm -f "/etc/systemd/system/$SV.service" "/etc/systemd/system/$SV-caddy.service" "/etc/systemd/system/$SV-mysql.service" "/etc/systemd/system/$SV-respaldo".*
  rm -rf "/etc/systemd/system/$SV-caddy.service.d" "/etc/systemd/system/$SV-mysql.service.d"; systemctl daemon-reload
  if [ -f "$C/configuracion/cortafuegos.abierto" ]; then
    while read -r gestor puerto _; do [ "$gestor" = ufw ] && ufw delete allow "$puerto/tcp" > /dev/null 2>&1; done < "$C/configuracion/cortafuegos.abierto"
  fi
  chattr -i "$C/respaldos" 2> /dev/null
  userdel "$SV" 2> /dev/null; userdel "$SV-db" 2> /dev/null; userdel "$SV-caddy" 2> /dev/null
  rm -rf "$C"
}
trap 'set +e; desmontar; limpieza_basica' EXIT

# Paquetes derivados (v2 a v8) y los datos de la prueba.
PQ="$T/pq-v"
variante "$PKG1" "$VER1-b" "$PQ/v2" "9101_prueba_actualizar.sql=CREATE TABLE core_prueba_actualizar (id INT PRIMARY KEY) ENGINE=InnoDB;"
variante "$PQ/v2" "$VER1-c" "$PQ/v3" "9102_prueba_antes.sql=CREATE TABLE core_prueba_antes (id INT PRIMARY KEY) ENGINE=InnoDB;" "9103_prueba_falla.sql=ESTO NO ES SQL;"
variante "$PQ/v2" "$VER1-d" "$PQ/v4" "9104_prueba_migra_bien.sql=CREATE TABLE core_prueba_migra (id INT PRIMARY KEY) ENGINE=InnoDB;"
echo 'sin portal' > "$PQ/v4/portal/index.html"; "$INST/comun/huella.sh" "$PQ/v4" --escribir > /dev/null
variante "$PQ/v2" "$VER1-e" "$PQ/v5" "9105_prueba_cortada.sql=CREATE TABLE core_prueba_cortada (id INT PRIMARY KEY) ENGINE=InnoDB;" "9106_prueba_lenta.sql=DO SLEEP(60);"
variante "$PQ/v2" "$VER1-f" "$PQ/v6" "9107_prueba_v6.sql=CREATE TABLE core_prueba_v6 (id INT PRIMARY KEY) ENGINE=InnoDB;"
variante "$PQ/v6" "$VER1-g" "$PQ/v7" "9108_prueba_v7.sql=CREATE TABLE core_prueba_v7 (id INT PRIMARY KEY) ENGINE=InnoDB;"
variante "$PQ/v7" "$VER1-h" "$PQ/v8" "9109_prueba_v8.sql=CREATE TABLE core_prueba_v8 (id INT PRIMARY KEY) ENGINE=InnoDB;"
variante "$PKG1" "0.0.0" "$PQ/v0"
for v in 2 3 4 5 6 7 8 0; do [ -x "$PQ/v$v/instalar.sh" ] || falla "no se armó el paquete derivado v$v"; done

# ---------------------------------------------------------------- instalación de v1 (con respaldo remoto en un tmpfs si el paquete trae lib/respaldo-remoto.sh: contrato con IT-717)
REMOTO=0; ARGS_REMOTO=()
if [ -f "$PKG1/lib/respaldo-remoto.sh" ]; then
  REMOTO=1; mkdir "$T/destino"; mount -t tmpfs tmpfs "$T/destino"; MONTADO="$T/destino"
  ARGS_REMOTO=(--respaldo-destino "$T/destino" --respaldo-hora 03:30)
fi
( while :; do ps -eo args >> "$T/ps.txt"; sleep 0.2; done ) &
PID_SAMP=$!
inst "$PKG1" "COPIAS HECHAS
" "${NUEVA[@]}" --clave-firma generar "${ARGS_REMOTO[@]}"
espera_rc 4 "la instalación de v1"
enlace_libaio
SEC="$C/secretos"; ENT="$C/configuracion/servidor.env"; CLAVE="$SEC/firma/firma-versiones.pem"
( umask 077
  printf '[client]\nhost=127.0.0.1\nport=3306\nuser=central_mig\npassword=%s\n' "$(cat "$SEC/mysql-migracion.clave")" > "$T/mig.cnf"
  printf '[client]\nhost=127.0.0.1\nport=3306\nuser=central_app\npassword=%s\n' "$(cat "$SEC/mysql-aplicacion.clave")" > "$T/app.cnf" )
MY="$C/mysql/bin/mysql"; [ -x "$MY" ] || MY="$(command -v mysql)"
mig_sql() { "$MY" --defaults-extra-file="$T/mig.cnf" --default-character-set=utf8mb4 -N -e "$1" "$BD"; }
tabla_existe() { [ -n "$(mig_sql "SHOW TABLES LIKE '$1'")" ]; }
VER="curl -sk --max-time 15 --resolve $DOM:443:127.0.0.1"
code() { $VER -o "$T/cuerpo.txt" -w '%{http_code}' "https://$DOM$1"; }
salud_ok() { [ "$(code /api/v1/salud)" = 200 ] && grep -q '"modo":"central"' "$T/cuerpo.txt"; }
ca7() {  # CA-7 otra vez: central_app no puede crear, alterar, borrar ni tocar la bitácora; sí lee core_migracion
  local sql err
  "$MY" --defaults-extra-file="$T/app.cnf" -e 'SELECT 1' "$BD" > /dev/null 2>&1 || falla "CA-7: central_app no puede conectarse ($1)"
  for sql in "CREATE TABLE ca7_x (a INT)" "ALTER TABLE core_bitacora ADD COLUMN ca7_x INT" "DROP TABLE core_bitacora" "UPDATE core_bitacora SET id = id" "DELETE FROM core_bitacora"; do
    err="$("$MY" --defaults-extra-file="$T/app.cnf" -e "$sql" "$BD" 2>&1 || true)"
    grep -qi 'denied' <<< "$err" || falla "CA-7 ($1): central_app no debía poder: $sql (respuesta: $err)"
  done
  "$MY" --defaults-extra-file="$T/app.cnf" -e 'SELECT COUNT(*) FROM core_migracion' "$BD" > /dev/null 2>&1 || falla "CA-7 ($1): central_app debía poder leer core_migracion"
}
salud_ok || falla "v1: la salud no responde"
H2_PRE="$(vh)"; [ "$H2_PRE" = "$(vh_de "$PKG1")" ] || falla "v1: VERSION y HUELLA no son los del paquete"
if [ "$REMOTO" = 1 ]; then
  systemctl is-enabled --quiet "$SV-respaldo.timer" || falla "10: tras instalar v1 con --respaldo-destino el timer no está habilitado"
  TIMER_ANTES="$(systemctl cat "$SV-respaldo.timer" 2> /dev/null | sha256sum)"
fi

# IT-1263 criterio 5: una instalación anterior a IT-1263 tiene ExecReload en la unidad de Caddy. Se deja así antes de actualizar.
UNIDAD_C="/etc/systemd/system/$SV-caddy.service"
CADDY_BIN="$(sed -n 's/^ExecStart=\([^ ]*\) run .*/\1/p' "$UNIDAD_C")"
[ -x "$CADDY_BIN" ] || falla "IT-1263 5: no se encontró el binario de Caddy en su unidad"
sed -i '/^ExecReload=/d' "$UNIDAD_C"
sed -i "\|^ExecStart=|a ExecReload=$CADDY_BIN reload --config $C/proxy/Caddyfile --adapter caddyfile --force" "$UNIDAD_C"
systemctl daemon-reload
[ "$(grep -c '^ExecReload=' "$UNIDAD_C")" -eq 1 ] || falla "IT-1263 5: no quedó la unidad anterior con ExecReload"
pid_caddy() { systemctl show -p MainPID --value "$SV-caddy.service"; }
PID_CADDY_V1="$(pid_caddy)"

# ---------------------------------------------------------------- 1. Actualización correcta (CA-8): v1 -> v2
PID_ANTES="$(pid_servicio)"
CLAVES_ANTES="$(sha256sum "$CLAVE" "$ENT" "$SEC"/mysql-*.clave | sha256sum)"
PORTAL_ANTES="$(sed -n 's/^Plataforma__Portal__\(LlaveDeSecretos\|ClaveAdicional\)=//p' "$ENT")"
FILAS_ANTES="$(mig_sql "SELECT * FROM core_organizacion ORDER BY 1"; mig_sql "SELECT * FROM core_invitacion ORDER BY 1")"
inst "$PQ/v2" ""
espera_rc 4 "1: la actualización v1 a v2"
cp "$T/terminal.txt" "$T/terminal-v2.txt"
[ "$(vh)" = "$(vh_de "$PQ/v2")" ] || falla "1: VERSION y HUELLA deben ser las de v2 (son $(vh))"
tabla_existe core_prueba_actualizar || falla "1: la migración 9101 no creó core_prueba_actualizar"
[ ! -e "$C/actualizacion-en-curso" ] || falla "1: quedó la marca de actualización"
R1="$(find "$C/respaldos" -maxdepth 1 -type f -name "*-v$VER1.sql.gz" -size +0 -print | head -1)"
[ -n "$R1" ] && gzip -t "$R1" && gunzip -c "$R1" > "$T/r1.sql" && grep -q 'Dump completed' <<< "$(tail -1 "$T/r1.sql")" || falla "1: falta el respaldo previo *-v$VER1.sql.gz completo"
[ "$(stat -c '%a %U' "$C/previa")" = "700 root" ] && [ "$(stat -c '%a %U' "$C/respaldos")" = "700 root" ] || falla "1: previa/ y respaldos/ deben ser 700 de root"
[ "$(pid_servicio)" != "$PID_ANTES" ] || falla "1: el MainPID no cambió: el servicio no se reinició"
salud_ok || falla "1: la salud debía dar 200 con modo=central"
[ "$(code /)" = 200 ] && grep -qi '<html' "$T/cuerpo.txt" || falla "1: / debía devolver index.html"
[ "$(code /una/ruta)" = 200 ] && grep -qi '<html' "$T/cuerpo.txt" || falla "1: /una/ruta debía devolver index.html"
[ "$(sha256sum "$CLAVE" "$ENT" "$SEC"/mysql-*.clave | sha256sum)" = "$CLAVES_ANTES" ] || falla "1: cambiaron la clave de firma, servidor.env o las contraseñas de MySQL"
[ "$(sed -n 's/^Plataforma__Portal__\(LlaveDeSecretos\|ClaveAdicional\)=//p' "$ENT")" = "$PORTAL_ANTES" ] || falla "1: cambiaron las llaves del portal"
[ "$( { mig_sql "SELECT * FROM core_organizacion ORDER BY 1"; mig_sql "SELECT * FROM core_invitacion ORDER BY 1"; } )" = "$FILAS_ANTES" ] || falla "1: cambiaron las filas de core_organizacion o core_invitacion"
! grep -q 'se muestra una vez' "$T/terminal-v2.txt" || falla "1: la actualización mostró un código de invitación"
grep -qx 'Plataforma__Migraciones__EjecutarAlArrancar=false' "$ENT" || falla "1: EjecutarAlArrancar debe seguir en false"
ca7 "tras v2"
! grep -q '^ExecReload=' "$UNIDAD_C" && [ "$(pid_caddy)" != "$PID_CADDY_V1" ] || falla "IT-1263 5: la unidad de Caddy debía quedar sin ExecReload y reiniciada"
pasa "IT-1263 5 una instalación con ExecReload en la unidad de Caddy se actualiza sin error"
pasa "1 v1 a v2: 4, VERSION y HUELLA de v2, tabla creada, respaldo previo completo, previa 700, MainPID nuevo, salud y portal, secretos y filas intactos, CA-7"

# ---------------------------------------------------------------- 2. CA-2 después de actualizar
SUMA_V2="$(suma "$C")"; PID_V2="$(pid_servicio)"; CLAVES_V2="$(sha256sum "$CLAVE" "$ENT" "$SEC"/*.clave "$SEC/migrar.env" | sha256sum)"
inst "$PQ/v2" ""
espera_rc 4 "2: repetir v2"
[ "$(suma "$C")" = "$SUMA_V2" ] || falla "2: repetir v2 cambió la suma de los archivos"
[ "$(sha256sum "$CLAVE" "$ENT" "$SEC"/*.clave "$SEC/migrar.env" | sha256sum)" = "$CLAVES_V2" ] || falla "2: repetir v2 cambió secretos"
[ "$(pid_servicio)" = "$PID_V2" ] || falla "2: repetir v2 cambió el MainPID"
pasa "2 CA-2 repetir v2 sale con 4 sin cambiar suma, secretos ni MainPID"

# ---------------------------------------------------------------- 3. Migración rota (CA-8): v3
mig_sql "INSERT INTO core_prueba_actualizar VALUES (7)"
DROPIN_CADDY="/etc/systemd/system/$SV-caddy.service.d/endurecimiento.conf"; DROPIN_MYSQL="/etc/systemd/system/$SV-mysql.service.d/endurecimiento.conf"
[ -f "$DROPIN_CADDY" ] && [ -f "$DROPIN_MYSQL" ] || falla "IT-735: tras v2 deben existir los drop-ins de Caddy y MySQL"
UNIDADES_V2="$(sha256sum "/etc/systemd/system/$SV.service" "/etc/systemd/system/$SV-caddy.service" "$C/proxy/Caddyfile" "$DROPIN_CADDY" "$DROPIN_MYSQL")"
ANTES_VOLVER="$(find "$C/respaldos" -maxdepth 1 -name '*-antes-de-volver-atras.sql.gz' | wc -l)"
inst "$PQ/v3" ""
kill "$PID_SAMP" 2> /dev/null || true; wait "$PID_SAMP" 2> /dev/null || true; PID_SAMP=""
espera_rc 1 "3: la migración rota"
grep -qi 'restaur' "$T/terminal.txt" || falla "3: el mensaje no dice que restauró"
[ "$(vh)" = "$(vh_de "$PQ/v2")" ] || falla "3: VERSION y HUELLA deben seguir siendo las de v2"
[ "$(suma "$C")" = "$SUMA_V2" ] && [ "$(sha256sum "/etc/systemd/system/$SV.service" "/etc/systemd/system/$SV-caddy.service" "$C/proxy/Caddyfile" "$DROPIN_CADDY" "$DROPIN_MYSQL")" = "$UNIDADES_V2" ] \
  || falla "3: no volvieron la suma, las unidades o el Caddyfile"
! tabla_existe core_prueba_antes || falla "3: core_prueba_antes existe: no se cargó el respaldo previo"
[ "$(mig_sql "SELECT id FROM core_prueba_actualizar")" = 7 ] || falla "3: la fila 7 no sigue"
[ ! -e "$C/actualizacion-en-curso" ] || falla "3: quedó la marca"
systemctl is-active --quiet "$SV.service" && systemctl is-enabled --quiet "$SV.service" || falla "3: el servicio debe estar activo y habilitado"
salud_ok || falla "3: la salud debía dar 200"
ca7 "tras volver atrás"
[ "$(find "$C/respaldos" -maxdepth 1 -name '*-antes-de-volver-atras.sql.gz' | wc -l)" -eq $((ANTES_VOLVER + 1)) ] || falla "3: debía haber un antes-de-volver-atras nuevo"
VA="$(find "$C/respaldos" -maxdepth 1 -name '*-antes-de-volver-atras.sql.gz' -size +0 | LC_ALL=C sort | tail -1)"
gzip -t "$VA" && gunzip -c "$VA" > "$T/va.sql" && grep -q 'core_prueba_antes' "$T/va.sql" && grep -qE "INSERT INTO .core_prueba_actualizar. VALUES \(7\)" "$T/va.sql" || falla "3: el volcado antes-de-volver-atras no trae lo que había (core_prueba_antes y la fila 7)"
rm -rf "$PQ/v3"
pasa "3 v3 con migración rota: 1, restauró, VERSION y HUELLA de v2, suma y unidades iguales, fila 7, un antes-de-volver-atras con la fila 7, CA-7"

# ---------------------------------------------------------------- 4. Verificación fallida: v4
# IT-735 (A-3): una instalación anterior a IT-735 no tiene el drop-in de Caddy. La actualización lo pone y, como la verificación falla, al volver atrás lo QUITA.
rm -f "$DROPIN_CADDY"
# IT-735 (b): y el drop-in de MySQL previo es DISTINTO del que trae el paquete: al volver atrás debe quedar el contenido anterior, no el del paquete.
printf '# previo-distinto-v4\n' >> "$DROPIN_MYSQL"; cp -p "$DROPIN_MYSQL" "$T/dropin-mysql.previo"; systemctl daemon-reload
PID_CADDY_4="$(systemctl show -p MainPID --value "$SV-caddy.service")"; [ "$PID_CADDY_4" -gt 1 ] || falla "IT-735 A-3: Caddy debía estar en marcha antes de v4"
inst "$PQ/v4" ""
espera_rc 1 "4: la verificación fallida"
cmp -s "$DROPIN_MYSQL" "$T/dropin-mysql.previo" && grep -qx '# previo-distinto-v4' "$DROPIN_MYSQL" || falla "IT-735 A-3: al volver atrás debía quedar el drop-in de MySQL anterior (con su línea distinta), no el del paquete"
sed -i '/^# previo-distinto-v4$/d' "$DROPIN_MYSQL"; systemctl daemon-reload
[ ! -e "$DROPIN_CADDY" ] || falla "IT-735 A-3: al volver atrás debía quitarse el drop-in de Caddy que no existía antes de actualizar"
PID_CADDY_4B="$(systemctl show -p MainPID --value "$SV-caddy.service")"
# El proceso de Caddy es nuevo y corre SIN el endurecimiento (la actualización lo reinició con él; solo el volver atrás lo reinició sin él): /etc es escribible dentro de su espacio de montajes.
[ "$PID_CADDY_4B" -gt 1 ] && [ "$PID_CADDY_4B" != "$PID_CADDY_4" ] && nsenter -t "$PID_CADDY_4B" -m -- sh -c ': >> /etc/hostname' 2> /dev/null && systemctl is-active --quiet "$SV-caddy.service" && [ "$(systemctl show -p ProtectSystem --value "$SV-caddy.service")" = no ] || falla "IT-735 A-3: Caddy debe seguir activo y sin el endurecimiento nuevo tras volver atrás"
if ! { [ "$(vh)" = "$(vh_de "$PQ/v2")" ] && [ "$(suma "$C")" = "$SUMA_V2" ]; }; then
  echo "Diagnóstico 4: VERSION+HUELLA ahora='$(vh)' esperado='$(vh_de "$PQ/v2")'; suma ahora=$(suma "$C") esperada=$SUMA_V2; marca=$([ -e "$C/actualizacion-en-curso" ] && echo si || echo no)" >&2
  sed -E 's/(assword|Clave|Llave)[^ ;]*=[^ ;]*/\1=***/g' "$T/terminal.txt" | grep -v '^Dec \|^ \{20,\}' | tail -90 >&2
  ls -l "$C/respaldos" >&2 || true
  echo "Diagnóstico 4: tablas ahora=$(mig_sql "SELECT COUNT(*) FROM information_schema.tables WHERE table_schema=DATABASE()" 2>&1) filas core_migracion=$(mig_sql "SELECT COUNT(*) FROM core_migracion" 2>&1)" >&2
  falla "4: VERSION, HUELLA o suma cambiaron"
fi
! tabla_existe core_prueba_migra || falla "4: core_prueba_migra existe: la base no volvió"
salud_ok || falla "4: la salud debía dar 200"
[ ! -e "$C/actualizacion-en-curso" ] || falla "4: quedó la marca"
rm -rf "$PQ/v4"
pasa "4 v4 con portal sin <html: 1, VERSION de v2, tabla de 9104 inexistente, salud 200, suma igual"

# ---------------------------------------------------------------- 5. Actualización cortada (IT-155): v5
setsid "$PQ/v5/instalar.sh" "${COMUN[@]}" < /dev/null > "$T/terminal-5.txt" 2>&1 &
PID_BG=$!
cortada=0
for _ in $(seq 1 240); do tabla_existe core_prueba_cortada && { cortada=1; break; }; sleep 1; done
[ "$cortada" = 1 ] || { tail -20 "$T/terminal-5.txt" >&2; falla "5: no apareció core_prueba_cortada (la migración 9105 no corrió)"; }
PG="$(ps -o pgid= -p "$(pgrep -o -f "$PQ/v5/instalar.sh")" | tr -d ' ')"
[ -n "$PG" ] && [ "$PG" != "$(ps -o pgid= -p $$ | tr -d ' ')" ] || falla "5: no se encontró el grupo de procesos de la actualización"
kill -9 -- "-$PG" 2> /dev/null || true
pkill -9 -f 'comando.sh migrar' 2> /dev/null || true; pkill -9 -f 'Plataforma.Anfitrion.Central migrar' 2> /dev/null || true
wait "$PID_BG" 2> /dev/null || true; PID_BG=""
[ -f "$C/actualizacion-en-curso" ] || falla "5: debía quedar la marca"
[ "$(tr -d '[:space:]' < "$C/VERSION")" = "$(tr -d '[:space:]' < "$PQ/v2/VERSION")" ] || falla "5: VERSION debía seguir siendo la de v2"
[ "$(tr -d '[:space:]' < "$C/HUELLA")" = actualizacion-en-curso ] || falla "5: HUELLA debía valer actualizacion-en-curso"
SUMA_CORTE="$(suma "$C")"
inst "$PQ/v2" ""
espera_rc 3 "5: repetir con v2 sobre una actualización cortada"
[ -f "$C/actualizacion-en-curso" ] && [ "$(suma "$C")" = "$SUMA_CORTE" ] || falla "5: repetir con v2 no debía cambiar nada, ni la marca"
inst "$PQ/v5" ""
espera_rc 1 "5: repetir con v5 recupera"
grep -q 'cortada' "$T/terminal.txt" || falla "5: el mensaje no dice «cortada»"
! tabla_existe core_prueba_cortada || falla "5: core_prueba_cortada sigue: no se recuperó la base"
[ "$(vh)" = "$(vh_de "$PQ/v2")" ] && [ ! -e "$C/actualizacion-en-curso" ] || falla "5: tras recuperar, VERSION y HUELLA deben ser de v2 y no debe haber marca"
[ -n "$(find "$C/respaldos" -maxdepth 1 -name '*-antes-de-recuperar.sql.gz' -print -quit)" ] || falla "5: falta el antes-de-recuperar"
salud_ok || falla "5: la salud debía dar 200 tras recuperar"
[ "$(suma "$C")" = "$SUMA_V2" ] || falla "5: tras recuperar la suma debe ser la de v2"
rm -rf "$PQ/v5"
pasa "5 v5 cortada con kill -9: marca y centinela; v2 sale con 3 sin cambios; v5 recupera con 1, antes-de-recuperar y salud 200"

# ---------------------------------------------------------------- 8. Negativas
CLAVE_V2="$(sha256sum "$CLAVE")"
inst "$PQ/v6" "REEMPLAZAR
COPIAS HECHAS
" --reemplazar-clave-firma --clave-firma generar
espera_rc 3 "8: --reemplazar-clave-firma al actualizar"
[ "$(sha256sum "$CLAVE")" = "$CLAVE_V2" ] && [ "$(vh)" = "$(vh_de "$PQ/v2")" ] && [ "$(suma "$C")" = "$SUMA_V2" ] || falla "8: cambiaron la clave, VERSION o la suma"
inst "$PQ/v0" ""
espera_rc 3 "8: un paquete más viejo"
[ "$(vh)" = "$(vh_de "$PQ/v2")" ] && [ "$(suma "$C")" = "$SUMA_V2" ] || falla "8: un paquete más viejo cambió algo"
chattr +i "$C/respaldos" || falla "8: chattr +i no funciona en este runner (la prueba no se omite)"
inst "$PQ/v6" ""
chattr -i "$C/respaldos"
espera_rc 1 "8: el respaldo previo no se puede escribir"
[ "$(vh)" = "$(vh_de "$PQ/v2")" ] && [ ! -e "$C/actualizacion-en-curso" ] && [ "$(suma "$C")" = "$SUMA_V2" ] || falla "8: sin respaldo debía quedar todo igual"
for _ in $(seq 1 90); do salud_ok && break; sleep 1; done
if ! { systemctl is-active --quiet "$SV.service" && salud_ok; }; then
  echo "Diagnóstico: is-active=$(systemctl is-active "$SV.service" || true); salud=$(code /api/v1/salud)" >&2
  journalctl -u "$SV.service" -n 20 --no-pager 2> /dev/null | sed -E 's/(assword|Clave|Llave)[^ ;]*=[^ ;]*/\1=***/g' >&2 || true
  tail -10 "$T/terminal.txt" >&2
  falla "8: el servicio debía seguir activo con la salud en 200"
fi
pasa "8 negativas: reemplazar la clave 3, paquete viejo 3, respaldos inmutable 1; nada cambió"

# ---------------------------------------------------------------- 11. IT-731: enlaces, paquete con especiales y respaldo previo de la marca (B1, B2, B3); la instalación sigue en v2
VAC="$(vh)"; SUMA_B="$(suma "$C")"; N_B="$(find "$C/respaldos" -maxdepth 1 -type f | wc -l)"
inalterada() { [ "$(vh)" = "$VAC" ] && [ "$(suma "$C")" = "$SUMA_B" ] && [ ! -e "$C/actualizacion-en-curso" ] && [ "$(find "$C/respaldos" -maxdepth 1 -type f | wc -l)" -eq "$N_B" ]; }
# A-B1: el candado como enlace a un archivo de root: la actualización se niega, el archivo no se toca (ni su contenido ni su modo).
printf 'canario' > "$T/canario-b1"; chmod 644 "$T/canario-b1"; chown root:root "$T/canario-b1"
CAN_B1="$(sha256sum "$T/canario-b1" | cut -d' ' -f1) $(stat -c '%a %U' "$T/canario-b1")"
mv "$C/datos/respaldo.lock" "$T/lock-original"; ln -s "$T/canario-b1" "$C/datos/respaldo.lock"
inst "$PQ/v6" ""
rm -f "$C/datos/respaldo.lock"; mv "$T/lock-original" "$C/datos/respaldo.lock"
espera_rc 3 "A-B1: respaldo.lock como enlace"
grep -q 'enlace simbólico' "$T/terminal.txt" || { tail -5 "$T/terminal.txt" >&2; falla "A-B1: no llegó a la comprobación de enlaces (el mensaje no la menciona)"; }
[ "$(sha256sum "$T/canario-b1" | cut -d' ' -f1) $(stat -c '%a %U' "$T/canario-b1")" = "$CAN_B1" ] || falla "A-B1: el canario cambió: root siguió el enlace de respaldo.lock"
inalterada || falla "A-B1: la actualización cambió algo antes de negarse"
# A-B1: respaldos/ como enlace: se niega y no se cambia el modo ni el dueño del destino del enlace.
mkdir "$T/destino-b1"; chmod 755 "$T/destino-b1"; chown root:root "$T/destino-b1"
mv "$C/respaldos" "$T/respaldos-original"; ln -s "$T/destino-b1" "$C/respaldos"
inst "$PQ/v6" ""
rm -f "$C/respaldos"; mv "$T/respaldos-original" "$C/respaldos"
espera_rc 3 "A-B1: respaldos como enlace"
grep -q 'enlace simbólico' "$T/terminal.txt" || { tail -5 "$T/terminal.txt" >&2; falla "A-B1: respaldos/ no llegó a la comprobación de enlaces"; }
[ "$(stat -c '%a' "$T/destino-b1")" = 755 ] && [ -z "$(find "$T/destino-b1" -mindepth 1 -print -quit)" ] || falla "A-B1: se cambió o escribió el destino del enlace de respaldos/"
inalterada || falla "A-B1: la actualización cambió algo antes de negarse (respaldos como enlace)"
pasa "A-B1 respaldo.lock y respaldos/ como enlace: sale con 3, el canario y el destino del enlace intactos, nada cambió"
# A-B2: un enlace simbólico o un FIFO que la huella no cubre: se niega sin cambiar la instalación.
variante "$PQ/v2" "$VER1-y" "$PQ/vy"; ln -s /etc/passwd "$PQ/vy/servidor/enlace-ajeno"
inst "$PQ/vy" ""
espera_rc 3 "A-B2: paquete con un enlace simbólico"
grep -q 'enlaces o archivos especiales' "$T/terminal.txt" || { tail -5 "$T/terminal.txt" >&2; falla "A-B2: no llegó a la comprobación de especiales (enlace)"; }
inalterada || falla "A-B2: el paquete con un enlace cambió la instalación"
variante "$PQ/v2" "$VER1-z" "$PQ/vz"; mkfifo "$PQ/vz/portal/tuberia"
inst "$PQ/vz" ""
espera_rc 3 "A-B2: paquete con un FIFO"
grep -q 'enlaces o archivos especiales' "$T/terminal.txt" || { tail -5 "$T/terminal.txt" >&2; falla "A-B2: no llegó a la comprobación de especiales (FIFO)"; }
inalterada || falla "A-B2: el paquete con un FIFO cambió la instalación"
rm -rf "$PQ/vy" "$PQ/vz"
pasa "A-B2 paquete con un enlace o un FIFO fuera de la huella: sale con 3, nada cambió"
# A-B3: la marca de una actualización cortada nombra un respaldo ajeno: se niega antes de cargar nada.
for ajeno in /etc/passwd "$C/respaldos/../../../etc/passwd"; do
  printf 'PREVIA=%s\nPREVIA_HUELLA=abc\nDESTINO=9.9.9-cortada\nRESPALDO=%s\n' "$(tr -d '[:space:]' < "$C/VERSION")" "$ajeno" > "$C/actualizacion-en-curso"
  chmod 600 "$C/actualizacion-en-curso"
  inst "$PQ/v6" ""
  rm -f "$C/actualizacion-en-curso"
  espera_rc 3 "A-B3: marca con RESPALDO=$ajeno"
  grep -q 'no es de' "$T/terminal.txt" || { tail -5 "$T/terminal.txt" >&2; falla "A-B3: no llegó a la comprobación del respaldo previo ($ajeno)"; }
  inalterada || falla "A-B3: la marca con RESPALDO=$ajeno cambió algo"
done
pasa "A-B3 marca con RESPALDO=/etc/passwd o con ..: sale con 3 antes de cargar nada"

# ---------------------------------------------------------------- 6. Candado
exec 7> "$C/datos/respaldo.lock"; flock 7
N_RESP="$(find "$C/respaldos" -maxdepth 1 -name '*.sql.gz' | wc -l)"; PID_6="$(pid_servicio)"
( rc=0; printf '' | "$PQ/v6/instalar.sh" "${COMUN[@]}" > "$T/terminal-6.txt" 2>&1 || rc=$?; echo "$rc" > "$T/rc6.nuevo"; mv "$T/rc6.nuevo" "$T/rc6" ) 7>&- &
PID_BG=$!
sleep 15
[ "$(pid_servicio)" = "$PID_6" ] && [ "$(tr -d '[:space:]' < "$C/VERSION")" = "$(tr -d '[:space:]' < "$PQ/v2/VERSION")" ] || falla "6: con el candado tomado la actualización ya detuvo el servicio o cambió VERSION"
[ ! -e "$C/actualizacion-en-curso" ] && [ "$(find "$C/respaldos" -maxdepth 1 -name '*.sql.gz' | wc -l)" -eq "$N_RESP" ] || falla "6: con el candado tomado ya puso la marca o volcó"
exec 7>&-
wait "$PID_BG" 2> /dev/null || true; PID_BG=""
for _ in $(seq 1 600); do [ -s "$T/rc6" ] && break; sleep 1; done   # el código lo escribe el subshell al terminar; no se confía solo en wait
RC6="$(cat "$T/rc6" 2> /dev/null || true)"
if [ "$RC6" != 4 ]; then
  echo "Diagnóstico: rc='$RC6' VERSION=$(tr -d '[:space:]' < "$C/VERSION") marca=$([ -e "$C/actualizacion-en-curso" ] && echo si || echo no)" >&2
  sed -E 's/(assword|Clave|Llave)[^ ;]*=[^ ;]*/\1=***/g' "$T/terminal-6.txt" | tail -20 >&2
  falla "6: soltado el candado debía terminar con 4 (salió '$RC6')"
fi
[ "$(tr -d '[:space:]' < "$C/VERSION")" = "$(tr -d '[:space:]' < "$PQ/v6/VERSION")" ] || falla "6: VERSION debía ser la de v6"
pasa "6 candado: 15 s sin detener, volcar ni poner marca; soltado, termina con 4 y VERSION de v6"

# ---------------------------------------------------------------- 7. Conservación (DEC-209 R6) tras v2, v6, v7 y v8
ANTES_TODOS="$(find "$C/respaldos" -maxdepth 1 -name '*-antes-de-*.sql.gz' | LC_ALL=C sort | sha256sum)"
# IT-735 (A-3): con los drop-ins alterados a mano, una actualización los vuelve a dejar como los trae el paquete y reinicia Caddy y MySQL.
cp -p "$DROPIN_CADDY" "$T/dropin-caddy.ok"; cp -p "$DROPIN_MYSQL" "$T/dropin-mysql.ok"
grep -qx 'LockPersonality=true' "$DROPIN_CADDY" && grep -qx 'LockPersonality=true' "$DROPIN_MYSQL" || falla "IT-735 A-3: los drop-ins deben traer LockPersonality=true antes de alterarlos"
sed -i 's/^LockPersonality=true$/LockPersonality=false/' "$DROPIN_CADDY" "$DROPIN_MYSQL"; systemctl daemon-reload
! cmp -s "$DROPIN_CADDY" "$T/dropin-caddy.ok" && ! cmp -s "$DROPIN_MYSQL" "$T/dropin-mysql.ok" || falla "IT-735 A-3: la alteración de los drop-ins no se hizo (la prueba sería vacía)"
PID_CADDY_7="$(systemctl show -p MainPID --value "$SV-caddy.service")"; PID_MYSQL_7="$(systemctl show -p MainPID --value "$SV-mysql.service")"
[ "$PID_CADDY_7" -gt 1 ] && [ "$PID_MYSQL_7" -gt 1 ] || falla "IT-735 A-3: Caddy y MySQL deben estar en marcha antes de la actualización"
inst "$PQ/v7" ""; espera_rc 4 "7: v6 a v7"
cmp -s "$DROPIN_CADDY" "$T/dropin-caddy.ok" && cmp -s "$DROPIN_MYSQL" "$T/dropin-mysql.ok" || falla "IT-735 A-3: la actualización no reaplicó los drop-ins alterados"
[ "$(systemctl show -p MainPID --value "$SV-caddy.service")" != "$PID_CADDY_7" ] && [ "$(systemctl show -p MainPID --value "$SV-mysql.service")" != "$PID_MYSQL_7" ] || falla "IT-735 A-3: Caddy y MySQL debían reiniciarse al cambiar su drop-in"
[ "$(systemctl show -p LockPersonality --value "$SV-caddy.service")" = yes ] && [ "$(systemctl show -p LockPersonality --value "$SV-mysql.service")" = yes ] || falla "IT-735 A-3: systemd no tomó los drop-ins reaplicados"
salud_ok || falla "IT-735 A-3: la salud debía dar 200 tras reaplicar los drop-ins"
pasa "IT-735 A-3 v4 sin drop-in de Caddy: lo quita al volver atrás; v7 con drop-ins alterados: los reaplica y reinicia Caddy y MySQL"
inst "$PQ/v8" ""; espera_rc 4 "7: v7 a v8"
[ "$(find "$C/respaldos" -maxdepth 1 -regextype posix-extended -regex '.*/[0-9]{8}-[0-9]{6}-v[^/]*\.sql\.gz' | wc -l)" -eq 3 ] || falla "7: debían quedar exactamente 3 respaldos *-v*.sql.gz"
[ -n "$(find "$C/respaldos" -maxdepth 1 -name "*-v$VER1-g.sql.gz" -print -quit)" ] || falla "7: falta el respaldo de la última actualización (v7)"
[ "$(find "$C/respaldos" -maxdepth 1 -name '*-antes-de-*.sql.gz' | LC_ALL=C sort | sha256sum)" = "$ANTES_TODOS" ] || falla "7: se tocó un antes-de-*"
pasa "7 conservación: quedan 3 *-v*.sql.gz (con el de v7) y siguen todos los antes-de-*"

# ---------------------------------------------------------------- 12. IT-1263 criterios 2 y 3: actualizar con otra plantilla de Caddyfile (sobre v8)
# variante_caddy VERSION SALIDA MARCA: como v8, pero su plantilla de Caddyfile agrega la cabecera X-Prueba-Caddy: MARCA.
variante_caddy() {
  variante "$PQ/v8" "$1" "$2"
  sed -i "s/^\theader Strict-Transport-Security .*/&\n\theader X-Prueba-Caddy $3/" "$2/plantillas/Caddyfile"
  grep -qx $'\theader X-Prueba-Caddy '"$3" "$2/plantillas/Caddyfile" || falla "IT-1263: no se cambió la plantilla de Caddyfile del paquete $1"
  "$INST/comun/huella.sh" "$2" --escribir > /dev/null
}
cabecera_caddy() { $VER -D - -o /dev/null "https://$DOM/api/v1/salud" | tr -d '\r' | sed -n 's/^x-prueba-caddy: //Ip'; }
suma_caddy() { sha256sum "$UNIDAD_C" "$DROPIN_CADDY"; }   # si la unidad cambiara, Caddy reiniciaría por ella y la prueba no diría nada del Caddyfile
salud_ok && [ -z "$(cabecera_caddy)" ] || falla "IT-1263: control: v8 no debe traer la cabecera de prueba"
UNIDAD_CADDY_V8="$(suma_caddy)"; SUMA_V8="$(suma "$C")"; CADDYFILE_V8="$(sha256sum "$C/proxy/Caddyfile")"
# 3 (primero, sobre v8): la plantilla nueva se llega a servir y la verificación falla después (portal sin <html): vuelve la anterior.
variante_caddy "$VER1-i" "$PQ/v9" rechazada
echo 'sin portal' > "$PQ/v9/portal/index.html"; "$INST/comun/huella.sh" "$PQ/v9" --escribir > /dev/null
PID_CADDY_V8="$(pid_caddy)"
inst "$PQ/v9" ""
espera_rc 1 "IT-1263 3: la actualización con otra plantilla y verificación fallida"
grep -q 'El portal no responde' "$T/terminal.txt" || { tail -30 "$T/terminal.txt" >&2; falla "IT-1263 3: la falla debía ser la verificación posterior a Caddy"; }
[ "$(pid_caddy)" != "$PID_CADDY_V8" ] || falla "IT-1263 3: la actualización no llegó a reiniciar Caddy con la plantilla nueva"
salud_ok || falla "IT-1263 3: la salud debía dar 200 tras volver atrás"
[ -z "$(cabecera_caddy)" ] || falla "IT-1263 3: Caddy sigue sirviendo el Caddyfile rechazado después de volver atrás"
[ "$(sha256sum "$C/proxy/Caddyfile")" = "$CADDYFILE_V8" ] && [ "$(suma_caddy)" = "$UNIDAD_CADDY_V8" ] && [ "$(suma "$C")" = "$SUMA_V8" ] && [ "$(vh)" = "$(vh_de "$PQ/v8")" ] \
  || falla "IT-1263 3: no volvieron la versión, los archivos o el Caddyfile de v8"
pasa "IT-1263 3 si la actualización con otra plantilla falla después, Caddy vuelve a servir la anterior"
# 2: la misma clase de cambio, ahora sin falla.
variante_caddy "$VER1-j" "$PQ/v10" nueva
inst "$PQ/v10" ""
espera_rc 4 "IT-1263 2: actualizar con otra plantilla de Caddyfile"
[ "$(suma_caddy)" = "$UNIDAD_CADDY_V8" ] || falla "IT-1263 2: la unidad de Caddy no debía cambiar (la prueba sería vacía)"
salud_ok && [ "$(cabecera_caddy)" = nueva ] || falla "IT-1263 2: Caddy no sirve la plantilla nueva"
pasa "IT-1263 2 actualizar con una plantilla de Caddyfile distinta termina bien y sirve la nueva"
rm -rf "$PQ/v9" "$PQ/v10"

# ---------------------------------------------------------------- 9. Procesos
for s in "$(cat "$SEC/mysql-aplicacion.clave")" "$(cat "$SEC/mysql-migracion.clave")" "$(cat "$SEC/mysql-administrador.clave")" $PORTAL_ANTES; do
  [ ${#s} -ge 32 ] || falla "9: un secreto esperado no se leyó"
  ! grep -qF -- "$s" "$T/ps.txt" || falla "9: un secreto apareció en la lista de procesos"
done
[ "$(wc -l < "$T/ps.txt")" -gt 50 ] || falla "9: el muestreo de procesos no tomó datos"
pasa "9 ps -eo args cada 0.2 s durante la instalación, v2 y v3 sin contraseñas ni llaves ($(wc -l < "$T/ps.txt") líneas)"

# ---------------------------------------------------------------- 10. Contrato con IT-717
if [ "$REMOTO" = 1 ]; then
  systemctl is-enabled --quiet "$SV-respaldo.timer" && [ "$(systemctl cat "$SV-respaldo.timer" 2> /dev/null | sha256sum)" = "$TIMER_ANTES" ] \
    || falla "10: tras actualizar el timer del respaldo remoto cambió o dejó de estar habilitado"
  pasa "10 el respaldo remoto sigue configurado tras actualizar (timer habilitado y con la misma hora)"
else
  echo "OMITE  10 contrato con IT-717: el paquete no trae lib/respaldo-remoto.sh (se ejerce al fusionarse IT-717)"
fi
echo "Todas las pruebas de IT-716 pasaron."
