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

sql_cuentas "$B" "$HOSTS" "$UA" "$CLAVE_PROPIA" "$UM" "$CLAVE_PROPIA" "$(base_en_permisos "$T/admin.cnf" "$MY" "$B")" | admin
"$MY" --defaults-extra-file="$T/otra-app.cnf" -e 'SELECT 1' > /dev/null 2>&1 || falla "IT-093: cambió la contraseña de una cuenta que ya existía"
! "$MY" --defaults-extra-file="$T/app.cnf" -e 'SELECT 1' > /dev/null 2>&1 || falla "IT-093: la cuenta existente aceptó la contraseña nueva"
"$MY" --defaults-extra-file="$T/mig.cnf" "$B" -e 'SELECT 1' > /dev/null 2>&1 || falla "IT-093: la cuenta nueva no quedó creada"
pasa "IT-093: crear la base y las cuentas no cambia la contraseña de la que ya existía"

# ---- IN-5: el guion bajo del nombre de la base va escapado en los permisos; como comodín alcanzaría a las bases parecidas.
N="in5_x_$SUF"; VECINA="${N//_/a}"; NA="in5a_$SUF"; NM="in5m_$SUF"
limpiar_in5() {
  local h sql="DROP DATABASE IF EXISTS \`$N\`; DROP DATABASE IF EXISTS \`$VECINA\`;"
  for h in $HOSTS; do sql="$sql DROP USER IF EXISTS '$NA'@'$h', '$NM'@'$h';"; done
  admin -e "$sql" > /dev/null 2>&1; limpiar
}
trap limpiar_in5 EXIT
printf '#!/bin/sh\necho 1\n' > "$T/parciales"; chmod 700 "$T/parciales"
[ "$(base_en_permisos x "$T/parciales" a_b_c)" = a_b_c ] || falla "IN-5: con partial_revokes=ON el nombre no se escapa"
printf '#!/bin/sh\necho 0\n' > "$T/parciales"
[ "$(base_en_permisos x "$T/parciales" a_b_c)" = 'a\_b\_c' ] || falla "IN-5: sin partial_revokes cada guion bajo se escapa"
printf '#!/bin/sh\nexit 1\n' > "$T/parciales"
! base_en_permisos x "$T/parciales" a_b > /dev/null || falla "IN-5: sin poder leer partial_revokes no se sigue"
[ "$(admin -e 'SELECT @@GLOBAL.partial_revokes')" = 0 ] || falla "IN-5: esta prueba necesita un MySQL con partial_revokes=OFF"
cnf "$T/na.cnf" "$NA" "$CLAVE_PROPIA"; cnf "$T/nm.cnf" "$NM" "$CLAVE_PROPIA"
como() { "$MY" "--defaults-extra-file=$T/$1.cnf" -N "${@:2}" > /dev/null 2>&1; }
sin_vecina() {  # cuenta mensaje
  ! como "$1" -e "CREATE TABLE \`$VECINA\`.intrusa_$1 (id INT)" || falla "IN-5, $2: la cuenta alcanzó una base parecida"
}
funcion() { sed -n "/^$1() {\$/,/^}\$/p" "$INSTALADOR/linux/instalar.sh"; }
preparar() {  # la función preparar_base de instalar.sh, sobre la base y las cuentas de esta sección
  mkdir -p "$T/in5"
  LIB="$LIB" FUNCION="$(funcion preparar_base)" CLIENTE_MYSQL="$MY" BASE="$N" SEC="$T/in5" TMP_MYSQL="$T/in5" MY_ADMIN="$T/in5/admin.cnf" \
    MY_APP="$T/na.cnf" MY_MIG="$T/nm.cnf" APP_USUARIO="$NA" MIG_USUARIO="$NM" APP_CLAVE="$CLAVE_PROPIA" MIG_CLAVE="$CLAVE_PROPIA" \
    MYSQL_MODO=existente MYSQL_ANF="$ANF" MYSQL_PUERTO="$PTO" MYSQL_ADMIN_USU="$PRUEBA_MYSQL_ADMIN_USUARIO" MYSQL_HOST_USU="$HOSTS" \
    bash -c 'set -euo pipefail; . "$LIB"; eval "$FUNCION"
      mysql_app() { "$CLIENTE_MYSQL" --defaults-extra-file="$MY_APP" "$@"; }; mysql_mig() { "$CLIENTE_MYSQL" --defaults-extra-file="$MY_MIG" "$@"; }
      mysql_admin() { "$CLIENTE_MYSQL" --defaults-extra-file="$MY_ADMIN" "$@"; }
      preparar_base' > "$T/in5/salida.txt" 2>&1 || { cat "$T/in5/salida.txt" >&2; falla "IN-5: preparar_base falló"; }
}
admin -e "CREATE DATABASE \`$VECINA\`"
preparar
como nm "$N" -e "CREATE TABLE t (id INT)" || falla "IN-5, instalación nueva: la cuenta de migrar no puede con su base"
sin_vecina nm "instalación nueva"
[ -z "$(permisos_sin_escapar "$T/na.cnf" "$MY" "$N")" ] || falla "IN-5, instalación nueva: la cuenta de operar no debía recibir nada"
pasa "IN-5: en una instalación nueva la cuenta de migrar solo alcanza su base"
# Instalación de una sola cuenta anterior: la de operar lo tiene todo sin escapar y la de migrar no existe todavía.
for h in $HOSTS; do admin -e "DROP USER '$NM'@'$h'; GRANT ALL PRIVILEGES ON \`$N\`.* TO '$NA'@'$h'"; done
como na -e "CREATE TABLE \`$VECINA\`.antes (id INT)" || falla "IN-5: el caso de partida no reproduce el permiso demasiado amplio"
preparar
como na "$N" -e "INSERT INTO t VALUES (1)" || falla "IN-5, una sola cuenta: la cuenta de operar se quedó sin sus privilegios"
sin_vecina na "una sola cuenta"; sin_vecina nm "una sola cuenta"
[ -z "$(permisos_sin_escapar "$T/na.cnf" "$MY" "$N")" ] || falla "IN-5, una sola cuenta: quedó el permiso sin escapar"
# Lo que hace después "migrar": la cuenta de migrar, que solo tiene el nombre escapado, limita a la de operar.
E="${N//_/\\_}"
for h in $HOSTS; do como nm -e "GRANT LOCK TABLES ON \`$E\`.* TO '$NA'@'$h'; REVOKE SELECT, INSERT, UPDATE, DELETE, CREATE ON \`$E\`.* FROM '$NA'@'$h'" || falla "IN-5: la cuenta de migrar no pudo limitar a la de operar"; done
! como na "$N" -e "INSERT INTO t VALUES (2)" || falla "IN-5: la cuenta de operar no quedó limitada"
# La restauración de una versión de una sola cuenta: devolver_cuenta_unica, tomada tal cual del guion.
LIB="$LIB" FUNCION="$(funcion devolver_cuenta_unica)" CLIENTE_MYSQL="$MY" BASE="$N" MY_MIG="$T/nm.cnf" APP_USUARIO="$NA" MYSQL_HOST_USU="$HOSTS" INSTALADO_VERSION=0 \
  bash -c 'set -euo pipefail; . "$LIB"; eval "$FUNCION"; mysql_mig() { "$CLIENTE_MYSQL" --defaults-extra-file="$MY_MIG" "$@"; }; devolver_cuenta_unica' \
  || falla "IN-5: devolver_cuenta_unica falló"
