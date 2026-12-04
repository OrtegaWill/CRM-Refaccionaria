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
for g in instalar restaurar respaldo; do
  grep -q '^atrapar_senales' "$INSTALADOR/linux/$g.sh" || falla "IT-093: $g.sh no atrapa las señales"
done
pasa "IT-093: instalar, restaurar y respaldo atrapan las señales"
