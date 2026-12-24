#!/usr/bin/env bash
# Desinstala el servidor de sucursal (SPEC-INS-001 §2). Por omisión CONSERVA los datos: la base, los respaldos, los secretos y la autoridad local.
# Solo con --borrar-todo y --confirmo-borrar-todo se borra la carpeta entera (incluida la base que instaló este guion).
# Uso: sudo ./desinstalar.sh [--carpeta /opt/plataforma] [--nombre-servicio plataforma-sucursal] [--borrar-todo --confirmo-borrar-todo]
set -euo pipefail
CARPETA=/opt/plataforma; SERVICIO=plataforma-sucursal; BORRAR=0; CONFIRMO=0
while [ $# -gt 0 ]; do
  case "$1" in
    --carpeta) CARPETA="$2"; shift 2;; --nombre-servicio) SERVICIO="$2"; shift 2;;
    --borrar-todo) BORRAR=1; shift;; --confirmo-borrar-todo) CONFIRMO=1; shift;;
    *) echo "Opción desconocida: $1" >&2; exit 2;;
  esac
done
[ "$(id -u)" -eq 0 ] || { echo "ERROR: use sudo." >&2; exit 1; }
[ "$BORRAR" = 0 ] || [ "$CONFIRMO" = 1 ] || { echo "ERROR: --borrar-todo borra la base y los respaldos; confírmelo con --confirmo-borrar-todo." >&2; exit 1; }
[[ "$CARPETA" = /* ]] && [ "$CARPETA" != / ] || { echo "ERROR: --carpeta debe ser una ruta absoluta distinta de /" >&2; exit 2; }
# IT-255 (IN-8): --borrar-todo solo borra una carpeta que tenga las señales de una instalación (su configuración guardada o sus secretos); una
# carpeta mal escrita (/opt en vez de /opt/plataforma) se niega antes de tocar nada.
if [ "$BORRAR" = 1 ] && [ -e "$CARPETA" ] && [ ! -f "$CARPETA/configuracion/parametros-instalacion.env" ] && [ ! -d "$CARPETA/secretos" ]; then
  echo "ERROR (IN-8): $CARPETA no parece una instalación de la plataforma (no tiene configuracion/parametros-instalacion.env ni secretos/); no se borró ni se detuvo nada. Revise --carpeta." >&2
  exit 2
fi

for u in "$SERVICIO-respaldo.timer" "$SERVICIO-respaldo.service" "$SERVICIO-renovar-certificado.timer" "$SERVICIO-renovar-certificado.service" "$SERVICIO.service" "$SERVICIO-mysql.service"; do
  systemctl disable --now "$u" 2> /dev/null || true
  rm -f "/etc/systemd/system/$u"
done
rm -rf "/etc/systemd/system/$SERVICIO.service.d"   # IT-591: complemento de la demo (facturación en el sandbox)
systemctl daemon-reload

# IT-496: cierra solo lo que instalar.sh anotó para este servicio. Se lee antes de borrar la carpeta. Ante cualquier duda no se toca nada.
DIR_UNIDADES="${PLATAFORMA_DIR_UNIDADES:-/etc/systemd/system}"   # solo las pruebas la cambian
puerto_en_uso() {  # puerto: 0 lo usa otra instalación del equipo (aunque esté detenida) o algún programa; 1 está libre; 2 no se pudo saber
  local unidad entorno escucha
  for unidad in "$DIR_UNIDADES"/*.service; do
    [ -f "$unidad" ] || continue
    entorno="$(sed -n 's/^EnvironmentFile=-\{0,1\}//p' "$unidad" | head -1)"
    [ -n "$entorno" ] && grep -qsE "^ASPNETCORE_URLS=.*:$1([;/\"]|\$)" "$entorno" && return 0
  done
  escucha="$(ss -ltnH "sport = :$1" 2> /dev/null)" || return 2   # IT-504: ss falta o falló
  [ -n "$escucha" ]
}
cerrar_puertos() {
  local registro="$CARPETA/configuracion/cortafuegos.abierto" gestor puerto servicio zona reglas uso cerrados=0 pendientes=0
  if [ -f "$registro" ]; then
    while read -r gestor puerto servicio zona <&3; do
      [[ "$puerto" =~ ^[0-9]+$ ]] && [ "$servicio" = "$SERVICIO" ] || { pendientes=1; continue; }
      uso=0; puerto_en_uso "$puerto" || uso=$?
      if [ "$uso" = 0 ]; then
        echo "El puerto $puerto sigue en uso en este equipo (otra instalación u otro programa): no se cierra."; continue
      elif [ "$uso" != 1 ]; then
        echo "No se pudo comprobar con ss si el puerto $puerto está en uso: no se cierra."; pendientes=1; continue
      fi
      case "$gestor" in
        ufw)
          # La regla debe seguir siendo la de este servicio (mismo comentario).
          reglas="$(ufw show added 2> /dev/null || true)"
          if grep -qxF "ufw allow $puerto/tcp comment '$SERVICIO'" <<< "$reglas" && ufw delete allow "$puerto/tcp" > /dev/null; then
            echo "ufw: puerto $puerto cerrado."; cerrados=1; sed -i "/^$gestor $puerto $servicio\( \|$\)/d" "$registro"
          else pendientes=1; fi;;
        firewalld)
          if [ -n "$zona" ] && firewall-cmd --permanent --zone="$zona" --query-port="$puerto/tcp" > /dev/null 2>&1 \
             && firewall-cmd --permanent --zone="$zona" --remove-port="$puerto/tcp" > /dev/null; then
            # Sin --reload: recargar quitaría las reglas temporales de otros.
            firewall-cmd --zone="$zona" --remove-port="$puerto/tcp" > /dev/null 2>&1 || true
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
cerrar_puertos

if [ "$BORRAR" = 1 ]; then
  rm -rf "$CARPETA"
  userdel "$SERVICIO" 2> /dev/null || true; userdel "$SERVICIO-db" 2> /dev/null || true
  echo "Se borró todo: $CARPETA."
else
  # IT-155: con una actualización cortada, los archivos (también "previa", VERSION y HUELLA) son lo que la recuperación necesita: no se borra ninguno.
  if [ -f "$CARPETA/actualizacion-en-curso" ]; then
    echo "AVISO: hay una actualización cortada ($CARPETA/actualizacion-en-curso). Se conservan también los archivos del servidor; al reinstalar se recupera la versión anterior."
  else
    rm -rf "$CARPETA/servidor" "$CARPETA/wwwroot" "$CARPETA/migraciones" "$CARPETA/previa" "$CARPETA/comando.sh" "$CARPETA/respaldo.sh" "${CARPETA:?}/lib" "$CARPETA/VERSION" "$CARPETA/HUELLA"
  fi
  echo "Servicios quitados. Se conservan los datos, los respaldos, los secretos y la autoridad local en $CARPETA."
  echo "Para volver a instalar, corra instalar.sh con la misma carpeta."
fi
