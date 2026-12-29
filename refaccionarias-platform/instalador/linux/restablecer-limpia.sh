#!/usr/bin/env bash
# Restablecer a limpia (IT-487, DEC-257): convierte una instalación DEMO en una base productiva limpia. NO convierte: respalda, BORRA la base y la recrea
# con migraciones y catálogos del SAT. Solo opera sobre una base cuya marca (marca-instalacion) dice tipo=demo. Corre desde la carpeta del paquete (necesita
# lib/), como administrador. Ayuda: ./restablecer-limpia.sh --ayuda
# Códigos de salida: 0 correcto; 1 falló un paso (si ya se borró, queda recuperable: ver el mensaje); 2 uso; 3 se niega sin cambiar nada;
# 4 restablecida con aviso (catálogos del SAT pendientes).
set -euo pipefail
PAQUETE="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
# shellcheck source=lib/comun.sh
. "$PAQUETE/lib/comun.sh"
# shellcheck source=lib/cifrado.sh
. "$PAQUETE/lib/cifrado.sh"
atrapar_senales

ayuda() { cat <<'AYUDA'
Uso: sudo ./restablecer-limpia.sh [--carpeta C] [--palabra RESTABLECER] [datos del negocio]

Convierte una instalación DEMO en productiva y limpia: respaldo cifrado previo (en <carpeta>/respaldos-previos/, con la historia de la demo), borra y recrea
la base configurada con migraciones y catálogos del SAT, y la marca productiva. Se niega (código 3) si la base no está marcada demo, si no se escribe
exactamente la palabra RESTABLECER (con terminal se pide; sin terminal va en --palabra) o si el respaldo previo no se puede verificar (código 1; no borra nada).
La base es solo la configurada en la instalación (nunca otra). Queda sin organización: con los datos del negocio (--organizacion --razon-social
--identificador-fiscal --sucursal-codigo --sucursal-nombre --zona-horaria --precios-con-impuesto si|no --admin-nombre-acceso --admin-nombre [--moneda])
corre la primera configuración; sin ellos imprime el comando para hacerla.
AYUDA
}

CARPETA=/opt/plataforma; PALABRA=""; PALABRA_DADA=0
declare -A NEG=()
while [ $# -gt 0 ]; do
  case "$1" in
    --ayuda|-h|--help) ayuda; exit 0;;
    --carpeta) CARPETA="${2:?Falta el valor de --carpeta}"; shift;;
    --palabra) PALABRA="${2-}"; PALABRA_DADA=1; shift;;
    --organizacion|--razon-social|--identificador-fiscal|--sucursal-codigo|--sucursal-nombre|--zona-horaria|--precios-con-impuesto|--admin-nombre-acceso|--admin-nombre|--moneda)
      NEG["${1#--}"]="${2:?Falta el valor de $1}"; shift;;
    *) echo "Opción desconocida: $1 (use --ayuda)" >&2; exit 2;;
  esac
  shift
done
[ "$(id -u)" -eq 0 ] || { echo "ERROR: use sudo." >&2; exit 1; }
umask 077
PARAMETROS="$CARPETA/configuracion/parametros-instalacion.env"
[ -f "$PARAMETROS" ] && [ -x "$CARPETA/comando.sh" ] || { echo "ERROR: $CARPETA no es una instalación (falta configuracion/parametros-instalacion.env o comando.sh). No se cambió nada." >&2; exit 3; }
mkdir -p "$CARPETA/registro"; ARCHIVO_REGISTRO="$CARPETA/registro/restablecer.log"
niega() { printf 'ERROR: %s No se cambió nada.\n' "$*" >&2; registrar "SE NIEGA: $*"; exit 3; }

