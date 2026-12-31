#!/usr/bin/env bash
# Prueba de punta a punta del respaldo programado y la restauración en Linux (IT-025; SPEC-INS-001 §2.1; criterios 1 a 6).
# Instala de verdad con un paquete, respalda, borra la instalación y restaura en un equipo limpio. Úsela solo en una máquina o contenedor
# de prueba (la integración continua usa el ejecutor de GitHub). Ninguna llave ni contraseña es literal: todas se generan al correr.
#
# Uso: sudo probar-respaldo-linux.sh --paquete P.tar.gz [--mysql instalar|existente] [--puerto 8444] [--mysql-puerto 3398] [--mysql-anfitrion H]
#      Con --mysql existente: PRUEBA_MYSQL_ADMIN_USUARIO y PLATAFORMA_MYSQL_ADMIN_CONTRASENA en el entorno (y PRUEBA_MYSQL_HOST_USUARIO='%').
set -euo pipefail
PAQUETE_TGZ=""; MODO=instalar; PUERTO=8444; CARPETA=/opt/prueba-respaldo; SERVICIO=prueba-respaldo; MYSQL_PUERTO=3398; MYSQL_ANF=127.0.0.1; PQ_MYSQL=""
while [ $# -gt 0 ]; do
  case "$1" in
    --paquete) PAQUETE_TGZ="$2";; --mysql) MODO="$2";; --puerto) PUERTO="$2";; --mysql-puerto) MYSQL_PUERTO="$2";; --mysql-anfitrion) MYSQL_ANF="$2";;
    --paquete-mysql) PQ_MYSQL="$2";;
    *) echo "Opción desconocida: $1" >&2; exit 2;;
  esac; shift 2
done
[ -f "$PAQUETE_TGZ" ] || { echo "Falta --paquete" >&2; exit 2; }
[ "$(id -u)" -eq 0 ] || { echo "Use sudo" >&2; exit 1; }
PAQUETE_TGZ="$(readlink -f "$PAQUETE_TGZ")"
BASE=prueba_respaldo
T="$(mktemp -d)"; chmod 755 "$T"
IP_PRUEBA="$(hostname -I 2>/dev/null | awk '{print $1}')"; IP_PRUEBA="${IP_PRUEBA:-127.0.0.1}"
NOMBRE_PRUEBA="servidor-respaldo.local"
CA="$CARPETA/pki/autoridad-local.crt"
D1="$T/disco-respaldos"; D_PEQUENO="$T/disco-pequeno"; D_RETENCION="$T/disco-retencion"; D_SALTO="$T/disco-salto"
SAMPLER_PID=0; PID_OCUPANTE=0

pasa() { echo "PASA   $*"; }
falla() { echo "FALLA  $*" >&2; journalctl -u "$SERVICIO.service" -n 20 --no-pager 2> /dev/null || true; tail -15 "$CARPETA/registro/respaldo.log" 2> /dev/null || true; exit 1; }
mysql_cnf() {  # archivo usuario clave
  printf '[client]\nhost=%s\nport=%s\nuser=%s\npassword=%s\n' "$MYSQL_ANF" "$MYSQL_PUERTO" "$2" "$3" > "$1"; chmod 600 "$1"
}
borrar_mysql_existente() {
  [ "$MODO" = existente ] || return 0
  local c; c="$(mktemp)"; mysql_cnf "$c" "$PRUEBA_MYSQL_ADMIN_USUARIO" "$PLATAFORMA_MYSQL_ADMIN_CONTRASENA"
  mysql --defaults-extra-file="$c" -e "DROP DATABASE IF EXISTS $BASE; DROP USER IF EXISTS 'plataforma_app'@'localhost'; DROP USER IF EXISTS 'plataforma_mig'@'localhost'; DROP USER IF EXISTS 'plataforma_mig'@'127.0.0.1'; DROP USER IF EXISTS 'plataforma_mig'@'%'; DROP USER IF EXISTS 'plataforma_mig'@'127.0.0.1'; DROP USER IF EXISTS 'plataforma_mig'@'%';" 2> /dev/null || true
  rm -f "$c"
}
limpiar() {
  set +e
  [ "$SAMPLER_PID" -gt 0 ] && kill "$SAMPLER_PID" 2> /dev/null
  [ "$PID_OCUPANTE" -gt 0 ] && kill "$PID_OCUPANTE" 2> /dev/null
  d="$(ls -d "$T"/v1/*/ 2> /dev/null | head -1)"
  [ -n "$d" ] && "$d/desinstalar.sh" --carpeta "$CARPETA" --nombre-servicio "$SERVICIO" --borrar-todo --confirmo-borrar-todo > /dev/null 2>&1
  borrar_mysql_existente
  for m in "$D1" "$D_PEQUENO" "$D_RETENCION" "$D_SALTO"; do mountpoint -q "$m" 2> /dev/null && { mount -o remount,rw "$m" 2> /dev/null; umount "$m"; }; done
  command -v ufw > /dev/null && ufw delete allow "$PUERTO/tcp" > /dev/null 2>&1
  rm -rf "$T"
}
trap limpiar EXIT

# IT-093: cuentas que ya existen y limpieza ante señales, contra el MySQL de la prueba (usa nombres propios y los borra).
if [ "$MODO" = existente ]; then
  PRUEBA_MYSQL_ANFITRION="$MYSQL_ANF" PRUEBA_MYSQL_PUERTO="$MYSQL_PUERTO" "$(dirname "$(readlink -f "$0")")/probar-existente-linux.sh" || falla "IT-093: ver arriba"
  PRUEBA_MYSQL_ANFITRION="$MYSQL_ANF" PRUEBA_MYSQL_PUERTO="$MYSQL_PUERTO" "$(dirname "$(readlink -f "$0")")/probar-base-incompleta-linux.sh" || falla "IT-1279: ver arriba"
fi

mkdir -p "$T/v1" "$D1" "$D_PEQUENO" "$D_RETENCION" "$D_SALTO"; tar -xzf "$PAQUETE_TGZ" -C "$T/v1"
V1="$(ls -d "$T"/v1/*/)"; V1="${V1%/}"
# Los "discos" de respaldo son sistemas de archivos propios (otro volumen que los datos).
mount -t tmpfs -o size=256m tmpfs "$D1"
mount -t tmpfs -o size=96k tmpfs "$D_PEQUENO"
mount -t tmpfs -o size=64m tmpfs "$D_RETENCION"
mount -t tmpfs -o size=64m tmpfs "$D_SALTO"

ARGS=(--modo 2 --sucursal-nombre "Sucursal de respaldo" --sucursal-codigo S1 --direccion "$NOMBRE_PRUEBA,$IP_PRUEBA" --puerto "$PUERTO" --carpeta "$CARPETA"
      --nombre-servicio "$SERVICIO" --base-datos "$BASE" --organizacion "Organizacion de prueba" --razon-social "Empresa de prueba SA" --identificador-fiscal "XAXX010101000"
      --moneda MXN --zona-horaria America/Mexico_City --precios-con-impuesto si --admin-nombre-acceso admin --admin-nombre "Administrador de prueba"
      --primera-pc-nombre "Caja de prueba" --primera-pc-tipo caja --mysql "$MODO" --mysql-puerto "$MYSQL_PUERTO")