como na "$N" -e "INSERT INTO t VALUES (3)" || falla "IN-5, restauración: la cuenta de operar no recuperó sus privilegios"
sin_vecina na "restauración"
pasa "IN-5: una instalación de una sola cuenta pasa al nombre escapado sin perder privilegios, y la restauración los devuelve escapados"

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
# IT-628: la segunda señal llega ya dentro de la limpieza, antes de ignorar_senales (la carrera de Ctrl+C al grupo, que hace que terminar_hijo le mande
# TERM a un instalador que ya está saliendo por INT). Determinista: la trampa EXIT se manda TERM a sí misma y luego corre salida_del_instalador
# con el código de salida original ("set +e" para que "(exit r)" no termine ahí).
admin -e "CREATE TABLE \`$B\`.a_medias (id INT)"
mkdir -p "$T/tmp-segunda"; cp "$T/mig-senal.cnf" "$T/tmp-segunda/migracion.cnf"; chmod 600 "$T/tmp-segunda/migracion.cnf"
rc=0
LIB="$LIB" TMP_MYSQL="$T/tmp-segunda" MY_MIG="$T/tmp-segunda/migracion.cnf" CLIENTE_MYSQL="$MY" BASE="$B" \
  bash -c 'set -euo pipefail; . "$LIB"; BASE_CARGADA=1; atrapar_senales
    trap '"'"'r=$?; kill -s TERM $$; set +e; (exit "$r"); salida_del_instalador'"'"' EXIT; kill -s INT $$; sleep 5' || rc=$?
