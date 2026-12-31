#!/usr/bin/env bash
# IT-1266 (enmienda de SPEC-INS-002, DEC-342; CA-19, CA-20, CA-23): la autoridad del central en red local: su llave va en el respaldo y la restauración conserva
# su huella (CA-23); renovación del certificado (CA-19) y rotación de la autoridad (CA-20). Instala el central de verdad con el paquete del empaquetador.
# Cambia el sistema (usuarios, unidades de systemd, MySQL, Caddy, /etc/hosts): corre SOLO en una máquina desechable, la VM del runner.
# Uso (como administrador): probar-central-autoridad.sh --paquete <plataforma-central-*.tar.gz>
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
SV="prueba-central-au"; C="/opt/prueba-central-au"; DOM="central-au.prueba.test"; SEC="$C/secretos"; PKI="$C/pki"; REM="/srv/prueba-au-remoto"
[ ! -e "$C" ] && [ ! -e "/etc/systemd/system/$SV.service" ] && ! getent passwd "$SV" > /dev/null || { echo "Ya hay una instalación '$SV': no se pisa." >&2; exit 2; }
for p in 80 443 3306 5080; do puerto_ocupado "$p" && { echo "El puerto $p está ocupado: esta prueba necesita la máquina libre." >&2; exit 2; }; done
if command -v apt-get > /dev/null; then
  paquetes=()
  { [[ "$(ldconfig -p)" == *'libaio.so.1 '* ]] || [ -e /usr/lib/x86_64-linux-gnu/libaio.so.1t64 ]; } || { if apt-cache show libaio1t64 > /dev/null 2>&1; then paquetes+=(libaio1t64); else paquetes+=(libaio1); fi; }
  [[ "$(ldconfig -p)" == *'libnuma.so.1 '* ]] || paquetes+=(libnuma1)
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

[ ! -e "$REM" ] || { echo "Ya existe $REM: no se pisa." >&2; exit 2; }
mkdir -p "$REM"; mount -t tmpfs -o size=64m tmpfs "$REM"   # el destino del respaldo debe ser otro volumen
desmontar_extra() { umount "$REM" 2> /dev/null; rmdir "$REM" 2> /dev/null; }
trap 'set +e; desmontar; desmontar_extra; cat "$HOSTS_COPIA" > /etc/hosts; limpieza_basica' EXIT
huella_aut() { openssl x509 -in "$PKI/autoridad-central.crt" -noout -fingerprint -sha256 | cut -d= -f2; }
salud_validada() { curl -sS -o /dev/null -w '%{http_code}' --max-time 20 --cacert "$PKI/autoridad-central.crt" --resolve "$DOM:443:127.0.0.1" "https://$DOM/api/v1/salud"; }

# ---------------------------------------------------------------- la red de una restauración: sale de los parámetros del respaldo; sin RED (respaldo anterior a la enmienda), publico
# restaurar.sh corre instalar.sh en una carpeta con los parámetros del respaldo y sin VERSION. Aquí se ve con --ip pública, que SOLO se rechaza en publico
# («--ip solo se admite con --red local») y en local se rechaza por otra razón (no es privada): así se distingue qué red se tomó, sin instalar nada.
red_tomada() {  # PARÁMETROS: imprime publico o local según el mensaje de instalar.sh con una carpeta restaurada así
  rm -rf "$T/vieja"; mkdir -p "$T/vieja/configuracion"; printf "$1" > "$T/vieja/configuracion/parametros-instalacion.env"
  RC=0; "$PKG/instalar.sh" --carpeta "$T/vieja" --nombre-servicio "$SV-v" --dominio "$DOM" --ip 8.8.8.8 > "$T/terminal.txt" 2>&1 < /dev/null || RC=$?
  if grep -q 'solo se admite con --red local' "$T/terminal.txt"; then echo publico; else echo local; fi
}
[ "$(red_tomada 'ROL=central\nRED=local\nIP=10.1.2.3\n')" = local ] || falla "restauración: con RED=local guardada debía tomarse local"
[ "$(red_tomada 'ROL=central\nRED=publico\n')" = publico ] || falla "restauración: con RED=publico guardada debía tomarse publico"
[ "$(red_tomada 'ROL=central\n')" = publico ] || falla "restauración: un respaldo sin RED (anterior a la enmienda) debía tomarse como publico"
pasa "restauración: la red sale de los parámetros del respaldo (local, publico) y un respaldo sin RED cuenta como publico"

