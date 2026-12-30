#!/usr/bin/env bash
# Prueba de punta a punta del instalador de Linux (SPEC-INS-001 §7; criterios 1 a 5 y 7 de IT-022). Instala de verdad: use una máquina
# o un contenedor de prueba (la integración continua usa el ejecutor de GitHub). Termina con código distinto de 0 si algo falla.
#
# Uso: sudo probar-linux.sh --paquete P.tar.gz [--mysql instalar|existente] [--puerto 8443] [--carpeta /opt/prueba-plataforma]
#                           [--servicio prueba-plataforma] [--paquete-mysql ARCHIVO] [--mysql-puerto 3399]
#      Con --mysql existente: PRUEBA_MYSQL_ADMIN_USUARIO y PLATAFORMA_MYSQL_ADMIN_CONTRASENA en el entorno (y, si el MySQL está en un
#      contenedor, PRUEBA_MYSQL_HOST_USUARIO='%'), y --mysql-anfitrion/--mysql-puerto.
set -euo pipefail
PAQUETE_TGZ=""; MODO=instalar; PUERTO=8443; CARPETA=/opt/prueba-plataforma; SERVICIO=prueba-plataforma; PQ_MYSQL=""; MYSQL_PUERTO=3399; MYSQL_ANF=127.0.0.1
while [ $# -gt 0 ]; do
  case "$1" in
    --paquete) PAQUETE_TGZ="$2";; --mysql) MODO="$2";; --puerto) PUERTO="$2";; --carpeta) CARPETA="$2";; --servicio) SERVICIO="$2";;
    --paquete-mysql) PQ_MYSQL="$2";; --mysql-puerto) MYSQL_PUERTO="$2";; --mysql-anfitrion) MYSQL_ANF="$2";;
    *) echo "Opción desconocida: $1" >&2; exit 2;;
  esac; shift 2
done
[ -f "$PAQUETE_TGZ" ] || { echo "Falta --paquete" >&2; exit 2; }
[ "$(id -u)" -eq 0 ] || { echo "Use sudo" >&2; exit 1; }
PAQUETE_TGZ="$(readlink -f "$PAQUETE_TGZ")"
BASE=prueba_plataforma
T="$(mktemp -d)"; chmod 755 "$T"
IP_PRUEBA="$(hostname -I 2>/dev/null | awk '{print $1}')"; IP_PRUEBA="${IP_PRUEBA:-127.0.0.1}"
NOMBRE_PRUEBA="servidor-prueba.local"
CA="$CARPETA/pki/autoridad-local.crt"

pasa() { echo "PASA   $*"; }
falla() {
  echo "FALLA  $*" >&2
  [ -f "$T/salida4.txt" ] && { echo "--- salida del instalador (última actualización)"; tail -40 "$T/salida4.txt"; }
  journalctl -u "$SERVICIO.service" -n 25 --no-pager 2> /dev/null || true
  exit 1
}
limpiar() {
  set +e
  d="$(ls -d "$T"/v1/*/ 2> /dev/null | head -1)"
  [ -n "$d" ] && "$d/desinstalar.sh" --carpeta "$CARPETA" --nombre-servicio "$SERVICIO" --borrar-todo --confirmo-borrar-todo > /dev/null 2>&1
  if [ "$MODO" = existente ]; then
    c="$(mktemp)"; printf '[client]\nhost=%s\nport=%s\nuser=%s\npassword=%s\n' "$MYSQL_ANF" "$MYSQL_PUERTO" "$PRUEBA_MYSQL_ADMIN_USUARIO" "$PLATAFORMA_MYSQL_ADMIN_CONTRASENA" > "$c"
    mysql --defaults-extra-file="$c" -e "DROP DATABASE IF EXISTS prueba_ajena; DROP DATABASE IF EXISTS prueba_media; DROP DATABASE IF EXISTS $BASE; DROP USER IF EXISTS 'plataforma_app'@'localhost'; DROP USER IF EXISTS 'plataforma_mig'@'localhost'; DROP USER IF EXISTS 'plataforma_mig'@'127.0.0.1'; DROP USER IF EXISTS 'plataforma_mig'@'%'; DROP USER IF EXISTS 'plataforma_app'@'127.0.0.1'; DROP USER IF EXISTS 'plataforma_app'@'%';" 2> /dev/null; rm -f "$c"
  fi
  command -v ufw > /dev/null && ufw delete allow "$PUERTO/tcp" > /dev/null 2>&1
  rm -f /usr/local/share/ca-certificates/plataforma-*.crt /etc/pki/ca-trust/source/anchors/plataforma-*.crt
  { command -v update-ca-certificates > /dev/null && update-ca-certificates --fresh > /dev/null 2>&1; } || { command -v update-ca-trust > /dev/null && update-ca-trust extract; }
  [ "${PID_OCUPANTE:-0}" -gt 0 ] && kill "$PID_OCUPANTE" 2> /dev/null
  rm -rf "$T" "$CARPETA-d23" "$CARPETA-in8"
}
trap limpiar EXIT

# ---- paquetes: v1 (el dado), v2 (con una migración) y v3 (con una migración que falla)
mkdir -p "$T/v1"; tar -xzf "$PAQUETE_TGZ" -C "$T/v1"
V1="$(ls -d "$T"/v1/*/)"; V1="${V1%/}"
VER1="$(tr -d '[:space:]' < "$V1/VERSION")"
variante() {  # carpeta-origen versión salida [archivo=contenido...]
  local origen="$1" version="$2" salida="$3"; shift 3
  rm -rf "$salida"; mkdir -p "$(dirname "$salida")"; cp -a "$origen" "$salida"
  echo "$version" > "$salida/VERSION"
  local par
  for par in "$@"; do printf '%s\n' "${par#*=}" > "$salida/migraciones/core/${par%%=*}"; done
  "$(dirname "${BASH_SOURCE[0]}")/../comun/huella.sh" "$salida" --escribir > /dev/null
}
variante "$V1" "$VER1-b" "$T/v2/p" "9001_prueba_instalador.sql=CREATE TABLE core_prueba_instalador (id INT PRIMARY KEY) ENGINE=InnoDB;"

# Desde v2 el paquete lleva catálogos del SAT: aquí, un ZIP inventado con los 17 y un renglón cada uno (SPEC-FIS-001 §6.1 punto 15), publicado después del real para que la carga lo tome como más nuevo (si fuera anterior, el servidor lo ignora). El real lo produce herramientas-ci/catalogos-sat.
mkdir -p "$T/v2/p/catalogos"
python3 -I - "$T/v2/p/catalogos/catalogos-sat.zip" <<'PY'
import hashlib, json, sys, zipfile
nombres = "FormaPago MetodoPago TipoDeComprobante Exportacion RegimenFiscal UsoCFDI ClaveProdServ ClaveUnidad ObjetoImp Impuesto TipoFactor TasaOCuota TipoRelacion Periodicidad Meses Moneda CodigoPostal".split()
csv = b"clave,descripcion,vigente_desde,vigente_hasta\nX-1,Valor inventado,,\n"
with zipfile.ZipFile(sys.argv[1], "w") as z:
    catalogos = []
    for n in nombres:
        z.writestr("c_" + n + ".csv", csv)
        catalogos.append({"catalogo": "c_" + n, "archivo": "c_" + n + ".csv", "filas": 1, "sha256": hashlib.sha256(csv).hexdigest()})
    z.writestr("manifiesto.json", json.dumps({"archivoOriginal": "inventado.xls", "sha256": hashlib.sha256(b"inventado").hexdigest(), "publicadoEn": "2026-12-05", "catalogos": catalogos}))
PY
"$(dirname "${BASH_SOURCE[0]}")/../comun/huella.sh" "$T/v2/p" --escribir > /dev/null

variante "$T/v2/p" "$VER1-c" "$T/v3/p" "9002_prueba_antes_de_fallar.sql=CREATE TABLE core_prueba_antes (id INT PRIMARY KEY) ENGINE=InnoDB;" "9003_prueba_falla.sql=ESTO NO ES SQL;"

# v4: la migración es buena (migrar termina y deja limitada la cuenta de operar) pero la aplicación web no responde, así que la verificación falla y se restaura.
# v5: una actualización correcta desde v2.
sin_web() {  # carpeta-de-paquete: deja sin HTML la aplicación web y recalcula la huella
  find "$1/wwwroot" -name '*.html' -exec sh -c 'echo "sin web" > "$0"' {} \;
  "$(dirname "${BASH_SOURCE[0]}")/../comun/huella.sh" "$1" --escribir > /dev/null
}
variante "$T/v2/p" "$VER1-d" "$T/v4/p" "9004_prueba_migra_bien.sql=CREATE TABLE core_prueba_migra (id INT PRIMARY KEY) ENGINE=InnoDB;"
sin_web "$T/v4/p"
variante "$T/v2/p" "$VER1-e" "$T/v5/p" "9005_prueba_buena.sql=CREATE TABLE core_prueba_buena (id INT PRIMARY KEY) ENGINE=InnoDB;"

ARGS=(--modo 2 --sucursal-nombre "Sucursal de prueba" --sucursal-codigo S1 --direccion "$NOMBRE_PRUEBA,$IP_PRUEBA" --puerto "$PUERTO" --carpeta "$CARPETA"
      --nombre-servicio "$SERVICIO" --base-datos "$BASE" --organizacion "Organizacion de prueba" --razon-social "Empresa de prueba SA" --identificador-fiscal "XAXX010101000"
      --moneda MXN --zona-horaria America/Mexico_City --precios-con-impuesto si --admin-nombre-acceso admin --admin-nombre "Administrador de prueba" --primera-pc-nombre "Caja de prueba" --primera-pc-tipo caja --mysql "$MODO" --mysql-puerto "$MYSQL_PUERTO")
[ "$MODO" = instalar ] && [ -n "$PQ_MYSQL" ] && ARGS+=(--paquete-mysql "$PQ_MYSQL")
[ "$MODO" = existente ] && ARGS+=(--mysql-anfitrion "$MYSQL_ANF" --mysql-admin-usuario "$PRUEBA_MYSQL_ADMIN_USUARIO")
# Un MySQL en contenedor ve las conexiones con la IP del puente de Docker, no con 127.0.0.1: el usuario se crea para cualquier origen.
[ "$MODO" = existente ] && [ -n "${PRUEBA_MYSQL_HOST_USUARIO:-}" ] && ARGS+=(--mysql-host-usuario "$PRUEBA_MYSQL_HOST_USUARIO")
instalar() { local d="$1"; shift; ( cd "$d" && ./instalar.sh "${ARGS[@]}" "$@" ); }
# N-03: lo que debe admitir la autoridad para --direccion de la prueba (literales propios, no la función del instalador).
nombres_de_prueba() {
  { printf '%s\n' DNS:localhost "DNS:$NOMBRE_PRUEBA" IP:10.0.0.0/8 IP:127.0.0.0/8 IP:172.16.0.0/12 IP:192.168.0.0/16 IP:::1/128
    case "$IP_PRUEBA" in 10.*|127.*|192.168.*|172.1[6-9].*|172.2[0-9].*|172.3[01].*) ;; *) printf 'IP:%s/32\n' "$IP_PRUEBA";; esac; } | LC_ALL=C sort -u
}

consulta() {
  local c; c="$(mktemp)"; chmod 600 "$c"
  if [ "$MODO" = instalar ]; then printf '[client]\nhost=127.0.0.1\nport=%s\nuser=%s\npassword=%s\n' "$MYSQL_PUERTO" "${CUENTA_PRUEBA:-plataforma_mig}" "$(cat "$CARPETA/secretos/${CLAVE_PRUEBA:-mysql-migracion.clave}")" > "$c"
  else printf '[client]\nhost=%s\nport=%s\nuser=%s\npassword=%s\n' "$MYSQL_ANF" "$MYSQL_PUERTO" "${CUENTA_PRUEBA:-plataforma_mig}" "$(cat "$CARPETA/secretos/${CLAVE_PRUEBA:-mysql-migracion.clave}")" > "$c"; fi
  mysql --defaults-extra-file="$c" -N "$BASE" -e "$1"; local r=$?; rm -f "$c"; return $r
}
instantanea() {  # lo que no debe cambiar en una reinstalación idempotente
  ( cd "$CARPETA" && find . -type f ! -path './registro/*' ! -path './datos/*' ! -path './respaldos/*' ! -path './mysql/*' ! -path './descargas/*' -print0 | LC_ALL=C sort -z | xargs -0 sha256sum )
  systemctl show -p MainPID -p ActiveEnterTimestampMonotonic "$SERVICIO.service"
  consulta "SELECT (SELECT COUNT(*) FROM core_organizacion), (SELECT COUNT(*) FROM core_empresa), (SELECT COUNT(*) FROM core_sucursal)"
}

