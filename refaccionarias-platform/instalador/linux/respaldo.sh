#!/usr/bin/env bash
# Respaldo programado del servidor de sucursal (SPEC-INS-001 §2.1, DEC-121). Lo corre el temporizador de systemd cada día; también a mano:
#   sudo <carpeta>/respaldo.sh                      hace un respaldo ahora
#   sudo <carpeta>/respaldo.sh --verificar ARCHIVO  comprueba un respaldo (la clave de recuperación en PLATAFORMA_CLAVE_RECUPERACION o en --clave-archivo)
# Contenido: base de datos, archivos adjuntos (carpeta archivos/, si existe), configuración y secretos. Todo va cifrado y autenticado
# con la clave de recuperación (lib/cifrado.sh). El respaldo solo cuenta como correcto si, ya escrito en el destino, se descifra y está
# completo. El resultado se informa al servidor con "registrar-respaldo", que alimenta el semáforo (SPEC-CORE-002 §8).
set -euo pipefail
CARPETA="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
# shellcheck source=lib/comun.sh
. "$CARPETA/lib/comun.sh"
# shellcheck source=lib/cifrado.sh
. "$CARPETA/lib/cifrado.sh"
atrapar_senales   # IT-093: una señal limpia lo mismo que un error (hay copias en claro de la base y de los secretos)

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

# shellcheck source=/dev/null
. "$CARPETA/configuracion/respaldo.conf"   # SERVICIO, SUCURSAL, BASE, DESTINO, DIAS, MYSQL_ANF, MYSQL_PUERTO
SUC_ARCHIVO="$(sucursal_para_archivo "$SUCURSAL")"
ARCHIVO_REGISTRO="$CARPETA/registro/respaldo.log"
SEC="$CARPETA/secretos"
ahora() { date -u +%Y-%m-%dT%H:%M:%SZ; }
INICIO="$(ahora)"
DETALLE=""; TMP=""; PARCIAL=""

# Un solo respaldo a la vez; el instalador toma este mismo candado para actualizar. Espera acotada (30 min): no se salta el respaldo del día.
exec 9> "$CARPETA/datos/respaldo.lock"
flock -w 1800 9 || { echo "ERROR: otro respaldo o una actualización lleva más de 30 minutos en curso." >&2; exit 1; }
# Con el candado tomado nadie más trabaja: lo que quede en claro de un corte de luz o de un fallo se borra (copias de los secretos y de la base).
find "$CARPETA/datos" -maxdepth 1 -type d -name 'respaldo.??????' -exec rm -rf {} + 2> /dev/null || true

limpiar() { ignorar_senales; [ -z "$PARCIAL" ] || rm -f "$PARCIAL"; [ -z "$TMP" ] || rm -rf "$TMP"; }
trap limpiar EXIT

# Informa al servidor. Si no se puede (servidor sin esa orden, base caída), queda pendiente y se reintenta en el siguiente respaldo.
PENDIENTE="$CARPETA/registro/respaldo-pendiente.txt"
informar() {  # resultado inicio fin detalle
  local rc=0
  # Con tope de tiempo: un servidor que no conozca la orden arrancaría como servicio y no terminaría.
  timeout 120 "$CARPETA/comando.sh" registrar-respaldo --resultado "$1" --inicio "$2" --fin "$3" --detalle "$4" > /dev/null 2>&1 || rc=$?
  if [ "$rc" -ne 0 ]; then
    registrar "No se pudo informar el resultado al servidor (código $rc); queda pendiente."
    ( umask 077; printf '%s\t%s\t%s\t%s\n' "$1" "$2" "$3" "$4" > "$PENDIENTE" )
    return 1
  fi
  rm -f "$PENDIENTE"
}
if [ -s "$PENDIENTE" ]; then
  IFS=$'\t' read -r p_res p_ini p_fin p_det < "$PENDIENTE" || true
  [ -z "${p_res:-}" ] || informar "$p_res" "$p_ini" "$p_fin" "$p_det" || true
fi

fallar() {  # motivo: lo registra, lo informa al servidor y termina con error sin borrar nada
  local fin; fin="$(ahora)"
  echo "RESPALDO FALLIDO: $1" >&2
  registrar "FALLIDO: $1"
  informar fallido "$INICIO" "$fin" "$1" || true
  exit 1
}

# H3 (IT-300): con una actualización sin resolver la base puede estar a medias: no se vuelca, no cuenta como correcto y no se depura nada.
[ ! -e "$CARPETA/actualizacion-en-curso" ] || fallar "H3: hay una actualización sin resolver ($CARPETA/actualizacion-en-curso); no se respalda ni se borra ningún respaldo. Vuelva a correr el instalador (ver LEEME, sección Recuperación)."

