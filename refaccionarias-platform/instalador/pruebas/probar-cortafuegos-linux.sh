#!/usr/bin/env bash
# IT-496: desinstalar.sh cierra solo el puerto que abrió instalar.sh. Corre abrir_puerto (extraída de instalar.sh) y desinstalar.sh completo con ufw,
# firewall-cmd, ss, systemctl, userdel e id simulados en PATH: no toca el cortafuegos ni los servicios del equipo.
# Uso: probar-cortafuegos-linux.sh [carpeta con instalar.sh y desinstalar.sh]
set -euo pipefail
DIR="${1:-$(cd "$(dirname "$(readlink -f "$0")")/../linux" && pwd)}"
T="$(mktemp -d)"; trap 'rm -rf "$T"' EXIT
pasa() { echo "PASA   $*"; }
falla() { echo "FALLA  $*" >&2; cat "$T/salida.txt" >&2 2> /dev/null || true; exit 1; }
SERVICIO="prueba-it496-$$"
mkdir -p "$T/bin"
printf '#!/bin/sh\nexit 0\n' > "$T/bin/systemctl"; printf '#!/bin/sh\nexit 0\n' > "$T/bin/userdel"; printf '#!/bin/sh\necho 0\n' > "$T/bin/id"
printf '#!/bin/sh\ncat "$SIM/escuchando" 2>/dev/null || true\n' > "$T/bin/ss"
# ufw simulado: las reglas viven en $SIM/ufw con el formato de "ufw show added".
cat > "$T/bin/ufw" <<'SIM_UFW'
#!/usr/bin/env bash
[ -f "$SIM/ufw" ] || exit 1
case "$1" in
  status) echo "Status: active";;
  show) cat "$SIM/ufw";;
  allow) sed -i "\#^ufw allow $2\\( \\|\$\\)#d" "$SIM/ufw"; echo "ufw allow $2 comment '$4'" >> "$SIM/ufw";;
  delete) sed -i "\#^ufw allow $3\\( \\|\$\\)#d" "$SIM/ufw";;
esac
SIM_UFW
# firewalld simulado: un puerto por línea en $SIM/firewalld.
cat > "$T/bin/firewall-cmd" <<'SIM_FW'
#!/usr/bin/env bash
[ -f "$SIM/firewalld" ] || exit 1
permanente=0
for a in "$@"; do
  case "$a" in
    --permanent) permanente=1;;
    --state|--reload|--zone=*) ;;
    --get-default-zone) echo public;;
    --query-port=*) grep -qxF "${a#*=}" "$SIM/firewalld"; exit;;
    --add-port=*) grep -qxF "${a#*=}" "$SIM/firewalld" || echo "${a#*=}" >> "$SIM/firewalld";;
    --remove-port=*) [ "$permanente" = 0 ] || sed -i "\|^${a#*=}\$|d" "$SIM/firewalld";;
  esac