[ "$rc" -ne 0 ] || falla "IT-628: tras una segunda señal en la limpieza el guion terminó como si todo hubiera salido bien"
base_vacia "$T/admin.cnf" "$MY" "$B" || falla "IT-628: una segunda señal durante la limpieza cortó el vaciado y la base quedó cargada"
[ ! -d "$T/tmp-segunda" ] || falla "IT-628: una segunda señal durante la limpieza dejó los temporales con credenciales"
pasa "IT-628: una segunda señal durante la limpieza no la corta: la base se vacía y no quedan temporales (código $rc)"
grep -q '^correr_hijo "\$PAQUETE/instalar.sh" ' "$INSTALADOR/linux/restaurar.sh" || falla "IT-093: restaurar.sh no corre el instalador con correr_hijo"
for g in instalar restaurar respaldo; do
  grep -q '^atrapar_senales' "$INSTALADOR/linux/$g.sh" || falla "IT-093: $g.sh no atrapa las señales"
done
pasa "IT-093: instalar, restaurar y respaldo atrapan las señales"

# ---- SPEC-INS-001 §5.1 (D-23): qué tiene la base elegida en una instalación nueva. Con la estructura real de organización, empresa y sucursal.
MIGRACION="$INSTALADOR/../database/migrations/core/0001_organizacion_empresa_sucursal.sql"
[ -f "$MIGRACION" ] || falla "§5.1: no está $MIGRACION"
BD="d23_$SUF"; US="d23s_$SUF"
for h in $HOSTS; do admin -e "CREATE USER '$US'@'$h' IDENTIFIED BY '$CLAVE_OTRA'"; done
cnf "$T/limitada.cnf" "$US" "$CLAVE_OTRA"
limpiar_d23() { local h; admin -e "DROP DATABASE IF EXISTS \`$BD\`" > /dev/null 2>&1; for h in $HOSTS; do admin -e "DROP USER IF EXISTS '$US'@'$h'" > /dev/null 2>&1; done; limpiar_in5; }
trap limpiar_d23 EXIT
clase() { clasificar_base "${3:-$T/admin.cnf}" "$MY" "$BD" "${1:-S1}" "${2:-XAXX010101000}"; }
espera() { local real; real="$(clase "${@:3}")"; [ "$real" = "$1" ] || falla "SPEC-INS-001 §5.1, $2: se esperaba '$1' y salió '$real'"; }
nueva_base() { admin -e "DROP DATABASE IF EXISTS \`$BD\`; CREATE DATABASE \`$BD\`"; }
plataforma() { nueva_base; "$MY" --defaults-extra-file="$T/admin.cnf" "$BD" < "$MIGRACION"; admin "$BD" -e "CREATE TABLE core_migracion (orden INT PRIMARY KEY)"; }
sucursal() {  # organización código fiscal
  admin "$BD" -e "SET @o=UNHEX(REPLACE(UUID(),'-','')), @e=UNHEX(REPLACE(UUID(),'-','')), @s=UNHEX(REPLACE(UUID(),'-',''));
    INSERT INTO core_organizacion (id, nombre, creado_en) VALUES (@o, '$1', NOW(3));
    INSERT INTO core_empresa (id, organizacion_id, razon_social, identificador_fiscal, moneda, zona_horaria, precios_con_impuesto, creado_en) VALUES (@e, @o, 'Empresa de prueba', '$3', 'MXN', 'America/Mexico_City', 1, NOW(3));
    INSERT INTO core_sucursal (id, empresa_id, codigo, nombre, creado_en) VALUES (@s, @e, '$2', 'Sucursal de prueba', NOW(3));"
}
admin -e "DROP DATABASE IF EXISTS \`$BD\`"; espera vacia "base que no existe"
nueva_base; espera vacia "base vacía"
admin "$BD" -e "CREATE TABLE ajena (id INT)"; espera ajena "base con una tabla de otra aplicación"
nueva_base; admin "$BD" -e "CREATE VIEW solo_vista AS SELECT 1 AS uno"; espera ajena "base con solo una vista"
nueva_base; admin "$BD" -e "CREATE PROCEDURE solo_rutina() SELECT 1"; espera ajena "base con solo una rutina"
nueva_base; admin "$BD" -e "CREATE TABLE core_sucursal (id INT)"; espera ajena "base con una tabla core_sucursal pero sin historial de migraciones"
plataforma; espera sin_sucursal "estructura de la plataforma sin sucursales"
sucursal "Organizacion original" S1 XAXX010101000
espera misma_sucursal "mismo código e identificador fiscal"
espera misma_sucursal "mismo código en minúsculas" s1 xaxx010101000
espera otra_sucursal "otro código" S2
espera otra_sucursal "mismo código con otro identificador fiscal (D-P4)" S1 XEXX010101000
espera otra_sucursal "código con comillas" "S1' OR '1'='1"
[ "$(organizacion_de_la_sucursal "$T/admin.cnf" "$MY" "$BD" S1 XAXX010101000)" = "Organizacion original" ] || falla "§5.1: no se leyó la organización de la sucursal"
[ -z "$(organizacion_de_la_sucursal "$T/admin.cnf" "$MY" "$BD" S2 XAXX010101000)" ] || falla "§5.1: una sucursal ausente no tiene organización"
cnf "$T/mala.cnf" "$US" "$(aleatorio 24)"; espera indeterminada "contraseña equivocada (D-P3)" S1 XAXX010101000 "$T/mala.cnf"
espera indeterminada "cuenta sin privilegios (D-P3)" S1 XAXX010101000 "$T/limitada.cnf"
for h in $HOSTS; do admin -e "GRANT SELECT ON \`$BD\`.core_migracion TO '$US'@'$h'"; done
espera indeterminada "cuenta que solo ve una tabla (D-P3)" S1 XAXX010101000 "$T/limitada.cnf"
for h in $HOSTS; do admin -e "GRANT ALL PRIVILEGES ON \`$BD\`.* TO '$US'@'$h'"; done
espera misma_sucursal "cuenta con todo sobre la base (la de migrar)" S1 XAXX010101000 "$T/limitada.cnf"
pasa "SPEC-INS-001 §5.1: se distingue la base vacía, la de otra aplicación, la de otra sucursal, la de la misma y la que no se pudo comprobar"

