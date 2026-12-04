#!/usr/bin/env bash
# IT-093: sobre un MySQL que ya existe. A una cuenta existente no se le cambia la contraseña, y una señal del sistema limpia igual que un error.
# Crea una base y cuentas con nombre propio (it093_…) y al terminar borra solo esas. Úselo solo contra un MySQL de prueba.
# Entorno: PRUEBA_MYSQL_ANFITRION, PRUEBA_MYSQL_PUERTO, PRUEBA_MYSQL_ADMIN_USUARIO, PLATAFORMA_MYSQL_ADMIN_CONTRASENA y, si el MySQL ve al
# cliente desde otra dirección, PRUEBA_MYSQL_HOST_USUARIO.
set -euo pipefail
INSTALADOR="$(cd "$(dirname "$(readlink -f "$0")")/.." && pwd)"
LIB="$INSTALADOR/linux/lib/comun.sh"; [ -f "$LIB" ] || { echo "FALLA  no está $LIB" >&2; exit 1; }
# shellcheck source=../linux/lib/comun.sh
. "$LIB"
ANF="${PRUEBA_MYSQL_ANFITRION:-127.0.0.1}"; PTO="${PRUEBA_MYSQL_PUERTO:-3306}"; HOSTS="${PRUEBA_MYSQL_HOST_USUARIO:-localhost 127.0.0.1}"
MY="$(command -v mysql)"
SUF="$(openssl rand -hex 4)"; B="it093_$SUF"; UA="it093a_$SUF"; UM="it093m_$SUF"
T="$(mktemp -d)"; chmod 700 "$T"
cnf() { ( umask 077; printf '[client]\nhost=%s\nport=%s\nuser=%s\npassword=%s\n' "$ANF" "$PTO" "$2" "$3" > "$1" ); }
pasa() { echo "PASA   $*"; }
falla() { echo "FALLA  $*" >&2; exit 1; }
admin() { "$MY" --defaults-extra-file="$T/admin.cnf" -N "$@"; }
limpiar() {
  set +e
  local h sql="DROP DATABASE IF EXISTS \`$B\`;"
  for h in $HOSTS; do sql="$sql DROP USER IF EXISTS '$UA'@'$h', '$UM'@'$h';"; done
  admin -e "$sql" > /dev/null 2>&1
  rm -rf "$T"
}
trap limpiar EXIT
cnf "$T/admin.cnf" "$PRUEBA_MYSQL_ADMIN_USUARIO" "$PLATAFORMA_MYSQL_ADMIN_CONTRASENA"
CLAVE_OTRA="$(aleatorio 24)"; CLAVE_PROPIA="$(aleatorio 24)"
cnf "$T/otra-app.cnf" "$UA" "$CLAVE_OTRA"; cnf "$T/app.cnf" "$UA" "$CLAVE_PROPIA"; cnf "$T/mig.cnf" "$UM" "$CLAVE_PROPIA"
utilizable() { local rc=0; cuenta_utilizable "$T/admin.cnf" "$MY" "$1" "$2" "$HOSTS" || rc=$?; echo "$rc"; }

[ "$(utilizable "$UA" "$T/app.cnf")" = 0 ] || falla "IT-093: una cuenta que no existe debía poder crearse"
for h in $HOSTS; do admin -e "CREATE USER '$UA'@'$h' IDENTIFIED BY '$CLAVE_OTRA'"; done
[ "$(utilizable "$UA" "$T/app.cnf")" = 1 ] || falla "IT-093: una cuenta existente con otra contraseña debía rechazarse"
[ "$(utilizable "$UA" "$T/otra-app.cnf")" = 0 ] || falla "IT-093: una cuenta existente con nuestra contraseña debía aceptarse"
cnf "$T/sin-permiso.cnf" "$PRUEBA_MYSQL_ADMIN_USUARIO" "$(aleatorio 24)"
rc=0; cuenta_utilizable "$T/sin-permiso.cnf" "$MY" "$UA" "$T/app.cnf" "$HOSTS" || rc=$?
[ "$rc" = 2 ] || falla "IT-093: si no se puede comprobar, no se sigue"
pasa "IT-093: se distingue la cuenta nueva, la propia, la ajena y la que no se pudo comprobar"

