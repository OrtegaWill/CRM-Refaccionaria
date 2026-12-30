#!/usr/bin/env bash
# IT-1296: desinstalar.sh quita de hosts solo la línea que confiar-central escribió para ESTA carpeta. Corre una COPIA de desinstalar.sh con su hosts
# cambiado por un archivo temporal, y con id, systemctl, userdel y ss simulados en PATH: no toca el hosts ni los servicios del equipo.
# Uso: probar-desinstalar-hosts-linux.sh [carpeta con desinstalar.sh]
set -euo pipefail
DIR="${1:-$(cd "$(dirname "$(readlink -f "$0")")/../linux" && pwd)}"
T="$(mktemp -d /tmp/it1296.XXXXXX)"; trap 'rm -rf "$T"' EXIT
export LC_ALL=C.UTF-8   # como un equipo real: sin LC_ALL=C ni -a, grep descarta aquí las líneas ajenas que no son UTF-8
pasa() { echo "PASA   $*"; }
falla() { echo "FALLA  $*" >&2; cat "$T/salida.txt" >&2 2> /dev/null || true; od -c "$T/hosts" >&2 2> /dev/null || true; exit 1; }
[[ "$T" =~ ^/[A-Za-z0-9_./-]+$ ]] || falla "la carpeta temporal $T no sirve como --carpeta"
SERVICIO="prueba-it1296-$$"; C="$T/plataforma"
mkdir -p "$T/bin" "$T/unidades" "$T/sin-mktemp" "$T/disco-lleno" "$T/tmp"
export TMPDIR="$T/tmp"   # aquí quedan las copias que haga desinstalar
printf '#!/bin/sh\nexit 0\n' > "$T/bin/systemctl"; printf '#!/bin/sh\nexit 0\n' > "$T/bin/userdel"; printf '#!/bin/sh\necho 0\n' > "$T/bin/id"
printf '#!/bin/sh\nexit 0\n' > "$T/bin/ss"; printf '#!/bin/sh\nexit 1\n' > "$T/sin-mktemp/mktemp"
# cat de «disco lleno»: corta la escritura tras 5 bytes las primeras $FALLOS veces.
cat > "$T/disco-lleno/cat" <<SIM_CAT
#!/bin/sh
n=\$(wc -l < "$T/escrituras" 2> /dev/null || echo 0); echo x >> "$T/escrituras"
[ "\$n" -ge "\$FALLOS" ] && exec "$(command -v cat)" "\$@"
head -c 5 "\$1"; exit 1
SIM_CAT
chmod 755 "$T"/bin/* "$T/sin-mktemp/mktemp" "$T/disco-lleno/cat"
export PATH="$T/bin:$PATH" PLATAFORMA_DIR_UNIDADES="$T/unidades"
for c in systemctl userdel id ss; do [ "$(command -v $c)" = "$T/bin/$c" ] || falla "el simulado de $c no quedó primero en PATH"; done

# Antes de ejecutar nada: la copia solo puede conocer el hosts temporal.
[ "$(grep -cx 'HOSTS=/etc/hosts' "$DIR/desinstalar.sh" || true)" = 1 ] || falla "desinstalar.sh no tiene exactamente una línea HOSTS=/etc/hosts; no se ejecuta"
sed "s|^HOSTS=/etc/hosts\$|HOSTS=$T/hosts|" "$DIR/desinstalar.sh" > "$T/desinstalar.sh"
grep -v '^[[:space:]]*#' "$T/desinstalar.sh" > "$T/codigo"
! grep -q '/etc/hosts' "$T/codigo" || falla "la copia todavía nombra /etc/hosts; no se ejecuta"

nueva() {  # instalación mínima
  rm -rf "$C"; mkdir -p "$C/configuracion" "$C/pki"; : > "$C/configuracion/parametros-instalacion.env"; echo autoridad > "$C/pki/autoridad-central.crt"
}
marca() { printf '127.0.0.1 central.prueba.test # plataforma confiar-central %s\n' "$1"; }  # la línea como la escribe confiar-central.sh
desinstalar() {  # carpeta [opciones]
  local carpeta="$1"; shift
  bash "$T/desinstalar.sh" --carpeta "$carpeta" --nombre-servicio "$SERVICIO" "$@" > "$T/salida.txt" 2>&1 || falla "desinstalar.sh terminó con error"
}
igual() { cmp -s "$T/hosts" "$T/esperado" || falla "$1: hosts no quedó como se esperaba"; }
dice_que_quito() { grep -qF "Se quitó de $T/hosts la línea" "$T/salida.txt"; }
antes() { printf '127.0.0.1 localhost\n192.0.2.7 otro.prueba.test\n'; }
despues() { printf '192.0.2.8 ultimo.prueba.test\n'; }

nueva; { antes; marca "$C"; despues; } > "$T/hosts"; { antes; despues; } > "$T/esperado"
desinstalar "$C"; igual "1"
dice_que_quito || falla "1: no dijo que quitó la línea"
[ -f "$C/pki/autoridad-central.crt" ] || falla "1: sin borrado total la autoridad debía seguir en pki/"
[ -z "$(ls -A "$TMPDIR")" ] || falla "1: dejó temporales"
pasa "1: sin borrado total quita la línea propia, deja lo demás byte por byte y conserva la autoridad"

nueva; { antes; marca "$C"; despues; } > "$T/hosts"; { antes; despues; } > "$T/esperado"
desinstalar "$C" --borrar-todo --confirmo-borrar-todo; igual "2"
dice_que_quito && [ ! -e "$C" ] || falla "2: con borrado total debía quitar la línea y borrar la carpeta"
pasa "2: con borrado total también la quita y borra la carpeta"

nueva; { antes; marca "${C}2"; marca "$C"; marca "$C-pruebas"; despues; } > "$T/hosts"; { antes; marca "${C}2"; marca "$C-pruebas"; despues; } > "$T/esperado"
desinstalar "$C"; igual "3"
pasa "3: las líneas de ${C}2 y $C-pruebas quedan intactas"

# Sin salto final: si se reescribiera sin necesidad, cambiaría.
nueva; { antes; marca "${C}2"; printf '192.0.2.8 ultimo.prueba.test'; } > "$T/hosts"; cp "$T/hosts" "$T/esperado"
desinstalar "$C"; igual "4"
! dice_que_quito || falla "4: dijo que quitó algo"
pasa "4: si solo está la línea de otra carpeta, hosts no cambia y no se anuncia nada"

ajenas() { printf '192.0.2.9 vecino.prueba.test # Compa\xf1\xeda\n# nulo \0 fin\n'; }
nueva; { ajenas; marca "$C"; despues; } > "$T/hosts"; { ajenas; despues; } > "$T/esperado"
desinstalar "$C"; igual "5"
pasa "5: las líneas ajenas que no son UTF-8 o traen un NUL sobreviven idénticas"

nueva; marca "$C" > "$T/hosts"; : > "$T/esperado"
desinstalar "$C/"; igual "6"
dice_que_quito || falla "6: no dijo que quitó la línea"
pasa "6: --carpeta con / final quita la propia (también si era la única línea)"

nueva; { antes; marca "$C"; } > "$T/hosts"; cp "$T/hosts" "$T/esperado"
PATH="$T/sin-mktemp:$PATH" desinstalar "$C" --borrar-todo --confirmo-borrar-todo; igual "aviso"
grep -q "^AVISO: no se pudo quitar de $T/hosts" "$T/salida.txt" && [ ! -e "$C" ] || falla "aviso: debía avisar y terminar la desinstalación"
pasa "si hosts no se puede reescribir, avisa, lo deja como estaba y termina"

nueva; { antes; marca "$C"; printf '192.0.2.8 ultimo.prueba.test'; } > "$T/hosts"; { antes; printf '192.0.2.8 ultimo.prueba.test'; } > "$T/esperado"
desinstalar "$C"; igual "8 (última línea ajena)"
nueva; { antes; printf '%s' "$(marca "$C")"; } > "$T/hosts"; antes > "$T/esperado"
desinstalar "$C"; igual "8 (última línea propia)"
pasa "8: no agrega salto a una última línea ajena que no lo traía"

# Escritura cortada (disco lleno): hosts se repone desde la copia; si tampoco se puede, la copia íntegra queda y se dice dónde.
for FALLOS in 1 99; do
  export FALLOS
  nueva; { antes; marca "$C"; despues; } > "$T/hosts"; cp "$T/hosts" "$T/esperado"; rm -rf "$T/escrituras" "$TMPDIR"; mkdir "$TMPDIR"
  PATH="$T/disco-lleno:$PATH" desinstalar "$C" --borrar-todo --confirmo-borrar-todo
  copias=("$TMPDIR"/*)
  [ "${#copias[@]}" = 1 ] && cmp -s "${copias[0]}" "$T/esperado" || falla "9 ($FALLOS): debía quedar una copia íntegra de hosts"
  grep -qF "${copias[0]}" "$T/salida.txt" && ! dice_que_quito && [ ! -e "$C" ] || falla "9 ($FALLOS): debía decir dónde quedó la copia y terminar"
  if [ "$FALLOS" = 1 ]; then igual "9"; grep -qF "$T/hosts sigue como estaba" "$T/salida.txt" || falla "9: no dijo que hosts sigue como estaba"
  else grep -qF "$T/hosts puede haber quedado incompleto" "$T/salida.txt" || falla "9: no dijo que hosts puede estar incompleto"; fi
done
pasa "9: con la escritura cortada repone hosts o deja la copia íntegra y dice dónde"