# La decisión de instalar.sh: su función comprobar_base_elegida, tomada tal cual del guion.
DECIDE="$(sed -n '/^comprobar_base_elegida() {/,/^}$/p' "$INSTALADOR/linux/instalar.sh")"
[ -n "$DECIDE" ] || falla "§5.1: no se encontró comprobar_base_elegida en instalar.sh"
decide() {  # confirmo destino-conocido [código] [cnf]: deja la salida en $T/decide.txt y devuelve el código
  LIB="$LIB" DECIDE="$DECIDE" BASE="$BD" SUC_CODIGO="${3:-S1}" FISCAL=XAXX010101000 CONFIRMO_BASE="$1" DESTINO_CONOCIDO="$2" CNF="${4:-$T/admin.cnf}" MY="$MY" \
    bash -c 'set -euo pipefail; . "$LIB"; eval "$DECIDE"; comprobar_base_elegida "$CNF" "$MY"' > "$T/decide.txt" 2>&1
}
foto() { mysqldump --defaults-extra-file="$T/admin.cnf" --skip-dump-date --routines --triggers --events --no-tablespaces --set-gtid-purged=OFF "$BD"; admin -e "SELECT User, Host, authentication_string FROM mysql.user ORDER BY 1,2; SELECT * FROM mysql.db ORDER BY Db, User, Host"; }
niega() {  # texto argumentos-de-decide...
  foto > "$T/foto-antes.txt"
  ! decide "${@:2}" || falla "§5.1: debía negarse ($1)"
  grep -qF -- "$1" "$T/decide.txt" || { cat "$T/decide.txt" >&2; falla "§5.1: la negativa no dice «$1»"; }
  foto > "$T/foto-despues.txt"; cmp -s "$T/foto-antes.txt" "$T/foto-despues.txt" || falla "§5.1: la negativa cambió la base o las cuentas ($1)"
}
decide 0 0 S1 && falla "§5.1: la misma sucursal siguió sin confirmación"
niega "--confirmo-base-con-datos" 0 0
decide 1 0 || { cat "$T/decide.txt" >&2; falla "§5.1: la misma sucursal con confirmación debía seguir"; }
grep -q AVISO "$T/decide.txt" || falla "§5.1: con confirmación debía avisar"
niega "otra sucursal" 1 0 S2
niega "otra sucursal" 1 1 S2
niega "no se pudo comprobar" 1 0 S1 "$T/mala.cnf"
niega "no se pudo comprobar" 1 1 S1 "$T/mala.cnf"
plataforma; niega "otra sucursal" 1 0
decide 0 1 || falla "§5.1 (D-P5): el resto de una instalación de esta carpeta que falló a medias debía poder repetirse"
nueva_base; admin "$BD" -e "CREATE TABLE ajena (id INT)"; niega "otra aplicación" 1 0; niega "otra aplicación" 1 1
nueva_base; decide 0 0 || { cat "$T/decide.txt" >&2; falla "§5.1: una base vacía debía seguir"; }
pasa "SPEC-INS-001 §5.1: solo la base vacía sigue; la misma sucursal exige confirmación, que no salta las negativas; las negativas no cambian nada"