# La base, el servicio y el MySQL salen SOLO de la configuración guardada de la instalación.
BASE="$(guardado "$PARAMETROS" BASE)"; SERVICIO="$(guardado "$PARAMETROS" SERVICIO)"
MYSQL_ANF="$(guardado "$PARAMETROS" MYSQL_ANF)"; MYSQL_PUERTO="$(guardado "$PARAMETROS" MYSQL_PUERTO)"; PUERTO="$(guardado "$PARAMETROS" PUERTO)"
[ -n "$BASE" ] && [ -n "$SERVICIO" ] && [ -n "$MYSQL_ANF" ] && [ -n "$MYSQL_PUERTO" ] || niega "La configuración guardada de la instalación está incompleta."
[[ "$BASE" =~ ^[A-Za-z][A-Za-z0-9_]{0,40}$ ]] || niega "El nombre de la base guardado no es válido."
UNIDAD="$SERVICIO.service"; SEC="$CARPETA/secretos"; PREVIOS="$CARPETA/respaldos-previos"; EN_CURSO="$CARPETA/restablecer-en-curso"
[ ! -e "$CARPETA/actualizacion-en-curso" ] || niega "Hay una actualización sin resolver ($CARPETA/actualizacion-en-curso)."

REANUDA=0; RESPALDO=""
# Barrera 1: la marca se lee SIEMPRE (también si hay un restablecimiento sin terminar). Productiva, sin marca o ilegible = se niega, salvo la reanudación de abajo.
marca="$("$CARPETA/comando.sh" marca-instalacion leer 2> /dev/null)" || marca=""
tipo="$(printf '%s\n' "$marca" | sed -n 's/^tipo=//p' | head -1)"
if [ -f "$EN_CURSO" ]; then
  if [ "$tipo" = productiva ]; then
    # Un archivo viejo (un restablecimiento que terminó pero no pudo quitarlo, o una restauración) no puede autorizar el borrado de una base productiva.
    mv -f "$EN_CURSO" "$EN_CURSO.obsoleto" 2> /dev/null || true
    niega "Había una marca de restablecimiento sin terminar, pero la base ya es productiva: se apartó como $EN_CURSO.obsoleto y NO se borró nada."
  fi
fi
CLIENTE="$CARPETA/mysql/bin/mysql"; [ -x "$CLIENTE" ] || CLIENTE="$(command -v mysql || true)"
DUMP="$CARPETA/mysql/bin/mysqldump"; [ -x "$DUMP" ] || DUMP="$(command -v mysqldump || true)"
[ -n "$CLIENTE" ] && [ -n "$DUMP" ] || { echo "ERROR: faltan mysql y mysqldump. No se cambió nada." >&2; exit 1; }
[ -s "$SEC/mysql-migracion.clave" ] || { echo "ERROR: falta la clave de la cuenta de migrar. No se cambió nada." >&2; exit 1; }
TMP="$(mktemp -d "$CARPETA/restablecer.XXXXXX")"; chmod 700 "$TMP"
limpiar() { ignorar_senales; [ -z "${TMP:-}" ] || rm -rf "${TMP:?}"; }
trap limpiar EXIT
MY_MIG="$TMP/migracion.cnf"
printf '[client]\nhost=%s\nport=%s\nuser=plataforma_mig\npassword=%s\n' "$MYSQL_ANF" "$MYSQL_PUERTO" "$(cat "$SEC/mysql-migracion.clave")" > "$MY_MIG"; chmod 600 "$MY_MIG"
if [ "$tipo" = demo ]; then
  # Base demo: si había un restablecimiento sin terminar (falló antes de borrar), se ignora: se hace un respaldo NUEVO y verificado antes de borrar.
  [ ! -f "$EN_CURSO" ] || mv -f "$EN_CURSO" "$EN_CURSO.obsoleto" 2> /dev/null || true
