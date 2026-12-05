#!/usr/bin/env bash
# IT-300, hallazgos H1 a H3 del instalador. Corre las funciones y el guion de respaldo reales dentro de carpetas temporales, con MySQL, systemd y el
# servidor simulados: no instala nada ni toca el sistema. Necesita root (respaldo.sh lo exige) y /dev/shm en otro volumen que la carpeta temporal.
# Uso: probar-hallazgos-linux.sh [carpeta con instalar.sh, respaldo.sh y lib/]
set -euo pipefail
DIR="${1:-$(cd "$(dirname "$(readlink -f "$0")")/../linux" && pwd)}"
pasa() { echo "PASA   $*"; }
falla() { echo "FALLA  $*" >&2; [ -f "$T/salida.txt" ] && cat "$T/salida.txt" >&2; exit 1; }
[ "$(id -u)" -eq 0 ] || { echo "FALLA  use sudo." >&2; exit 1; }
T="$(mktemp -d)"; DESTINO="$(mktemp -d /dev/shm/h3.XXXXXX)"; trap 'rm -rf "$T" "$DESTINO"' EXIT
previos() { find "$1" -maxdepth 1 -type f -printf '%f\n' | grep -cE '^[0-9]{8}-[0-9]{6}-v.+\.sql\.gz$' || true; }

# ---------------------------------------------------------------- H1: corte total (apagón) a medio volcado
mkdir -p "$T/h1"
cat > "$T/h1/mysqldump" <<'FIN'
#!/usr/bin/env bash
head -c 200000 /dev/urandom; sleep 1
kill -KILL 0
FIN
chmod 755 "$T/h1/mysqldump"
rc=0; { setsid --wait bash -c '. "$1/lib/comun.sh"; volcar_base /dev/null "$2/mysqldump" plataforma "$2/20260101-000000-v1.sql.gz"' _ "$DIR" "$T/h1" > "$T/salida.txt" 2>&1 || rc=$?; } 2> /dev/null
[ "$rc" -ne 0 ] || falla "H1: el corte simulado no ocurrió"
[ "$(previos "$T/h1")" = 0 ] || falla "H1: un volcado cortado quedó con nombre de respaldo previo"
pasa "H1: un volcado cortado no queda con nombre de respaldo previo"
printf '#!/usr/bin/env bash\necho "-- Dump completed"\n' > "$T/h1/mysqldump"
: > "$T/h1/20251231-000000-v0.sql.gz.parcial"
bash -c 'set -euo pipefail; . "$1/lib/comun.sh"; volcar_base /dev/null "$2/mysqldump" plataforma "$2/20260102-000000-v1.sql.gz"; conservar_previos "$2" "$2/20260102-000000-v1.sql.gz" > /dev/null' _ "$DIR" "$T/h1" > "$T/salida.txt" 2>&1 || falla "H1: el volcado completo falló"
gunzip -c "$T/h1/20260102-000000-v1.sql.gz" | grep -q 'Dump completed' || falla "H1: el volcado completo no quedó con su nombre"
[ -z "$(find "$T/h1" -name '*.parcial')" ] || falla "H1: tras una actualización terminada quedaron parciales"
pasa "H1: el volcado completo toma su nombre y los parciales viejos se quitan"

# ---------------------------------------------------------------- H2: la versión restaurada no pasa la verificación
mkdir -p "$T/h2"
x="$(sed -n '/^volver_a_la_previa() {/,/^}$/p' "$DIR/instalar.sh")"; [ -n "$x" ] || falla "H2: no está volver_a_la_previa en instalar.sh"
rc=0
E="$T/h2" FUNCION="$x" bash -c '
  set -euo pipefail
  UNIDAD=prueba.service; CARPETA="$E"; INSTALADO_VERSION=1; RESPALDO="$E/previo.sql.gz"; MARCA_ACTUALIZACION="$E/actualizacion-en-curso"
  : > "$RESPALDO"; : > "$MARCA_ACTUALIZACION"
  die() { echo "ERROR: $*" >&2; exit 1; }
  restaurar_archivos() { :; }; restaurar_base() { :; }; restaurar_privilegios() { :; }
  arrancar_y_verificar() { : > "$E/activo"; : > "$E/habilitado"; return 1; }
  systemctl() { case "$1" in disable) rm -f "$E/habilitado";; stop) rm -f "$E/activo";; is-active) [ -e "$E/activo" ];; esac; }
  eval "$FUNCION"
  volver_a_la_previa "fin"' > "$T/salida.txt" 2>&1 || rc=$?
