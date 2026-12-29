#!/usr/bin/env bash
# IT-1279: una instalación inicial que falla a medias (p. ej. el tiempo de un disco lento) deja la base recreada y vacía, y el reintento termina bien;
# una base con datos NUNCA se borra. Crea bases con nombre propio (it1279_…) y al terminar borra solo esas. Úselo solo contra un MySQL de prueba.
# Entorno: PRUEBA_MYSQL_ANFITRION, PRUEBA_MYSQL_PUERTO, PRUEBA_MYSQL_ADMIN_USUARIO y PLATAFORMA_MYSQL_ADMIN_CONTRASENA.
set -euo pipefail
INSTALADOR="$(cd "$(dirname "$(readlink -f "$0")")/.." && pwd)"
LIB="$INSTALADOR/linux/lib/comun.sh"; [ -f "$LIB" ] || { echo "FALLA  no está $LIB" >&2; exit 1; }
# shellcheck source=../linux/lib/comun.sh
. "$LIB"
ANF="${PRUEBA_MYSQL_ANFITRION:-127.0.0.1}"; PTO="${PRUEBA_MYSQL_PUERTO:-3306}"
MY="$(command -v mysql)"
SUF="$(openssl rand -hex 4)"; B="it1279_$SUF"; OTRA="it1279o_$SUF"
T="$(mktemp -d)"; chmod 700 "$T"
( umask 077; printf '[client]\nhost=%s\nport=%s\nuser=%s\npassword=%s\n' "$ANF" "$PTO" "$PRUEBA_MYSQL_ADMIN_USUARIO" "$PLATAFORMA_MYSQL_ADMIN_CONTRASENA" > "$T/admin.cnf" )
pasa() { echo "PASA   $*"; }
falla() { echo "FALLA  $*" >&2; exit 1; }
admin() { "$MY" --defaults-extra-file="$T/admin.cnf" -N "$@"; }
limpiar() { set +e; admin -e "DROP DATABASE IF EXISTS \`$B\`; DROP DATABASE IF EXISTS \`$OTRA\`;" > /dev/null 2>&1; rm -rf "$T"; }
trap limpiar EXIT
MARCA="$T/instalacion-incompleta"
crear() { admin -e "DROP DATABASE IF EXISTS \`$B\`; CREATE DATABASE \`$B\` CHARACTER SET utf8mb4 COLLATE utf8mb4_0900_ai_ci;"; }
tablas() { admin -e "SELECT COUNT(*) FROM information_schema.tables WHERE table_schema='$B'"; }
# Un «migrar» que crea una tabla y falla (el DDL queda: es el defecto medido) y otro que termina bien.
migrar_falla() { admin "$B" -e "CREATE TABLE a (id INT PRIMARY KEY)"; return 7; }
migrar_bien() { admin "$B" -e "CREATE TABLE a (id INT PRIMARY KEY)"; }
correr() { local rc=0; migrar_primera_instalacion "$MARCA" "$T/admin.cnf" "$MY" "$B" "$@" > "$T/salida.txt" 2>&1 || rc=$?; echo "$rc"; }

# AC-2: base CON datos, sin marca: el fallo no borra nada ni deja marca.
crear; admin "$B" -e "CREATE TABLE datos (id INT PRIMARY KEY, v VARCHAR(20)); INSERT INTO datos VALUES (1,'uno'),(2,'dos'),(3,'tres')"
ANTES="$(admin "$B" -e "SELECT COUNT(*) FROM datos"; admin -e "CHECKSUM TABLE \`$B\`.datos")"
rm -f "$MARCA"
[ "$(correr migrar_falla)" = 7 ] || falla "IT-1279 AC-2: debía devolver el código del comando (7)"
DESPUES="$(admin "$B" -e "SELECT COUNT(*) FROM datos"; admin -e "CHECKSUM TABLE \`$B\`.datos")"
[ "$ANTES" = "$DESPUES" ] || falla "IT-1279 AC-2: una base con datos cambió tras un fallo"
[ ! -e "$MARCA" ] || falla "IT-1279 AC-2: una base con datos recibió la marca"
[ "$(tablas)" = 2 ] || falla "IT-1279 AC-2: sobraron o faltaron tablas en la base con datos (esperadas: datos y a)"
pasa "IT-1279 AC-2: una base con datos no se borra ni se marca cuando falla la migración"

# AC-1: base VACÍA: falla a medias → queda recreada y vacía, con marca; el reintento termina bien y quita la marca.
crear; rm -f "$MARCA"
[ "$(correr migrar_falla)" = 7 ] || falla "IT-1279 AC-1: debía devolver el código del comando (7)"
[ "$(tablas)" = 0 ] || falla "IT-1279 AC-1: tras el fallo la base debía quedar recreada y vacía"
[ -f "$MARCA" ] || falla "IT-1279 AC-1: la marca debía seguir puesta tras el fallo"
[ "$(correr migrar_bien)" = 0 ] || { cat "$T/salida.txt" >&2; falla "IT-1279 AC-1: el reintento debía terminar bien sin intervención manual"; }
[ "$(tablas)" = 1 ] || falla "IT-1279 AC-1: tras el reintento debía existir la tabla"
[ ! -e "$MARCA" ] || falla "IT-1279 AC-1: la marca debía quitarse al terminar bien"
pasa "IT-1279 AC-1: falla a medias, la base queda vacía y el reintento termina bien; la marca se quita al final"

# Corrida cortada (señal, apagón): la marca está y la base quedó a medias; el reintento la recrea ANTES de migrar.
crear; admin "$B" -e "CREATE TABLE a (id INT PRIMARY KEY)"; marca_incompleta_poner "$MARCA" "$B"
[ "$(correr migrar_bien)" = 0 ] || { cat "$T/salida.txt" >&2; falla "IT-1279: con la marca y la base a medias el reintento debía recrearla y terminar bien"; }
[ ! -e "$MARCA" ] || falla "IT-1279: la marca debía quitarse al terminar bien"
pasa "IT-1279: una corrida cortada se repite sin borrar nada a mano"

# La marca de OTRA base no da permiso de borrar esta, y una base cargada de un respaldo (BASE_CARGADA=1) no se borra aunque haya marca vieja.
crear; admin "$B" -e "CREATE TABLE datos (id INT PRIMARY KEY); INSERT INTO datos VALUES (1)"; marca_incompleta_poner "$MARCA" "$OTRA"
[ "$(correr migrar_falla)" = 7 ] || falla "IT-1279: debía devolver 7"
[ "$(admin "$B" -e "SELECT COUNT(*) FROM datos")" = 1 ] || falla "IT-1279: la marca de otra base permitió borrar esta"
crear; admin "$B" -e "CREATE TABLE datos (id INT PRIMARY KEY); INSERT INTO datos VALUES (1)"; marca_incompleta_poner "$MARCA" "$B"
rc=0; BASE_CARGADA=1 migrar_primera_instalacion "$MARCA" "$T/admin.cnf" "$MY" "$B" migrar_falla > /dev/null 2>&1 || rc=$?
[ "$rc" = 7 ] && [ "$(admin "$B" -e "SELECT COUNT(*) FROM datos")" = 1 ] && [ ! -e "$MARCA" ] || falla "IT-1279: una base cargada de un respaldo se borró o conservó la marca"
pasa "IT-1279: ni la marca de otra base ni una base cargada de un respaldo permiten borrar"
