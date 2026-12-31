#!/usr/bin/env bash
# IT-717 (SPEC-INS-002 §2.1: respaldo remoto del central, restaurar, CA-5, CA-6, CA-9 y CA-11 de punta a punta): instala el central de verdad con el
# paquete que arma el empaquetador y lo respalda, falla, restaura. Cambia el sistema (usuarios, unidades de systemd, MySQL, Caddy, montajes):
# corre SOLO en una máquina desechable, la VM del runner.
# Uso (como administrador): probar-central-respaldo.sh --paquete <plataforma-central-*.tar.gz>     [--solo-sintaxis: nada de lo anterior]
# Se niega a correr si encuentra ya una instalación con el nombre de prueba, o si la máquina no parece desechable
# (GITHUB_ACTIONS=true o PLATAFORMA_VM_DESECHABLE=1). Entorno opcional: PLATAFORMA_PAQUETE_MYSQL (archivo de MySQL ya bajado).
set -euo pipefail
AQUI="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"; INST="$(dirname "$AQUI")"
PAQUETE_TAR=""; SOLO_SINTAXIS=0
while [ $# -gt 0 ]; do
  case "$1" in
    --paquete) PAQUETE_TAR="${2:?Falta el paquete}"; shift 2;;
    --solo-sintaxis) SOLO_SINTAXIS=1; shift;;
    *) echo "Opción desconocida: $1" >&2; exit 2;;
  esac
done
pasa() { echo "PASA   $*"; }
falla() { echo "FALLA  $*" >&2; exit 1; }

# ---------------------------------------------------------------- R-11 y pruebas estáticas y de funciones puras (corren en cualquier sistema)
NUEVOS=("$INST/central/respaldo.sh" "$INST/central/restaurar.sh" "$INST/central/desinstalar.sh" "$INST/central/alerta-certificado.sh"
        "$INST/central/lib/respaldo-remoto.sh" "$INST/central/lib/alerta-certificado.sh" "$AQUI/probar-central-respaldo.sh" "$AQUI/probar-central-desinstalar.sh")
for f in "${NUEVOS[@]}" "$INST/central/instalar.sh"; do bash -n "$f" || falla "R-11: bash -n $f"; done
if command -v shellcheck > /dev/null; then
  shellcheck --severity=warning --exclude=SC1091,SC2034,SC2086,SC2155 -x "${NUEVOS[@]}" "$INST/central/instalar.sh" || falla "R-11: shellcheck"
  pasa "R-11 shellcheck limpio"
else echo "OMITE  R-11 shellcheck: no está instalado aquí (la CI lo corre)"; fi
pasa "R-11 bash -n limpio"
# Los guiones del central no escriben las llaves, las variables fiscales ni la de la llave maestra por su texto (DEC-265, DEC-276); LEEME incluido.
P1="PRIVATE"; P2=" KEY"; F1="Plataforma__Fiscal__"; F2="CfdiExpress__"; S1="Plataforma__Secretos__"; S2="ArchivoDeLlave"
if find "$INST/central" -type f ! -name empaquetar-central.sh ! -name .DS_Store -print0 | xargs -0 grep -In -e "$P1$P2" -e "$F1$F2" -e "$S1$S2"; then
  falla "R-11 DEC-265: un archivo de central/ escribe un texto que cancela el empaquetado"
fi
pasa "R-11 DEC-265 sin textos prohibidos en central/ (LEEME incluido)"

R="$INST/central/respaldo.sh"
# Orden de las llamadas (mutaciones 1 y 2): registrar-respaldo solo después de abrir_respaldo desde el destino, y nunca con «fallido».
l_abrir="$(grep -n 'abrir_respaldo "\$PARCIAL"' "$R" | head -1 | cut -d: -f1)"; l_reg="$(grep -n 'registrar-respaldo --resultado correcto' "$R" | head -1 | cut -d: -f1)"
[ -n "$l_abrir" ] && [ -n "$l_reg" ] && [ "$l_abrir" -lt "$l_reg" ] || falla "IT-713 (1): registrar-respaldo debe llamarse después de abrir_respaldo del destino"
! grep -q -e '--resultado fallido' "$R" || falla "IT-713 (1): con un respaldo fallido no se llama a registrar-respaldo"
! grep -qE '(info|registrar).*(clave_para_mostrar|\$clave)' "$INST/central/lib/respaldo-remoto.sh" || falla "mutación 5: la clave de recuperación no se escribe con info ni registrar"
! grep -q 'source.*respaldo.conf\|\. .*respaldo\.conf' "$R" || falla "respaldo.sh no lee respaldo.conf con source"
grep -q 'respaldo.conf' "$R" && ! grep -q 'RESPALDO_DESTINO' "$R" || falla "mutación 7: el destino sale de respaldo.conf, no de los parámetros"
pasa "IT-713 (1)(3) orden de llamadas, sin «fallido», sin la clave por info y destino de respaldo.conf (estático)"
T="$(mktemp -d)"; chmod 700 "$T"
PID_PY=""; SAMP=""
limpieza_basica() { [ -z "$SAMP" ] || kill "$SAMP" 2> /dev/null || true; rm -rf "$T"; }
trap limpieza_basica EXIT
# shellcheck source=../linux/lib/comun.sh
. "$INST/linux/lib/comun.sh"
# shellcheck source=../linux/lib/cifrado.sh
. "$INST/linux/lib/cifrado.sh"
# shellcheck source=../central/lib/central.sh
. "$INST/central/lib/central.sh"
# shellcheck source=../central/lib/respaldo-remoto.sh
. "$INST/central/lib/respaldo-remoto.sh"
# D-2: el mínimo de las dos lecturas, solo con la misma época, y sin perder precisión por encima de 2^53.
printf 'A\t1\t50\nB\t1\t30\nC\t1\t9007199254740993\nD\t2\t5\nE\t3\t7\n' > "$T/antes.tsv"
printf 'A\t1\t60\nB\t2\t40\nC\t1\t9007199254740995\nE\t3\t7\n' > "$T/despues.tsv"
[ "$(combinar_instantaneas "$T/antes.tsv" "$T/despues.tsv")" = "$(printf 'A\t1\t50\nC\t1\t9007199254740993\nE\t3\t7')" ] \
  || falla "D-2: combinar_instantaneas debe dar el mínimo y omitir la sucursal cuya época cambió o que ya no está"