# ---------------------------------------------------------------- CA-23: el respaldo lleva la llave de la autoridad y la restauración conserva la huella
IPL="$(hostname -I 2> /dev/null | tr ' ' '\n' | grep -E '^(10\.|192\.168\.|172\.(1[6-9]|2[0-9]|3[01])\.)' | head -1 || true)"   # una IP privada de este equipo (para probar que la restauración conserva IP y red)
inst --red local --dominio "$DOM" ${IPL:+--ip "$IPL"} --mysql instalar --respaldo-destino "$REM"
[ "$RC" -eq 0 ] || [ "$RC" -eq 4 ] || { tail -30 "$T/terminal.txt" >&2; falla "CA-23: la instalación en red local con respaldo debía terminar con 0 o 4 (salió $RC)"; }
grep -q 'obliga a reinstalar la confianza en todas las sucursales' "$T/terminal.txt" || falla "CA-23: al configurar el respaldo en red local debía salir el aviso de la llave de la autoridad (P-4)"
pasa "CA-23 al configurar el respaldo en red local sale el aviso de P-4"
[ -s "$SEC/autoridad/autoridad-central.llave" ] || falla "CA-23: faltaba la llave de la autoridad tras instalar"
CLAVE_REC="$(cat "$SEC/respaldo.clave")"
HUELLA_ANTES="$(huella_aut)"; LLAVE_ANTES="$(sha256sum < "$SEC/autoridad/autoridad-central.llave")"
# Sin la llave el respaldo FALLA (un respaldo que no puede conservar la autoridad no sirve).
mv "$SEC/autoridad/autoridad-central.llave" "$T/llave.guardada"
RC=0; "$C/respaldo.sh" > "$T/respaldo-sin-llave.txt" 2>&1 || RC=$?
mv "$T/llave.guardada" "$SEC/autoridad/autoridad-central.llave"
[ "$RC" -eq 1 ] && grep -q 'falta la autoridad o su llave' "$T/respaldo-sin-llave.txt" || { cat "$T/respaldo-sin-llave.txt" >&2; falla "CA-23: sin la llave de la autoridad el respaldo debía salir con 1 y decir por qué (salió $RC)"; }
pasa "CA-23 sin la llave de la autoridad el respaldo falla con un mensaje claro"
sleep 1.1; "$C/respaldo.sh" > "$T/respaldo.txt" 2>&1 || { cat "$T/respaldo.txt" >&2; falla "CA-23: el respaldo con la autoridad debía salir con 0"; }
ARCH="$(find "$REM" -maxdepth 1 -type f -name "plataforma-$SV-central-*.respaldo" | LC_ALL=C sort | tail -1)"; [ -n "$ARCH" ] || falla "CA-23: no quedó un respaldo en el destino"
cp "$ARCH" "$T/r.respaldo"
if [ -z "$MYSQL_PKG" ] && [ -n "$(find "$C/descargas" -name 'mysql-*.tar.xz' -print -quit 2> /dev/null)" ]; then
  cp "$(find "$C/descargas" -name 'mysql-*.tar.xz' -print -quit)" "$T/"; MYSQL_PKG="$(find "$T" -maxdepth 1 -name 'mysql-*.tar.xz' -print -quit)"
