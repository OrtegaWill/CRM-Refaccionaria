#!/usr/bin/env bash
# IN-4: una inicialización de MySQL cortada se repara al repetir. Corre la función instalar_mysql_local, tomada tal cual de instalar.sh, con un
# MySQL y un systemd simulados dentro de una carpeta temporal: no instala nada ni toca el sistema. El corte es un SIGKILL al instalador.
# Uso: probar-inicializacion-linux.sh [carpeta con instalar.sh y lib/comun.sh]
set -euo pipefail
DIR="${1:-$(cd "$(dirname "$(readlink -f "$0")")/../linux" && pwd)}"
pasa() { echo "PASA   $*"; }
falla() { echo "FALLA  $*" >&2; [ -f "$T/salida.txt" ] && cat "$T/salida.txt" >&2; exit 1; }
T="$(mktemp -d)"; trap 'rm -rf "$T"' EXIT

FUNCIONES=""
for f in secreto esperar_mysql instalar_mysql_local; do
  x="$(sed -n "/^$f() {/,/^}\$/p" "$DIR/instalar.sh")"; [ -n "$x" ] || { echo "FALLA  IN-4: no está $f en instalar.sh" >&2; exit 1; }
  FUNCIONES="$FUNCIONES$x"$'\n'
done

# MySQL simulado: "completa" = la inicialización terminó; "clave-root" vacía = cuenta administradora sin proteger.
preparar() {
  C="$T/$1"; mkdir -p "$C/mysql/bin" "$C/datos" "$C/sec" "$C/tmp"
  cat > "$C/mysql/bin/mysqld" <<'FIN'
#!/usr/bin/env bash
d="$CARPETA/datos/mysql"; mkdir -p "$d/mysql"
[ "${CORTE:-}" = inicializando ] && { kill -KILL "$PID_INSTALADOR"; exit 1; }
: > "$d/completa"; : > "$d/clave-root"
echo x >> "$CARPETA/inicializaciones"
FIN
  cat > "$C/mysql/bin/mysqladmin" <<'FIN'
#!/usr/bin/env bash
[ -e "$CARPETA/activo" ]
FIN
  cat > "$C/mysql/bin/mysql" <<'FIN'
#!/usr/bin/env bash
sql="$(cat)"; d="$CARPETA/datos/mysql"
[ "${CORTE:-}" = antes-de-proteger ] && { kill -KILL "$PID_INSTALADOR"; exit 1; }
[ ! -s "$d/clave-root" ] || exit 1   # sin contraseña ya no se entra
clave="${sql##*IDENTIFIED BY \'}"; printf '%s' "${clave%%\'*}" > "$d/clave-root"
[ "${CORTE:-}" != despues-de-proteger ] || kill -KILL "$PID_INSTALADOR"
FIN
  chmod 755 "$C/mysql/bin/"*
}
correr() {  # corte
  CARPETA="$C" CORTE="$1" LIB="$DIR/lib/comun.sh" FUNCIONES="$FUNCIONES" timeout 60 bash -c '
    set -euo pipefail; . "$LIB"
    export CARPETA CORTE PID_INSTALADOR=$$
    SEC="$CARPETA/sec"; TMP_MYSQL="$CARPETA/tmp"; MY_ADMIN="$TMP_MYSQL/admin.cnf"; PAQUETE="$CARPETA"; PAQUETE_MYSQL=""
    MYSQL_PUERTO=3399; DB_SISTEMA=nadie; BASE=plataforma; SERVICIO=prueba; UNIDAD_MYSQL=prueba-mysql.service
    eval "$FUNCIONES"
    eval "original_$(declare -f escribir_si_cambia)"
    escribir_si_cambia() { case "$1" in /etc/*) return 1;; *) original_escribir_si_cambia "$@";; esac; }
    chown() { :; }; getent() { :; }; ldd() { :; }
    runuser() { while [ "$1" != -- ]; do shift; done; shift; "$@"; }
    systemctl() {
      case "$1" in
        is-active) [ -e "$CARPETA/activo" ];;
        start) [ -e "$CARPETA/datos/mysql/completa" ] || return 1; : > "$CARPETA/activo";;
        stop) rm -f "$CARPETA/activo";;
        *) :;;
      esac
    }
    instalar_mysql_local' > "$T/salida.txt" 2>&1
}
protegida() { [ -s "$C/datos/mysql/clave-root" ] && [ "$(cat "$C/datos/mysql/clave-root")" = "$(cat "$C/sec/mysql-administrador.clave")" ]; }

for corte in inicializando antes-de-proteger despues-de-proteger; do
  preparar "$corte"
  rc=0; { correr "$corte" || rc=$?; } 2> /dev/null   # sin el aviso «Killed» de bash
  [ "$rc" = 137 ] || falla "IN-4 ($corte): el corte simulado debía matar al instalador; salió $rc"
  correr "" || falla "IN-4 ($corte): la repetición no terminó"
  protegida || falla "IN-4 ($corte): tras repetir, la cuenta administradora quedó sin proteger"
  [ ! -e "$C/datos/mysql-sin-proteger" ] || falla "IN-4 ($corte): tras terminar quedó la marca de inicialización sin terminar"
  pasa "IN-4: cortada $corte, la repetición deja MySQL inicializado y la cuenta administradora protegida"
done
: > "$C/datos/mysql/dato-de-la-sucursal"
n="$(wc -l < "$C/inicializaciones")"
correr "" || falla "IN-4: repetir una instalación completa falló"
[ -e "$C/datos/mysql/dato-de-la-sucursal" ] && [ "$(wc -l < "$C/inicializaciones")" = "$n" ] || falla "IN-4: repetir una instalación completa rehízo la carpeta de datos"
pasa "IN-4: repetir una inicialización terminada no toca la carpeta de datos"
# Revisión de IT-242: si queda la marca pero MySQL ya tiene la base de la plataforma, no se rehace ni se borra nada.
mkdir -p "$C/datos/mysql/plataforma"; : > "$C/datos/mysql-sin-proteger"
if correr ""; then falla "IN-4: con la marca y la base ya creada, la repetición siguió"; fi
grep -q "IN-4: está la marca" "$T/salida.txt" && [ -e "$C/datos/mysql/dato-de-la-sucursal" ] && [ -d "$C/datos/mysql/plataforma" ] || falla "IN-4: con la base ya creada, la marca hizo borrar la carpeta de datos"
pasa "IN-4: una marca junto a una base ya creada no borra nada: el instalador se detiene"