[ "$rc" -ne 0 ] || falla "H2: debía terminar con error"
[ ! -e "$T/h2/activo" ] || falla "H2: el servicio quedó en marcha con la marca puesta"
[ ! -e "$T/h2/habilitado" ] || falla "H2: el servicio quedó con arranque automático"
[ -e "$T/h2/actualizacion-en-curso" ] || falla "H2: la marca debía seguir"
grep -q 'H2: .*DETENIDO' "$T/salida.txt" || falla "H2: el mensaje no dice que el servicio quedó detenido"
pasa "H2: si la versión restaurada no responde, el servicio queda detenido, sin arranque automático y con la marca"

# ---------------------------------------------------------------- H3: respaldo diario con una actualización sin resolver
C="$T/h3"; mkdir -p "$C/lib" "$C/configuracion" "$C/secretos" "$C/pki" "$C/datos" "$C/registro" "$C/mysql/bin"
cp "$DIR/respaldo.sh" "$C/"; cp "$DIR/lib/comun.sh" "$DIR/lib/cifrado.sh" "$C/lib/"; chmod 755 "$C/respaldo.sh"
printf 'SERVICIO=prueba\nSUCURSAL=S1\nBASE=plataforma\nDESTINO=%s\nDIAS=1\nMYSQL_ANF=127.0.0.1\nMYSQL_PUERTO=3399\n' "$DESTINO" > "$C/configuracion/respaldo.conf"
openssl rand -hex 32 | tr -d '\n' > "$C/secretos/respaldo.clave"; openssl rand -hex 12 > "$C/secretos/mysql-migracion.clave"
echo 1 > "$C/VERSION"
printf '#!/usr/bin/env bash\nprintf "%%s\\n" "$*" >> "%s/llamadas.txt"\n' "$C" > "$C/comando.sh"
printf '#!/usr/bin/env bash\necho "-- Dump completed"\n' > "$C/mysql/bin/mysqldump"
chmod 755 "$C/comando.sh" "$C/mysql/bin/mysqldump"
suc="$(bash -c '. "$1/lib/comun.sh"; sucursal_para_archivo S1' _ "$DIR")"
for i in 01 02 03 04 05 06 07 08 09; do : > "$DESTINO/plataforma-prueba-$suc-202001$i-000000.respaldo"; done
antes="$(ls -A "$DESTINO")"
: > "$C/actualizacion-en-curso"
rc=0; timeout 60 "$C/respaldo.sh" > "$T/salida.txt" 2>&1 || rc=$?
[ "$rc" -ne 0 ] && [ "$rc" -ne 124 ] || falla "H3: con la marca el respaldo debía fallar (código $rc)"
[ "$(ls -A "$DESTINO")" = "$antes" ] || falla "H3: con la marca se escribió o se borró algún respaldo"
grep -q 'H3: ' "$T/salida.txt" && grep -q -- '--resultado fallido' "$C/llamadas.txt" || falla "H3: no se registró ni se informó como fallido"
pasa "H3: con una actualización sin resolver el respaldo falla, se informa y no escribe ni borra"
rm -f "$C/actualizacion-en-curso"
timeout 60 "$C/respaldo.sh" > "$T/salida.txt" 2>&1 || falla "H3: sin la marca el respaldo debía terminar bien"
pasa "H3: sin la marca el respaldo vuelve a funcionar"
