#!/usr/bin/env bash
# Pruebas de confiar-central.sh y de la confianza solo del enlace (IT-1265; SPEC-INS-002 CA-15, CA-17 y CA-21, y sus casos de falla).
# CAMBIA /etc/hosts y el almacén de confianza del sistema (y al terminar los deja como estaban) y, con --paquete, instala de verdad: úsela solo en una
# máquina o un contenedor de prueba. Autoridades, certificados y llaves nacen al correr. Termina con código distinto de 0 si algo falla.
#
# Uso: sudo probar-confiar-central-linux.sh [--guiones CARPETA] [--paquete P.tar.gz [--mysql instalar|existente] [--puerto 8448] [--mysql-puerto 3393]
#                                           [--mysql-anfitrion H] [--paquete-mysql ARCHIVO]]
#      Sin --paquete: el guion, sobre una instalación simulada (systemctl de mentira). Con --paquete: además, el servidor real con la cuenta del
#      servicio (comando.sh enlazar-central), al actualizar y al respaldar y restaurar.
#      Con --mysql existente: PRUEBA_MYSQL_ADMIN_USUARIO y PLATAFORMA_MYSQL_ADMIN_CONTRASENA en el entorno (y PRUEBA_MYSQL_HOST_USUARIO='%').
set -euo pipefail
AQUI="$(cd "$(dirname "$(readlink -f "${BASH_SOURCE[0]}")")" && pwd)"
GUIONES="$AQUI/../linux"; PAQUETE_TGZ=""; MODO=instalar; PUERTO=8448; MYSQL_PUERTO=3393; MYSQL_ANF=127.0.0.1; PQ_MYSQL=""
while [ $# -gt 0 ]; do
  case "$1" in
    --guiones) GUIONES="$2";; --paquete) PAQUETE_TGZ="$2";; --mysql) MODO="$2";; --puerto) PUERTO="$2";; --mysql-puerto) MYSQL_PUERTO="$2";;
    --mysql-anfitrion) MYSQL_ANF="$2";; --paquete-mysql) PQ_MYSQL="$2";;
    *) echo "Opción desconocida: $1" >&2; exit 2;;
  esac; shift 2
done
[ "$(id -u)" -eq 0 ] || { echo "Use sudo" >&2; exit 1; }
[ -z "$PAQUETE_TGZ" ] || PAQUETE_TGZ="$(readlink -f "$PAQUETE_TGZ")"
[ -d /usr/local/share/ca-certificates ] && command -v update-ca-certificates > /dev/null || { echo "Se necesita update-ca-certificates (Debian o Ubuntu)" >&2; exit 2; }
command -v python3 > /dev/null || { echo "Se necesita python3" >&2; exit 2; }

CENTRAL=central.it1265.test; OTRO=otro.it1265.test
SIM=/opt/prueba-confiar-sim; CARPETA=/opt/prueba-confiar; SERVICIO=prueba-confiar; BASE=prueba_confiar
T="$(mktemp -d)"; chmod 755 "$T"; mkdir "$T/c" "$T/bin" "$T/disco"
cp -p /etc/hosts "$T/hosts.original"
ANCLA=/usr/local/share/ca-certificates/it1265-ajena.crt
SERVIDORES=()
pasa() { echo "PASA   $*"; }
falla() {
  echo "FALLA  $*" >&2; [ ! -f "$T/salida.txt" ] || tail -25 "$T/salida.txt" >&2
  [ -z "$PAQUETE_TGZ" ] || journalctl -u "$SERVICIO.service" -n 15 --no-pager 2> /dev/null || true
  exit 1
}
# IT-1307: lo que usa limpiar() se define antes de armar la trampa; una falla temprana lo llama igual.
apagar_servidores() {  # solo los que levantó esta prueba: los termina por su PID y espera a que acaben
  local p
  for p in "${SERVIDORES[@]:-}"; do [ -z "$p" ] || { kill "$p" 2> /dev/null; wait "$p" 2> /dev/null; } || true; done
  SERVIDORES=()
}
sql_admin() {
  ( umask 077; printf '[client]\nhost=%s\nport=%s\nuser=%s\npassword=%s\n' "$MYSQL_ANF" "$MYSQL_PUERTO" "$PRUEBA_MYSQL_ADMIN_USUARIO" "$PLATAFORMA_MYSQL_ADMIN_CONTRASENA" > "$T/admin.cnf" )
  mysql --defaults-extra-file="$T/admin.cnf" -e "$1"; rm -f "$T/admin.cnf"
}
borrar_mysql_existente() {
  [ "$MODO" = existente ] || return 0
  local h sql="DROP DATABASE IF EXISTS $BASE;"
  for h in localhost 127.0.0.1 %; do sql="$sql DROP USER IF EXISTS 'plataforma_app'@'$h'; DROP USER IF EXISTS 'plataforma_mig'@'$h';"; done
  sql_admin "$sql"
}
limpiar() {
  set +e
  local d c
  apagar_servidores
  d="$(ls -d "$T"/v1/*/ 2> /dev/null | head -1)"
  [ -n "$d" ] && "$d/desinstalar.sh" --carpeta "$CARPETA" --nombre-servicio "$SERVICIO" --borrar-todo --confirmo-borrar-todo > /dev/null 2>&1
  if [ -n "$PAQUETE_TGZ" ]; then borrar_mysql_existente; fi
  mountpoint -q "$T/disco" 2> /dev/null && umount "$T/disco"
  command -v ufw > /dev/null && ufw delete allow "$PUERTO/tcp" > /dev/null 2>&1
  cat "$T/hosts.original" > /etc/hosts
  rm -f "$ANCLA"; update-ca-certificates --fresh > /dev/null 2>&1
  rm -rf "$T" "$SIM"
}
trap limpiar EXIT