# D-P5: la configuración guardada de la carpeta solo vale para la misma base y la misma sucursal.
printf '%s\n' SUC_CODIGO=S1 FISCAL=XAXX010101000 MYSQL_MODO=existente MYSQL_ANF=127.0.0.1 MYSQL_PUERTO=3306 BASE=plataforma > "$T/parametros.env"
destino_guardado "$T/parametros.env" plataforma existente 127.0.0.1 3306 || falla "D-P5: no reconoció la misma base"
! destino_guardado "$T/parametros.env" otra existente 127.0.0.1 3306 || falla "D-P5: otra base pasó por la guardada"
! destino_guardado "$T/parametros.env" plataforma existente otro-anfitrion 3306 || falla "D-P5: otro anfitrión pasó por el guardado"
! destino_guardado "$T/no-existe.env" plataforma existente 127.0.0.1 3306 || falla "D-P5: sin configuración guardada es instalación nueva"
sucursal_guardada "$T/parametros.env" s1 XAXX010101000 || falla "D-P5: no reconoció la misma sucursal"
! sucursal_guardada "$T/parametros.env" S2 XAXX010101000 || falla "D-P5: otro código pasó por el guardado"
! sucursal_guardada "$T/parametros.env" S1 XEXX010101000 || falla "D-P5: otro identificador fiscal pasó por el guardado"
pasa "D-P5: la configuración guardada solo cuenta para la misma base y sucursal"

# D-P1: la comprobación va antes de crear nada: en un MySQL existente antes de crear la carpeta; en el propio, antes de preparar la base y sus cuentas.
linea() { { grep -n -- "$1" "$INSTALADOR/linux/instalar.sh" || true; } | head -1 | cut -d: -f1; }
antes() { local a b; a="$(linea "$1")"; b="$(linea "$2")"; [ -n "$a" ] && [ -n "$b" ] && [ "$a" -lt "$b" ] || falla "D-P1: en instalar.sh «$1» debe ir antes de «$2»"; }
antes 'comprobar_base_elegida "$TMP_CLASE/clase.cnf"' '^mkdir -p "$CARPETA"; chmod 755'
antes 'comprobar_base_elegida "$MY_ADMIN"' '^preparar_base$'
pasa "D-P1: instalar.sh comprueba la base antes de crear la carpeta, la base o las cuentas"