echo "== Validaciones previas (SPEC-INS-001 §5)"
python3 -c "import socket,time; s=socket.socket(); s.setsockopt(socket.SOL_SOCKET, socket.SO_REUSEADDR,1); s.bind(('0.0.0.0',$((PUERTO+1)))); s.listen(); time.sleep(300)" &
PID_OCUPANTE=$!; sleep 1
salida="$(cd "$V1" && ./instalar.sh "${ARGS[@]}" --puerto $((PUERTO+1)) 2>&1 || true)"
grep -q "ocupado" <<< "$salida" || falla "con el puerto ocupado no se negó: $salida"; pasa "se niega si el puerto está ocupado"
kill "$PID_OCUPANTE"; PID_OCUPANTE=0
salida="$(cd "$V1" && runuser -u nobody -- ./instalar.sh "${ARGS[@]}" 2>&1 || true)"
grep -q "administrador" <<< "$salida" || falla "sin permisos no se negó: $salida"; pasa "se niega sin permisos de administrador"
[ ! -e "$CARPETA/VERSION" ] || falla "una validación fallida dejó una instalación"

echo "== Instalación limpia ($MODO)"
instalar "$V1" 2>&1 | tee "$T/salida1.txt"
grep -Eq 'Contraseña temporal: .{8}' "$T/salida1.txt" || falla "la instalación no mostró la contraseña temporal del administrador"; pasa "la instalación mostró la contraseña temporal del primer administrador"
grep -Eq 'Código de activación: [0-9]{8}' "$T/salida1.txt" || falla "la instalación no mostró el código de la primera PC"; pasa "AC4: la instalación mostró el código de activación"
[ "$(cat "$CARPETA/VERSION")" = "$VER1" ] || falla "no quedó la versión"; pasa "AC1: instalación limpia"
# IT-454 (DEC-252): el paquete sin --catalogos trae el ZIP del SAT versionado (AC-454-1) y la instalación lo carga completo (AC-454-3).
SAT_ZIP="$(dirname "${BASH_SOURCE[0]}")/../catalogos/catalogos-sat.zip"
[ "$(sha256sum "$V1/catalogos/catalogos-sat.zip" | cut -d' ' -f1)" = "$(sha256sum "$SAT_ZIP" | cut -d' ' -f1)" ] || falla "AC-454-1: el paquete no trae el ZIP de catálogos del SAT versionado"
pasa "AC-454-1: el paquete trae el ZIP de catálogos del SAT idéntico al versionado"
python3 -I -c 'import json, sys, zipfile
m = json.loads(zipfile.ZipFile(sys.argv[1]).read("manifiesto.json"))
print("total|" + str(sum(c["filas"] for c in m["catalogos"])))
[print(c["catalogo"] + "|" + str(c["filas"])) for c in m["catalogos"]]' "$SAT_ZIP" > "$T/sat-esperado.txt"
[ "$(wc -l < "$T/sat-esperado.txt")" = 18 ] || falla "AC-454-3: el manifiesto del ZIP versionado no tiene 17 catálogos"
{ echo "total|$(consulta "SELECT filas FROM fis_catalogo_version WHERE estado = 'vigente'")"; consulta "SELECT CONCAT(catalogo, '|', COUNT(*)) FROM fis_catalogo_valor GROUP BY catalogo"; } | LC_ALL=C sort > "$T/sat-real.txt"
LC_ALL=C sort "$T/sat-esperado.txt" | diff - "$T/sat-real.txt" || falla "AC-454-3: tras instalar, los catálogos del SAT no son los del manifiesto"
[ "$(consulta "SELECT COUNT(*) FROM fis_catalogo_version")" = 1 ] || falla "AC-454-3: debía haber una sola versión de catálogos"
# Solo las dos líneas de la marca: el comando real puede escribir además líneas del registro del anfitrión en la salida estándar.
marca_actual() { "$CARPETA/comando.sh" marca-instalacion leer 2> /dev/null | grep -aE '^(tipo|catalogos)=' | tr -d '\r' | tr '\n' ' '; }
[ "$(marca_actual)" = "tipo=productiva catalogos=cargados " ] || falla "AC-INS-257-06: con --modo 2 la marca debía ser productiva y catálogos cargados (es: $(marca_actual)) | salida cruda: $("$CARPETA/comando.sh" marca-instalacion leer 2>&1 | head -8 | cat -A | tr '\n' '~')"
pasa "AC-INS-257-06: el modo 2 deja la base productiva con los catálogos del SAT cargados"
pasa "AC-454-3: tras instalar, una versión vigente con los 17 catálogos y sus filas del manifiesto"
[ "$(consulta "SELECT COUNT(*) FROM fis_comprobante")" = 0 ] && [ "$(consulta "SELECT COUNT(*) FROM fis_cola")" = 0 ] || falla "AC-454-5: la carga de catálogos creó comprobantes o cola fiscal"
pasa "AC-454-5: cargar catálogos no crea comprobantes ni cola fiscal"
[ "$(consulta "SELECT COUNT(*) FROM core_sucursal WHERE codigo='S1' AND nombre='Sucursal de prueba'")" = 1 ] || falla "la sucursal no se registró"; pasa "primera-configuracion: organización, empresa y sucursal desde parámetros"
[ "$(consulta "SELECT COUNT(*) FROM core_serie_folio WHERE prefijo REGEXP '^S1[A-Z]-$' AND siguiente = 1 AND longitud = 6")" = 20 ] || falla "primera-configuracion no creó las 20 series de folio"; pasa "primera-configuracion: las 20 series de folio, con prefijo S1 + letra + guion"
[ "$(consulta "SELECT COUNT(*) FROM core_usuario WHERE nombre_acceso='admin' AND debe_cambiar_contrasena=1")" = 1 ] || falla "no se creó el administrador"; pasa "primer administrador con contraseña temporal"
grep -q "EjecutarAlArrancar=false" "$CARPETA/configuracion/servidor.env" || falla "el servidor no quedó en solo verificar"; pasa "en operación normal el servidor solo verifica (ADR-014 D5)"
systemctl is-enabled --quiet "$SERVICIO.service" || falla "el servicio no arranca con el sistema"; pasa "el servicio queda habilitado para arrancar con el sistema"

echo "== Humo posinstalación sobre la instalación real (IT-1247, AC-1126-1)"
# Con los valores por omisión con que lo usa quien instala (sin --puertos-cerrados ni --respaldo). La huella es la que IMPRIMIÓ el instalador: calcularla
# del archivo haría la comprobación circular. Antes de mostrar la salida se comprueba que no lleve secretos de la instalación (DEC-276).
humo_real() {  # salida-del-instalador versión-esperada
  local h salida rc=0 s f secretos=()
  h="$(grep -a 'Huella SHA-256 de la autoridad' "$1" | grep -aEo '([0-9A-F]{2}:){31}[0-9A-F]{2}' | tail -1 || true)"
  [ -n "$h" ] || falla "AC-1247-3: el instalador no imprimió la línea «Huella SHA-256 de la autoridad …»; el humo no se corre con una huella calculada del archivo"
  salida="$(bash "$(dirname "${BASH_SOURCE[0]}")/humo-posinstalacion.sh" --carpeta "$CARPETA" --servicio "$SERVICIO" --url "https://127.0.0.1:$PUERTO" --huella "$h" --version-esperada "$2" 2>&1)" || rc=$?
  secretos+=("$(grep -aEo 'Contraseña temporal: [^[:space:]]{8}' "$T/salida1.txt" | head -1 | sed 's/.*: //' || true)")
  secretos+=("$(grep -aEo 'activación: [0-9]{8}' "$T/salida1.txt" | head -1 | grep -Eo '[0-9]{8}' || true)")
  for f in "$CARPETA"/secretos/mysql-*.clave; do secretos+=("$(cat "$f")"); done
  [ -z "${PLATAFORMA_MYSQL_ADMIN_CONTRASENA:-}" ] || secretos+=("$PLATAFORMA_MYSQL_ADMIN_CONTRASENA")
  for s in "${secretos[@]}"; do
    [ -n "$s" ] || falla "AC-1247-5: no se pudo leer un secreto de la instalación, así que la salida del humo no se puede comprobar"
    ! grep -qF -- "$s" <<< "$salida" || falla "AC-1247-5: la salida del humo contiene un secreto de la instalación (DEC-276); no se muestra"
  done
  printf '%s\n' "$salida"
  [ "$rc" -eq 0 ] && grep -qx 'RESULTADO: PASA' <<< "$salida" || falla "AC-1247-1: el humo sobre la instalación real (versión $2) salió con código $rc"
  pasa "AC-1247-1: humo en verde sobre la instalación real (versión $2), con la huella que imprimió el instalador y sin secretos en su salida"
}
humo_real "$T/salida1.txt" "$VER1"

echo "== HTTPS y certificado (AC2)"
curl -sS --max-time 10 --connect-to "localhost:$PUERTO:127.0.0.1:$PUERTO" "https://localhost:$PUERTO/api/v1/core/salud" > /dev/null 2>&1 && falla "HTTPS respondió sin confiar en la autoridad (¿ya estaba confiada?)"
pasa "sin la autoridad, el navegador advertiría (la petición se rechaza)"
curl -fsS --cacert "$CA" --connect-to "$NOMBRE_PRUEBA:$PUERTO:127.0.0.1:$PUERTO" "https://$NOMBRE_PRUEBA:$PUERTO/api/v1/core/salud" | grep -q '"estado":"ok"' || falla "salud por nombre"
curl -fsS --cacert "$CA" --connect-to "$IP_PRUEBA:$PUERTO:127.0.0.1:$PUERTO" "https://$IP_PRUEBA:$PUERTO/api/v1/core/salud" | grep -q '"estado":"ok"' || falla "salud por IP"
pasa "GET /core/salud por HTTPS con la autoridad local, por nombre y por IP"
texto="$(openssl x509 -in "$CARPETA/pki/servidor.crt" -noout -text)"
grep -q "DNS:$NOMBRE_PRUEBA" <<< "$texto" && grep -q "IP Address:$IP_PRUEBA" <<< "$texto" || falla "el certificado no lleva el nombre y la IP"; pasa "el certificado lleva el nombre y la IP"
curl -fsS --cacert "$CA" "https://localhost:$PUERTO/inventario/lista" | grep -ci '<html' > /dev/null || falla "la aplicación web no responde"; pasa "la aplicación web responde por HTTPS (respaldo a index.html)"
"$V1/confiar-pc.sh" "$CA" --si > /dev/null || falla "confiar-pc.sh"
curl -fsS --max-time 10 "https://localhost:$PUERTO/api/v1/core/salud" | grep -q '"estado":"ok"' || falla "tras confiar-pc.sh sigue la advertencia"; pasa "confiar-pc.sh: HTTPS sin advertencias (sin --cacert)"
cp "$CARPETA/secretos/autoridad-local.key" "$T/llave.pem"
"$V1/confiar-pc.sh" "$T/llave.pem" --si > /dev/null 2>&1 && falla "confiar-pc.sh aceptó una llave"; pasa "confiar-pc.sh rechaza un archivo con llave privada"
"$(dirname "${BASH_SOURCE[0]}")/probar-confiar-pc-linux.sh" "$V1/confiar-pc.sh" || falla "pruebas de confiar-pc.sh (IN-3)"
"$(dirname "${BASH_SOURCE[0]}")/probar-autoridad-linux.sh" "$V1" || falla "nombres de la autoridad local (N-03)"

echo "== Autoridad local con nombres limitados y vencimiento (DEC-212, N-03 y N-04)"
openssl x509 -in "$CA" -noout -text | grep -c 'X509v3 Name Constraints: critical' > /dev/null || falla "N-03: la autoridad instalada no limita sus nombres"
[ "$(cat "$CARPETA/pki/autoridad-local.nombres")" = "$(nombres_de_prueba)" ] || falla "N-03: la lista guardada no es la de --direccion"
openssl verify -CAfile "$CA" "$CARPETA/pki/servidor.crt" > /dev/null || falla "N-03: el certificado del servidor no valida contra su autoridad"
hoja_ajena() {  # firma con la llave de la autoridad instalada un certificado para un sitio ajeno; 0 si valida
  printf '[req]\ndistinguished_name=dn\nprompt=no\n[dn]\nCN=www.ejemplo.com\n[ext]\nbasicConstraints=critical,CA:false\nsubjectAltName=DNS:www.ejemplo.com\n' > "$T/ajena.cnf"
  openssl genrsa -out "$T/ajena.key" 2048 2> /dev/null
  openssl req -new -key "$T/ajena.key" -out "$T/ajena.csr" -config "$T/ajena.cnf"
  openssl x509 -req -in "$T/ajena.csr" -CA "$CA" -CAkey "$CARPETA/secretos/autoridad-local.key" -CAserial "$T/ajena.srl" -CAcreateserial -out "$T/ajena.crt" -days 1 -extfile "$T/ajena.cnf" -extensions ext 2> /dev/null
  openssl verify -CAfile "$CA" "$T/ajena.crt" > /dev/null 2>&1
}
! hoja_ajena || falla "N-03: la autoridad instalada validó un sitio ajeno"
pasa "N-03: la autoridad instalada solo admite la dirección dada, localhost y las IP locales; un sitio ajeno no valida"
grep -q "Certificado del servidor vigente hasta el $(date -u -d "$(openssl x509 -in "$CARPETA/pki/servidor.crt" -noout -enddate | cut -d= -f2)" +%F)" "$T/salida1.txt" || falla "N-04: la instalación no dijo hasta cuándo vale el certificado"
pasa "N-04: la instalación dice hasta cuándo vale el certificado y cómo renovarlo"
"$(dirname "${BASH_SOURCE[0]}")/probar-inicializacion-linux.sh" "$V1" || falla "inicialización de MySQL cortada (IN-4)"
"$(dirname "${BASH_SOURCE[0]}")/probar-hallazgos-linux.sh" "$V1" || falla "hallazgos H1 a H3 (IT-300)"