elif [ -f "$EN_CURSO" ]; then
  # Sin marca: solo es la reanudación de un restablecimiento cortado DESPUÉS de borrar si la base ya no tiene organización ni sucursales (y su respaldo previo está).
  RESPALDO="$(guardado "$EN_CURSO" RESPALDO)"
  [ -s "$RESPALDO" ] || niega "Hay un restablecimiento sin terminar y su respaldo previo ($RESPALDO) no está. No se continúa; vea el LEEME, sección Recuperación."
  hay="$("$CLIENTE" --defaults-extra-file="$MY_MIG" -N -e "SELECT COUNT(*) FROM information_schema.tables WHERE table_schema='$BASE' AND table_name='core_sucursal'" 2> /dev/null || true)"
  [[ "$hay" =~ ^[0-9]+$ ]] || niega "No se pudo comprobar el estado de la base '$BASE' para continuar el restablecimiento."
  if [ "$hay" -gt 0 ]; then
    filas="$("$CLIENTE" --defaults-extra-file="$MY_MIG" -N -e "SELECT COUNT(*) FROM \`$BASE\`.core_sucursal" 2> /dev/null || true)"
    [[ "$filas" =~ ^[0-9]+$ ]] && [ "$filas" -eq 0 ] || { mv -f "$EN_CURSO" "$EN_CURSO.obsoleto" 2> /dev/null || true; niega "La base '$BASE' tiene sucursales y no está marcada demo: no es un restablecimiento a medias (se apartó $EN_CURSO como obsoleto)."; }
  fi
  REANUDA=1
else
  niega "Solo se restablece una base marcada demo (la marca es '${tipo:-ilegible o ausente}')."
fi

# Barrera 2: la palabra exacta.
if [ "$PALABRA_DADA" = 0 ]; then
  if [ -t 0 ] && [ -t 1 ]; then
    echo "Se va a BORRAR la base '$BASE' (demostración) y a crearla de nuevo, vacía y productiva. Antes se hace un respaldo cifrado."
    printf 'Escriba exactamente RESTABLECER para continuar: '
    IFS= read -r PALABRA || niega "Entrada cerrada."
  else
    niega "Sin terminal, la palabra va en --palabra RESTABLECER."
  fi
fi
[ "$PALABRA" = "RESTABLECER" ] || niega "La palabra no es exactamente RESTABLECER."

# ---------------------------------------------------------------- Barrera 3: respaldo previo, escrito y verificado ANTES de borrar nada
if [ "$REANUDA" = 0 ]; then
  mkdir -p "$PREVIOS"; chmod 700 "$PREVIOS"
  CLAVE="$(cat "$SEC/respaldo.clave" 2> /dev/null || true)"; CLAVE_NUEVA=0
  if ! clave_valida "$CLAVE"; then CLAVE="$(clave_nueva)"; CLAVE_NUEVA=1; fi
  CONT="$TMP/contenido"; mkdir -p "$CONT"
  volcar_base "$MY_MIG" "$DUMP" "$BASE" "$CONT/base.sql.gz" || { echo "ERROR: no se pudo respaldar la base; NO se borró nada." >&2; registrar "respaldo previo: falló el volcado"; exit 1; }
  cp -a "$SEC" "$CONT/secretos"; rm -f "$CONT/secretos/respaldo.clave"
  [ ! -d "$CARPETA/pki" ] || cp -a "$CARPETA/pki" "$CONT/pki"
  cp -a "$CARPETA/configuracion" "$CONT/configuracion"
  [ ! -d "$CARPETA/archivos" ] || cp -a "$CARPETA/archivos" "$CONT/archivos"
  [ ! -f "$CARPETA/VERSION" ] || cp "$CARPETA/VERSION" "$CONT/VERSION"
  ( cd "$CONT" && find . -type f ! -name MANIFIESTO.sha256 -print0 | LC_ALL=C sort -z | xargs -0 sha256sum > MANIFIESTO.sha256 )
  tar -C "$CONT" -czf "$TMP/contenido.tgz" . || { echo "ERROR: no se pudo empaquetar el respaldo; NO se borró nada." >&2; exit 1; }
  NOMBRE="plataforma-$SERVICIO-previo-restablecer-$(date -u +%Y%m%d-%H%M%S).respaldo"
  PARCIAL="$PREVIOS/$NOMBRE.parcial"
  cifrar_archivo "$TMP/contenido.tgz" "$PARCIAL" "$CLAVE" || { rm -f "${PARCIAL:?}"; echo "ERROR: no se pudo escribir el respaldo cifrado; NO se borró nada." >&2; exit 1; }
  sync "$PARCIAL" 2> /dev/null || sync
  VER="$TMP/verificacion"; mkdir -p "$VER"; chmod 700 "$VER"
  if ! errores="$(abrir_respaldo "$PARCIAL" "$CLAVE" "$VER" 2>&1)"; then
    rm -f "${PARCIAL:?}"
    echo "ERROR: el respaldo escrito no pasó la verificación ($(printf '%s' "$errores" | head -1)); NO se borró nada." >&2; registrar "respaldo previo: no verificó"; exit 1
  fi
  mv -f "$PARCIAL" "$PREVIOS/$NOMBRE"; RESPALDO="$PREVIOS/$NOMBRE"
  registrar "respaldo previo verificado: $RESPALDO"
  echo "Respaldo previo verificado (con la historia de la demo): $RESPALDO"
  if [ "$CLAVE_NUEVA" = 1 ]; then
    echo "== CLAVE DE ESTE RESPALDO: es la ÚNICA copia (se muestra una sola vez y no se guarda). El respaldo contiene secretos/ de la instalación: guarde la clave FUERA de este servidor, o no se podrá abrir. =="
    echo "   $(clave_para_mostrar "$CLAVE")"
  fi
  # Desde aquí puede quedar la base vacía o a medias: la marca permite repetir el comando con la misma palabra.
  printf 'RESPALDO=%s\n' "$RESPALDO" > "$EN_CURSO"
fi

# ---------------------------------------------------------------- borrar y recrear
recuperable() {  # mensaje: el estado queda recuperable
  echo "ERROR: $1" >&2
  echo "El estado es recuperable: el respaldo previo está en $RESPALDO. Repita este comando (con la palabra RESTABLECER) para continuar, o restaure ese respaldo con restaurar.sh (LEEME, sección Recuperación)." >&2
  registrar "FALLÓ a medias: $1"
  exit 1
}
info "Deteniendo el servicio $UNIDAD y recreando la base '$BASE'"
systemctl stop "$UNIDAD" 2> /dev/null || true
! systemctl is-active --quiet "$UNIDAD" || recuperable "No se pudo detener el servicio; no se borró nada."
vaciar_base "$MY_MIG" "$CLIENTE" "$BASE" || recuperable "No se pudo recrear la base '$BASE'."
banderas_demo "$CARPETA" productiva   # IT-589: deja de ser demo; vale lo compilado: Taller encendido (DEC-336), facturación apagada
! fiscal_demo "/etc/systemd/system/$UNIDAD.d/fiscal-demo.conf" productiva || systemctl daemon-reload   # IT-591: sin el adaptador del sandbox
"$CARPETA/comando.sh" migrar > "$TMP/migrar.txt" 2>&1 || { tail -15 "$TMP/migrar.txt" >&2; recuperable "Las migraciones fallaron sobre la base recreada."; }
registrar "migrar: $(tail -1 "$TMP/migrar.txt")"

SAT_FALLO=0
SAT="$PAQUETE/catalogos/catalogos-sat.zip"; [ -f "$SAT" ] || SAT="$CARPETA/catalogos/catalogos-sat.zip"
if [ -f "$SAT" ]; then
  # El comando corre como el usuario del servicio: con la umask 077 de este guion, hay que dar permisos de lectura explícitos (como instalar.sh).
  install -d -m 755 "$CARPETA/catalogos"
  [ "$SAT" = "$CARPETA/catalogos/catalogos-sat.zip" ] || install -m 644 "$SAT" "$CARPETA/catalogos/catalogos-sat.zip"
  chmod 644 "$CARPETA/catalogos/catalogos-sat.zip"
  SAT="$CARPETA/catalogos/catalogos-sat.zip"
  if "$CARPETA/comando.sh" cargar-catalogos-fiscales "$SAT" > "$TMP/sat.txt" 2>&1; then info "Catálogos del SAT al día."; else cat "$TMP/sat.txt" >&2; SAT_FALLO=1; registrar "catálogos del SAT: no se cargaron"; fi
else
  SAT="$CARPETA/catalogos/catalogos-sat.zip"; SAT_FALLO=1; registrar "no hay catálogos del SAT en el paquete ni en la instalación"
fi
"$CARPETA/comando.sh" verificar-datos > "$TMP/verificar.txt" 2>&1 || { tail -15 "$TMP/verificar.txt" >&2; recuperable "verificar-datos no pasó sobre la base recreada."; }

CATALOGOS=cargados; [ "$SAT_FALLO" = 0 ] || CATALOGOS=pendientes
"$CARPETA/comando.sh" marca-instalacion fijar --tipo productiva --catalogos "$CATALOGOS" > "$TMP/marca.txt" 2>&1 || { tail -5 "$TMP/marca.txt" >&2; recuperable "No se pudo marcar la base como productiva."; }
registrar "marca: productiva, catálogos $CATALOGOS"
rm -f "${EN_CURSO:?}"   # hecho lo irreversible: ya no hay nada que reanudar

systemctl restart "$UNIDAD" || true
salud=""; for _ in $(seq 1 60); do
  salud="$(curl -fsS --max-time 10 --cacert "$CARPETA/pki/autoridad-local.crt" --connect-to "localhost:$PUERTO:127.0.0.1:$PUERTO" "https://localhost:$PUERTO/api/v1/core/salud" 2> /dev/null || true)"
  printf '%s' "$salud" | grep -q '"estado":"ok"' && break; sleep 1
done
printf '%s' "$salud" | grep -q '"estado":"ok"' || { echo "ERROR: la base quedó limpia y marcada productiva, pero el servicio no respondió sano. Vea: journalctl -u $UNIDAD" >&2; exit 1; }

# ---------------------------------------------------------------- primera configuración
if [ -n "${NEG[organizacion]:-}" ]; then
  for k in razon-social identificador-fiscal sucursal-codigo sucursal-nombre zona-horaria precios-con-impuesto admin-nombre-acceso admin-nombre; do
    [ -n "${NEG[$k]:-}" ] || { echo "ERROR: faltó --$k para la primera configuración; la base quedó limpia: hágala con el comando de abajo." >&2; NEG=(); break; }
  done
fi
if [ -n "${NEG[organizacion]:-}" ]; then
  args=(primera-configuracion --organizacion "${NEG[organizacion]}" --empresa "${NEG[razon-social]}" --rfc "${NEG[identificador-fiscal]}" --sucursal-codigo "${NEG[sucursal-codigo]}"
        --sucursal-nombre "${NEG[sucursal-nombre]}" --zona "${NEG[zona-horaria]}" --admin-nombre-acceso "${NEG[admin-nombre-acceso]}" --admin-nombre "${NEG[admin-nombre]}"
        --precios-con-impuesto "$([ "${NEG[precios-con-impuesto]}" = si ] && echo true || echo false)")
  [ -z "${NEG[moneda]:-}" ] || args+=(--moneda "${NEG[moneda]}")
  echo; echo "== Primer administrador (la contraseña temporal sale solo por pantalla, no se guarda en el registro) =="
  "$CARPETA/comando.sh" "${args[@]}" || { echo "ERROR: no se pudo crear la configuración inicial; la base quedó limpia. Repita: $CARPETA/comando.sh primera-configuracion ..." >&2; exit 1; }
else
  echo
  echo "La base quedó limpia y SIN organización. Haga la primera configuración con:"
  echo "  $CARPETA/comando.sh primera-configuracion --organizacion ... --empresa ... --rfc ... --sucursal-codigo ... --sucursal-nombre ... --zona ... --admin-nombre-acceso ... --admin-nombre ... --precios-con-impuesto true|false"
fi
echo "Restablecida: base '$BASE' productiva y limpia. El respaldo previo (historia de la demo) queda en $RESPALDO; no se borra."
if [ "$SAT_FALLO" = 1 ]; then
  {
    echo; echo "================================================================"
    echo "AVISO: CATÁLOGOS SAT PENDIENTES. La base se restableció, pero los catálogos del SAT no se cargaron."
    echo "Para repetir la carga: $CARPETA/comando.sh cargar-catalogos-fiscales $SAT"
    echo "================================================================"
  } >&2
  exit 4
fi
