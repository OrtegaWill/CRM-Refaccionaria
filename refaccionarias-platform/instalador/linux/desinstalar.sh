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

for u in "$SERVICIO-respaldo.timer" "$SERVICIO-respaldo.service" "$SERVICIO-renovar-certificado.timer" "$SERVICIO-renovar-certificado.service" "$SERVICIO-certificado-publico.timer" "$SERVICIO-certificado-publico.service" "$SERVICIO-emisor.service" "$SERVICIO.service" "$SERVICIO-mysql.service"; do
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
  local registro="$CARPETA/configuracion/cortafuegos.abierto" gestor puerto servicio zona z reglas uso cerrados=0 pendientes=0
  if [ -f "$registro" ]; then
    while read -r gestor puerto servicio zona <&3; do
      [[ "$puerto" =~ ^[0-9]+$ ]] && [ "$servicio" = "$SERVICIO" ] || { pendientes=1; continue; }
      if [ "$gestor" = ufwdesde ]; then   # IT-1268: regla "ufw allow from <rango> to any port <puerto>"; el rango va en el campo de la zona
        reglas="$(ufw show added 2> /dev/null || true)"
        z="${zona%/32}"; z="${z%/128}"   # ufw muestra una IP sola sin /32 ni /128
        if [ -n "$zona" ] && grep -qxF "ufw allow from $z to any port $puerto proto tcp comment '$SERVICIO'" <<< "$reglas" \
           && ufw delete allow from "$zona" to any port "$puerto" proto tcp > /dev/null; then
          echo "ufw: $zona ya no puede llegar al puerto $puerto."; cerrados=1; sed -i "\#^ufwdesde $puerto $servicio $zona\$#d" "$registro"
        else pendientes=1; fi
        continue
      fi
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

# IT-1296: la línea de hosts que escribió confiar-central para ESTA carpeta termina en su marca (la de …2 es de otra instalación).
HOSTS=/etc/hosts
quitar_linea_hosts() {
  local carpeta="${CARPETA%/}" fin resto previo rc=0
  [[ "$carpeta" =~ ^/[A-Za-z0-9_./-]+$ ]] || return 0   # confiar-central no acepta otra cosa: no puede haber línea propia
  fin="$(printf '%s' "# plataforma confiar-central $carpeta" | sed 's/[.]/\\./g')\$"
  # hosts se lee byte por byte (LC_ALL=C y -a): sin eso, grep descarta las líneas ajenas que no son UTF-8 o traen un NUL.
  LC_ALL=C grep -aqE -- "$fin" "$HOSTS" 2> /dev/null || return 0
  resto="$(mktemp)" || return 1
  # Copia de antes de tocar hosts: si la escritura se corta (disco lleno), se repone desde ella.
  previo="$(mktemp)" && cp "$HOSTS" "$previo" || { rm -f "$resto" ${previo:+"$previo"}; return 1; }
  LC_ALL=C grep -avE -- "$fin" "$HOSTS" > "$resto" || rc=$?   # 1: no queda ninguna; 2: no se pudo leer
  # grep le pone salto a una última línea que no lo traía: si esa línea es ajena, se le quita.
  if [ "$rc" = 0 ] && [ -n "$(tail -c 1 "$previo")" ] && ! tail -n 1 "$previo" | LC_ALL=C grep -aqE -- "$fin"; then truncate -s -1 "$resto" || rc=2; fi
  if [ "$rc" -gt 1 ]; then rm -f "$resto" "$previo"; return 1; fi
  # Sin renombrar: en un contenedor /etc/hosts es un montaje.
  if cat "$resto" > "$HOSTS"; then
    rm -f "$resto" "$previo"
    echo "Se quitó de $HOSTS la línea que escribió confiar-central. Si reinstala y el nombre del central no resuelve, repita confiar-central con --ip-central."
    return 0
  fi
  rm -f "$resto"   # la copia de antes se conserva
  if cmp -s "$previo" "$HOSTS" || cat "$previo" > "$HOSTS"; then echo "AVISO: $HOSTS sigue como estaba; queda una copia en $previo."
  else echo "AVISO: $HOSTS puede haber quedado incompleto; cópiele encima la copia íntegra $previo."; fi
  return 1
}
quitar_linea_hosts || echo "AVISO: no se pudo quitar de $HOSTS la línea «# plataforma confiar-central ${CARPETA%/}»; bórrela a mano."

if [ "$BORRAR" = 1 ]; then
  rm -rf "$CARPETA"
  userdel "$SERVICIO" 2> /dev/null || true; userdel "$SERVICIO-emisor" 2> /dev/null || true; userdel "$SERVICIO-db" 2> /dev/null || true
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