RESTAURAR_EXTRA=(--mysql "$MODO" --mysql-puerto "$MYSQL_PUERTO")
[ "$MODO" = instalar ] && [ -n "$PQ_MYSQL" ] && { ARGS+=(--paquete-mysql "$PQ_MYSQL"); RESTAURAR_EXTRA+=(--paquete-mysql "$PQ_MYSQL"); }
if [ "$MODO" = existente ]; then
  ARGS+=(--mysql-anfitrion "$MYSQL_ANF" --mysql-admin-usuario "$PRUEBA_MYSQL_ADMIN_USUARIO")
  RESTAURAR_EXTRA+=(--mysql-anfitrion "$MYSQL_ANF" --mysql-admin-usuario "$PRUEBA_MYSQL_ADMIN_USUARIO")
  if [ -n "${PRUEBA_MYSQL_HOST_USUARIO:-}" ]; then ARGS+=(--mysql-host-usuario "$PRUEBA_MYSQL_HOST_USUARIO"); RESTAURAR_EXTRA+=(--mysql-host-usuario "$PRUEBA_MYSQL_HOST_USUARIO"); fi
fi
instalar() { local d="$1"; shift; ( cd "$d" && ./instalar.sh "${ARGS[@]}" "$@" ); }

consulta() {
  local c; c="$(mktemp)"; mysql_cnf "$c" plataforma_mig "$(cat "$CARPETA/secretos/mysql-migracion.clave")"
  mysql --defaults-extra-file="$c" -N "$BASE" -e "$1"; local r=$?; rm -f "$c"; return $r
}
volcado_tablas() {  # tablas... -> suma de verificación del contenido
  local c; c="$(mktemp)"; mysql_cnf "$c" plataforma_mig "$(cat "$CARPETA/secretos/mysql-migracion.clave")"
  mysqldump --defaults-extra-file="$c" --skip-comments --skip-extended-insert --no-tablespaces --set-gtid-purged=OFF "$BASE" "$@" | sha256sum | cut -d' ' -f1; rm -f "$c"
}
ultimo_respaldo() { ls -1 "$1"/plataforma-"$SERVICIO"-*.respaldo 2> /dev/null | LC_ALL=C sort | tail -1; }
total_respaldos() { ls -1 "$1"/plataforma-"$SERVICIO"-*.respaldo 2> /dev/null | wc -l; }
esperar_salud() { for _ in $(seq 1 40); do curl -fsS --cacert "$CARPETA/pki/autoridad-local.crt" "https://localhost:$PUERTO/api/v1/core/salud" 2> /dev/null | grep -q '"estado":"ok"' && return 0; sleep 1; done; return 1; }

# ---- Observador de la lista de procesos (criterio 6): guarda cada 20 ms los argumentos de todos los procesos, con control positivo.
echo "== Nombres de respaldo por código de sucursal (IT-027)"
nombre_suc() { ( . "$V1/lib/comun.sh"; sucursal_para_archivo "$1" ); }
SUC1="$(nombre_suc S1)"; SUC10="$(nombre_suc S10)"
# Valores calculados con otra implementación (Python): la parte legible más 8 hexadecimales del SHA-256 del código exacto; son los mismos en Windows.
declare -A ESPERADO=([S-1]=S_1_6636c92b [S.1]=S_1_dee438fb [S_1]=S_1_7f37d047 [S1]=S1_3696ad59 [S10]=S10_3d16e901 ["Ávila 2"]=_vila_2_557c35e2 ["Ñandú-3"]=_and_3_efd0ff60)
for codigo in "${!ESPERADO[@]}"; do
  [ "$(nombre_suc "$codigo")" = "${ESPERADO[$codigo]}" ] || falla "el código '$codigo' dio '$(nombre_suc "$codigo")' y se esperaba '${ESPERADO[$codigo]}'"
done
pasa "S-1, S.1 y S_1 dan nombres distintos, también con acentos, y son los mismos valores que en Windows"

echo "== Observador de procesos"
( set +e +o pipefail; while :; do cat /proc/[0-9]*/cmdline 2> /dev/null | tr '\0' ' ' >> "$T/procesos.txt"; echo >> "$T/procesos.txt"; sleep 0.01; done ) &
SAMPLER_PID=$!
bash -c 'sleep 2; :' control-observador-de-procesos &
sleep 1.5
grep -q 'control-observador-de-procesos' "$T/procesos.txt" || falla "el observador de procesos no ve los argumentos (control positivo)"
pasa "el observador de procesos ve los argumentos de un proceso corto (control positivo)"

echo "== Validaciones del destino (criterio 4)"
mkdir -p "$(dirname "$CARPETA")/disco-mismo-volumen"
salida="$(cd "$V1" && ./instalar.sh "${ARGS[@]}" --respaldo-destino "$(dirname "$CARPETA")/disco-mismo-volumen" 2>&1 || true)"
grep -q "mismo volumen" <<< "$salida" || falla "el destino en el mismo volumen no se rechazó: $salida"
[ ! -e "$CARPETA/VERSION" ] || falla "el rechazo dejó una instalación"
pasa "el destino en el mismo volumen que los datos se rechaza y no se instala nada"
rmdir "$(dirname "$CARPETA")/disco-mismo-volumen"
salida="$(cd "$V1" && ./instalar.sh "${ARGS[@]}" --respaldo-destino "$T/no-existe" 2>&1 || true)"
grep -q "no existe" <<< "$salida" || falla "el destino inexistente no se rechazó: $salida"
pasa "un destino que no existe se rechaza"

echo "== Instalación sin respaldo y luego se agrega (instalación existente)"
instalar "$V1" > "$T/salida1.txt" 2>&1 || { cat "$T/salida1.txt"; falla "la instalación falló"; }
CONTRASENA_ADMIN="$(grep -E 'Contraseña temporal: ' "$T/salida1.txt" | head -1 | sed 's/.*Contraseña temporal: //' | tr -d '[:space:]')"
[ -n "$CONTRASENA_ADMIN" ] || falla "no se obtuvo la contraseña temporal del administrador"
! systemctl list-unit-files "$SERVICIO-respaldo.timer" 2> /dev/null | grep -c "$SERVICIO-respaldo" > /dev/null || falla "una instalación sin --respaldo-destino programó respaldo"
consulta "CREATE TABLE core_prueba_respaldo (id INT PRIMARY KEY, texto VARCHAR(40)); INSERT INTO core_prueba_respaldo VALUES (1, 'dato del mostrador')" || falla "no se pudo crear la tabla de prueba"
mkdir -p "$CARPETA/archivos/adjuntos"; head -c 200000 /dev/urandom > "$CARPETA/archivos/adjuntos/factura.bin"
SUMA_ADJUNTO="$(sha256sum "$CARPETA/archivos/adjuntos/factura.bin" | cut -d' ' -f1)"
HUELLA_CA_ANTES="$(openssl x509 -in "$CA" -noout -fingerprint -sha256)"; cp "$CA" "$T/ca-original.crt"
HUELLA_MAESTRA="$(sha256sum "$CARPETA/secretos/datos-protegidos.clave" | cut -d' ' -f1)"

