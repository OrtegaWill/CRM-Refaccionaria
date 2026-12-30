#!/usr/bin/env bash
# IT-488 (DEC-257, DEC-258): valida con el PAQUETE DEMO regenerado (regenerar-demo.sh) los modos 1, 2 y 3, el SAT roto (salida 4 y reintento) y restablecer a limpia.
# Instala de verdad (systemd, MySQL propio): solo en la CI o en una máquina de prueba. Uso:
#   sudo probar-modos-paquete-demo-linux.sh --paquete instalacion-demo-<v>-linux-x64.tar.gz [--puerto 8447] [--mysql-puerto 3394]
set -euo pipefail
AQUI="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"; INSTALADOR="$(dirname "$AQUI")"
PAQ=""; PUERTO=8447; MPUERTO=3394
while [ $# -gt 0 ]; do case "$1" in --paquete) PAQ="$2";; --puerto) PUERTO="$2";; --mysql-puerto) MPUERTO="$2";; *) echo "Opción desconocida $1" >&2; exit 2;; esac; shift 2; done
[ -f "$PAQ" ] || { echo "Falta --paquete" >&2; exit 2; }
[ "$(id -u)" -eq 0 ] || { echo "Use sudo." >&2; exit 1; }
T="$(mktemp -d)"; CAR=/opt/prueba-modos-demo; SERV=prueba-modos-demo; BASE=demo_modos
falla() { echo "FALLA  $*" >&2; exit 1; }
pasa() { echo "PASA   $*"; }
mkdir -p "$T/p"; tar -xzf "$PAQ" -C "$T/p"; R="$(ls -d "$T"/p/*/ | head -1)"; R="${R%/}"
des() { [ ! -d "$CAR" ] || "$R/desinstalar.sh" --carpeta "$CAR" --nombre-servicio "$SERV" --borrar-todo --confirmo-borrar-todo > /dev/null 2>&1 || true; }
trap 'des; rm -rf "${T:?}"' EXIT
cp "$R/catalogos/catalogos-sat.zip" "$T/sat-bueno.zip"
NEGOCIO=(--sucursal-nombre Matriz --sucursal-codigo S1 --organizacion "Org prueba" --razon-social "Empresa SA" --identificador-fiscal XAXX010101000 --zona-horaria America/Mexico_City
         --precios-con-impuesto si --admin-nombre-acceso admin --admin-nombre Admin --primera-pc-nombre Caja --primera-pc-tipo caja)
inst() {  # modo, extras...: instala con el paquete; devuelve su código
  local modo="$1"; shift; RC=0
  local mysql=(--mysql instalar); [ "$modo" != 3 ] || mysql=()   # el modo 3 no admite --mysql: la demo instala su propio MySQL
  ( cd "$R" && ./instalar.sh --modo "$modo" --carpeta "$CAR" --nombre-servicio "$SERV" --base-datos "$BASE" --puerto "$PUERTO" --direccion localhost ${mysql[@]+"${mysql[@]}"} --mysql-puerto "$MPUERTO" "$@" ) < /dev/null > "$T/inst.txt" 2>&1 || RC=$?
}
# Solo las dos líneas de la marca: el comando real puede escribir además líneas del registro del anfitrión en la salida estándar.
marca() { "$CAR/comando.sh" marca-instalacion leer 2> /dev/null | grep -aE '^(tipo|catalogos)=' | tr -d '\r' | tr '\n' ' '; }
sql() { printf '[client]\nhost=127.0.0.1\nport=%s\nuser=plataforma_mig\npassword=%s\n' "$MPUERTO" "$(cat "$CAR/secretos/mysql-migracion.clave")" > "$T/m.cnf"; "$CAR/mysql/bin/mysql" --defaults-extra-file="$T/m.cnf" -N -e "$1" "$BASE"; }

echo "== AC-DEMO-488-01: el paquete trae demo/ con la huella de las migraciones del manifiesto"
[ -f "$R/demo/demo.sql.gz" ] && [ -x "$R/demo/instalar-demo.sh" ] || falla "AC-DEMO-488-01: el paquete no trae demo/"
H="$(cd "$R/migraciones" && find . -type f ! -name HUELLA ! -name MANIFIESTO.sha256 -print0 | LC_ALL=C sort -z | xargs -0 sha256sum | sha256sum | cut -d' ' -f1)"
python3 -I -c 'import json,sys; sys.exit(0 if json.load(open(sys.argv[1],encoding="utf-8")).get("huellaMigraciones")==sys.argv[2] else 1)' "$R/demo/manifiesto-demo.json" "$H" || falla "AC-DEMO-488-01: huellaMigraciones del manifiesto no es la de migraciones/"
pasa "AC-DEMO-488-01: demo/ está en el paquete y su huellaMigraciones coincide con migraciones/"

echo "== Modo 3 (demo) y AC-DEMO-488-02"
inst 3 > /dev/null 2>&1 || true
[ "$RC" -eq 0 ] || { tail -25 "$T/inst.txt"; falla "modo 3: debía salir con 0 y salió con $RC"; }
[ "$(marca)" = "tipo=demo catalogos=cargados " ] || falla "AC-DEMO-488-02: la marca del modo 3 debía ser demo y cargados (es: $(marca))"
[ "$(sql 'SELECT COUNT(*) FROM fis_catalogo_version')" -ge 1 ] || falla "AC-DEMO-488-02: la demo debía traer los catálogos del SAT"
pasa "modo 3: demo instalada, tipo=demo, catalogos=cargados y catálogos SAT presentes (AC-DEMO-488-02)"

echo "== Humo sobre la demo real (IT-1247, AC-1247-4)"
# La huella es la que imprimió el instalador. Secretos de la demo que la salida del humo no puede llevar (DEC-276): una contraseña temporal por usuario
# («usuario · rol · contraseña · vence»), el código de la primera PC y las contraseñas de MySQL.
HUELLA_DEMO="$(grep -a 'Huella SHA-256 de la autoridad' "$T/inst.txt" | grep -aEo '([0-9A-F]{2}:){31}[0-9A-F]{2}' | tail -1 || true)"
[ -n "$HUELLA_DEMO" ] || falla "AC-1247-3: el instalador no imprimió la línea «Huella SHA-256 de la autoridad …»; el humo no se corre con una huella calculada del archivo"
mapfile -t SECRETOS_DEMO < <(grep -aoE '[^ ]+ · [0-9]{4}-[0-9]{2}-[0-9]{2}T[0-9:]{8}Z' "$T/inst.txt" | awk '{print $1}')
CODIGO_PC="$(grep -aEo 'activación: [0-9]{8}' "$T/inst.txt" | head -1 | grep -Eo '[0-9]{8}' || true)"
[ "${#SECRETOS_DEMO[@]}" -gt 0 ] && [ -n "$CODIGO_PC" ] || falla "AC-1247-5: la instalación de la demo no mostró sus contraseñas temporales y el código de activación; no se puede comprobar la salida del humo"
humo_real() {  # momento [opciones del humo]
  local momento="$1" salida rc=0 s f secretos=("${SECRETOS_DEMO[@]}" "$CODIGO_PC"); shift
  salida="$(bash "$AQUI/humo-posinstalacion.sh" --carpeta "$CAR" --servicio "$SERV" --url "https://127.0.0.1:$PUERTO" --huella "$HUELLA_DEMO" --version-esperada "$(tr -d '[:space:]' < "$R/VERSION")" "$@" 2>&1)" || rc=$?
  for f in "$CAR"/secretos/mysql-*.clave; do secretos+=("$(cat "$f")"); done
  for s in "${secretos[@]}"; do
    [ -n "$s" ] || falla "AC-1247-5: no se pudo leer un secreto de la instalación, así que la salida del humo no se puede comprobar"
    ! grep -qF -- "$s" <<< "$salida" || falla "AC-1247-5: la salida del humo contiene un secreto de la instalación (DEC-276); no se muestra"
  done
  printf '%s\n' "$salida"
  [ "$rc" -eq 0 ] && grep -qx 'RESULTADO: PASA' <<< "$salida" || falla "AC-1247-4: el humo de $momento salió con código $rc"
  pasa "AC-1247-4: humo en verde en $momento, sin secretos en su salida"
}
humo_real "la demostración" --tipo demo

echo "== Restablecer a limpia sobre la demo real"
RC=0; "$R/restablecer-limpia.sh" --carpeta "$CAR" --palabra RESTABLECER > "$T/res.txt" 2>&1 < /dev/null || RC=$?
[ "$RC" -eq 0 ] || { tail -25 "$T/res.txt"; falla "restablecer: debía salir con 0 y salió con $RC"; }
[ "$(marca)" = "tipo=productiva catalogos=cargados " ] && [ "$(sql 'SELECT COUNT(*) FROM core_organizacion')" = 0 ] && ls "$CAR"/respaldos-previos/*.respaldo > /dev/null || falla "restablecer: debía dejar la base productiva, sin organización y con respaldo previo (marca: $(marca))"
RC=0; "$R/restablecer-limpia.sh" --carpeta "$CAR" --palabra RESTABLECER > /dev/null 2>&1 < /dev/null || RC=$?
[ "$RC" -eq 3 ] || falla "restablecer: la segunda corrida debía negarse (3) y salió con $RC"
pasa "restablecer a limpia sobre la demo del paquete: productiva, sin organización, con respaldo previo; la segunda corrida se niega"
humo_real "la demostración restablecida a limpia (instalación normal)"
des

echo "== Modo 1 (sin catálogos del SAT)"
inst 1 "${NEGOCIO[@]}"; [ "$RC" -eq 0 ] || { tail -25 "$T/inst.txt"; falla "modo 1: salió con $RC"; }
[ "$(marca)" = "tipo=productiva catalogos=no_solicitados " ] && [ "$(sql 'SELECT COUNT(*) FROM fis_catalogo_version')" = 0 ] || falla "modo 1: debía quedar sin catálogos del SAT (marca: $(marca))"
pasa "modo 1: base limpia, tipo=productiva, catalogos=no_solicitados, sin catálogos del SAT"
des
echo "== Modo 2 (con catálogos del SAT)"
inst 2 "${NEGOCIO[@]}"; [ "$RC" -eq 0 ] || { tail -25 "$T/inst.txt"; falla "modo 2: salió con $RC"; }
[ "$(marca)" = "tipo=productiva catalogos=cargados " ] && [ "$(sql 'SELECT COUNT(*) FROM fis_catalogo_version')" = 1 ] || falla "modo 2: debía quedar con los catálogos cargados (marca: $(marca))"
pasa "modo 2: base limpia con los catálogos del SAT cargados"
des
echo "== SAT roto en el modo 2: salida 4 y reintento"
printf 'esto no es un zip' > "$R/catalogos/catalogos-sat.zip"; "$INSTALADOR/comun/huella.sh" "$R" --escribir > /dev/null
inst 2 "${NEGOCIO[@]}"
[ "$RC" -eq 4 ] && grep -q "CATÁLOGOS SAT PENDIENTES" "$T/inst.txt" && [ "$(marca)" = "tipo=productiva catalogos=pendientes " ] || { tail -25 "$T/inst.txt"; falla "SAT roto: debía salir con 4, avisar y dejar pendientes (rc=$RC, marca: $(marca))"; }
# El comando corre como el usuario del servicio: $T es privado (mktemp), así que el ZIP bueno va a un directorio que ese usuario pueda leer.
SAT_LEGIBLE="$(mktemp -d /tmp/sat-bueno.XXXXXX)"; chmod 755 "$SAT_LEGIBLE"; cp "$T/sat-bueno.zip" "$SAT_LEGIBLE/catalogos-sat.zip"; chmod 644 "$SAT_LEGIBLE/catalogos-sat.zip"
rc=0; "$CAR/comando.sh" cargar-catalogos-fiscales "$SAT_LEGIBLE/catalogos-sat.zip" > "$T/reintento.txt" 2>&1 || rc=$?
rm -rf "${SAT_LEGIBLE:?}"
[ "$rc" -eq 0 ] || { cat "$T/reintento.txt" >&2; falla "SAT roto: el reintento con el ZIP bueno falló (código $rc)"; }
[ "$(marca)" = "tipo=productiva catalogos=cargados " ] || falla "SAT roto: el reintento debía dejar los catálogos cargados"
pasa "SAT roto: instalada con aviso (4), pendientes y el reintento los deja cargados"
echo "== Terminó bien"
