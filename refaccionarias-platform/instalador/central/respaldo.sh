#!/usr/bin/env bash
# Respaldo programado del servidor central (SPEC-INS-002 §2.1, IT-717). Lo corre el temporizador de systemd cada día; también a mano:
#   sudo <carpeta>/respaldo.sh                      hace un respaldo ahora
#   sudo <carpeta>/respaldo.sh --verificar ARCHIVO  comprueba un respaldo (la clave de recuperación en PLATAFORMA_CLAVE_RECUPERACION o en --clave-archivo)
# Contenido (lista cerrada): base.sql.gz, instantanea.tsv, configuracion/ (sin firma-copias-confirmadas), las tres contraseñas de MySQL, pki/, VERSION y
# MANIFIESTO.sha256. NUNCA: secretos/firma/, migrar.env, respaldo.clave, certificado.llave, previa/ ni caddy-datos/.
# Solo después de escribir en el destino, descifrar desde ahí y verificar, se le dice al servidor (registrar-respaldo) hasta dónde se puede purgar.
# Códigos: 0 correcto · 1 fallido, o correcto pero no registrado (el archivo se conserva).
set -euo pipefail
CARPETA="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
# shellcheck source=../linux/lib/comun.sh
. "$CARPETA/lib/comun.sh"
# shellcheck source=../linux/lib/cifrado.sh
. "$CARPETA/lib/cifrado.sh"
# shellcheck source=lib/central.sh
. "$CARPETA/lib/central.sh"
# shellcheck source=lib/respaldo-remoto.sh
. "$CARPETA/lib/respaldo-remoto.sh"
atrapar_senales
[ "$(id -u)" -eq 0 ] || { echo "ERROR: use sudo." >&2; exit 1; }
umask 077   # los respaldos y lo que se arma para hacerlos son solo de root

# ---------------------------------------------------------------- comprobar un respaldo, sin tocar nada más
if [ "${1:-}" = "--verificar" ]; then
  archivo="${2:?Uso: respaldo.sh --verificar ARCHIVO [--clave-archivo ARCHIVO]}"
  clave="${PLATAFORMA_CLAVE_RECUPERACION:-}"
  if [ "${3:-}" = "--clave-archivo" ]; then clave="$(cat "${4:?Falta el archivo de la clave}")"; fi
  clave="$(clave_normalizar "$clave")"
  [ -f "$archivo" ] || { echo "No existe $archivo" >&2; exit 1; }
  v="$(mktemp -d)"; trap 'rm -rf "$v"' EXIT; chmod 700 "$v"
  abrir_respaldo "$archivo" "$clave" "$v" || { echo "RESPALDO NO VÁLIDO: $archivo" >&2; exit 1; }
  echo "Respaldo válido: se descifra y está completo ($archivo)."
  exit 0
fi

# ---------------------------------------------------------------- configuración: solo respaldo.conf (nunca los parámetros) y sin "source"
CONF="$CARPETA/configuracion"; SEC="$CARPETA/secretos"
ARCHIVO_REGISTRO="$CARPETA/registro/respaldo.log"
ahora() { date -u +%Y-%m-%dT%H:%M:%SZ; }
TMP=""; PARCIAL=""; INSTANTANEA_DIR=""
limpiar() { ignorar_senales; [ -z "$PARCIAL" ] || rm -f "$PARCIAL"; [ -z "$TMP" ] || rm -rf "$TMP"; [ -z "$INSTANTANEA_DIR" ] || rm -rf "$INSTANTANEA_DIR"; }
trap limpiar EXIT
fallar() {  # motivo: lo registra y termina con 1 sin borrar nada; con un respaldo fallido NO se llama a registrar-respaldo
  echo "RESPALDO FALLIDO: $1" >&2
  registrar "FALLIDO: $1"
  exit 1
}
[ -f "$CONF/respaldo.conf" ] || fallar "No hay $CONF/respaldo.conf: el respaldo remoto no está configurado (instalar.sh --respaldo-destino)."
[ "$(guardado "$CONF/parametros-instalacion.env" ROL)" = central ] || fallar "Esta carpeta no es la de un central (ROL=central)."
SERVICIO="$(guardado "$CONF/respaldo.conf" SERVICIO)"; BASE="$(guardado "$CONF/respaldo.conf" BASE)"; DESTINO="$(guardado "$CONF/respaldo.conf" DESTINO)"
DIAS="$(guardado "$CONF/respaldo.conf" DIAS)"; MYSQL_ANF="$(guardado "$CONF/respaldo.conf" MYSQL_ANF)"; MYSQL_PUERTO="$(guardado "$CONF/respaldo.conf" MYSQL_PUERTO)"
[[ "$SERVICIO" =~ ^[a-z][a-z0-9-]{1,24}$ ]] && [[ "$BASE" =~ ^[A-Za-z][A-Za-z0-9_]{0,40}$ ]] && [[ "$DESTINO" =~ ^/[A-Za-z0-9_./-]+$ ]] \
  && [[ "$DIAS" =~ ^[0-9]+$ ]] && [[ "$MYSQL_ANF" =~ ^[A-Za-z0-9.:-]+$ ]] && [[ "$MYSQL_PUERTO" =~ ^[0-9]+$ ]] || fallar "respaldo.conf tiene valores no válidos."