instalar "$V1" --respaldo-destino "$D1" --respaldo-hora 03:15 --respaldo-dias 14 > "$T/salida2.txt" 2>&1 || { cat "$T/salida2.txt"; falla "agregar el respaldo a la instalación existente falló"; }
cat "$T/salida2.txt" | tail -12
systemctl is-enabled --quiet "$SERVICIO-respaldo.timer" && systemctl is-active --quiet "$SERVICIO-respaldo.timer" || falla "el temporizador no quedó habilitado y activo"
grep -q 'OnCalendar=\*-\*-\* 03:15:00' "/etc/systemd/system/$SERVICIO-respaldo.timer" || falla "el temporizador no usa la hora pedida"
grep -q 'Persistent=true' "/etc/systemd/system/$SERVICIO-respaldo.timer" || falla "el temporizador no recupera un respaldo perdido por equipo apagado"
pasa "criterio 1 (Linux): el instalador agrega el respaldo diario (systemd) a una instalación existente, a la hora pedida"
[ "$(total_respaldos "$D1")" = 1 ] || falla "no hay exactamente un respaldo tras el primer respaldo"
PRIMER_RESPALDO="$(ultimo_respaldo "$D1")"
pasa "el primer respaldo quedó en el destino y pasó su verificación"
CLAVE_MOSTRADA="$(grep -A1 'CLAVE DE RECUPERACIÓN' "$T/salida2.txt" | tail -1 | tr -d ' -' | tr 'A-F' 'a-f')"
[[ "$CLAVE_MOSTRADA" =~ ^[0-9a-f]{64}$ ]] || falla "el instalador no mostró la clave de recuperación"
pasa "la clave de recuperación se mostró al instalar"

echo "== Reinstalar no repite la clave ni el respaldo"
instalar "$V1" --respaldo-destino "$D1" --respaldo-hora 03:15 --respaldo-dias 14 > "$T/salida3.txt" 2>&1 || { cat "$T/salida3.txt"; falla "la reinstalación falló"; }
! grep -q 'CLAVE DE RECUPERACIÓN' "$T/salida3.txt" && [ "$(total_respaldos "$D1")" = 1 ] || falla "la reinstalación mostró otra clave o hizo otro respaldo"
pasa "una reinstalación idéntica no vuelve a mostrar la clave ni respalda otra vez"
instalar "$V1" > "$T/salida3b.txt" 2>&1 || { cat "$T/salida3b.txt"; falla "R5: reinstalar sin las opciones de respaldo falló"; }
for esperado in "RESP_DESTINO=$D1" RESP_HORA=03:15 RESP_DIAS=14; do
  grep -qxF "$esperado" "$CARPETA/configuracion/parametros-instalacion.env" || falla "R5: al omitir las opciones de respaldo no se conservó $esperado"
done
! grep -q 'Sin --respaldo-destino\|CLAVE DE RECUPERACIÓN' "$T/salida3b.txt" && [ "$(total_respaldos "$D1")" = 1 ] || falla "R5: al omitir las opciones de respaldo la instalación no las conservó"
pasa "R5 (DEC-209): al omitir las opciones de respaldo se conservan las instaladas"

echo "== Cifrado y clave (criterio 2)"
# Los patrones van en archivos (-f): un secreto como argumento de grep se vería en la lista de procesos que esta misma prueba observa.
( umask 077; printf '%s\n' "$CLAVE_MOSTRADA" > "$T/patron-clave.txt" )
! grep -rqiF -f "$T/patron-clave.txt" "$D1" "$CARPETA/registro" || falla "la clave de recuperación aparece en el destino o en los registros"
journalctl --no-pager 2> /dev/null | grep -ciF -f "$T/patron-clave.txt" > /dev/null && falla "la clave de recuperación aparece en el registro del sistema"
! grep -aqE 'CREATE TABLE|plataforma_mig|BEGIN (RSA |)PRIVATE|core_sucursal' "$PRIMER_RESPALDO" || falla "el respaldo contiene texto legible"
pasa "la clave no queda en el destino ni en los registros y el respaldo no es legible"
CLAVE_OTRA="$(openssl rand -hex 32)"
PLATAFORMA_CLAVE_RECUPERACION="$CLAVE_OTRA" "$CARPETA/respaldo.sh" --verificar "$PRIMER_RESPALDO" > /dev/null 2>&1 && falla "se abrió un respaldo con otra clave"
PLATAFORMA_CLAVE_RECUPERACION="$CLAVE_MOSTRADA" "$CARPETA/respaldo.sh" --verificar "$PRIMER_RESPALDO" > "$T/ver.txt" 2>&1 || { cat "$T/ver.txt"; falla "el respaldo correcto no se verifica con su clave"; }
pasa "criterio 2: con su clave el respaldo se verifica; con otra no"

echo "== Respaldo manual, reporte al servidor y datos de prueba"
ANTES_USUARIOS="$(volcado_tablas core_usuario core_asignacion_rol core_sucursal core_empresa core_organizacion core_prueba_respaldo)"
"$CARPETA/respaldo.sh" > "$T/resp1.txt" 2>&1 || { cat "$T/resp1.txt"; falla "el respaldo manual falló"; }
[ "$(total_respaldos "$D1")" = 2 ] || falla "no se creó el segundo respaldo"
RESPALDO_RESTAURAR="$(ultimo_respaldo "$D1")"
cp "$RESPALDO_RESTAURAR" "$T/para-restaurar.respaldo"
grep -q "Respaldo correcto" "$CARPETA/registro/respaldo.log" || falla "el registro no anota el respaldo correcto"
pasa "el respaldo manual quedó en el destino y en el registro"

# Contrato con el servidor (IT-023): el servidor real puede no traer aún "registrar-respaldo"; se prueba el contrato con un doble
# declarado y, si el servidor lo trae, también contra el real.
echo "== Contrato registrar-respaldo"
real_rc=0; timeout 120 "$CARPETA/comando.sh" registrar-respaldo --resultado correcto --inicio 2026-01-01T00:00:00Z --fin 2026-01-01T00:01:00Z --detalle "prueba del contrato" > "$T/real.txt" 2>&1 || real_rc=$?
# Un servidor sin la orden la trata como arranque del anfitrión: choca con el servicio en marcha (código 134) o la reconoce como desconocida.
if grep -q "Comando desconocido" "$T/real.txt" || [ "$real_rc" = 134 ] || [ "$real_rc" = 124 ]; then
  echo "PENDIENTE (no verificado): el servidor de esta rama no trae 'registrar-respaldo' (lo agrega IT-023); la integración con el servidor real queda por verificar."
  [ -s "$CARPETA/registro/respaldo-pendiente.txt" ] || falla "con el servidor sin la orden, el resultado debía quedar pendiente"
  pasa "si el servidor no registra el resultado, el respaldo sigue siendo correcto y el resultado queda pendiente para reintentar"
else
  [ "$real_rc" = 0 ] || { cat "$T/real.txt"; falla "el servidor real rechazó registrar-respaldo (código $real_rc)"; }
  pasa "el servidor real aceptó registrar-respaldo y salió con 0"
  [ "$(consulta "SELECT COUNT(*) FROM core_tarea_ejecucion WHERE tarea='respaldo'")" -ge 1 ] || falla "el servidor real no guardó la ejecución de la tarea respaldo"
  pasa "el servidor real guardó la ejecución de la tarea respaldo"
