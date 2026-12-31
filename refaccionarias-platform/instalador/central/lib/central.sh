#!/usr/bin/env bash
# Funciones del instalador del central (SPEC-INS-002, IT-715). Se carga con "source" desde instalar.sh, después de lib/comun.sh y lib/cifrado.sh.
# Regla (DEC-265): este archivo no escribe los textos de una llave privada ni de las variables fiscales del PAC; los arma por partes o llama a comun.sh.

# DEC-276: el central nunca timbra. El prefijo de esas variables se arma por partes para que el texto completo no aparezca en el paquete.
PREFIJO_FISCAL="Plataforma__Fiscal__""Cfdi""Express__"

AVISOS=()
aviso() { AVISOS+=("$*"); printf 'AVISO: %s\n' "$*" >&2; registrar "AVISO: $*"; }
niega() { printf 'ERROR: %s No se cambió nada.\n' "$*" >&2; exit 3; }
uso() { printf '%s (use --ayuda)\n' "$*" >&2; exit 2; }

# Reemplaza @NOMBRE@ por su valor en una plantilla: llenar ARCHIVO NOMBRE=valor... Imprime el resultado. Sin sed: los valores no se interpretan.
llenar() {
  local texto marca par valor
  shopt -u patsub_replacement 2> /dev/null || true
  texto="$(cat "$1")"; shift
  for par in "$@"; do marca="@${par%%=*}@"; valor="${par#*=}"; texto="${texto//"$marca"/$valor}"; done
  printf '%s' "$texto"
}

# Rutas que nunca pueden ser la carpeta de instalación: la raíz, las del sistema y las carpetas generales (devuelve 0 si está prohibida).
carpeta_prohibida() {
  case "$1" in
    /|//*|*//*) return 0;;
    /bin|/boot|/dev|/etc|/home|/lib|/lib32|/lib64|/media|/mnt|/opt|/proc|/root|/run|/sbin|/srv|/sys|/tmp|/usr|/var|/var/lib|/var/log|/var/tmp|/usr/local|/usr/local/bin) return 0;;
    /bin/*|/boot/*|/dev/*|/etc/*|/lib/*|/lib32/*|/lib64/*|/proc/*|/root/*|/run/*|/sbin/*|/sys/*|/usr/*) return 0;;
  esac
  return 1
}
# 0 si la ruta no tiene componentes vacíos (//), '.' ni '..' (se revisa la entrada original, antes de recortar la barra final).
ruta_normal() {
  case "$1" in *//*|*/./*|*/.|*/../*|*/..) return 1;; esac
  return 0
}
# 0 si algún componente existente del camino es un enlace simbólico.
camino_con_enlaces() {
  local resto="${1#/}" acum="" c
  while [ -n "$resto" ]; do
    c="${resto%%/*}"; acum="$acum/$c"
    [ ! -L "$acum" ] || return 0
    case "$resto" in */*) resto="${resto#*/}";; *) resto="";; esac
  done
  return 1
}
# Valor para un archivo de opciones de MySQL (--defaults-extra-file): entre comillas dobles y con la barra y la comilla escapadas; sin saltos de línea.
valor_cnf() {
  case "$1" in *$'\n'*|*$'\r'*) return 1;; esac
  local v="${1//\\/\\\\}"; v="${v//\"/\\\"}"
  printf '"%s"' "$v"
}

# ---------------------------------------------------------------- validaciones (se niegan con 3 antes de cambiar nada)
hay_fiscal_en_entorno() { [ -n "$(compgen -e | grep "^$PREFIJO_FISCAL" || true)" ]; }
hay_fiscal_en_configuracion() {  # CARPETA: CSD (*.cer, *.key) o variables del PAC en <carpeta>/configuracion
  local c="$1/configuracion"
  [ -d "$c" ] || return 1
  [ -z "$(find "$c" \( -iname '*.cer' -o -iname '*.key' \) -print -quit)" ] || return 0
  grep -rIqs -e "$PREFIJO_FISCAL" "$c"
}
es_carpeta_de_sucursal() {  # CARPETA
  [ -e "$1/servidor/Plataforma.Anfitrion.Sucursal" ] && return 0
  grep -qs '^SUC_CODIGO=' "$1/configuracion/parametros-instalacion.env" && return 0
  return 1
}
hay_unidad_de_sucursal() {
  [ -e /etc/systemd/system/plataforma-sucursal.service ] || [ -e /lib/systemd/system/plataforma-sucursal.service ] \
    || systemctl list-unit-files plataforma-sucursal.service 2> /dev/null | grep -q '^plataforma-sucursal.service'
}
# Nombres de los procesos que escuchan en un puerto (uno por línea); vacío si nadie escucha.
# IT-759b: no cuenta el outbound-proxy del runner en 127.0.0.2:PUERTO (solo ese caso; ver puerto_ocupado en comun.sh); todo otro proceso sí.
procesos_en_puerto() { ss -ltnpH "sport = :$1" 2> /dev/null | awk '$4 == "127.0.0.2:'"$1"'" && /outbound-proxy/ {next} {print}' | grep -o 'users:(("[^"]*"' | sed 's/.*(("//; s/"$//' | sort -u || true; }
puerto_escucha() { puerto_ocupado "$1"; }  # IT-759: descuenta solo el outbound-proxy del runner en 127.0.0.2 (ver comun.sh)

