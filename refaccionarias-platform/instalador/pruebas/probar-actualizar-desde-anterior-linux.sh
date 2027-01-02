#!/usr/bin/env bash
# IT-932 (SPEC-INS-001 §4.1 y su sección de actualización; AC-932-1 a AC-932-5): ida y vuelta de la actualización de una SUCURSAL con datos que sobreviven.
# Instala la versión N, carga datos de prueba de dos sucursales, actualiza a N+1 y comprueba: datos, marca de la instalación, certificado y huella
# iguales; la migración nueva aplicada una sola vez; una segunda corrida sin cambios; una actualización rota que se restaura sola; la restauración con
# restaurar.sh desde el respaldo previo; y un paquete alterado que se rechaza sin cambiar nada.
# Instala de verdad (systemd, MySQL, cortafuegos): corre SOLO en una máquina o contenedor desechable (la CI de GitHub). No usa «restablecer a limpia».
#
# Uso: sudo probar-actualizar-desde-anterior-linux.sh --paquete P.tar.gz [--paquete-anterior A.tar.gz | --etiqueta-anterior vX.Y.Z]
#        [--mysql instalar|existente] [--puerto 8446] [--mysql-puerto 3396] [--mysql-anfitrion H] [--paquete-mysql ARCHIVO]
#   --paquete            el paquete del commit (N+1 sale de él, con una migración de prueba añadida).
#   --paquete-anterior   el paquete de la versión N (o --etiqueta-anterior: se baja con «gh release download»). Si no se da ninguno, N es el mismo
#                        paquete del commit y la prueba LO DICE: demuestra la mecánica, no la compatibilidad con una versión publicada.
#   Con --mysql existente: PRUEBA_MYSQL_ADMIN_USUARIO y PLATAFORMA_MYSQL_ADMIN_CONTRASENA en el entorno (y PRUEBA_MYSQL_HOST_USUARIO='%' si es un contenedor).
set -euo pipefail
PAQUETE_TGZ=""; ANTERIOR_TGZ=""; ETIQUETA=""; MODO=instalar; PUERTO=8446; CARPETA=/opt/prueba-actualizar; SERVICIO=prueba-actualizar; PQ_MYSQL=""; MYSQL_PUERTO=3396; MYSQL_ANF=127.0.0.1
while [ $# -gt 0 ]; do
  case "$1" in
    --paquete) PAQUETE_TGZ="$2";; --paquete-anterior) ANTERIOR_TGZ="$2";; --etiqueta-anterior) ETIQUETA="$2";; --mysql) MODO="$2";; --puerto) PUERTO="$2";;
    --mysql-puerto) MYSQL_PUERTO="$2";; --mysql-anfitrion) MYSQL_ANF="$2";; --paquete-mysql) PQ_MYSQL="$2";;
    *) echo "Opción desconocida: $1" >&2; exit 2;;
  esac; shift 2
done
[ -f "$PAQUETE_TGZ" ] || { echo "Falta --paquete" >&2; exit 2; }
[ "$(id -u)" -eq 0 ] || { echo "Use sudo" >&2; exit 1; }
[ "$MODO" = instalar ] || [ "$MODO" = existente ] || { echo "--mysql: instalar o existente" >&2; exit 2; }
PAQUETE_TGZ="$(readlink -f "$PAQUETE_TGZ")"
BASE=prueba_actualizar
T="$(mktemp -d)"; chmod 755 "$T"
DISCO="$T/disco-respaldos"
IP_PRUEBA="$(hostname -I 2>/dev/null | awk '{print $1}')"; IP_PRUEBA="${IP_PRUEBA:-127.0.0.1}"
NOMBRE_PRUEBA="servidor-actualizar.local"
CA="$CARPETA/pki/autoridad-local.crt"