fi
PM=(); [ -z "$MYSQL_PKG" ] || PM=(--paquete-mysql "$MYSQL_PKG")
RC=0; "$C/desinstalar.sh" --carpeta "$C" --borrar-todo --confirmo-borrar-todo > "$T/terminal.txt" 2>&1 || RC=$?
[ "$RC" -eq 0 ] && [ ! -e "$C" ] || { cat "$T/terminal.txt" >&2; falla "CA-23 (preparación): desinstalar --borrar-todo debía salir con 0 y dejar el equipo limpio"; }
# Un respaldo de este central local al que se le quitó la llave de la autoridad (se descifra, se quita, se rehace el manifiesto y se vuelve a cifrar con la misma clave):
# restaurarlo de verdad debe negarse con 3, sin crear la carpeta, otra autoridad ni unidades.
# shellcheck source=../linux/lib/cifrado.sh
. "$PKG/lib/cifrado.sh"
mkdir "$T/sl"; descifrar_archivo "$T/r.respaldo" "$T/sl.tgz" "$CLAVE_REC" 2> /dev/null && tar -xzf "$T/sl.tgz" -C "$T/sl" && [ -s "$T/sl/secretos/autoridad/autoridad-central.llave" ] || falla "CA-23 (preparación): no se pudo abrir el respaldo para quitarle la llave"
rm -rf "$T/sl/secretos/autoridad"; ( cd "$T/sl" && find . -type f ! -name MANIFIESTO.sha256 -print0 | LC_ALL=C sort -z | xargs -0 sha256sum > MANIFIESTO.sha256 ) && tar -C "$T/sl" -czf "$T/sl2.tgz" . && cifrar_archivo "$T/sl2.tgz" "$T/sin-llave.respaldo" "$CLAVE_REC" || falla "CA-23 (preparación): no se pudo rehacer el respaldo sin la llave"
RC=0; printf '' | PLATAFORMA_CLAVE_RECUPERACION="$CLAVE_REC" "$PKG/restaurar.sh" --carpeta "$C" --nombre-servicio "$SV" --respaldo "$T/sin-llave.respaldo" --clave-firma ninguna "${PM[@]}" > "$T/terminal.txt" 2>&1 || RC=$?
[ "$RC" -eq 3 ] && grep -q 'no trae la llave de su autoridad' "$T/terminal.txt" && [ ! -e "$C" ] && ! getent passwd "$SV" > /dev/null && [ -z "$(find /etc/systemd/system -maxdepth 1 -name "$SV*" -print -quit)" ] \
  || { cat "$T/terminal.txt" >&2; falla "CA-23: restaurar de verdad un respaldo local SIN la llave de la autoridad debía salir con 3 sin crear carpeta, otra autoridad ni unidades (salió $RC)"; }
pasa "CA-23 un respaldo local sin la llave de la autoridad se niega al restaurar (3), sin crear carpeta, autoridad ni unidades"
RC=0; printf '' | PLATAFORMA_CLAVE_RECUPERACION="$CLAVE_REC" "$PKG/restaurar.sh" --carpeta "$C" --nombre-servicio "$SV" --respaldo "$T/r.respaldo" --clave-firma ninguna "${PM[@]}" > "$T/terminal.txt" 2>&1 || RC=$?
[ "$RC" -eq 0 ] || [ "$RC" -eq 4 ] || { tail -30 "$T/terminal.txt" >&2; falla "CA-23: la restauración debía salir con 0 o 4 (salió $RC)"; }
[ "$(huella_aut)" = "$HUELLA_ANTES" ] || falla "CA-23: la huella de la autoridad cambió al restaurar (la sucursal tendría que repetir confiar-central)"
[ "$(sha256sum < "$SEC/autoridad/autoridad-central.llave")" = "$LLAVE_ANTES" ] || falla "CA-23: la llave de la autoridad no volvió igual"
[ "$(stat -c %a "$SEC/autoridad/autoridad-central.llave")" = 600 ] && [ "$(stat -c %a "$SEC/autoridad")" = 700 ] || falla "CA-23: permisos de la llave de la autoridad (600) o de su carpeta (700)"
[ "$(stat -c %U:%G "$SEC/autoridad/autoridad-central.llave")" = root:root ] && [ "$(stat -c %U:%G "$SEC/autoridad")" = root:root ] || falla "CA-23: la llave restaurada de la autoridad y su carpeta deben ser de root:root"
openssl verify -CAfile "$PKI/autoridad-central.crt" -purpose sslserver "$PKI/central.crt" > /dev/null 2>&1 || falla "CA-23: el certificado emitido tras restaurar no valida con la autoridad conservada"
[ "$(salud_validada)" = 200 ] || falla "CA-23: tras restaurar, la salud debía responder 200 validada con la MISMA autoridad"
grep -qx 'RED=local' "$C/configuracion/parametros-instalacion.env" || falla "CA-23: la restauración debía conservar RED=local (no pasar a publico)"
if [ -n "$IPL" ]; then
  grep -qx "IP=$IPL" "$C/configuracion/parametros-instalacion.env" && [[ "$(openssl x509 -in "$PKI/central.crt" -noout -checkip "$IPL")" == *'does match'* ]] || falla "CA-23: la restauración debía conservar la IP guardada y emitir el certificado también para ella"