direcciones_locales() { if command -v ip > /dev/null; then ip -o addr show | awk '{print $4}' | cut -d/ -f1; else hostname -I | tr ' ' '\n'; fi; }
dominio_resuelve_aqui() {  # DOMINIO: 0 si alguna de sus IP es del equipo
  local ip locales; locales="$(direcciones_locales)"
  for ip in $(getent ahosts "$1" | awk '{print $1}' | sort -u); do
    grep -qxF "$ip" <<< "$locales" && return 0
  done
  return 1
}

# IT-1264: privada = 10/8, 172.16/12, 192.168/16 o 100.64/10 (VPN). dominio_resuelve_a_ip_publica_aqui: 0 si alguna IP del nombre es de este equipo Y pública.
ip_es_privada() {
  local a b c d; IFS=. read -r a b c d <<< "$1"
  [[ "$a$b$c$d" =~ ^[0-9]+$ ]] || return 1
  [ "$a" -eq 10 ] && return 0
  [ "$a" -eq 172 ] && [ "$b" -ge 16 ] && [ "$b" -le 31 ] && return 0
  [ "$a" -eq 192 ] && [ "$b" -eq 168 ] && return 0
  [ "$a" -eq 100 ] && [ "$b" -ge 64 ] && [ "$b" -le 127 ] && return 0
  return 1
}
ip_es_publica() {  # no privada, ni loopback, ni enlace local, ni IPv6 local
  local ip="$1"
  [[ "$ip" == *:* ]] && { [[ "$ip" =~ ^(::1|[fF][cCdD]|[fF][eE]80) ]] && return 1; return 0; }
  ip_es_privada "$ip" && return 1
  [[ "$ip" =~ ^(127\.|169\.254\.|0\.) ]] && return 1
  return 0
}
dominio_resuelve_a_ip_publica_aqui() {  # DOMINIO
  local ip locales; locales="$(direcciones_locales)"
  for ip in $(getent ahosts "$1" | awk '{print $1}' | sort -u); do
    grep -qxF "$ip" <<< "$locales" && ip_es_publica "$ip" && return 0
  done
  return 1
}

# ---------------------------------------------------------------- clave de firma de versiones (§2.2)
# clave_firma_valida ARCHIVO: 0 si es una llave PRIVADA ECDSA P-256. Una pública, una RSA o una P-384 no pasan; una cifrada tampoco (no se pide contraseña).
clave_firma_valida() {
  [ -f "$1" ] && [ "$(wc -c < "$1")" -le 8192 ] || return 1
  openssl pkey -in "$1" -passin 'pass:' -noout > /dev/null 2>&1 || return 1
  openssl pkey -in "$1" -passin 'pass:' -noout -text 2> /dev/null | grep -Eq 'ASN1 OID: prime256v1|NIST CURVE: P-256'
}
# huella_firma ARCHIVO_PRIVADO: SHA-256 del DER de la pública.
huella_firma() { openssl pkey -in "$1" -pubout -outform DER 2> /dev/null | sha256sum | cut -d' ' -f1; }
# Lee una línea de la entrada estándar; vacío si está cerrada.
leer_linea() { local l=""; IFS= read -r l || true; printf '%s' "$l"; }

# ---------------------------------------------------------------- cortafuegos (copia adaptada de abrir_puerto de la sucursal)
anotar_puerto() {
  grep -qxF "$1" "$CONF/cortafuegos.abierto" 2> /dev/null || ( umask 077; printf '%s\n' "$1" >> "$CONF/cortafuegos.abierto" )
}
abrir_puerto_publico() {  # PUERTO
  local p="$1" reglas regla zona ajena
  if command -v ufw > /dev/null && ufw status 2> /dev/null | grep -q '^Status: active'; then
    reglas="$(ufw show added 2> /dev/null)" || { ufw allow "$p/tcp" comment "$SERVICIO" > /dev/null && info "ufw: puerto $p abierto."; return 0; }
    regla="$(grep -E "^ufw allow $p/tcp( |\$)" <<< "$reglas" || true)"
    ajena="$(grep -E "^ufw (limit|deny|reject)( log(-all)?)? $p(/tcp)?( |\$)" <<< "$reglas" || true)"
    if [ -z "$regla" ] && [ -n "$ajena" ]; then
      aviso "ufw ya tiene una regla limit, deny o reject para el puerto $p; no se cambió y el central no será alcanzable por ahí."
    elif [ -z "$regla" ]; then
      ufw allow "$p/tcp" comment "$SERVICIO" > /dev/null && anotar_puerto "ufw $p $SERVICIO" && info "ufw: puerto $p abierto."
    elif [ "$regla" = "ufw allow $p/tcp comment '$SERVICIO'" ]; then
      anotar_puerto "ufw $p $SERVICIO"; info "ufw: puerto $p abierto."
    else
      info "ufw: el puerto $p ya estaba abierto por otra regla; no se cambió."
    fi
  elif command -v firewall-cmd > /dev/null && firewall-cmd --state > /dev/null 2>&1; then
    if firewall-cmd --permanent --query-port="$p/tcp" > /dev/null 2>&1; then
      info "firewalld: el puerto $p ya estaba abierto."
    else
      zona="$(firewall-cmd --get-default-zone 2> /dev/null || true)"
      firewall-cmd --permanent --add-port="$p/tcp" > /dev/null && { [ -z "$zona" ] || anotar_puerto "firewalld $p $SERVICIO $zona"; } \
        && firewall-cmd --reload > /dev/null && info "firewalld: puerto $p abierto."
    fi
  else
    info "No hay un cortafuegos activo (ufw o firewalld); no se cambió nada."
  fi
  return 0
}

