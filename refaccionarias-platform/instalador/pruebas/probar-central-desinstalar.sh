#!/usr/bin/env bash
# IT-717 (SPEC-INS-002 §2 y §4.1: alerta del certificado, desinstalar y LEEME del central): instala el central de verdad con el paquete que arma el
# empaquetador, comprueba la alerta, desinstala conservando y con --borrar-todo, y reinstala. Cambia el sistema (usuarios, unidades de systemd, MySQL,
# Caddy): corre SOLO en una máquina desechable, la VM del runner.
# Uso (como administrador): probar-central-desinstalar.sh --paquete <plataforma-central-*.tar.gz>     [--solo-sintaxis: nada de lo anterior]
# Se niega a correr si encuentra ya una instalación con el nombre de prueba, o si la máquina no parece desechable
# (GITHUB_ACTIONS=true o PLATAFORMA_VM_DESECHABLE=1). Entorno opcional: PLATAFORMA_PAQUETE_MYSQL (archivo de MySQL ya bajado).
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

# ---------------------------------------------------------------- estáticas (corren en cualquier sistema)
for f in "$AQUI/probar-central-desinstalar.sh" "$INST/central/desinstalar.sh" "$INST/central/alerta-certificado.sh" "$INST/central/lib/alerta-certificado.sh"; do bash -n "$f" || falla "bash -n $f"; done
if command -v shellcheck > /dev/null; then
  shellcheck --severity=warning --exclude=SC1091,SC2034,SC2086,SC2155 -x "$AQUI/probar-central-desinstalar.sh" "$INST/central/desinstalar.sh" "$INST/central/alerta-certificado.sh" \
    "$INST/central/lib/alerta-certificado.sh" || falla "shellcheck"
  pasa "shellcheck limpio"
else echo "OMITE  shellcheck: no está instalado aquí (la CI lo corre)"; fi
# D-6: el LEEME trae lo que los mensajes del instalador prometen y no trae nada que cancele el empaquetado ni datos reales.
L="$INST/central/LEEME.md"
for t in libaio1 libaio1t64 libaio.so.1 libnuma1 "carpeta de root" "COPIAS HECHAS" actualizacion-en-curso registro/alertas.log "reenviarán desde" "Recuperación"; do
  grep -qF -- "$t" "$L" || falla "D-6: al LEEME le falta «$t»"
done
IPS="$(grep -oE '([0-9]{1,3}\.){3}[0-9]{1,3}' "$L" | grep -vx '127.0.0.1' || true)"
[ -z "$IPS" ] || falla "D-6: el LEEME trae una IPv4 distinta de 127.0.0.1: $IPS"
P1="PRIVATE"; P2=" KEY"; F1="Plataforma__Fiscal__"; F2="CfdiExpress__"; S1="Plataforma__Secretos__"; S2="ArchivoDeLlave"
! grep -nF -e "$P1$P2" -e "$F1$F2" -e "$S1$S2" "$L" || falla "D-6: el LEEME escribe un texto que cancela el empaquetado (DEC-265)"
pasa "D-6 LEEME: tiene lo que los mensajes prometen, sin IPv4 ajenas ni textos prohibidos"
[ "$SOLO_SINTAXIS" = 0 ] || { echo "Solo sintaxis y LEEME: listo."; exit 0; }

