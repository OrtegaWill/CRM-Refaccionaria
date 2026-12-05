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

for u in "$SERVICIO-respaldo.timer" "$SERVICIO-respaldo.service" "$SERVICIO.service" "$SERVICIO-mysql.service"; do
  systemctl disable --now "$u" 2> /dev/null || true
  rm -f "/etc/systemd/system/$u"
done
systemctl daemon-reload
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
echo "El puerto del cortafuegos que abrió el instalador no se cierra solo: ciérrelo con ufw delete allow <puerto>/tcp o firewall-cmd --remove-port."