# IT-1264: --cambiar-red de publico a local deja de usar el 80. Cierra solo lo que ESTE instalador abrió (lo anotado en cortafuegos.abierto); si lo abrió otra
# regla, no se toca y se avisa.
cerrar_puerto_publico() {  # PUERTO
  local p="$1" f="$CONF/cortafuegos.abierto" gestor puerto resto zona restantes="" cerrado=0
  [ -f "$f" ] || { info "El puerto $p ya no se usa; no hay una regla anotada por este instalador. Si otra regla lo abrió, ciérrela a mano."; return 0; }
  while read -r gestor puerto resto; do
    [ -n "$gestor" ] || continue
    if [ "$puerto" = "$p" ]; then
      case "$gestor" in
        ufw) if ufw delete allow "$p/tcp" > /dev/null 2>&1; then info "ufw: puerto $p cerrado."; cerrado=1; else aviso "No se pudo cerrar el puerto $p en ufw; ciérrelo a mano."; restantes+="$gestor $puerto $resto"$'\n'; fi;;
        firewalld) zona="${resto##* }"; [ "$zona" != "$resto" ] || zona=""
          if firewall-cmd --permanent ${zona:+--zone="$zona"} --remove-port="$p/tcp" > /dev/null 2>&1 && firewall-cmd --reload > /dev/null 2>&1; then info "firewalld: puerto $p cerrado."; cerrado=1
          else aviso "No se pudo cerrar el puerto $p en firewalld; ciérrelo a mano."; restantes+="$gestor $puerto $resto"$'\n'; fi;;
        *) restantes+="$gestor $puerto $resto"$'\n';;
      esac
    else restantes+="$gestor $puerto $resto"$'\n'
    fi
  done < "$f"
  ( umask 077; printf '%s' "$restantes" > "$f" )
  [ "$cerrado" = 1 ] || info "El puerto $p ya no se usa; si otra regla lo abrió, ciérrelo a mano."
  return 0
}

# ---------------------------------------------------------------- SSH y actualizaciones: solo se leen y se avisa (DEC-287, 7). Nada de /etc/ssh se escribe.
revisar_ssh_y_actualizaciones() {
  local t
  if command -v sshd > /dev/null && t="$(sshd -T 2> /dev/null)"; then
    grep -qi '^permitrootlogin yes' <<< "$t" && aviso "SSH permite entrar como root con contraseña (PermitRootLogin yes). No se cambió: revíselo."
    grep -qi '^passwordauthentication yes' <<< "$t" && aviso "SSH acepta contraseñas (PasswordAuthentication yes). No se cambió: considere solo llaves."
  else
    aviso "No se pudo revisar la configuración de SSH (sshd -T)."
  fi
  if ! dpkg -s unattended-upgrades > /dev/null 2>&1; then
    aviso "No están instaladas las actualizaciones automáticas de seguridad (unattended-upgrades). No se cambió."
  elif ! systemctl is-enabled --quiet apt-daily-upgrade.timer 2> /dev/null; then
    aviso "Las actualizaciones automáticas de seguridad están instaladas pero apagadas. No se cambió."
  fi
  return 0
}