pasa() { echo "PASA   $*"; }
falla() {
  echo "FALLA  $*" >&2
  for f in "$T"/salida-*.txt; do [ -f "$f" ] && { echo "--- $f"; tail -15 "$f"; }; done
  journalctl -u "$SERVICIO.service" -n 20 --no-pager 2> /dev/null || true
  exit 1
}
mysql_cnf() {  # archivo usuario clave
  printf '[client]\nhost=%s\nport=%s\nuser=%s\npassword=%s\n' "$MYSQL_ANF" "$MYSQL_PUERTO" "$2" "$3" > "$1"; chmod 600 "$1"
}
borrar_mysql_existente() {
  [ "$MODO" = existente ] || return 0
  local c; c="$(mktemp)"; mysql_cnf "$c" "$PRUEBA_MYSQL_ADMIN_USUARIO" "$PLATAFORMA_MYSQL_ADMIN_CONTRASENA"
  mysql --defaults-extra-file="$c" -e "DROP DATABASE IF EXISTS $BASE; DROP USER IF EXISTS 'plataforma_app'@'localhost'; DROP USER IF EXISTS 'plataforma_mig'@'localhost'; DROP USER IF EXISTS 'plataforma_mig'@'127.0.0.1'; DROP USER IF EXISTS 'plataforma_mig'@'%'; DROP USER IF EXISTS 'plataforma_app'@'127.0.0.1'; DROP USER IF EXISTS 'plataforma_app'@'%';" 2> /dev/null; rm -f "$c"
}
limpiar() {
  set +e
  local d
  d="$(ls -d "$T"/vn/*/ 2> /dev/null | head -1)"
  [ -n "$d" ] && "$d/desinstalar.sh" --carpeta "$CARPETA" --nombre-servicio "$SERVICIO" --borrar-todo --confirmo-borrar-todo > /dev/null 2>&1
  borrar_mysql_existente
  mountpoint -q "$DISCO" 2> /dev/null && umount "$DISCO"
  command -v ufw > /dev/null && ufw delete allow "$PUERTO/tcp" > /dev/null 2>&1
  rm -rf "$T"
}
trap limpiar EXIT

# ---- paquetes: N (anterior), N+1 (el del commit con una migración), N+2 (migración rota) y alterados
HERR="$(dirname "$(readlink -f "$0")")/.."
mkdir -p "$T/vn" "$T/commit" "$DISCO"
mount -t tmpfs -o size=256m tmpfs "$DISCO"
tar -xzf "$PAQUETE_TGZ" -C "$T/commit"
COMMIT="$(ls -d "$T"/commit/*/)"; COMMIT="${COMMIT%/}"
if [ -z "$ANTERIOR_TGZ" ] && [ -n "$ETIQUETA" ]; then
  command -v gh > /dev/null || falla "--etiqueta-anterior necesita gh"
  mkdir -p "$T/descarga"; gh release download "$ETIQUETA" --pattern 'plataforma-sucursal-*.tar.gz' --dir "$T/descarga" || falla "no se pudo bajar $ETIQUETA"
  ANTERIOR_TGZ="$(ls -1 "$T"/descarga/plataforma-sucursal-*.tar.gz | head -1)"
fi
if [ -n "$ANTERIOR_TGZ" ]; then
  [ -f "$ANTERIOR_TGZ" ] || falla "no existe el paquete anterior $ANTERIOR_TGZ"
  tar -xzf "$ANTERIOR_TGZ" -C "$T/vn"
  echo "Versión N: paquete anterior real ($ANTERIOR_TGZ)."
else
  tar -xzf "$PAQUETE_TGZ" -C "$T/vn"
  echo "AVISO: sin paquete anterior ni etiqueta; N es el paquete del commit y N+1 una variante suya con migración (se prueba la mecánica, no una versión publicada)."