# ---------------------------------------------------------------- certificados de prueba
SIN4='excluded;IP:0.0.0.0/0.0.0.0'; SIN6='excluded;IP:0:0:0:0:0:0:0:0/0:0:0:0:0:0:0:0'; TODAS="$SIN4,$SIN6"; SINSUB="excluded;DNS:.$CENTRAL"
SOLO_IP='permitted;IP:127.0.0.2/255.255.255.255'
autoridad() {  # nombre «restricciones»|- [basicConstraints] [critical,|nada]
  local critica="${4-critical,}"
  { printf '[req]\ndistinguished_name=dn\nprompt=no\nx509_extensions=v3\n[dn]\nCN=IT-1265 %s\n[v3]\nbasicConstraints=critical,%s\n' "$1" "${3:-CA:true,pathlen:0}"
    printf 'keyUsage=critical,keyCertSign,cRLSign\nextendedKeyUsage=serverAuth\nsubjectKeyIdentifier=hash\n'
    [ "$2" = - ] || printf 'nameConstraints=%s%s\n' "$critica" "$2"; } > "$T/c/$1.cnf"
  openssl req -x509 -newkey rsa:2048 -nodes -keyout "$T/c/$1.key" -out "$T/c/$1.crt" -sha256 -days 3 -config "$T/c/$1.cnf" 2> /dev/null
}
hoja() {  # nombre autoridad CN SAN
  printf '[req]\ndistinguished_name=dn\nprompt=no\n[dn]\nCN=%s\n[ext]\nbasicConstraints=critical,CA:false\nextendedKeyUsage=serverAuth\nauthorityKeyIdentifier=keyid\nsubjectAltName=%s\n' "$3" "$4" > "$T/c/$1.cnf"
  openssl req -new -newkey rsa:2048 -nodes -keyout "$T/c/$1.key" -out "$T/c/$1.csr" -config "$T/c/$1.cnf" 2> /dev/null
  openssl x509 -req -in "$T/c/$1.csr" -CA "$T/c/$2.crt" -CAkey "$T/c/$2.key" -CAcreateserial -out "$T/c/$1.crt" -days 2 -sha256 -extfile "$T/c/$1.cnf" -extensions ext 2> /dev/null
}
# IT-1335: la autoridad REAL y su certificado, con el código del central (preparar_red_local); así, si el central cambia lo que emite, esta prueba lo ve.
del_central() {  # nombre hoja [ip]
  local d="$T/central/$1"; mkdir -p "$d/pki"
  (
    die() { echo "ERROR: $*" >&2; exit 1; }; info() { :; }
    # shellcheck disable=SC2034  # las usa autoridad-central.sh
    PKI="$d/pki"; SEC="$d/secretos"; DOMINIO="$CENTRAL"; IP_CENTRAL="${3:-}"; USUARIO_CADDY=root
    # shellcheck source=../central/lib/autoridad-central.sh
    . "$AQUI/../central/lib/autoridad-central.sh"
    preparar_red_local
  ) || falla "el central no generó su autoridad ($1)"
  cp "$d/pki/autoridad-central.crt" "$T/c/$1.crt"; cp "$d/secretos/autoridad/autoridad-central.llave" "$T/c/$1.key"
  cp "$d/pki/central.crt" "$T/c/$2.crt"; cp "$d/secretos/certificado.llave" "$T/c/$2.key"
}
restriccion_de() { openssl x509 -in "$T/c/$1.crt" -noout -ext nameConstraints; }
huella() { openssl x509 -in "$T/c/$1.crt" -noout -fingerprint -sha256 | cut -d= -f2; }
echo "== Autoridades y certificados de prueba"
del_central buena central
del_central siguiente central2
del_central tercera central3
del_central conip conip-esa 127.0.0.2
# Las que se rechazan se arman a mano, cada una con UNA diferencia respecto de la real; «exacta» y «exactaip» comprueban que se parte de la real.
autoridad exacta "permitted;DNS:$CENTRAL,$SINSUB,$TODAS"
autoridad exactaip "permitted;DNS:$CENTRAL,$SINSUB,$SOLO_IP,$SIN6"
[ "$(restriccion_de exacta)" = "$(restriccion_de buena)" ] && [ "$(restriccion_de exactaip)" = "$(restriccion_de conip)" ] \
  || falla "las autoridades armadas a mano ya no parten de lo que emite el central: $(restriccion_de buena) $(restriccion_de conip)"
autoridad libre -
autoridad nocritica "permitted;DNS:$CENTRAL,$SINSUB,$TODAS" "" ""
autoridad noca "permitted;DNS:$CENTRAL,$SINSUB,$TODAS" "CA:false"
autoridad consub "permitted;DNS:$CENTRAL,$TODAS"
autoridad subajeno "permitted;DNS:$CENTRAL,excluded;DNS:.$OTRO,$TODAS"
autoridad sinpunto "permitted;DNS:$CENTRAL,excluded;DNS:$CENTRAL,$TODAS"
autoridad demas "permitted;DNS:$CENTRAL,$SINSUB,excluded;DNS:.$OTRO,$TODAS"
autoridad sinmencion "permitted;DNS:$CENTRAL,$SINSUB"
autoridad solo4 "permitted;DNS:$CENTRAL,$SINSUB,$SIN4"
autoridad solo6 "permitted;DNS:$CENTRAL,$SINSUB,$SIN6"
autoridad dosnombres "permitted;DNS:$CENTRAL,permitted;DNS:$OTRO,$SINSUB,$TODAS"
autoridad dominio "permitted;DNS:it1265.test,$SINSUB,$TODAS"
autoridad red "permitted;DNS:$CENTRAL,permitted;IP:127.0.0.0/255.255.255.0,$SINSUB,$SIN6"
autoridad ipconsub "permitted;DNS:$CENTRAL,$SOLO_IP,$SIN6"
autoridad ipsin6 "permitted;DNS:$CENTRAL,$SINSUB,$SOLO_IP"
autoridad correo "permitted;DNS:$CENTRAL,permitted;email:it1265.test,$SINSUB,$TODAS"
autoridad ajena "permitted;DNS:$CENTRAL,$SINSUB,$TODAS"
openssl req -x509 -key "$T/c/exacta.key" -out "$T/c/vencida.crt" -sha256 -config "$T/c/exacta.cnf" -not_before 20200101000000Z -not_after 20200102000000Z 2> /dev/null \
  || { cp "$T/c/exacta.cnf" "$T/c/v.cnf"; printf '[ca]\ndefault_ca=d\n[d]\ndatabase=%s/i\nserial=%s/s\nnew_certs_dir=%s\ndefault_md=sha256\npolicy=p\nx509_extensions=v3\n[p]\ncommonName=supplied\n' "$T/c" "$T/c" "$T/c" >> "$T/c/v.cnf"
       : > "$T/c/i"; echo 01 > "$T/c/s"; openssl req -new -key "$T/c/exacta.key" -config "$T/c/exacta.cnf" -out "$T/c/v.csr" 2> /dev/null
       openssl ca -batch -selfsign -config "$T/c/v.cnf" -keyfile "$T/c/exacta.key" -in "$T/c/v.csr" -out "$T/c/vencida.crt" -notext -startdate 20200101000000Z -enddate 20200102000000Z 2> /dev/null; }
[ -s "$T/c/vencida.crt" ] || falla "no se pudo crear la autoridad vencida"
cat "$T/c/buena.crt" "$T/c/buena.key" > "$T/c/conllave.crt"
cat "$T/c/buena.crt" "$T/c/siguiente.crt" > "$T/c/doble.crt"
echo "esto no es un certificado" > "$T/c/basura.crt"
hoja central-ajena ajena $CENTRAL "DNS:$CENTRAL"
hoja otronombre buena $OTRO "DNS:$OTRO"
hoja subdominio buena "sub.$CENTRAL" "DNS:sub.$CENTRAL"
hoja ipv4 buena $CENTRAL "DNS:$CENTRAL,IP:127.0.0.2"
hoja ipv6 buena $CENTRAL "DNS:$CENTRAL,IP:::1"
hoja conip-otra conip $CENTRAL "DNS:$CENTRAL,IP:127.0.0.3"
hoja conip-v6 conip $CENTRAL "DNS:$CENTRAL,IP:::1"
hoja conip-otronombre conip $OTRO "DNS:$OTRO"

# ---------------------------------------------------------------- servidor TLS de prueba: anota cada conexión y cada petición
cat > "$T/servidor.py" <<'PY'
import errno, http.server, socket, ssl, sys
crt, llave, ip, puerto, modo, registro = sys.argv[1:]
def anotar(t):
    with open(registro, "a") as f: f.write(t + "\n")
class Manejo(http.server.BaseHTTPRequestHandler):
    def responder(self, codigo, cuerpo):
        self.rfile.read(int(self.headers.get("Content-Length") or 0)); anotar("PETICION " + self.command + " " + self.path)
        self.send_response(codigo); self.send_header("Content-Type", "application/json"); self.send_header("Content-Length", str(len(cuerpo))); self.send_header("Connection", "close")
        self.end_headers(); self.wfile.write(cuerpo)
    def do_GET(self):
        self.responder(503 if modo == "degradado" else 200, b'{"estado":"ok","modo":"%s"}' % (b"sucursal" if modo == "sucursal" else b"central"))
    def do_POST(self): self.responder(422, b'{"codigo":"prueba.it1265"}')
    def log_message(self, *a): pass
