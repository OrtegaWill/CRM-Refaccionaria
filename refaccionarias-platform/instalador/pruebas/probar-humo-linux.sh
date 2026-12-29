#!/usr/bin/env bash
# IT-931: prueba de humo-posinstalacion.sh contra un servidor HTTPS simulado (python3) y un systemctl falso. No instala nada, no necesita root
# y todo es ficticio (certificados efímeros en una carpeta temporal). Cubre AC-931-1 a AC-931-5.
# Uso: probar-humo-linux.sh [ruta de humo-posinstalacion.sh]
set -euo pipefail
HUMO="${1:-$(cd "$(dirname "$0")" && pwd)/humo-posinstalacion.sh}"
T="$(mktemp -d)"; PID=""; trap '[ -z "$PID" ] || kill "$PID" 2> /dev/null; rm -rf "$T"' EXIT
FALLO=0
falla() { echo "FALLA  $*" >&2; FALLO=1; }
pasa() { echo "PASA   $*"; }
SENTINELA="CLAVE-FICTICIA-DE-PRUEBA-931"

# ---- Certificados: autoridad y tres hojas (vigente, por vencer en 10 días, vencida) con openssl ca
mkdir -p "$T/ca/nuevos"; : > "$T/ca/index.txt"; echo 1000 > "$T/ca/serial"
cat > "$T/ca/c.cnf" <<FIN
[ca]
default_ca=x
[x]
dir=$T/ca
database=\$dir/index.txt
new_certs_dir=\$dir/nuevos
serial=\$dir/serial
default_md=sha256
policy=p
unique_subject=no
copy_extensions=copy
[p]
commonName=supplied
[v3]
basicConstraints=critical,CA:TRUE
keyUsage=critical,keyCertSign
FIN
openssl req -x509 -newkey rsa:2048 -nodes -keyout "$T/ca/ca.key" -out "$T/ca/ca.crt" -subj "/CN=Autoridad ficticia" -days 30 -addext basicConstraints=critical,CA:TRUE -addext keyUsage=critical,keyCertSign 2> /dev/null
hoja() {  # nombre inicio fin
  openssl req -newkey rsa:2048 -nodes -keyout "$T/$1.key" -out "$T/$1.csr" -subj "/CN=127.0.0.1" -addext "subjectAltName=IP:127.0.0.1" 2> /dev/null
  openssl ca -batch -config "$T/ca/c.cnf" -cert "$T/ca/ca.crt" -keyfile "$T/ca/ca.key" -in "$T/$1.csr" -out "$T/$1.crt" -startdate "$2" -enddate "$3" -notext 2> /dev/null
}
f() { date -u -d "$1" +%Y%m%d%H%M%SZ 2> /dev/null || date -u -v"$2" +%Y%m%d%H%M%SZ; }
hoja vigente "$(f '-1 day' -1d)" "$(f '+400 days' +400d)"
hoja porvencer "$(f '-300 days' -300d)" "$(f '+10 days' +10d)"
hoja vencida "$(f '-300 days' -300d)" "$(f '-2 days' -2d)"

# ---- Servidor simulado: MODO_RUTA = 401 | 200 ; el cuerpo del 200 lleva una llave ficticia que el guion jamás debe imprimir
cat > "$T/servidor.py" <<FIN
import http.server, ssl, sys, os
crt, key, modo, puertof = sys.argv[1:5]
class H(http.server.BaseHTTPRequestHandler):
    def log_message(self, *a): pass
    def responder(self, c, cuerpo):
        self.send_response(c); self.send_header('Content-Type','application/json'); self.end_headers(); self.wfile.write(cuerpo.encode())
    def do_GET(self):
        if self.path == '/api/v1/core/salud': self.responder(200, '{"baseDatos":"ok","estado":"ok","servidor":"ok"}')
        elif modo == '200': self.responder(200, '{"llave":"$SENTINELA"}')
        else: self.responder(401, '{}')
s = http.server.HTTPServer(('127.0.0.1', 0), H)
c = ssl.SSLContext(ssl.PROTOCOL_TLS_SERVER); c.load_cert_chain(crt, key); s.socket = c.wrap_socket(s.socket, server_side=True)
open(puertof,'w').write(str(s.server_address[1])); s.serve_forever()
FIN
arrancar() {  # hoja modo
  [ -z "$PID" ] || { kill "$PID" 2> /dev/null; wait "$PID" 2> /dev/null || true; }
  rm -f "$T/puerto"; python3 "$T/servidor.py" "$T/$1.crt" "$T/$1.key" "$2" "$T/puerto" & PID=$!
  for _ in $(seq 1 50); do [ -s "$T/puerto" ] && return 0; sleep 0.1; done; echo "FALLA  el servidor simulado no arrancó" >&2; exit 1
}

