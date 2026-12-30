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
ID="$ANF:$PTO:$B"
correr() { local rc=0; migrar_primera_instalacion "$MARCA" "$ID" "$T/admin.cnf" "$MY" "$B" "$@" > "$T/salida.txt" 2>&1 || rc=$?; echo "$rc"; }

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

# Corrida cortada (señal, apagón): la marca es de una corrida anterior y la base quedó a medias: NO se borra (ante la duda, no); se aborta con mensaje claro.
crear; admin "$B" -e "CREATE TABLE a (id INT PRIMARY KEY)"; marca_incompleta_poner "$MARCA" "$ID"
[ "$(correr migrar_bien)" = 4 ] || { cat "$T/salida.txt" >&2; falla "IT-1279: marca vieja con la base a medias debía abortar con 4"; }
grep -q "No se borró nada" "$T/salida.txt" || falla "IT-1279: el aborto debía decir que no se borró nada"
[ "$(tablas)" = 1 ] || falla "IT-1279: la corrida cortada perdió o cambió tablas"
pasa "IT-1279: una corrida cortada aborta con mensaje y sin borrar nada"

# MARCA Y DATOS (hallazgo de la revisión Opus): falla la instalación (queda la marca y la base vacía), el operador carga un respaldo a mano y repite:
# NO se borra y sale con error.
crear; rm -f "$MARCA"
[ "$(correr migrar_falla)" = 7 ] || falla "IT-1279 marca y datos: debía devolver 7"
[ -f "$MARCA" ] && [ "$(tablas)" = 0 ] || falla "IT-1279 marca y datos: se esperaba marca y base vacía"
admin "$B" -e "CREATE TABLE ventas (id INT PRIMARY KEY, total INT); INSERT INTO ventas VALUES (1,100),(2,250)"
ANTES="$(admin "$B" -e "SELECT COUNT(*) FROM ventas"; admin -e "CHECKSUM TABLE \`$B\`.ventas")"
[ "$(correr migrar_bien)" = 4 ] || falla "IT-1279 marca y datos: debía abortar con 4"
DESPUES="$(admin "$B" -e "SELECT COUNT(*) FROM ventas"; admin -e "CHECKSUM TABLE \`$B\`.ventas")"
[ "$ANTES" = "$DESPUES" ] && [ "$(tablas)" = 1 ] || falla "IT-1279 marca y datos: se borró o cambió la base con datos"
pasa "IT-1279: con marca y datos cargados a mano NO se borra y sale con error"

# Misma base, OTRO anfitrión o puerto (--mysql existente hacia otro servidor): la marca no es de este destino y no da permiso de borrar.
crear; admin "$B" -e "CREATE TABLE datos (id INT PRIMARY KEY); INSERT INTO datos VALUES (1),(2)"
for otro in "otro-anfitrion:$PTO:$B" "$ANF:$((PTO + 1)):$B" "$ANF:$PTO:$OTRA"; do
  marca_incompleta_poner "$MARCA" "$otro"
  [ "$(correr migrar_falla)" = 7 ] || falla "IT-1279: con la marca de «$otro» debía devolver 7"
  [ "$(admin "$B" -e "SELECT COUNT(*) FROM datos")" = 2 ] || falla "IT-1279: la marca de otro destino («$otro») permitió borrar esta base"
done
pasa "IT-1279: la marca de otro anfitrión, puerto o base no permite borrar"

# Una base cargada de un respaldo (BASE_CARGADA=1) no se borra aunque haya marca vieja de este mismo destino.
crear; admin "$B" -e "CREATE TABLE datos (id INT PRIMARY KEY); INSERT INTO datos VALUES (1)"; marca_incompleta_poner "$MARCA" "$ID"
rc=0; BASE_CARGADA=1 migrar_primera_instalacion "$MARCA" "$ID" "$T/admin.cnf" "$MY" "$B" migrar_falla > /dev/null 2>&1 || rc=$?
[ "$rc" = 7 ] && [ "$(admin "$B" -e "SELECT COUNT(*) FROM datos")" = 1 ] && [ ! -e "$MARCA" ] || falla "IT-1279: una base cargada de un respaldo se borró o conservó la marca"
pasa "IT-1279: una base cargada de un respaldo no se borra"

# ---- IT-1304: se vuelve a comprobar justo ANTES del DROP. El gancho base_antes_de_borrar simula una carga ajena entre la falla y el borrado.
base_antes_de_borrar() { [ -z "${GANCHO:-}" ] || eval "$GANCHO"; }
migrar_siembra_y_falla() {  # lo que deja una instalación inicial que falla a medias de verdad: la tabla de control con su fila, una semilla y una tabla a medias
  admin "$B" -e "CREATE TABLE core_migracion (orden INT PRIMARY KEY); INSERT INTO core_migracion VALUES (1),(2); CREATE TABLE core_permiso (id INT PRIMARY KEY); INSERT INTO core_permiso VALUES (1),(2),(3); CREATE TABLE cat_categoria (id INT PRIMARY KEY)"
  return 7
}
migrar_deja_tabla_y_falla() { admin "$B" -e "CREATE TABLE a (id INT PRIMARY KEY)"; return 7; }
migrar_deja_datos_ajenos_y_falla() { admin "$B" -e "CREATE TABLE ventas (id INT PRIMARY KEY, total INT); INSERT INTO ventas VALUES (1,100),(2,250)"; return 7; }

# Control realista: las semillas de las migraciones (filas en tablas de un módulo cuya tabla de control ya tiene filas) NO impiden recrear la base.
crear; rm -f "$MARCA"; GANCHO=""
[ "$(correr migrar_siembra_y_falla)" = 7 ] || { cat "$T/salida.txt" >&2; falla "IT-1304 control: con semillas de migraciones debía recrear la base y devolver 7"; }
[ "$(tablas)" = 0 ] || falla "IT-1304 control: con semillas de migraciones la base debía quedar recreada y vacía"
pasa "IT-1304 control: las semillas de las migraciones no impiden recrear la base tras el fallo"

# Una carga ajena ENTRE la falla y el DROP (filas en una tabla existente, o una tabla nueva con filas): no se borra, sale con 4 y la marca sigue.
for gancho in "admin $B -e 'INSERT INTO a VALUES (1),(2)'" "admin $B -e 'CREATE TABLE ventas (id INT PRIMARY KEY); INSERT INTO ventas VALUES (1)'"; do
  crear; rm -f "$MARCA"; GANCHO="$gancho"
  [ "$(correr migrar_deja_tabla_y_falla)" = 4 ] || { cat "$T/salida.txt" >&2; falla "IT-1304: una carga ajena entre la falla y el DROP debía salir con 4 ($gancho)"; }
  grep -q "No se borró nada" "$T/salida.txt" || falla "IT-1304: el aborto debía decir que no se borró nada"
  [ "$(tablas)" -ge 1 ] && [ -f "$MARCA" ] || falla "IT-1304: la base se borró o se perdió la marca ($gancho)"
  [ "$(admin "$B" -e "SELECT COUNT(*) FROM information_schema.tables WHERE table_schema='$B' AND table_name IN ('a','ventas')")" -ge 1 ] || falla "IT-1304: las tablas cargadas desaparecieron"
done
[ "$(admin "$B" -e "SELECT COUNT(*) FROM \`$B\`.ventas")" = 1 ] || falla "IT-1304: las filas cargadas por otro medio no deben cambiar"
pasa "IT-1304: una carga ajena entre la falla y el DROP no se borra (sale con 4, la marca sigue)"
# Caso fino: la carga ajena cae en una tabla de un módulo con semillas (pasa la regla de «filas de las migraciones»): solo lo detecta comparar la base antes y después.
crear; rm -f "$MARCA"; GANCHO="admin $B -e 'INSERT INTO core_permiso VALUES (99)'"
[ "$(correr migrar_siembra_y_falla)" = 4 ] || { cat "$T/salida.txt" >&2; falla "IT-1304: una carga ajena en una tabla con semillas debía salir con 4"; }
[ "$(admin "$B" -e "SELECT COUNT(*) FROM \`$B\`.core_permiso")" = 4 ] || falla "IT-1304: la fila cargada por otro medio desapareció o se borró la base"
pasa "IT-1304: una carga ajena dentro de una tabla con semillas también se detecta (se compara la base antes y después)"
GANCHO=""

# Si la comprobación misma falla (primera o segunda lectura ilegible) ⇒ 4, la base intacta y la marca puesta: ante la duda, no se borra.
cp "$T/admin.cnf" "$T/admin.bueno"
romper() { printf '[client]\nhost=%s\nport=%s\nuser=nadie\npassword=mala\n' "$ANF" "$PTO" > "$T/admin.cnf"; }
arreglar() { cp "$T/admin.bueno" "$T/admin.cnf"; }
migrar_rompe_acceso_y_falla() { admin "$B" -e "CREATE TABLE a (id INT PRIMARY KEY); INSERT INTO a VALUES (1)"; romper; return 7; }
for caso in "primera:migrar_rompe_acceso_y_falla:" "segunda:migrar_deja_tabla_y_falla:romper"; do
  nombre="${caso%%:*}"; resto="${caso#*:}"; fn="${resto%%:*}"; gancho="${resto#*:}"
  crear; rm -f "$MARCA"; GANCHO="$gancho"
  [ "$(correr "$fn")" = 4 ] || { arreglar; cat "$T/salida.txt" >&2; falla "IT-1304: con la $nombre lectura ilegible debía salir con 4"; }
  arreglar; GANCHO=""
  grep -q "No se borró nada" "$T/salida.txt" && [ -f "$MARCA" ] && [ "$(tablas)" -ge 1 ] || { cat "$T/salida.txt" >&2; falla "IT-1304: con la $nombre lectura ilegible la base debía quedar intacta y con la marca puesta"; }
done
pasa "IT-1304: si la comprobación misma falla (primera o segunda lectura) no se borra: 4, base intacta, marca puesta"

# El texto con el que terminan los instaladores no dice «se recreó vacía» cuando no se borró nada, y los dos lo usan.
t4="$(texto_migracion_fallida 4)"; t0="$(texto_migracion_fallida 7)"
grep -q "NO se borró nada" <<< "$t4" && ! grep -q "recreó vacía" <<< "$t4" && grep -q "se recreó vacía" <<< "$t0" || falla "IT-1304: texto_migracion_fallida: el código 4 no debe decir que se recreó vacía"
for f in "$INSTALADOR/linux/instalar.sh" "$INSTALADOR/central/instalar.sh"; do
  grep -q 'texto_migracion_fallida' "$f" && ! grep -q 'Si la base era nueva se recreó vacía' "$f" || falla "IT-1304: $f debe usar texto_migracion_fallida y no el texto fijo"
done
pasa "IT-1304: los dos instaladores terminan con el texto según el código (4 no dice «se recreó vacía»)"

# Filas que no son de las migraciones ya al fallar (sin tabla de control con filas del módulo): ante la duda, no se borra.
crear; rm -f "$MARCA"
[ "$(correr migrar_deja_datos_ajenos_y_falla)" = 4 ] || { cat "$T/salida.txt" >&2; falla "IT-1304: filas ajenas a las migraciones debían abortar con 4"; }
[ "$(admin "$B" -e "SELECT COUNT(*) FROM \`$B\`.ventas")" = 2 ] || falla "IT-1304: las filas ajenas se borraron"
pasa "IT-1304: filas que no son de las migraciones no se borran"