fi
cp "$CARPETA/comando.sh" "$T/comando.real.sh"
cat > "$CARPETA/comando.sh" <<DOBLE
#!/usr/bin/env bash
# Doble de prueba: anota los argumentos que el respaldo manda a la orden del servidor.
printf '%s\n' "\$*" >> "$T/registro-de-llamadas.txt"
exit 0
DOBLE
chmod 700 "$CARPETA/comando.sh"
"$CARPETA/respaldo.sh" > /dev/null 2>&1 || falla "el respaldo con el doble falló"
llamada="$(tail -1 "$T/registro-de-llamadas.txt")"
[[ "$llamada" =~ ^registrar-respaldo\ --resultado\ correcto\ --inicio\ [0-9]{4}-[0-9]{2}-[0-9]{2}T[0-9:]{8}Z\ --fin\ [0-9]{4}-[0-9]{2}-[0-9]{2}T[0-9:]{8}Z\ --detalle\  ]] || falla "la llamada no cumple el contrato: $llamada"
[ ! -s "$CARPETA/registro/respaldo-pendiente.txt" ] || falla "el pendiente no se reintentó al haber servidor"
pasa "el respaldo informa 'registrar-respaldo --resultado correcto --inicio <ISO> --fin <ISO> --detalle …' y reintenta lo pendiente"
D1_TOTAL="$(total_respaldos "$D1")"

echo "== Respaldo con una actualización sin resolver (IT-300, H3)"
: > "$CARPETA/actualizacion-en-curso"
if "$CARPETA/respaldo.sh" > "$T/marca.txt" 2>&1; then falla "H3: con la marca de actualización el respaldo terminó bien"; fi
rm -f "$CARPETA/actualizacion-en-curso"
[ "$(total_respaldos "$D1")" = "$D1_TOTAL" ] || falla "H3: con la marca cambiaron los respaldos del destino"
grep -q 'H3: ' "$T/marca.txt" && [[ "$(tail -1 "$T/registro-de-llamadas.txt")" == *"--resultado fallido"* ]] || falla "H3: no se informó como fallido"
pasa "H3: con una actualización sin resolver el respaldo falla y no escribe ni borra"

echo "== Respaldo fallido: destino de solo lectura (criterio 4)"
mount -o remount,ro "$D1"
if "$CARPETA/respaldo.sh" > "$T/ro.txt" 2>&1; then falla "el respaldo en un destino de solo lectura terminó bien"; fi
mount -o remount,rw "$D1"
[ "$(total_respaldos "$D1")" = "$D1_TOTAL" ] || falla "un respaldo fallido cambió los respaldos del destino"
llamada="$(tail -1 "$T/registro-de-llamadas.txt")"
[[ "$llamada" == *"--resultado fallido"* ]] || falla "el fallo no se informó como fallido: $llamada"
pasa "criterio 4: el destino que no admite escritura se registra como fallido y no borra nada"
rmdir "$D_PEQUENO" 2> /dev/null || true
umount "$D_RETENCION"; rm -rf "$D_RETENCION"
sed -i "s|^DESTINO=.*|DESTINO=$D_RETENCION|" "$CARPETA/configuracion/respaldo.conf"
if "$CARPETA/respaldo.sh" > "$T/nd.txt" 2>&1; then falla "con el destino desaparecido terminó bien"; fi
grep -q "no está disponible" "$T/nd.txt" && [[ "$(tail -1 "$T/registro-de-llamadas.txt")" == *"--resultado fallido"* ]] || falla "el destino no disponible no se informó como fallido"
pasa "criterio 4: el destino no disponible se registra como fallido"
sed -i "s|^DESTINO=.*|DESTINO=$D1|" "$CARPETA/configuracion/respaldo.conf"
# Un destino que parece estar (la carpeta quedó en el disco de los datos): se rechaza como mismo volumen.
mkdir -p "$T/carpeta-del-mismo-disco"; sed -i "s|^DESTINO=.*|DESTINO=$T/carpeta-del-mismo-disco|" "$CARPETA/configuracion/respaldo.conf"
if "$CARPETA/respaldo.sh" > "$T/mv.txt" 2>&1; then falla "el destino del mismo volumen se aceptó en la ejecución programada"; fi
grep -q "mismo volumen" "$T/mv.txt" || falla "no explicó el mismo volumen"
[ -z "$(ls -A "$T/carpeta-del-mismo-disco")" ] || falla "escribió en el mismo volumen"
pasa "criterio 4: si el destino queda en el mismo volumen que los datos, la ejecución programada también se niega"
sed -i "s|^DESTINO=.*|DESTINO=$D1|" "$CARPETA/configuracion/respaldo.conf"

echo "== Respaldo alterado o truncado (criterio 3)"
tam="$(stat -c %s "$RESPALDO_RESTAURAR")"
head -c $((tam / 2)) "$RESPALDO_RESTAURAR" > "$T/truncado.respaldo"
head -c $((tam - 1)) "$RESPALDO_RESTAURAR" > "$T/truncado1.respaldo"
# Cambia el byte por otro distinto (XOR 0x5a, como en Windows): escribir un valor fijo no altera nada 1 de cada 256 veces.
alterar_byte() {
  local valor
  valor="$(od -An -tu1 -j "$2" -N 1 "$1" | tr -d '[:space:]')"
  printf '%b' "\\x$(printf '%02x' $((valor ^ 0x5a)))" | dd of="$1" bs=1 seek="$2" conv=notrunc 2> /dev/null
}
cp "$RESPALDO_RESTAURAR" "$T/alterado.respaldo"; alterar_byte "$T/alterado.respaldo" $((tam / 2))
cp "$RESPALDO_RESTAURAR" "$T/alterado-etiqueta.respaldo"; alterar_byte "$T/alterado-etiqueta.respaldo" $((tam - 5))
for malo in truncado truncado1 alterado alterado-etiqueta; do
  if PLATAFORMA_CLAVE_RECUPERACION="$CLAVE_MOSTRADA" "$CARPETA/respaldo.sh" --verificar "$T/$malo.respaldo" > /dev/null 2>&1; then falla "el respaldo $malo se dio por válido"; fi
done
pasa "criterio 3: un respaldo truncado (a la mitad o por un byte) o alterado (en el contenido o en la etiqueta) no pasa la verificación"
# La etiqueta cubre encabezado, sal y texto: alterar cada parte por separado debe fallar EN LA ETIQUETA, con su mensaje, no después al descifrar.
for parte in encabezado:3 sal:10 texto:$((tam / 2)); do
  cp "$RESPALDO_RESTAURAR" "$T/alt-${parte%:*}.respaldo"; alterar_byte "$T/alt-${parte%:*}.respaldo" "${parte##*:}"
  salida="$(PLATAFORMA_CLAVE_RECUPERACION="$CLAVE_MOSTRADA" "$CARPETA/respaldo.sh" --verificar "$T/alt-${parte%:*}.respaldo" 2>&1 || true)"
  grep -q 'etiqueta de autenticación' <<< "$salida" || falla "alterar el ${parte%:*} no falló en la etiqueta: $salida"