class Servidor(http.server.ThreadingHTTPServer):
    address_family = socket.AF_INET6 if ":" in ip else socket.AF_INET
    daemon_threads = True
    def finish_request(self, peticion, cliente):
        anotar("CONEXION")
        try: seguro = contexto.wrap_socket(peticion, server_side=True)
        except (ssl.SSLError, OSError): return
        try: self.RequestHandlerClass(seguro, cliente, self)
        except (ssl.SSLError, OSError): pass
        finally: seguro.close()
contexto = ssl.SSLContext(ssl.PROTOCOL_TLS_SERVER); contexto.load_cert_chain(crt, llave)
try: s = Servidor((ip, int(puerto)), Manejo)
except OSError as e:
    if e.errno != errno.EADDRINUSE: raise
    anotar("OCUPADO"); sys.exit(1)
anotar("LISTO"); s.serve_forever()
PY
SIGUIENTE=44400
servir() {  # certificado [ip] [modo] -> PTO y REG
  # IT-1307: estos puertos caen en el rango de los efímeros y una conexión saliente puede tener tomado alguno: entonces se usa el siguiente.
  local i p
  while [ "$SIGUIENTE" -lt 44500 ]; do
    SIGUIENTE=$((SIGUIENTE + 1)); PTO=$SIGUIENTE; REG="$T/servidor-$PTO.log"; : > "$REG"
    python3 -I "$T/servidor.py" "$T/c/$1.crt" "$T/c/$1.key" "${2:-127.0.0.1}" "$PTO" "${3:-central}" "$REG" & p=$!; SERVIDORES+=("$p")
    for i in $(seq 100); do
      grep -q LISTO "$REG" && return 0
      kill -0 "$p" 2> /dev/null || break
      sleep 0.1
    done
    grep -q OCUPADO "$REG" || break
    echo "AVISO  el puerto $PTO está ocupado: se usa el siguiente"
  done
  falla "el servidor de prueba no arrancó ($1)"
}

foto_almacen() { { find /etc/ssl/certs /usr/local/share/ca-certificates -printf '%p %m %l\n' | LC_ALL=C sort; sha256sum /etc/ssl/certs/ca-certificates.crt; } | sha256sum; }
foto() { { find "$1/pki" -printf '%p %m %u %g\n' | LC_ALL=C sort; find "$1/pki" -type f -exec sha256sum {} + | LC_ALL=C sort; foto_almacen; sha256sum /etc/hosts; } | sha256sum; }
EN_HOSTS="[[:space:]]$CENTRAL([[:space:]]|\$)"   # el nombre completo: sub.$CENTRAL no cuenta
lineas_hosts() { grep -cE "$EN_HOSTS" /etc/hosts || true; }
# IT-1296: systemd-resolved sigue contestando unos segundos con una línea ya quitada de hosts. Si hosts no nombra al central, se espera a que la olvide:
# si no, confiar-central lo da por resuelto y no llega a escribir hosts.
sin_resolver() {
  grep -aqE -- "$EN_HOSTS" /etc/hosts && return 0
  local i; for i in $(seq 100); do [ -n "$(getent ahosts "$CENTRAL")" ] || return 0; sleep 0.1; done
  falla "$CENTRAL sigue resolviendo sin estar en /etc/hosts"
}

# ================================================================ parte 1: el guion, con una instalación simulada
echo "== El guion, con una instalación simulada"
cat > "$T/bin/systemctl" <<EOF2
#!/bin/sh
echo "\$*" >> "$T/systemctl.txt"
[ ! -e "$T/falla-reinicio" ] || [ "\$1" != restart ]
EOF2
chmod +x "$T/bin/systemctl"; : > "$T/systemctl.txt"
simular() {
  rm -rf "$SIM"; mkdir -p "$SIM/pki" "$SIM/configuracion" "$SIM/registro"; chmod 750 "$SIM/pki"
  echo "autoridad local de mentira" > "$SIM/pki/autoridad-local.crt"
  printf 'SERVICIO=prueba-simulada\nPUERTO=443\n' > "$SIM/configuracion/parametros-instalacion.env"
  printf 'Plataforma__Sincronizacion__AutoridadDelCentral=%s/pki/autoridad-central.crt\n' "$SIM" > "$SIM/configuracion/servidor.env"
  cat "$T/hosts.original" > /etc/hosts
}
RC=0
sim() { sin_resolver; RC=0; PATH="$T/bin:$PATH" timeout 120 bash "$GUIONES/confiar-central.sh" "$@" --carpeta "$SIM" > "$T/salida.txt" 2>&1 < /dev/null || RC=$?; }
G="$SIM/pki/autoridad-central.crt"
# La raíz «ajena» está de verdad en el almacén del sistema durante toda la prueba.
cp "$T/c/ajena.crt" "$ANCLA"; update-ca-certificates > /dev/null 2>&1