# La negativa de instalar.sh: se corre su función preparar_base, tomada tal cual del guion, sin instalar nada. La cuenta de operar ya existe con otra
# contraseña; la de migrar y la base no existen todavía.
FUNCION="$(sed -n '/^preparar_base() {$/,/^}$/p' "$INSTALADOR/linux/instalar.sh")"
[ -n "$FUNCION" ] || falla "IT-093: no se encontró preparar_base en instalar.sh"
mkdir -p "$T/negativa"
rc=0
LIB="$LIB" FUNCION="$FUNCION" CLIENTE_MYSQL="$MY" BASE="$B" SEC="$T/negativa" TMP_MYSQL="$T/negativa" MY_ADMIN="$T/negativa/admin.cnf" \
  MY_APP="$T/app.cnf" MY_MIG="$T/mig.cnf" APP_USUARIO="$UA" MIG_USUARIO="$UM" APP_CLAVE="$CLAVE_PROPIA" MIG_CLAVE="$CLAVE_PROPIA" \
  MYSQL_MODO=existente MYSQL_ANF="$ANF" MYSQL_PUERTO="$PTO" MYSQL_ADMIN_USU="$PRUEBA_MYSQL_ADMIN_USUARIO" MYSQL_HOST_USU="$HOSTS" \
  bash -c 'set -euo pipefail; . "$LIB"; eval "$FUNCION"
    mysql_mig() { "$CLIENTE_MYSQL" --defaults-extra-file="$MY_MIG" "$@"; }; mysql_admin() { "$CLIENTE_MYSQL" --defaults-extra-file="$MY_ADMIN" "$@"; }
    preparar_base' > "$T/negativa/salida.txt" 2>&1 || rc=$?
[ "$rc" -ne 0 ] || falla "IT-093: instalar.sh siguió adelante con una cuenta existente de otra contraseña"
grep -q "IT-093: la cuenta '$UA' ya existe" "$T/negativa/salida.txt" || { cat "$T/negativa/salida.txt" >&2; falla "IT-093: la negativa no dice qué cuenta ni por qué"; }
[ "$(admin -e "SELECT COUNT(*) FROM information_schema.schemata WHERE schema_name='$B'")" = 0 ] || falla "IT-093: tras la negativa se creó la base"
[ "$(admin -e "SELECT COUNT(*) FROM mysql.user WHERE User='$UM'")" = 0 ] || falla "IT-093: tras la negativa se creó la cuenta de migrar"
"$MY" --defaults-extra-file="$T/otra-app.cnf" -e 'SELECT 1' > /dev/null 2>&1 || falla "IT-093: la negativa cambió la contraseña de la cuenta existente"
pasa "IT-093: instalar.sh se niega ante una cuenta ajena y no crea la base ni cuentas"

sql_cuentas "$B" "$HOSTS" "$UA" "$CLAVE_PROPIA" "$UM" "$CLAVE_PROPIA" | admin
"$MY" --defaults-extra-file="$T/otra-app.cnf" -e 'SELECT 1' > /dev/null 2>&1 || falla "IT-093: cambió la contraseña de una cuenta que ya existía"
! "$MY" --defaults-extra-file="$T/app.cnf" -e 'SELECT 1' > /dev/null 2>&1 || falla "IT-093: la cuenta existente aceptó la contraseña nueva"
"$MY" --defaults-extra-file="$T/mig.cnf" "$B" -e 'SELECT 1' > /dev/null 2>&1 || falla "IT-093: la cuenta nueva no quedó creada"
pasa "IT-093: crear la base y las cuentas no cambia la contraseña de la que ya existía"

