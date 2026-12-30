#!/usr/bin/env bash
# Desinstala el servidor central (SPEC-INS-002 §4.1, IT-717). Por omisión CONSERVA los datos: datos/, respaldos/, secretos/ (con firma/),
# configuracion/, pki/, registro/, caddy-datos/ y los usuarios. Solo con --borrar-todo y --confirmo-borrar-todo se borra la carpeta y los usuarios.
# Uso: sudo ./desinstalar.sh [--carpeta /opt/plataforma-central] [--nombre-servicio S] [--borrar-todo --confirmo-borrar-todo]
# Códigos: 0 correcto · 2 uso · 3 se niega sin cambiar nada (no es un central, enlace en el camino, otra instalación o un respaldo en curso).
set -euo pipefail
AQUI="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
# shellcheck source=../linux/lib/comun.sh
. "$AQUI/lib/comun.sh"
# shellcheck source=lib/central.sh
. "$AQUI/lib/central.sh"

CARPETA=/opt/plataforma-central; SERVICIO_OPCION=""; BORRAR=0; CONFIRMO=0
while [ $# -gt 0 ]; do
  case "$1" in
    --ayuda|-h|--help) sed -n '2,5p' "$0"; exit 0;;
    --borrar-todo) BORRAR=1; shift; continue;;
    --confirmo-borrar-todo) CONFIRMO=1; shift; continue;;
  esac
  [ $# -ge 2 ] || uso "Falta el valor de $1"
  case "$1" in
    --carpeta) CARPETA="$2";; --nombre-servicio) SERVICIO_OPCION="$2";;
    *) uso "Opción desconocida: $1";;
  esac
  shift 2