done
pasa "criterio 3: alterar por separado el encabezado, la sal y el texto falla en la etiqueta de autenticación, con su mensaje"
# Vector fijo con entradas ficticias, calculado con otra implementación (PBKDF2, HMAC y AES de Python y OpenSSL con llave e IV explícitos):
# fija el formato y la separación de llaves. La clave se deriva de un texto evidente; no hay ningún secreto literal.
VECTOR="53616c7465645f5f01020304050607087ff08acd6b99578dc1db1a7bcbeaad068d1ba3eac96491aa553acb64dad9cb8ed5518e15efd47286dcfa96b84faf16e5f9087a775f23671c47c610da0df0627a74bac1c20ca1be64e13d1cfcf10098f1"
CLAVE_VECTOR="$(printf '%s' 'clave-ficticia-solo-para-el-vector-de-prueba' | sha256sum | cut -d' ' -f1)"
( . "$V1/lib/cifrado.sh"
  hex_a_binario "$VECTOR" > "$T/vector.respaldo"
  descifrar_archivo "$T/vector.respaldo" "$T/vector.txt" "$CLAVE_VECTOR" || exit 1
  [ "$(cat "$T/vector.txt")" = "contenido ficticio del vector de prueba" ] || exit 2
  # La llave de la etiqueta es HMAC(clave, texto fijo), distinta de la clave y de la contraseña de AES: se compara con el HMAC de OpenSSL.
  esperada="$(printf '%s' 'plataforma-respaldo-etiqueta-v1' | openssl dgst -sha256 -mac HMAC -macopt "hexkey:$CLAVE_VECTOR" -r | cut -d' ' -f1)"
  [ "$(llave_etiqueta "$CLAVE_VECTOR")" = "$esperada" ] && [ "$esperada" != "$CLAVE_VECTOR" ] || exit 3 ) || falla "el vector fijo no se descifra como espera el formato (código $?)"
pasa "criterio 2: el vector fijo calculado con otra implementación se descifra y la llave de la etiqueta es HMAC(clave, texto fijo), separada de la clave"
# Un respaldo que se escribe incompleto (disco lleno) se informa como fallido, no deja basura y no borra respaldos viejos (nunca el último correcto).
for v in 100 50; do : > "$D_PEQUENO/plataforma-$SERVICIO-$SUC1-$(date -u -d "-$v days" +%Y%m%d-%H%M%S).respaldo"; done
sed -i "s|^DESTINO=.*|DESTINO=$D_PEQUENO|" "$CARPETA/configuracion/respaldo.conf"
if "$CARPETA/respaldo.sh" > "$T/lleno.txt" 2>&1; then falla "el respaldo en un disco lleno terminó bien"; fi
[[ "$(tail -1 "$T/registro-de-llamadas.txt")" == *"--resultado fallido"* ]] || falla "el disco lleno no se informó como fallido"
[ "$(total_respaldos "$D_PEQUENO")" = 2 ] || falla "un respaldo fallido borró respaldos del destino (nunca se borra el último correcto)"
[ -z "$(find "$D_PEQUENO" -name '*.parcial')" ] || falla "quedó un archivo parcial"
pasa "criterio 3 y 5: el respaldo incompleto se registra como fallido, no deja parciales y no borra el último correcto aunque sea más viejo que la conservación"

echo "== Conservación de 14 días, mínimo de 7, por servicio y sucursal (criterio 5)"
mkdir -p "$D_RETENCION"; mount -t tmpfs -o size=64m tmpfs "$D_RETENCION"   # el "disco" se desmontó en la prueba del destino que desaparece
nombre_viejo() { echo "plataforma-$1-$2-$(date -u -d "-$3 days -$4 hours" +%Y%m%d-%H%M%S).respaldo"; }
declare -A VIEJO=()   # los nombres se calculan una sola vez: la hora cambia entre una comprobación y la siguiente
# S1 (esta sucursal): 5 de más de 14 días y 3 recientes; con el nuevo son 9: se quedan los 7 más recientes (3 viejos de 15, 20 y 30 días).
for v in 40 35 30 20 15; do VIEJO[$v]="$(nombre_viejo "$SERVICIO" "$SUC1" $v 0)"; echo x > "$D_RETENCION/${VIEJO[$v]}"; done
for v in 13 5 1; do VIEJO[$v]="$(nombre_viejo "$SERVICIO" "$SUC1" $v 1)"; echo x > "$D_RETENCION/${VIEJO[$v]}"; done
# Ajenos que comparten destino y NO se tocan: otra sucursal con un código que empieza igual (S10), otro servicio que empieza igual y un archivo cualquiera.
AJENOS=()
for v in 60 50 45; do AJENOS+=("$(nombre_viejo "$SERVICIO" "$SUC10" $v 0)" "$(nombre_viejo "$SERVICIO-norte" "$SUC1" $v 0)"); done
for f in "${AJENOS[@]}"; do echo x > "$D_RETENCION/$f"; done
echo x > "$D_RETENCION/otro-archivo-del-usuario.txt"
sed -i "s|^DESTINO=.*|DESTINO=$D_RETENCION|" "$CARPETA/configuracion/respaldo.conf"
"$CARPETA/respaldo.sh" > "$T/ret.txt" 2>&1 || { cat "$T/ret.txt"; falla "el respaldo con conservación falló"; }
propios="$(find "$D_RETENCION" -maxdepth 1 -name "plataforma-$SERVICIO-$SUC1-*.respaldo" | wc -l)"
[ "$propios" = 7 ] || { ls "$D_RETENCION"; falla "la conservación no dejó los 7 más recientes de S1 (quedaron $propios)"; }
for v in 40 35; do [ ! -e "$D_RETENCION/${VIEJO[$v]}" ] || falla "no se borró el de $v días, que no está entre los 7 más recientes"; done
for v in 30 20 15 13 5 1; do [ -e "$D_RETENCION/${VIEJO[$v]}" ] || falla "se borró el de $v días, que está entre los 7 más recientes"; done
for f in "${AJENOS[@]}" otro-archivo-del-usuario.txt; do [ -e "$D_RETENCION/$f" ] || falla "se tocó $f, que es de otra sucursal, de otro servicio o no es un respaldo"; done
pasa "criterio 5: se borran los de más de 14 días solo si no son de los 7 más recientes; S10, otro servicio de nombre parecido y los archivos ajenos no se tocan"
# Salto del reloj hacia adelante: todos los respaldos parecen viejos; aun así quedan los 7 más recientes.
for v in 29 28 27 26 25 24 23 22 21 20; do echo x > "$D_SALTO/$(nombre_viejo "$SERVICIO" "$SUC1" $v 0)"; done
sed -i "s|^DESTINO=.*|DESTINO=$D_SALTO|" "$CARPETA/configuracion/respaldo.conf"
"$CARPETA/respaldo.sh" > "$T/salto.txt" 2>&1 || { cat "$T/salto.txt"; falla "el respaldo con salto de reloj falló"; }
[ "$(total_respaldos "$D_SALTO")" = 7 ] || { ls "$D_SALTO"; falla "con todos los respaldos viejos no quedaron exactamente los 7 más recientes"; }
pasa "criterio 5: aunque todos pasen de 14 días (salto del reloj), quedan siempre los 7 más recientes"
sed -i "s|^DESTINO=.*|DESTINO=$D1|" "$CARPETA/configuracion/respaldo.conf"