else echo "OMITE  CA-23: este equipo no tiene una IP privada para probar --ip"; fi
[ ! -e "/etc/systemd/system/$SV-renovar-certificado.timer" ] || systemctl is-active --quiet "$SV-renovar-certificado.timer" || falla "CA-23: tras restaurar en red local la renovación diaria debía quedar activa"
pasa "CA-23 restaurar en un equipo limpio conserva la huella y la llave de la autoridad, emite otro certificado y responde validado con ella"

# ---------------------------------------------------------------- CA-19: renovación diaria del certificado
RU="$SV-renovar-certificado"
[ -f "/etc/systemd/system/$RU.service" ] && [ -f "/etc/systemd/system/$RU.timer" ] && systemctl is-enabled --quiet "$RU.timer" && systemctl is-active --quiet "$RU.timer" \
  || falla "CA-19: en red local la renovación diaria debía quedar instalada, habilitada y activa"
grep -q '^Persistent=true' "/etc/systemd/system/$RU.timer" && grep -q '^OnCalendar=daily' "/etc/systemd/system/$RU.timer" || falla "CA-19: el temporizador debe ser diario y Persistent=true"
huella_servida() { echo | openssl s_client -connect 127.0.0.1:443 -servername "$DOM" 2> /dev/null | openssl x509 -noout -fingerprint -sha256 2> /dev/null; }
huella_archivo() { openssl x509 -in "$PKI/central.crt" -noout -fingerprint -sha256; }
pid_caddy() { systemctl show -p MainPID --value "$SV-caddy.service"; }
dias_restantes() { echo $(( ($(date -u -d "$(openssl x509 -in "$PKI/central.crt" -noout -enddate | cut -d= -f2)" +%s) - $(date -u +%s)) / 86400 )); }
poner_certificado_de() {  # DÍAS: lo emite la autoridad con esa vigencia y lo deja en su lugar (como si ya llevara casi toda su vida), y Caddy lo sirve
  local d="$T/corto"; rm -rf "$d"; mkdir -p "$d"
  openssl ecparam -name prime256v1 -genkey -noout -out "$d/llave" 2> /dev/null
  openssl req -new -key "$d/llave" -subj "/CN=$DOM" -out "$d/sol" 2> /dev/null
  printf 'subjectAltName = DNS:%s\nbasicConstraints = critical, CA:FALSE\nkeyUsage = critical, digitalSignature\nextendedKeyUsage = serverAuth\n' "$DOM" > "$d/ext"
  openssl x509 -req -in "$d/sol" -CA "$PKI/autoridad-central.crt" -CAkey "$SEC/autoridad/autoridad-central.llave" -CAcreateserial -CAserial "$d/serie" -days "$1" -sha256 -extfile "$d/ext" -out "$d/crt" 2> /dev/null
  install -m 640 -o root -g "$SV-caddy" "$d/llave" "$SEC/certificado.llave"; install -m 644 "$d/crt" "$PKI/central.crt"
  systemctl restart "$SV-caddy.service"; for _ in $(seq 1 30); do [ -n "$(huella_servida)" ] && break; sleep 1; done
}
poner_certificado_de 10
[ "$(dias_restantes)" -le 10 ] || falla "CA-19 (preparación): el certificado de prueba debía quedar con 10 días o menos"
HUELLA_CORTA="$(huella_servida)"; PID_CORTO="$(pid_caddy)"
systemctl start "$RU.service" || { journalctl -u "$RU.service" -n 30 --no-pager >&2; falla "CA-19: la renovación con 10 días de vigencia debía terminar con éxito"; }
[ "$(systemctl show -p Result --value "$RU.service")" = success ] || falla "CA-19: la unidad de renovación debía quedar con Result=success"
for _ in $(seq 1 30); do [ -n "$(huella_servida)" ] && break; sleep 1; done
[ "$(huella_servida)" = "$(huella_archivo)" ] && [ "$(huella_servida)" != "$HUELLA_CORTA" ] || falla "CA-19: Caddy debía servir el certificado NUEVO sin intervención (el reinicio lo hace la tarea)"
[ "$(pid_caddy)" != "$PID_CORTO" ] || falla "CA-19: la renovación debía reiniciar Caddy"
[ "$(dias_restantes)" -ge 85 ] && [ "$(dias_restantes)" -le 91 ] || falla "CA-19: el certificado renovado debía durar 90 días (quedan $(dias_restantes))"
openssl verify -CAfile "$PKI/autoridad-central.crt" -purpose sslserver "$PKI/central.crt" > /dev/null 2>&1 || falla "CA-19: el certificado renovado debía validar con la MISMA autoridad"
[ "$(huella_aut)" = "$HUELLA_ANTES" ] || falla "CA-19: la renovación no debe cambiar la autoridad"
[ "$(salud_validada)" = 200 ] || falla "CA-19: tras renovar la salud debía responder 200 validada con la autoridad (la sucursal sigue conectada)"
[ ! -e "$PKI/central.crt.nuevo" ] && [ ! -e "$SEC/certificado.llave.nueva" ] || falla "CA-19: no deben quedar archivos temporales de la renovación"
pasa "CA-19 con 10 días de vigencia la tarea renueva a 90 días con la misma autoridad, reinicia Caddy y el enlace validado sigue respondiendo"
# Con vigencia de sobra no hace nada: ni archivos ni reinicio.
HUELLA_B="$(huella_archivo)"; PID_B="$(pid_caddy)"
systemctl start "$RU.service" || falla "CA-19: con vigencia de sobra la tarea debía terminar con éxito"
[ "$(huella_archivo)" = "$HUELLA_B" ] && [ "$(pid_caddy)" = "$PID_B" ] || falla "CA-19: con vigencia de sobra no debía cambiar el certificado ni reiniciar Caddy"
pasa "CA-19 con vigencia de sobra la tarea no cambia el certificado ni reinicia Caddy"
# Si la renovación falla (falta la llave de la autoridad), el vigente queda intacto y la unidad, fallida.
poner_certificado_de 10
HUELLA_C="$(huella_archivo)"; SERVIDA_C="$(huella_servida)"; PID_C="$(pid_caddy)"
mv "$SEC/autoridad/autoridad-central.llave" "$T/llave.apartada"
if systemctl start "$RU.service"; then mv "$T/llave.apartada" "$SEC/autoridad/autoridad-central.llave"; falla "CA-19: sin la llave de la autoridad la renovación debía fallar"; fi
mv "$T/llave.apartada" "$SEC/autoridad/autoridad-central.llave"
[ "$(systemctl show -p Result --value "$RU.service")" != success ] || falla "CA-19: la unidad debía quedar fallida"
[ "$(huella_archivo)" = "$HUELLA_C" ] && [ "$(huella_servida)" = "$SERVIDA_C" ] && [ "$(pid_caddy)" = "$PID_C" ] || falla "CA-19: con la renovación fallida el certificado vigente debía quedar intacto y sin reinicio"
grep -q 'ALERTA renovación del certificado' "$C/registro/alertas.log" || falla "CA-19: la falla debía quedar en alertas.log"
systemctl reset-failed "$RU.service" 2> /dev/null || true
pasa "CA-19 si la renovación falla el certificado vigente queda intacto, sin reinicio, la unidad fallida y la línea en alertas.log"