done
[[ "$CARPETA" = /* ]] && [[ "$CARPETA" =~ ^[A-Za-z0-9_./-]+$ ]] || uso "--carpeta debe ser una ruta absoluta (letras, números y . _ / -)"
ruta_normal "$CARPETA" || uso "--carpeta no admite componentes vacíos (//), '.' ni '..'"
CARPETA="${CARPETA%/}"; [ -n "$CARPETA" ] || uso "--carpeta no puede ser la raíz"
! carpeta_prohibida "$CARPETA" || uso "--carpeta no puede ser una ruta del sistema ni una carpeta general (/opt, /var, /home...)"
[ "$BORRAR" = 0 ] || [ "$CONFIRMO" = 1 ] || uso "--borrar-todo borra la base, los respaldos y los secretos; confírmelo con --confirmo-borrar-todo"
[ "$CONFIRMO" = 0 ] || [ "$BORRAR" = 1 ] || uso "--confirmo-borrar-todo solo va con --borrar-todo"
[ -z "$SERVICIO_OPCION" ] || [[ "$SERVICIO_OPCION" =~ ^[a-z][a-z0-9-]{1,24}$ ]] || uso "--nombre-servicio: minúsculas, números y guion (2 a 25)"

# ---------------------------------------------------------------- negativas (3): antes de tocar nada
[ "$(id -u)" -eq 0 ] || niega "Se necesitan permisos de administrador (root): use sudo."
! camino_con_enlaces "$CARPETA" || niega "Un componente de '$CARPETA' es un enlace simbólico."
PARAMETROS="$CARPETA/configuracion/parametros-instalacion.env"
[ -f "$PARAMETROS" ] && [ "$(guardado "$PARAMETROS" ROL)" = central ] || niega "'$CARPETA' no es la carpeta de un central (no tiene ROL=central en configuracion/parametros-instalacion.env)."
! es_carpeta_de_sucursal "$CARPETA" || niega "'$CARPETA' es una instalación de sucursal."
SERVICIO="$(guardado "$PARAMETROS" SERVICIO)"
[[ "$SERVICIO" =~ ^[a-z][a-z0-9-]{1,24}$ ]] || niega "Los parámetros de '$CARPETA' no traen un nombre de servicio válido."
[ -z "$SERVICIO_OPCION" ] || [ "$SERVICIO_OPCION" = "$SERVICIO" ] || niega "El servicio de '$CARPETA' es '$SERVICIO', no '$SERVICIO_OPCION'."
MYSQL_MODO="$(guardado "$PARAMETROS" MYSQL_MODO)"
mkdir -p /run
exec 8> /run/plataforma-central-instalar.lock
flock -n 8 || niega "Hay otra instalación del central en curso."
if [ -d "$CARPETA/datos" ]; then
  exec 9> "$CARPETA/datos/respaldo.lock"
  flock -n 9 || niega "Hay un respaldo o una actualización en curso (candado datos/respaldo.lock)."
fi
ARCHIVO_REGISTRO="$CARPETA/registro/desinstalacion.log"
info "Desinstalando el central $SERVICIO de $CARPETA"

# ---------------------------------------------------------------- las 7 unidades
for u in "$SERVICIO-respaldo.timer" "$SERVICIO-alerta-certificado.timer" "$SERVICIO-renovar-certificado.timer" "$SERVICIO-respaldo.service" "$SERVICIO-alerta-certificado.service" "$SERVICIO-renovar-certificado.service" \
         "$SERVICIO-caddy.service" "$SERVICIO.service" "$SERVICIO-mysql.service"; do
  systemctl disable --now "$u" > /dev/null 2>&1 || true   # una unidad que no existe o ya está parada no es un error al desinstalar
  rm -f "/etc/systemd/system/$u"
  case "$u" in "$SERVICIO-caddy.service"|"$SERVICIO-mysql.service") rm -rf "/etc/systemd/system/$u.d";; esac   # IT-735: drop-ins de endurecimiento
done
systemctl daemon-reload
for u in "$SERVICIO-respaldo.service" "$SERVICIO-alerta-certificado.service" "$SERVICIO-renovar-certificado.service"; do systemctl reset-failed "$u" > /dev/null 2>&1 || true; done

# ---------------------------------------------------------------- cortafuegos: solo lo anotado por este servicio, y sin uso (copia adaptada de cerrar_puertos de la sucursal)
puerto_en_uso() {  # puerto: 0 lo usa algún programa; 1 está libre; 2 no se pudo saber
  local escucha
  # IT-877: no cuenta el outbound-proxy del runner en 127.0.0.2:PUERTO (igual que procesos_en_puerto en lib/central.sh); todo otro proceso sí.
  escucha="$(ss -ltnpH "sport = :$1" 2> /dev/null)" || return 2
  escucha="$(awk '$4 == "127.0.0.2:'"$1"'" && /outbound-proxy/ {next} {print}' <<< "$escucha")"
  [ -n "$escucha" ]
}
cerrar_puertos() {
  local registro="$CONF_DIR/cortafuegos.abierto" gestor puerto servicio zona reglas uso cerrados=0 pendientes=0
  if [ -f "$registro" ]; then
    while read -r gestor puerto servicio zona <&3; do
      [[ "$puerto" =~ ^[0-9]+$ ]] && [ "$servicio" = "$SERVICIO" ] || { pendientes=1; continue; }
      uso=0; puerto_en_uso "$puerto" || uso=$?
      if [ "$uso" = 0 ]; then
        echo "El puerto $puerto sigue en uso en este equipo (otro programa): no se cierra."; continue
      elif [ "$uso" != 1 ]; then
        echo "No se pudo comprobar con ss si el puerto $puerto está en uso: no se cierra."; pendientes=1; continue
      fi
      case "$gestor" in
        ufw)
          # La regla debe seguir siendo la de este servicio (mismo comentario). Nunca el 22 ni una regla ajena.
          reglas="$(ufw show added 2> /dev/null || true)"
          if grep -qxF "ufw allow $puerto/tcp comment '$SERVICIO'" <<< "$reglas" && ufw delete allow "$puerto/tcp" > /dev/null; then
            echo "ufw: puerto $puerto cerrado."; cerrados=1; sed -i "/^$gestor $puerto $servicio\( \|$\)/d" "$registro"
          else pendientes=1; fi;;
        firewalld)
          if [ -n "$zona" ] && firewall-cmd --permanent --zone="$zona" --query-port="$puerto/tcp" > /dev/null 2>&1 \
             && firewall-cmd --permanent --zone="$zona" --remove-port="$puerto/tcp" > /dev/null; then
            firewall-cmd --zone="$zona" --remove-port="$puerto/tcp" > /dev/null 2>&1 || true   # sin --reload: recargar quitaría las reglas temporales de otros
            echo "firewalld: puerto $puerto cerrado."; cerrados=1; sed -i "/^$gestor $puerto $servicio\( \|$\)/d" "$registro"
          else pendientes=1; fi;;
        *) pendientes=1;;
      esac
    done 3< "$registro"
  fi
  if [ "$pendientes" = 1 ] || { [ "$cerrados" = 0 ] && [ ! -s "$registro" ]; }; then
    echo "AVISO: no se pudo confirmar qué puerto del cortafuegos abrió esta instalación; no se tocó. Si ya no se usa, ciérrelo con ufw delete allow <puerto>/tcp o firewall-cmd --remove-port."
  fi
}
CONF_DIR="$CARPETA/configuracion"
cerrar_puertos

# ---------------------------------------------------------------- archivos
cd /
if [ "$BORRAR" = 1 ]; then
  rm -rf "${CARPETA:?}"
  userdel "$SERVICIO" 2> /dev/null || true; userdel "$SERVICIO-db" 2> /dev/null || true; userdel "$SERVICIO-caddy" 2> /dev/null || true
  echo "Se borró todo: $CARPETA y los usuarios del servicio."
  [ "$MYSQL_MODO" != existente ] || echo "AVISO: la base y las cuentas de la aplicación siguen en el MySQL existente; bórrelas ahí si ya no se usan."
else
  # Con una actualización cortada, los archivos (también previa/, VERSION y HUELLA) son lo que la recuperación necesita: no se borra ninguno.
  if [ -f "$CARPETA/actualizacion-en-curso" ]; then
    echo "AVISO: hay una actualización cortada ($CARPETA/actualizacion-en-curso). Se conservan también los archivos del servidor; al reinstalar con el paquete se recupera (LEEME, sección Recuperación)."
  else
    # Los archivos del paquete; los binarios ya descargados (mysql/, caddy, descargas/) se conservan para no bajarlos otra vez.
    for x in servidor portal migraciones previa proxy lib plantillas comando.sh instalar.sh respaldo.sh restaurar.sh desinstalar.sh alerta-certificado.sh renovar-certificado-central.sh \
             actualizar.sh descargas.txt descargas-central.txt MANIFIESTO.sha256 LEEME.md VERSION HUELLA VERSION.nueva HUELLA.nueva; do
      rm -rf "${CARPETA:?}/$x"
    done
    find "$CARPETA" -maxdepth 1 -type d -name 'instantanea.??????' -exec rm -rf {} + 2> /dev/null || true
  fi
  echo "Servicios quitados. Se conservan los datos, los respaldos, los secretos (con la clave de firma), la configuración y los usuarios en $CARPETA."
  echo "Para volver a instalar, corra instalar.sh del paquete con la misma carpeta."
fi