# ---------------------------------------------------------------- el entorno desechable
T="$(mktemp -d)"; chmod 700 "$T"
trap 'rm -rf "$T"' EXIT
# shellcheck source=../linux/lib/comun.sh
. "$INST/linux/lib/comun.sh"
# shellcheck source=../central/lib/central.sh
. "$INST/central/lib/central.sh"
[ -n "$PAQUETE_TAR" ] && [ -f "$PAQUETE_TAR" ] || { echo "Falta --paquete <tar.gz del central>" >&2; exit 2; }
[ "$(uname -s)" = Linux ] && [ -d /run/systemd/system ] && [ "$(id -u)" -eq 0 ] || { echo "Hace falta Linux con systemd y administrador (la VM del runner)." >&2; exit 2; }
{ [ "${GITHUB_ACTIONS:-}" = true ] || [ "${PLATAFORMA_VM_DESECHABLE:-}" = 1 ]; } || { echo "Esta prueba instala servicios de verdad: use la VM del runner (GITHUB_ACTIONS=true) o PLATAFORMA_VM_DESECHABLE=1." >&2; exit 2; }
SV="prueba-desinst"; C="/opt/prueba-desinst"; DOM="central.prueba.test"; BD="central"
[ ! -e "$C" ] && [ ! -e "/etc/systemd/system/$SV.service" ] && ! getent passwd "$SV" > /dev/null || { echo "Ya hay una instalación '$SV': no se pisa." >&2; exit 2; }
for p in 80 443 3306 5080; do puerto_ocupado "$p" && { echo "El puerto $p está ocupado: esta prueba necesita la máquina libre." >&2; exit 2; }; done
# Dependencias del sistema de MySQL: solo aquí, en la VM desechable (el instalador no instala paquetes).
# El MySQL genérico enlaza libaio.so.1 y libnuma.so.1; en Ubuntu 24.04 o más nuevo libaio1t64 entrega libaio.so.1t64 y el enlace lo crea el instalador (IT-1269).
# ldconfig indexa por el SONAME del archivo real, no por el nombre de un enlace: se mira también el directorio (el cargador sí lo encuentra por nombre).
BIBDIRS="/usr/lib/x86_64-linux-gnu /lib/x86_64-linux-gnu /usr/lib64 /usr/lib"
hay_biblioteca() {  # NOMBRE (libaio.so.1)
  local d b; b="$(ldconfig -p 2> /dev/null || true)"
  grep -qF "$1 " <<< "$b" && return 0
  for d in $BIBDIRS; do [ -e "$d/$1" ] && return 0; done
  return 1
}
if command -v apt-get > /dev/null; then
  paquetes=()
  hay_biblioteca libaio.so.1 || { if apt-cache show libaio1t64 > /dev/null 2>&1; then paquetes+=(libaio1t64); else paquetes+=(libaio1); fi; }
  hay_biblioteca libnuma.so.1 || paquetes+=(libnuma1)
  if [ ${#paquetes[@]} -gt 0 ]; then
    echo "apt-get: instalando ${paquetes[*]}"
    DEBIAN_FRONTEND=noninteractive apt-get update -qq > "$T/apt.txt" 2>&1 || { tail -5 "$T/apt.txt" >&2; falla "apt-get update falló"; }
    DEBIAN_FRONTEND=noninteractive apt-get install -y "${paquetes[@]}" >> "$T/apt.txt" 2>&1 || { tail -5 "$T/apt.txt" >&2; falla "apt-get install falló"; }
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
for f in instalar.sh desinstalar.sh alerta-certificado.sh; do [ -x "$PKG/$f" ] || falla "el paquete no trae $f"; done
for f in lib/alerta-certificado.sh plantillas/alerta-certificado.service plantillas/alerta-certificado.timer; do [ -f "$PKG/$f" ] || falla "el paquete no trae $f"; done
cert() {  # DÍAS PREFIJO: certificado autofirmado desechable de esos días en $T/PREFIJO.crt y .llave
  openssl req -x509 -newkey rsa:2048 -nodes -keyout "$T/$2.llave" -out "$T/$2.crt" -days "$1" -subj "/CN=$DOM" -addext "subjectAltName=DNS:$DOM" 2> /dev/null
}
cert 30 c30; cert 14 c14; cert 15 c15
COMUN=(--red publico --carpeta "$C" --nombre-servicio "$SV" --dominio "$DOM" --certificado-archivo "$T/c30.crt" --llave-certificado-archivo "$T/c30.llave")
MYSQL_PKG="${PLATAFORMA_PAQUETE_MYSQL:-}"; [ -z "$MYSQL_PKG" ] || COMUN+=(--paquete-mysql "$MYSQL_PKG")
NUEVA=(--operador-correo operador@prueba.test --operador-organizacion-nombre "Proveedor de prueba" --admin-correo admin@cliente.test --organizacion "Cliente de prueba")
UNIDADES=("$SV-respaldo.timer" "$SV-alerta-certificado.timer" "$SV-respaldo.service" "$SV-alerta-certificado.service" "$SV-caddy.service" "$SV.service" "$SV-mysql.service")
RC=0
inst() { local entrada="$1"; shift; RC=0; printf '%s' "$entrada" | "$PKG/instalar.sh" "${COMUN[@]}" "$@" > "$T/terminal.txt" 2>&1 || RC=$?; }
desinst() { RC=0; "$PKG/desinstalar.sh" "$@" > "$T/terminal.txt" 2>&1 || RC=$?; }
desmontar() {
  set +e
  systemctl disable --now "${UNIDADES[@]}" > /dev/null 2>&1
  for u in "${UNIDADES[@]}"; do rm -f "/etc/systemd/system/$u"; done; rm -rf "/etc/systemd/system/$SV-caddy.service.d" "/etc/systemd/system/$SV-mysql.service.d"
  systemctl daemon-reload
  userdel "$SV" 2> /dev/null; userdel "$SV-db" 2> /dev/null; userdel "$SV-caddy" 2> /dev/null
  rm -rf "$C"
}
trap 'set +e; desmontar; rm -rf "$T"' EXIT
SSH_ANTES="$( { cat /etc/ssh/sshd_config /etc/ssh/sshd_config.d/* 2> /dev/null || true; } | sha256sum)"
ssl_esperar() { local i; for i in $(seq 1 60); do curl -sk --max-time 5 --resolve "$DOM:443:127.0.0.1" -o /dev/null "https://$DOM/api/v1/salud" && return 0; sleep 1; done; return 1; }

# ---------------------------------------------------------------- A-1: la alerta del certificado
inst "COPIAS HECHAS
" "${NUEVA[@]}" --clave-firma generar
[ "$RC" -eq 4 ] || { cat "$T/terminal.txt" >&2; falla "A-1: la instalación nueva debía salir con 4 (certificado de prueba) y salió $RC"; }
enlace_libaio
cp "$T/terminal.txt" "$T/terminal-nueva.txt"
SEC="$C/secretos"; ENT="$C/configuracion/servidor.env"; AL="$C/registro/alertas.log"
TA="/etc/systemd/system/$SV-alerta-certificado.timer"; UA="$SV-alerta-certificado.service"
systemctl is-enabled --quiet "$SV-alerta-certificado.timer" && systemctl is-active --quiet "$SV-alerta-certificado.timer" || falla "A-1: el temporizador de la alerta debe estar habilitado y activo"
grep -qxF 'OnCalendar=daily' "$TA" && grep -qxF 'Persistent=true' "$TA" || falla "A-1: el temporizador de la alerta debe tener OnCalendar=daily y Persistent=true"
systemctl start "$UA" || { journalctl -u "$UA" -n 20 --no-pager >&2; falla "A-1: con un certificado de 30 días la alerta debía terminar con éxito"; }
[ "$(systemctl show -p Result --value "$UA")" = success ] && [ ! -s "$AL" ] || falla "A-1: con 30 días no debía haber línea en alertas.log"
huella_servida() { echo | openssl s_client -connect 127.0.0.1:443 -servername "$DOM" 2> /dev/null | openssl x509 -noout -fingerprint -sha256 2> /dev/null; }
pid_caddy() { systemctl show -p MainPID --value "$SV-caddy.service"; }
cambiar_certificado() {  # PREFIJO: lo instala (misma versión); IT-1272: el instalador reinicia Caddy solo (sin reinicio manual) y sirve el certificado nuevo
  inst "" --certificado-archivo "$T/$1.crt" --llave-certificado-archivo "$T/$1.llave"
  [ "$RC" -eq 4 ] || { cat "$T/terminal.txt" >&2; falla "A-1: repetir con el certificado $1 debía salir con 4 (salió $RC)"; }
  ssl_esperar || falla "A-1: Caddy no responde con el certificado $1"
  [ "$(huella_servida)" = "$(openssl x509 -in "$T/$1.crt" -noout -fingerprint -sha256)" ] || falla "IT-1272: tras repetir con el certificado $1 el 443 no sirve el certificado nuevo (¿faltó el reinicio?)"
}
cambiar_certificado c14
if systemctl start "$UA"; then falla "A-1: con un certificado de 14 días la unidad debía quedar fallida"; fi
VENCE14="$(date -u -d "$(openssl x509 -in "$T/c14.crt" -noout -enddate | cut -d= -f2)" +%F)"
[ "$(wc -l < "$AL" | tr -d ' ')" = 1 ] && grep -qF "$DOM" "$AL" && grep -qF "$VENCE14" "$AL" || { cat "$AL" >&2; falla "A-1: con 14 días debía haber una línea con el dominio y la fecha en alertas.log"; }
DIARIO="$(journalctl -u "$UA" --no-pager 2> /dev/null || true)"
grep -qF "$DOM" <<< "$DIARIO" || falla "A-1: la línea de la alerta debía estar también en el journal"
cambiar_certificado c15
# IT-1272 criterio 2: repetir con el MISMO certificado y llave no reinicia Caddy (el PID no cambia).
PID_ANTES="$(pid_caddy)"; [ "${PID_ANTES:-0}" -gt 0 ] || falla "IT-1272: Caddy debía estar activo"
inst "" --certificado-archivo "$T/c15.crt" --llave-certificado-archivo "$T/c15.llave"
[ "$RC" -eq 4 ] || { cat "$T/terminal.txt" >&2; falla "IT-1272: repetir con el mismo certificado debía salir con 4 (salió $RC)"; }
[ "$(pid_caddy)" = "$PID_ANTES" ] || falla "IT-1272: repetir con el mismo certificado y llave no debía reiniciar Caddy (el PID cambió)"
pasa "IT-1272 un certificado nuevo se sirve sin reinicio manual y repetir el mismo no reinicia Caddy"
systemctl start "$UA" || { journalctl -u "$UA" -n 20 --no-pager >&2; falla "A-1: con 15 días la alerta debía terminar con éxito"; }
[ "$(wc -l < "$AL" | tr -d ' ')" = 1 ] || falla "A-1: con 15 días no debía agregarse una línea"
systemctl stop "$SV-caddy.service"
if systemctl start "$UA"; then falla "A-1: con Caddy detenido la unidad debía quedar fallida"; fi
[ "$(wc -l < "$AL" | tr -d ' ')" = 2 ] && grep -q 'no se pudo leer' <<< "$(tail -1 "$AL")" || { cat "$AL" >&2; falla "A-1: con Caddy detenido debía haber una línea de «no se pudo leer»"; }
systemctl start "$SV-caddy.service"; ssl_esperar || falla "A-1: Caddy no volvió a responder"
pasa "A-1 alerta: 30 y 15 días con éxito y sin línea; 14 días y Caddy detenido, unidad fallida con línea en alertas.log y journal"

# ---------------------------------------------------------------- D-1: desinstalar conservando
mkdir -p "$C/respaldos"; echo dato > "$C/respaldos/r.txt"
( umask 077; printf '[client]\nsocket=%s\nuser=root\npassword=%s\n' "$C/datos/mysql/mysql.sock" "$(cat "$SEC/mysql-administrador.clave")" > "$T/raiz.cnf" )
sql() { "$C/mysql/bin/mysql" --defaults-extra-file="$T/raiz.cnf" -N -B "$BD" -e "$1"; }
ORGS0="$(sql 'SELECT COUNT(*) FROM core_organizacion')"; INV0="$(sql 'SELECT COUNT(*) FROM core_invitacion')"
[ "$ORGS0" -ge 1 ] && [ "$INV0" -ge 1 ] || falla "D-1 (preparación): la instalación debía traer organizaciones e invitaciones"
systemctl stop "$SV-mysql.service"   # detiene también el servicio; así la suma de datos/mysql no cambia mientras se compara
suma_datos() { ( cd "$C/datos/mysql" && find . -type f -print0 | LC_ALL=C sort -z | xargs -0 sha256sum | sha256sum | cut -d' ' -f1 ); }
firma_antes="$(sha256sum "$SEC/firma/firma-versiones.pem")"; ent_antes="$(sha256sum "$ENT")"; pass_antes="$(sha256sum "$SEC"/mysql-*.clave)"; datos_antes="$(suma_datos)"
llaves_antes="$(sed -n 's/^Plataforma__Portal__.*=//p' "$ENT" | sha256sum)"
desinst --carpeta "$C"
[ "$RC" -eq 0 ] || { cat "$T/terminal.txt" >&2; falla "D-1: desinstalar debía salir con 0 (salió $RC)"; }
for u in "${UNIDADES[@]}"; do
  [ ! -e "/etc/systemd/system/$u" ] && [ ! -e "/etc/systemd/system/$u.d" ] && ! systemctl is-enabled --quiet "$u" 2> /dev/null && ! systemctl is-active --quiet "$u" 2> /dev/null || falla "D-1: la unidad $u debía quitarse"
done
for p in 80 443 5080 3306; do ! puerto_ocupado "$p" || falla "D-1: después de desinstalar, el puerto $p sigue escuchando"; done
[ "$(sha256sum "$SEC/firma/firma-versiones.pem")" = "$firma_antes" ] && [ "$(sha256sum "$ENT")" = "$ent_antes" ] && [ "$(sha256sum "$SEC"/mysql-*.clave)" = "$pass_antes" ] \
  && [ "$(suma_datos)" = "$datos_antes" ] || falla "D-1: datos/mysql, la clave de firma, servidor.env o las contraseñas cambiaron"
[ -f "$C/respaldos/r.txt" ] && [ -d "$C/pki" ] && getent passwd "$SV" > /dev/null && getent passwd "$SV-db" > /dev/null && getent passwd "$SV-caddy" > /dev/null || falla "D-1: debían seguir respaldos/, pki/ y los usuarios"
for x in servidor portal migraciones comando.sh instalar.sh respaldo.sh desinstalar.sh lib plantillas VERSION HUELLA; do [ ! -e "$C/$x" ] || falla "D-1: $x debía borrarse"; done
[ "$( { cat /etc/ssh/sshd_config /etc/ssh/sshd_config.d/* 2> /dev/null || true; } | sha256sum)" = "$SSH_ANTES" ] || falla "D-1: /etc/ssh cambió"
pasa "D-1 desinstalar conserva datos, clave de firma, llaves, contraseñas, respaldos, pki y usuarios; quita 7 unidades, archivos y puertos"

# ---------------------------------------------------------------- D-2: reinstalar después de desinstalar
inst "" "${NUEVA[@]}" --clave-firma generar
[ "$RC" -eq 4 ] || { cat "$T/terminal.txt" >&2; falla "D-2: reinstalar debía salir con 4 y salió $RC"; }
orgs="$(sql 'SELECT COUNT(*) FROM core_organizacion')"; inv="$(sql 'SELECT COUNT(*) FROM core_invitacion')"
[ "$orgs" = "$ORGS0" ] && [ "$inv" = "$INV0" ] || falla "D-2: no debía haber organizaciones ni invitaciones nuevas (había $ORGS0 y $INV0; hay $orgs y $inv)"
! grep -q 'se muestra una vez' "$T/terminal.txt" || falla "D-2: reinstalar no debía mostrar invitaciones nuevas"
[ "$(sha256sum "$SEC/firma/firma-versiones.pem")" = "$firma_antes" ] && [ "$(sha256sum "$SEC"/mysql-*.clave)" = "$pass_antes" ] \
  && [ "$(sed -n 's/^Plataforma__Portal__.*=//p' "$ENT" | sha256sum)" = "$llaves_antes" ] \
  || falla "D-2: cambiaron la clave de firma, las llaves del portal o las contraseñas"
[ "$(curl -sk --max-time 15 --resolve "$DOM:443:127.0.0.1" -o /dev/null -w '%{http_code}' "https://$DOM/api/v1/salud")" = 200 ] || falla "D-2: la salud debía dar 200"
pasa "D-2 reinstalar: 4, mismas llaves y contraseñas, sin organizaciones ni invitaciones nuevas, salud 200"

# ---------------------------------------------------------------- D-3: con actualizacion-en-curso
touch "$C/actualizacion-en-curso"
desinst --carpeta "$C"
[ "$RC" -eq 0 ] && [ -d "$C/servidor" ] && [ -f "$C/VERSION" ] && grep -q 'AVISO' "$T/terminal.txt" || { cat "$T/terminal.txt" >&2; falla "D-3: con actualizacion-en-curso debía conservar servidor/ y VERSION y avisar"; }
[ ! -e "/etc/systemd/system/$SV.service" ] || falla "D-3: aun así debía quitar las unidades"
rm -f "$C/actualizacion-en-curso"
inst "" "${NUEVA[@]}" --clave-firma generar
[ "$RC" -eq 4 ] || { cat "$T/terminal.txt" >&2; falla "D-3: después de quitar la marca, repetir la instalación debía salir con 4 (salió $RC)"; }
pasa "D-3 con actualizacion-en-curso conserva los archivos y avisa; sin la marca, repetir sale con 4"

# ---------------------------------------------------------------- D-4: cortafuegos (un ufw simulado en el PATH)
mkdir "$T/shim"
cat > "$T/shim/ufw" <<'UFW'
#!/usr/bin/env bash
printf '%s\n' "$*" >> "$UFW_LOG"
case "$1" in
  show) cat "$UFW_REGLAS";;
  status) echo "Status: active";;
  delete) exit 0;;