# Un solo respaldo a la vez; instalar, actualizar y restaurar toman este mismo candado. Espera acotada (30 min): no se salta el respaldo del día.
exec 9> "$CARPETA/datos/respaldo.lock"
flock -w 1800 9 || { echo "ERROR: otro respaldo o una actualización lleva más de 30 minutos en curso." >&2; exit 1; }
# Con el candado tomado nadie más trabaja: lo que quede en claro de un corte o de un fallo se borra.
find "$CARPETA/datos" -maxdepth 1 -type d -name 'respaldo.??????' -exec rm -rf {} + 2> /dev/null || true
find "$CARPETA" -maxdepth 1 -type d -name 'instantanea.??????' -exec rm -rf {} + 2> /dev/null || true

# H3: con una actualización sin resolver la base puede estar a medias: no se vuelca, no cuenta como correcto y no se depura nada.
[ ! -e "$CARPETA/actualizacion-en-curso" ] || fallar "H3: hay una actualización sin resolver ($CARPETA/actualizacion-en-curso); no se respalda ni se borra ningún respaldo. Vea la sección Recuperación del LEEME."
[ -f "$CARPETA/VERSION" ] || fallar "Falta $CARPETA/VERSION: la instalación no terminó."

# ---------------------------------------------------------------- destino y clave
[ -d "$DESTINO" ] || fallar "El destino del respaldo no está disponible (¿se desconectó el disco o el recurso de red?)."
[ -w "$DESTINO" ] || fallar "No se puede escribir en el destino del respaldo."
! camino_con_enlaces "$DESTINO" || fallar "Un componente del destino del respaldo es un enlace simbólico."
if mismo_volumen "$DESTINO" "$CARPETA"; then
  fallar "El destino del respaldo está en el mismo volumen que los datos (¿se desmontó la unidad?). No se respalda ahí."
fi
CLAVE="$(cat "$SEC/respaldo.clave" 2> /dev/null || true)"
clave_valida "$CLAVE" || fallar "Falta la clave de recuperación del servidor (secretos/respaldo.clave) o no es válida."

TMP="$(mktemp -d "$CARPETA/datos/respaldo.XXXXXX")"; chmod 700 "$TMP"
registrar "Respaldo: inicio (base $BASE en $MYSQL_ANF:$MYSQL_PUERTO, destino $DESTINO)"

# ---------------------------------------------------------------- contenido (lista cerrada)
CNF="$TMP/migracion.cnf"
( umask 077; printf '[client]\nhost=%s\nport=%s\nuser=central_mig\npassword=%s\n' "$MYSQL_ANF" "$MYSQL_PUERTO" "$(cat "$SEC/mysql-migracion.clave")" > "$CNF" )
chmod 600 "$CNF"
DUMP="$CARPETA/mysql/bin/mysqldump"; [ -x "$DUMP" ] || DUMP="$(command -v mysqldump || true)"
CLIENTE="$CARPETA/mysql/bin/mysql"; [ -x "$CLIENTE" ] || CLIENTE="$(command -v mysql || true)"
[ -n "$DUMP" ] && [ -n "$CLIENTE" ] || fallar "Faltan mysql o mysqldump."
CONT="$TMP/contenido"; mkdir -p "$CONT"
# D-2: la instantánea de la purga se lee justo antes y justo después del volcado, cada lectura en su transacción consistente; se guarda el mínimo.
leer_instantanea() {  # archivo de salida
  "$CLIENTE" --defaults-extra-file="$CNF" --default-character-set=utf8mb4 -N -B "$BASE" \
    -e "START TRANSACTION WITH CONSISTENT SNAPSHOT; SELECT HEX(sucursal_id), epoca, recibido_hasta FROM syn_estado_sucursal ORDER BY sucursal_id; COMMIT;" > "$1" 2> /dev/null
}
leer_instantanea "$TMP/antes.tsv" || fallar "No se pudo leer el estado de las sucursales (syn_estado_sucursal)."
volcar_base "$CNF" "$DUMP" "$BASE" "$CONT/base.sql.gz" || fallar "No se pudo volcar la base de datos."
leer_instantanea "$TMP/despues.tsv" || fallar "No se pudo leer el estado de las sucursales (syn_estado_sucursal) después del volcado."
combinar_instantaneas "$TMP/antes.tsv" "$TMP/despues.tsv" > "$CONT/instantanea.tsv"
cp -a "$CONF" "$CONT/configuracion"; rm -f "$CONT/configuracion/firma-copias-confirmadas"
mkdir -p "$CONT/secretos"
for f in mysql-aplicacion.clave mysql-migracion.clave mysql-administrador.clave; do
  if [ -s "$SEC/$f" ]; then cp -p "$SEC/$f" "$CONT/secretos/$f"; elif [ "$f" != mysql-administrador.clave ]; then fallar "Falta secretos/$f."; fi