# ---------------------------------------------------------------- CA-20: rotación de la autoridad en dos pasos
AUT_ANTES="$(huella_aut)"; CRT_AUT_ANTES="$T/autoridad-anterior.crt"; cp "$PKI/autoridad-central.crt" "$CRT_AUT_ANTES"
op() { RC=0; "$PKG/instalar.sh" --carpeta "$C" --nombre-servicio "$SV" "$@" > "$T/terminal.txt" 2>&1 < /dev/null || RC=$?; }
op --activar-autoridad
[ "$RC" -eq 3 ] && grep -q 'corra primero --preparar-autoridad' "$T/terminal.txt" && [ "$(huella_aut)" = "$AUT_ANTES" ] || { cat "$T/terminal.txt" >&2; falla "CA-20: activar sin haber preparado debía salir con 3 y no cambiar la autoridad (salió $RC)"; }
op --preparar-autoridad --activar-autoridad
[ "$RC" -eq 2 ] || falla "CA-20: pedir los dos pasos juntos debía salir con 2 (salió $RC)"
op --preparar-autoridad
[ "$RC" -eq 0 ] || { cat "$T/terminal.txt" >&2; falla "CA-20: --preparar-autoridad debía salir con 0 (salió $RC)"; }
SIG="$PKI/autoridad-central-siguiente.crt"
[ -s "$SIG" ] && [ -s "$SEC/autoridad/siguiente/autoridad-central.llave" ] || falla "CA-20: faltan la autoridad siguiente o su llave"
[ "$(stat -c %a "$SEC/autoridad/siguiente/autoridad-central.llave")" = 600 ] && [ "$(stat -c %a "$SEC/autoridad/siguiente")" = 700 ] || falla "CA-20: permisos de la llave siguiente (600) o de su carpeta (700)"
HUELLA_SIG="$(openssl x509 -in "$SIG" -noout -fingerprint -sha256 | cut -d= -f2)"
[ "$HUELLA_SIG" != "$AUT_ANTES" ] && [[ "$(tr -d ' \n:' < "$T/terminal.txt")" == *"$(tr -d '\n:' <<< "$HUELLA_SIG")"* ]] || falla "CA-20: la autoridad siguiente debía ser distinta y mostrar su huella"
[ "$(huella_aut)" = "$AUT_ANTES" ] && [ "$(salud_validada)" = 200 ] || falla "CA-20: preparar no debe cambiar la autoridad que se usa ni cortar el enlace"
[[ "$(openssl x509 -in "$SIG" -noout -ext nameConstraints,basicConstraints 2> /dev/null)" == *"DNS:$DOM"* ]] && [[ "$(openssl x509 -in "$SIG" -noout -text)" == *'pathlen:0'* ]] || falla "CA-20: la siguiente debe llevar la misma restricción de nombres y pathlen 0"
cp "$SIG" "$T/autoridad-siguiente.crt"
op --preparar-autoridad
[ "$RC" -eq 0 ] && [ "$(openssl x509 -in "$SIG" -noout -fingerprint -sha256 | cut -d= -f2)" = "$HUELLA_SIG" ] || falla "CA-20: repetir --preparar-autoridad no debe crear otra"
pasa "CA-20 preparar crea la siguiente (misma restricción, huella mostrada), no cambia lo que se usa y repetirlo no crea otra"
PID_R="$(pid_caddy)"
op --activar-autoridad
[ "$RC" -eq 0 ] || { cat "$T/terminal.txt" >&2; falla "CA-20: --activar-autoridad debía salir con 0 (salió $RC)"; }
[ "$(huella_aut)" = "$HUELLA_SIG" ] || falla "CA-20: tras activar, la autoridad en uso debía ser la preparada"
[ -s "$PKI/autoridad-central-anterior.crt" ] && [ -s "$SEC/autoridad/anterior/autoridad-central.llave" ] || falla "CA-20: la autoridad anterior debía conservarse"
[ ! -e "$SIG" ] || falla "CA-20: la siguiente ya no debe figurar como pendiente"
[ "$(pid_caddy)" != "$PID_R" ] || falla "CA-20: activar debía reiniciar Caddy"
for _ in $(seq 1 30); do [ -n "$(huella_servida)" ] && break; sleep 1; done
openssl verify -CAfile "$T/autoridad-siguiente.crt" -purpose sslserver "$PKI/central.crt" > /dev/null 2>&1 || falla "CA-20: el certificado debía quedar firmado por la autoridad nueva"
! openssl verify -CAfile "$CRT_AUT_ANTES" -purpose sslserver "$PKI/central.crt" > /dev/null 2>&1 || falla "CA-20: el certificado no debía seguir validando con la autoridad anterior"
cat "$CRT_AUT_ANTES" "$T/autoridad-siguiente.crt" > "$T/ambas.crt"
conecta() { curl -sS -o /dev/null -w '%{http_code}' --max-time 20 --cacert "$1" --resolve "$DOM:443:127.0.0.1" "https://$DOM/api/v1/salud" 2> /dev/null || true; }
[ "$(conecta "$T/autoridad-siguiente.crt")" = 200 ] && [ "$(conecta "$T/ambas.crt")" = 200 ] || falla "CA-20: una sucursal que instaló la siguiente (sola o junto a la anterior) debía seguir conectada"
[ "$(conecta "$CRT_AUT_ANTES")" != 200 ] || falla "CA-20: una sucursal que NO instaló la siguiente debía rechazar el certificado"
pasa "CA-20 activar emite con la autoridad nueva: la sucursal que la instaló sigue conectada y la que no, rechaza el certificado"