# ---------------------------------------------------------------- destino
[ -d "$DESTINO" ] || fallar "El destino del respaldo no está disponible (¿se desconectó el disco o el recurso de red?)."
[ -w "$DESTINO" ] || fallar "No se puede escribir en el destino del respaldo."
if mismo_volumen "$DESTINO" "$CARPETA"; then
  fallar "El destino del respaldo está en el mismo volumen que los datos (¿se desmontó la unidad?). No se respalda ahí."
fi
CLAVE="$(cat "$SEC/respaldo.clave" 2> /dev/null || true)"
clave_valida "$CLAVE" || fallar "Falta la clave de recuperación del servidor (secretos/respaldo.clave)."

TMP="$(mktemp -d "$CARPETA/datos/respaldo.XXXXXX")"; chmod 700 "$TMP"
registrar "Respaldo: inicio (base $BASE en ${MYSQL_ANF:-?}:${MYSQL_PUERTO:-?}, destino $DESTINO)"

# ---------------------------------------------------------------- contenido
CNF="$TMP/aplicacion.cnf"
( umask 077; printf '[client]\nhost=%s\nport=%s\nuser=plataforma_mig\npassword=%s\n' "$MYSQL_ANF" "$MYSQL_PUERTO" "$(cat "$SEC/mysql-migracion.clave")" > "$CNF" )
chmod 600 "$CNF"   # MySQL ignora un archivo de credenciales que otros puedan escribir
DUMP="$CARPETA/mysql/bin/mysqldump"; [ -x "$DUMP" ] || DUMP="$(command -v mysqldump || true)"
[ -n "$DUMP" ] || fallar "Falta mysqldump."
CONT="$TMP/contenido"; mkdir -p "$CONT"
volcar_base "$CNF" "$DUMP" "$BASE" "$CONT/base.sql.gz" || {
  registrar "Opciones de mysqldump: $("$DUMP" --defaults-extra-file="$CNF" --print-defaults 2>&1 | sed -E 's/--password=[^ ]*/--password=***/')"
  fallar "No se pudo volcar la base de datos."
}
cp -a "$SEC" "$CONT/secretos"; rm -f "$CONT/secretos/respaldo.clave"   # la clave de recuperación no viaja en el respaldo
cp -a "$CARPETA/pki" "$CONT/pki"
cp -a "$CARPETA/configuracion" "$CONT/configuracion"
[ ! -d "$CARPETA/archivos" ] || cp -a "$CARPETA/archivos" "$CONT/archivos"
cp "$CARPETA/VERSION" "$CONT/VERSION"
( cd "$CONT" && find . -type f ! -name MANIFIESTO.sha256 -print0 | LC_ALL=C sort -z | xargs -0 sha256sum > MANIFIESTO.sha256 )
tar -C "$CONT" -czf "$TMP/contenido.tgz" . || fallar "No se pudo empaquetar el respaldo."
rm -rf "$CONT"

# ---------------------------------------------------------------- escribir en el destino, verificar y solo entonces dar por bueno
NOMBRE="plataforma-$SERVICIO-$SUC_ARCHIVO-$(date -u +%Y%m%d-%H%M%S).respaldo"
find "$DESTINO" -maxdepth 1 -type f -name "plataforma-$SERVICIO-$SUC_ARCHIVO-*.respaldo.parcial" -delete 2> /dev/null || true   # restos de un corte anterior
PARCIAL="$DESTINO/$NOMBRE.parcial"
cifrar_archivo "$TMP/contenido.tgz" "$PARCIAL" "$CLAVE" || fallar "No se pudo escribir el respaldo cifrado en el destino (¿falta espacio?)."
rm -f "$TMP/contenido.tgz"
chmod 600 "$PARCIAL"
sync "$PARCIAL" 2> /dev/null || sync
VER="$TMP/verificacion"; mkdir -p "$VER"; chmod 700 "$VER"
if ! errores="$(abrir_respaldo "$PARCIAL" "$CLAVE" "$VER" 2>&1)"; then
  fallar "El respaldo escrito no pasó la verificación: $(printf '%s' "$errores" | head -1)"
fi
mv -f "$PARCIAL" "$DESTINO/$NOMBRE"; PARCIAL=""
TAMANO="$(stat -c %s "$DESTINO/$NOMBRE")"
registrar "Respaldo correcto: $NOMBRE ($TAMANO bytes)"

# ---------------------------------------------------------------- conservación: solo después de un respaldo correcto
# Se borran los de más de DIAS días (por la fecha de su nombre), de este servicio y esta sucursal, salvo los MINIMO_RESPALDOS más recientes.
BORRADOS="$(aplicar_conservacion "$DESTINO" "$SERVICIO" "$SUC_ARCHIVO" "$DIAS" "$MINIMO_RESPALDOS")"
[ "$BORRADOS" -eq 0 ] || registrar "Conservación: $BORRADOS respaldo(s) de más de $DIAS días borrados."

informar correcto "$INICIO" "$(ahora)" "$NOMBRE" || true
echo "Respaldo correcto: $DESTINO/$NOMBRE"
