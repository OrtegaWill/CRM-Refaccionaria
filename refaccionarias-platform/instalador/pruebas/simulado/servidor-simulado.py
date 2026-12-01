#!/usr/bin/env python3
"""Servidor SIMULADO para probar el instalador sin compilar el servidor real (solo uso local, nunca va en un paquete real).

Imita lo que el instalador exige del anfitrión: lee Plataforma__* del entorno, aplica o verifica las migraciones (con el cliente mysql),
sirve HTTPS con el PFX, responde /api/v1/core/salud, sirve wwwroot con respaldo a index.html y entiende codigo-primera-pc.
"""
import http.server, os, random, re, shutil, ssl, subprocess, sys, tempfile

def cfg(clave, omision=None):
    return os.environ.get("Plataforma__" + clave, omision)

def conexion():
    partes = dict(p.split("=", 1) for p in cfg("BaseDatos__CadenaConexion").strip(";").split(";"))
    return partes

def mysql(sql=None, archivo=None):
    c = conexion()
    ficha = tempfile.NamedTemporaryFile("w", delete=False, suffix=".cnf")
    ficha.write("[client]\nhost=%s\nport=%s\nuser=%s\npassword=%s\n" % (c["Server"], c["Port"], c["User ID"], c["Password"]))
    ficha.close()
    try:
        args = ["mysql", "--defaults-extra-file=" + ficha.name, "-N", c["Database"]]
        if sql is not None:
            return subprocess.run(args + ["-e", sql], capture_output=True, text=True)
        with open(archivo, "rb") as f:
            return subprocess.run(args, stdin=f, capture_output=True, text=True)
    finally:
        os.unlink(ficha.name)

def migraciones():
    raiz = cfg("Migraciones__Ruta")
    lista = []
    for modulo in sorted(os.listdir(raiz)):
        carpeta = os.path.join(raiz, modulo)
        if os.path.isdir(carpeta):
            lista += [(modulo + "/" + n, os.path.join(carpeta, n)) for n in sorted(os.listdir(carpeta)) if n.endswith(".sql")]
    return lista

def preparar():
    r = mysql("CREATE TABLE IF NOT EXISTS simulado_migracion (nombre VARCHAR(200) PRIMARY KEY)")
    if r.returncode: sys.exit("MySQL: " + r.stderr)
    aplicadas = set(mysql("SELECT nombre FROM simulado_migracion").stdout.split())
    pendientes = [m for m in migraciones() if m[0] not in aplicadas]
    if cfg("Migraciones__EjecutarAlArrancar", "true").lower() == "true":
        for nombre, ruta in pendientes:
            r = mysql(archivo=ruta)
            if r.returncode: sys.exit("La migración %s falló: %s" % (nombre, r.stderr))
            mysql("INSERT INTO simulado_migracion VALUES ('%s')" % nombre)
    elif pendientes:
        sys.exit("Faltan migraciones por aplicar (solo verificar): " + ", ".join(n for n, _ in pendientes))

class Manejador(http.server.BaseHTTPRequestHandler):
    def log_message(self, *a): pass
    def responder(self, codigo, tipo, cuerpo):
        self.send_response(codigo); self.send_header("Content-Type", tipo); self.send_header("Content-Length", str(len(cuerpo))); self.end_headers()
        self.wfile.write(cuerpo)
    def do_GET(self):
        ruta = self.path.split("?")[0]
        if ruta == "/api/v1/core/salud":
            ok = mysql("SELECT 1").returncode == 0
            return self.responder(200, "application/json", b'{"estado":"ok","servidor":"ok","baseDatos":"ok"}' if ok else b'{"estado":"degradado"}')
        if ruta.startswith("/api"):
            return self.responder(404, "application/json", b"{}")
        web = cfg("Web__Ruta")
        archivo = os.path.normpath(os.path.join(web, ruta.lstrip("/")))
        if not archivo.startswith(os.path.normpath(web)) or not os.path.isfile(archivo):
            archivo = os.path.join(web, "index.html")
        with open(archivo, "rb") as f:
            self.responder(200, "text/html", f.read())

def servir():
    preparar()
    puerto = int(re.search(r":(\d+)$", os.environ["ASPNETCORE_URLS"]).group(1))
    tmp = tempfile.mkdtemp()
    pem = os.path.join(tmp, "c.pem")
    subprocess.run(["openssl", "pkcs12", "-in", cfg("Https__Certificado"), "-nodes", "-out", pem, "-passin", "pass:" + cfg("Https__Contrasena")], check=True, capture_output=True)
    ctx = ssl.SSLContext(ssl.PROTOCOL_TLS_SERVER); ctx.load_cert_chain(pem); shutil.rmtree(tmp)
    s = http.server.ThreadingHTTPServer(("0.0.0.0", puerto), Manejador)
    s.socket = ctx.wrap_socket(s.socket, server_side=True)
    s.serve_forever()

if __name__ == "__main__":
    if len(sys.argv) > 1 and sys.argv[1] == "codigo-primera-pc":
        preparar()
        print("PC registrada: simulada.")
        print("Código de activación: %08d" % random.randint(0, 99999999))
    else:
        servir()