# IT-1335: lo que emite el central, la sucursal lo acepta (el nombre aún no resuelve: guarda y sale con 1).
acepta() {  # autoridad argumentos...
  local a="$1"; shift; simular
  sim --archivo "$T/c/$a.crt" --huella "$(huella "$a")" --nombre "$CENTRAL" "$@"
  [ "$RC" = 1 ] && cmp -s "$G" <(openssl x509 -in "$T/c/$a.crt") || falla "IT-1335: la autoridad que emite el central debía aceptarse ($a; salió $RC)"
  pasa "IT-1335: acepta la autoridad que emite el central ($a)"
}
acepta buena; acepta conip --ip-certificado 127.0.0.2 --puerto 44399
simular; ANTES="$(foto "$SIM")"
negado() {  # código descripción patrón argumentos...
  local codigo="$1" que="$2" patron="$3"; shift 3
  : > "$T/systemctl.txt"; sim "$@"
  [ "$RC" = "$codigo" ] || falla "$que: se esperaba salida $codigo y fue $RC"
  grep -qi -- "$patron" "$T/salida.txt" || falla "$que: el mensaje no dice «$patron»"
  [ "$(foto "$SIM")" = "$ANTES" ] || falla "$que: cambió pki/, el almacén del sistema o hosts"
  ! grep -q restart "$T/systemctl.txt" || falla "$que: reinició el servicio"
  pasa "CA-17: $que (salida $codigo, sin cambios)"
}
H="$(huella buena)"; H64="${H//:/}"
negado 2 "sin huella" "Falta --huella" --archivo "$T/c/buena.crt" --nombre $CENTRAL
negado 2 "huella vacía" "Falta el valor de --huella" --archivo "$T/c/buena.crt" --nombre $CENTRAL --huella ""
negado 2 "--si no existe" "desconocida" --archivo "$T/c/buena.crt" --nombre $CENTRAL --si
negado 2 "solo el principio de la huella" "64" --archivo "$T/c/buena.crt" --nombre $CENTRAL --huella "${H64:0:16}"
ULTIMO=0; [ "${H64: -1}" != 0 ] || ULTIMO=1
negado 3 "huella que solo cambia en el último dígito" "huella no coincide" --archivo "$T/c/buena.crt" --nombre $CENTRAL --huella "${H64:0:63}$ULTIMO"
negado 3 "huella de otra autoridad" "huella no coincide" --archivo "$T/c/buena.crt" --nombre $CENTRAL --huella "$(huella siguiente)"
negado 3 "archivo con una llave" "llave privada" --archivo "$T/c/conllave.crt" --nombre $CENTRAL --huella "$H"
negado 3 "archivo con dos certificados" "un solo certificado" --archivo "$T/c/doble.crt" --nombre $CENTRAL --huella "$H"
negado 3 "archivo que no es un certificado" "un solo certificado" --archivo "$T/c/basura.crt" --nombre $CENTRAL --huella "$H"
negar_autoridad() { local a="$1" que="$2" patron="$3"; shift 3; negado 3 "$que" "$patron" --archivo "$T/c/$a.crt" --huella "$(huella "$a")" --nombre $CENTRAL "$@"; }
negar_autoridad noca "no es autoridad" "no es una autoridad"
negar_autoridad vencida "autoridad vencida, y dice la hora del equipo" "este equipo dice que es"
negar_autoridad libre "sin restricción de nombres" "no limita los nombres"
negar_autoridad nocritica "restricción que no es crítica" "no es crítica"
negar_autoridad sinmencion "limita los nombres y no dice nada de las IP" "exactamente"
negar_autoridad solo4 "excluye las IPv4 y no las IPv6" "exactamente"
negar_autoridad solo6 "excluye las IPv6 y no las IPv4" "exactamente"
negar_autoridad consub "admite también los subdominios" "exactamente"
negar_autoridad subajeno "excluye los subdominios de otro nombre" "exactamente"
negar_autoridad sinpunto "excluye el propio nombre, no sus subdominios" "exactamente"
negar_autoridad demas "trae una exclusión de más" "exactamente"
negar_autoridad ipconsub "con --ip, admite también los subdominios" "exactamente" --ip-certificado 127.0.0.2
negar_autoridad ipsin6 "con --ip, no excluye las IPv6" "exactamente" --ip-certificado 127.0.0.2
negar_autoridad dosnombres "admite además otro nombre" "exactamente"
negar_autoridad dominio "admite todo el dominio" "exactamente"
negar_autoridad correo "restringe algo que no es nombre ni IP" "No se entiende"
negar_autoridad conip "admite una IP que no se dio" "exactamente"
negar_autoridad red "admite una red y no una IP" "exactamente" --ip-certificado 127.0.0.2
negar_autoridad conip "admite otra IP que la dada" "exactamente" --ip-certificado 127.0.0.3
negar_autoridad buena "no admite la IP dada" "exactamente" --ip-certificado 127.0.0.2
negado 3 "autoridad de otro nombre" "exactamente" --archivo "$T/c/buena.crt" --huella "$H" --nombre $OTRO
negado 3 "autoridad de un nombre más corto" "exactamente" --archivo "$T/c/buena.crt" --huella "$H" --nombre it1265.test
BUENA=(--archivo "$T/c/buena.crt" --huella "$H" --nombre "$CENTRAL")
sed -i 's/^Plataforma__Sinc.*//' "$SIM/configuracion/servidor.env"; negado 3 "versión instalada que no conoce el archivo" "Actualice la sucursal" "${BUENA[@]}"
simular; echo 'ROL=central' >> "$SIM/configuracion/parametros-instalacion.env"; negado 3 "un servidor central" "servidor central" "${BUENA[@]}"
simular; touch "$SIM/actualizacion-en-curso"; negado 3 "una actualización sin resolver" "actualización sin resolver" "${BUENA[@]}"
simular; echo "192.0.2.7 $CENTRAL" >> /etc/hosts; ANTES="$(foto "$SIM")"
negado 3 "el nombre ya resuelve a otra IP" "ya resuelve a otra IP (192.0.2.7)" "${BUENA[@]}" --ip-central 127.0.0.1
simular; ANTES="$(foto "$SIM")"
negado 3 "--quitar con una huella que no está" "No está guardada" --quitar "$H"
negado 2 "--probar con http" "https://" --probar --url http://$CENTRAL
negado 2 "--probar junto con --archivo" "no va con" --probar --url https://$CENTRAL --archivo "$T/c/buena.crt"

echo "== Guardar, probar, rotar y quitar"
ALMACEN="$(foto_almacen)"
sim "${BUENA[@]}"
[ "$RC" = 1 ] && [ -s "$G" ] && grep -q -- '--ip-central' "$T/salida.txt" || falla "si el nombre no resuelve, debía guardar, salir con 1 y sugerir --ip-central (salió $RC)"
pasa "el nombre no resuelve: guardada, salida 1 y sugiere --ip-central"
simular; servir central; P_BUENA=$PTO
: > "$T/systemctl.txt"
# La huella dictada: cuatro renglones, minúsculas, espacios y prefijo.
sim --archivo "$T/c/buena.crt" --nombre "Central.IT1265.test" --ip-central 127.0.0.1 --puerto "$P_BUENA" --huella "sha256: $(tr ':' ' ' <<< "$H" | tr 'A-F' 'a-f' | fold -w 24)"
[ "$RC" = 0 ] || falla "con todo correcto debía salir con 0 (salió $RC)"
cmp -s "$G" <(openssl x509 -in "$T/c/buena.crt") && [ "$(stat -c '%a %U' "$G")" = "644 root" ] || falla "no quedó guardado justo ese certificado, 644 de root"
[ "$(lineas_hosts)" = 1 ] && [ "$(getent hosts $CENTRAL | awk '{print $1}')" = 127.0.0.1 ] || falla "hosts no quedó con una línea"
grep -q 'restart prueba-simulada.service' "$T/systemctl.txt" || falla "no reinició el servicio"
[ "$(foto_almacen)" = "$ALMACEN" ] || falla "CA-15 (d): cambió el almacén del sistema"
pasa "correcto: guarda solo la autoridad, escribe hosts, reinicia y prueba; el almacén del sistema queda igual"
sim "${BUENA[@]}" --ip-central 127.0.0.1 --puerto "$P_BUENA"
[ "$RC" = 0 ] && [ "$(grep -c 'BEGIN CERT' "$G")" = 1 ] && [ "$(lineas_hosts)" = 1 ] || falla "repetir no debía duplicar nada"
pasa "repetir no duplica ni la autoridad ni la línea de hosts"