# ---- DEC-209, R5: al actualizar se conservan el puerto y las opciones de respaldo instalados; si no se pueden leer, se detiene y los pide.
conserva() {  # ARCHIVO [VARIABLE=valor...]: deja en $T/r5.txt PUERTO|DESTINO|HORA|DIAS (o la negativa) y devuelve el código. Lo no dado trae su valor de omisión.
  env LIB="$LIB" PUERTO=443 PUERTO_DADO=0 RESP_DESTINO= RESP_DESTINO_DADO=0 RESP_HORA=02:00 RESP_HORA_DADA=0 RESP_DIAS=14 RESP_DIAS_DADO=0 "${@:2}" \
    bash -c 'set -euo pipefail; . "$LIB"; conservar_opciones "$1"; printf "%s|%s|%s|%s\n" "$PUERTO" "$RESP_DESTINO" "$RESP_HORA" "$RESP_DIAS"' _ "$1" > "$T/r5.txt" 2>&1
}
conserva_igual() {  # esperado descripción argumentos-de-conserva...
  conserva "${@:3}" || { cat "$T/r5.txt" >&2; falla "R5 (DEC-209), $2: se detuvo"; }
  [ "$(cat "$T/r5.txt")" = "$1" ] || falla "R5 (DEC-209), $2: se esperaba '$1' y salió '$(cat "$T/r5.txt")'"
}
pide() {  # opciones-pedidas descripción argumentos-de-conserva...
  local o
  ! conserva "${@:3}" || falla "R5 (DEC-209), $2: siguió con '$(cat "$T/r5.txt")' en lugar de detenerse"
  grep -q 'R5' "$T/r5.txt" || { cat "$T/r5.txt" >&2; falla "R5 (DEC-209), $2: la negativa no dice su regla"; }
  for o in $1; do grep -qF -- " $o" "$T/r5.txt" || { cat "$T/r5.txt" >&2; falla "R5 (DEC-209), $2: no pide $o"; }; done
}
guardados() { printf '%s\n' BASE=plataforma "$@" > "$T/r5.env"; }
guardados PUERTO=8443 "RESP_DESTINO=/mnt/disco de respaldos" RESP_HORA=03:15 RESP_DIAS=30
conserva_igual "8443|/mnt/disco de respaldos|03:15|30" "todo omitido" "$T/r5.env"
conserva_igual "9443|/mnt/disco de respaldos|03:15|7" "lo dado manda sobre lo guardado" "$T/r5.env" PUERTO=9443 PUERTO_DADO=1 RESP_DIAS=7 RESP_DIAS_DADO=1
guardados PUERTO=8443 RESP_DESTINO= RESP_HORA=02:00 RESP_DIAS=14
conserva_igual "8443||02:00|14" "instalación sin respaldo programado" "$T/r5.env"
pide "--puerto --respaldo-destino --respaldo-hora --respaldo-dias" "sin configuración guardada" "$T/r5-no-existe.env"
conserva_igual "9443||02:00|14" "sin configuración guardada pero con puerto y destino vacío dados" "$T/r5-no-existe.env" PUERTO=9443 PUERTO_DADO=1 RESP_DESTINO_DADO=1
pide "--respaldo-hora --respaldo-dias" "sin configuración guardada y con destino dado" "$T/r5-no-existe.env" PUERTO_DADO=1 RESP_DESTINO=/mnt/x RESP_DESTINO_DADO=1
for malo in PUERTO=abc PUERTO=0 PUERTO=70000 PUERTO=; do
  guardados "$malo" RESP_DESTINO= RESP_HORA=02:00 RESP_DIAS=14
  pide "--puerto" "valor guardado '$malo'" "$T/r5.env"
  ! grep -qF -- "--respaldo-destino" "$T/r5.txt" || falla "R5: la negativa pide de más"
