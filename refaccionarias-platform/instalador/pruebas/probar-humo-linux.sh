#!/usr/bin/env bash
# IT-931: prueba de humo-posinstalacion.sh contra un servidor HTTPS simulado (python3) y un systemctl falso. No instala nada, no necesita root
# y todo es ficticio (certificados efímeros en una carpeta temporal). Cubre AC-931-1 a AC-931-5, AC-1126-2 (web servida: Taller y banderas.json)
# y AC-1250-1 y AC-1250-2 (ruta protegida sin credencial: solo 401 o 403).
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

# ---- Servidor simulado: MODO_RUTA = código que contesta la ruta protegida; su cuerpo lleva una llave ficticia que el guion jamás debe imprimir
cat > "$T/servidor.py" <<FIN
import http.server, ssl, sys, os
crt, key, modo, puertof, web = sys.argv[1:6]
class H(http.server.BaseHTTPRequestHandler):
    def log_message(self, *a): pass
    def responder(self, c, cuerpo):
        datos = cuerpo if isinstance(cuerpo, bytes) else cuerpo.encode()
        # Con Content-Length: sin él, curl lee hasta el cierre sin close_notify y sale con error en OpenSSL 3.
        self.send_response(c); self.send_header('Content-Type','application/json'); self.send_header('Content-Length', str(len(datos))); self.end_headers(); self.wfile.write(datos)
    def do_GET(self):
        if self.path == '/api/v1/core/salud': self.responder(200, '{"baseDatos":"ok","estado":"ok","servidor":"ok"}')
        elif not self.path.startswith('/api/'): self.web()
        else: self.responder(int(modo), '{"llave":"$SENTINELA"}')
    def web(self):  # como ServidorWeb: el archivo si existe y, si no, el índice con 200 (o 404 si está la marca «sin-respaldo»)
        f = os.path.join(web, self.path.lstrip('/'))
        if not os.path.isfile(f):
            if os.path.exists(os.path.join(web, 'sin-respaldo')): return self.responder(404, '')
            f = os.path.join(web, 'index.html')
        self.responder(200, open(f, 'rb').read())
s = http.server.HTTPServer(('127.0.0.1', 0), H)
c = ssl.SSLContext(ssl.PROTOCOL_TLS_SERVER); c.load_cert_chain(crt, key); s.socket = c.wrap_socket(s.socket, server_side=True)
open(puertof,'w').write(str(s.server_address[1])); s.serve_forever()
FIN
arrancar() {  # hoja modo
  [ -z "$PID" ] || { kill "$PID" 2> /dev/null; wait "$PID" 2> /dev/null || true; }
  rm -f "$T/puerto"; python3 "$T/servidor.py" "$T/$1.crt" "$T/$1.key" "$2" "$T/puerto" "$T/web" & PID=$!
  for _ in $(seq 1 50); do [ -s "$T/puerto" ] && return 0; sleep 0.1; done; echo "FALLA  el servidor simulado no arrancó" >&2; exit 1
}

# ---- Web ficticia: índice y paquete principal con las banderas tal como las minifica el `ng build` de producción
mkdir -p "$T/web"
printf '<!doctype html>\n<html><body><app-root></app-root><script src="main-PRUEBA00.js" type="module"></script></body></html>\n' > "$T/web/index.html"
web_con_taller() { echo 'var e={banderas:{inv:!0,fis:!1,anticipos:!0,taller:!0}};' > "$T/web/main-PRUEBA00.js"; }
# Apagado, con un señuelo «taller:!0» fuera de las banderas: el humo no debe conformarse con él.
web_sin_taller() { echo 'var m={taller:!0},e={banderas:{inv:!0,fis:!1,anticipos:!0,taller:!1}};' > "$T/web/main-PRUEBA00.js"; }
web_con_taller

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

# puerto abierto al exterior y respaldo no escribible
correr --puertos-cerrados "$(cat "$T/puerto")"; esperar "puertos" 'FALLA  puerto .* abierto'
correr --respaldo "$T/no-existe"; esperar "respaldo" 'FALLA  ruta de respaldo no escribible'
pasa "puerto abierto y respaldo no escribible: FALLA"