fi
VN="$(ls -d "$T"/vn/*/)"; VN="${VN%/}"
VER_N="$(tr -d '[:space:]' < "$VN/VERSION")"
VER_COMMIT="$(tr -d '[:space:]' < "$COMMIT/VERSION")"
variante() {  # origen versión salida [archivo=contenido...]: copia el paquete, cambia la versión, añade migraciones y recalcula la huella
  local origen="$1" version="$2" salida="$3" par; shift 3
  rm -rf "$salida"; mkdir -p "$(dirname "$salida")"; cp -a "$origen" "$salida"
  echo "$version" > "$salida/VERSION"
  for par in "$@"; do printf '%s\n' "${par#*=}" > "$salida/migraciones/core/${par%%=*}"; done
  "$HERR/comun/huella.sh" "$salida" --escribir > /dev/null
}
# Las pruebas comparan N con N+1 por contenido: cada uno lleva su propia versión aunque salgan del mismo commit.
variante "$VN" "$VER_N-n0" "$T/n0/p" "9100_prueba_datos_actualizar.sql=CREATE TABLE core_prueba_actualizar (id INT PRIMARY KEY, empresa_id BINARY(16) NOT NULL, sucursal_id BINARY(16) NOT NULL, texto VARCHAR(40) NOT NULL) ENGINE=InnoDB;"
V0="$T/n0/p"
variante "$COMMIT" "$VER_COMMIT-n1" "$T/n1/p" "9100_prueba_datos_actualizar.sql=CREATE TABLE core_prueba_actualizar (id INT PRIMARY KEY, empresa_id BINARY(16) NOT NULL, sucursal_id BINARY(16) NOT NULL, texto VARCHAR(40) NOT NULL) ENGINE=InnoDB;" "9101_prueba_migracion_nueva.sql=CREATE TABLE core_prueba_migracion_nueva (id INT PRIMARY KEY) ENGINE=InnoDB;"
V1="$T/n1/p"
variante "$V1" "$VER_COMMIT-n2" "$T/n2/p" "9102_prueba_antes_de_fallar.sql=CREATE TABLE core_prueba_antes_de_fallar (id INT PRIMARY KEY) ENGINE=InnoDB;" "9103_prueba_falla.sql=ESTO NO ES SQL;"
V2="$T/n2/p"
# AC-932-5: paquetes cuya firma de versión (VERSION + HUELLA) no corresponde con el contenido.
cp -a "$V1" "$T/alterado-contenido"; echo "-- alterado después de firmar" >> "$T/alterado-contenido/migraciones/core/9101_prueba_migracion_nueva.sql"
cp -a "$V1" "$T/alterado-version"; echo "$VER_COMMIT-n9" > "$T/alterado-version/VERSION"
cp -a "$V1" "$T/alterado-huella"; printf '%064d\n' 0 > "$T/alterado-huella/HUELLA"
cp -a "$V1" "$T/sin-huella"; rm -f "$T/sin-huella/HUELLA"