# ---------------------------------------------------------------- alerta de la autoridad a 180 días (la de 14 días del certificado no cambia)
UA="$SV-alerta-certificado.service"; AL="$C/registro/alertas.log"; : > "$AL"
systemctl start "$UA" || { journalctl -u "$UA" -n 20 --no-pager >&2; falla "alerta: con la autoridad lejos de vencer y el certificado vigente la unidad debía terminar con éxito"; }
[ ! -s "$AL" ] || { cat "$AL" >&2; falla "alerta: con la autoridad a 10 años no debía haber ninguna línea"; }
cp "$PKI/autoridad-central.crt" "$T/aut.respaldo"
for dias in 200 150; do
  openssl req -x509 -newkey rsa:2048 -nodes -keyout "$T/aut-falsa.llave" -out "$PKI/autoridad-central.crt" -days "$dias" -subj "/CN=falsa" 2> /dev/null
  : > "$AL"
  if systemctl start "$UA"; then cp "$T/aut.respaldo" "$PKI/autoridad-central.crt"; [ "$dias" -ge 181 ] || falla "alerta: con la autoridad a $dias días la unidad debía quedar fallida"
  else cp "$T/aut.respaldo" "$PKI/autoridad-central.crt"; [ "$dias" -lt 181 ] || falla "alerta: con la autoridad a $dias días (más de 180) la unidad no debía fallar"; fi
  if [ "$dias" -ge 181 ]; then [ ! -s "$AL" ] || falla "alerta: a $dias días no debía haber línea"
  else grep -q 'la autoridad del central vence' "$AL" && grep -q 'preparar-autoridad' "$AL" || { cat "$AL" >&2; falla "alerta: a $dias días debía haber una línea de la autoridad con qué hacer"; }
  fi
