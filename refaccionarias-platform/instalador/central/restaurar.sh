#!/usr/bin/env bash
# Restaura un central desde un respaldo, en un equipo limpio (SPEC-INS-002 §2.1, IT-717, D-3). Corre desde la carpeta del paquete, como administrador.
# Pasa por instalar.sh con los archivos del respaldo ya en su lugar (así se reutilizan las contraseñas, las llaves del portal y los parámetros) y
# después, con el servicio detenido, carga la base, corre "migrar" y arranca.
# Uso: sudo PLATAFORMA_CLAVE_RECUPERACION=... ./restaurar.sh --respaldo ARCHIVO --clave-firma archivo:RUTA|ninguna [opciones de instalar.sh]
#   --clave-archivo ARCHIVO   la clave de recuperación en un archivo (si no, la variable de entorno o se teclea; nunca como argumento)
#   Se pasan tal cual a instalar.sh: --carpeta --nombre-servicio --mysql --mysql-anfitrion --mysql-puerto --mysql-admin-usuario --paquete-mysql
#   --certificado-archivo --llave-certificado-archivo --respaldo-destino
# Códigos: 0 correcto · 1 falló (se quita solo lo que se creó) · 2 uso · 3 se niega sin cambiar nada · 4 restaurado con avisos de instalar.sh.
set -euo pipefail
PAQUETE="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
# shellcheck source=../linux/lib/comun.sh
. "$PAQUETE/lib/comun.sh"
# shellcheck source=../linux/lib/cifrado.sh
. "$PAQUETE/lib/cifrado.sh"
# shellcheck source=lib/central.sh
. "$PAQUETE/lib/central.sh"
atrapar_senales

RESPALDO=""; CLAVE_FIRMA=""; CLAVE_ARCHIVO=""; CARPETA=/opt/plataforma-central; SERVICIO_OPCION=""
PASAR=()
while [ $# -gt 0 ]; do
  case "$1" in
    --ayuda|-h|--help) sed -n '2,10p' "$0"; exit 0;;
  esac
  [ $# -ge 2 ] || uso "Falta el valor de $1"
  case "$1" in
    --respaldo) RESPALDO="$2";; --clave-firma) CLAVE_FIRMA="$2";; --clave-archivo) CLAVE_ARCHIVO="$2";;
    --carpeta) CARPETA="$2"; PASAR+=("$1" "$2");; --nombre-servicio) SERVICIO_OPCION="$2"; PASAR+=("$1" "$2");;
    --mysql|--mysql-anfitrion|--mysql-puerto|--mysql-admin-usuario|--paquete-mysql|--certificado-archivo|--llave-certificado-archivo|--respaldo-destino) PASAR+=("$1" "$2");;
    *) uso "Opción desconocida: $1";;
  esac
  shift 2
done
[ -n "$RESPALDO" ] || uso "Falta --respaldo"
[ -n "$CLAVE_FIRMA" ] || uso "Falta --clave-firma archivo:<ruta>|ninguna (sin omisión)"
case "$CLAVE_FIRMA" in
  generar) uso "Al restaurar no se genera una clave de firma nueva: use archivo:<copia de la custodia> o ninguna";;
  ninguna|archivo:?*) ;;
  *) uso "--clave-firma debe ser archivo:<ruta> o ninguna";;