# ---- Carpeta de instalación ficticia y systemctl falso
C="$T/inst"; mkdir -p "$C/pki" "$C/migraciones" "$C/respaldos" "$C/configuracion"
cp "$T/ca/ca.crt" "$C/pki/autoridad-local.crt"; echo 1.2.3 > "$C/VERSION"; : > "$C/migraciones/0001.sql"
HUELLA="$(openssl x509 -in "$C/pki/autoridad-local.crt" -noout -fingerprint -sha256 | cut -d= -f2)"
printf '#!/usr/bin/env bash\n[ -e "%s/activo" ]\n' "$T" > "$T/systemctl"; chmod 755 "$T/systemctl"; : > "$T/activo"
LIBRE=$(python3 -c 'import socket; s=socket.socket(); s.bind(("127.0.0.1",0)); print(s.getsockname()[1]); s.close()')
correr() {  # argumentos extra; deja la salida en $T/sal y el código en $RC
  RC=0; HUMO_SYSTEMCTL="$T/systemctl" PLATAFORMA_CLAVE="$SENTINELA" bash "$HUMO" --carpeta "$C" --url "https://127.0.0.1:$(cat "$T/puerto")" \
    --huella "$HUELLA" --direccion-externa 127.0.0.1 --puertos-cerrados "$LIBRE" "$@" > "$T/sal" 2>&1 || RC=$?
}
esperar() { grep -q "$2" "$T/sal" || { falla "$1: se esperaba «$2» y salió:"; cat "$T/sal" >&2; }; }

arrancar vigente 401; correr
if [ "$RC" -ne 0 ] || ! grep -q 'RESULTADO: PASA' "$T/sal" || grep -q '^FALLA' "$T/sal"; then falla "AC-931-1: la instalación sana debía pasar con código 0"; cat "$T/sal" >&2; else pasa "AC-931-1: instalación sana, todo PASA y código 0"; fi
! grep -q "$SENTINELA" "$T/sal" || falla "AC-931-5: la salida contiene la clave"

rm "$T/activo"; correr
[ "$RC" -ne 0 ] || falla "AC-931-2: con el servicio detenido debía fallar"
esperar "AC-931-2" 'FALLA  servicio inactivo'; : > "$T/activo"; pasa "AC-931-2: servicio detenido, FALLA con «servicio inactivo»"

arrancar vencida 401; correr
[ "$RC" -ne 0 ] || falla "AC-931-3: el certificado vencido debía fallar"
esperar "AC-931-3" 'FALLA  certificado vencido'; pasa "AC-931-3: certificado vencido, FALLA nombrándolo"
arrancar porvencer 401; correr
if [ "$RC" -ne 0 ] || ! grep -q 'AVISO  certificado vigente pero vence' "$T/sal"; then falla "DEC-214: a 10 días debía avisar sin fallar"; cat "$T/sal" >&2; fi
pasa "DEC-214: certificado por vencer, AVISO sin fallar"

arrancar vigente 401; correr --huella "AA:BB:CC"
[ "$RC" -ne 0 ] || falla "AC-931-3: la huella distinta debía fallar"
esperar "AC-931-3" 'FALLA  huella distinta'; pasa "AC-931-3: huella distinta, FALLA nombrándola"
correr --huella ""
esperar "AC-931-3" 'FALLA  huella: falta'

arrancar vigente 200; correr
[ "$RC" -ne 0 ] || falla "AC-931-4: una ruta protegida con 200 debía fallar"
esperar "AC-931-4" 'FALLA  ruta protegida /api/v1/core/respaldos/estado respondió 200'
! grep -q "$SENTINELA" "$T/sal" || falla "AC-931-5: la salida contiene la llave del cuerpo de respuesta"
pasa "AC-931-4 y AC-931-5: ruta protegida con 200 FALLA y la salida no contiene la llave"

# puerto abierto al exterior y respaldo no escribible
correr --puertos-cerrados "$(cat "$T/puerto")"; esperar "puertos" 'FALLA  puerto .* abierto'
correr --respaldo "$T/no-existe"; esperar "respaldo" 'FALLA  ruta de respaldo no escribible'
pasa "puerto abierto y respaldo no escribible: FALLA"
[ "$FALLO" -eq 0 ] || { echo "FALLA  probar-humo-linux.sh" >&2; exit 1; }
echo "PASA   probar-humo-linux.sh"