# ---------------------------------------------------------------- MySQL
secreto() {  # archivo longitud -> imprime el valor; lo crea (600) si no existe
  if [ ! -s "$SEC/$1" ]; then ( umask 077; aleatorio "$2" > "$SEC/$1" ); fi
  chmod 600 "$SEC/$1"
  cat "$SEC/$1"
}
# IT-735: drop-in de una unidad (nunca se edita la unidad misma): escribir_dropin UNIDAD ARCHIVO CONTENIDO. Devuelve 0 si cambió (hay que recargar systemd).
escribir_dropin() {
  local d="/etc/systemd/system/$1.d"
  [ ! -L "$d" ] || die "$d es un enlace simbólico. No se sigue."
  mkdir -p "$d"; chown root:root "$d"; chmod 755 "$d"
  escribir_si_cambia "$d/$2" 644 root:root "$3"
}
# IT-735: refuerzo de la unidad de MySQL del central. Devuelve 0 si algo cambió; reinicia MySQL solo en ese caso y solo si ya corría
# (con la unidad parada, el cambio se toma al arrancar). Espera con mysqladmin ping, que responde aunque la cuenta no tenga permiso.
endurecer_mysql() {  # CNF_PARA_ESPERAR
  local c cambio=1
  c="$(llenar "$PAQUETE/plantillas/endurecimiento-mysql.conf" "DATOS=$CARPETA/datos/mysql" "REGISTRO=$CARPETA/datos/mysql-error.log")"
  escribir_dropin "$UNIDAD_MYSQL" endurecimiento.conf "$c" && cambio=0
  # Un arranque sin red que quedó de una instalación cortada no puede sobrevivir: la cuenta de operar necesita el puerto.
  if [ -e "/etc/systemd/system/$UNIDAD_MYSQL.d/arranque-nuevo.conf" ]; then rm -f "/etc/systemd/system/$UNIDAD_MYSQL.d/arranque-nuevo.conf"; cambio=0; fi
  [ "$cambio" = 1 ] || systemctl daemon-reload
  if [ "$cambio" = 0 ] && systemctl is-active --quiet "$UNIDAD_MYSQL"; then
    info "Se reinicia MySQL para aplicar su endurecimiento."
    systemctl restart "$UNIDAD_MYSQL" || { tail -20 "$CARPETA/datos/mysql-error.log" >&2 || true; die "MySQL no arrancó con su endurecimiento."; }
    esperar_mysql "$CARPETA/mysql/bin/mysqladmin" 90 --defaults-extra-file="$1" ping || { tail -20 "$CARPETA/datos/mysql-error.log" >&2 || true; die "MySQL no respondió tras aplicar su endurecimiento."; }
    # ping responde antes de que MySQL acepte consultas de una cuenta: se espera una consulta real de la cuenta de migrar.
    esperar_mysql "$CLIENTE_MYSQL" 90 --defaults-extra-file="$1" -e "SELECT 1" "$BASE" || die "MySQL no aceptó consultas tras aplicar su endurecimiento."
  fi
  return "$cambio"
}
esperar_mysql() {  # comando de prueba, segundos
  local i; for i in $(seq 1 "$2"); do "${@:1:1}" "${@:3}" > /dev/null 2>&1 && return 0; sleep 1; done; return 1
}
instalar_mysql_local() {
  local faltan mdir="$CARPETA/mysql" ddir="$CARPETA/datos/mysql" err="$CARPETA/datos/mysql-error.log" sock clave_root cnf unidad
  sock="$ddir/mysql.sock"
  clave_root="$(secreto mysql-administrador.clave 32)"
  if [ ! -x "$mdir/bin/mysqld" ]; then
    local linea archivo url suma origen
    linea="$(descarga mysql-linux "$PAQUETE/descargas.txt")"; IFS='|' read -r archivo url suma <<< "$linea"
    if [ -n "$PAQUETE_MYSQL" ]; then origen="$PAQUETE_MYSQL"; [ -f "$origen" ] || die "No existe $PAQUETE_MYSQL"
    else
      origen="$CARPETA/descargas/$archivo"; mkdir -p "$CARPETA/descargas"
      [ -f "$origen" ] || { info "Descargando MySQL ($archivo)..."; curl -fsSL --retry 4 --retry-delay 5 --retry-all-errors -o "$origen.parcial" "$url" || die "No se pudo descargar MySQL. Sin internet, use --paquete-mysql con el archivo $archivo."; mv "$origen.parcial" "$origen"; }
    fi
    verificar_suma "$origen" "$suma"
    info "Instalando MySQL en $mdir"
    rm -rf "$mdir.parcial"; mkdir -p "$mdir.parcial"; tar -xJf "$origen" -C "$mdir.parcial" --strip-components=1; mv "$mdir.parcial" "$mdir"
  fi
  faltan="$(bibliotecas_faltantes "$mdir")"
  if [ -n "$faltan" ]; then
    die "A MySQL le faltan bibliotecas del sistema: $faltan. El instalador no instala paquetes del sistema. En Ubuntu 24.04 o más nuevo: apt-get install -y libaio1t64 libnuma1; en Ubuntu 22.04: apt-get install -y libaio1 libnuma1. Después repita la instalación: el enlace libaio.so.1 -> libaio.so.1t64 lo crea el instalador."
  fi
  getent passwd "$DB_SISTEMA" > /dev/null || useradd --system --no-create-home --home-dir /nonexistent --shell /usr/sbin/nologin "$DB_SISTEMA"
  cnf="[mysqld]
basedir=$mdir
datadir=$ddir
socket=$sock
pid-file=$ddir/mysql.pid
log-error=$err
port=$MYSQL_PUERTO
bind-address=127.0.0.1
mysqlx=OFF
character-set-server=utf8mb4"
  escribir_si_cambia "$mdir/my.cnf" 644 root:root "$cnf" || true
  touch "$err"; chown "$DB_SISTEMA" "$err"; chmod 640 "$err"
  chown root:"$DB_SISTEMA" "$CARPETA/datos"; chmod 750 "$CARPETA/datos"
  # Como en la sucursal (IN-4): la marca existe mientras la cuenta administradora no esté protegida; con ella, la carpeta de datos se rehace.
  local nuevo=0 pendiente="$CARPETA/datos/mysql-sin-proteger"
  if [ -e "$pendiente" ]; then
    [ ! -e "$ddir/$BASE" ] || die "Está la marca $pendiente pero MySQL ya tiene la base '$BASE'; no se rehace nada."
    info "Una corrida anterior no terminó de inicializar MySQL; se rehace su carpeta de datos, que aún no tiene datos."
    systemctl stop "$UNIDAD_MYSQL" > /dev/null 2>&1 || true
    rm -rf "$ddir"
  fi
  if [ ! -d "$ddir/mysql" ]; then
    info "Inicializando la base de datos de MySQL"
    : > "$pendiente"; sync "$pendiente" "$CARPETA/datos" 2> /dev/null || true
    rm -rf "$ddir"; mkdir -p "$ddir"; chown "$DB_SISTEMA" "$ddir"; chmod 750 "$ddir"
    runuser -u "$DB_SISTEMA" -- "$mdir/bin/mysqld" --defaults-file="$mdir/my.cnf" --initialize-insecure --user="$DB_SISTEMA" \
      || { tail -20 "$err" >&2; die "No se pudo inicializar MySQL."; }
    nuevo=1
  fi
  unidad="[Unit]
Description=MySQL del central ($SERVICIO)
After=network.target

[Service]
User=$DB_SISTEMA
ExecStart=$mdir/bin/mysqld --defaults-file=$mdir/my.cnf
Restart=on-failure
LimitNOFILE=65535
TimeoutSec=600
NoNewPrivileges=true
PrivateTmp=true

[Install]
WantedBy=multi-user.target"
  escribir_si_cambia "/etc/systemd/system/$UNIDAD_MYSQL" 644 root:root "$unidad" && systemctl daemon-reload
  CLIENTE_MYSQL="$mdir/bin/mysql"; DUMP_MYSQL="$mdir/bin/mysqldump"
  # IT-735: en una base nueva, mysqld arranca SIN red (socket Unix) hasta que root tiene contraseña: con --initialize-insecure la cuenta root no la tiene
  # y el puerto 3306 la dejaría a quien pueda conectarse a 127.0.0.1. Después se quita ese arranque y el servicio queda con bind-address=127.0.0.1,
  # porque el servidor del central y las cuentas de la aplicación se conectan por TCP local (Server=127.0.0.1;Port=...): no puede quedar --skip-networking.
  if [ "$nuevo" = 1 ]; then
    escribir_dropin "$UNIDAD_MYSQL" arranque-nuevo.conf "[Service]
ExecStart=
ExecStart=$mdir/bin/mysqld --defaults-file=$mdir/my.cnf --skip-networking" || true
    escribir_dropin "$UNIDAD_MYSQL" endurecimiento.conf "$(llenar "$PAQUETE/plantillas/endurecimiento-mysql.conf" "DATOS=$ddir" "REGISTRO=$err")" || true
    systemctl daemon-reload
  fi
  systemctl enable "$UNIDAD_MYSQL" > /dev/null 2>&1
  if [ "$nuevo" = 0 ]; then endurecer_mysql "$MY_MIG" || true; fi
  systemctl is-active --quiet "$UNIDAD_MYSQL" || systemctl start "$UNIDAD_MYSQL"
  # La contraseña de root va en un archivo, nunca como argumento (se vería en la lista de procesos).
  ( umask 077; printf '[client]\nsocket=%s\nuser=root\npassword=%s\n' "$sock" "$clave_root" > "$TMP_MYSQL/root-socket.cnf" )
  esperar_mysql "$mdir/bin/mysqladmin" 90 --socket="$sock" -uroot ping || esperar_mysql "$mdir/bin/mysqladmin" 5 --defaults-extra-file="$TMP_MYSQL/root-socket.cnf" ping \
    || { tail -20 "$err" >&2; die "MySQL no arrancó."; }
  if [ "$nuevo" = 1 ]; then
    [ "$("$CLIENTE_MYSQL" --socket="$sock" -uroot -N -e 'SELECT @@skip_networking' 2> /dev/null)" = 1 ] && ! puerto_escucha "$MYSQL_PUERTO" \
      || die "IT-735: MySQL nuevo debe arrancar sin red (--skip-networking) hasta proteger la cuenta root, y no lo hizo."
    registrar "MySQL nuevo: arrancó con skip-networking (sin puerto $MYSQL_PUERTO) hasta proteger la cuenta root"
    "$CLIENTE_MYSQL" --socket="$sock" -uroot <<< "ALTER USER 'root'@'localhost' IDENTIFIED BY '$clave_root';" || die "No se pudo proteger la cuenta administradora de MySQL."
    rm -f "$pendiente" || die "No se pudo quitar la marca $pendiente."
    sync "$CARPETA/datos" 2> /dev/null || true
    # Root ya tiene contraseña: se quita el arranque sin red y MySQL vuelve a escuchar solo en 127.0.0.1.
    rm -f "/etc/systemd/system/$UNIDAD_MYSQL.d/arranque-nuevo.conf"; systemctl daemon-reload
    systemctl restart "$UNIDAD_MYSQL" || { tail -20 "$err" >&2; die "MySQL no reinició con red local."; }
    esperar_mysql "$mdir/bin/mysqladmin" 90 --defaults-extra-file="$TMP_MYSQL/root-socket.cnf" ping || { tail -20 "$err" >&2; die "MySQL no respondió con red local."; }
    puerto_escucha "$MYSQL_PUERTO" || die "MySQL no escucha en el puerto $MYSQL_PUERTO tras quitar el arranque sin red."
  fi
  ( umask 077; printf '[client]\nsocket=%s\nuser=root\npassword=%s\n' "$sock" "$clave_root" > "$MY_ADMIN" )
}