esac
UFW
chmod 755 "$T/shim/ufw"
printf "ufw allow 22/tcp\nufw allow 80/tcp comment '%s'\nufw allow 443/tcp comment '%s'\nufw allow 443/tcp comment 'otro-servicio'\n" "$SV" "$SV" > "$T/reglas.txt"
printf 'ufw 80 %s\nufw 443 %s\n' "$SV" "$SV" > "$C/configuracion/cortafuegos.abierto"
: > "$T/ufw.log"
RC=0; PATH="$T/shim:$PATH" UFW_LOG="$T/ufw.log" UFW_REGLAS="$T/reglas.txt" "$PKG/desinstalar.sh" --carpeta "$C" > "$T/terminal.txt" 2>&1 || RC=$?
[ "$RC" -eq 0 ] || { cat "$T/terminal.txt" >&2; falla "D-4: desinstalar debía salir con 0 (salió $RC)"; }
[ "$(grep -c '^delete' "$T/ufw.log")" = 2 ] && grep -qxF 'delete allow 80/tcp' "$T/ufw.log" && grep -qxF 'delete allow 443/tcp' "$T/ufw.log" && ! grep -q '22' <<< "$(grep '^delete' "$T/ufw.log")" \
  || { cat "$T/ufw.log" >&2; falla "D-4: debía borrar solo 80 y 443 de este servicio, nunca la 22 ni la ajena"; }