echo "== Actualizar con el respaldo en curso, guiones nuevos, restos en claro y temporales"
# Restos en claro de un corte de luz: el siguiente respaldo los borra.
mkdir -p "$CARPETA/datos/respaldo.AbC123"; echo secreto-de-prueba > "$CARPETA/datos/respaldo.AbC123/clave.txt"
"$CARPETA/respaldo.sh" > /dev/null 2>&1 || falla "el respaldo tras un corte falló"
[ ! -e "$CARPETA/datos/respaldo.AbC123" ] || falla "el respaldo no borró los restos en claro de un corte"
pasa "al iniciar, el respaldo borra los temporales en claro que dejó un corte (con el candado tomado)"
# El instalador espera el candado del respaldo (acotado) y reemplaza los guiones con un archivo nuevo.
echo '# marca de prueba' >> "$CARPETA/respaldo.sh"
exec 7< "$CARPETA/respaldo.sh"
( exec 9> "$CARPETA/datos/respaldo.lock"; flock 9; sleep 8 ) &
PID_CANDADO=$!
sleep 1; inicio_espera="$(date +%s)"
instalar "$V1" --respaldo-destino "$D1" --respaldo-hora 03:15 --respaldo-dias 14 > "$T/lock.txt" 2>&1 || { cat "$T/lock.txt"; falla "la reinstalación con el candado tomado falló"; }
espera=$(( $(date +%s) - inicio_espera )); wait "$PID_CANDADO"
[ "$espera" -ge 5 ] || falla "el instalador no esperó el candado del respaldo (tardó $espera s)"
pasa "actualizar espera a que termine el respaldo en curso (esperó $espera s) en lugar de pisarlo"
grep -q 'marca de prueba' /proc/self/fd/7 && ! grep -q 'marca de prueba' "$CARPETA/respaldo.sh" || falla "el guion no se reemplazó con un archivo nuevo (se escribió sobre el mismo)"
exec 7<&-
pasa "los guiones del respaldo se reemplazan con archivo nuevo y mv: quien tenía abierto el anterior sigue viendo el suyo completo"
# Una falla de openssl a la mitad no deja la contraseña del certificado en disco.
mkdir -p "$T/falso"; printf '#!/bin/sh\ncase " $* " in *" pkcs12 "*) exit 1;; esac\nexec %s "$@"\n' "$(command -v openssl)" > "$T/falso/openssl"; chmod 755 "$T/falso/openssl"
rm -f "$CARPETA/pki/servidor.pfx"
if ( cd "$V1" && PATH="$T/falso:$PATH" ./instalar.sh "${ARGS[@]}" --respaldo-destino "$D1" --respaldo-hora 03:15 --respaldo-dias 14 > "$T/pfx.txt" 2>&1 ); then falla "el instalador terminó bien con openssl roto"; fi
[ ! -e "$CARPETA/pki/.pfx.clave" ] && [ ! -e "$CARPETA/pki/.servidor.key" ] || falla "quedó la contraseña del certificado o su llave privada en disco tras fallar openssl"
instalar "$V1" --respaldo-destino "$D1" --respaldo-hora 03:15 --respaldo-dias 14 > /dev/null 2>&1 || falla "no se pudo recuperar la instalación tras la prueba de openssl roto"
pasa "si openssl falla a la mitad, no queda la contraseña del certificado ni su llave en disco, y se puede repetir"
sed -i "s|^DESTINO=.*|DESTINO=$D1|" "$CARPETA/configuracion/respaldo.conf"

echo "== Restauración del contrato real y restauración en un equipo limpio (criterio 1)"
cp "$T/comando.real.sh" "$CARPETA/comando.sh"; chmod 700 "$CARPETA/comando.sh"
# Registrar de nuevo el respaldo bueno que se restaura (el último del destino principal) con su estado actual.
DESPUES_CONSULTA="$ANTES_USUARIOS"
"$V1/desinstalar.sh" --carpeta "$CARPETA" --nombre-servicio "$SERVICIO" --borrar-todo --confirmo-borrar-todo > /dev/null 2>&1 || falla "no se pudo borrar la instalación para restaurar en limpio"
borrar_mysql_existente
[ ! -e "$CARPETA" ] && ! systemctl list-unit-files 2> /dev/null | grep -c "^$SERVICIO" > /dev/null || falla "el equipo no quedó limpio"
pasa "equipo limpio: sin carpeta, sin servicios, sin temporizador, sin base"
# Clave equivocada: no se restaura y no deja nada.
if PLATAFORMA_CLAVE_RECUPERACION="$CLAVE_OTRA" "$V1/restaurar.sh" --respaldo "$T/para-restaurar.respaldo" --carpeta "$CARPETA" > "$T/mala-clave.txt" 2>&1; then falla "se restauró con otra clave"; fi
[ ! -e "$CARPETA/VERSION" ] && [ ! -d "$CARPETA/secretos" ] || falla "la restauración con otra clave dejó rastros"
pasa "criterio 2: sin la clave correcta no se restaura y no queda nada"
if PLATAFORMA_CLAVE_RECUPERACION="$CLAVE_MOSTRADA" "$V1/restaurar.sh" --respaldo "$T/alterado.respaldo" --carpeta "$CARPETA" > "$T/alt-rest.txt" 2>&1; then falla "se restauró un respaldo alterado"; fi
[ ! -e "$CARPETA/VERSION" ] || falla "restaurar un respaldo alterado dejó una instalación"
pasa "criterio 3: restaurar un respaldo alterado se niega"

# Una base con datos previos (solo con --mysql existente) no se toca: ni con tablas ni con solo una rutina.
restaurar_con() {  # paquete [opciones extra]: restaura el respaldo de la prueba con la clave buena
  local paquete="$1"; shift
  PLATAFORMA_CLAVE_RECUPERACION="$CLAVE_MOSTRADA" "$paquete/restaurar.sh" --respaldo "$T/para-restaurar.respaldo" --carpeta "$CARPETA" --respaldo-destino "$D1" "${RESTAURAR_EXTRA[@]}" --puerto "$PUERTO" "$@"
}
if [ "$MODO" = existente ]; then
  CNF_ADMIN="$T/admin.cnf"; mysql_cnf "$CNF_ADMIN" "$PRUEBA_MYSQL_ADMIN_USUARIO" "$PLATAFORMA_MYSQL_ADMIN_CONTRASENA"
  huella_base() { mysqldump --defaults-extra-file="$CNF_ADMIN" --skip-comments --routines --triggers --events --no-tablespaces --set-gtid-purged=OFF "$BASE" | sha256sum | cut -d' ' -f1; }
  for previo in "con tablas:CREATE TABLE datos_previos (id INT PRIMARY KEY, nota VARCHAR(30)); INSERT INTO datos_previos VALUES (1, 'datos de otro sistema')" \
                "solo con una rutina:CREATE PROCEDURE rutina_previa() SELECT 1" \
                "solo con un evento:CREATE EVENT evento_previo ON SCHEDULE EVERY 1 YEAR DO SELECT 1"; do
    mysql --defaults-extra-file="$CNF_ADMIN" -e "DROP DATABASE IF EXISTS $BASE; CREATE DATABASE $BASE CHARACTER SET utf8mb4; USE $BASE; ${previo#*:}" || falla "no se pudo preparar la base ${previo%%:*}"
    antes="$(huella_base)"
    if restaurar_con "$V1" > "$T/previa-base.txt" 2>&1; then falla "se restauró encima de una base ${previo%%:*}"; fi
    grep -q 'no está vacía' "$T/previa-base.txt" || falla "la negativa no dijo que la base no está vacía (${previo%%:*}): $(tail -3 "$T/previa-base.txt")"
    [ "$(huella_base)" = "$antes" ] || falla "la base ${previo%%:*} cambió tras la restauración negada"
    [ ! -e "$CARPETA" ] || falla "la restauración negada (${previo%%:*}) dejó la carpeta"
    pasa "una base ${previo%%:*} se niega sin tocarla (volcado completo idéntico antes y después) y no deja rastros"
  done
  borrar_mysql_existente