echo "== Secretos (AC3)"
if tar -tzf "$PAQUETE_TGZ" | grep -cEi '\.(pfx|key|pem|env)$|appsettings\.' > /dev/null; then falla "el paquete lleva archivos de secretos"; fi
for s in mysql-aplicacion.clave mysql-migracion.clave certificado.clave autoridad-local.key; do
  [ "$(stat -c %a "$CARPETA/secretos/$s")" = 600 ] || falla "$s no tiene permisos 600 (tiene $(stat -c %a "$CARPETA/secretos/$s"))"
  if grep -rqF "$(head -c 40 "$CARPETA/secretos/$s" | tr -d '\n')" "$V1" 2> /dev/null; then falla "el secreto $s aparece en el paquete"; fi
done
[ "$(stat -c %a "$CARPETA/configuracion/servidor.env")" = 600 ] || falla "servidor.env no tiene permisos 600"
grep -rqF "$(cat "$CARPETA/secretos/mysql-aplicacion.clave")" "$CARPETA/registro" && falla "la contraseña de MySQL quedó en el registro"
grep -rqF "$(cat "$CARPETA/secretos/mysql-migracion.clave")" "$CARPETA/registro" && falla "la contraseña de migrar quedó en el registro"
tmp_pw="$(grep -Eo 'Contraseña temporal: .{8}' "$T/salida1.txt" | sed 's/.*: //')"; grep -rqF "$tmp_pw" "$CARPETA/registro" && falla "la contraseña temporal quedó en el registro"
grep -rqE '[0-9]{8}' "$CARPETA/registro/instalacion.log" && grep -q "$(grep -Eo 'activación: [0-9]{8}' "$T/salida1.txt" | grep -Eo '[0-9]{8}')" "$CARPETA/registro/instalacion.log" && falla "el código de activación quedó en el registro"
pasa "AC3: sin secretos en el paquete; contraseñas generadas, con permisos 600, fuera del registro"