pasa "D-4 cortafuegos: solo el 80 y el 443 anotados de este servicio; nunca el 22 ni la regla ajena"

# ---------------------------------------------------------------- D-5: negativas de --borrar-todo y borrado de verdad
desinst --carpeta "$C" --borrar-todo
[ "$RC" -eq 2 ] && [ -d "$C/datos" ] || falla "D-5: --borrar-todo sin confirmar debía salir con 2 sin tocar nada (salió $RC)"
mkdir -p "$T/suc/configuracion"; printf 'SUC_CODIGO=X\n' > "$T/suc/configuracion/parametros-instalacion.env"
desinst --carpeta "$T/suc" --borrar-todo --confirmo-borrar-todo
[ "$RC" -eq 3 ] && [ -f "$T/suc/configuracion/parametros-instalacion.env" ] || falla "D-5: una carpeta con SUC_CODIGO= debía salir con 3 y quedar intacta (salió $RC)"
mkdir -p "$T/vacia"; touch "$T/vacia/dato"
desinst --carpeta "$T/vacia" --borrar-todo --confirmo-borrar-todo
[ "$RC" -eq 3 ] && [ -f "$T/vacia/dato" ] || falla "D-5: una carpeta sin señales de instalación debía salir con 3 y quedar intacta (salió $RC)"
desinst --carpeta /opt --borrar-todo --confirmo-borrar-todo
[ "$RC" -eq 2 ] || falla "D-5: --carpeta /opt debía salir con 2 (salió $RC)"
ln -s "$C" "$T/enlace"
desinst --carpeta "$T/enlace" --borrar-todo --confirmo-borrar-todo
[ "$RC" -eq 3 ] && [ -d "$C/datos" ] || falla "D-5: con un enlace en el camino debía salir con 3 sin tocar nada (salió $RC)"
desinst --carpeta "$C" --borrar-todo --confirmo-borrar-todo
[ "$RC" -eq 0 ] || { cat "$T/terminal.txt" >&2; falla "D-5: --borrar-todo debía salir con 0 (salió $RC)"; }
[ ! -e "$C" ] && ! getent passwd "$SV" > /dev/null && ! getent passwd "$SV-db" > /dev/null && ! getent passwd "$SV-caddy" > /dev/null \
  && [ -z "$(find /etc/systemd/system -maxdepth 1 -name "$SV*" -print -quit)" ] || falla "D-5: --borrar-todo debía dejar sin carpeta, usuarios ni unidades"
pasa "D-5 --borrar-todo: sin confirmar 2, sucursal y carpeta sin señales 3, /opt 2, enlace 3; de verdad no deja carpeta, usuarios ni unidades"
echo "Todas las pruebas de IT-717 (alerta, desinstalar y LEEME) pasaron."