# Señales: un proceso con las mismas trampas que instalar.sh, con una restauración a medias, recibe la señal.
cat "$T/admin.cnf" > "$T/mig-senal.cnf"
for senal in TERM HUP INT; do
  admin -e "CREATE TABLE \`$B\`.a_medias (id INT)"
  mkdir -p "$T/tmp-$senal"; cp "$T/mig-senal.cnf" "$T/tmp-$senal/migracion.cnf"; chmod 600 "$T/tmp-$senal/migracion.cnf"
  rm -f "$T/listo"
  # "set -m" da al proceso su propio grupo: así INT no llega ignorada y la señal alcanza también a la orden en curso, como Ctrl+C.
  set -m
  LIB="$LIB" TMP_MYSQL="$T/tmp-$senal" MY_MIG="$T/tmp-$senal/migracion.cnf" CLIENTE_MYSQL="$MY" BASE="$B" LISTO="$T/listo" \
    bash -c 'set -euo pipefail; . "$LIB"; BASE_CARGADA=1; atrapar_senales; trap salida_del_instalador EXIT; : > "$LISTO"; sleep 20' &
  pid=$!
  set +m
  for i in $(seq 1 100); do [ -e "$T/listo" ] && break; sleep 0.1; done
  kill -s "$senal" -- "-$pid"
  rc=0; wait "$pid" || rc=$?
  [ "$rc" -ne 0 ] || falla "IT-093: tras $senal el guion terminó como si todo hubiera salido bien"
  [ ! -d "$T/tmp-$senal" ] || falla "IT-093: tras $senal quedaron los temporales con credenciales"
  base_vacia "$T/admin.cnf" "$MY" "$B" || falla "IT-093: tras $senal la base cargada a medias no quedó vacía"
  pasa "IT-093: ante $senal se borran los temporales y se vacía la base cargada a medias (código $rc)"
done
# La señal llega solo al padre (como un "kill" a restaurar.sh) mientras el instalador, su hijo, tiene la base cargada. El padre usa la función
# "limpiar" de restaurar.sh tal cual, con CREADO=0 para que no desinstale nada. Con INT se prueba además la señal a todo el grupo (Ctrl+C).
LIMPIAR="$(sed -n '/^limpiar() {$/,/^}$/p' "$INSTALADOR/linux/restaurar.sh")"
[ -n "$LIMPIAR" ] || falla "IT-093: no se encontró limpiar en restaurar.sh"
HIJO_GUION='set -euo pipefail; . "$LIB"; BASE_CARGADA=1; atrapar_senales; trap salida_del_instalador EXIT; : > "$LISTO"; sleep 4'
for caso in TERM:padre HUP:padre INT:padre INT:grupo; do
  senal="${caso%:*}"; destino="${caso#*:}"; n="$senal-$destino"
  admin -e "CREATE TABLE \`$B\`.a_medias (id INT)"
  mkdir -p "$T/tmp-$n" "$T/padre-$n"; cp "$T/mig-senal.cnf" "$T/tmp-$n/migracion.cnf"; chmod 600 "$T/tmp-$n/migracion.cnf"
  rm -f "$T/listo"
  set -m
  LIB="$LIB" TMP_MYSQL="$T/tmp-$n" MY_MIG="$T/tmp-$n/migracion.cnf" CLIENTE_MYSQL="$MY" BASE="$B" LISTO="$T/listo" TMP="$T/padre-$n" \
    LIMPIAR="$LIMPIAR" HIJO_GUION="$HIJO_GUION" \
    bash -c 'set -euo pipefail; . "$LIB"; eval "$LIMPIAR"; CREADO=0; EXITO=0; atrapar_senales; trap limpiar EXIT; correr_hijo bash -c "$HIJO_GUION"' &
  pid=$!
  set +m
  for i in $(seq 1 100); do [ -e "$T/listo" ] && break; sleep 0.1; done
  if [ "$destino" = grupo ]; then kill -s "$senal" -- "-$pid"; else kill -s "$senal" "$pid"; fi
  rc=0; wait "$pid" || rc=$?
  [ "$rc" -ne 0 ] || falla "IT-093: tras $senal al $destino la restauración terminó como si todo hubiera salido bien"
  base_vacia "$T/admin.cnf" "$MY" "$B" || falla "IT-093: tras $senal al $destino la base quedó cargada"
  [ ! -d "$T/tmp-$n" ] && [ ! -d "$T/padre-$n" ] || falla "IT-093: tras $senal al $destino quedaron temporales"
  pasa "IT-093: ante $senal al $destino el instalador termina, vacía la base y no quedan temporales (código $rc)"
done
grep -q '^correr_hijo "\$PAQUETE/instalar.sh" ' "$INSTALADOR/linux/restaurar.sh" || falla "IT-093: restaurar.sh no corre el instalador con correr_hijo"
for g in instalar restaurar respaldo; do
  grep -q '^atrapar_senales' "$INSTALADOR/linux/$g.sh" || falla "IT-093: $g.sh no atrapa las señales"
done
pasa "IT-093: instalar, restaurar y respaldo atrapan las señales"
