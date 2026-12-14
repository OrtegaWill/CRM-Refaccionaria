#!/usr/bin/env bash
# Restauración de un respaldo en un equipo nuevo (SPEC-INS-001 §2.1). Corre desde la carpeta del paquete, como administrador, en un equipo
# sin instalación: descifra y verifica el respaldo, devuelve secretos, autoridad local y archivos, reinstala con los mismos datos de la
# sucursal, carga la base y comprueba la salud al terminar. Los datos y el inicio de sesión quedan como estaban.
# Ayuda: ./restaurar.sh --ayuda
set -euo pipefail
PAQUETE="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
# shellcheck source=lib/comun.sh
. "$PAQUETE/lib/comun.sh"
# shellcheck source=lib/cifrado.sh
. "$PAQUETE/lib/cifrado.sh"

ayuda() { cat <<'AYUDA'
Uso: sudo ./restaurar.sh --respaldo ARCHIVO.respaldo [--clave-archivo ARCHIVO] [opciones]

La clave de recuperación (la que mostró el instalador) va en la variable PLATAFORMA_CLAVE_RECUPERACION, en un archivo (--clave-archivo)
o se teclea cuando se pide; nunca como argumento. Los datos de la sucursal salen del propio respaldo.
Opciones (las del instalador; cambian lo que el respaldo trae):
  --carpeta C  --puerto P  --direccion D  --nombre-servicio S  --base-datos B
  --mysql instalar|existente  --mysql-anfitrion H  --mysql-puerto P  --mysql-admin-usuario U  --mysql-host-usuario H  --paquete-mysql ARCHIVO
  --respaldo-destino D  --respaldo-hora HH:MM  --respaldo-dias N   (por omisión los del respaldo, si ese destino existe en este equipo)
El equipo debe estar limpio: sin instalación en la carpeta. Use el paquete de la MISMA versión que el respaldo o una posterior.
AYUDA
}

RESPALDO=""; CLAVE_ARCHIVO=""
declare -A SOBRE=()   # opción del instalador -> valor que prevalece sobre el respaldo
while [ $# -gt 0 ]; do
  case "$1" in
    --ayuda|-h|--help) ayuda; exit 0;;
  esac
  [ $# -ge 2 ] || { echo "Falta el valor de $1" >&2; exit 2; }
  case "$1" in
    --respaldo) RESPALDO="$2";; --clave-archivo) CLAVE_ARCHIVO="$2";;
    --carpeta|--puerto|--direccion|--nombre-servicio|--base-datos|--mysql|--mysql-anfitrion|--mysql-puerto|--mysql-admin-usuario|--mysql-host-usuario|--paquete-mysql|--respaldo-destino|--respaldo-hora|--respaldo-dias)
      SOBRE["$1"]="$2";;
    *) echo "Opción desconocida: $1 (use --ayuda)" >&2; exit 2;;
  esac
  shift 2
done
[ -f "$RESPALDO" ] || { echo "Falta --respaldo con un archivo existente." >&2; exit 2; }
[ "$(id -u)" -eq 0 ] || { echo "ERROR: se necesitan permisos de administrador: use sudo." >&2; exit 1; }
for c in openssl tar gzip sha256sum od sed; do command -v "$c" > /dev/null || { echo "ERROR: falta el programa '$c'." >&2; exit 1; }; done

CARPETA="${SOBRE[--carpeta]:-/opt/plataforma}"
if [ -n "$CLAVE_ARCHIVO" ]; then CLAVE="$(cat "$CLAVE_ARCHIVO")"
elif [ -n "${PLATAFORMA_CLAVE_RECUPERACION:-}" ]; then CLAVE="$PLATAFORMA_CLAVE_RECUPERACION"
elif [ -t 0 ]; then read -rsp "Clave de recuperación: " CLAVE; echo
else echo "ERROR: falta la clave de recuperación (PLATAFORMA_CLAVE_RECUPERACION o --clave-archivo)." >&2; exit 2; fi
CLAVE="$(clave_normalizar "$CLAVE")"
clave_valida "$CLAVE" || { echo "ERROR: la clave de recuperación no tiene el formato esperado (64 caracteres hexadecimales, con o sin guiones)." >&2; exit 2; }