ARGS=(--modo 2 --sucursal-nombre "Sucursal de actualizar" --sucursal-codigo S1 --direccion "$NOMBRE_PRUEBA,$IP_PRUEBA" --puerto "$PUERTO" --carpeta "$CARPETA"
      --nombre-servicio "$SERVICIO" --base-datos "$BASE" --organizacion "Organizacion de prueba" --razon-social "Empresa de prueba SA" --identificador-fiscal "XAXX010101000"
      --moneda MXN --zona-horaria America/Mexico_City --precios-con-impuesto si --admin-nombre-acceso admin --admin-nombre "Administrador de prueba"
      --primera-pc-nombre "Caja de prueba" --primera-pc-tipo caja --mysql "$MODO" --mysql-puerto "$MYSQL_PUERTO" --respaldo-destino "$DISCO" --respaldo-hora 03:30 --respaldo-dias 7)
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
volcado_tablas() {  # tablas... -> suma de verificación del contenido, fila por fila
  local c; c="$(mktemp)"; mysql_cnf "$c" plataforma_mig "$(cat "$CARPETA/secretos/mysql-migracion.clave")"
  mysqldump --defaults-extra-file="$c" --skip-comments --skip-extended-insert --no-tablespaces --set-gtid-purged=OFF "$BASE" "$@" | sha256sum | cut -d' ' -f1; rm -f "$c"
}
# Las tablas con datos que la actualización no debe tocar: las de la sucursal, el administrador, los movimientos de inventario (regla 5) y los datos de prueba.
TABLAS_DATOS=(core_organizacion core_empresa core_sucursal core_usuario core_asignacion_rol inv_movimiento core_prueba_actualizar)
datos() { volcado_tablas "${TABLAS_DATOS[@]}"; }
esperar_salud() { local r; for _ in $(seq 1 40); do r="$(curl -fsS --cacert "$CA" "https://localhost:$PUERTO/api/v1/core/salud" 2> /dev/null || true)"; [[ "$r" == *'"estado":"ok"'* ]] && return 0; sleep 1; done; return 1; }
marca_actual() { "$CARPETA/comando.sh" marca-instalacion leer 2> /dev/null | grep -aE '^(tipo|catalogos)=' | tr -d '\r' | tr '\n' ' '; }
certificado() {  # lo que no debe cambiar al actualizar: el certificado del servidor, la autoridad local y sus huellas
  sha256sum "$CARPETA"/pki/* "$CARPETA"/secretos/autoridad-local.* | sha256sum | cut -d' ' -f1
  openssl x509 -in "$CA" -noout -fingerprint -sha256
  openssl x509 -in "$CARPETA/pki/servidor.crt" -noout -fingerprint -sha256
}
migraciones() { consulta "SELECT orden, nombre FROM core_migracion ORDER BY orden"; }
instantanea() {  # lo que no debe cambiar en una segunda corrida de la misma actualización
  ( cd "$CARPETA" && find . -type f ! -path './registro/*' ! -path './datos/*' ! -path './respaldos/*' ! -path './mysql/*' ! -path './descargas/*' ! -path './previa/*' -print0 | LC_ALL=C sort -z | xargs -0 sha256sum )
  systemctl show -p MainPID -p ActiveEnterTimestampMonotonic "$SERVICIO.service"
  datos; migraciones; certificado
}

echo "== Instalación de la versión N ($VER_N-n0), con datos de dos sucursales"
instalar "$V0" > "$T/salida-instalar.txt" 2>&1 || falla "la instalación de N falló"
CLAVE_MOSTRADA="$(grep -A1 'CLAVE DE RECUPERACIÓN' "$T/salida-instalar.txt" | tail -1 | tr -d ' -' | tr 'A-F' 'a-f')"
[[ "$CLAVE_MOSTRADA" =~ ^[0-9a-f]{64}$ ]] || falla "el instalador no mostró la clave de recuperación"
[ "$(cat "$CARPETA/VERSION")" = "$VER_N-n0" ] || falla "no quedó la versión N"
esperar_salud || falla "N no responde"
SUC_ID="$(consulta "SELECT HEX(id) FROM core_sucursal WHERE codigo='S1'")"; EMP_ID="$(consulta "SELECT HEX(id) FROM core_empresa LIMIT 1")"
[[ "$SUC_ID" =~ ^[0-9A-F]{32}$ ]] && [[ "$EMP_ID" =~ ^[0-9A-F]{32}$ ]] || falla "no se leyeron la empresa y la sucursal de la instalación"
# BR-CORE-001/002: dos sucursales de la misma empresa; la segunda es otro número de sucursal (no se inventa una fila de core_sucursal: la prueba solo exige que cada fila conserve la suya).
OTRA_SUC="FFFF${SUC_ID:4}"; SUC_ID="0x$SUC_ID"; EMP_ID="0x$EMP_ID"; OTRA_SUC="0x$OTRA_SUC"
consulta "INSERT INTO core_prueba_actualizar VALUES (1,$EMP_ID,$SUC_ID,'mostrador S1 a'),(2,$EMP_ID,$SUC_ID,'mostrador S1 b'),(3,$EMP_ID,$OTRA_SUC,'mostrador otra sucursal')"
[ "$(consulta "SELECT COUNT(*) FROM core_prueba_actualizar")" = 3 ] || falla "no se cargaron los datos de prueba"
pasa "N instalada, con tres filas de prueba repartidas en dos sucursales"
ANTES_DATOS="$(datos)"; ANTES_SUC1="$(consulta "SELECT COUNT(*) FROM core_prueba_actualizar WHERE sucursal_id=$SUC_ID")"; ANTES_SUC2="$(consulta "SELECT COUNT(*) FROM core_prueba_actualizar WHERE sucursal_id=$OTRA_SUC")"
ANTES_MIGR="$(migraciones)"; ANTES_MIGR_N="$(consulta "SELECT COUNT(*) FROM core_migracion")"
ANTES_MARCA="$(marca_actual)"; ANTES_CERT="$(certificado)"; ANTES_MOV="$(consulta "SELECT COUNT(*) FROM inv_movimiento")"
[ "$ANTES_MARCA" = "tipo=productiva catalogos=cargados " ] || falla "la marca de la instalación N no es la del modo 2 (es: $ANTES_MARCA)"
"$CARPETA/respaldo.sh" > "$T/salida-respaldo.txt" 2>&1 || falla "el respaldo previo a actualizar falló"
RESPALDO_PREVIO="$(ls -1 "$DISCO"/plataforma-"$SERVICIO"-*.respaldo 2> /dev/null | LC_ALL=C sort | tail -1)"
[ -s "$RESPALDO_PREVIO" ] || falla "no quedó el respaldo previo en el destino"
cp "$RESPALDO_PREVIO" "$T/previo.respaldo"
pasa "respaldo previo hecho y fotografía de datos, marca, migraciones y certificado tomada"

echo "== Paquete con firma de versión inválida (AC-932-5)"
for malo in alterado-contenido alterado-version alterado-huella sin-huella; do
  if instalar "$T/$malo" > "$T/salida-malo-$malo.txt" 2>&1; then falla "AC-932-5: el paquete $malo se aceptó"; fi
  grep -qE "alterado o incompleto|no es la carpeta de un paquete" "$T/salida-malo-$malo.txt" || { tail -5 "$T/salida-malo-$malo.txt"; falla "AC-932-5: el rechazo de $malo no dijo por qué"; }
  [ "$(cat "$CARPETA/VERSION")" = "$VER_N-n0" ] && [ ! -e "$CARPETA/actualizacion-en-curso" ] || falla "AC-932-5: $malo cambió la instalación"
  [ "$(datos)" = "$ANTES_DATOS" ] && [ "$(migraciones)" = "$ANTES_MIGR" ] && [ "$(certificado)" = "$ANTES_CERT" ] || falla "AC-932-5: $malo cambió datos, migraciones o certificado"
done
esperar_salud || falla "AC-932-5: tras los rechazos el servicio no responde"
pasa "AC-932-5: contenido alterado, versión cambiada, huella falsa y sin huella se rechazan sin cambiar datos, migraciones ni certificado"

echo "== Actualización rota a la mitad y restauración (AC-932-4)"
if instalar "$V2" > "$T/salida-rota.txt" 2>&1; then falla "AC-932-4: la actualización con migración rota terminó bien"; fi
grep -q "restaur" "$T/salida-rota.txt" || falla "AC-932-4: no dijo que restauró"
[ "$(cat "$CARPETA/VERSION")" = "$VER_N-n0" ] || falla "AC-932-4: la versión no volvió a N"
[ "$(consulta "SELECT COUNT(*) FROM information_schema.tables WHERE table_schema='$BASE' AND table_name='core_prueba_antes_de_fallar'")" = 0 ] || falla "AC-932-4: la base conserva lo que la migración rota alcanzó a hacer"
[ "$(datos)" = "$ANTES_DATOS" ] && [ "$(migraciones)" = "$ANTES_MIGR" ] || falla "AC-932-4: tras restaurar, los datos o las migraciones no son los previos"
[ "$(marca_actual)" = "$ANTES_MARCA" ] && [ "$(certificado)" = "$ANTES_CERT" ] || falla "AC-932-4: tras restaurar cambió la marca o el certificado"
esperar_salud || falla "AC-932-4: tras restaurar el servicio no responde"
pasa "AC-932-4: la actualización rota se restauró sola: mismos datos, migraciones, marca y certificado, y el servicio responde"

echo "== Actualización correcta a N+1 (AC-932-1 y AC-932-2)"
PID_ANTES="$(systemctl show -p MainPID --value "$SERVICIO.service")"
instalar "$V1" > "$T/salida-actualizar.txt" 2>&1 || falla "la actualización a N+1 falló"
[ "$(cat "$CARPETA/VERSION")" = "$VER_COMMIT-n1" ] || falla "no quedó la versión N+1"
esperar_salud || falla "N+1 no responde"
[ "$(systemctl show -p MainPID --value "$SERVICIO.service")" != "$PID_ANTES" ] || falla "el servicio no se reinició al actualizar"
! grep -q 'Código de activación\|Contraseña temporal' "$T/salida-actualizar.txt" || falla "una actualización no debe emitir otro código ni otra contraseña"
pasa "el servicio se reinició con N+1 y no se emitió otro código ni otra contraseña"
# La migración 9100 es idéntica en N y N+1 (ya aplicada: no se repite); ninguna tabla con datos debe cambiar.
[ "$(consulta "SELECT COUNT(*) FROM core_prueba_actualizar")" = 3 ] && [ "$(consulta "SELECT COUNT(*) FROM core_prueba_actualizar WHERE sucursal_id=$SUC_ID")" = "$ANTES_SUC1" ] && [ "$(consulta "SELECT COUNT(*) FROM core_prueba_actualizar WHERE sucursal_id=$OTRA_SUC")" = "$ANTES_SUC2" ] || falla "AC-932-1: cambiaron las filas de prueba o su sucursal"
[ "$(datos)" = "$ANTES_DATOS" ] || falla "AC-932-1: los datos de las tablas con datos (sucursal, usuarios, inventario, pruebas) no son los mismos"
[ "$(consulta "SELECT COUNT(*) FROM inv_movimiento")" = "$ANTES_MOV" ] || falla "AC-932-1: cambiaron los movimientos de inventario"
pasa "AC-932-1: los datos son idénticos fila por fila, con cada fila en su sucursal y los movimientos de inventario sin tocar"
[ "$(marca_actual)" = "$ANTES_MARCA" ] || falla "AC-932-1: la marca de la instalación cambió (es: $(marca_actual))"
[ "$(certificado)" = "$ANTES_CERT" ] || falla "AC-932-1: el certificado, la autoridad local o su huella cambiaron al actualizar"
grep -q "Huella SHA-256 de la autoridad" "$T/salida-actualizar.txt" && ! grep -q "AVISO (N-03): la autoridad local es NUEVA" "$T/salida-actualizar.txt" || falla "AC-932-1: la actualización avisó de una autoridad nueva o no dio la huella"
pasa "AC-932-1: la marca de la instalación, el certificado y la huella de la autoridad siguen iguales"
NUEVAS="$(migraciones | grep -c . || true)"
[ "$(consulta "SELECT COUNT(*) FROM core_migracion")" = "$((ANTES_MIGR_N + $(find "$V1/migraciones" -name '*.sql' | wc -l) - $(find "$V0/migraciones" -name '*.sql' | wc -l)))" ] || falla "AC-932-2: core_migracion no creció exactamente con lo nuevo (antes $ANTES_MIGR_N, ahora $NUEVAS)"
[ "$(consulta "SELECT COUNT(*) FROM core_migracion WHERE nombre LIKE '%prueba_migracion_nueva%'")" = 1 ] || falla "AC-932-2: la migración nueva no quedó registrada exactamente una vez"
[ "$(consulta "SELECT COUNT(*) FROM information_schema.tables WHERE table_schema='$BASE' AND table_name='core_prueba_migracion_nueva'")" = 1 ] || falla "AC-932-2: la migración nueva no creó su tabla"
[ "$(migraciones | head -n "$ANTES_MIGR_N")" = "$ANTES_MIGR" ] || falla "AC-932-2: las migraciones anteriores cambiaron de orden o de nombre"
pasa "AC-932-2: la migración nueva se aplicó una sola vez y las anteriores no se tocaron"
ls "$CARPETA"/respaldos/*-v"$VER_N-n0".sql.gz > /dev/null 2>&1 || falla "la actualización no dejó su respaldo previo de la versión N"
"$CARPETA/comando.sh" verificar-datos > "$T/salida-verificar.txt" 2>&1 && grep -q "Resultado: PASA" "$T/salida-verificar.txt" || falla "tras actualizar, verificar-datos no pasó"
pasa "respaldo previo de la actualización y verificar-datos en PASA"

echo "== Segunda corrida de la misma actualización (AC-932-3)"
instantanea > "$T/antes.txt"
instalar "$V1" > "$T/salida-segunda.txt" 2>&1 || falla "AC-932-3: la segunda corrida falló"
instantanea > "$T/despues.txt"
diff "$T/antes.txt" "$T/despues.txt" || falla "AC-932-3: la segunda corrida cambió archivos, proceso, datos, migraciones o certificado"
grep -q "no se cambian archivos" "$T/salida-segunda.txt" && ! grep -q 'Código de activación' "$T/salida-segunda.txt" || falla "AC-932-3: la segunda corrida debía avisar que no cambia nada"
[ "$(consulta "SELECT COUNT(*) FROM core_migracion WHERE nombre LIKE '%prueba_migracion_nueva%'")" = 1 ] || falla "AC-932-3: la migración nueva se repitió"
pasa "AC-932-3: actualizar dos veces es idempotente (archivos, proceso, datos, migraciones y certificado sin cambios)"

echo "== Restauración con restaurar.sh desde el respaldo previo (AC-932-4)"
"$V1/desinstalar.sh" --carpeta "$CARPETA" --nombre-servicio "$SERVICIO" --borrar-todo --confirmo-borrar-todo > /dev/null 2>&1 || falla "no se pudo borrar la instalación para restaurar"
borrar_mysql_existente
[ ! -e "$CARPETA/VERSION" ] || falla "la instalación no quedó borrada"
PLATAFORMA_CLAVE_RECUPERACION="$(printf '%s' "$CLAVE_MOSTRADA" | tr 'a-f' 'A-F' | sed 's/.\{8\}/&-/g; s/-$//')" \
  "$V1/restaurar.sh" --respaldo "$T/previo.respaldo" --carpeta "$CARPETA" --respaldo-destino "$DISCO" "${RESTAURAR_EXTRA[@]}" --puerto "$PUERTO" > "$T/salida-restaurar.txt" 2>&1 \
  || falla "AC-932-4: restaurar.sh falló"
esperar_salud || falla "AC-932-4: tras restaurar.sh el servicio no responde"
[ "$(datos)" = "$ANTES_DATOS" ] || falla "AC-932-4: restaurar.sh no devolvió los datos previos a la actualización"
[ "$(marca_actual)" = "$ANTES_MARCA" ] || falla "AC-932-4: restaurar.sh no devolvió la marca de la instalación"
[ "$(openssl x509 -in "$CA" -noout -fingerprint -sha256)" = "$(sed -n 2p <<< "$ANTES_CERT")" ] || falla "AC-932-4: restaurar.sh cambió la autoridad local"
pasa "AC-932-4: restaurar.sh desde el respaldo previo devuelve datos, marca y autoridad local de antes de actualizar"

echo "Limpieza: la prueba borra su instalación, su base y su carpeta temporal al terminar (trap)."
echo "RESULTADO: PASA (IT-932)"