escribir_cnf_admin() {
  local u c
  u="$(valor_cnf "$MYSQL_ADMIN_USU")" && c="$(valor_cnf "$ADMIN_CLAVE_MYSQL")" || die "El usuario o la contraseña de administrador de MySQL tienen saltos de línea."
  ( umask 077; printf '[client]\nhost=%s\nport=%s\nuser=%s\npassword=%s\n' "$MYSQL_ANF" "$MYSQL_PUERTO" "$u" "$c" > "$MY_ADMIN" )
}
preparar_base() {
  local anfitriones="localhost 127.0.0.1"
  if mysql_mig -e "SELECT 1" "$BASE" > /dev/null 2>&1; then info "La base '$BASE' y sus dos cuentas ya existen."; return 0; fi
  if [ "$MYSQL_MODO" = existente ]; then
    escribir_cnf_admin
  fi
  local intento
  for intento in 1 2 3 4 5 6 7 8 9 10; do mysql_admin -e "SELECT 1" > "$TMP_MYSQL/admin.txt" 2>&1 && break; sleep 3; done
  mysql_admin -e "SELECT 1" > "$TMP_MYSQL/admin.txt" 2>&1 || die "No se pudo conectar a MySQL como administrador: $(tail -2 "$TMP_MYSQL/admin.txt")"
  local version; version="$(mysql_admin -N -e 'SELECT VERSION()')"
  [[ "$version" == 8.4.* ]] || die "Se necesita MySQL 8.4; el servidor responde $version."
  local par cuenta rc
  for par in "$APP_USUARIO:$MY_APP" "$MIG_USUARIO:$MY_MIG"; do
    cuenta="${par%%:*}"; rc=0
    cuenta_utilizable "$MY_ADMIN" "$CLIENTE_MYSQL" "$cuenta" "${par#*:}" "$anfitriones" || rc=$?
    case "$rc" in
      0) ;;
      1) die "La cuenta '$cuenta' ya existe en este MySQL y su contraseña no es la de esta instalación. No se cambió ni la cuenta ni la base." ;;
      *) die "No se pudo comprobar si la cuenta '$cuenta' ya existe; no se cambió nada en MySQL." ;;
    esac
  done
  local en_permisos sql
  en_permisos="$(base_en_permisos "$MY_ADMIN" "$CLIENTE_MYSQL" "$BASE")" || die "No se pudo leer partial_revokes de este MySQL; no se cambió nada."
  info "Creando la base '$BASE' y las cuentas '$APP_USUARIO' (operar) y '$MIG_USUARIO' (migrar)"
  sql="$(sql_cuentas "$BASE" "$anfitriones" "$APP_USUARIO" "$APP_CLAVE" "$MIG_USUARIO" "$MIG_CLAVE" "$en_permisos")"
  mysql_admin <<< "$sql" || die "No se pudo crear la base ni las cuentas de la aplicación."
  mysql_mig -e "SELECT 1" "$BASE" > /dev/null 2>&1 || die "La cuenta de migrar no puede conectarse a '$BASE'."
  # La cuenta de operar no recibe nada aquí: el comando "migrar" le concede sus privilegios tabla por tabla.
}