else
  echo "NO APLICA en modo 'instalar': la base es la propia de la instalación y vive dentro de la carpeta; los dos caminos con --mysql existente corren en la matriz 'existente'."
fi
# Un paquete más viejo que el respaldo se niega antes de tocar nada.
cp -a "$V1" "$T/paquete-viejo"; echo 0.0.0 > "$T/paquete-viejo/VERSION"; "$(dirname "${BASH_SOURCE[0]}")/../comun/huella.sh" "$T/paquete-viejo" --escribir > /dev/null
if PLATAFORMA_CLAVE_RECUPERACION="$CLAVE_MOSTRADA" "$T/paquete-viejo/restaurar.sh" --respaldo "$T/para-restaurar.respaldo" --carpeta "$CARPETA" > "$T/vieja.txt" 2>&1; then falla "se restauró con un paquete más viejo que el respaldo"; fi
grep -q 'más vieja' "$T/vieja.txt" && [ ! -e "$CARPETA" ] || falla "el paquete viejo no se negó antes de tocar nada: $(tail -3 "$T/vieja.txt")"
pasa "restaurar con un paquete más viejo que el respaldo se niega, antes de tocar nada"
# Nunca toca una instalación previa.
mkdir -p "$CARPETA"; echo previa > "$CARPETA/marca-previa.txt"; echo 9.9.9 > "$CARPETA/VERSION"
if PLATAFORMA_CLAVE_RECUPERACION="$CLAVE_MOSTRADA" "$V1/restaurar.sh" --respaldo "$T/para-restaurar.respaldo" --carpeta "$CARPETA" > "$T/previa.txt" 2>&1; then falla "se restauró encima de una instalación previa"; fi
[ "$(cat "$CARPETA/marca-previa.txt")" = previa ] && [ "$(cat "$CARPETA/VERSION")" = 9.9.9 ] && [ "$(ls "$CARPETA" | wc -l)" = 2 ] || falla "la restauración tocó la carpeta de una instalación previa"
rm -rf "$CARPETA"
pasa "una carpeta con contenido (instalación previa) se niega y queda intacta"
# Una restauración que falla a la mitad (puerto ocupado) limpia lo que creó y se puede repetir.
python3 -c "import socket,time; s=socket.socket(); s.setsockopt(socket.SOL_SOCKET, socket.SO_REUSEADDR,1); s.bind(('0.0.0.0',$PUERTO)); s.listen(); time.sleep(120)" &
PID_OCUPANTE=$!; sleep 1
if PLATAFORMA_CLAVE_RECUPERACION="$CLAVE_MOSTRADA" "$V1/restaurar.sh" --respaldo "$T/para-restaurar.respaldo" --carpeta "$CARPETA" --respaldo-destino "$D1" "${RESTAURAR_EXTRA[@]}" --puerto "$PUERTO" > "$T/a-medias.txt" 2>&1; then falla "la restauración con el puerto ocupado terminó bien"; fi
kill "$PID_OCUPANTE" 2> /dev/null; PID_OCUPANTE=0
grep -q 'ocupado' "$T/a-medias.txt" || falla "la falla no fue por el puerto ocupado: $(tail -3 "$T/a-medias.txt")"
[ ! -e "$CARPETA" ] && ! systemctl list-unit-files 2> /dev/null | grep -c "^$SERVICIO" > /dev/null || falla "la restauración fallida dejó rastros (carpeta o servicios)"
pasa "una restauración que falla a la mitad limpia lo que creó; se repite en seguida"

# Una falla DESPUÉS de cargar la base (una migración rota): la base queda vacía, la carpeta limpia y la restauración se repite con éxito.
variante_roto() {  # destino versión archivo=contenido...
  local destino="$1" version="$2"; shift 2
  cp -a "$V1" "$destino"; echo "$version" > "$destino/VERSION"
  local par; for par in "$@"; do printf '%s\n' "${par#*=}" > "$destino/migraciones/core/${par%%=*}"; done
  "$(dirname "${BASH_SOURCE[0]}")/../comun/huella.sh" "$destino" --escribir > /dev/null
}
cuenta_objetos_base() { mysql --defaults-extra-file="$CNF_ADMIN" -N -e "SELECT (SELECT COUNT(*) FROM information_schema.tables WHERE table_schema='$BASE') + (SELECT COUNT(*) FROM information_schema.routines WHERE routine_schema='$BASE')"; }
VER_RESPALDO="$(cat "$V1/VERSION")"
variante_roto "$T/paquete-roto" "$VER_RESPALDO-c" "9003_prueba_falla.sql=ESTO NO ES SQL;"
if restaurar_con "$T/paquete-roto" > "$T/tras-carga.txt" 2>&1; then falla "la restauración con una migración rota terminó bien"; fi
grep -q 'Cargando la base de datos del respaldo' "$T/tras-carga.txt" || falla "la falla no ocurrió después de cargar la base: $(tail -3 "$T/tras-carga.txt")"
[ ! -e "$CARPETA" ] && ! systemctl list-unit-files 2> /dev/null | grep -c "^$SERVICIO" > /dev/null || falla "la restauración fallida tras cargar la base dejó rastros"
if [ "$MODO" = existente ]; then [ "$(cuenta_objetos_base)" = 0 ] || falla "la base quedó con datos tras fallar la restauración (debía quedar vacía)"; fi
pasa "una falla después de cargar la base la deja vacía (en MySQL existente se comprueba en el servidor), limpia la carpeta y deja repetir"
# Falla en la comprobación final: el mensaje dice qué quedó en la base y cómo seguir; seguirlo funciona.
variante_roto "$T/paquete-sin-sucursal" "$VER_RESPALDO-d" "9004_vacia_sucursales.sql=SET FOREIGN_KEY_CHECKS=0; DELETE FROM core_sucursal;"
if restaurar_con "$T/paquete-sin-sucursal" > "$T/final.txt" 2>&1; then falla "la comprobación final no falló con la base sin sucursales"; fi
grep -q 'no tiene sucursales' "$T/final.txt" && grep -q 'Nada se borró por su cuenta' "$T/final.txt" && grep -q 'desinstalar.sh' "$T/final.txt" || falla "el mensaje de la comprobación final no dice qué quedó ni cómo seguir: $(tail -8 "$T/final.txt")"
if [ "$MODO" = existente ]; then grep -q "base '$BASE' del MySQL existente" "$T/final.txt" && grep -q 'DROP DATABASE' "$T/final.txt" || falla "con MySQL existente el mensaje no dice qué quedó en la base ni cómo vaciarla"; fi
pasa "si falla la comprobación final el mensaje dice qué quedó en la base y cómo seguir"
"$V1/desinstalar.sh" --carpeta "$CARPETA" --nombre-servicio "$SERVICIO" --borrar-todo --confirmo-borrar-todo > /dev/null 2>&1 || falla "no se pudo seguir el paso 1 del mensaje (desinstalar)"
borrar_mysql_existente
pasa "se siguen los pasos del mensaje (desinstalar y vaciar la base) y queda el equipo limpio para repetir"

