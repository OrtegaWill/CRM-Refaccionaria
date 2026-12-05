#!/usr/bin/env bash
# Pruebas de confiar-pc.sh (SPEC-INS-001 §2; IN-3, IT-226). Cambia el almacén de confianza del sistema (y al terminar quita lo que puso):
# úselo solo en una máquina o un contenedor de prueba. Los certificados y llaves se generan al correr. La llama probar-linux.sh.
#
# Uso: sudo probar-confiar-pc-linux.sh [ruta/de/confiar-pc.sh]
set -euo pipefail
GUION="$(readlink -f "${1:-$(dirname "${BASH_SOURCE[0]}")/../linux/confiar-pc.sh}")"
[ -f "$GUION" ] || { echo "No existe $GUION" >&2; exit 2; }
[ "$(id -u)" -eq 0 ] || { echo "Use sudo" >&2; exit 1; }
if [ -d /usr/local/share/ca-certificates ] && command -v update-ca-certificates > /dev/null; then
  ANCLAS=/usr/local/share/ca-certificates; refrescar() { update-ca-certificates --fresh > /dev/null 2>&1; }
elif [ -d /etc/pki/ca-trust/source/anchors ] && command -v update-ca-trust > /dev/null; then
  ANCLAS=/etc/pki/ca-trust/source/anchors; refrescar() { update-ca-trust extract; }
else
  echo "No se reconoce el almacén de confianza del sistema" >&2; exit 2
fi
T="$(mktemp -d)"
PROPIOS=()
limpiar() {
  local f
  for f in "${PROPIOS[@]}"; do rm -f "$ANCLAS/$f"; done
  refrescar || true
  rm -rf "$T"
}
trap limpiar EXIT
iguales() { [ "$(sha256sum < "$1")" = "$(sha256sum < "$2")" ]; }
pasa() { echo "PASA   $*"; }
falla() { echo "FALLA  $*" >&2; [ -f "$T/salida.txt" ] && tail -20 "$T/salida.txt" >&2; exit 1; }

autoridad() {  # nombre CA:true|CA:false
  openssl req -x509 -newkey rsa:2048 -nodes -days 2 -keyout "$T/$1.key" -out "$T/$1.crt" -subj "/CN=Prueba $1" \
    -addext "basicConstraints=critical,$2" 2> /dev/null
}
huella() { openssl x509 -in "$1" -noout -fingerprint -sha256 | cut -d= -f2; }
nombre() { printf 'plataforma-%s.crt' "$(huella "$1" | tr -d ':' | cut -c1-12 | tr 'A-F' 'a-f')"; }
# Sin SUDO_USER: la prueba no toca la base de navegadores de quien la corre.
correr() { env -u SUDO_USER timeout 60 bash "$GUION" "$@" > "$T/salida.txt" 2>&1 < /dev/null; }
anclas() { find "$ANCLAS" -maxdepth 1 -name 'plataforma-*.crt' -exec sha256sum {} + | sort; }
rechaza() {  # descripción, texto esperado en el mensaje, archivo, [opciones]
  local que="$1" mensaje="$2" antes; shift 2
  antes="$(anclas)"
  if correr "$@"; then falla "aceptó $que"; fi
  grep -qF "$mensaje" "$T/salida.txt" || falla "$que: rechazó sin el mensaje «$mensaje»"
  [ "$(anclas)" = "$antes" ] || falla "$que: cambió el almacén de confianza"
  pasa "rechaza $que y no instala nada"
}

autoridad a CA:true; autoridad b CA:true; autoridad c CA:true; autoridad hoja CA:false
for n in a b c hoja; do PROPIOS+=("$(nombre "$T/$n.crt")"); done

echo "== confiar-pc.sh (IN-3)"
cat "$T/a.crt" "$T/b.crt" > "$T/dos.crt"
rechaza "un archivo con dos autoridades (IN-3)" "un solo certificado" "$T/dos.crt" --si
rechaza "dos certificados aunque la huella del primero coincida (IN-3)" "un solo certificado" "$T/dos.crt" --huella "$(huella "$T/a.crt")"
{ cat "$T/a.crt"; openssl x509 -in "$T/b.crt" -trustout; } > "$T/dos-confiado.crt"
rechaza "un segundo bloque TRUSTED CERTIFICATE (IN-3)" "un solo certificado" "$T/dos-confiado.crt" --si
cat "$T/a.crt" "$T/a.key" > "$T/con-llave.crt"
rechaza "un archivo con llave privada" "llave privada" "$T/con-llave.crt" --si
rechaza "un certificado que no es autoridad" "no es una autoridad" "$T/hoja.crt" --si
echo "no es un certificado" > "$T/basura.crt"
rechaza "un archivo que no es un certificado" "no es un certificado" "$T/basura.crt" --si
rechaza "una huella distinta" "no coincide" "$T/a.crt" --huella "$(huella "$T/b.crt")"

# Un solo certificado con texto alrededor: se instala únicamente el certificado comprobado.
{ echo "texto previo ajeno"; cat "$T/a.crt"; echo "texto posterior ajeno"; } > "$T/con-texto.crt"
correr "$T/con-texto.crt" --huella "SHA256:$(huella "$T/a.crt")" || falla "no aceptó la autoridad con la huella correcta"
instalado="$ANCLAS/$(nombre "$T/a.crt")"
iguales "$instalado" "$T/a.crt" || falla "IN-3: lo instalado no es exactamente el certificado comprobado (se copió el archivo recibido)"
[ "$(stat -c %a "$instalado")" = 644 ] || falla "lo instalado no quedó con permisos 644"
openssl verify "$T/a.crt" > /dev/null 2>&1 || falla "el sistema no confía en la autoridad instalada"
pasa "IN-3: instala solo el certificado comprobado y el sistema confía en él"

sed 's/$/\r/' "$T/b.crt" > "$T/crlf.crt"
correr "$T/crlf.crt" --si || falla "no aceptó un certificado con fin de línea de Windows"
iguales "$ANCLAS/$(nombre "$T/b.crt")" "$T/b.crt" || falla "IN-3: el certificado con CRLF no quedó normalizado"
pasa "acepta un certificado copiado con fin de línea de Windows y lo instala normalizado"

# La base de navegadores recibe el mismo certificado comprobado. certutil, getent y runuser simulados: no se toca ningún usuario real.
mkdir -p "$T/simulados" "$T/casa/.pki/nssdb"
printf '#!/bin/sh\necho "x:x:1:1::%s:/bin/sh"\n' "$T/casa" > "$T/simulados/getent"
printf '#!/bin/sh\nshift 3\nexec "$@"\n' > "$T/simulados/runuser"
printf '#!/bin/sh\nwhile [ $# -gt 0 ]; do [ "$1" = -i ] && cp "$2" "%s"; shift; done\n' "$T/en-navegadores.crt" > "$T/simulados/certutil"
chmod 755 "$T/simulados/"*
{ echo "texto previo ajeno"; cat "$T/c.crt"; } > "$T/con-texto-c.crt"
env SUDO_USER=prueba PATH="$T/simulados:$PATH" timeout 60 bash "$GUION" "$T/con-texto-c.crt" --si > "$T/salida.txt" 2>&1 || falla "falló con certutil"
iguales "$T/en-navegadores.crt" "$T/c.crt" || falla "IN-3: a la base de navegadores no llegó exactamente el certificado comprobado"
pasa "IN-3: la base de navegadores recibe solo el certificado comprobado"
echo "confiar-pc.sh: todas las pruebas pasaron."