echo "== Llave maestra de los secretos (SPEC-FIS-001 §6.1 punto 14, C3)"
MAESTRA="$CARPETA/secretos/datos-protegidos.clave"
[ "$(stat -c '%a %s %U' "$MAESTRA")" = "600 32 $SERVICIO" ] || falla "la llave maestra no es de 32 bytes, modo 600 y del servicio ($(stat -c '%a %s %U' "$MAESTRA"))"
[ "$(stat -c '%a %U %G' "$CARPETA/secretos")" = "710 root $SERVICIO" ] || falla "la carpeta de secretos no es 710 root:$SERVICIO ($(stat -c '%a %U %G' "$CARPETA/secretos"))"
runuser -u "$SERVICIO" -- head -c 1 "$MAESTRA" > /dev/null 2>&1 || falla "el servicio no puede leer la llave maestra"
runuser -u "$SERVICIO" -- head -c 1 "$CARPETA/secretos/mysql-migracion.clave" > /dev/null 2>&1 && falla "el servicio puede leer la contraseña de migrar"
runuser -u nobody -- head -c 1 "$MAESTRA" > /dev/null 2>&1 && falla "otra cuenta puede leer la llave maestra"
grep -qF "Plataforma__Secretos__ArchivoDeLlave=$MAESTRA" "$CARPETA/configuracion/servidor.env" || falla "el servicio no sabe dónde está la llave maestra"
HUELLA_MAESTRA="$(sha256sum "$MAESTRA" | cut -d' ' -f1)"
pasa "llave maestra: 32 bytes, solo la lee el servicio, fuera de la base y declarada en su configuración"
# IT-725 (A-1): la llave del enlace con el central vive fuera de "servidor", en una carpeta 700 del servicio, y la configuración la declara.
ENLACE_DIR="$CARPETA/enlace"; ENLACE_LLAVE="$ENLACE_DIR/enlace-central.key"
grep -qxF "Plataforma__Sincronizacion__ArchivoDeClaveDelEnlace=$ENLACE_LLAVE" "$CARPETA/configuracion/servidor.env" || falla "A-1: la configuración no declara la llave del enlace (ruta absoluta)"
case "$ENLACE_LLAVE" in "$CARPETA/servidor/"*) falla "A-1: la llave del enlace quedó dentro de servidor/";; /*) ;; *) falla "A-1: la ruta de la llave del enlace no es absoluta";; esac
[ "$(stat -c '%a %U %G' "$ENLACE_DIR")" = "700 $SERVICIO $SERVICIO" ] || falla "A-1: la carpeta de la llave del enlace no es 700 del servicio ($(stat -c '%a %U %G' "$ENLACE_DIR"))"
# Lo que hace el servidor al enlazar: el servicio escribe su llave (en servidor/datos no podía: es de root).
runuser -u "$SERVICIO" -- sh -c "umask 077; printf 'llave-de-prueba' > '$ENLACE_LLAVE'" || falla "A-1: el servicio no puede escribir la llave del enlace"
# En el ejecutor de GitHub el padre tiene ACL por defecto (other::rwx) y el modo pedido no basta: se fija explícito.
chmod 600 "$ENLACE_LLAVE"; chown "$SERVICIO":"$SERVICIO" "$ENLACE_LLAVE"; ! command -v setfacl > /dev/null || setfacl -b "$ENLACE_LLAVE"; chmod 600 "$ENLACE_LLAVE"
# Evidencia primero: servidor/ (y datos/, si ya existe) deben ser root:root sin escritura para otros; después se intenta escribir como el servicio.
for d in "$CARPETA/servidor" "$CARPETA/servidor/datos"; do
  [ ! -e "$d" ] || [ "$(stat -c '%U:%G' "$d")" = root:root ] || falla "A-1: $d no es root:root ($(stat -c '%a %U:%G' "$d")); el servicio podría escribir en servidor/"
done
# La carpeta que crea la prueba puede heredar ACL por defecto del padre (en el ejecutor de GitHub queda 777): se deja 755 root:root sin ACL.
DATOS_EXISTIA=0; [ -d "$CARPETA/servidor/datos" ] && DATOS_EXISTIA=1
install -d -m 755 -o root -g root "$CARPETA/servidor/datos"
if [ "$DATOS_EXISTIA" = 0 ]; then command -v setfacl > /dev/null && setfacl -b "$CARPETA/servidor/datos"; chmod 755 "$CARPETA/servidor/datos"; fi
[ "$(stat -c '%a %U:%G' "$CARPETA/servidor/datos")" = "755 root:root" ] || falla "A-1 (preparación de la prueba): servidor/datos no quedó 755 root:root ($(stat -c '%a %U:%G' "$CARPETA/servidor/datos"))"
if runuser -u "$SERVICIO" -- sh -c "echo x > '$CARPETA/servidor/datos/enlace-central.key'" > /dev/null 2>&1; then
  falla "A-1: el servicio pudo escribir en servidor/datos (el problema de origen); servidor $(stat -c '%a %U:%G' "$CARPETA/servidor") datos $(stat -c '%a %U:%G' "$CARPETA/servidor/datos") ACL: $(getfacl -p "$CARPETA/servidor/datos" 2> /dev/null | tr '\n' ' ')"
fi
runuser -u nobody -- head -c 1 "$ENLACE_LLAVE" > /dev/null 2>&1 && falla "A-1: otra cuenta puede leer la llave del enlace"
LEGIBLES="$(find "$CARPETA/enlace" "$CARPETA/enlace-previo" -name 'enlace-central.key*' -perm /077 -exec stat -c '%a %U %n' {} + 2> /dev/null || true)"
[ -z "$LEGIBLES" ] || falla "A-1: hay una llave del enlace legible por otros: $LEGIBLES"
rm -f "$CARPETA/servidor/datos/enlace-central.key"
HUELLA_ENLACE="$(sha256sum "$ENLACE_LLAVE" | cut -d' ' -f1)"
[ "$DATOS_EXISTIA" = 1 ] || rmdir "$CARPETA/servidor/datos" 2> /dev/null || true
pasa "A-1 (IT-725): la llave del enlace se declara con ruta absoluta fuera de servidor/, en una carpeta 700 del servicio, y nadie más la lee"

echo "== Dos cuentas de base de datos (IT-055)"
consulta_app() { CUENTA_PRUEBA=plataforma_app CLAVE_PRUEBA=mysql-aplicacion.clave consulta "$1"; }
! grep -qF "$(cat "$CARPETA/secretos/mysql-migracion.clave")" "$CARPETA/configuracion/servidor.env" || falla "el servicio lleva la contraseña de migrar"
[ "$(stat -c %a "$CARPETA/secretos/migrar.env")" = 600 ] || falla "migrar.env no tiene permisos 600"
pasa "el servicio solo lleva la cuenta de operar; la de migrar vive en un archivo 600 que solo cargan los comandos"
consulta_app "SELECT COUNT(*) FROM core_bitacora" > /dev/null || falla "la cuenta de operar no lee la bitácora"
consulta_app "DELETE FROM core_bitacora WHERE 1 = 0" 2> /dev/null && falla "la cuenta de operar pudo borrar de la bitácora"
consulta_app "UPDATE inv_movimiento SET id = id WHERE 1 = 0" 2> /dev/null && falla "la cuenta de operar pudo editar movimientos"
consulta_app "CREATE TABLE tabla_ajena (id INT)" 2> /dev/null && falla "la cuenta de operar pudo crear una tabla"
pasa "AC1 y AC2 (IT-055): la cuenta de operar lee la bitácora y no edita movimientos ni altera la estructura"
# IN-5: las dos cuentas reciben la base con el guion bajo escapado (como comodín alcanzaría a las bases parecidas).
BASE_PERMISOS="${BASE//_/\\_}"
for c in consulta consulta_app; do
  g="$("$c" "SHOW GRANTS")" || falla "IN-5: no se pudieron leer los privilegios ($c)"
  grep -qE "ON \`${BASE//_/\\\\+_}\`\.\*" <<< "$g" || falla "IN-5: $c no tiene la base con el guion bajo escapado: $g"
  ! grep -qF "ON \`$BASE\`.*" <<< "$g" || falla "IN-5: $c tiene la base con el guion bajo sin escapar"
done
pasa "IN-5: las dos cuentas tienen la base con el guion bajo escapado"
# Una instalación de una sola cuenta le dio todo a nivel de base: migrar la deja tabla por tabla, y repetirlo no cambia nada.
cuenta_app="$(consulta_app "SELECT CURRENT_USER()")"
consulta "GRANT ALL PRIVILEGES ON \`$BASE_PERMISOS\`.* TO $(sed "s/^\(.*\)@\(.*\)\$/'\1'@'\2'/" <<< "$cuenta_app")"
"$CARPETA/comando.sh" migrar > "$T/migrar-una-cuenta.txt" 2>&1 || falla "migrar no convirtió la cuenta única: $(tail -3 "$T/migrar-una-cuenta.txt")"
consulta_app "DELETE FROM core_bitacora WHERE 1 = 0" 2> /dev/null && falla "tras migrar la cuenta de operar sigue pudiendo borrar de la bitácora"
consulta_app "SELECT COUNT(*) FROM core_usuario" > /dev/null || falla "tras migrar la cuenta de operar perdió la lectura"
pasa "AC5 (IT-055): una cuenta con todo a nivel de base queda tabla por tabla tras migrar"
# Privilegios limitados de la cuenta de operar: a nivel de base solo LOCK TABLES, sin escribir en la bitácora ni en movimientos.
verificar_limitada() {  # mensaje
  local g; g="$(consulta_app "SHOW GRANTS")" || falla "$1: la cuenta de operar no pudo leer sus privilegios"
  g="${g//\\/}"  # IN-5: el nombre va escapado; se compara sin las barras
  if grep -E "ON \`$BASE\`\.\*" <<< "$g" | grep -qv "^GRANT LOCK TABLES ON"; then falla "$1: la cuenta de operar tiene privilegios a nivel de base: $(grep -E "ON \`$BASE\`\.\*" <<< "$g" | head -3)"; fi
  consulta_app "SELECT COUNT(*) FROM core_bitacora" > /dev/null || falla "$1: la cuenta de operar perdió la lectura"
  consulta_app "UPDATE inv_movimiento SET id = id WHERE 1 = 0" 2> /dev/null && falla "$1: la cuenta de operar pudo editar movimientos"
  consulta_app "DELETE FROM core_bitacora WHERE 1 = 0" 2> /dev/null && falla "$1: la cuenta de operar pudo borrar de la bitácora"
  return 0
}

echo "== Renovación diaria del certificado del servidor (DEC-314, ADR-018 decisión 9)"
RENOVAR_UNIDAD="$SERVICIO-renovar-certificado"
cert_de_dias() {  # dias: reemplaza pki/servidor.{crt,pfx} por uno de la autoridad instalada que vence en N días, con los mismos nombres (literales propios, no la emisión del instalador)
  local n="$1" alt="" i=1 e
  for e in $(tr ',' ' ' < "$CARPETA/pki/servidor.san"); do alt="${alt}${e%%:*}.$i = ${e#*:}"$'\n'; i=$((i+1)); done
  printf '[req]\ndistinguished_name=dn\nprompt=no\n[dn]\nCN=%s\n[ext]\nbasicConstraints=critical,CA:false\nkeyUsage=critical,digitalSignature,keyEncipherment\nextendedKeyUsage=serverAuth\nsubjectAltName=@alt\n[alt]\n%s' "$NOMBRE_PRUEBA" "$alt" > "$T/dias.cnf"
  openssl genrsa -out "$T/dias.key" 2048 2> /dev/null && openssl req -new -key "$T/dias.key" -out "$T/dias.csr" -config "$T/dias.cnf" || return 1
  openssl x509 -req -in "$T/dias.csr" -CA "$CA" -CAkey "$CARPETA/secretos/autoridad-local.key" -CAserial "$T/dias.srl" -CAcreateserial -out "$T/dias.crt" -days "$n" -sha256 -extfile "$T/dias.cnf" -extensions ext 2> /dev/null || return 1
  openssl pkcs12 -export -inkey "$T/dias.key" -in "$T/dias.crt" -certfile "$CA" -out "$T/dias.pfx" -passout "pass:$(cat "$CARPETA/secretos/certificado.clave")" || return 1
  install -m 644 "$T/dias.crt" "$CARPETA/pki/servidor.crt"; install -m 640 -o root -g "$SERVICIO" "$T/dias.pfx" "$CARPETA/pki/servidor.pfx"
}
dias_restantes() { echo $(( ( $(date -u -d "$(openssl x509 -in "$CARPETA/pki/servidor.crt" -noout -enddate | cut -d= -f2)" +%s) - $(date -u +%s) ) / 86400 )); }
estado_cert() { sha256sum "$CARPETA/pki/servidor.crt" "$CARPETA/pki/servidor.pfx" "$CARPETA/pki/servidor.san" | cut -d' ' -f1 | tr '\n' ' '; }
correr_tarea() { systemctl start "$RENOVAR_UNIDAD.service"; }   # Type=oneshot: vuelve cuando termina; sale con error si la tarea falló
LOG_RENOVAR="$CARPETA/registro/renovar-certificado.log"
# Criterio 4: la tarea es diaria, corre como root, y el servicio no puede leer la llave de la autoridad.
systemctl is-enabled --quiet "$RENOVAR_UNIDAD.timer" && systemctl is-active --quiet "$RENOVAR_UNIDAD.timer" || falla "CA-314-12: el temporizador de renovación no quedó habilitado y activo"
grep -q 'OnCalendar=\*-\*-\* ' "/etc/systemd/system/$RENOVAR_UNIDAD.timer" && grep -q 'Persistent=true' "/etc/systemd/system/$RENOVAR_UNIDAD.timer" || falla "CA-314-12: el temporizador no es diario con Persistent=true"
grep -qx 'Type=oneshot' "/etc/systemd/system/$RENOVAR_UNIDAD.service" && grep -qx 'User=root' "/etc/systemd/system/$RENOVAR_UNIDAD.service" || falla "CA-314-12: la unidad de renovación no es oneshot como root"
runuser -u "$SERVICIO" -- cat "$CARPETA/secretos/autoridad-local.key" > /dev/null 2>&1 && falla "CA-314-12: la cuenta del servicio puede leer la llave de la autoridad"
SALIDA_LLAVE="$(runuser -u "$SERVICIO" -- cat "$CARPETA/secretos/autoridad-local.key" 2>&1 || true)"
grep -qi 'denied\|denegado' <<< "$SALIDA_LLAVE" || falla "CA-314-12: la lectura de la llave por el servicio no falló por permisos ($SALIDA_LLAVE)"
[ "$(stat -c '%a %U' "$CARPETA/secretos/autoridad-local.key")" = "600 root" ] || falla "CA-314-12: la llave de la autoridad no es 600 de root"
pasa "CA-314-12 (cuentas): la tarea es diaria, Persistent y corre como root; la cuenta del servicio no puede leer la llave de la autoridad"
# Criterio 1: a 59 días renueva, con la misma autoridad y los mismos nombres.
cert_de_dias 59 || falla "CA-314-12: no se pudo preparar el certificado de 59 días"
[ "$(dias_restantes)" -le 59 ] || falla "CA-314-12 (preparación): el certificado de prueba no vence en 59 días ($(dias_restantes))"
SAN_ANTES="$(openssl x509 -in "$CARPETA/pki/servidor.crt" -noout -ext subjectAltName)"; CA_ANTES="$(sha256sum "$CA" | cut -d' ' -f1)"
PID_ANTES="$(systemctl show -p MainPID --value "$SERVICIO.service")"; [ "$PID_ANTES" -gt 0 ] || falla "CA-314-12: el servicio no está activo antes de renovar"
CERT_59="$(estado_cert)"
correr_tarea || { journalctl -u "$RENOVAR_UNIDAD.service" -n 20 --no-pager 2> /dev/null; falla "CA-314-12: la tarea de renovación falló con 59 días"; }
[ "$(systemctl show -p MainPID --value "$SERVICIO.service")" = "$PID_ANTES" ] || falla "CA-314-12: la renovación reinició el servicio (cambió el id del proceso)"
D="$(dias_restantes)"; [ "$D" -ge 729 ] && [ "$D" -le 730 ] || falla "CA-314-12: con 59 días debía quedar un certificado de 730 días (±1) y quedaron $D"
[ "$(estado_cert)" != "$CERT_59" ] || falla "CA-314-12: con 59 días no cambió el certificado"
openssl verify -CAfile "$CA" "$CARPETA/pki/servidor.crt" > /dev/null || falla "CA-314-12: el certificado renovado no valida contra la misma autoridad"
[ "$(sha256sum "$CA" | cut -d' ' -f1)" = "$CA_ANTES" ] || falla "CA-314-12: la renovación cambió la autoridad"
[ "$(openssl x509 -in "$CARPETA/pki/servidor.crt" -noout -issuer)" = "$(openssl x509 -in "$CA" -noout -subject | sed 's/^subject=/issuer=/')" ] || falla "CA-314-12: el emisor del certificado renovado no es la autoridad de la instalación"
[ "$(openssl x509 -in "$CARPETA/pki/servidor.crt" -noout -ext subjectAltName)" = "$SAN_ANTES" ] || falla "CA-314-12: la renovación cambió los nombres del certificado"
HUELLA_PFX="$(openssl pkcs12 -in "$CARPETA/pki/servidor.pfx" -passin "file:$CARPETA/secretos/certificado.clave" -nokeys 2> /dev/null | openssl x509 -noout -fingerprint -sha256)"
[ -n "$HUELLA_PFX" ] && [ "$HUELLA_PFX" = "$(openssl x509 -in "$CARPETA/pki/servidor.crt" -noout -fingerprint -sha256)" ] || falla "CA-314-12: el .pfx renovado no lleva el mismo certificado que el .crt"
[ "$(stat -c '%a %G' "$CARPETA/pki/servidor.pfx")" = "640 $SERVICIO" ] || falla "CA-314-12: el .pfx renovado no quedó 640 del grupo del servicio"
runuser -u "$SERVICIO" -- head -c 1 "$CARPETA/pki/servidor.pfx" > /dev/null 2>&1 || falla "CA-314-12: el servicio no puede leer el .pfx renovado"
[ -z "$(find "$CARPETA/pki" -name '.*' -type f)" ] || falla "CA-314-12: la renovación dejó temporales en pki"
curl -fsS --cacert "$CA" "https://localhost:$PUERTO/api/v1/core/salud" | grep -q '"estado":"ok"' || falla "CA-314-12: tras renovar, el HTTPS con la misma autoridad no responde sin advertencia"
grep -q 'renovado; vigente hasta el' "$LOG_RENOVAR" || falla "CA-314-12: la corrida no quedó en el registro"
pasa "CA-314-12 (59 días): renovó a 730 días con la misma autoridad y los mismos nombres; el HTTPS con esa autoridad responde"
# Criterio 3: sin reinicio.
pasa "CA-314-12 (sin reinicio): el id del proceso del servicio es el mismo antes y después de renovar"
# Criterio 2: a 61 días no cambia nada.
cert_de_dias 61 || falla "CA-314-12: no se pudo preparar el certificado de 61 días"
CERT_61="$(estado_cert)"; LINEAS="$(wc -l < "$LOG_RENOVAR")"
correr_tarea || falla "CA-314-12: la tarea falló con 61 días"
[ "$(estado_cert)" = "$CERT_61" ] || falla "CA-314-12: con 61 días la tarea cambió el certificado"
[ "$(wc -l < "$LOG_RENOVAR")" -gt "$LINEAS" ] && tail -1 "$LOG_RENOVAR" | grep -q 'no se cambió nada' || falla "CA-314-12: con 61 días la tarea no dejó en el registro que no cambió nada"
[ "$(systemctl show -p MainPID --value "$SERVICIO.service")" = "$PID_ANTES" ] || falla "CA-314-12: la tarea reinició el servicio con 61 días"
pasa "CA-314-12 (61 días): la tarea no cambia nada (mismo SHA-256) y lo deja en el registro"
# Criterio 6: sin la llave de la autoridad, falla con código distinto de 0 y el certificado vigente queda intacto.
cert_de_dias 59 || falla "CA-314-12: no se pudo preparar el certificado de 59 días (fallo)"
CERT_FALLO="$(estado_cert)"
mv "$CARPETA/secretos/autoridad-local.key" "$CARPETA/secretos/autoridad-local.key.oculta"
RC_FALLO=0; "$CARPETA/renovar-certificado.sh" > "$T/renovar-fallo.txt" 2>&1 || RC_FALLO=$?
mv "$CARPETA/secretos/autoridad-local.key.oculta" "$CARPETA/secretos/autoridad-local.key"
[ "$RC_FALLO" -ne 0 ] || falla "CA-314-12: sin la llave de la autoridad la tarea terminó con código 0"
[ "$(estado_cert)" = "$CERT_FALLO" ] || falla "CA-314-12: la tarea fallida cambió el certificado vigente"
[ -z "$(find "$CARPETA/pki" -name '.*' -type f)" ] || falla "CA-314-12: la tarea fallida dejó temporales en pki"
tail -1 "$LOG_RENOVAR" | grep -q 'ERROR' || falla "CA-314-12: la tarea fallida no dejó el error en el registro"
openssl x509 -in "$CARPETA/pki/servidor.crt" -noout -checkend 0 > /dev/null || falla "CA-314-12: el certificado vigente dejó de ser válido"
systemctl is-active --quiet "$SERVICIO.service" || falla "CA-314-12: la tarea fallida afectó al servicio"
pasa "CA-314-12 (fallo): con la llave de la autoridad ilegible la tarea sale con código $RC_FALLO, lo registra y el certificado vigente queda intacto"
correr_tarea || falla "CA-314-12: devuelta la llave, la tarea no pudo renovar"
D="$(dias_restantes)"; [ "$D" -ge 729 ] && [ "$D" -le 730 ] || falla "CA-314-12: devuelta la llave, el certificado no quedó de 730 días ($D)"
# [espera IT-847] CA-314-12 criterio 7: con IT-847 en la rama de integración, aquí se agrega que GET /core/respaldos/estado publica la fecha nueva y el apretón de manos entrega el certificado nuevo, sin reiniciar.
# Una autoridad que vence antes de los 730 días acota el certificado y avisa (no emite uno que dure más que ella).
CA_CORTA="$T/ca-corta"; mkdir -p "$CA_CORTA/pki" "$CA_CORTA/sec"
openssl req -x509 -new -newkey rsa:2048 -nodes -keyout "$CA_CORTA/sec/autoridad-local.key" -days 100 -out "$CA_CORTA/pki/autoridad-local.crt" -subj "/CN=Autoridad corta de prueba" 2> /dev/null
AVISO_CA="$( . "$V1/lib/comun.sh"; emitir_certificado_servidor_comun "$CA_CORTA/pki" "$CA_CORTA/sec" "$CA_CORTA/pki/autoridad-local.crt" "DNS:localhost," localhost clave-de-prueba "$SERVICIO" 730 2>&1 )" || falla "CA-314-12: con una autoridad de 100 días no se emitió el certificado ($AVISO_CA)"
grep -q 'AVISO: la autoridad local vence antes' <<< "$AVISO_CA" || falla "CA-314-12: con una autoridad corta no avisó que acota la vigencia"
D_CORTO=$(( ( $(date -u -d "$(openssl x509 -in "$CA_CORTA/pki/servidor.crt" -noout -enddate | cut -d= -f2)" +%s) - $(date -u +%s) ) / 86400 ))
[ "$D_CORTO" -ge 97 ] && [ "$D_CORTO" -le 100 ] || falla "CA-314-12: con una autoridad de 100 días el certificado debía acotarse a ~99 días y quedó en $D_CORTO"
openssl verify -CAfile "$CA_CORTA/pki/autoridad-local.crt" "$CA_CORTA/pki/servidor.crt" > /dev/null || falla "CA-314-12: el certificado acotado no valida contra su autoridad"
rm -rf "$CA_CORTA"
pasa "CA-314-12: con una autoridad de menos de 730 días el certificado se acota a la de la autoridad y se avisa"
RENOVAR_TIMER_INICIO="$(systemctl show -p ActiveEnterTimestampMonotonic "$RENOVAR_UNIDAD.timer")"

echo "== Reinstalación idempotente (AC1)"
instantanea > "$T/antes.txt"
instalar "$V1" > "$T/salida2.txt" 2>&1 || { cat "$T/salida2.txt"; falla "la reinstalación falló"; }
instantanea > "$T/despues.txt"
diff "$T/antes.txt" "$T/despues.txt" || falla "la reinstalación cambió archivos, el proceso o los datos"
grep -q "no se cambian archivos" "$T/salida2.txt" && ! grep -q 'Código de activación' "$T/salida2.txt" || falla "la reinstalación debía avisar que no cambia nada y no emitir otro código"
instalar "$V1" --modo 3 < /dev/null > "$T/salida-modo.txt" 2>&1 || { cat "$T/salida-modo.txt"; falla "AC-INS-257-04: reinstalar con --modo 3 falló"; }
grep -q -- "--modo se ignora" "$T/salida-modo.txt" && [ "$(marca_actual)" = "tipo=productiva catalogos=cargados " ] || falla "AC-INS-257-04: reinstalar debía ignorar --modo 3 y conservar la marca"
pasa "AC-INS-257-04: reinstalar no pregunta el modo, ignora --modo 3 (no carga la demo) y conserva la marca"
pasa "reinstalar la misma versión no cambia archivos, proceso, certificado ni datos"
[ "$(systemctl show -p ActiveEnterTimestampMonotonic "$RENOVAR_UNIDAD.timer")" = "$RENOVAR_TIMER_INICIO" ] || falla "CA-314-12: reinstalar reinició el temporizador de renovación"
[ "$(ls "/etc/systemd/system/$RENOVAR_UNIDAD".* | wc -l)" = 2 ] && [ "$(systemctl list-unit-files "$RENOVAR_UNIDAD.timer" --no-legend | wc -l)" = 1 ] && systemctl is-enabled --quiet "$RENOVAR_UNIDAD.timer" || falla "CA-314-12: reinstalar duplicó o dejó sin habilitar la tarea de renovación"
pasa "CA-314-12: reinstalar no duplica la tarea de renovación ni la reinicia"
[ "$(consulta "SELECT COUNT(*) FROM fis_catalogo_version")" = 1 ] && [ "$(consulta "SELECT COUNT(*) FROM fis_catalogo_version WHERE estado = 'vigente'")" = 1 ] || falla "AC-454-4: reinstalar con el mismo ZIP creó otra versión de catálogos"
pasa "AC-454-4: reinstalar con el mismo ZIP no crea otra versión de catálogos"
PKI_ANTES="$(sha256sum "$CARPETA"/pki/* "$CARPETA"/secretos/autoridad-local.* | sha256sum)"
if instalar "$V1" --direccion "otro-nombre.prueba" > "$T/n03.txt" 2>&1; then falla "N-03: con una dirección que la autoridad no admite, no se negó"; fi
grep -q "N-03" "$T/n03.txt" && grep -q -- "--renovar-autoridad" "$T/n03.txt" || { tail -5 "$T/n03.txt"; falla "N-03: la negativa no explica cómo renovar la autoridad"; }
[ "$(sha256sum "$CARPETA"/pki/* "$CARPETA"/secretos/autoridad-local.* | sha256sum)" = "$PKI_ANTES" ] || falla "N-03: la negativa cambió la autoridad o el certificado"
pasa "N-03: una dirección que la autoridad no admite se niega sin cambiar nada y dice cómo renovarla"

echo "== Reinicio del proceso"
kill -9 "$(systemctl show -p MainPID --value "$SERVICIO.service")"
for i in $(seq 1 30); do curl -fsS --cacert "$CA" "https://localhost:$PUERTO/api/v1/core/salud" 2> /dev/null | grep -q '"estado":"ok"' && break; sleep 1; done
curl -fsS --cacert "$CA" "https://localhost:$PUERTO/api/v1/core/salud" | grep -q '"estado":"ok"' || falla "el servicio no volvió solo"; pasa "el servicio vuelve solo tras caerse"

echo "== Parámetro omitido al actualizar (IT-155, A6)"
ARGS_SIN_BASE=(); omitir=0
for x in "${ARGS[@]}"; do
  if [ "$omitir" = 1 ]; then omitir=0; continue; fi
  if [ "$x" = --base-datos ]; then omitir=1; continue; fi
  ARGS_SIN_BASE+=("$x")
done
if ( cd "$T/v2/p" && ./instalar.sh "${ARGS_SIN_BASE[@]}" ) > "$T/omitido.txt" 2>&1; then falla "la actualización sin --base-datos (otra base) terminó bien"; fi
grep -q "base-datos vale 'plataforma'" "$T/omitido.txt" || { cat "$T/omitido.txt"; falla "sin --base-datos no se negó con el mensaje de A6"; }
[ "$(cat "$CARPETA/VERSION")" = "$VER1" ] && [ ! -e "$CARPETA/actualizacion-en-curso" ] || falla "la negativa por parámetro omitido cambió la instalación"
curl -fsS --cacert "$CA" "https://localhost:$PUERTO/api/v1/core/salud" | grep -q '"estado":"ok"' || falla "tras la negativa por parámetro omitido el servicio no responde"
pasa "IT-155 A6: omitir --base-datos al actualizar se niega sin cambiar nada"

echo "== Puerto omitido al actualizar (DEC-209, R5)"
ARGS_SIN_PUERTO=(); omitir=0
for x in "${ARGS[@]}"; do
  if [ "$omitir" = 1 ]; then omitir=0; continue; fi
  if [ "$x" = --puerto ]; then omitir=1; continue; fi
  ARGS_SIN_PUERTO+=("$x")
done
actualizar_sin_puerto() { ( cd "$T/v2/p" && ./instalar.sh "${ARGS_SIN_PUERTO[@]}" ); }
mv "$CARPETA/configuracion/parametros-instalacion.env" "$T/parametros.r5"
if actualizar_sin_puerto > "$T/r5.txt" 2>&1; then falla "R5: sin configuración guardada y sin --puerto la actualización siguió"; fi
mv "$T/parametros.r5" "$CARPETA/configuracion/parametros-instalacion.env"
grep -q 'R5.*--puerto --respaldo-destino --respaldo-hora --respaldo-dias' "$T/r5.txt" || { cat "$T/r5.txt"; falla "R5: la negativa no pide las opciones"; }
[ "$(cat "$CARPETA/VERSION")" = "$VER1" ] && [ ! -e "$CARPETA/actualizacion-en-curso" ] || falla "R5: la negativa cambió la instalación"
curl -fsS --cacert "$CA" "https://localhost:$PUERTO/api/v1/core/salud" | grep -q '"estado":"ok"' || falla "R5: tras la negativa el servicio no responde"
pasa "R5: sin poder leer las opciones instaladas, la actualización se detiene y las pide sin cambiar nada"

echo "== Actualización con respaldo previo (AC1)"
actualizar_sin_puerto 2>&1 | tee "$T/salida3.txt"
grep -qx "PUERTO=$PUERTO" "$CARPETA/configuracion/parametros-instalacion.env" && grep -q "^ASPNETCORE_URLS=.*:$PUERTO\$" "$CARPETA/configuracion/servidor.env" || falla "R5: al actualizar sin --puerto no se conservó el puerto $PUERTO"
pasa "R5: al actualizar sin --puerto se conserva el puerto instalado"
[ "$(cat "$CARPETA/VERSION")" = "$VER1-b" ] || falla "la versión no cambió"
ls "$CARPETA"/respaldos/*-v"$VER1".sql.gz > /dev/null 2>&1 || falla "no hay respaldo previo"
[ -s "$(ls "$CARPETA"/respaldos/*-v"$VER1".sql.gz | head -1)" ] || falla "el respaldo está vacío"
[ "$(consulta "SELECT COUNT(*) FROM core_prueba_instalador")" = 0 ] || falla "la migración nueva no se aplicó"
[ "$(consulta "SELECT filas FROM fis_catalogo_version WHERE estado = 'vigente'")" = 17 ] || falla "la actualización no cargó los catálogos del SAT del paquete"; pasa "la actualización carga los catálogos del SAT que viajan con la versión"
[ "$(consulta "SELECT COUNT(*) FROM fis_catalogo_version WHERE estado = 'reemplazada'")" = 1 ] && [ "$(consulta "SELECT COUNT(*) FROM fis_catalogo_version")" = 2 ] || falla "AC-454-4: con un ZIP nuevo la versión anterior debía quedar reemplazada"
pasa "AC-454-4: con un ZIP nuevo, la versión anterior queda reemplazada"
[ "$(consulta "SELECT COUNT(*) FROM core_sucursal")" = 1 ] || falla "se perdieron datos"
grep -q "EjecutarAlArrancar=false" "$CARPETA/configuracion/servidor.env" || falla "tras migrar no volvió a solo verificar"
curl -fsS --cacert "$CA" "https://localhost:$PUERTO/api/v1/core/salud" | grep -q '"estado":"ok"' || falla "salud tras actualizar"
! grep -q 'Código de activación\|Contraseña temporal' "$T/salida3.txt" || falla "una actualización no debe emitir otro código"
pasa "respaldo previo, migración y verificación; los datos siguen"
"$CARPETA/comando.sh" verificar-datos > "$T/verificar-actualizada.txt" 2>&1 || falla "PI-PLA-07, tras actualizar: la verificación de datos no pasó: $(tail -8 "$T/verificar-actualizada.txt")"
grep -q "Resultado: PASA" "$T/verificar-actualizada.txt" || falla "PI-PLA-07, tras actualizar: la verificación de datos no dio su resultado"
pasa "PI-PLA-07, tras actualizar: saldos, folios y referencias huérfanas verificados (verificar-datos)"

echo "== Actualización cuya migración falla (AC5)"
consulta "INSERT INTO core_prueba_instalador VALUES (7)"
if instalar "$T/v3/p" > "$T/salida4.txt" 2>&1; then falla "la actualización con migración rota terminó bien"; fi
grep -q "restaur" "$T/salida4.txt" || falla "no dijo que restauró"
[ "$(cat "$CARPETA/VERSION")" = "$VER1-b" ] || falla "la versión no volvió a la anterior"
[ "$(consulta "SELECT COUNT(*) FROM information_schema.tables WHERE table_schema='$BASE' AND table_name='core_prueba_antes'")" = 0 ] || falla "la base conserva lo que la migración fallida alcanzó a hacer"
[ "$(consulta "SELECT id FROM core_prueba_instalador")" = 7 ] || falla "la base restaurada perdió datos"
for i in $(seq 1 30); do curl -fsS --cacert "$CA" "https://localhost:$PUERTO/api/v1/core/salud" 2> /dev/null | grep -q '"estado":"ok"' && break; sleep 1; done
curl -fsS --cacert "$CA" "https://localhost:$PUERTO/api/v1/core/salud" | grep -q '"estado":"ok"' || falla "tras restaurar el servicio no responde"
pasa "AC5: la migración falló, se restauró el respaldo y el servicio sigue con la versión anterior"
verificar_limitada "tras restaurar con dos cuentas"
pasa "AC5 (IT-055): tras la restauración la cuenta de operar sigue limitada (SHOW GRANTS sin escritura a nivel de base; UPDATE en movimientos y DELETE en bitácora negados) y el servicio está arriba"

echo "== Restauración desde una instalación de una sola cuenta (IT-055)"
# Se simula una versión de una sola cuenta: sin migrar.env y con todo a nivel de base. La restauración debe devolverle ese estado, porque esa versión lo espera.
cuenta_sql="$(sed "s/^\(.*\)@\(.*\)\$/'\1'@'\2'/" <<< "$cuenta_app")"
consulta "GRANT ALL PRIVILEGES ON \`$BASE_PERMISOS\`.* TO $cuenta_sql"
mv "$CARPETA/secretos/migrar.env" "$T/migrar.env.guardado"
if instalar "$T/v3/p" > "$T/salida4.txt" 2>&1; then falla "la actualización con migración rota (desde una sola cuenta) terminó bien"; fi
grep -q "restaur" "$T/salida4.txt" || falla "desde una sola cuenta no dijo que restauró"
[ "$(cat "$CARPETA/VERSION")" = "$VER1-b" ] || falla "desde una sola cuenta la versión no volvió a la anterior"
consulta_app "DELETE FROM core_bitacora WHERE 1 = 0" 2> /dev/null || falla "desde una sola cuenta la restauración no devolvió los privilegios de esa versión"
for i in $(seq 1 30); do curl -fsS --cacert "$CA" "https://localhost:$PUERTO/api/v1/core/salud" 2> /dev/null | grep -q '"estado":"ok"' && break; sleep 1; done
curl -fsS --cacert "$CA" "https://localhost:$PUERTO/api/v1/core/salud" | grep -q '"estado":"ok"' || falla "desde una sola cuenta el servicio no responde"
pasa "IT-055: desde una sola cuenta, la restauración la devuelve a una sola cuenta y el servicio sigue arriba"
[ -e "$CARPETA/secretos/una-cuenta" ] || falla "tras la primera actualización fallida desde una sola cuenta no quedó la marca una-cuenta"
# Segunda actualización rota seguida: migrar SÍ termina y limita la cuenta; la verificación falla. Ya existe migrar.env, pero la versión restaurada es de una sola cuenta.
if instalar "$T/v4/p" > "$T/salida5.txt" 2>&1; then falla "la actualización con aplicación web rota terminó bien"; fi
grep -q "restaur" "$T/salida5.txt" || falla "la segunda actualización rota no dijo que restauró"
[ "$(cat "$CARPETA/VERSION")" = "$VER1-b" ] || falla "la segunda actualización rota no volvió a la versión anterior"
[ "$(consulta "SELECT COUNT(*) FROM information_schema.tables WHERE table_schema='$BASE' AND table_name='core_prueba_migra'")" = 0 ] || falla "la base conserva la migración de la actualización restaurada"
# IT-255 (IN-6): antes de restaurar encima, la base que dejó la versión nueva (con su migración y lo que se haya capturado) se conserva y se anuncia.
CONSERVADA_IN6="$(sed -n 's/^La base actual se conservó antes de volver a la versión anterior en: //p' "$T/salida5.txt" | tail -1)"
case "$CONSERVADA_IN6" in "$CARPETA"/respaldos/*-antes-de-volver-atras.sql.gz) ;; *) tail -30 "$T/salida5.txt"; falla "IN-6: la vuelta atrás no conservó la base actual en respaldos/";; esac
[ -s "$CONSERVADA_IN6" ] && gunzip -c "$CONSERVADA_IN6" | grep -c 'core_prueba_migra' > /dev/null || falla "IN-6: el volcado conservado no tiene lo que la versión nueva dejó en la base"
grep -qF "quedó en $CONSERVADA_IN6" "$T/salida5.txt" || falla "IN-6: el mensaje final no dice dónde quedó la base conservada"
pasa "IN-6: la vuelta atrás de una actualización fallida conserva antes la base actual y anuncia su ruta"
consulta_app "DELETE FROM core_bitacora WHERE 1 = 0" 2> /dev/null || falla "tras la segunda actualización rota la versión de una sola cuenta quedó sin privilegios para escribir"
for i in $(seq 1 30); do curl -fsS --cacert "$CA" "https://localhost:$PUERTO/api/v1/core/salud" 2> /dev/null | grep -q '"estado":"ok"' && break; sleep 1; done
curl -fsS --cacert "$CA" "https://localhost:$PUERTO/api/v1/core/salud" | grep -q '"estado":"ok"' || falla "tras la segunda actualización rota el servicio no responde"
[ -e "$CARPETA/secretos/una-cuenta" ] || falla "la marca una-cuenta no sobrevivió a la segunda actualización rota"
pasa "IT-055: dos actualizaciones rotas seguidas desde una sola cuenta; la versión anterior responde y su cuenta puede escribir"
# Una actualización correcta deja la cuenta limitada y sin marca.
# Mismo patrón que conservar_previos: «-v» justo tras la hora; los volcados «…-antes-de-volver-atras» no son respaldos previos.
previos() { find "$CARPETA/respaldos" -maxdepth 1 -type f -printf '%f\n' | grep -cE '^[0-9]{8}-[0-9]{6}-v.+\.sql\.gz$' || true; }
[ "$(previos)" -gt 3 ] || falla "R6: se esperaban más de 3 respaldos previos antes de la actualización correcta (hay $(previos))"
instalar "$T/v5/p" > "$T/salida6.txt" 2>&1 || { tail -20 "$T/salida6.txt"; falla "la actualización correcta desde una sola cuenta falló"; }
[ "$(cat "$CARPETA/VERSION")" = "$VER1-e" ] || falla "la actualización correcta no cambió la versión"
[ ! -e "$CARPETA/secretos/una-cuenta" ] || falla "la actualización correcta no borró la marca una-cuenta"
verificar_limitada "tras la actualización correcta"
pasa "IT-055: una actualización correcta deja la cuenta de operar limitada y sin la marca una-cuenta"
humo_real "$T/salida6.txt" "$VER1-e"
RECIEN="$(sed -n 's/^Respaldo previo: //p' "$T/salida6.txt" | head -1)"
[ "$(previos)" = 3 ] && [ -s "$RECIEN" ] || falla "R6: tras actualizar deben quedar 3 respaldos previos, con el recién hecho (quedan $(previos))"
pasa "R6: tras una actualización terminada quedan 3 respaldos previos, incluido el recién hecho"

[ "$(sha256sum "$MAESTRA" | cut -d' ' -f1)" = "$HUELLA_MAESTRA" ] && [ "$(stat -c '%a %U' "$MAESTRA")" = "600 $SERVICIO" ] || falla "las actualizaciones cambiaron la llave maestra o sus permisos"
pasa "llave maestra: la misma tras reinstalar y actualizar"
# IT-725 (A-2): ni las actualizaciones ni las vueltas atrás (migración rota, verificación rota, corte) tocan la llave del enlace.
[ "$(sha256sum "$ENLACE_LLAVE" | cut -d' ' -f1)" = "$HUELLA_ENLACE" ] && [ "$(stat -c '%a %U' "$ENLACE_LLAVE")" = "600 $SERVICIO" ] && [ "$(stat -c '%a' "$ENLACE_DIR")" = 700 ] || falla "A-2: las actualizaciones o la vuelta atrás cambiaron la llave del enlace o sus permisos"
[ ! -e "$CARPETA/previa/servidor/datos/enlace-central.key" ] || falla "A-2: la llave del enlace quedó en previa/"
pasa "A-2 (IT-725): la llave del enlace sigue igual (contenido y permisos) tras actualizar y volver atrás"
# A-2: una instalación anterior con la llave en la ruta vieja (servidor/datos): al correr el instalador pasa a la nueva sin quedar en la vieja.
mkdir -p "$CARPETA/servidor/datos"; mv -f "$ENLACE_LLAVE" "$CARPETA/servidor/datos/enlace-central.key"; chmod 644 "$CARPETA/servidor/datos/enlace-central.key"
instalar "$T/v5/p" > "$T/salida-llave.txt" 2>&1 || { tail -20 "$T/salida-llave.txt"; falla "A-2: la reinstalación con la llave en la ruta vieja falló"; }
[ ! -e "$CARPETA/servidor/datos/enlace-central.key" ] && [ "$(sha256sum "$ENLACE_LLAVE" | cut -d' ' -f1)" = "$HUELLA_ENLACE" ] && [ "$(stat -c '%a %U' "$ENLACE_LLAVE")" = "600 $SERVICIO" ] || falla "A-2: la llave de la ruta vieja no pasó a la nueva con su contenido y modo 600"
pasa "A-2 (IT-725): una llave en la ruta vieja se mueve a la nueva (modo 600, del servicio) y no queda en la vieja"
# Seguridad: enlaces plantados por el servicio en enlace/ (sobre el nombre temporal y sobre el destino) hacia un canario: root no debe seguirlos.
CANARIO="$T/canario.txt"; echo canario > "$CANARIO"; chmod 644 "$CANARIO"; chown nobody "$CANARIO" 2> /dev/null || true
CANARIO_ANTES="$(sha256sum "$CANARIO" | cut -d' ' -f1) $(stat -c '%a %U' "$CANARIO")"
for plantado in "$ENLACE_LLAVE.nuevo" "$ENLACE_LLAVE"; do
  rm -f "$ENLACE_LLAVE" "$ENLACE_LLAVE.nuevo"; ln -s "$CANARIO" "$plantado"; chown -h "$SERVICIO" "$plantado"
  mv -f "$CARPETA/servidor/datos/enlace-central.key" "$T/vieja.key" 2> /dev/null || printf 'llave-de-prueba' > "$T/vieja.key"
  cp "$T/vieja.key" "$CARPETA/servidor/datos/enlace-central.key"
  instalar "$T/v5/p" > "$T/salida-plantado.txt" 2>&1 || true
  if [ "$plantado" = "$ENLACE_LLAVE.nuevo" ]; then grep -q 'No se pudo mover la llave' "$T/salida-plantado.txt" || falla "IT-725 seguridad: con el temporal plantado la instalación debía llegar a la migración y negarse"
  else [ -f "$CARPETA/enlace-previo/enlace-central.key.vieja" ] || falla "IT-725 seguridad: con el destino plantado la llave vieja debía guardarse en enlace-previo/"; fi
  [ "$(sha256sum "$CANARIO" | cut -d' ' -f1) $(stat -c '%a %U' "$CANARIO")" = "$CANARIO_ANTES" ] || falla "IT-725 seguridad: un enlace plantado en $plantado cambió el archivo canario (contenido, modo o dueño)"
done
rm -f "$ENLACE_LLAVE" "$ENLACE_LLAVE.nuevo" "$CARPETA/servidor/datos/enlace-central.key" "$CARPETA/enlace-previo/enlace-central.key.vieja" 2> /dev/null || true
pasa "IT-725 seguridad: con enlaces plantados en enlace/ (temporal y destino) hacia un canario, el instalador no los sigue"

echo "== Actualización cortada a medias (IT-155, A1)"
# v6 crea una tabla y se queda esperando en la migración siguiente: se mata todo el instalador (kill -9, como un apagón) a media migración.
variante "$T/v5/p" "$VER1-f" "$T/v6/p" "9006_prueba_cortada.sql=CREATE TABLE core_prueba_cortada (id INT PRIMARY KEY) ENGINE=InnoDB;" "9007_prueba_espera.sql=DO SLEEP(30);"
cortar_actualizacion() {  # corre v6 y mata todo el instalador a media migración
  setsid bash -c 'cd "$1" && shift && exec ./instalar.sh "$@"' _ "$T/v6/p" "${ARGS[@]}" > "$T/cortada.txt" 2>&1 &
  PID_CORTADA=$!
  for _ in $(seq 1 240); do
    [ "$(consulta "SELECT COUNT(*) FROM information_schema.tables WHERE table_schema='$BASE' AND table_name='core_prueba_cortada'" 2> /dev/null || echo 0)" = 1 ] && break
    kill -0 "$PID_CORTADA" 2> /dev/null || { cat "$T/cortada.txt"; falla "el instalador terminó antes de poder cortarlo"; }
    sleep 0.5
  done
  [ "$(consulta "SELECT COUNT(*) FROM information_schema.tables WHERE table_schema='$BASE' AND table_name='core_prueba_cortada'")" = 1 ] || falla "la migración de v6 no empezó"
  GRUPO_CORTADA="$(ps -o pgid= -p "$PID_CORTADA" 2> /dev/null | tr -d ' ' || true)"
  [ -n "$GRUPO_CORTADA" ] && [ "$GRUPO_CORTADA" != "$(ps -o pgid= -p $$ | tr -d ' ')" ] && kill -9 -- "-$GRUPO_CORTADA" 2> /dev/null || true
  # Por si setsid se bifurcó: el instalador, su comando y el servidor que migra, por su línea de órdenes.
  pkill -9 -f "instalar.sh --sucursal-nombre Sucursal de prueba" 2> /dev/null || true
  pkill -9 -f "$CARPETA/comando.sh migrar" 2> /dev/null || true
  pkill -9 -f "Plataforma.Anfitrion.Sucursal migrar" 2> /dev/null || true
  wait "$PID_CORTADA" 2> /dev/null || true
}
cortar_actualizacion
[ -e "$CARPETA/actualizacion-en-curso" ] || falla "la actualización cortada no dejó la marca actualizacion-en-curso"
[ ! -e "$CARPETA/VERSION" ] || [ "$(cat "$CARPETA/VERSION")" != "$VER1-f" ] || falla "la actualización cortada anotó la versión nueva"
# Datos escritos después del corte: la recuperación restaura el respaldo previo, pero antes debe conservarlos en un volcado.
consulta "CREATE TABLE $BASE.core_prueba_despues_corte (marca VARCHAR(40)); INSERT INTO $BASE.core_prueba_despues_corte VALUES ('escrito-despues-del-corte')" > /dev/null || falla "no se pudo escribir después del corte"
if instalar "$T/v6/p" > "$T/recuperada.txt" 2>&1; then falla "la corrida tras el corte no avisó que recuperó"; fi
CONSERVADA="$(ls "$CARPETA"/respaldos/*-antes-de-recuperar.sql.gz 2> /dev/null | tail -1 || true)"
[ -n "$CONSERVADA" ] || { tail -30 "$T/recuperada.txt"; falla "la recuperación no conservó un volcado de la base actual"; }
gunzip -c "$CONSERVADA" | grep -c 'escrito-despues-del-corte' > /dev/null || falla "el volcado conservado no tiene lo escrito después del corte"
grep -qF "$CONSERVADA" "$T/recuperada.txt" || falla "la recuperación no anunció la ruta del volcado conservado"
[ "$(consulta "SELECT COUNT(*) FROM information_schema.tables WHERE table_schema='$BASE' AND table_name='core_prueba_despues_corte'")" = 0 ] || falla "la recuperación no restauró el respaldo previo"
pasa "IT-155: lo escrito después del corte queda en el volcado conservado, con su ruta anunciada"
grep -q "cortada" "$T/recuperada.txt" || { tail -30 "$T/recuperada.txt"; falla "la corrida tras el corte no la reconoció como actualización cortada"; }
[ "$(cat "$CARPETA/VERSION")" = "$VER1-e" ] || falla "tras el corte no volvió la versión $VER1-e"
[ "$(consulta "SELECT COUNT(*) FROM information_schema.tables WHERE table_schema='$BASE' AND table_name='core_prueba_cortada'")" = 0 ] || falla "tras el corte la base conserva la migración a medias (no se restauró el respaldo previo)"
[ "$(consulta "SELECT COUNT(*) FROM information_schema.tables WHERE table_schema='$BASE' AND table_name='core_prueba_buena'")" = 1 ] || falla "tras el corte se perdió la migración de la versión anterior"
[ ! -e "$CARPETA/actualizacion-en-curso" ] || falla "la recuperación no quitó la marca"
curl -fsS --cacert "$CA" "https://localhost:$PUERTO/api/v1/core/salud" | grep -q '"estado":"ok"' || falla "tras recuperar el corte el servicio no responde"
pasa "IT-155 A1: una actualización cortada a medias se recupera con la versión y la base anteriores"

echo "== Desinstalar con una actualización cortada (IT-155)"
cortar_actualizacion
[ -e "$CARPETA/actualizacion-en-curso" ] || falla "el segundo corte no dejó la marca"
N_RESPALDOS="$(ls "$CARPETA"/respaldos/*.sql.gz | wc -l)"
"$V1/desinstalar.sh" --carpeta "$CARPETA" --nombre-servicio "$SERVICIO" > "$T/desinstalar-cortada.txt" 2>&1 || falla "desinstalar con la marca falló"
[ -e "$CARPETA/actualizacion-en-curso" ] && [ -d "$CARPETA/previa" ] && [ "$(ls "$CARPETA"/respaldos/*.sql.gz | wc -l)" = "$N_RESPALDOS" ] || falla "desinstalar perdió la marca, los archivos anteriores o respaldos"
if instalar "$T/v6/p" > "$T/reinstalada.txt" 2>&1; then falla "reinstalar tras desinstalar con la marca no avisó que recuperó"; fi
grep -q "Se recuperó la versión" "$T/reinstalada.txt" || { tail -30 "$T/reinstalada.txt"; falla "la reinstalación quedó atrapada por la marca"; }
[ "$(cat "$CARPETA/VERSION")" = "$VER1-e" ] && [ ! -e "$CARPETA/actualizacion-en-curso" ] || falla "la reinstalación no dejó la versión anterior sin marca"
instalar "$T/v5/p" > "$T/reinstalada2.txt" 2>&1 || { tail -30 "$T/reinstalada2.txt"; falla "tras recuperar, el instalador no volvió a correr"; }
curl -fsS --cacert "$CA" "https://localhost:$PUERTO/api/v1/core/salud" | grep -q '"estado":"ok"' || falla "tras reinstalar el servicio no responde"
pasa "IT-155: desinstalar con una actualización cortada no atrapa la reinstalación y no borra respaldos"

echo "== Volcado fallido al volver atrás (DEC-214)"
# La migración de esta variante deja una vista sin su tabla (mysqldump no puede volcarla) y después falla: la actualización va a volver atrás y no puede volcar.
variante "$T/v5/p" "$VER1-dec214" "$T/v214/p" "9010_prueba_base.sql=CREATE TABLE core_prueba_sin_volcado (id INT PRIMARY KEY) ENGINE=InnoDB;" \
  "9011_prueba_vista.sql=CREATE VIEW core_prueba_vista_rota AS SELECT id FROM core_prueba_sin_volcado;" "9012_prueba_rompe.sql=DROP TABLE core_prueba_sin_volcado;" "9013_prueba_falla.sql=ESTO NO ES SQL;"
detenido_dec214() {  # salida momento
  grep -qF "No se pudo volcar la base actual antes de $2" "$1" || { tail -30 "$1"; falla "DEC-214: no avisó que falló el volcado antes de $2"; }
  grep -q "quedó DETENIDO" "$1" && grep -q "Remedio:.*vuelva a correr el instalador" "$1" || { tail -10 "$1"; falla "DEC-214: el aviso no dice que el servicio quedó detenido ni el remedio"; }
  sleep 6   # más que la espera de reinicio del servicio: no debe levantarse solo
  # "inactive" exacto: un arranque que además se cae queda en activating o failed.
  local estado; estado="$(systemctl show -p ActiveState --value "$SERVICIO")"
  [ "$estado" = inactive ] || falla "DEC-214: el servicio no quedó detenido tras el volcado fallido (antes de $2): $estado"
  systemctl is-enabled --quiet "$SERVICIO" && falla "DEC-214: el servicio arrancaría solo al reiniciar el equipo (antes de $2)"
  if curl -fsS --max-time 5 --cacert "$CA" "https://localhost:$PUERTO/api/v1/core/salud" > /dev/null 2>&1; then falla "DEC-214: algo sigue respondiendo tras el volcado fallido"; fi
  [ -e "$CARPETA/actualizacion-en-curso" ] && [ -d "$CARPETA/previa" ] || falla "DEC-214: se perdió la marca o los archivos anteriores"
  [ -s "$(sed -n 's/^RESPALDO=//p' "$CARPETA/actualizacion-en-curso")" ] || falla "DEC-214: se perdió el respaldo previo"
  [ "$(consulta "SELECT COUNT(*) FROM information_schema.views WHERE table_schema='$BASE' AND table_name='core_prueba_vista_rota'")" = 1 ] || falla "DEC-214: se tocó la base sin haberla guardado"
}
if instalar "$T/v214/p" > "$T/sin-volcado.txt" 2>&1; then falla "DEC-214: la actualización con volcado fallido terminó bien"; fi
detenido_dec214 "$T/sin-volcado.txt" "volver a la versión anterior"
if instalar "$T/v214/p" > "$T/sin-volcado2.txt" 2>&1; then falla "DEC-214: la recuperación con volcado fallido terminó bien"; fi
detenido_dec214 "$T/sin-volcado2.txt" "recuperar"
pasa "DEC-214: si falla el volcado, al volver atrás o al recuperar, el servicio queda detenido, se avisa con el remedio y no se restaura"
consulta "DROP VIEW $BASE.core_prueba_vista_rota" > /dev/null || falla "DEC-214: no se pudo corregir la causa"
consulta "CREATE TABLE $BASE.core_prueba_capturado (marca VARCHAR(40)); INSERT INTO $BASE.core_prueba_capturado VALUES ('capturado-por-recapturar')" > /dev/null || falla "no se pudo escribir antes de recuperar"
if instalar "$T/v214/p" > "$T/con-volcado.txt" 2>&1; then falla "DEC-214: la corrida de recuperación no avisó que recuperó"; fi
grep -q "Se recuperó la versión" "$T/con-volcado.txt" || { tail -30 "$T/con-volcado.txt"; falla "DEC-214: corregida la causa no recuperó"; }
systemctl is-active --quiet "$SERVICIO" && systemctl is-enabled --quiet "$SERVICIO" || falla "DEC-214: tras recuperar el servicio no quedó arrancado y habilitado"
CONSERVADA_214="$(sed -n 's/^La base actual se conservó antes de recuperar en: //p' "$T/con-volcado.txt" | tail -1)"
[ -s "$CONSERVADA_214" ] && gunzip -c "$CONSERVADA_214" | grep -c 'capturado-por-recapturar' > /dev/null || falla "DEC-214: el volcado conservado no tiene lo capturado"
[ "$(consulta "SELECT COUNT(*) FROM information_schema.tables WHERE table_schema='$BASE' AND table_name='core_prueba_capturado'")" = 0 ] || falla "DEC-214: lo capturado se mezcló con la base restaurada"
instalar "$T/v5/p" > "$T/tras-214.txt" 2>&1 || { tail -30 "$T/tras-214.txt"; falla "DEC-214: tras recuperar, el instalador no volvió a correr"; }
[ -s "$CONSERVADA_214" ] && [ -s "$CONSERVADA_IN6" ] || falla "DEC-214: se borró un volcado conservado"
pasa "DEC-214: corregida la causa se recupera; lo capturado queda en el volcado conservado, sin mezclar, y no se borra"

echo "== Borrar todo en una carpeta que no es una instalación (IT-255, IN-8)"
mkdir -p "$CARPETA-in8/algo"; echo dato > "$CARPETA-in8/algo/archivo.txt"
if "$V1/desinstalar.sh" --carpeta "$CARPETA-in8" --nombre-servicio "$SERVICIO" --borrar-todo --confirmo-borrar-todo > "$T/in8.txt" 2>&1; then falla "IN-8: --borrar-todo aceptó una carpeta sin señales de instalación"; fi
grep -q "IN-8" "$T/in8.txt" || { cat "$T/in8.txt"; falla "IN-8: la negativa no dio su motivo"; }
[ -f "$CARPETA-in8/algo/archivo.txt" ] || falla "IN-8: la negativa borró la carpeta"
systemctl is-active --quiet "$SERVICIO" && [ -f "/etc/systemd/system/$SERVICIO.service" ] || falla "IN-8: la negativa detuvo o quitó el servicio instalado"
rm -rf "$CARPETA-in8"
pasa "IN-8: --borrar-todo se niega sin tocar nada si la carpeta no tiene configuración guardada ni secretos"

echo "== Autoridad creada antes de DEC-212 y su renovación (N-03)"
# Una autoridad sin límite de nombres (como las de antes): se conserva y se avisa; solo --renovar-autoridad la reemplaza.
openssl genrsa -out "$CARPETA/secretos/autoridad-local.key" 3072 2> /dev/null
openssl req -x509 -new -key "$CARPETA/secretos/autoridad-local.key" -sha256 -days 3650 -out "$CA" -subj "/CN=Autoridad local - Sucursal de prueba" \
  -addext "basicConstraints=critical,CA:true,pathlen:0" -addext "keyUsage=critical,keyCertSign,cRLSign" -addext "subjectKeyIdentifier=hash"
rm -f "$CARPETA/pki/autoridad-local.nombres" "$CARPETA/pki/servidor.pfx"
HUELLA_VIEJA="$(openssl x509 -in "$CA" -noout -fingerprint -sha256)"
instalar "$T/v5/p" > "$T/vieja.txt" 2>&1 || { tail -20 "$T/vieja.txt"; falla "N-03: con una autoridad anterior la reinstalación falló"; }
grep -q "sin límite de nombres" "$T/vieja.txt" || falla "N-03: no avisó que la autoridad anterior no limita sus nombres"
[ "$(openssl x509 -in "$CA" -noout -fingerprint -sha256)" = "$HUELLA_VIEJA" ] && [ ! -e "$CARPETA/pki/autoridad-local.nombres" ] || falla "N-03: la autoridad anterior se reemplazó sin pedirlo"
pasa "N-03: una autoridad anterior sin límite se conserva y se avisa (no se reemplaza en silencio)"
instalar "$T/v5/p" --renovar-autoridad > "$T/renovada.txt" 2>&1 || { tail -20 "$T/renovada.txt"; falla "N-03: --renovar-autoridad falló"; }
grep -q "la autoridad local es NUEVA" "$T/renovada.txt" || falla "N-03: no avisó que hay que volver a confiar en cada PC"
[ "$(openssl x509 -in "$CA" -noout -fingerprint -sha256)" != "$HUELLA_VIEJA" ] || falla "N-03: --renovar-autoridad no cambió la autoridad"
openssl x509 -in "$CA" -noout -text | grep -c 'X509v3 Name Constraints: critical' > /dev/null || falla "N-03: la autoridad renovada no limita sus nombres"
curl -fsS --cacert "$CA" --connect-to "$NOMBRE_PRUEBA:$PUERTO:127.0.0.1:$PUERTO" "https://$NOMBRE_PRUEBA:$PUERTO/api/v1/core/salud" | grep -q '"estado":"ok"' || falla "N-03: el servidor no responde con la autoridad renovada"
pasa "N-03: --renovar-autoridad crea una autoridad limitada, emite el certificado y avisa que hay que repetir confiar-pc"

echo "== Desinstalación conserva los datos"
"$V1/desinstalar.sh" --carpeta "$CARPETA" --nombre-servicio "$SERVICIO" > /dev/null
systemctl is-active --quiet "$SERVICIO.service" && falla "el servicio sigue activo"
[ -d "$CARPETA/respaldos" ] && [ -s "$CARPETA/secretos/mysql-aplicacion.clave" ] && [ -f "$CA" ] || falla "se perdieron respaldos o secretos"
[ ! -d "$CARPETA/servidor" ] || falla "quedó el servidor"
pasa "desinstalar quita el servicio y conserva respaldos, secretos y autoridad"
! ls "/etc/systemd/system/$RENOVAR_UNIDAD".* > /dev/null 2>&1 && ! systemctl is-active --quiet "$RENOVAR_UNIDAD.timer" && ! systemctl is-enabled --quiet "$RENOVAR_UNIDAD.timer" 2> /dev/null || falla "CA-314-12: desinstalar no quitó la tarea de renovación"
pasa "CA-314-12: desinstalar quita la tarea de renovación"
echo "== Base con datos (SPEC-INS-001 §5.1, D-23)"
AJENA=prueba_ajena; MEDIA=prueba_media
cnf_admin() {  # archivo: cuenta administradora del MySQL de la prueba
  ( umask 077
    if [ "$MODO" = instalar ]; then printf '[client]\nsocket=%s\nuser=root\npassword=%s\n' "$CARPETA/datos/mysql/mysql.sock" "$(cat "$CARPETA/secretos/mysql-administrador.clave")" > "$1"
    else printf '[client]\nhost=%s\nport=%s\nuser=%s\npassword=%s\n' "$MYSQL_ANF" "$MYSQL_PUERTO" "$PRUEBA_MYSQL_ADMIN_USUARIO" "$PLATAFORMA_MYSQL_ADMIN_CONTRASENA" > "$1"; fi )
}
administrar() { cnf_admin "$T/admin.cnf"; mysql --defaults-extra-file="$T/admin.cnf" -N "$@"; }
foto_mysql() {  # bases y cuentas, con sus privilegios
  cnf_admin "$T/admin.cnf"
  mysqldump --defaults-extra-file="$T/admin.cnf" --skip-dump-date --single-transaction --routines --triggers --events --no-tablespaces --set-gtid-purged=OFF --databases "$BASE" "$AJENA"
  administrar -e "SELECT User, Host, authentication_string FROM mysql.user ORDER BY 1, 2; SELECT * FROM mysql.db ORDER BY Db, User, Host; SELECT Db, User, Host, Table_name, Table_priv FROM mysql.tables_priv ORDER BY 1, 2, 3, 4"
}
conteos() { consulta "SELECT CONCAT_WS(' ', (SELECT COUNT(*) FROM core_organizacion), (SELECT COUNT(*) FROM core_empresa), (SELECT COUNT(*) FROM core_sucursal))"; }
niega_base() {  # texto-esperado paquete-y-opciones...
  local texto="$1"; shift
  if instalar "$T/v5/p" "$@" > "$T/niega.txt" 2>&1; then cat "$T/niega.txt"; falla "§5.1: debía negarse ($texto)"; fi
  grep -qF -- "$texto" "$T/niega.txt" || { tail -15 "$T/niega.txt"; falla "§5.1: la negativa no dice «$texto»"; }
}
instalar "$T/v5/p" > "$T/d5.txt" 2>&1 || { tail -30 "$T/d5.txt"; falla "D-P5: reinstalar tras desinstalar, con la configuración guardada, pidió algo más"; }
! grep -q 'ya tiene datos de esta sucursal' "$T/d5.txt" || falla "D-P5: la reinstalación no debía avisar de datos"
pasa "D-P5: reinstalar tras desinstalar, con la configuración guardada de la carpeta, sigue sin confirmación"
CONTEOS="$(conteos)"
administrar -e "CREATE DATABASE $AJENA; CREATE TABLE $AJENA.pedidos (id INT PRIMARY KEY); INSERT INTO $AJENA.pedidos VALUES (1)"
systemctl stop "$SERVICIO.service"
foto_mysql > "$T/foto-antes.txt"
cp "$CARPETA/configuracion/parametros-instalacion.env" "$T/parametros.guardados"
"$V1/desinstalar.sh" --carpeta "$CARPETA" --nombre-servicio "$SERVICIO" > /dev/null
niega_base "otra aplicación" --base-datos "$AJENA"
niega_base "otra aplicación" --base-datos "$AJENA" --confirmo-base-con-datos
niega_base "otra sucursal" --sucursal-codigo S2 --confirmo-base-con-datos
niega_base "otra sucursal" --identificador-fiscal XEXX010101000 --confirmo-base-con-datos
cmp -s "$T/parametros.guardados" "$CARPETA/configuracion/parametros-instalacion.env" || falla "§5.1: una negativa cambió la configuración guardada"
mv "$CARPETA/configuracion/parametros-instalacion.env" "$T/parametros.guardados"
niega_base "--confirmo-base-con-datos"
if [ "$MODO" = existente ]; then
  niega_base "--confirmo-base-con-datos" --carpeta "$CARPETA-d23"
  [ ! -e "$CARPETA-d23" ] || falla "D-P1: la negativa creó la carpeta"
  if PLATAFORMA_MYSQL_ADMIN_CONTRASENA=incorrecta-de-prueba instalar "$T/v5/p" --carpeta "$CARPETA-d23" --confirmo-base-con-datos > "$T/niega.txt" 2>&1; then falla "D-P3: siguió sin poder comprobar la base"; fi
  grep -q "no se pudo comprobar" "$T/niega.txt" && [ ! -e "$CARPETA-d23" ] || { tail -15 "$T/niega.txt"; falla "D-P3: no se negó sin cambiar nada"; }
fi
foto_mysql > "$T/foto-despues.txt"
diff "$T/foto-antes.txt" "$T/foto-despues.txt" > /dev/null || falla "§5.1: una negativa cambió las bases o las cuentas"
pasa "§5.1: otra aplicación, otra sucursal, la misma sin confirmación y la que no se comprueba se niegan sin cambiar bases ni cuentas"
instalar "$T/v5/p" --confirmo-base-con-datos --organizacion "Otro nombre de organizacion" > "$T/confirmada.txt" 2>&1 || { tail -30 "$T/confirmada.txt"; falla "§5.1: la misma sucursal con confirmación no instaló"; }
grep -q "AVISO: la base" "$T/confirmada.txt" || falla "§5.1: con confirmación no avisó"
[ "$(conteos)" = "$CONTEOS" ] || falla "§5.1: instalar sobre la misma sucursal duplicó la organización, la empresa o la sucursal ($(conteos) y eran $CONTEOS)"
curl -fsS --cacert "$CA" "https://localhost:$PUERTO/api/v1/core/salud" | grep -q '"estado":"ok"' || falla "§5.1: tras confirmar el servicio no responde"
pasa "§5.1: la misma sucursal sigue solo con la confirmación, sin duplicar sus datos"
consulta "INSERT INTO core_prueba_buena VALUES (11)" || falla "N-01: no se pudo preparar el dato de la prueba"
"$V1/desinstalar.sh" --carpeta "$CARPETA" --nombre-servicio "$SERVICIO" > /dev/null
echo "== Instalación nueva sobre una base con datos: respaldo antes de migrar (DEC-212, N-01)"
variante "$T/v5/p" "$VER1-h" "$T/v8/p" "9006_prueba_n01_antes.sql=CREATE TABLE core_prueba_n01 (id INT PRIMARY KEY) ENGINE=InnoDB;" "9007_prueba_falla.sql=ESTO NO ES SQL;"
if instalar "$T/v8/p" --confirmo-base-con-datos > "$T/n01.txt" 2>&1; then falla "N-01: la instalación con migración rota terminó bien"; fi
grep -q "N-01: la base '$BASE' ya tiene datos; respaldo antes de migrar" "$T/n01.txt" && grep -q "Las migraciones fallaron; la base '$BASE' se devolvió" "$T/n01.txt" || { tail -20 "$T/n01.txt"; falla "N-01: no respaldó antes de migrar ni devolvió la base"; }
RESPALDO_N01="$(sed -n "s/.*respaldo antes de migrar: //p" "$T/n01.txt" | head -1)"
[ -s "$RESPALDO_N01" ] && gunzip -c "$RESPALDO_N01" | grep -c "core_prueba_buena" > /dev/null || falla "N-01: el respaldo previo no está o no tiene la base"
[ "$(consulta "SELECT COUNT(*) FROM information_schema.tables WHERE table_schema='$BASE' AND table_name='core_prueba_n01'")" = 0 ] || falla "N-01: la base quedó a medias con lo que alcanzó la migración fallida"
[ "$(consulta "SELECT id FROM core_prueba_buena")" = 11 ] && [ "$(conteos)" = "$CONTEOS" ] || falla "N-01: la base devuelta no conserva sus datos"
instalar "$T/v5/p" > "$T/n01b.txt" 2>&1 || { tail -30 "$T/n01b.txt"; falla "N-01: tras devolver la base, repetir con una versión buena falló"; }
[ "$(consulta "SELECT id FROM core_prueba_buena")" = 11 ] || falla "N-01: la repetición perdió los datos"
pasa "N-01: sobre una base con datos se respalda antes de migrar; si la migración falla, la base vuelve a como estaba y se puede repetir"
"$V1/desinstalar.sh" --carpeta "$CARPETA" --nombre-servicio "$SERVICIO" > /dev/null
variante "$T/v5/p" "$VER1-g" "$T/v7/p" "9006_prueba_falla.sql=ESTO NO ES SQL;"
if instalar "$T/v7/p" --base-datos "$MEDIA" > "$T/media.txt" 2>&1; then falla "la instalación limpia con migración rota terminó bien"; fi
grep -q "Las migraciones fallaron" "$T/media.txt" || { tail -30 "$T/media.txt"; falla "la instalación a medias no llegó a migrar"; }
instalar "$T/v5/p" --base-datos "$MEDIA" > "$T/media2.txt" 2>&1 || { tail -30 "$T/media2.txt"; falla "D-P5: repetir una instalación limpia que falló a medias no funcionó sin confirmación"; }
pasa "D-P5: una instalación limpia que falló a medias se repite sin confirmación"
"$V1/desinstalar.sh" --carpeta "$CARPETA" --nombre-servicio "$SERVICIO" > /dev/null
echo "== AC-INS-257-07: catálogos del SAT dañados en una instalación nueva (modo 2): continúa, marca pendientes, código 4, reintento"
variante "$T/v5/p" "$VER1-sat" "$T/v9/p"
printf 'esto no es un zip' > "$T/v9/p/catalogos/catalogos-sat.zip"; "$(dirname "${BASH_SOURCE[0]}")/../comun/huella.sh" "$T/v9/p" --escribir > /dev/null
rc=0; instalar "$T/v9/p" --base-datos prueba_sat > "$T/sat-roto.txt" 2>&1 || rc=$?
[ "$rc" -eq 4 ] || { tail -20 "$T/sat-roto.txt"; falla "AC-INS-257-07: con el ZIP dañado debía salir con 4 y salió con $rc"; }
grep -q "CATÁLOGOS SAT PENDIENTES" "$T/sat-roto.txt" && grep -q "cargar-catalogos-fiscales" "$T/sat-roto.txt" || falla "AC-INS-257-07: falta el aviso final con el comando para repetir"
curl -fsS --cacert "$CA" "https://localhost:$PUERTO/api/v1/core/salud" | grep -q '"estado":"ok"' || falla "AC-INS-257-07: la instalación con aviso debía quedar funcionando"
[ "$(marca_actual)" = "tipo=productiva catalogos=pendientes " ] || falla "AC-INS-257-07: la marca debía quedar en catálogos pendientes (es: $(marca_actual))"
# El comando corre como el usuario del servicio: el ZIP bueno va en un directorio que ese usuario puede leer (el repositorio vive en un directorio personal cerrado).
SAT_LEGIBLE="$(mktemp -d /tmp/sat-bueno.XXXXXX)"; chmod 755 "$SAT_LEGIBLE"; cp "$SAT_ZIP" "$SAT_LEGIBLE/catalogos-sat.zip"; chmod 644 "$SAT_LEGIBLE/catalogos-sat.zip"
rc=0; "$CARPETA/comando.sh" cargar-catalogos-fiscales "$SAT_LEGIBLE/catalogos-sat.zip" > "$T/sat-reintento.txt" 2>&1 || rc=$?
[ "$rc" -eq 0 ] || { echo "salida cruda del reintento (código $rc):" >&2; cat "$T/sat-reintento.txt" >&2; rm -rf "${SAT_LEGIBLE:?}"; falla "AC-INS-257-07: el reintento con el ZIP bueno falló (código $rc)"; }
rm -rf "${SAT_LEGIBLE:?}"
[ "$(marca_actual)" = "tipo=productiva catalogos=cargados " ] || falla "AC-INS-257-07: el reintento debía dejar los catálogos cargados (es: $(marca_actual))"
pasa "AC-INS-257-07: ZIP dañado = instalada, salida 4, catálogos pendientes y aviso; el reintento los deja cargados"
"$V1/desinstalar.sh" --carpeta "$CARPETA" --nombre-servicio "$SERVICIO" > /dev/null
echo "RESULTADO: todo pasa"