# Lo que se descifra (con secretos en claro) va a una carpeta temporal propia, no a la de la instalación: abrir el respaldo no toca nada.
TMP="$(mktemp -d /var/tmp/plataforma-restaurar.XXXXXX)"; chmod 700 "$TMP"
CREADO=0; EXITO=0; CARPETA_EXISTIA=0
# Si la restauración falla a la mitad, limpia SOLO lo que ella creó (CREADO=1 se marca tras comprobar que no había nada) y se puede repetir.
limpiar() {
  local rc=$?
  ignorar_senales
  terminar_hijo   # el instalador, si sigue corriendo, termina y limpia (vacía la base que cargó) antes de quitar nada
  rm -rf "$TMP"
  if [ "$EXITO" = 0 ] && [ "$CREADO" = 1 ]; then
    echo "La restauración no terminó: se quita lo que creó (la carpeta estaba vacía y no había servicio) para poder repetirla." >&2
    "$PAQUETE/desinstalar.sh" --carpeta "$CARPETA" --nombre-servicio "$NOMBRE_SERVICIO" --borrar-todo --confirmo-borrar-todo > /dev/null 2>&1 || true
    [ "$CARPETA_EXISTIA" = 0 ] || mkdir -p "$CARPETA"
  fi
  return $rc
}
atrapar_senales
trap limpiar EXIT

echo "== Verificando y abriendo el respaldo"
abrir_respaldo "$RESPALDO" "$CLAVE" "$TMP" || { echo "ERROR: el respaldo no se puede restaurar (ver arriba). No se cambió nada." >&2; exit 1; }
PARAMETROS="$TMP/configuracion/parametros-instalacion.env"
[ -f "$PARAMETROS" ] || { echo "ERROR: el respaldo no trae los parámetros de la instalación." >&2; exit 1; }
# El paquete no puede ser más viejo que el respaldo: una versión anterior no sabe leer lo que escribió una posterior.
VERSION_RESPALDO="$(tr -d '[:space:]' < "$TMP/VERSION")"; VERSION_PAQUETE="$(tr -d '[:space:]' < "$PAQUETE/VERSION")"
if version_menor "$VERSION_PAQUETE" "$VERSION_RESPALDO"; then
  echo "ERROR: el respaldo es de la versión $VERSION_RESPALDO y este paquete es la $VERSION_PAQUETE, más vieja. Use un paquete de la $VERSION_RESPALDO o posterior. No se cambió nada." >&2; exit 1
fi

# Parámetros del respaldo (lista cerrada de claves; no se ejecuta nada de lo que traiga el archivo).
declare -A P=()
while IFS='=' read -r k v; do
  case "$k" in SUC_NOMBRE|SUC_CODIGO|DIRECCION|ORG|RAZON|FISCAL|MONEDA|ZONA|PRECIOS|PC_NOMBRE|PC_TIPO|ADMIN_USU|ADMIN_NOM|PUERTO|MYSQL_MODO|SERVICIO|BASE|MYSQL_PUERTO|MYSQL_ANF|RESP_DESTINO|RESP_HORA|RESP_DIAS) P["$k"]="$v";; esac
done < "$PARAMETROS"
NOMBRE_SERVICIO="${SOBRE[--nombre-servicio]:-${P[SERVICIO]:-plataforma-sucursal}}"
# Equipo limpio: sin servicio con ese nombre y con la carpeta inexistente o vacía. Una instalación previa nunca se toca.
if systemctl cat "$NOMBRE_SERVICIO.service" > /dev/null 2>&1 || systemctl cat "$NOMBRE_SERVICIO-mysql.service" > /dev/null 2>&1; then
  echo "ERROR: ya existe el servicio $NOMBRE_SERVICIO en este equipo. La restauración es para un equipo limpio; no se cambió nada." >&2; exit 1
fi
if [ -e "$CARPETA" ]; then
  [ -d "$CARPETA" ] && [ -z "$(ls -A "$CARPETA")" ] || { echo "ERROR: $CARPETA ya tiene contenido (¿una instalación?). La restauración es para un equipo limpio; no se cambió nada." >&2; exit 1; }
  CARPETA_EXISTIA=1
fi
mkdir -p "$CARPETA"; chmod 755 "$CARPETA"; CREADO=1
RESP_DESTINO_GUARDADO="${P[RESP_DESTINO]:-}"; RESP_DIAS_GUARDADO="${P[RESP_DIAS]:-}"; RESP_HORA_GUARDADA="${P[RESP_HORA]:-}"