done
cp -a "$CARPETA/pki" "$CONT/pki"
# IT-1266 (CA-23, P-4): en red local el respaldo lleva también la llave de la autoridad; sin ella una restauración crearía otra autoridad (otra huella) y todas
# las sucursales tendrían que repetir confiar-central. Si falta en un central local, el respaldo FALLA (un respaldo que no puede restaurar la autoridad no sirve).
if [ "$(guardado "$CONF/parametros-instalacion.env" RED)" = local ]; then
  [ -s "$SEC/autoridad/autoridad-central.llave" ] && [ -s "$CARPETA/pki/autoridad-central.crt" ] \
    || fallar "El central está en red local y falta la autoridad o su llave (secretos/autoridad/autoridad-central.llave): el respaldo no podría conservar la confianza de las sucursales."
  mkdir -p "$CONT/secretos/autoridad"; chmod 700 "$CONT/secretos/autoridad"
  cp -p "$SEC/autoridad/autoridad-central.llave" "$CONT/secretos/autoridad/autoridad-central.llave"
fi
cp "$CARPETA/VERSION" "$CONT/VERSION"
( cd "$CONT" && find . -type f ! -name MANIFIESTO.sha256 -print0 | LC_ALL=C sort -z | xargs -0 sha256sum > MANIFIESTO.sha256 )
tar -C "$CONT" -czf "$TMP/contenido.tgz" . || fallar "No se pudo empaquetar el respaldo."
rm -rf "$CONT"

# ---------------------------------------------------------------- escribir en el destino, verificar DESDE el destino y solo entonces dar por bueno
NOMBRE="plataforma-$SERVICIO-central-$(date -u +%Y%m%d-%H%M%S).respaldo"
# Restos de un corte anterior (también un enlace plantado con un nombre de los de antes): se borra el nombre, nunca se sigue.
find "$DESTINO" -maxdepth 1 \( -type f -o -type l \) \( -name "plataforma-$SERVICIO-central-*.respaldo.parcial" -o -name ".plataforma-$SERVICIO-central-*.parcial" \) -delete 2> /dev/null || true
# Se cifra en local (carpeta 700) y al destino solo se copia con un nombre aleatorio y O_EXCL (noclobber): quien controla el volumen no puede
# adivinar el nombre ni plantar un enlace que root siga.
cifrar_archivo "$TMP/contenido.tgz" "$TMP/salida.respaldo" "$CLAVE" || fallar "No se pudo cifrar el respaldo."
rm -f "$TMP/contenido.tgz"
! camino_con_enlaces "$DESTINO" || fallar "Un componente del destino del respaldo es un enlace simbólico."
# IT-731 (C-3): noclobber solo protege si el nombre es un archivo regular; un enlace o un FIFO con ese nombre se seguiría. Por eso, justo antes de
# crear, se exige que el nombre (aleatorio, de 64 bits) no exista ni como enlace, y se crea con O_EXCL en un solo paso (nunca se reabre por nombre).
SUMA_LOCAL="$(sha256sum < "$TMP/salida.respaldo" | cut -d' ' -f1)"
PARCIAL="$DESTINO/.$NOMBRE.$(openssl rand -hex 8).parcial"
{ [ ! -e "$PARCIAL" ] && [ ! -L "$PARCIAL" ]; } || { PARCIAL=""; fallar "El nombre temporal del respaldo en el destino ya existe (¿lo plantó quien controla el volumen?)."; }
( set -C; cat "$TMP/salida.respaldo" > "$PARCIAL" ) || fallar "No se pudo escribir el respaldo cifrado en el destino (¿falta espacio?)."
sync "$PARCIAL" 2> /dev/null || sync
VER="$TMP/verificacion"; mkdir -p "$VER"; chmod 700 "$VER"
if ! errores="$(abrir_respaldo "$PARCIAL" "$CLAVE" "$VER" 2>&1)"; then
  # abrir_respaldo (lib/cifrado.sh) calla el error de tar; para diagnosticar se repite la extracción y se anota su causa (sin claves ni rutas de secretos).
  DIAG="$TMP/diagnostico"; rm -rf "$DIAG"; mkdir -p "$DIAG"; chmod 700 "$DIAG"; causa=""
  if descifrar_archivo "$PARCIAL" "$DIAG/d.tgz" "$CLAVE" > /dev/null 2>&1; then
    causa="$(tar -xzf "$DIAG/d.tgz" --no-same-owner -C "$DIAG" 2>&1 | head -3 | tr '\n' ' ' | grep -viE 'password|clave|secret|llave' || true)"
  else causa="no se pudo descifrar"; fi
  rm -rf "$DIAG"
  fallar "El respaldo escrito no pasó la verificación: $(printf '%s' "$errores" | head -1)${causa:+ (causa de tar: $causa)}"