# ---- IT-1250 (y AC-931-4): sin credencial, 401 (sin sesión) y 403 (PC no autorizada) son rechazo; cualquier otro código es FALLA.
linea() { grep -qxF -- "$2" "$T/sal" || { falla "$1: se esperaba la línea «$2» y salió:"; cat "$T/sal" >&2; }; }
sin_llave() { ! grep -q "$SENTINELA" "$T/sal" || falla "AC-931-5 y AC-1250-4: la salida contiene la llave del cuerpo de respuesta"; }
for codigo in 401 403; do
  antes=$FALLO; FALLO=0
  arrancar vigente "$codigo"; correr
  { [ "$RC" -eq 0 ] && ! grep -q '^FALLA' "$T/sal"; } || { falla "AC-1250-1: con $codigo debía pasar con código 0"; cat "$T/sal" >&2; }
  linea "AC-1250-1" "PASA   ruta protegida /api/v1/core/respaldos/estado responde $codigo sin credencial"
  linea "AC-1250-1" "RESULTADO: PASA"
  sin_llave
  [ "$FALLO" -ne 0 ] || pasa "AC-1250-1: ruta protegida con $codigo, PASA"
  [ "$antes" -eq 0 ] || FALLO=1
done
for codigo in 200 404 500; do
  antes=$FALLO; FALLO=0
  arrancar vigente "$codigo"; correr
  [ "$RC" -ne 0 ] || falla "AC-1250-2: una ruta protegida con $codigo debía fallar"
  linea "AC-1250-2" "FALLA  ruta protegida /api/v1/core/respaldos/estado respondió $codigo sin credencial (debía ser 401 o 403)"
  [ "$(grep -c '^FALLA' "$T/sal")" = 1 ] || { falla "AC-1250-2: con $codigo debía haber una sola comprobación en FALLA"; cat "$T/sal" >&2; }
  sin_llave
  [ "$FALLO" -ne 0 ] || pasa "AC-931-4 y AC-1250-2: ruta protegida con $codigo, FALLA y la salida no contiene la llave"
  [ "$antes" -eq 0 ] || FALLO=1
done

# ---- IT-1126: la web servida (AC-1126-2). Cada instalación falsa debe fallar solo por su causa.
solo_falla() {  # etiqueta texto
  [ "$RC" -ne 0 ] || falla "$1: debía fallar"
  esperar "$1" "$2"
  [ "$(grep -c '^FALLA' "$T/sal")" = 1 ] || { falla "$1: debía haber una sola comprobación en FALLA"; cat "$T/sal" >&2; }
}
sana() {  # etiqueta texto
  [ "$RC" -eq 0 ] || { falla "$1: debía pasar con código 0"; cat "$T/sal" >&2; }
  esperar "$1" "$2"
}
arrancar vigente 401; correr
sana "AC-1126-2" 'PASA   web compilada con Taller encendido'; esperar "AC-1126-2" 'PASA   sin banderas.json'
: > "$T/web/sin-respaldo"; correr; sana "AC-1126-2 (404)" 'PASA   sin banderas.json'; rm "$T/web/sin-respaldo"
echo '{"banderas":{"taller":true,"fis":true}}' > "$T/web/banderas.json"; correr
solo_falla "AC-1126-2" 'FALLA  existe banderas.json'; pasa "AC-1126-2: banderas.json en la instalación normal, FALLA"
correr --tipo demo; sana "AC-1126-2" 'PASA   banderas.json no apaga Taller'
echo '{"banderas": {"taller": false, "fis": true}}' > "$T/web/banderas.json"; correr --tipo demo
solo_falla "AC-1126-2" 'FALLA  banderas.json de la demo apaga Taller'; pasa "AC-1126-2: banderas.json de la demo con Taller apagado, FALLA"
rm "$T/web/banderas.json"; correr --tipo demo; sana "AC-1126-2" 'PASA   banderas.json no apaga Taller'
web_sin_taller; correr
solo_falla "AC-1126-2" 'FALLA  web sin Taller encendido'; pasa "AC-1126-2: paquete con Taller apagado, FALLA"
web_con_taller
correr --tipo otro; [ "$RC" -eq 2 ] || falla "--tipo desconocido debía salir con código 2"

[ "$FALLO" -eq 0 ] || { echo "FALLA  probar-humo-linux.sh" >&2; exit 1; }
echo "PASA   probar-humo-linux.sh"