probado() {  # paso-que-falla|0 descripción patrón url
  local n="$1" que="$2" patron="$3" i; ANTES="$(foto "$SIM")"; : > "$T/systemctl.txt"
  sim --probar --url "$4"
  [ "$RC" = "$([ "$n" = 0 ] && echo 0 || echo 1)" ] || falla "--probar, $que: salió $RC"
  for i in 1 2 3 4; do
    if [ "$n" = 0 ] || [ "$i" -lt "$n" ]; then grep -q "^PASA   $i\." "$T/salida.txt" || falla "--probar, $que: el paso $i debía dar PASA"
    else grep -q "^FALLA  $i\." "$T/salida.txt" || falla "--probar, $que: el paso $i debía dar FALLA"; fi
  done
  [ -z "$patron" ] || grep -qi -- "$patron" <<< "$(grep "^FALLA  $n\." "$T/salida.txt")" || falla "--probar, $que: no dice «$patron»"
  [ "$(foto "$SIM")" = "$ANTES" ] && [ ! -s "$T/systemctl.txt" ] || falla "--probar, $que: cambió algo"
  pasa "--probar: $que"
}
probado 0 "los cuatro pasos en PASA" "" "https://$CENTRAL:$P_BUENA"
probado 1 "el nombre no resuelve" "DNS o --ip-central" "https://nadie.it1265.test"
probado 2 "el puerto no responde" "VPN, ruta, reenvío o cortafuegos" "https://$CENTRAL:44399"
servir central-ajena; P_AJENA=$PTO
probado 3 "CA-15 (c): la firmó otra autoridad, aunque esté en el almacén del sistema" "otra autoridad" "https://$CENTRAL:$P_AJENA"
servir otronombre; probado 3 "certificado de otro nombre" "otro nombre\|no puede emitir" "https://$CENTRAL:$PTO"
echo "127.0.0.1 $OTRO sub.$CENTRAL" >> /etc/hosts
probado 3 "CA-15 (b): la autoridad no puede emitir para otro nombre" "no puede emitir" "https://$OTRO:$PTO"
servir subdominio; probado 3 "IT-1335: la autoridad no puede emitir para un subdominio" "no puede emitir" "https://sub.$CENTRAL:$PTO"
servir ipv4 127.0.0.2; probado 3 "CA-15 (b): la autoridad no puede emitir para una IP" "no puede emitir" "https://127.0.0.2:$PTO"
servir central 127.0.0.1 sucursal; probado 4 "contesta otro servidor" "otro servidor" "https://$CENTRAL:$PTO"
servir central 127.0.0.1 degradado; probado 4 "el central no está sano" "no está sano" "https://$CENTRAL:$PTO"
{ cat "$T/c/siguiente.crt"; echo sobra; } > "$G"; sim --probar --url "https://$CENTRAL:$P_BUENA"; [ "$RC" = 1 ] && grep -q 'dañado' "$T/salida.txt" || falla "--probar no avisó de lo que sobra en el archivo"
echo basura > "$G"; sim --probar --url "https://$CENTRAL:$P_BUENA"; [ "$RC" = 1 ] && grep -q 'dañado' "$T/salida.txt" || falla "--probar no avisó del archivo dañado"
ANTES="$(foto "$SIM")"; negado 3 "con el archivo guardado dañado" "dañado" "${BUENA[@]}"
rm -f "$G"
probado 0 "central público, sin autoridad guardada: vale el almacén del sistema" "" "https://$CENTRAL:$P_AJENA"
probado 3 "sin autoridad guardada, un central en red local" "falta confiar-central" "https://$CENTRAL:$P_BUENA"

sim "${BUENA[@]}" --puerto "$P_BUENA"; [ "$RC" = 0 ] || falla "guardar de nuevo salió con $RC"
sim --archivo "$T/c/siguiente.crt" --huella "$(huella siguiente)" --nombre $CENTRAL --puerto "$P_BUENA"
[ "$RC" = 0 ] && [ "$(grep -c 'BEGIN CERT' "$G")" = 2 ] || falla "la segunda autoridad debía agregarse sin quitar la primera (salió $RC)"
servir central2; probado 0 "rotación: el central ya usa la segunda" "" "https://$CENTRAL:$PTO"
probado 0 "rotación: el central todavía usa la primera" "" "https://$CENTRAL:$P_BUENA"
ANTES="$(foto "$SIM")"; negado 3 "una tercera autoridad" "dos autoridades" --archivo "$T/c/tercera.crt" --huella "$(huella tercera)" --nombre $CENTRAL
sim --quitar "$H"; [ "$RC" = 0 ] && cmp -s "$G" <(openssl x509 -in "$T/c/siguiente.crt") && [ "$(lineas_hosts)" = 1 ] || falla "--quitar debía dejar la otra autoridad y hosts"
sim --quitar "$(huella siguiente)"; [ "$RC" = 0 ] && [ ! -e "$G" ] && [ "$(lineas_hosts)" = 0 ] || falla "--quitar la última debía quitar el archivo y la línea de hosts"
pasa "--quitar retira una; con la última, también el archivo y la línea de hosts"

# La línea de otra instalación cuya carpeta empieza igual (…-sim y …-sim2) no es la propia.
simular; DE_OTRA="# plataforma confiar-central ${SIM}2"; VECINA="192.0.2.9 vecino.it1265.test $DE_OTRA"; echo "$VECINA" >> /etc/hosts
sim "${BUENA[@]}" --ip-central 127.0.0.1 --puerto "$P_BUENA"
[ "$RC" = 0 ] && grep -qxF "$VECINA" /etc/hosts || falla "guardar borró de hosts la línea de ${SIM}2 (salió $RC)"
sim --quitar "$H"
[ "$RC" = 0 ] && [ "$(lineas_hosts)" = 0 ] && grep -qxF "$VECINA" /etc/hosts || falla "--quitar borró de hosts la línea de ${SIM}2 (salió $RC)"
sim "${BUENA[@]}" --ip-central 127.0.0.1 --puerto "$P_BUENA"; [ "$RC" = 0 ] || falla "guardar junto a la línea de otra instalación salió con $RC"
echo "192.0.2.7 $CENTRAL $DE_OTRA" >> /etc/hosts; ANTES="$(foto "$SIM")"
negado 3 "la línea de otra instalación da otra IP al nombre" "ya resuelve a otra IP (192.0.2.7)" "${BUENA[@]}" --ip-central 127.0.0.1
pasa "la línea de hosts de otra instalación (${SIM}2) ni se borra ni se toma como propia"

# Una línea ajena con bytes que no son UTF-8, o con un NUL, queda byte por byte: sin LC_ALL=C ni -a, grep la descarta al reescribir hosts.
simular; printf '192.0.2.8 vecino.it1265.test # Compa\xf1\xeda\n# nulo \0 fin\n' >> /etc/hosts; cp /etc/hosts "$T/hosts.ajeno"
con_propia() { cat "$T/hosts.ajeno"; echo "127.0.0.1 $CENTRAL # plataforma confiar-central $SIM"; }
for vez in primera segunda; do
  LC_ALL=C.UTF-8 sim "${BUENA[@]}" --ip-central 127.0.0.1 --puerto "$P_BUENA"
  [ "$RC" = 0 ] && cmp -s /etc/hosts <(con_propia) || falla "la $vez escritura de hosts cambió bytes de líneas ajenas (salió $RC)"
done
LC_ALL=C.UTF-8 sim --quitar "$H"
[ "$RC" = 0 ] && cmp -s /etc/hosts "$T/hosts.ajeno" || falla "--quitar cambió bytes de líneas ajenas de hosts (salió $RC)"
pasa "las líneas de hosts con bytes que no son UTF-8 se conservan intactas"
# Si hosts no se puede leer completo, no se reescribe con lo que se alcanzó a leer.
mkdir "$T/roto"; printf '#!/bin/sh\ncase "$1" in -*vE) exit 2;; esac\nexec %s "$@"\n' "$(command -v grep)" > "$T/roto/grep"; chmod +x "$T/roto/grep"
PATH="$T/roto:$PATH" sim "${BUENA[@]}" --ip-central 127.0.0.1 --puerto "$P_BUENA"
[ "$RC" = 1 ] && grep -q 'no se pudo escribir /etc/hosts' "$T/salida.txt" && cmp -s /etc/hosts "$T/hosts.ajeno" || falla "con hosts ilegible no debía reescribirlo (salió $RC)"
pasa "si hosts no se puede leer, no se reescribe"