fi
# IT-731 (C-3): lo verificado es lo que se publica. El parcial se compara con la copia local (que root controla) justo antes del renombrado; el
# renombrado nunca sigue un enlace en el nombre final (mv -T reemplaza el nombre). Riesgo que queda: quien controla el volumen podría cambiar el
# parcial en los milisegundos entre esta comparación y el renombrado; el respaldo solo se confía si luego descifra (HMAC) y --verificar lo repite.
[ -f "$PARCIAL" ] && [ ! -L "$PARCIAL" ] && [ "$(sha256sum < "$PARCIAL" | cut -d' ' -f1)" = "$SUMA_LOCAL" ] \
  || fallar "El respaldo escrito en el destino cambió después de verificarlo (¿otro proceso escribe en el volumen?). No se publica."
rm -f "$TMP/salida.respaldo"
mv -fT "$PARCIAL" "$DESTINO/$NOMBRE"; PARCIAL=""
TAMANO="$(stat -c %s "$DESTINO/$NOMBRE")"
registrar "Respaldo correcto: $NOMBRE ($TAMANO bytes)"

# ---------------------------------------------------------------- conservación: solo después de un respaldo correcto
BORRADOS="$(aplicar_conservacion "$DESTINO" "$SERVICIO" central "$DIAS" "$MINIMO_RESPALDOS")"
[ "$BORRADOS" -eq 0 ] || registrar "Conservación: $BORRADOS respaldo(s) de más de $DIAS días borrados."

# ---------------------------------------------------------------- registrar (IT-713): con la instantánea de la copia DESCIFRADA, no la de la base
# Carpeta 750 root:servicio con el archivo 640: comando.sh corre el servidor con el usuario del servicio, que tiene que poder leerla (no hay secretos).
INSTANTANEA_DIR="$(mktemp -d "$CARPETA/instantanea.XXXXXX")"
chown root:"$SERVICIO" "$INSTANTANEA_DIR"; chmod 750 "$INSTANTANEA_DIR"
cp "$VER/instantanea.tsv" "$INSTANTANEA_DIR/instantanea.tsv"; chown root:"$SERVICIO" "$INSTANTANEA_DIR/instantanea.tsv"; chmod 640 "$INSTANTANEA_DIR/instantanea.tsv"
RC=0; SALIDA=""
# La salida de error del servidor no se copia a ninguna parte (podría traer datos de conexión); solo el código y cuántas sucursales avanzaron.
SALIDA="$(timeout 120 "$CARPETA/comando.sh" registrar-respaldo --resultado correcto --instantanea "$INSTANTANEA_DIR/instantanea.tsv" 2> /dev/null)" || RC=$?
if [ "$RC" -ne 0 ]; then
  registrar "Respaldo correcto ($NOMBRE) pero registrar-respaldo salió con código $RC; no se registró."
  echo "RESPALDO CORRECTO PERO NO SE REGISTRÓ: $DESTINO/$NOMBRE está verificado; registrar-respaldo salió con código $RC. Revise el servidor y repita el respaldo." >&2
  exit 1
fi
AVANZARON="$(printf '%s\n' "$SALIDA" | sed -n 's/.* \([0-9][0-9]*\) sucursales avanzaron.*/\1/p' | head -1)"
registrar "Respaldo registrado: ${AVANZARON:-?} sucursales avanzaron"
echo "Respaldo correcto: $DESTINO/$NOMBRE (sucursales que avanzaron: ${AVANZARON:-?})"
