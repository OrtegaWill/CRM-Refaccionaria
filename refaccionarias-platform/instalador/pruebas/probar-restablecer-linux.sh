#!/usr/bin/env bash
# IT-487 (DEC-257): pruebas de restablecer-limpia.sh con un MySQL, un servicio y un comando.sh SIMULADOS (guiones que anotan lo que reciben), para comprobar
# el orden y las barreras: marca demo, palabra exacta, respaldo verificado ANTES de borrar, solo la base configurada, marca final y recuperación.
# La prueba con un servidor real (AC-INS-257-12 a 15 de punta a punta) corre en la CI. Uso: sudo ./probar-restablecer-linux.sh
set -euo pipefail
AQUI="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
INSTALADOR="$(dirname "$AQUI")"
SCRIPT="$INSTALADOR/linux/restablecer-limpia.sh"
T="$(mktemp -d /tmp/claude-0/restablecer.XXXXXX 2> /dev/null || mktemp -d)"
trap 'rm -rf "${T:?}"' EXIT
falla() { echo "FALLA  $*" >&2; exit 1; }
pasa() { echo "PASA   $*"; }
[ "$(id -u)" -eq 0 ] || { echo "Use sudo." >&2; exit 1; }

# Paquete falso: el guion necesita lib/ junto a él.
P="$T/paquete"; mkdir -p "$P"; cp -a "$INSTALADOR/linux/lib" "$P/lib"; cp "$SCRIPT" "$P/restablecer-limpia.sh"; mkdir -p "$P/catalogos"; echo zip > "$P/catalogos/catalogos-sat.zip"
FAKE="$T/bin"; mkdir -p "$FAKE"
cat > "$FAKE/mysql" <<'F'
#!/usr/bin/env bash
printf '%s\n' "$*" >> "$LOG_MYSQL"
case "$*" in *"DROP DATABASE"*) echo "respaldos-al-borrar=$(ls "$CARPETA/respaldos-previos" 2> /dev/null | grep -c '\.respaldo$' || true)" >> "$LOG_MYSQL";; esac
exit 0
F
cat > "$FAKE/mysqldump" <<'F'
#!/usr/bin/env bash
[ ! -e "$T/dump-falla" ] || exit 1
echo "CREATE TABLE x (id int);"
[ -e "$T/dump-truncado" ] || echo "-- Dump completed on 2026-01-01"
F
printf '#!/usr/bin/env bash\necho "systemctl $*" >> "$LOG_SYS"\ncase "$1" in is-active) exit 3;; esac\nexit 0\n' > "$FAKE/systemctl"
printf '#!/usr/bin/env bash\necho "{\\"estado\\":\\"ok\\"}"\n' > "$FAKE/curl"
chmod +x "$FAKE"/*
export PATH="$FAKE:$PATH" T

nueva_instalacion() {  # tipo: deja una instalación simulada en $CARPETA con esa marca
  CARPETA="$T/inst"; rm -rf "${CARPETA:?}"; mkdir -p "$CARPETA/configuracion" "$CARPETA/secretos" "$CARPETA/pki" "$CARPETA/datos"
  printf 'BASE=demo_plataforma\nSERVICIO=svcprueba\nMYSQL_ANF=127.0.0.1\nMYSQL_PUERTO=3307\nPUERTO=8443\n' > "$CARPETA/configuracion/parametros-instalacion.env"
  printf 'claveprueba' > "$CARPETA/secretos/mysql-migracion.clave"; echo 1.0 > "$CARPETA/VERSION"
  printf '%s\n' "$1" > "$T/marca"; : > "$T/comando.log"; : > "$T/mysql.log"; : > "$T/sys.log"
  rm -f "$T/dump-falla" "$T/dump-truncado" "$T/migrar-falla" "$T/sat-falla"
  cat > "$CARPETA/comando.sh" <<'C'
#!/usr/bin/env bash
echo "$*" >> "$T/comando.log"
case "$1 ${2:-}" in
  "marca-instalacion leer") [ -s "$T/marca" ] || exit 1; cat "$T/marca";;
  "marca-instalacion fijar") printf 'tipo=%s\ncatalogos=%s\n' "$4" "$6" > "$T/marca";;
  "migrar "*|"migrar") [ ! -e "$T/migrar-falla" ] || { echo "migración rota" >&2; exit 1; };;
  "cargar-catalogos-fiscales "*) [ ! -e "$T/sat-falla" ] || { echo "zip dañado" >&2; exit 1; };;
esac
exit 0
C
  chmod +x "$CARPETA/comando.sh"
}
export LOG_MYSQL="$T/mysql.log" LOG_SYS="$T/sys.log"
correr() {  # argumentos: deja la salida en $T/s.txt y el código en RC
  RC=0; CARPETA="$CARPETA" "$P/restablecer-limpia.sh" --carpeta "$CARPETA" "$@" < /dev/null > "$T/s.txt" 2>&1 || RC=$?
}
sin_cambios() { [ ! -d "$CARPETA/respaldos-previos" ] && [ ! -e "$CARPETA/restablecer-en-curso" ] && ! grep -q DROP "$T/mysql.log" && ! grep -qE 'migrar|fijar' "$T/comando.log"; }
export CARPETA

echo "== AC-INS-257-10: solo sobre una base marcada demo"
for marca in "tipo=productiva
catalogos=cargados" "" "basura"; do
  nueva_instalacion "$marca"; correr --palabra RESTABLECER
  [ "$RC" -eq 3 ] || falla "AC-INS-257-10: con la marca '${marca%%$'\n'*}' debía salir con 3 y salió con $RC"
  sin_cambios || falla "AC-INS-257-10: se negó pero cambió algo (respaldo, base o marca)"
done
pasa "AC-INS-257-10: base productiva, sin marca o ilegible: salida 3 y nada cambia (ni respaldo)"

echo "== AC-INS-257-11: la palabra exacta"
for palabra in restablecer "RESTABLECER " " RESTABLECER" Restablecer "" SI; do
  nueva_instalacion $'tipo=demo\ncatalogos=cargados'; correr --palabra "$palabra"
  [ "$RC" -eq 3 ] || falla "AC-INS-257-11: la palabra '$palabra' debía salir con 3 y salió con $RC"
  sin_cambios || falla "AC-INS-257-11: la palabra '$palabra' se negó pero cambió algo"
done
nueva_instalacion $'tipo=demo\ncatalogos=cargados'; correr
[ "$RC" -eq 3 ] && grep -q -- "--palabra" "$T/s.txt" && sin_cambios || falla "AC-INS-257-11: sin terminal y sin --palabra debía salir con 3"
pasa "AC-INS-257-11: restablecer, 'RESTABLECER ', ' RESTABLECER', vacío o sin palabra: salida 3 y nada cambia"

echo "== AC-INS-257-13: si el respaldo falla o no se verifica, no se borra nada"
for caso in dump-falla dump-truncado; do
  nueva_instalacion $'tipo=demo\ncatalogos=cargados'; : > "$T/$caso"; correr --palabra RESTABLECER
  [ "$RC" -eq 1 ] || falla "AC-INS-257-13: con $caso debía salir con 1 y salió con $RC"
  ! grep -q DROP "$T/mysql.log" || falla "AC-INS-257-13: con $caso se borró la base"
  ! grep -qE 'migrar|fijar' "$T/comando.log" && [ ! -e "$CARPETA/restablecer-en-curso" ] || falla "AC-INS-257-13: con $caso siguió adelante"
  ! ls "$CARPETA/respaldos-previos" 2> /dev/null | grep -q '\.respaldo$' || falla "AC-INS-257-13: con $caso quedó un respaldo dado por bueno"
  grep -q "NO se borró nada" "$T/s.txt" || falla "AC-INS-257-13: con $caso el mensaje no dice que no se borró nada"
done
pasa "AC-INS-257-13: volcado fallido o respaldo sin verificar: salida 1, la base no se borra y no queda marca de restablecimiento"

echo "== AC-INS-257-12 y 14: base demo + palabra"
nueva_instalacion $'tipo=demo\ncatalogos=cargados'
CLAVE="$(openssl rand -hex 32)"; printf '%s' "$CLAVE" > "$CARPETA/secretos/respaldo.clave"
correr --palabra RESTABLECER --organizacion "Org prueba" --razon-social "Razon SA" --identificador-fiscal XAXX010101000 --sucursal-codigo S1 --sucursal-nombre Matriz \
  --zona-horaria America/Mexico_City --precios-con-impuesto si --admin-nombre-acceso admin --admin-nombre Admin
[ "$RC" -eq 0 ] || { cat "$T/s.txt"; falla "AC-INS-257-12: debía salir con 0 y salió con $RC"; }
R="$(ls "$CARPETA"/respaldos-previos/*.respaldo)"; [ -s "$R" ] || falla "AC-INS-257-12: no hay respaldo previo"
. "$P/lib/cifrado.sh"; mkdir "$T/ver"; abrir_respaldo "$R" "$CLAVE" "$T/ver" > /dev/null 2>&1 || falla "AC-INS-257-12: el respaldo previo no se puede abrir con la clave"
grep -q '^respaldos-al-borrar=1$' "$T/mysql.log" || falla "AC-INS-257-12: el respaldo verificado no existía cuando se borró la base"
[ "$(grep -c 'DROP DATABASE' "$T/mysql.log")" -eq 1 ] && grep -qF 'DROP DATABASE IF EXISTS `demo_plataforma`; CREATE DATABASE `demo_plataforma` ' "$T/mysql.log" \
  || falla "AC-INS-257-12: debía recrear solo la base configurada (demo_plataforma)"
secuencia="$(grep -oE '^(migrar|cargar-catalogos-fiscales|verificar-datos|marca-instalacion fijar|primera-configuracion)' "$T/comando.log" | tr '\n' ' ')"
[ "$secuencia" = "migrar cargar-catalogos-fiscales verificar-datos marca-instalacion fijar primera-configuracion " ] \
  || falla "AC-INS-257-12: orden de pasos inesperado: $secuencia"
[ "$(cat "$T/marca" | tr '\n' ' ')" = "tipo=productiva catalogos=cargados " ] || falla "AC-INS-257-12: la marca final debía ser productiva y cargados (es: $(tr '\n' ' ' < "$T/marca"))"
[ ! -e "$CARPETA/restablecer-en-curso" ] || falla "AC-INS-257-12: quedó la marca de restablecimiento en curso"
grep -q "primera-configuracion --organizacion Org prueba" "$T/comando.log" || falla "AC-INS-257-14: no corrió la primera configuración con los datos dados"
correr --palabra RESTABLECER
[ "$RC" -eq 3 ] && grep -q "marcada demo" "$T/s.txt" || falla "AC-INS-257-14: la segunda corrida debía negarse (ya productiva), salió con $RC"
pasa "AC-INS-257-12 y 14: respaldo verificable antes de borrar, solo la base configurada, migraciones, SAT, marca productiva/cargados, primera configuración; la segunda corrida se niega"

echo "== AC-INS-257-15: catálogos del SAT rotos"
nueva_instalacion $'tipo=demo\ncatalogos=cargados'; : > "$T/sat-falla"; correr --palabra RESTABLECER
[ "$RC" -eq 4 ] && grep -q "CATÁLOGOS SAT PENDIENTES" "$T/s.txt" || { cat "$T/s.txt"; falla "AC-INS-257-15: con el SAT roto debía salir con 4 y el aviso (salió con $RC)"; }
[ "$(tr '\n' ' ' < "$T/marca")" = "tipo=productiva catalogos=pendientes " ] || falla "AC-INS-257-15: la marca debía quedar productiva y pendientes"
pasa "AC-INS-257-15: SAT roto: termina con 4, productiva y catálogos pendientes, con el aviso y el comando para repetir"

echo "== Fallo intermedio: recuperable y repetible con el mismo respaldo"
nueva_instalacion $'tipo=demo\ncatalogos=cargados'; : > "$T/migrar-falla"; correr --palabra RESTABLECER
[ "$RC" -eq 1 ] && grep -q "recuperable" "$T/s.txt" && [ -e "$CARPETA/restablecer-en-curso" ] || falla "una migración rota después de borrar debía salir con 1, dejar la marca y decir que es recuperable (rc=$RC)"
rm -f "$T/migrar-falla"; : > "$T/comando.log"; correr --palabra RESTABLECER
[ "$RC" -eq 0 ] && [ "$(ls "$CARPETA"/respaldos-previos/*.respaldo | wc -l)" -eq 1 ] && [ ! -e "$CARPETA/restablecer-en-curso" ] || { cat "$T/s.txt"; falla "repetir debía terminar bien con el mismo respaldo (rc=$RC)"; }
[ "$(tr '\n' ' ' < "$T/marca")" = "tipo=productiva catalogos=cargados " ] || falla "al repetir la marca final debía ser productiva y cargados"
nueva_instalacion $'tipo=demo\ncatalogos=cargados'; : > "$T/migrar-falla"; correr --palabra RESTABLECER
correr --palabra restablecer
[ "$RC" -eq 3 ] || falla "repetir con la palabra mal escrita debía negarse (3), salió con $RC"
pasa "un fallo después de borrar deja la base recuperable: mensaje claro, el mismo respaldo y repetir con la palabra termina; la palabra se exige también al repetir"
echo "== Terminó bien"