# Clasificación de una base que ya tiene datos (SPEC-INS-001 §5.1 adaptado): 0 vacía o propia con --confirmo-base-con-datos; se niega si es de otra aplicación.
comprobar_base_elegida() {  # CNF_ADMIN MYSQL
  local rc=0 n
  base_vacia "$1" "$2" "$BASE" || rc=$?
  case "$rc" in
    0) return 0;;
    1) ;;
    *) niega "No se pudo comprobar si la base '$BASE' está vacía.";;
  esac
  n="$("$2" --defaults-extra-file="$1" -N -e "SELECT COUNT(*) FROM information_schema.tables WHERE table_schema=$(sql_cadena "$BASE") AND table_name IN ('syn_estado_sucursal','core_migracion')" 2> /dev/null)" || niega "No se pudo clasificar la base '$BASE'."
  [ "$n" = 2 ] || niega "La base '$BASE' tiene datos de otra aplicación."
  [ "$CONFIRMO_BASE" = 1 ] || niega "La base '$BASE' ya tiene los datos de un central. Si es este, repita con --confirmo-base-con-datos."
}

# ---------------------------------------------------------------- servicio, archivos y comando.sh
escribir_entorno() {  # imprime nada; deja CAMBIO_ENTORNO=1 si algo cambió
  local contenido
  contenido="ASPNETCORE_ENVIRONMENT=Production
ASPNETCORE_URLS=http://127.0.0.1:$PUERTO_INTERNO
DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1
Plataforma__BaseDatos__CadenaConexion=\"Server=$MYSQL_ANF;Port=$MYSQL_PUERTO;Database=$BASE;User ID=$APP_USUARIO;Password=$APP_CLAVE;\"
Plataforma__Migraciones__Ruta=$CARPETA/migraciones
Plataforma__Migraciones__EjecutarAlArrancar=false
Plataforma__Portal__LlaveDeSecretos=$LLAVE_PORTAL
Plataforma__Portal__ClaveAdicional=$CLAVE_PORTAL
Plataforma__Central__RutaDelPortal=$CARPETA/portal
Plataforma__Central__ProxiesDeConfianza=127.0.0.1"
  [ ! -s "$ARCHIVO_FIRMA" ] || contenido="$contenido
Plataforma__Sincronizacion__Versiones__ArchivoDeClaveDeFirma=$ARCHIVO_FIRMA"
  if escribir_si_cambia "$ARCHIVO_ENTORNO" 600 root:root "$contenido"; then CAMBIO_ENTORNO=1; fi
  # La cadena de migrar NO va en el entorno del servicio: solo la carga el comando "migrar" (comando.sh).
  if escribir_si_cambia "$SEC/migrar.env" 600 root:root "Plataforma__BaseDatos__CadenaConexionMigrar=\"Server=$MYSQL_ANF;Port=$MYSQL_PUERTO;Database=$BASE;User ID=$MIG_USUARIO;Password=$MIG_CLAVE;\""; then CAMBIO_ENTORNO=1; fi
}
escribir_comando() {
  local contenido="#!/usr/bin/env bash
# Corre un comando del servidor central con la configuración del servicio. Uso: sudo $CARPETA/comando.sh crear-operador --correo ... (ver LEEME)
set -euo pipefail
[ \"\$(id -u)\" -eq 0 ] || { echo 'Use sudo.' >&2; exit 1; }
set -a; . \"$ARCHIVO_ENTORNO\"
case \"\${1:-}\" in migrar) . \"$SEC/migrar.env\";; esac
set +a
cd \"$CARPETA/servidor\"
exec runuser -u $SERVICIO -- \"$SERVIDOR_BIN\" \"\$@\""
  escribir_si_cambia "$CARPETA/comando.sh" 700 root:root "$contenido" || true
}
escribir_unidad() {  # 0 si la unidad cambió
  local despues="" requiere="" unidad
  [ "$MYSQL_MODO" = instalar ] && { despues=" $UNIDAD_MYSQL"; requiere="Requires=$UNIDAD_MYSQL"; }
  unidad="$(llenar "$PAQUETE/plantillas/plataforma-central.service" "SERVICIO=$SERVICIO" "CARPETA=$CARPETA" "DESPUES=$despues" "REQUIERE=$requiere")"
  escribir_si_cambia "/etc/systemd/system/$UNIDAD" 644 root:root "$unidad" && { systemctl daemon-reload; return 0; }
  return 1
}

# ---------------------------------------------------------------- Caddy
localizar_caddy() {  # imprime la ruta del binario; instala el oficial si no hay ninguno
  local c linea archivo url suma origen tmp
  if c="$(command -v caddy)" && [ -n "$c" ]; then printf '%s' "$c"; return 0; fi
  [ ! -x /usr/local/bin/caddy ] || { printf '/usr/local/bin/caddy'; return 0; }
  linea="$(descarga caddy-linux "$PAQUETE/descargas-central.txt")"; IFS='|' read -r archivo url suma <<< "$linea"
  [ -n "$archivo" ] || die "Falta caddy-linux en descargas-central.txt."
  origen="$CARPETA/descargas/$archivo"; mkdir -p "$CARPETA/descargas"
  [ -f "$origen" ] || { info "Descargando Caddy ($archivo)..." >&2; curl -fsSL --retry 4 --retry-delay 5 --retry-all-errors -o "$origen.parcial" "$url" || die "No se pudo descargar Caddy."; mv "$origen.parcial" "$origen"; }
  verificar_suma "$origen" "$suma"
  tmp="$(mktemp -d)"; tar -xzf "$origen" -C "$tmp" caddy || die "El archivo de Caddy no trae el binario."
  install -m 755 -o root -g root "$tmp/caddy" "$CARPETA/caddy"; rm -rf "$tmp"
  printf '%s' "$CARPETA/caddy"
}
# IT-759: solo para pruebas en la CI. Sin PLATAFORMA_CENTRAL_BIND devuelve el Caddyfile tal cual (escucha en todas las direcciones). El runner trae
# un proxy propio en 127.0.0.2:443 que choca con 0.0.0.0:443; allí la CI pide escuchar solo en una IPv4 (default_bind).
ligar_caddyfile() {
  local c="$1" ip="${PLATAFORMA_CENTRAL_BIND:-}"
  if [ -z "$ip" ]; then printf '%s' "$c"; return 0; fi
  [[ "$ip" =~ ^[0-9]+\.[0-9]+\.[0-9]+\.[0-9]+$ ]] || die "PLATAFORMA_CENTRAL_BIND debe ser una IPv4."
  printf '%s' "${c/$'\tadmin off'/$'\tadmin off\n\tdefault_bind '$ip}"
}
instalar_caddy() {
  local bin tls unidad caddyfile cambio=0 direcciones
  bin="$(localizar_caddy)"
  getent passwd "$USUARIO_CADDY" > /dev/null || useradd --system --no-create-home --home-dir /nonexistent --shell /usr/sbin/nologin "$USUARIO_CADDY"
  mkdir -p "$CARPETA/caddy-datos" "$CARPETA/proxy"; chown "$USUARIO_CADDY" "$CARPETA/caddy-datos"; chmod 700 "$CARPETA/caddy-datos"; chmod 755 "$CARPETA/proxy"
  if [ "$CERT_MODO" = archivo ]; then
    tls="$PKI/central.crt $SEC/certificado.llave"
    if [ -n "$CERT_ARCHIVO" ]; then
      # IT-1272: el Caddyfile nombra siempre las mismas dos rutas, así que un certificado nuevo no lo cambia y Caddy seguiría sirviendo el anterior:
      # se comparan certificado y llave con los instalados ANTES de copiar y solo si alguno cambió se marca el reinicio (nunca si son iguales).
      if ! cmp -s "$CERT_ARCHIVO" "$PKI/central.crt" || ! cmp -s "$LLAVE_CERT_ARCHIVO" "$SEC/certificado.llave"; then cambio=1; fi
      install -m 644 -o root -g root "$CERT_ARCHIVO" "$PKI/central.crt"
      install -m 640 -o root -g "$USUARIO_CADDY" "$LLAVE_CERT_ARCHIVO" "$SEC/certificado.llave"
    fi
  elif [ "$CERT_MODO" = autoridad ]; then
    tls="$PKI/central.crt $SEC/certificado.llave"   # IT-1264: el certificado de la autoridad propia (lo dejó preparar_red_local)
  else
    tls="$CORREO_CERT"
  fi
  if [ "$RED" = local ]; then   # solo el 443, sin ACME ni redirección; también por IP si se dio --ip
    direcciones="$DOMINIO"; [ -z "${IP_CENTRAL:-}" ] || direcciones="$DOMINIO, $IP_CENTRAL"
    caddyfile="$(llenar "$PAQUETE/plantillas/Caddyfile-local" "DIRECCIONES=$direcciones" "CERTIFICADO=$PKI/central.crt" "LLAVE=$SEC/certificado.llave" "PUERTO=$PUERTO_INTERNO")"
  else
    caddyfile="$(llenar "$PAQUETE/plantillas/Caddyfile" "DOMINIO=$DOMINIO" "TLS=$tls" "PUERTO=$PUERTO_INTERNO")"
  fi
  caddyfile="$(ligar_caddyfile "$caddyfile")"
  escribir_si_cambia "$CARPETA/proxy/Caddyfile" 644 root:root "$caddyfile" && cambio=1
  "$bin" validate --config "$CARPETA/proxy/Caddyfile" --adapter caddyfile > /dev/null 2>&1 || die "Caddy no acepta el Caddyfile generado ($CARPETA/proxy/Caddyfile)."
  unidad="[Unit]
Description=Caddy, proxy HTTPS del central ($SERVICIO)
After=network.target $UNIDAD
Wants=$UNIDAD

[Service]
User=$USUARIO_CADDY
Environment=XDG_DATA_HOME=$CARPETA/caddy-datos XDG_CONFIG_HOME=$CARPETA/caddy-datos
ExecStart=$bin run --config $CARPETA/proxy/Caddyfile --adapter caddyfile
AmbientCapabilities=CAP_NET_BIND_SERVICE
Restart=on-failure
RestartSec=5
NoNewPrivileges=true
PrivateTmp=true
ProtectHome=true
LimitNOFILE=65535

[Install]
WantedBy=multi-user.target"
  if escribir_si_cambia "/etc/systemd/system/$UNIDAD_CADDY" 644 root:root "$unidad"; then systemctl daemon-reload; cambio=1; fi
  # IT-735: refuerzo de Caddy como drop-in (la unidad se escribe arriba; el endurecimiento va aparte y se reaplica en cada corrida).
  if escribir_dropin "$UNIDAD_CADDY" endurecimiento.conf "$(llenar "$PAQUETE/plantillas/endurecimiento-caddy.conf" "ESTADO=$CARPETA/caddy-datos")"; then systemctl daemon-reload; cambio=1; fi
  systemctl enable "$UNIDAD_CADDY" > /dev/null 2>&1
  # IT-1263: el Caddyfile lleva "admin off" y "caddy reload" necesita esa interfaz: no hay recarga, todo cambio (también solo del Caddyfile) reinicia.
  if ! systemctl is-active --quiet "$UNIDAD_CADDY"; then systemctl start "$UNIDAD_CADDY"
  elif [ "$cambio" = 1 ]; then systemctl restart "$UNIDAD_CADDY"; fi
}

# ---------------------------------------------------------------- comprobación final (§5)
codigo_http() {  # CODIGO_ARCHIVO_CUERPO URL [opciones de curl]: imprime el código; el cuerpo queda en el archivo
  local cuerpo="$1" url="$2"; shift 2
  curl -sS --max-time 15 -o "$cuerpo" -w '%{http_code}' "$@" "$url" 2> /dev/null || printf '000'
}
esperar_salud_interna() {  # segundos
  local i
  for i in $(seq 1 "$1"); do
    [ "$(systemctl show -p NRestarts --value "$UNIDAD" 2> /dev/null || echo 0)" -ge 2 ] && return 1
    systemctl is-active --quiet "$UNIDAD" && curl -fsS --max-time 5 "http://127.0.0.1:$PUERTO_INTERNO/api/v1/salud" 2> /dev/null | grep -q '"modo":"central"' && return 0
    sleep 1
  done
  return 1
}
verificar_instalacion() {
  local cuerpo="$TMP_MYSQL/cuerpo" i ok=0 opciones=(--resolve "$DOMINIO:443:127.0.0.1") url="https://$DOMINIO"
  if [ "$CERT_MODO" = archivo ]; then opciones+=(-k)
  elif [ "$RED" = local ]; then opciones+=(--cacert "$PKI/autoridad-central.crt")   # IT-1264: con la autoridad, nunca -k
  fi
  esperar_salud_interna 90 || { journalctl -u "$UNIDAD" -n 30 --no-pager >&2 || true; echo "El servicio no responde la salud con modo=central." >&2; return 1; }
  for i in $(seq 1 60); do   # Caddy puede tardar en conseguir el certificado
    [ "$(codigo_http "$cuerpo" "$url/api/v1/salud" "${opciones[@]}")" = 200 ] && grep -q '"modo":"central"' "$cuerpo" && { ok=1; break; }
    sleep 2
  done
  [ "$ok" = 1 ] || { echo "https://$DOMINIO/api/v1/salud no respondió 200 con modo=central." >&2; return 1; }
  [ "$(codigo_http "$cuerpo" "$url/" "${opciones[@]}")" = 200 ] && grep -qi '<html' "$cuerpo" || { echo "El portal no responde en /." >&2; return 1; }
  [ "$(codigo_http "$cuerpo" "$url/una/ruta/del/portal" "${opciones[@]}")" = 200 ] && grep -qi '<html' "$cuerpo" || { echo "El portal no cae a index.html en una ruta interna." >&2; return 1; }
  systemctl is-enabled --quiet "$UNIDAD" && systemctl is-enabled --quiet "$UNIDAD_CADDY" || { echo "Los servicios no arrancan solos con el sistema." >&2; return 1; }
  [ "$MYSQL_MODO" = existente ] || systemctl is-enabled --quiet "$UNIDAD_MYSQL" || { echo "MySQL no arranca solo con el sistema." >&2; return 1; }
  return 0
}
vencimiento_certificado() {
  local fin
  fin="$(openssl s_client -connect 127.0.0.1:443 -servername "$DOMINIO" < /dev/null 2> /dev/null | openssl x509 -noout -enddate 2> /dev/null | cut -d= -f2 || true)"
  [ -z "$fin" ] || date -u -d "$fin" +%F 2> /dev/null || printf '%s' "$fin"
}