done
guardados PUERTO=8443 RESP_HORA=02:00 RESP_DIAS=14
pide "--respaldo-destino" "falta la clave del destino" "$T/r5.env"
guardados PUERTO=8443 RESP_DESTINO=relativo RESP_HORA=02:00 RESP_DIAS=14
pide "--respaldo-destino" "destino guardado que no es una ruta absoluta" "$T/r5.env"
guardados PUERTO=8443 RESP_DESTINO=/mnt/x RESP_HORA=25:00 RESP_DIAS=0
pide "--respaldo-hora --respaldo-dias" "hora y días guardados no válidos" "$T/r5.env"
a="$(linea '^  conservar_opciones "$PARAMETROS_GUARDADOS"')"; b="$(linea '^mkdir -p "$CARPETA"; chmod 755')"; c="$(linea 'UNA_CUENTA_MARCA="')"
[ -n "$a" ] && [ "$a" -lt "$b" ] && [ "$a" -lt "$c" ] || falla "R5: instalar.sh debe conservar las opciones antes de cambiar nada"
pasa "R5 (DEC-209): lo omitido se conserva de la instalación, lo dado manda y, si no se puede leer, se detiene y lo pide"

# ---- DEC-209, R6: se conservan los 3 últimos respaldos previos y nunca se borra el más reciente.
R="$T/r6"
previos() { rm -rf "$R"; mkdir -p "$R"; local n; for n in "$@"; do : > "$R/$n"; done; }
quedan() { ( cd "$R" && ls -1 | LC_ALL=C sort | tr '\n' ' ' ); }
OTROS="20200101-000000-7-antes-de-recuperar.sql.gz notas.txt plataforma-s-S1-20200101-000000.respaldo"
# shellcheck disable=SC2086
previos 20260101-000000-v1.sql.gz 20260102-000000-v2.sql.gz 20260103-000000-v3.sql.gz 20260104-000000-v4.sql.gz 20260105-000000-v5.sql.gz $OTROS
[ "$(conservar_previos "$R" "$R/20260105-000000-v5.sql.gz")" = 2 ] || falla "R6 (DEC-209): con 5 previos debía borrar 2"
[ "$(quedan)" = "20200101-000000-7-antes-de-recuperar.sql.gz 20260103-000000-v3.sql.gz 20260104-000000-v4.sql.gz 20260105-000000-v5.sql.gz notas.txt plataforma-s-S1-20200101-000000.respaldo " ] \
  || falla "R6 (DEC-209): deben quedar los 3 previos más recientes y no tocarse lo demás; quedan: $(quedan)"
# Reloj atrasado: el recién hecho tiene el nombre más viejo y no se borra.
previos 20260101-000000-v1.sql.gz 20260102-000000-v2.sql.gz 20260103-000000-v3.sql.gz 20250101-000000-v4.sql.gz
conservar_previos "$R" "$R/20250101-000000-v4.sql.gz" > /dev/null
[ "$(quedan)" = "20250101-000000-v4.sql.gz 20260102-000000-v2.sql.gz 20260103-000000-v3.sql.gz " ] || falla "R6 (DEC-209): con el reloj atrasado nunca se borra el recién hecho; quedan: $(quedan)"
previos 20260101-000000-v1.sql.gz 20260102-000000-v2.sql.gz 20260103-000000-v3.sql.gz
[ "$(conservar_previos "$R" "$R/20260103-000000-v3.sql.gz")" = 0 ] || falla "R6 (DEC-209): con 3 previos no se borra ninguno"
previos 20260101-000000-v1.sql.gz 20260102-000000-v2.sql.gz 20260103-000000-v3.sql.gz 20260104-000000-v4.sql.gz
! conservar_previos "$R" "$R/20260109-000000-v9.sql.gz" > /dev/null 2>&1 && [ "$(ls "$R" | wc -l)" = 4 ] || falla "R6 (DEC-209): si el recién hecho no está, no se borra nada"
a="$(linea 'conservar_previos "$RESP" "$RESPALDO"')"; b="$(linea 'rm -f "$UNA_CUENTA_MARCA" "$MARCA_ACTUALIZACION"')"
[ -n "$a" ] && [ "$a" -gt "$b" ] || falla "R6: instalar.sh debe depurar los respaldos previos solo cuando la actualización terminó bien"
pasa "R6 (DEC-209): quedan los 3 respaldos previos más recientes; el recién hecho nunca se borra"