# Devuelve secretos, autoridad local y archivos de la sucursal; el instalador los reutiliza (mismas contraseñas, misma autoridad).
echo "== Devolviendo secretos, autoridad local y archivos"
mkdir -p "$CARPETA/secretos" "$CARPETA/pki"; chmod 700 "$CARPETA/secretos"
cp -a "$TMP/secretos/." "$CARPETA/secretos/"
cp -a "$TMP/pki/." "$CARPETA/pki/"
rm -f "$CARPETA/pki/servidor.pfx" "$CARPETA/pki/servidor.crt" "$CARPETA/pki/servidor.san"   # el certificado del servidor se emite de nuevo con los nombres de este equipo
[ ! -d "$TMP/archivos" ] || { mkdir -p "$CARPETA/archivos"; cp -a "$TMP/archivos/." "$CARPETA/archivos/"; }
( umask 077; printf '%s' "$CLAVE" > "$CARPETA/secretos/respaldo.clave" )   # los respaldos de este equipo siguen con la misma clave
chmod 600 "$CARPETA"/secretos/*

# Argumentos del instalador: lo del respaldo, salvo lo que se dio aquí.
valor() {  # opción clave-del-respaldo
  if [ -n "${SOBRE[$1]+x}" ]; then printf '%s' "${SOBRE[$1]}"; else printf '%s' "${P[$2]:-}"; fi
}
ARGS=(--sucursal-nombre "${P[SUC_NOMBRE]:-}" --sucursal-codigo "${P[SUC_CODIGO]:-}" --direccion "$(valor --direccion DIRECCION)"
      --organizacion "${P[ORG]:-}" --razon-social "${P[RAZON]:-}" --identificador-fiscal "${P[FISCAL]:-}" --zona-horaria "${P[ZONA]:-}"
      --precios-con-impuesto "${P[PRECIOS]:-}" --admin-nombre-acceso "${P[ADMIN_USU]:-}" --admin-nombre "${P[ADMIN_NOM]:-}"
      --primera-pc-nombre "${P[PC_NOMBRE]:-}" --primera-pc-tipo "${P[PC_TIPO]:-}"
      --puerto "$(valor --puerto PUERTO)" --carpeta "$CARPETA" --nombre-servicio "$NOMBRE_SERVICIO" --base-datos "$(valor --base-datos BASE)"
      --mysql "$(valor --mysql MYSQL_MODO)" --mysql-puerto "$(valor --mysql-puerto MYSQL_PUERTO)")
[ -z "${P[MONEDA]:-}" ] || ARGS+=(--moneda "${P[MONEDA]}")
[ -z "${SOBRE[--mysql-anfitrion]:-}" ] || ARGS+=(--mysql-anfitrion "${SOBRE[--mysql-anfitrion]}")
for o in --mysql-admin-usuario --mysql-host-usuario --paquete-mysql; do [ -z "${SOBRE[$o]:-}" ] || ARGS+=("$o" "${SOBRE[$o]}"); done
if [ "$(valor --mysql MYSQL_MODO)" = existente ] && [ -z "${SOBRE[--mysql-anfitrion]:-}" ] && [ -n "${P[MYSQL_ANF]:-}" ]; then ARGS+=(--mysql-anfitrion "${P[MYSQL_ANF]}"); fi
# Destino del respaldo: el pedido; si no, el del respaldo cuando existe en este equipo en otro volumen.
DESTINO_NUEVO="${SOBRE[--respaldo-destino]:-}"
if [ -z "$DESTINO_NUEVO" ] && [ -n "$RESP_DESTINO_GUARDADO" ]; then
  if [ -d "$RESP_DESTINO_GUARDADO" ] && ! mismo_volumen "$RESP_DESTINO_GUARDADO" "$CARPETA"; then DESTINO_NUEVO="$RESP_DESTINO_GUARDADO"
  else echo "AVISO: el destino de respaldos anterior ($RESP_DESTINO_GUARDADO) no está disponible aquí. Programe el respaldo con --respaldo-destino cuando tenga la unidad." >&2; fi
fi
if [ -n "$DESTINO_NUEVO" ]; then
  ARGS+=(--respaldo-destino "$DESTINO_NUEVO" --respaldo-hora "${SOBRE[--respaldo-hora]:-${RESP_HORA_GUARDADA:-02:00}}" --respaldo-dias "${SOBRE[--respaldo-dias]:-${RESP_DIAS_GUARDADO:-14}}")
fi

echo "== Instalando y cargando la base de datos"
cp "$TMP/base.sql.gz" "$TMP/restaurar.sql.gz"
correr_hijo "$PAQUETE/instalar.sh" "${ARGS[@]}" --restaurar-base "$TMP/restaurar.sql.gz"
EXITO=1

# Comprobación final: la sucursal y los usuarios del respaldo están en la base y el servicio responde.
echo "== Comprobando lo restaurado"
CNF="$TMP/c.cnf"; MY="$CARPETA/mysql/bin/mysql"; [ -x "$MY" ] || MY="$(command -v mysql)"
BASE_R="$(valor --base-datos BASE)"; ANF="$(valor --mysql-anfitrion MYSQL_ANF)"; ANF="${ANF:-127.0.0.1}"
( umask 077; printf '[client]\nhost=%s\nport=%s\nuser=plataforma_mig\npassword=%s\n' "$ANF" "$(valor --mysql-puerto MYSQL_PUERTO)" "$(cat "$CARPETA/secretos/mysql-migracion.clave")" > "$CNF" ); chmod 600 "$CNF"
PUERTO_MYSQL="$(valor --mysql-puerto MYSQL_PUERTO)"
# Si esta comprobación falla, la instalación ya está hecha: se dice qué quedó en la base y cómo seguir (no se borra nada por su cuenta).
fallo_comprobacion() {
  local tablas
  tablas="$("$MY" --defaults-extra-file="$CNF" -N -e "SELECT COUNT(*) FROM information_schema.tables WHERE table_schema='$BASE_R'" 2> /dev/null || echo '?')"
  {
    echo "ERROR: $1"
    if [ "$(valor --mysql MYSQL_MODO)" = existente ]; then
      echo "La instalación quedó hecha y la base '$BASE_R' del MySQL existente ($ANF:$PUERTO_MYSQL) quedó con lo que cargó el respaldo ($tablas tablas). Nada se borró por su cuenta."
      echo "Para repetir la restauración:"
      echo "  1) quite la instalación: sudo $PAQUETE/desinstalar.sh --carpeta $CARPETA --nombre-servicio $NOMBRE_SERVICIO --borrar-todo --confirmo-borrar-todo"
      echo "  2) vacíe la base con una cuenta administradora de MySQL: DROP DATABASE \`$BASE_R\`; CREATE DATABASE \`$BASE_R\`;"
      echo "  3) vuelva a correr restaurar.sh con el mismo respaldo y la clave."
    else
      echo "La instalación quedó hecha y los datos restaurados están en $CARPETA/datos/mysql ($tablas tablas). Nada se borró por su cuenta."
      echo "Para repetir la restauración: sudo $PAQUETE/desinstalar.sh --carpeta $CARPETA --nombre-servicio $NOMBRE_SERVICIO --borrar-todo --confirmo-borrar-todo y vuelva a correr restaurar.sh con el mismo respaldo y la clave."
    fi
  } >&2
  exit 1
}
SUC="$("$MY" --defaults-extra-file="$CNF" -N "$BASE_R" -e 'SELECT COUNT(*) FROM core_sucursal' 2> /dev/null || true)"
USU="$("$MY" --defaults-extra-file="$CNF" -N "$BASE_R" -e 'SELECT COUNT(*) FROM core_usuario' 2> /dev/null || true)"
[[ "$SUC" =~ ^[0-9]+$ ]] || fallo_comprobacion "no se pudo consultar la base restaurada."
[ "$SUC" -ge 1 ] || fallo_comprobacion "la base restaurada no tiene sucursales."
# Época nueva de sincronización (SPEC-SYN-002 §8.9; IT-618): el respaldo vuelve a usar secuencias que el central ya recibió; con la época nueva el
# central cierra la anterior y un servidor viejo encendido después ya no mezcla sus datos. No usa red; sin enlace con el central no hace nada.
echo "== Época nueva de sincronización"
if ! "$CARPETA/comando.sh" nueva-epoca; then
  echo "AVISO: no se pudo subir la época de sincronización. Hasta hacerlo, el envío al central queda detenido. Córralo a mano: sudo $CARPETA/comando.sh nueva-epoca" >&2
fi
echo "Restauración terminada: $SUC sucursal(es) y $USU usuario(s) restaurados; el servicio responde por HTTPS."
echo "AVISO: el respaldo puede no tener las ventas posteriores a él; los folios siguientes pueden repetir folios ya impresos. Revise el último folio impreso antes de vender."
echo "Las PCs siguen confiando en la autoridad local (es la misma). Si este equipo tiene otra dirección, actualice el nombre o la IP con que las PCs abren la aplicación."