# IT-1307: confiar-central nunca deja hosts vacío ni recortado. TMPDIR propio: ahí quedan las copias que haga el guion.
mkdir "$T/tmp" "$T/disco-lleno"
identidad() { stat -c '%i %a %u %g' /etc/hosts; }
IDENTIDAD="$(identidad)"
con_ip=("${BUENA[@]}" --ip-central 127.0.0.1 --puerto "$P_BUENA")
sin_copias() { rm -rf "$T/tmp" "$T/escrituras"; mkdir "$T/tmp"; }
copia_integra() {  # descripción archivo-con-lo-que-había: queda una sola copia, igual a eso, y el mensaje dice dónde
  local copias=("$T/tmp"/*)
  [ "${#copias[@]}" = 1 ] && cmp -s "${copias[0]}" "$2" && grep -qF "${copias[0]}" "$T/salida.txt" || falla "$1: debía quedar una copia íntegra de hosts y decir dónde"
}
# Ni un byte se puede escribir en hosts (tope 0): debe quedar intacto, no vacío. El dd cubre la escritura del guion; el cat, una vuelta a «cat >», que
# trunca al redirigir.
cat > "$T/disco-lleno/dd" <<SIM_DD
#!/bin/bash
case "\$*" in *of=/etc/hosts*) trap '' XFSZ; ulimit -f 0;; esac
exec "$(command -v dd)" "\$@"
SIM_DD
cat > "$T/disco-lleno/cat" <<SIM_CAT
#!/bin/bash
[ ! /proc/self/fd/1 -ef /etc/hosts ] || { trap '' XFSZ; ulimit -f 0; }
exec "$(command -v cat)" "\$@"
SIM_CAT
chmod 755 "$T/disco-lleno/dd" "$T/disco-lleno/cat"
simular; sin_copias; cp /etc/hosts "$T/hosts.antes"
TMPDIR="$T/tmp" PATH="$T/disco-lleno:$PATH" sim "${con_ip[@]}"
rm -f "$T/disco-lleno/cat"
cmp -s /etc/hosts "$T/hosts.antes" && [ "$(identidad)" = "$IDENTIDAD" ] || falla "sin poder escribir, hosts quedó recortado o cambió (salió $RC)"
[ "$RC" = 1 ] && grep -q 'no se pudo escribir /etc/hosts' "$T/salida.txt" && grep -qF '/etc/hosts sigue como estaba' "$T/salida.txt" \
  || falla "sin poder escribir debía salir con 1 y decir que hosts sigue como estaba (salió $RC)"
copia_integra "sin poder escribir" "$T/hosts.antes"
pasa "sin poder escribir ni un byte, hosts queda intacto, no vacío"
# Disco lleno de verdad: el dd que escribe hosts corre con un tope de 8 KiB por archivo y hosts con la línea nueva ya no cabe: el sistema corta la escritura
# a la mitad (vale también como root). El resto del guion corre sin tope.
relleno() { local n=$((8180 - $(stat -c %s /etc/hosts))); [ "$n" -gt 2 ] || falla "el hosts de prueba es demasiado grande"; printf '#%*s\n' $((n - 2)) '' >> /etc/hosts; }
cat > "$T/disco-lleno/dd" <<SIM_DD
#!/bin/bash
case "\$*" in *of=/etc/hosts*) trap '' XFSZ; ulimit -f 8;; esac
exec "$(command -v dd)" "\$@"
SIM_DD
chmod 755 "$T/disco-lleno/dd"
simular; sin_copias; relleno; cp /etc/hosts "$T/hosts.antes"
TMPDIR="$T/tmp" PATH="$T/disco-lleno:$PATH" sim "${con_ip[@]}"
[ "$RC" = 1 ] && grep -q 'no se pudo escribir /etc/hosts' "$T/salida.txt" && grep -q 'File too large' "$T/salida.txt" || falla "con el disco lleno debía salir con 1 y decirlo (salió $RC)"
cmp -s /etc/hosts "$T/hosts.antes" && [ "$(identidad)" = "$IDENTIDAD" ] || falla "con el disco lleno cambió hosts, su propietario o sus permisos"
grep -qF '/etc/hosts sigue como estaba' "$T/salida.txt" || falla "con el disco lleno no dijo que hosts sigue como estaba"
copia_integra "disco lleno" "$T/hosts.antes"
pasa "con el disco lleno, hosts queda como estaba y la copia se conserva"
# Fallo inyectado: un dd que deja hosts recortado las primeras $FALLOS veces que escribe en él.
cat > "$T/disco-lleno/dd" <<SIM_DD
#!/bin/sh
case "\$*" in *of=/etc/hosts*) ;; *) exec "$(command -v dd)" "\$@";; esac
n=\$(wc -l < "$T/escrituras" 2> /dev/null || echo 0); echo x >> "$T/escrituras"
[ "\$n" -ge "\$FALLOS" ] && exec "$(command -v dd)" "\$@"
printf 'roto' > /etc/hosts; exit 1
SIM_DD
for FALLOS in 1 99; do
  export FALLOS
  simular; sin_copias; cp /etc/hosts "$T/hosts.antes"
  TMPDIR="$T/tmp" PATH="$T/disco-lleno:$PATH" sim "${con_ip[@]}"
  [ "$RC" = 1 ] && grep -q 'no se pudo escribir /etc/hosts' "$T/salida.txt" || falla "escritura cortada ($FALLOS): debía salir con 1 (salió $RC)"
  copia_integra "escritura cortada ($FALLOS)" "$T/hosts.antes"
  if [ "$FALLOS" = 1 ]; then cmp -s /etc/hosts "$T/hosts.antes" && grep -qF '/etc/hosts sigue como estaba' "$T/salida.txt" || falla "escritura cortada: no repuso hosts"
  else grep -qF '/etc/hosts puede haber quedado incompleto' "$T/salida.txt" || falla "si no puede reponer hosts debía decirlo"; fi
done
pasa "con la escritura cortada repone hosts; si no puede, conserva la copia íntegra y dice dónde"
# --quitar con la escritura cortada: la autoridad se retira y el servicio se reinicia, pero sale con 1 y dice qué línea borrar.
simular; sin_copias; sim "${con_ip[@]}"; [ "$RC" = 0 ] || falla "guardar antes de --quitar salió con $RC"
cp /etc/hosts "$T/hosts.antes"; : > "$T/systemctl.txt"; export FALLOS=1
TMPDIR="$T/tmp" PATH="$T/disco-lleno:$PATH" sim --quitar "$H"
[ "$RC" = 1 ] && [ ! -e "$G" ] && grep -q 'restart prueba-simulada.service' "$T/systemctl.txt" && grep -q 'no se pudo quitar de /etc/hosts' "$T/salida.txt" \
  && cmp -s /etc/hosts "$T/hosts.antes" || falla "--quitar con la escritura cortada: debía reiniciar, salir con 1 y dejar hosts como estaba (salió $RC)"
pasa "--quitar que no puede escribir hosts: reinicia, sale con 1 y dice qué línea borrar"
# Una señal a media escritura no deja hosts a medias. Llega al guion y al dd, como desde una terminal.
printf '#!/bin/sh\ncase "$*" in *of=/etc/hosts*) kill -$SENAL $PPID $$;; esac\nexec %s "$@"\n' "$(command -v dd)" > "$T/disco-lleno/dd"
for SENAL in HUP INT TERM QUIT PIPE; do
  export SENAL
  simular; sin_copias
  TMPDIR="$T/tmp" PATH="$T/disco-lleno:$PATH" sim "${con_ip[@]}"
  [ "$RC" = 0 ] && cmp -s /etc/hosts <(cat "$T/hosts.original"; echo "127.0.0.1 $CENTRAL # plataforma confiar-central $SIM") \
    || falla "la señal $SENAL a media escritura dejó hosts a medias (salió $RC)"
done
pasa "una señal (HUP, INT, TERM, QUIT o PIPE) que llega mientras escribe hosts no lo deja a medias"
# --quitar no agrega salto a una última línea ajena que no lo traía, y hosts sigue siendo el mismo archivo.
simular; sim "${con_ip[@]}"; [ "$RC" = 0 ] || falla "guardar salió con $RC"
printf '192.0.2.8 ultimo.it1265.test' >> /etc/hosts
sim --quitar "$H"
[ "$RC" = 0 ] && cmp -s /etc/hosts <(cat "$T/hosts.original"; printf '192.0.2.8 ultimo.it1265.test') && [ "$(identidad)" = "$IDENTIDAD" ] \
  || falla "--quitar cambió el final de una última línea ajena, el propietario o los permisos (salió $RC)"
pasa "--quitar no agrega salto a una última línea ajena y conserva propietario y permisos"
simular
[ "$(foto_almacen)" = "$ALMACEN" ] || falla "CA-15 (d): cambió el almacén del sistema"

simular; servir conip-esa 127.0.0.2
sim --archivo "$T/c/conip.crt" --huella "$(huella conip)" --nombre $CENTRAL --ip-certificado 127.0.0.2 --puerto "$PTO"
[ "$RC" = 0 ] && grep -q "https://127.0.0.2:$PTO" "$T/salida.txt" || falla "con --ip-certificado debía aceptar y probar por la IP (salió $RC)"
pasa "--ip-certificado: acepta la autoridad del central instalado con --ip"
simular; touch "$T/falla-reinicio"; sim "${BUENA[@]}" --ip-central 127.0.0.1 --puerto "$P_BUENA"; rm -f "$T/falla-reinicio"
[ "$RC" = 1 ] && grep -q 'no se pudo reiniciar' "$T/salida.txt" || falla "si el servicio no reinicia debía salir con 1 (salió $RC)"
pasa "si el servicio no reinicia, sale con 1 y lo dice"
apagar_servidores; cat "$T/hosts.original" > /etc/hosts; rm -rf "$SIM"
[ -n "$PAQUETE_TGZ" ] || { echo "== Parte 1 correcta (sin --paquete no se prueba el servidor real)"; exit 0; }

# ================================================================ parte 2: el servidor real, con la cuenta del servicio
mkdir "$T/v1"; tar -xzf "$PAQUETE_TGZ" -C "$T/v1"; V1="$(ls -d "$T"/v1/*/)"; V1="${V1%/}"
[ -x "$V1/confiar-central.sh" ] || falla "el paquete no trae confiar-central.sh"
mount -t tmpfs -o size=256m tmpfs "$T/disco"
ARGS=(--sucursal-nombre "Sucursal de prueba" --sucursal-codigo S1 --direccion "sucursal.it1265.test" --puerto "$PUERTO" --carpeta "$CARPETA" --nombre-servicio "$SERVICIO"
      --base-datos "$BASE" --organizacion "Organizacion de prueba" --razon-social "Empresa de prueba SA" --identificador-fiscal "XAXX010101000" --moneda MXN
      --zona-horaria America/Mexico_City --precios-con-impuesto si --admin-nombre-acceso admin --admin-nombre "Administrador de prueba"
      --primera-pc-nombre "Caja de prueba" --primera-pc-tipo caja)
ARGS_MYSQL=(--mysql "$MODO" --mysql-puerto "$MYSQL_PUERTO")
[ "$MODO" != instalar ] || [ -z "$PQ_MYSQL" ] || ARGS_MYSQL+=(--paquete-mysql "$PQ_MYSQL")
if [ "$MODO" = existente ]; then
  ARGS_MYSQL+=(--mysql-anfitrion "$MYSQL_ANF" --mysql-admin-usuario "$PRUEBA_MYSQL_ADMIN_USUARIO")
  [ -z "${PRUEBA_MYSQL_HOST_USUARIO:-}" ] || ARGS_MYSQL+=(--mysql-host-usuario "$PRUEBA_MYSQL_HOST_USUARIO")
fi
correr() { "$@" > "$T/salida.txt" 2>&1 < /dev/null || falla "falló: $1 (código $?)"; }
instalar() { local d="$1"; shift; ( cd "$d" && ./instalar.sh "${ARGS[@]}" "${ARGS_MYSQL[@]}" "$@" ); }
G="$CARPETA/pki/autoridad-central.crt"
confiar() { sin_resolver; RC=0; timeout 180 "$V1/confiar-central.sh" "$@" --carpeta "$CARPETA" > "$T/salida.txt" 2>&1 < /dev/null || RC=$?; }
enlazar() { timeout 120 "$CARPETA/comando.sh" enlazar-central --url "$1" --codigo AAAA-BBBB > "$T/salida.txt" 2>&1 < /dev/null && falla "enlazar-central no podía terminar bien con un servidor de prueba"; return 0; }
llega() { : > "$REG"; enlazar "$2"; grep -q '^PETICION POST /api/v1/syn/enlace/alta' "$REG" || falla "$1: no llegó al servidor"; pasa "$1: llega al servidor"; }
rechaza() {  # llegó la conexión y el cliente la cortó antes de pedir nada: es el certificado, no la red
  : > "$REG"; enlazar "$2"; grep -q '^CONEXION' "$REG" || falla "$1: ni siquiera se conectó; no prueba nada"
  ! grep -q '^PETICION' "$REG" || falla "$1: aceptó el certificado"; pasa "$1: rechaza el certificado"
}
en_marcha() { local i; for i in $(seq 60); do curl -fsS --cacert "$CARPETA/pki/autoridad-local.crt" --connect-to "::127.0.0.1:$PUERTO" "https://localhost:$PUERTO/api/v1/core/salud" 2> /dev/null | grep -c '"estado":"ok"' > /dev/null && return 0; sleep 1; done; falla "$1: la sucursal no responde"; }

echo "== Instalación real ($MODO)"
# Con MySQL existente, otra prueba pudo dejar ahí una cuenta con otra contraseña (probar-respaldo-linux.sh deja 'plataforma_app'@'%') y el instalador
# se niega (IT-093). Se siembra una, para comprobarlo en cualquier orden, y se limpia antes de instalar.
[ "$MODO" != existente ] || sql_admin "CREATE USER IF NOT EXISTS 'plataforma_app'@'${PRUEBA_MYSQL_HOST_USUARIO:-localhost}' IDENTIFIED BY '$(openssl rand -hex 16)'"
borrar_mysql_existente
correr instalar "$V1" --modo 1 --respaldo-destino "$T/disco"
CLAVE="$(grep -A1 'CLAVE DE RECUPERACIÓN' "$T/salida.txt" | tail -1 | tr -d ' -' | tr 'A-F' 'a-f')"
[[ "$CLAVE" =~ ^[0-9a-f]{64}$ ]] || falla "el instalador no mostró la clave de recuperación"
grep -qx "Plataforma__Sincronizacion__AutoridadDelCentral=$G" "$CARPETA/configuracion/servidor.env" || falla "el instalador no fija la ruta de la autoridad"
grep -q "runuser -u $SERVICIO" "$CARPETA/comando.sh" || falla "comando.sh no corre con la cuenta del servicio"
ALMACEN="$(foto_almacen)"

echo "== CA-15 (Linux, cuenta del servicio, TLS real)"
printf '127.0.0.1 %s\n' "$CENTRAL" >> /etc/hosts
servir central-ajena; P_AJENA=$PTO; R_AJENA=$REG
llega "control: sin archivo vale el almacén del sistema" "https://$CENTRAL:$P_AJENA"
servir central; P_BUENA=$PTO; R_BUENA=$REG
rechaza "CA-15 (a), antes de confiar-central" "https://$CENTRAL:$P_BUENA"
cat "$T/hosts.original" > /etc/hosts
INICIO="$(systemctl show -p ActiveEnterTimestampMonotonic "$SERVICIO.service")"
confiar --archivo "$T/c/buena.crt" --huella "$H" --nombre $CENTRAL --ip-central 127.0.0.1 --puerto "$P_BUENA"
[ "$RC" = 0 ] || falla "confiar-central salió con $RC"
[ "$(systemctl show -p ActiveEnterTimestampMonotonic "$SERVICIO.service")" != "$INICIO" ] || falla "no reinició el servicio"
en_marcha "tras confiar-central"
REG=$R_BUENA; llega "CA-15 (a), después de confiar-central" "https://$CENTRAL:$P_BUENA"
echo "127.0.0.1 $OTRO sub.$CENTRAL" >> /etc/hosts
servir otronombre; rechaza "CA-15 (b), otro nombre" "https://$OTRO:$PTO"
servir subdominio; rechaza "IT-1335, un subdominio del central" "https://sub.$CENTRAL:$PTO"
servir ipv4 127.0.0.2; rechaza "CA-15 (b), sin --ip, una IPv4" "https://127.0.0.2:$PTO"
servir ipv6 ::1; rechaza "CA-15 (b), sin --ip, una IPv6" "https://[::1]:$PTO"
REG=$R_AJENA; rechaza "CA-15 (c), otra autoridad que sí está en el almacén del sistema" "https://$CENTRAL:$P_AJENA"
[ "$(foto_almacen)" = "$ALMACEN" ] || falla "CA-15 (d): cambió el almacén del sistema"; pasa "CA-15 (d): el almacén del sistema queda igual"

echo "== CA-21: cambia la IP del central"
servir central 127.0.0.2; SUMA="$(sha256sum < "$G")"
rechazo_de_red() { : > "$REG"; enlazar "$1"; ! grep -q '^CONEXION' "$REG" || falla "CA-21: con la IP vieja no debía llegar"; }
rechazo_de_red "https://$CENTRAL:$PTO"
confiar --archivo "$T/c/buena.crt" --huella "$H" --nombre $CENTRAL --ip-central 127.0.0.2 --puerto "$PTO"
[ "$RC" = 0 ] && [ "$(lineas_hosts)" = 1 ] && [ "$(sha256sum < "$G")" = "$SUMA" ] || falla "CA-21: debía corregir hosts sin tocar la autoridad (salió $RC)"
llega "CA-21, con hosts corregido" "https://$CENTRAL:$PTO"

echo "== Archivo de la autoridad dañado"
cp -p "$G" "$T/buena.guardada"; echo "dañado" > "$G"
: > "$REG"; enlazar "https://$CENTRAL:$PTO"
! grep -q '^CONEXION' "$REG" || falla "con el archivo dañado llamó al central"
REG=$R_AJENA; : > "$REG"; enlazar "https://127.0.0.1:$P_AJENA"; ! grep -q '^CONEXION' "$REG" || falla "con el archivo dañado usó el almacén del sistema"
systemctl restart "$SERVICIO.service"; en_marcha "con el archivo dañado"
pasa "archivo dañado: no llama al central, no usa el almacén del sistema y la sucursal sigue en marcha"
cp -p "$T/buena.guardada" "$G"

echo "== La autoridad se conserva al actualizar y al respaldar y restaurar"
cp -a "$V1" "$T/v2"; echo "$(cat "$V1/VERSION")-b" > "$T/v2/VERSION"; "$AQUI/../comun/huella.sh" "$T/v2" --escribir > /dev/null
correr instalar "$T/v2"
[ "$(cat "$CARPETA/VERSION")" = "$(cat "$T/v2/VERSION")" ] && [ "$(sha256sum < "$G")" = "$SUMA" ] || falla "la actualización no conservó la autoridad"
servir central 127.0.0.2; llega "tras actualizar" "https://$CENTRAL:$PTO"
correr "$CARPETA/respaldo.sh"
RESPALDO="$(ls -1 "$T/disco/plataforma-$SERVICIO-"*.respaldo | LC_ALL=C sort | tail -1)"
correr "$V1/desinstalar.sh" --carpeta "$CARPETA" --nombre-servicio "$SERVICIO" --borrar-todo --confirmo-borrar-todo
[ ! -e "$G" ] || falla "la desinstalación dejó la autoridad"
[ "$(lineas_hosts)" = 0 ] || falla "desinstalar dejó la línea de hosts de confiar-central"
borrar_mysql_existente
export PLATAFORMA_CLAVE_RECUPERACION="$CLAVE"
correr "$T/v2/restaurar.sh" --respaldo "$RESPALDO" --carpeta "$CARPETA" "${ARGS_MYSQL[@]}"
unset PLATAFORMA_CLAVE_RECUPERACION
[ "$(sha256sum < "$G")" = "$SUMA" ] || falla "la restauración no conservó la autoridad"
# IT-1296: desinstalar quitó la línea de hosts y restaurar no la repone: se repite confiar-central.
confiar --archivo "$T/c/buena.crt" --huella "$H" --nombre $CENTRAL --ip-central 127.0.0.2 --puerto "$PTO"
[ "$RC" = 0 ] && [ "$(lineas_hosts)" = 1 ] || falla "tras restaurar, confiar-central debía escribir otra vez hosts (salió $RC)"
llega "tras respaldar y restaurar" "https://$CENTRAL:$PTO"

echo "== CA-15 (b), central instalado con --ip"
confiar --quitar "$H"; [ "$RC" = 0 ] && [ ! -e "$G" ] && [ "$(lineas_hosts)" = 0 ] || falla "--quitar salió con $RC"
servir conip-esa 127.0.0.2; P_IP=$PTO; R_IP=$REG
confiar --archivo "$T/c/conip.crt" --huella "$(huella conip)" --nombre $CENTRAL --ip-certificado 127.0.0.2 --ip-central 127.0.0.2 --puerto "$P_IP"
[ "$RC" = 0 ] || falla "confiar-central --ip-certificado salió con $RC"
REG=$R_IP; llega "con --ip, por el nombre" "https://$CENTRAL:$P_IP"; llega "con --ip, por esa IP" "https://127.0.0.2:$P_IP"
servir conip-otra 127.0.0.3; rechaza "con --ip, otra IPv4" "https://127.0.0.3:$PTO"
servir conip-v6 ::1; rechaza "con --ip, una IPv6" "https://[::1]:$PTO"
servir conip-otronombre; rechaza "con --ip, otro nombre" "https://$OTRO:$PTO"
[ "$(foto_almacen)" = "$ALMACEN" ] || falla "CA-15 (d): cambió el almacén del sistema"
echo "== Todo correcto"