PLATAFORMA_CLAVE_RECUPERACION="$(printf '%s' "$CLAVE_MOSTRADA" | tr 'a-f' 'A-F' | sed 's/.\{8\}/&-/g; s/-$//')" \
  "$V1/restaurar.sh" --respaldo "$T/para-restaurar.respaldo" --carpeta "$CARPETA" --respaldo-destino "$D1" "${RESTAURAR_EXTRA[@]}" --puerto "$PUERTO" > "$T/restaurar.txt" 2>&1 || { cat "$T/restaurar.txt"; falla "la restauración falló"; }
tail -6 "$T/restaurar.txt"
esperar_salud || falla "tras restaurar el servicio no responde"
# IT-618 (SPEC-SYN-002 §8.9): nueva-epoca corre antes de arrancar el servicio; esta sucursal no tiene enlace con el central, así que no cambia nada.
grep -q 'Época nueva de sincronización (antes de arrancar el servicio)' "$T/restaurar.txt" && grep -q 'Sin enlace con el central' "$T/restaurar.txt" \
  || falla "IT-618: la restauración no corrió nueva-epoca antes de arrancar: $(tail -8 "$T/restaurar.txt")"
pasa "IT-618: la restauración sube la época de sincronización antes de arrancar el servicio (sin enlace: no cambia nada)"
curl -fsS --cacert "$T/ca-original.crt" --connect-to "$NOMBRE_PRUEBA:$PUERTO:127.0.0.1:$PUERTO" "https://$NOMBRE_PRUEBA:$PUERTO/api/v1/core/salud" | grep -q '"estado":"ok"' || falla "la autoridad local original no valida el servidor restaurado"
[ "$(openssl x509 -in "$CA" -noout -fingerprint -sha256)" = "$HUELLA_CA_ANTES" ] || falla "la autoridad local cambió"
pasa "la salud responde y la autoridad local es la misma (las PCs siguen confiando)"
[ "$(sha256sum "$CARPETA/secretos/datos-protegidos.clave" | cut -d' ' -f1)" = "$HUELLA_MAESTRA" ] || falla "la llave maestra no volvió igual: lo cifrado en la base ya no abriría"
[ "$(stat -c '%a %U' "$CARPETA/secretos/datos-protegidos.clave")" = "600 $SERVICIO" ] || falla "la llave maestra restaurada no quedó 600 y del servicio"
pasa "la llave maestra vuelve del respaldo cifrado, igual y legible solo por el servicio"
[ "$(volcado_tablas core_usuario core_asignacion_rol core_sucursal core_empresa core_organizacion core_prueba_respaldo)" = "$DESPUES_CONSULTA" ] || falla "los datos restaurados no son iguales a los respaldados"
[ "$(consulta "SELECT texto FROM core_prueba_respaldo WHERE id=1")" = "dato del mostrador" ] || falla "falta el dato de prueba"
pasa "criterio 1: los mismos datos (usuarios, sucursal, empresa y la tabla de prueba son idénticos, fila por fila)"
[ "$(sha256sum "$CARPETA/archivos/adjuntos/factura.bin" | cut -d' ' -f1)" = "$SUMA_ADJUNTO" ] || falla "el archivo adjunto no volvió igual"
pasa "criterio 1: los archivos adjuntos volvieron idénticos"
[ "$(consulta "SELECT COUNT(*) FROM core_usuario WHERE nombre_acceso='admin' AND debe_cambiar_contrasena=1")" = 1 ] || falla "el administrador no volvió con su contraseña temporal pendiente de cambio"
pasa "criterio 1: el inicio de sesión: el administrador vuelve con el mismo resumen de contraseña (la tabla de usuarios es idéntica) y el servidor restaurado atiende la API"
"$CARPETA/comando.sh" verificar-datos > "$T/verificar-restaurada.txt" 2>&1 || falla "PI-PLA-06, tras restaurar: la verificación de datos no pasó: $(tail -8 "$T/verificar-restaurada.txt")"
grep -q "Resultado: PASA" "$T/verificar-restaurada.txt" || falla "PI-PLA-06, tras restaurar: la verificación de datos no dio su resultado"
pasa "PI-PLA-06, tras restaurar: saldos, folios y referencias huérfanas verificados (verificar-datos)"
! grep -q 'Contraseña temporal\|Código de activación' "$T/restaurar.txt" || falla "la restauración creó otro administrador u otro código"
[ "$(consulta "SELECT COUNT(*) FROM core_sucursal")" = 1 ] || falla "la restauración duplicó la configuración inicial"
pasa "la restauración no crea otra configuración inicial, ni otro administrador, ni otro código"
systemctl is-enabled --quiet "$SERVICIO-respaldo.timer" && [ "$(total_respaldos "$D1")" -ge 3 ] || falla "el equipo restaurado no volvió a programar y hacer su respaldo con la misma clave"
PLATAFORMA_CLAVE_RECUPERACION="$CLAVE_MOSTRADA" "$CARPETA/respaldo.sh" --verificar "$(ultimo_respaldo "$D1")" > /dev/null 2>&1 || falla "el primer respaldo del equipo restaurado no se abre con la misma clave"
pasa "el equipo restaurado programa su respaldo diario y sus respaldos se abren con la misma clave de recuperación"

echo "== Ninguna contraseña en la lista de procesos (criterio 6)"
sleep 1; kill "$SAMPLER_PID" 2> /dev/null || true; SAMPLER_PID=0
LINEAS="$(wc -l < "$T/procesos.txt")"; [ "$LINEAS" -gt 500 ] || falla "el observador casi no vio procesos ($LINEAS pasadas)"
for s in "$CARPETA"/secretos/*.clave "$T/../__ninguno__"; do
  [ -f "$s" ] || continue
  ( umask 077; tr -d '[:space:]' < "$s" > "$T/patron-secreto.txt" )
  ! grep -qF -f "$T/patron-secreto.txt" "$T/procesos.txt" || falla "el secreto $(basename "$s") apareció en la lista de procesos"
done
! grep -qiF -f "$T/patron-clave.txt" "$T/procesos.txt" || falla "la clave de recuperación apareció en la lista de procesos"
( umask 077; printf '%s\n' "$CONTRASENA_ADMIN" > "$T/patron-admin.txt" )
! grep -qF -f "$T/patron-admin.txt" "$T/procesos.txt" || falla "la contraseña temporal apareció en la lista de procesos"
pasa "criterio 6: en $LINEAS pasadas del observador (instalación, respaldos, restauración) no aparece la contraseña de MySQL, la del certificado, la de la autoridad ni la clave de recuperación"
echo "RESULTADO: todo pasa"