done
SIM_FW
chmod 755 "$T"/bin/*
export PATH="$T/bin:$PATH"
[ "$(command -v ufw)" = "$T/bin/ufw" ] && [ "$(command -v firewall-cmd)" = "$T/bin/firewall-cmd" ] || falla "los simulados no quedaron primero en PATH"

FUNCIONES="$(sed -n '/^anotar_puerto() {/,/^}$/p;/^abrir_puerto() {/,/^}$/p' "$DIR/instalar.sh")"
nuevo() {  # gestor: equipo simulado limpio
  export SIM="$T/caso" PLATAFORMA_DIR_UNIDADES="$T/caso/unidades"
  rm -rf "$SIM"; mkdir -p "$SIM/unidades" "$SIM/plataforma/configuracion"; : > "$SIM/$1"; : > "$SIM/plataforma/configuracion/parametros-instalacion.env"
}
instalar() {  # puerto
  PUERTO="$1" SERVICIO="$SERVICIO" CONF="$SIM/plataforma/configuracion" bash -c "set -euo pipefail; info() { echo \"\$*\"; }; $FUNCIONES
abrir_puerto" > "$T/salida.txt" 2>&1 || falla "abrir_puerto terminó con error"
}
desinstalar() { bash "$DIR/desinstalar.sh" --carpeta "$SIM/plataforma" --nombre-servicio "$SERVICIO" "$@" > "$T/salida.txt" 2>&1 || falla "desinstalar.sh terminó con error"; }
abierto() { grep -qE "(^| )$2/tcp( |\$)" "$SIM/$1"; }
avisa() { grep -q '^AVISO: no se pudo confirmar' "$T/salida.txt"; }

for g in ufw firewalld; do
  nuevo $g; instalar 8443; abierto $g 8443 || falla "$g: no abrió el puerto"
  instalar 8443; desinstalar
  ! abierto $g 8443 || falla "$g: no cerró lo propio"
  ! avisa || falla "$g: avisó aunque cerró"
  pasa "$g: cierra el puerto que abrió la instalación"

  nuevo $g; instalar 8443; desinstalar --borrar-todo --confirmo-borrar-todo
  ! abierto $g 8443 && [ ! -e "$SIM/plataforma" ] || falla "$g: --borrar-todo no cerró el puerto"
  pasa "$g: con --borrar-todo también lo cierra"

  nuevo $g
  if [ $g = ufw ]; then echo "ufw allow 8443/tcp" > "$SIM/ufw"; else echo "8443/tcp" > "$SIM/firewalld"; fi
  cp "$SIM/$g" "$SIM/antes"; instalar 8443; desinstalar
  cmp -s "$SIM/$g" "$SIM/antes" || falla "$g: cambió un puerto que ya estaba abierto"
  avisa || falla "$g: no avisó"
  pasa "$g: no toca lo que ya estaba abierto antes"

  nuevo $g; instalar 8443; rm "$SIM/plataforma/configuracion/cortafuegos.abierto"; desinstalar
  abierto $g 8443 && avisa || falla "$g: sin registro debía dejarlo y avisar"
  pasa "$g: sin el dato no toca nada y avisa"

  nuevo $g; instalar 8443; sed -i "s/$SERVICIO/otro-servicio/" "$SIM/plataforma/configuracion/cortafuegos.abierto"; desinstalar
  abierto $g 8443 && avisa || falla "$g: cerró lo anotado para otro servicio"
  pasa "$g: no cierra lo anotado para otro servicio"

  nuevo $g; instalar 8443
  echo "ASPNETCORE_URLS=https://*:8443" > "$SIM/otra.env"; echo "EnvironmentFile=$SIM/otra.env" > "$SIM/unidades/otra.service"
  desinstalar; abierto $g 8443 || falla "$g: cerró el puerto de otra instalación"
  pasa "$g: no cierra el puerto de otra instalación (aunque esté detenida)"

  nuevo $g; instalar 8443; echo "LISTEN 0 128 *:8443 *:*" > "$SIM/escuchando"; desinstalar
  abierto $g 8443 || falla "$g: cerró un puerto en el que otro programa escucha"
  pasa "$g: no cierra un puerto en uso"

  # Cambio de puerto al reinstalar: se cierran los dos, y uno de otra instalación en otro puerto no estorba.
  nuevo $g; instalar 8443; instalar 9443
  echo "ASPNETCORE_URLS=https://*:443" > "$SIM/otra.env"; echo "EnvironmentFile=$SIM/otra.env" > "$SIM/unidades/otra.service"
  desinstalar; ! abierto $g 8443 && ! abierto $g 9443 || falla "$g: tras cambiar de puerto no cerró los dos"
  pasa "$g: tras cambiar de puerto cierra los dos"
done

nuevo ufw; instalar 8443; echo "ufw allow 8443/tcp comment 'otro-servicio'" > "$SIM/ufw"; desinstalar
abierto ufw 8443 && avisa || falla "ufw: cerró una regla que ahora es de otro servicio"
pasa "ufw: no cierra una regla que ya lleva el nombre de otro servicio"