done
systemctl reset-failed "$UA" 2> /dev/null || true
pasa "alerta: la autoridad avisa a 180 días o menos (unidad fallida y línea con la acción) y no a más de 180"

# En publico no hay tarea de renovación propia (Caddy renueva con ACME): al pasar de local a publico se quita.
openssl req -x509 -newkey rsa:2048 -nodes -keyout "$T/c.llave" -out "$T/c.crt" -days 20 -subj "/CN=$DOM" -addext "subjectAltName=DNS:$DOM" 2> /dev/null
inst --red publico --cambiar-red --dominio "$DOM" --certificado-archivo "$T/c.crt" --llave-certificado-archivo "$T/c.llave" --mysql instalar
[ "$RC" -eq 4 ] || { tail -25 "$T/terminal.txt" >&2; falla "CA-19: --cambiar-red a publico debía salir con 4 (salió $RC)"; }
[ ! -e "/etc/systemd/system/$RU.timer" ] && [ ! -e "/etc/systemd/system/$RU.service" ] && ! systemctl is-active --quiet "$RU.timer" || falla "CA-19: en publico no debe quedar la renovación diaria del certificado propio"
pasa "CA-19 en publico no se instala la tarea de renovación (y al pasar de local a publico se quita)"
inst --red publico --dominio "$DOM" --certificado-archivo "$T/c.crt" --llave-certificado-archivo "$T/c.llave" --mysql instalar
[ ! -e "/etc/systemd/system/$RU.timer" ] || falla "CA-19: repetir en publico no debe volver a instalar la renovación"

echo "Todas las pruebas de IT-1266 (autoridad) pasaron."