: > "$T/vacio.tsv"; [ -z "$(combinar_instantaneas "$T/vacio.tsv" "$T/vacio.tsv")" ] || falla "R-3: dos instantáneas vacías dan una vacía"
pasa "D-2 combinar_instantaneas: mínimo, misma época, números grandes y vacía"
# ---------------------------------------------------------------- IT-731: cifrado.sh (C-1, C-2) y el parcial de respaldo.sh (C-3); solo Linux (stat -c, head -c negativo)
# Estático (C-3, M-5): el nombre temporal se comprueba (ni existe ni es enlace) ANTES de crearse con noclobber, y no se vuelve a abrir por nombre.
l_chk="$(grep -n '\[ ! -e "\$PARCIAL" \] && \[ ! -L "\$PARCIAL" \]' "$R" | head -1 | cut -d: -f1)"; l_set="$(grep -n 'set -C; cat "\$TMP/salida.respaldo" > "\$PARCIAL"' "$R" | head -1 | cut -d: -f1)"
[ -n "$l_chk" ] && [ -n "$l_set" ] && [ "$l_chk" -lt "$l_set" ] || falla "C-3: el parcial debe comprobarse (ni existe ni es enlace) antes de crearse con noclobber"
l_cmp="$(grep -n 'SUMA_LOCAL' "$R" | tail -1 | cut -d: -f1)"; l_mv="$(grep -n 'mv -fT "\$PARCIAL"' "$R" | head -1 | cut -d: -f1)"
[ -n "$l_cmp" ] && [ "$l_cmp" -lt "$l_mv" ] || falla "C-3: la suma del parcial debe compararse con la copia local antes del mv"
pasa "C-3 (estático) el parcial se comprueba antes de crearse y se compara con la copia local antes del mv"
if [ "$(uname -s)" = Linux ] && command -v openssl > /dev/null; then
  K="$(clave_nueva)"; M="$T/cif"; mkdir "$M"; chmod 700 "$M"
  # armar_respaldo NOMBRE [antes_del_manifiesto] [después_del_manifiesto]: contenido mínimo válido; los ganchos son comandos que corren dentro de la carpeta.
  armar_respaldo() {
    local n="$1" c="$M/c-$1"; rm -rf "$c"; mkdir "$c"; chmod 700 "$c"
    ( cd "$c" && printf 'hola\n' > a.txt && chmod 644 a.txt && printf -- '-- Dump completed on 2026-01-01\n' | gzip > base.sql.gz && chmod 644 base.sql.gz
      [ -z "${2:-}" ] || eval "$2"
      find . -type f ! -name MANIFIESTO.sha256 -print0 | LC_ALL=C sort -z | xargs -0 sha256sum > MANIFIESTO.sha256; chmod 644 MANIFIESTO.sha256
      [ -z "${3:-}" ] || eval "$3" )
    tar -C "$c" -czf "$M/$n.tgz" . && cifrar_archivo "$M/$n.tgz" "$M/$n.respaldo" "$K" && chmod 600 "$M/$n.respaldo"
  }
  abrir() {  # NOMBRE: abre en una carpeta nueva 700; deja el código en RC y el mensaje en $M/err.txt
    rm -rf "$M/x"; mkdir "$M/x"; chmod 700 "$M/x"; RC=0; abrir_respaldo "$M/$1.respaldo" "$K" "$M/x" > /dev/null 2> "$M/err.txt" || RC=$?
  }
  armar_respaldo bueno
  abrir bueno; [ "$RC" -eq 0 ] || { cat "$M/err.txt" >&2; falla "R-C2: un respaldo legítimo debía abrirse"; }
  # R-C1: ENTRADA se lee una sola vez. Un FIFO entrega el contenido una sola vez: si descifrar_archivo lo abriera otra vez (tamaño, etiqueta, descifrado),
  # la segunda apertura se quedaría esperando y el límite de tiempo lo hace fallar.
  mkfifo -m 600 "$M/fifo"; ( cat "$M/bueno.respaldo" > "$M/fifo" ) & ESCRITOR=$!
  RC=0; timeout 30 bash -c '. "$1"; descifrar_archivo "$2" "$3" "$4"' _ "$INST/linux/lib/cifrado.sh" "$M/fifo" "$M/desde-fifo.tgz" "$K" 2> "$M/err.txt" || RC=$?
  pkill -P "$ESCRITOR" 2> /dev/null || true; kill "$ESCRITOR" 2> /dev/null || true; wait "$ESCRITOR" 2> /dev/null || true
  [ "$RC" -ne 124 ] || falla "R-C1: descifrar_archivo se colgó: abrió ENTRADA más de una vez"
  [ "$RC" -eq 0 ] && cmp -s "$M/desde-fifo.tgz" "$M/bueno.tgz" || { cat "$M/err.txt" >&2; falla "R-C1: descifrar_archivo debía leer ENTRADA una sola vez y devolver el contenido exacto (salió $RC)"; }
  pasa "R-C1 descifrar_archivo lee ENTRADA una sola vez (un FIFO que entrega el archivo una vez se descifra completo)"
  # R-C2a: un enlace simbólico dentro del tar se rechaza (y el mensaje es el de esta regla: el ataque llegó a verificar_contenido).
  armar_respaldo enlace 'ln -s /etc/passwd enlace' ''; abrir enlace
  { [ "$RC" -ne 0 ] && grep -q 'enlaces o archivos especiales' "$M/err.txt"; } || { cat "$M/err.txt" >&2; falla "R-C2a: un respaldo con un enlace debía rechazarse por no ser regular (salió $RC)"; }
  armar_respaldo fifo 'mkfifo tuberia' ''; abrir fifo
  { [ "$RC" -ne 0 ] && grep -q 'enlaces o archivos especiales' "$M/err.txt"; } || { cat "$M/err.txt" >&2; falla "R-C2a: un respaldo con un FIFO debía rechazarse (salió $RC)"; }
  pasa "R-C2a un respaldo con un enlace simbólico o un FIFO se rechaza"
  # R-C2b: un archivo que el manifiesto no declara se rechaza; también si falta uno declarado.
  armar_respaldo sobrante '' 'printf x > sobrante.txt'; abrir sobrante
  { [ "$RC" -ne 0 ] && grep -q 'no declara' "$M/err.txt"; } || { cat "$M/err.txt" >&2; falla "R-C2b: un archivo fuera del manifiesto debía rechazarse (salió $RC)"; }
  armar_respaldo barra '' 'printf x > "a\\b.txt"'; abrir barra
  { [ "$RC" -ne 0 ] && grep -q 'barra invertida' "$M/err.txt"; } || { cat "$M/err.txt" >&2; falla "R-C2d: un nombre con barra invertida debía rechazarse con su mensaje (salió $RC)"; }
  pasa "R-C2b un archivo fuera del manifiesto se rechaza"
  # R-C2c: un archivo con modo 4777 en el tar se extrae sin setuid ni escritura de otros (--no-same-permissions). Mismo manifiesto: el contenido es válido.
  armar_respaldo modo 'chmod 4777 a.txt' ''
  listado_modo="$(tar -tvzf "$M/modo.tgz")"; grep -q 'rwsrwxrwx.* ./a.txt' <<< "$listado_modo" || falla "R-C2c: la prueba no armó el tar con el modo 4777 (no ejerce el ataque)"
  UMASK_ANTES="$(umask)"; umask 022; abrir modo; umask "$UMASK_ANTES"
  [ "$RC" -eq 0 ] || { cat "$M/err.txt" >&2; falla "R-C2c: el respaldo con modo 4777 es válido y debía abrirse"; }
  modo="$(stat -c %a "$M/x/a.txt")"
  [ $((8#$modo & 8#7022)) -eq 0 ] || falla "R-C2c: a.txt se extrajo con modo $modo: conserva setuid o escritura de grupo/otros"
  pasa "R-C2c un archivo con modo 4777 en el tar se extrae como $modo (sin setuid ni escritura de otros)"
  rm -rf "$M"
else echo "OMITE  R-C1, R-C2: hace falta Linux con openssl (la CI las corre)"; fi
[ "$SOLO_SINTAXIS" = 0 ] || { echo "Solo sintaxis y funciones puras: listo."; exit 0; }

# ---------------------------------------------------------------- el entorno desechable
[ -n "$PAQUETE_TAR" ] && [ -f "$PAQUETE_TAR" ] || { echo "Falta --paquete <tar.gz del central>" >&2; exit 2; }
[ "$(uname -s)" = Linux ] && [ -d /run/systemd/system ] && [ "$(id -u)" -eq 0 ] || { echo "Hace falta Linux con systemd y administrador (la VM del runner)." >&2; exit 2; }
{ [ "${GITHUB_ACTIONS:-}" = true ] || [ "${PLATAFORMA_VM_DESECHABLE:-}" = 1 ]; } || { echo "Esta prueba instala servicios de verdad: use la VM del runner (GITHUB_ACTIONS=true) o PLATAFORMA_VM_DESECHABLE=1." >&2; exit 2; }
SV="prueba-respaldo"; C="/opt/prueba-respaldo"; DOM="central.prueba.test"; BD="central"
REM="/srv/prueba-remoto"; LLENO="/srv/prueba-lleno"; RAIZ="/srv/prueba-raiz"; ENL="/srv/prueba-bind"; ESP="/srv/prueba con espacios"
[ ! -e "$C" ] && [ ! -e "/etc/systemd/system/$SV.service" ] && ! getent passwd "$SV" > /dev/null || { echo "Ya hay una instalación '$SV': no se pisa." >&2; exit 2; }
for d in "$REM" "$LLENO" "$RAIZ" "$ENL" "$ESP"; do [ ! -e "$d" ] || { echo "Ya existe $d: no se pisa." >&2; exit 2; }; done
for p in 80 443 3306 5080; do puerto_ocupado "$p" && { echo "El puerto $p está ocupado: esta prueba necesita la máquina libre." >&2; exit 2; }; done
# Dependencias del sistema de MySQL: solo aquí, en la VM desechable (el instalador no instala paquetes).
# El MySQL genérico enlaza libaio.so.1 y libnuma.so.1; en Ubuntu 24.04 o más nuevo libaio1t64 entrega libaio.so.1t64 y el enlace lo crea el instalador (IT-1269).
# ldconfig indexa por el SONAME del archivo real, no por el nombre de un enlace: se mira también el directorio (el cargador sí lo encuentra por nombre).
BIBDIRS="/usr/lib/x86_64-linux-gnu /lib/x86_64-linux-gnu /usr/lib64 /usr/lib"
hay_biblioteca() {  # NOMBRE (libaio.so.1)
  local d b; b="$(ldconfig -p 2> /dev/null || true)"
  grep -qF "$1 " <<< "$b" && return 0
  for d in $BIBDIRS; do [ -e "$d/$1" ] && return 0; done
  return 1
}
if command -v apt-get > /dev/null; then
  paquetes=()
  hay_biblioteca libaio.so.1 || { if apt-cache show libaio1t64 > /dev/null 2>&1; then paquetes+=(libaio1t64); else paquetes+=(libaio1); fi; }
  hay_biblioteca libnuma.so.1 || paquetes+=(libnuma1)
  if [ ${#paquetes[@]} -gt 0 ]; then
    echo "apt-get: instalando ${paquetes[*]}"
    DEBIAN_FRONTEND=noninteractive apt-get update -qq > "$T/apt.txt" 2>&1 || { tail -5 "$T/apt.txt" >&2; falla "apt-get update falló"; }
    DEBIAN_FRONTEND=noninteractive apt-get install -y "${paquetes[@]}" >> "$T/apt.txt" 2>&1 || { tail -5 "$T/apt.txt" >&2; falla "apt-get install falló"; }
    ldconfig
  fi
  hay_biblioteca libnuma.so.1 || falla "falta la biblioteca libnuma.so.1 después de preparar la VM"
  hay_biblioteca libaio.so.1 || hay_biblioteca libaio.so.1t64 || falla "no hay libaio.so.1 ni libaio.so.1t64 después de preparar la VM"
fi
# IT-1269: donde el paquete trae libaio.so.1t64 (Ubuntu 24.04 o más nuevo), el enlace libaio.so.1 lo crea el instalador, no esta preparación.
LIBAIO=/usr/lib/x86_64-linux-gnu/libaio.so.1
if [ -e "${LIBAIO}t64" ]; then { [ ! -e "$LIBAIO" ] && [ ! -L "$LIBAIO" ]; } || falla "AC-1269: $LIBAIO ya existe antes de instalar"; fi
enlace_libaio() {  # después de instalar
  [ -e "${LIBAIO}t64" ] || return 0
  [ "$(readlink "$LIBAIO")" = libaio.so.1t64 ] || falla "AC-1269: el instalador debía crear $LIBAIO -> libaio.so.1t64"
  pasa "AC-1269 el instalador creó el enlace libaio.so.1 -> libaio.so.1t64"
}
mkdir "$T/pq"; tar -xzf "$PAQUETE_TAR" -C "$T/pq"; PKG="$(find "$T/pq" -mindepth 1 -maxdepth 1 -type d | head -1)"
for f in instalar.sh respaldo.sh restaurar.sh desinstalar.sh; do [ -x "$PKG/$f" ] || falla "el paquete no trae $f"; done
for f in lib/respaldo-remoto.sh plantillas/respaldo.service plantillas/respaldo.timer; do [ -f "$PKG/$f" ] || falla "el paquete no trae $f"; done
openssl req -x509 -newkey rsa:2048 -nodes -keyout "$T/c.llave" -out "$T/c.crt" -days 30 -subj "/CN=$DOM" -addext "subjectAltName=DNS:$DOM" 2> /dev/null
COMUN=(--red publico --carpeta "$C" --nombre-servicio "$SV" --dominio "$DOM" --certificado-archivo "$T/c.crt" --llave-certificado-archivo "$T/c.llave")
MYSQL_PKG="${PLATAFORMA_PAQUETE_MYSQL:-}"; [ -z "$MYSQL_PKG" ] || COMUN+=(--paquete-mysql "$MYSQL_PKG")
NUEVA=(--operador-correo operador@prueba.test --operador-organizacion-nombre "Proveedor de prueba" --admin-correo admin@cliente.test --organizacion "Cliente de prueba")
RC=0
inst() { local entrada="$1"; shift; RC=0; printf '%s' "$entrada" | "$PKG/instalar.sh" "${COMUN[@]}" "$@" > "$T/terminal.txt" 2>&1 || RC=$?; }
desmontar() {
  set +e
  systemctl disable --now "$SV-respaldo.timer" "$SV-alerta-certificado.timer" "$SV-respaldo.service" "$SV-alerta-certificado.service" "$SV-caddy.service" "$SV.service" "$SV-mysql.service" > /dev/null 2>&1
  for u in "$SV-respaldo.timer" "$SV-alerta-certificado.timer" "$SV-respaldo.service" "$SV-alerta-certificado.service" "$SV-caddy.service" "$SV.service" "$SV-mysql.service"; do rm -f "/etc/systemd/system/$u"; done; rm -rf "/etc/systemd/system/$SV-caddy.service.d" "/etc/systemd/system/$SV-mysql.service.d"
  systemctl daemon-reload
  userdel "$SV" 2> /dev/null; userdel "$SV-db" 2> /dev/null; userdel "$SV-caddy" 2> /dev/null
  rm -rf "$C"
  umount "$ENL" 2> /dev/null; umount "$REM" 2> /dev/null; umount "$LLENO" 2> /dev/null
  rmdir "$ENL" "$REM" "$LLENO" "$RAIZ" "$ESP" 2> /dev/null
}
trap 'set +e; desmontar; limpieza_basica' EXIT
mkdir -p "$REM" "$LLENO" "$RAIZ" "$ENL" "$ESP"
mount -t tmpfs -o size=64m tmpfs "$REM"; mount -t tmpfs -o size=96k tmpfs "$LLENO"; mount --bind "$RAIZ" "$ENL"

# ---------------------------------------------------------------- R-1: configuración
inst "COPIAS HECHAS
" "${NUEVA[@]}" --clave-firma generar --respaldo-destino "$REM" --respaldo-hora 03:15 --respaldo-dias 14
[ "$RC" -eq 4 ] || { cat "$T/terminal.txt" >&2; falla "R-1: la instalación con respaldo debía salir con 4 (certificado de prueba) y salió $RC"; }
enlace_libaio
cp "$T/terminal.txt" "$T/terminal-nueva.txt"
SEC="$C/secretos"; ENT="$C/configuracion/servidor.env"; TIMER="/etc/systemd/system/$SV-respaldo.timer"
systemctl is-enabled --quiet "$SV-respaldo.timer" && systemctl is-active --quiet "$SV-respaldo.timer" || falla "R-1: el temporizador debe estar habilitado y activo"
grep -qxF 'OnCalendar=*-*-* 03:15:00' "$TIMER" && grep -qxF 'Persistent=true' "$TIMER" || falla "R-1: el temporizador debe tener OnCalendar=*-*-* 03:15:00 y Persistent=true"
[ "$(stat -c '%a %U' "$SEC/respaldo.clave")" = "600 root" ] && [[ "$(cat "$SEC/respaldo.clave")" =~ ^[0-9a-f]{64}$ ]] || falla "R-1: respaldo.clave debe ser 600 de root con 64 hexadecimales"
CLAVE_REC="$(cat "$SEC/respaldo.clave")"; CLAVE_MOSTRADA="$(clave_para_mostrar "$CLAVE_REC")"
grep -qF -- "$CLAVE_MOSTRADA" "$T/terminal-nueva.txt" && grep -q 'llaves del portal' "$T/terminal-nueva.txt" || falla "R-1: la clave debe mostrarse en la terminal junto con el aviso de las llaves del portal"
journalctl -a --no-pager > "$T/journal.txt" 2>&1 || true
for forma in "$CLAVE_REC" "$CLAVE_MOSTRADA"; do
  ! grep -rqF -- "$forma" "$C/registro" && ! grep -qF -- "$forma" "$T/journal.txt" || falla "R-1: la clave de recuperación apareció en registro/ o en el journal"
done
[ -z "$(find "$REM" -mindepth 1 -print -quit)" ] || falla "R-1: en la instalación nueva no debía correrse ningún respaldo (el destino debe estar vacío)"
pasa "R-1 configuración: 4, temporizador 03:15 con Persistent, clave 600 mostrada una vez, destino vacío"

MY="$C/mysql/bin/mysql"
( umask 077; printf '[client]\nsocket=%s\nuser=root\npassword=%s\n' "$C/datos/mysql/mysql.sock" "$(cat "$SEC/mysql-administrador.clave")" > "$T/raiz.cnf" )
sql() { "$MY" --defaults-extra-file="$T/raiz.cnf" --default-character-set=utf8mb4 -N -B "$BD" -e "$1"; }
cuenta() { find "$1" -maxdepth 1 -type f -name "plataforma-$SV-central-*.respaldo" | wc -l | tr -d ' '; }
ultimo() { find "$REM" -maxdepth 1 -type f -name "plataforma-$SV-central-*.respaldo" | LC_ALL=C sort | tail -1; }
secretos=("$(cat "$SEC/mysql-aplicacion.clave")" "$(cat "$SEC/mysql-migracion.clave")" "$(cat "$SEC/mysql-administrador.clave")"
          "$(sed -n 's/^Plataforma__Portal__LlaveDeSecretos=//p' "$ENT")" "$(sed -n 's/^Plataforma__Portal__ClaveAdicional=//p' "$ENT")" "$CLAVE_REC")

# ---------------------------------------------------------------- R-2: destinos malos (repitiendo con la misma versión)
CONF_ANTES="$(sha256sum "$C/configuracion/respaldo.conf" "$TIMER" | sha256sum)"
for malo in "$RAIZ" "$ESP" "/srv/prueba-no-existe" "$ENL"; do
  inst "" --respaldo-destino "$malo"
  [ "$RC" -eq 4 ] && grep -q 'AVISO' "$T/terminal.txt" || { cat "$T/terminal.txt" >&2; falla "R-2: el destino '$malo' debía dar aviso y salir con 4 (salió $RC)"; }
  grep -qxF "DESTINO=$REM" "$C/configuracion/respaldo.conf" && [ "$(sha256sum "$C/configuracion/respaldo.conf" "$TIMER" | sha256sum)" = "$CONF_ANTES" ] \
    || falla "R-2: con el destino '$malo' respaldo.conf o el temporizador cambiaron"
done
systemctl is-active --quiet "$SV-respaldo.timer" || falla "R-2: el temporizador debía seguir activo"
inst "" --respaldo-destino "$REM"; [ "$RC" -eq 4 ] || falla "R-2: volver al destino bueno debía salir con 4 (salió $RC)"
pasa "R-2 destinos malos (mismo volumen, espacios, inexistente, --bind): aviso, 4 y nada cambia"

# ---------------------------------------------------------------- R-3: primer respaldo con la instantánea vacía. El muestreo de procesos (R-9) corre hasta el final.
( while :; do ps -eo args >> "$T/ps.txt"; sleep 0.2; done ) &
SAMP=$!
# La carpeta de la instantánea es transitoria: se muestrea su dueño y permisos mientras el respaldo corre.
( while :; do for d in "$C"/instantanea.??????; do [ -d "$d" ] && stat -c '%n %a %U:%G' "$d" "$d"/instantanea.tsv >> "$T/stat-inst.txt" 2> /dev/null || true; done; sleep 0.002; done ) &
SAMP2=$!
RC=0; "$C/respaldo.sh" > "$T/salida.txt" 2>&1 || RC=$?
kill "$SAMP2" 2> /dev/null || true; wait "$SAMP2" 2> /dev/null || true
[ "$RC" -eq 0 ] || { cat "$T/salida.txt" >&2; diagnostico "$SV-respaldo.service"; falla "R-3: el primer respaldo debía salir con 0 (salió $RC)"; }
ARCH="$(ultimo)"; [ -n "$ARCH" ] && [ "$(cuenta "$REM")" = 1 ] || falla "R-3: debía quedar un respaldo plataforma-$SV-central-*.respaldo"
grep -q '0 sucursales avanzaron' "$C/registro/respaldo.log" || falla "R-3: el registro debe decir que avanzaron 0 sucursales"
RC=0; PLATAFORMA_CLAVE_RECUPERACION="$CLAVE_REC" "$C/respaldo.sh" --verificar "$ARCH" > /dev/null 2>&1 || RC=$?
[ "$RC" -eq 0 ] || falla "R-3: --verificar con la clave debía salir con 0"
RC=0; PLATAFORMA_CLAVE_RECUPERACION="$(openssl rand -hex 32)" "$C/respaldo.sh" --verificar "$ARCH" > /dev/null 2>&1 || RC=$?
[ "$RC" -eq 1 ] || falla "R-3: --verificar con otra clave debía salir con 1"
grep -qE "instantanea\.[A-Za-z0-9]{6} 750 root:$SV\$" "$T/stat-inst.txt" 2> /dev/null && grep -qE "instantanea\.tsv 640 root:$SV\$" "$T/stat-inst.txt" \
  || { cat "$T/stat-inst.txt" >&2 || true; falla "R-5/mutación 8: la carpeta de la instantánea debía ser 750 root:$SV y el archivo 640 root:$SV"; }
pasa "R-3 primer respaldo con la instantánea vacía: 0, un archivo, 0 sucursales, --verificar"

# ---------------------------------------------------------------- R-4: contenido (CA-5)
mkdir "$T/ab"; chmod 700 "$T/ab"
abrir_respaldo "$ARCH" "$CLAVE_REC" "$T/ab" || falla "R-4: abrir_respaldo no abre el respaldo"
for f in base.sql.gz instantanea.tsv configuracion/servidor.env secretos/mysql-aplicacion.clave secretos/mysql-migracion.clave secretos/mysql-administrador.clave pki/firma-versiones.pub VERSION MANIFIESTO.sha256; do
  [ -f "$T/ab/$f" ] || falla "R-4: falta $f en el respaldo"
done
[ -e "$C/configuracion/firma-copias-confirmadas" ] || falla "R-4 (preparación): la instalación debía tener firma-copias-confirmadas"
[ ! -e "$T/ab/secretos/firma" ] && [ ! -e "$T/ab/configuracion/firma-copias-confirmadas" ] && [ ! -e "$T/ab/secretos/migrar.env" ] && [ ! -e "$T/ab/secretos/respaldo.clave" ] \
  || falla "R-4: el respaldo trae la clave de firma, su confirmación, migrar.env o la clave de recuperación"
[ -z "$(find "$T/ab" -name '*.pem' -print -quit)" ] && [ -z "$(find "$T/ab" -name 'certificado.llave' -print -quit)" ] || falla "R-4: el respaldo trae un .pem o la llave del certificado"
[ -z "$(find "$T/ab/secretos" -type f ! -name 'mysql-*.clave' -print -quit)" ] || falla "R-4: secretos/ trae algo más que las tres contraseñas de MySQL"
CUERPO_FIRMA="$(grep -v -e '-----' "$C/secretos/firma/firma-versiones.pem" | tr -d '\n')"
[ ${#CUERPO_FIRMA} -gt 50 ] && ! grep -rqF -- "$CUERPO_FIRMA" "$T/ab" || falla "R-4: el cuerpo de la clave de firma aparece en el respaldo"
grep -q 'LlaveDeSecretos' "$T/ab/configuracion/servidor.env" || falla "R-4: el respaldo debe llevar las llaves del portal (servidor.env)"
! grep -qa 'LlaveDeSecretos' "$ARCH" || falla "R-4: LlaveDeSecretos aparece en claro en el .respaldo"
pasa "R-4 contenido: lista cerrada, sin clave de firma, sin migrar.env, sin respaldo.clave, sin .pem; cifrado"

# ---------------------------------------------------------------- R-5: CA-11 y fallas (IT-713, 1)
A="$(printf 'A%.0s' $(seq 1 32))"; B="$(printf 'B%.0s' $(seq 1 32))"; E="$(printf 'E%.0s' $(seq 1 32))"
"$MY" --defaults-extra-file="$T/raiz.cnf" --default-character-set=utf8mb4 "$BD" <<SQL
SET FOREIGN_KEY_CHECKS=0;
SET @org = (SELECT id FROM core_organizacion LIMIT 1);
INSERT INTO core_empresa (id, organizacion_id, razon_social, identificador_fiscal, moneda, zona_horaria, precios_con_impuesto, creado_en)
  VALUES (UNHEX('$E'), @org, 'Empresa de prueba', 'XAXX010101000', 'MXN', 'America/Mexico_City', 1, NOW(3));
INSERT INTO core_sucursal (id, empresa_id, codigo, nombre, creado_en) VALUES (UNHEX('$A'), UNHEX('$E'), 'A', 'Sucursal A', NOW(3)), (UNHEX('$B'), UNHEX('$E'), 'B', 'Sucursal B', NOW(3));
INSERT INTO syn_estado_sucursal (sucursal_id, empresa_id, epoca, recibido_hasta, actualizado_en)
  VALUES (UNHEX('$A'), UNHEX('$E'), 1, 50, NOW(3)), (UNHEX('$B'), UNHEX('$E'), 1, 30, NOW(3));
SQL
purgable() { sql "SELECT purgable_hasta FROM syn_estado_sucursal WHERE sucursal_id = UNHEX('$1')"; }
bitacoras() { sql "SELECT COUNT(*) FROM core_bitacora WHERE accion = 'purgable_avanzado'"; }
cat > "$T/openssl-falso" <<FALSO
#!/usr/bin/env bash
case "\$*" in *"enc -d"*) exit 1;; esac
exec "$(command -v openssl)" "\$@"
FALSO
mkdir "$T/shim"; install -m 755 "$T/openssl-falso" "$T/shim/openssl"
diagnostico() {  # UNIDAD: journal, permisos de central_app y registrar-respaldo con la instantánea real (stderr a un archivo del test), sin líneas con claves
  local f="$T/diag-err.txt" h RCD
  echo "--- diagnóstico: journal de $1" >&2
  journalctl -u "$1" -n 30 --no-pager 2>&1 | grep -viE 'password|contrase|clave|secret|llave' >&2 || true
  echo "--- diagnóstico: permisos de central_app" >&2
  for h in localhost 127.0.0.1; do sql "SHOW GRANTS FOR 'central_app'@'$h'" 2>&1 | grep -E 'syn_estado_sucursal|core_bitacora|USAGE' >&2 || true; done
  echo "--- diagnóstico: estado de las sucursales" >&2
  sql "SELECT HEX(sucursal_id), epoca, recibido_hasta, purgable_hasta FROM syn_estado_sucursal" >&2 2>&1 || true
  sql "SELECT sucursal_id FROM syn_estado_sucursal LIMIT 0" > /dev/null 2>&1 || true
  # La instantánea va donde la lee el usuario del servicio (como hace respaldo.sh): carpeta 750 root:servicio, archivo 640.
  local d; d="$(mktemp -d "$C/instantanea.XXXXXX")"; chown root:"$SV" "$d"; chmod 750 "$d"
  printf '%s\t1\t70\n%s\t1\t30\n' "${A:-}" "${B:-}" > "$d/instantanea.tsv"; chown root:"$SV" "$d/instantanea.tsv"; chmod 640 "$d/instantanea.tsv"
  RCD=0; timeout 120 "$C/comando.sh" registrar-respaldo --resultado correcto --instantanea "$d/instantanea.tsv" > "$f" 2>&1 || RCD=$?
  rm -rf "$d"
  echo "--- diagnóstico: registrar-respaldo (código $RCD; salida y errores, últimas 20 líneas)" >&2
  tail -20 "$f" | grep -viE 'password|contrase|secret|llave' >&2 || true
}
caso_falla() {  # DESCRIPCIÓN CARPETA_DESTINO ORDEN...: la orden debe salir con 1 sin dejar respaldo ni .parcial y sin avanzar nada
  local que="$1" dest="$2" antes rc=0; shift 2
  antes="$(cuenta "$dest")"
  "$@" > "$T/salida.txt" 2>&1 || rc=$?
  [ "$rc" -eq 1 ] || { cat "$T/salida.txt" >&2; falla "R-5 ($que): debía salir con 1 y salió $rc"; }
  [ "$(cuenta "$dest")" = "$antes" ] && [ -z "$(find "$dest" -name '*.parcial' -print -quit)" ] || falla "R-5 ($que): no debía dejar un respaldo nuevo ni un .parcial"
  [ "$(purgable "$A")" = 0 ] && [ "$(purgable "$B")" = 0 ] && [ "$(bitacoras)" = 0 ] || falla "R-5 ($que): purgable_hasta debía seguir en 0 y sin bitácora purgable_avanzado"
}
caso_falla "destino de solo lectura" "$REM" bash -c 'mount -o remount,ro "$1" && "$2"; rc=$?; mount -o remount,rw "$1"; exit $rc' _ "$REM" "$C/respaldo.sh"
caso_falla "descifrado que falla en la verificación" "$REM" env PATH="$T/shim:$PATH" "$C/respaldo.sh"
head -c 80000 /dev/zero > "$LLENO/relleno"
sed -i "s|^DESTINO=.*|DESTINO=$LLENO|" "$C/configuracion/respaldo.conf"
caso_falla "destino lleno" "$LLENO" "$C/respaldo.sh"
sed -i "s|^DESTINO=.*|DESTINO=$REM|" "$C/configuracion/respaldo.conf"
umount "$REM"
caso_falla "destino desmontado" "$REM" "$C/respaldo.sh"
mount -t tmpfs -o size=64m tmpfs "$REM"
touch "$C/actualizacion-en-curso"
caso_falla "marca actualizacion-en-curso" "$REM" "$C/respaldo.sh"
rm -f "$C/actualizacion-en-curso"
sleep 1.1
RC=0; "$C/respaldo.sh" > "$T/salida.txt" 2>&1 || RC=$?
[ "$RC" -eq 0 ] || { cat "$T/salida.txt" >&2; diagnostico "$SV-respaldo.service"; falla "R-5: después de las fallas, un respaldo correcto debía salir con 0 (salió $RC)"; }
[ "$(purgable "$A")" = 50 ] && [ "$(purgable "$B")" = 30 ] && [ "$(bitacoras)" = 2 ] || falla "R-5: A debía quedar en 50, B en 30 y con 2 bitácoras (A=$(purgable "$A") B=$(purgable "$B") bitácoras=$(bitacoras))"
ARCH="$(ultimo)"; mkdir "$T/ab2"; chmod 700 "$T/ab2"; abrir_respaldo "$ARCH" "$CLAVE_REC" "$T/ab2" || falla "R-5: no abre el respaldo correcto"
[ "$(wc -l < "$T/ab2/instantanea.tsv" | tr -d ' ')" = 2 ] && grep -qP "^$A\t1\t50$" "$T/ab2/instantanea.tsv" && grep -qP "^$B\t1\t30$" "$T/ab2/instantanea.tsv" \
  || { cat "$T/ab2/instantanea.tsv" >&2; falla "R-5: la instantánea.tsv del respaldo debía traer las dos líneas"; }
pasa "R-5 cinco fallas salen con 1 sin dejar nada ni avanzar; el respaldo correcto avanza A=50, B=30 con 2 bitácoras"

# ---------------------------------------------------------------- R-6: el registro falla con el respaldo ya verificado (IT-713, 3)
APP_PASS="$(cat "$SEC/mysql-aplicacion.clave")"
sql "UPDATE syn_estado_sucursal SET recibido_hasta = 70 WHERE sucursal_id = UNHEX('$A')"
# Se guardan los privilegios EXACTOS de cada cuenta sobre la tabla (la cuenta @localhost puede no tener ninguno: MySQL resuelve 127.0.0.1 a localhost
# y una concesión nueva ahí le quitaría a la conexión los demás privilegios) y se restauran exactamente esos, aunque R-6 falle.
permisos_tabla() { sql "SHOW GRANTS FOR 'central_app'@'$1'" | grep -F "\`$BD\`.\`syn_estado_sucursal\`" || true; }
PERM_LOCALHOST="$(permisos_tabla localhost)"; PERM_LOOPBACK="$(permisos_tabla 127.0.0.1)"
[ -n "$PERM_LOOPBACK" ] || falla "R-6 (preparación): central_app@127.0.0.1 debía tener privilegios sobre syn_estado_sucursal"
restaurar_permisos() {  # vuelve a dejar los privilegios de la tabla como estaban antes de R-6
  local h previo privs
  for h in localhost 127.0.0.1; do
    if [ "$h" = localhost ]; then previo="$PERM_LOCALHOST"; else previo="$PERM_LOOPBACK"; fi
    sql "REVOKE IF EXISTS ALL PRIVILEGES ON $BD.syn_estado_sucursal FROM 'central_app'@'$h'"
    if [ -n "$previo" ]; then
      privs="$(sed -E 's/^GRANT (.*) ON .*/\1/' <<< "$previo")"
      sql "GRANT $privs ON $BD.syn_estado_sucursal TO 'central_app'@'$h'"
    fi
  done
}
falla6() { restaurar_permisos || true; falla "$@"; }
sql "REVOKE IF EXISTS UPDATE ON $BD.syn_estado_sucursal FROM 'central_app'@'127.0.0.1'"
sleep 1.1; antes="$(cuenta "$REM")"; RC=0; "$C/respaldo.sh" > "$T/salida.txt" 2>&1 || RC=$?
[ "$RC" -eq 1 ] && grep -qi 'correcto pero no se registr' "$T/salida.txt" || { cat "$T/salida.txt" >&2; falla6 "R-6: debía salir con 1 diciendo que el respaldo es correcto pero no se registró (salió $RC)"; }
[ "$(cuenta "$REM")" = $((antes + 1)) ] && [ "$(purgable "$A")" = 50 ] || falla6 "R-6: el archivo debía quedar en el destino y A seguir en 50"
journalctl -a --no-pager > "$T/journal.txt" 2>&1 || true
! grep -rqF 'Password=' "$C/registro" && ! grep -qF 'Password=' "$T/journal.txt" && ! grep -rqF -- "$APP_PASS" "$C/registro" && ! grep -qF -- "$APP_PASS" "$T/journal.txt" "$T/salida.txt" \
  || falla6 "R-6: Password= o la contraseña de central_app aparecieron en registro/, en el journal o en la salida"
restaurar_permisos
for h in localhost 127.0.0.1; do
  [ "$(permisos_tabla "$h")" = "$([ "$h" = localhost ] && echo "$PERM_LOCALHOST" || echo "$PERM_LOOPBACK")" ] || { diagnostico "$SV-respaldo.service"; falla "R-6: los privilegios de central_app@$h sobre syn_estado_sucursal no quedaron como estaban"; }
done
pasa "R-6 el registro falla con el respaldo verificado: 1, archivo conservado, A sigue en 50, sin cadenas de conexión"

# ---------------------------------------------------------------- R-6b: un enlace plantado en el destino no se sigue (revisión de seguridad)
printf 'canario' > "$T/canario.txt"; chmod 644 "$T/canario.txt"; CANARIO_ANTES="$(sha256sum "$T/canario.txt" | cut -d' ' -f1) $(stat -c '%a %U' "$T/canario.txt")"
for seg in 0 1 2 3 4 5 6 7 8; do
  marca="$(date -u -d "+$seg seconds" +%Y%m%d-%H%M%S)"
  ln -s "$T/canario.txt" "$REM/plataforma-$SV-central-$marca.respaldo.parcial"
  ln -s "$T/canario.txt" "$REM/.plataforma-$SV-central-$marca.respaldo.parcial"
done
# IT-731 (C-3, C-4): el nombre temporal es aleatorio (no se adivina), pero el FINAL sí es predecible (marca de hora): se plantan en los 40 segundos
# siguientes un enlace al canario (pares) o un FIFO (impares) con ese nombre. mv -fT reemplaza el nombre, nunca sigue el enlace ni abre el FIFO.
: > "$T/plantados.txt"
for seg in $(seq 0 40); do
  marca="$(date -u -d "+$seg seconds" +%Y%m%d-%H%M%S)"; f="$REM/plataforma-$SV-central-$marca.respaldo"
  # Un nombre que ya existe (el respaldo de R-6, hecho segundos antes) no se pisa: se salta.
  if [ -e "$f" ] || [ -L "$f" ]; then continue; fi
  if [ $((seg % 2)) -eq 0 ]; then ln -s "$T/canario.txt" "$f"; else mkfifo -m 600 "$f"; fi
  printf '%s\n' "$f" >> "$T/plantados.txt"
done
[ "$(wc -l < "$T/plantados.txt")" -ge 30 ] || falla "R-6b: se plantaron menos de 30 nombres ($(wc -l < "$T/plantados.txt")): la ventana no cubre el respaldo"
sleep 1.1; RC=0; timeout 300 "$C/respaldo.sh" > "$T/salida.txt" 2>&1 || RC=$?
[ "$RC" -ne 124 ] || { diagnostico "$SV-respaldo.service"; falla "R-6b: el respaldo se colgó (¿abrió un FIFO plantado?)"; }
[ "$RC" -eq 0 ] || { cat "$T/salida.txt" >&2; diagnostico "$SV-respaldo.service"; falla "R-6b: el respaldo con enlaces plantados debía salir con 0 (salió $RC)"; }
# Que el ataque se ejerció: el archivo que quedó lleva uno de los nombres plantados y es un archivo regular (no el enlace ni el FIFO).
USADO="$(sed -n 's/^Respaldo correcto: \(.*\) (sucursales.*$/\1/p' "$T/salida.txt" | head -1)"
{ [ -n "$USADO" ] && grep -qxF "$USADO" "$T/plantados.txt" && [ -f "$USADO" ] && [ ! -L "$USADO" ]; } \
  || { cat "$T/salida.txt" >&2; falla "R-6b: el respaldo no quedó como archivo regular en un nombre plantado ('$USADO'): la prueba no ejerció el ataque"; }
find "$REM" -maxdepth 1 \( -type l -o -type p \) -name "plataforma-$SV-central-*.respaldo" -delete
[ "$(sha256sum "$T/canario.txt" | cut -d' ' -f1) $(stat -c '%a %U' "$T/canario.txt")" = "$CANARIO_ANTES" ] || falla "R-6b: el archivo canario cambió (contenido o permisos): root siguió un enlace del destino"
[ -z "$(find "$REM" -maxdepth 1 -type l -print -quit)" ] || falla "R-6b: debían borrarse los enlaces plantados"
# Un enlace en el camino del destino se rechaza en cada corrida, no solo al instalar.
ln -s "$REM" "$T/enlace-destino"; sed -i "s|^DESTINO=.*|DESTINO=$T/enlace-destino|" "$C/configuracion/respaldo.conf"
RC=0; "$C/respaldo.sh" > "$T/salida.txt" 2>&1 || RC=$?
sed -i "s|^DESTINO=.*|DESTINO=$REM|" "$C/configuracion/respaldo.conf"
[ "$RC" -eq 1 ] || falla "R-6b: un destino con un enlace en el camino debía salir con 1 (salió $RC)"
pasa "R-6b enlaces plantados en el destino: el canario no cambia y se borran; un enlace en el camino del destino se rechaza"

# ---------------------------------------------------------------- R-7: conservación
for d in 100 90 80 70 60 50 40 30 20; do : > "$REM/plataforma-$SV-central-$(date -u -d "-$d days" +%Y%m%d)-120000.respaldo"; done
OTRO="$REM/plataforma-otro-servicio-central-$(date -u -d '-100 days' +%Y%m%d)-120000.respaldo"; : > "$OTRO"
sleep 1.1; RC=0; "$C/respaldo.sh" > "$T/salida.txt" 2>&1 || RC=$?
[ "$RC" -eq 0 ] || { cat "$T/salida.txt" >&2; diagnostico "$SV-respaldo.service"; falla "R-7: el respaldo correcto debía salir con 0 (salió $RC)"; }
[ "$(cuenta "$REM")" = 7 ] && [ -e "$OTRO" ] || falla "R-7: debían quedar los 7 más recientes de este servicio ($(cuenta "$REM")) y el de otro servicio intacto"
[ ! -e "$REM/plataforma-$SV-central-$(date -u -d '-100 days' +%Y%m%d)-120000.respaldo" ] || falla "R-7: el de 100 días debía borrarse"
pasa "R-7 conservación: 7 más recientes, el de otro servicio intacto"

# ---------------------------------------------------------------- R-8: por el temporizador
antes="$(ultimo)"; sleep 2
systemctl start "$SV-respaldo.service" || { diagnostico "$SV-respaldo.service"; falla "R-8: systemctl start del respaldo falló"; }
[ "$(systemctl show -p Result --value "$SV-respaldo.service")" = success ] && [ "$(ultimo)" != "$antes" ] \
  || { diagnostico "$SV-respaldo.service"; falla "R-8: la unidad debía terminar con Result=success y dejar un archivo nuevo"; }
pasa "R-8 la unidad del respaldo termina con Result=success y deja un archivo nuevo (endurece: NoNewPrivileges, ProtectSystem=strict, etc.)"

# ---------------------------------------------------------------- R-10: restaurar (CA-9)
acepta="$(sed -n 's/.*se muestra una vez): //p' "$T/terminal-nueva.txt" | head -1)"
[ ${#acepta} -ge 8 ] || falla "R-10: no aparece en la terminal la invitación del operador"
CONTRASENA="frase aleatoria $(openssl rand -hex 16)"
( umask 077
  printf '{"codigo":"%s","nombre":"Operadora de prueba","contrasena":"%s"}' "$acepta" "$CONTRASENA" > "$T/acepta.json"
  printf '{"correo":"operador@prueba.test","contrasena":"%s"}' "$CONTRASENA" > "$T/entra.json" )
api() { curl -sk --max-time 30 --resolve "$DOM:443:127.0.0.1" -H 'Content-Type: application/json' --data "@$1" -o "$T/api.txt" -w '%{http_code}' "https://$DOM$2"; }
[ "$(api "$T/acepta.json" /api/v1/portal/invitaciones/aceptar)" = 201 ] || { cat "$T/api.txt" >&2; falla "R-10: aceptar la invitación del operador debía dar 201"; }
[ "$(api "$T/entra.json" /api/v1/portal/sesiones)" = 200 ] || { cat "$T/api.txt" >&2; falla "R-10: el inicio de sesión debía dar 200"; }
sleep 1.1; "$C/respaldo.sh" > /dev/null 2>&1 || { diagnostico "$SV-respaldo.service"; falla "R-10: el respaldo previo a la restauración debía salir con 0"; }
sleep 1.1; "$C/respaldo.sh" > /dev/null 2>&1 || { diagnostico "$SV-respaldo.service"; falla "R-10: el segundo respaldo previo debía salir con 0"; }
snapshot() {  # una suma de las filas (sin la marca de tiempo del registro del respaldo) de las tablas que deben sobrevivir
  local t
  for t in core_organizacion core_usuario core_invitacion; do printf '%s ' "$t"; sql "SELECT * FROM $t ORDER BY 1" | sha256sum; done
  printf 'syn '; sql "SELECT HEX(sucursal_id), epoca, recibido_hasta, aplicado_hasta, purgable_hasta FROM syn_estado_sucursal ORDER BY 1" | sha256sum
}
SNAP_ANTES="$(snapshot)"
cp "$SEC/firma/firma-versiones.pem" "$T/firma-copia.pem"; HUELLA_FIRMA="$(huella_firma "$T/firma-copia.pem")"
LLAVES_ANTES="$(sha256sum "$SEC"/mysql-*.clave "$SEC/respaldo.clave" | sha256sum)|$(sed -n 's/^Plataforma__Portal__.*=//p' "$ENT" | sha256sum)"
TIMER_ANTES="$(sha256sum "$TIMER")"
ARCH="$(ultimo)"; cp "$ARCH" "$T/r10.respaldo"; ARCH="$T/r10.respaldo"
if [ -z "$MYSQL_PKG" ] && [ -n "$(find "$C/descargas" -name 'mysql-*.tar.xz' -print -quit 2> /dev/null)" ]; then
  cp "$(find "$C/descargas" -name 'mysql-*.tar.xz' -print -quit)" "$T/"; MYSQL_PKG="$(find "$T" -maxdepth 1 -name 'mysql-*.tar.xz' -print -quit)"
fi
PM=(); [ -z "$MYSQL_PKG" ] || PM=(--paquete-mysql "$MYSQL_PKG")
RC=0; "$C/desinstalar.sh" --carpeta "$C" --borrar-todo --confirmo-borrar-todo > "$T/terminal.txt" 2>&1 || RC=$?
[ "$RC" -eq 0 ] || { cat "$T/terminal.txt" >&2; falla "R-10 (preparación): desinstalar --borrar-todo debía salir con 0 (salió $RC)"; }
equipo_limpio() { [ ! -e "$C" ] && ! getent passwd "$SV" > /dev/null && ! getent passwd "$SV-db" > /dev/null && ! getent passwd "$SV-caddy" > /dev/null \
  && [ -z "$(find /etc/systemd/system -maxdepth 1 -name "$SV*" -print -quit)" ]; }
equipo_limpio || falla "R-10 (preparación): el equipo debía quedar limpio, sin carpeta, usuarios ni unidades"
rest() {  # ENTRADA CLAVE PAQUETE ARGS...: corre restaurar.sh; la clave va por el entorno y la terminal queda en terminal.txt
  local entrada="$1" clave="$2" pq="$3"; shift 3; RC=0
  printf '%s' "$entrada" | PLATAFORMA_CLAVE_RECUPERACION="$clave" "$pq/restaurar.sh" --carpeta "$C" --nombre-servicio "$SV" "$@" > "$T/terminal.txt" 2>&1 || RC=$?
}
ARGS_BUENOS=(--respaldo "$ARCH" --clave-firma "archivo:$T/firma-copia.pem" --certificado-archivo "$T/c.crt" --llave-certificado-archivo "$T/c.llave" "${PM[@]}" --respaldo-destino "$REM")
cp "$ARCH" "$T/alterado.respaldo"; printf 'X' | dd of="$T/alterado.respaldo" bs=1 seek=1000 conv=notrunc 2> /dev/null
rest "COPIAS HECHAS
" "$CLAVE_REC" "$PKG" "${ARGS_BUENOS[@]}" --respaldo "$T/alterado.respaldo"
[ "$RC" -eq 1 ] && equipo_limpio || { cat "$T/terminal.txt" >&2; falla "R-10: un respaldo alterado debía salir con 1 sin dejar carpeta ni unidades (salió $RC)"; }
rest "COPIAS HECHAS
" "$(openssl rand -hex 32)" "$PKG" "${ARGS_BUENOS[@]}"
[ "$RC" -eq 1 ] && equipo_limpio || { cat "$T/terminal.txt" >&2; falla "R-10: una clave equivocada debía salir con 1 sin dejar carpeta ni unidades (salió $RC)"; }
rest "" "$CLAVE_REC" "$PKG" --respaldo "$ARCH" --clave-firma generar
[ "$RC" -eq 2 ] && equipo_limpio || falla "R-10: --clave-firma generar debía salir con 2 (salió $RC)"
mkdir -p "$C"; : > "$C/x.txt"
rest "COPIAS HECHAS
" "$CLAVE_REC" "$PKG" "${ARGS_BUENOS[@]}"
[ "$RC" -eq 3 ] && [ "$(find "$C" -mindepth 1 | wc -l | tr -d ' ')" = 1 ] && [ -e "$C/x.txt" ] || { cat "$T/terminal.txt" >&2; falla "R-10: una carpeta con un archivo debía salir con 3 y quedar intacta (salió $RC)"; }
rm -rf "$C"
cp -a "$PKG" "$T/pq-viejo"; echo 0.0.0 > "$T/pq-viejo/VERSION"; "$INST/comun/huella.sh" "$T/pq-viejo" --escribir > /dev/null
rest "COPIAS HECHAS
" "$CLAVE_REC" "$T/pq-viejo" "${ARGS_BUENOS[@]}"
[ "$RC" -eq 3 ] && equipo_limpio || { cat "$T/terminal.txt" >&2; falla "R-10: el paquete 0.0.0 (más viejo que el respaldo) debía salir con 3 (salió $RC)"; }
pasa "R-10 negativas: alterado y clave equivocada (1), generar (2), carpeta con contenido y paquete viejo (3), sin dejar nada"

rest "COPIAS HECHAS
" "$CLAVE_REC" "$PKG" "${ARGS_BUENOS[@]}"
[ "$RC" -eq 4 ] || { cat "$T/terminal.txt" >&2; falla "R-10: la restauración buena debía salir con 4 (certificado de prueba) y salió $RC"; }
grep -q 'reenviarán desde' "$T/terminal.txt" && ! grep -q 'se muestra una vez' "$T/terminal.txt" || falla "R-10: debe avisar «reenviarán desde» y no mostrar invitaciones ni claves nuevas"
( umask 077; printf '[client]\nsocket=%s\nuser=root\npassword=%s\n' "$C/datos/mysql/mysql.sock" "$(cat "$SEC/mysql-administrador.clave")" > "$T/raiz.cnf" )
[ "$(snapshot)" = "$SNAP_ANTES" ] || falla "R-10: las filas de core_organizacion, core_usuario, core_invitacion o syn_estado_sucursal (con purgable_hasta) no quedaron iguales"
[ "$(sha256sum "$SEC"/mysql-*.clave "$SEC/respaldo.clave" | sha256sum)|$(sed -n 's/^Plataforma__Portal__.*=//p' "$ENT" | sha256sum)" = "$LLAVES_ANTES" ] \
  || falla "R-10: las contraseñas de MySQL, la clave de recuperación o las llaves del portal no quedaron iguales"
[ "$(huella_firma "$SEC/firma/firma-versiones.pem")" = "$HUELLA_FIRMA" ] || falla "R-10: la huella de la clave de firma cambió"
[ "$(sha256sum "$TIMER")" = "$TIMER_ANTES" ] && systemctl is-active --quiet "$SV-respaldo.timer" || falla "R-10: el temporizador debía quedar igual y activo"
[ "$(api "$T/entra.json" /api/v1/portal/sesiones)" = 200 ] || { cat "$T/api.txt" >&2; falla "R-10: el mismo correo y la misma contraseña debían entrar (200)"; }
# CA-7 otra vez: la cuenta de la aplicación sigue sin poder alterar la bitácora ni el esquema, y el servicio no carga migrar.env.
EF="$(systemctl show -p EnvironmentFiles "$SV.service")"; grep -q 'servidor.env' <<< "$EF" && ! grep -q 'migrar.env' <<< "$EF" || falla "CA-7: el servicio no debe cargar migrar.env"
[ "$(stat -c '%a %U' "$ENT")" = "600 root" ] || falla "CA-7: servidor.env debe ser 600 de root"
( umask 077; printf '[client]\nhost=127.0.0.1\nport=3306\nuser=central_app\npassword=%s\n' "$(cat "$SEC/mysql-aplicacion.clave")" > "$T/app.cnf" )
"$MY" --defaults-extra-file="$T/app.cnf" -e 'SELECT 1' "$BD" > /dev/null 2>&1 || falla "CA-7: central_app no puede conectarse después de restaurar"
for orden in "CREATE TABLE ca7_x (a INT)" "DROP TABLE core_bitacora" "UPDATE core_bitacora SET id = id" "DELETE FROM core_bitacora"; do
  err="$("$MY" --defaults-extra-file="$T/app.cnf" -e "$orden" "$BD" 2>&1 || true)"
  grep -qi 'denied' <<< "$err" || falla "CA-7: central_app no debía poder: $orden (respuesta: $err)"
done
sleep 1.1; RC=0; "$C/respaldo.sh" > "$T/salida.txt" 2>&1 || RC=$?
[ "$RC" -eq 0 ] || { cat "$T/salida.txt" >&2; diagnostico "$SV-respaldo.service"; falla "R-10: un respaldo posterior debía salir con 0 (salió $RC)"; }
RC=0; PLATAFORMA_CLAVE_RECUPERACION="$CLAVE_REC" "$C/respaldo.sh" --verificar "$(ultimo)" > /dev/null 2>&1 || RC=$?
[ "$RC" -eq 0 ] || falla "R-10: el respaldo posterior debía verificarse con la misma clave"
pasa "R-10 restaurar: 4, filas, llaves, contraseñas, clave de firma y temporizador iguales; el mismo inicio de sesión entra; CA-7; respaldo posterior verificable"

# ---------------------------------------------------------------- R-9: lo muestreado durante R-3 hasta aquí no tiene secretos (CA-6)
kill "$SAMP" 2> /dev/null || true; wait "$SAMP" 2> /dev/null || true; SAMP=""
[ "$(wc -l < "$T/ps.txt")" -gt 100 ] || falla "R-9: el muestreo de procesos no tomó datos"
for s in "${secretos[@]}"; do
  [ ${#s} -ge 32 ] || falla "R-9: un secreto esperado no se generó"
  ! grep -qF -- "$s" "$T/ps.txt" || falla "R-9: un secreto apareció en la lista de procesos"
done
! grep -qF -- "$CONTRASENA" "$T/ps.txt" || falla "R-9: la contraseña del portal apareció en la lista de procesos"
pasa "R-9 ps -eo args cada 0.2 s durante R-3 a R-10 sin la clave de recuperación, contraseñas ni llaves del portal ($(wc -l < "$T/ps.txt") líneas)"
# ---------------------------------------------------------------- R-12 (IT-1266, CA-23): la llave de la autoridad del central en red local
# Este central es publico: se le pone RED=local en una copia de sus parámetros SIN autoridad. Un respaldo de un central local sin la llave de su autoridad debe FALLAR con un
# mensaje claro y no dejar nada (restaurarlo crearía otra autoridad y habría que repetir confiar-central en todas las sucursales). La prueba completa del respaldo con
# la llave y la restauración con la misma huella está en probar-central-autoridad.sh.
PARAM="$C/configuracion/parametros-instalacion.env"; cp "$PARAM" "$T/param.copia"; N12="$(cuenta "$REM")"
sed -i 's/^RED=.*/RED=local/' "$PARAM"; grep -qx 'RED=local' "$PARAM" || { cat "$T/param.copia" > "$PARAM"; falla "R-12 (preparación): no se pudo poner RED=local en la copia"; }
RC=0; "$C/respaldo.sh" > "$T/r12.txt" 2>&1 || RC=$?
cat "$T/param.copia" > "$PARAM"
[ "$RC" -eq 1 ] && grep -q 'falta la autoridad o su llave' "$T/r12.txt" || { cat "$T/r12.txt" >&2; falla "R-12: un central local sin la llave de su autoridad debía fallar el respaldo con 1 y decir por qué (salió $RC)"; }
[ "$(cuenta "$REM")" = "$N12" ] || falla "R-12: el respaldo fallido no debía dejar un archivo nuevo"
grep -q 'secretos/autoridad' "$INST/central/respaldo.sh" && grep -q 'no trae la llave de su autoridad' "$INST/central/restaurar.sh" || falla "R-12 (estático): respaldo.sh debe incluir secretos/autoridad y restaurar.sh negarse sin ella"
pasa "R-12 un central en red local sin la llave de su autoridad: el respaldo falla (1) con mensaje claro y sin dejar archivo; restaurar.sh se niega sin ella"

echo "Todas las pruebas de IT-717 (respaldo) pasaron."