esac
[[ "$CARPETA" = /* ]] && [[ "$CARPETA" =~ ^[A-Za-z0-9_./-]+$ ]] && [[ "$CARPETA" != *'..'* ]] || uso "--carpeta debe ser una ruta absoluta (letras, números y . _ / -), sin '..'"
ruta_normal "$CARPETA" || uso "--carpeta no admite componentes vacíos (//), '.' ni '..'"
CARPETA="${CARPETA%/}"; [ -n "$CARPETA" ] || uso "--carpeta no puede ser la raíz"
! carpeta_prohibida "$CARPETA" || uso "--carpeta no puede ser una ruta del sistema ni una carpeta general"
[ -z "$SERVICIO_OPCION" ] || [[ "$SERVICIO_OPCION" =~ ^[a-z][a-z0-9-]{1,24}$ ]] || uso "--nombre-servicio: minúsculas, números y guion (2 a 25)"

# La clave de recuperación: entorno, archivo o teclada. Sale del entorno de una vez: instalar.sh y sus hijos no la heredan.
CLAVE="${PLATAFORMA_CLAVE_RECUPERACION:-}"; unset PLATAFORMA_CLAVE_RECUPERACION
if [ -n "$CLAVE_ARCHIVO" ]; then
  [ -f "$CLAVE_ARCHIVO" ] || uso "No existe el archivo de la clave: $CLAVE_ARCHIVO"
  CLAVE="$(cat "$CLAVE_ARCHIVO")"
elif [ -z "$CLAVE" ]; then
  [ -r /dev/tty ] || uso "Falta la clave de recuperación (PLATAFORMA_CLAVE_RECUPERACION o --clave-archivo)"
  printf 'Clave de recuperación de los respaldos: ' > /dev/tty
  IFS= read -r -s CLAVE < /dev/tty; printf '\n' > /dev/tty
fi
CLAVE="$(clave_normalizar "$CLAVE")"
clave_valida "$CLAVE" || uso "La clave de recuperación no tiene el formato esperado (64 caracteres hexadecimales)."

# ---------------------------------------------------------------- abrir el respaldo en un temporal 700 (nada del sistema cambia todavía)
[ "$(uname -s)" = Linux ] && [ -d /run/systemd/system ] || niega "Sistema no soportado: el central es para Linux con systemd."
[ "$(id -u)" -eq 0 ] || niega "Se necesitan permisos de administrador (root): use sudo."
[ -f "$RESPALDO" ] || niega "No existe el respaldo $RESPALDO."
[ -f "$PAQUETE/VERSION" ] && [ -f "$PAQUETE/HUELLA" ] && [ -f "$PAQUETE/instalar.sh" ] || niega "Esto no es la carpeta de un paquete del instalador del central."
HUELLA_PAQUETE="$(tr -d '[:space:]' < "$PAQUETE/HUELLA")"
[ "$(calcular_huella "$PAQUETE")" = "$HUELLA_PAQUETE" ] || niega "El paquete está alterado o incompleto (la huella no coincide)."
TMP="$(mktemp -d)"; chmod 700 "$TMP"
EMPEZO=0; CARPETA_EXISTIA=0; HECHO=0; USUARIOS_PREVIOS=" "
SERVICIO="$SERVICIO_OPCION"

deshacer() {  # solo lo que esta corrida creó: la carpeta estaba vacía o no existía, y las unidades y usuarios no existían
  local u n
  for u in "$SERVICIO-respaldo.timer" "$SERVICIO-alerta-certificado.timer" "$SERVICIO-renovar-certificado.timer" "$SERVICIO-respaldo.service" "$SERVICIO-alerta-certificado.service" "$SERVICIO-renovar-certificado.service" \
           "$SERVICIO-caddy.service" "$SERVICIO.service" "$SERVICIO-mysql.service"; do
    systemctl disable --now "$u" > /dev/null 2>&1 || true
    rm -f "/etc/systemd/system/$u"
    case "$u" in "$SERVICIO-caddy.service"|"$SERVICIO-mysql.service") rm -rf "/etc/systemd/system/$u.d";; esac   # IT-735: drop-ins de endurecimiento
  done
  systemctl daemon-reload > /dev/null 2>&1 || true
  # La carpeta estaba vacía o no existía (se comprobó antes de empezar): se vacía o se quita.
  if [ -d "$CARPETA" ] && [ ! -L "$CARPETA" ]; then
    cd / || true
    if [ "$CARPETA_EXISTIA" = 1 ]; then find "$CARPETA" -mindepth 1 -delete > /dev/null 2>&1 || true; else rm -rf "${CARPETA:?}"; fi
  fi
  for n in "$SERVICIO" "$SERVICIO-db" "$SERVICIO-caddy"; do
    case "$USUARIOS_PREVIOS" in *" $n "*) continue;; esac
    userdel "$n" > /dev/null 2>&1 || true
  done
}
salida() {
  local rc=$?
  ignorar_senales
  rm -rf "$TMP"
  if [ "$rc" -ne 0 ] && [ "$rc" -ne 4 ] && [ "$EMPEZO" = 1 ] && [ "$HECHO" = 0 ]; then
    echo "La restauración falló: se quita lo que se creó (la base de un MySQL existente no se toca)." >&2
    deshacer
  fi
  exit "$rc"
}
trap salida EXIT

mkdir "$TMP/c"; chmod 700 "$TMP/c"
if ! errores="$(abrir_respaldo "$RESPALDO" "$CLAVE" "$TMP/c" 2>&1)"; then
  printf 'ERROR: el respaldo no se pudo abrir: %s\n' "$(printf '%s' "$errores" | head -1)" >&2
  exit 1
fi
C="$TMP/c"
# El contenido debe ser solo archivos regulares (y carpetas) del manifiesto: nada de enlaces, dispositivos ni archivos de más.
[ -z "$(find "$C" -mindepth 1 ! -type f ! -type d -print -quit)" ] || { echo "ERROR: el respaldo trae entradas que no son archivos regulares." >&2; exit 1; }
[ "$(cd "$C" && find . -type f ! -name MANIFIESTO.sha256 | LC_ALL=C sort)" = "$(sed 's/^[0-9a-f]*  //' "$C/MANIFIESTO.sha256" | LC_ALL=C sort)" ] \
  || { echo "ERROR: el respaldo trae archivos que no están en su manifiesto." >&2; exit 1; }
PARAMS_RESP="$C/configuracion/parametros-instalacion.env"
[ "$(guardado "$PARAMS_RESP" ROL)" = central ] && [ -e "$C/configuracion/primer-operador.hecho" ] \
  || niega "El respaldo no es de un central instalado (le falta ROL=central o configuracion/primer-operador.hecho)."
[ -f "$C/VERSION" ] || niega "El respaldo no trae VERSION."
# IT-1266 (CA-23): un central en red local se restaura con SU autoridad (misma huella); sin la llave en el respaldo se niega, antes de tocar nada.
if [ "$(guardado "$PARAMS_RESP" RED)" = local ]; then
  [ -s "$C/secretos/autoridad/autoridad-central.llave" ] && [ -s "$C/pki/autoridad-central.crt" ] \
    || niega "El respaldo es de un central en red local pero no trae la llave de su autoridad (secretos/autoridad/autoridad-central.llave): restaurarlo crearía otra autoridad y habría que repetir confiar-central en todas las sucursales. Use un respaldo hecho con esta versión o reinstale el central."
  [ "$(openssl x509 -in "$C/pki/autoridad-central.crt" -noout -pubkey 2> /dev/null | sha256sum)" = "$(openssl pkey -in "$C/secretos/autoridad/autoridad-central.llave" -pubout 2> /dev/null | sha256sum)" ] \
    || niega "La llave de la autoridad del respaldo no corresponde a su certificado (pki/autoridad-central.crt)."
fi
VERSION_RESP="$(tr -d '[:space:]' < "$C/VERSION")"; VERSION_PAQUETE="$(tr -d '[:space:]' < "$PAQUETE/VERSION")"
! version_menor "$VERSION_PAQUETE" "$VERSION_RESP" || niega "El paquete ($VERSION_PAQUETE) es más viejo que el respaldo ($VERSION_RESP): use el paquete de esa versión o uno posterior."
[ -n "$SERVICIO" ] || SERVICIO="$(guardado "$PARAMS_RESP" SERVICIO)"
[[ "$SERVICIO" =~ ^[a-z][a-z0-9-]{1,24}$ ]] || niega "El respaldo trae un nombre de servicio no válido."
! camino_con_enlaces "$CARPETA" || niega "Un componente de '$CARPETA' es un enlace simbólico."
if [ -e "$CARPETA" ]; then
  [ -d "$CARPETA" ] && [ -z "$(find "$CARPETA" -mindepth 1 -print -quit)" ] || niega "'$CARPETA' ya tiene contenido: se restaura solo en un equipo limpio (carpeta vacía o inexistente)."
fi
for u in "$SERVICIO.service" "$SERVICIO-caddy.service" "$SERVICIO-mysql.service" "$SERVICIO-respaldo.service" "$SERVICIO-respaldo.timer" \
         "$SERVICIO-alerta-certificado.service" "$SERVICIO-alerta-certificado.timer" "$SERVICIO-renovar-certificado.service" "$SERVICIO-renovar-certificado.timer"; do
  if [ -e "/etc/systemd/system/$u" ] || [ -e "/lib/systemd/system/$u" ]; then niega "Ya existe la unidad $u: se restaura solo en un equipo limpio."; fi
done
case "$CLAVE_FIRMA" in
  archivo:*)
    clave_firma_valida "${CLAVE_FIRMA#archivo:}" || niega "'${CLAVE_FIRMA#archivo:}' no es una clave privada ECDSA P-256."
    if [ -f "$C/pki/firma-versiones.pub" ]; then
      [ "$(openssl pkey -in "${CLAVE_FIRMA#archivo:}" -pubout -outform DER 2> /dev/null | sha256sum | cut -d' ' -f1)" \
        = "$(openssl pkey -pubin -in "$C/pki/firma-versiones.pub" -outform DER 2> /dev/null | sha256sum | cut -d' ' -f1)" ] \
        || niega "La clave de firma dada no es la pareja de la pública del respaldo (pki/firma-versiones.pub): use la copia de la custodia.";
    fi;;
esac
for n in "$SERVICIO" "$SERVICIO-db" "$SERVICIO-caddy"; do
  if getent passwd "$n" > /dev/null; then USUARIOS_PREVIOS="$USUARIOS_PREVIOS$n "; fi
done

# ---------------------------------------------------------------- devolver los archivos a la carpeta y correr instalar.sh
[ ! -d "$CARPETA" ] || CARPETA_EXISTIA=1
EMPEZO=1
mkdir -p "$CARPETA/configuracion" "$CARPETA/secretos" "$CARPETA/pki"
chown root:root "$CARPETA" "$CARPETA/configuracion" "$CARPETA/secretos" "$CARPETA/pki"; chmod 755 "$CARPETA"; chmod 700 "$CARPETA/configuracion"; chmod 711 "$CARPETA/secretos"
( umask 077; cp -R --no-preserve=mode,ownership "$C/configuracion/." "$CARPETA/configuracion/" )
for f in mysql-aplicacion.clave mysql-migracion.clave mysql-administrador.clave; do
  [ ! -s "$C/secretos/$f" ] || install -m 600 -o root -g root "$C/secretos/$f" "$CARPETA/secretos/$f"
done
if [ -s "$C/secretos/autoridad/autoridad-central.llave" ]; then   # IT-1266: la autoridad vuelve con su llave; instalar.sh la reconoce y solo emite otro certificado
  install -d -m 700 -o root -g root "$CARPETA/secretos/autoridad"
  ( umask 077; cp -R --no-preserve=mode,ownership "$C/secretos/autoridad/." "$CARPETA/secretos/autoridad/" )
  find "$CARPETA/secretos/autoridad" -type d -exec chmod 700 {} +; find "$CARPETA/secretos/autoridad" -type f -exec chmod 600 {} +
  chown -R root:root "$CARPETA/secretos/autoridad"
fi
cp -R --no-preserve=mode,ownership "$C/pki/." "$CARPETA/pki/"; find "$CARPETA/pki" -type f -exec chmod 644 {} +
( umask 077; printf '%s' "$CLAVE" > "$CARPETA/secretos/respaldo.clave" ); chown root:root "$CARPETA/secretos/respaldo.clave"; chmod 600 "$CARPETA/secretos/respaldo.clave"
# instalar.sh exige un operador en una instalación nueva; estos valores no se usan nunca, porque primer-operador.hecho viene en el respaldo.
RC=0
"$PAQUETE/instalar.sh" "${PASAR[@]}" --operador-correo restauracion@restauracion.invalid --operador-organizacion-nombre '(restauración)' --clave-firma "$CLAVE_FIRMA" || RC=$?
[ "$RC" -eq 0 ] || [ "$RC" -eq 4 ] || { echo "ERROR: instalar.sh salió con código $RC." >&2; exit 1; }
CLAVE=""

# ---------------------------------------------------------------- la base del respaldo, con el servicio detenido y con el candado del respaldo
PARAMETROS="$CARPETA/configuracion/parametros-instalacion.env"
BASE="$(guardado "$PARAMETROS" BASE_DATOS)"; MYSQL_ANF="$(guardado "$PARAMETROS" MYSQL_ANFITRION)"; MYSQL_PUERTO="$(guardado "$PARAMETROS" MYSQL_PUERTO)"
PUERTO_INTERNO="$(guardado "$PARAMETROS" PUERTO_INTERNO)"
ARCHIVO_REGISTRO="$CARPETA/registro/restauracion.log"
exec 9> "$CARPETA/datos/respaldo.lock"
flock -w 1800 9 || { echo "ERROR: hay un respaldo en curso desde hace más de 30 minutos." >&2; exit 1; }
CNF="$TMP/migracion.cnf"
( umask 077; printf '[client]\nhost=%s\nport=%s\nuser=central_mig\npassword=%s\n' "$MYSQL_ANF" "$MYSQL_PUERTO" "$(cat "$CARPETA/secretos/mysql-migracion.clave")" > "$CNF" )
CLIENTE="$CARPETA/mysql/bin/mysql"; [ -x "$CLIENTE" ] || CLIENTE="$(command -v mysql || true)"
[ -n "$CLIENTE" ] || { echo "ERROR: falta el cliente mysql." >&2; exit 1; }
info "Cargando la base del respaldo (servicio detenido)"
systemctl stop "$SERVICIO.service"
cargar_base "$CNF" "$CLIENTE" "$BASE" "$C/base.sql.gz" || { echo "ERROR: no se pudo cargar la base del respaldo." >&2; exit 1; }
"$CARPETA/comando.sh" migrar < /dev/null || { echo "ERROR: el comando migrar falló después de cargar la base." >&2; exit 1; }
systemctl start "$SERVICIO.service"
SANO=0
for _ in $(seq 1 90); do
  salud="$(curl -fsS --max-time 5 "http://127.0.0.1:$PUERTO_INTERNO/api/v1/salud" 2> /dev/null || true)"
  if systemctl is-active --quiet "$SERVICIO.service" && grep -q '"modo":"central"' <<< "$salud"; then SANO=1; break; fi
  sleep 1
done
[ "$SANO" = 1 ] || { journalctl -u "$SERVICIO.service" -n 20 --no-pager >&2 || true; echo "ERROR: el servicio no responde la salud después de restaurar." >&2; exit 1; }
HECHO=1
info "Restauración terminada: central $VERSION_RESP en $CARPETA."
echo "Las sucursales reenviarán desde recibidoHasta: lo que enviaron después del respaldo se vuelve a recibir solo (SPEC-INS-002 §2.1)."
[ "$RC" -eq 0 ] || echo "instalar.sh dio avisos (ver arriba)." >&2
exit "$RC"
