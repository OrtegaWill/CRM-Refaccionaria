#!/usr/bin/env bash
# Hace que esta PC confíe en la autoridad local de la sucursal (SPEC-INS-001 §2), para abrir la aplicación por HTTPS sin advertencias.
# Instala SOLO el certificado público de la autoridad (autoridad-local.crt), nunca una llave.
# Uso: sudo ./confiar-pc.sh autoridad-local.crt [--huella SHA256:AA:BB:...]
# Se recomienda dar --huella con la que mostró el instalador; sin ella, el guion muestra la huella y pide confirmación.
set -euo pipefail
ARCHIVO="${1:-}"; shift || true
HUELLA_ESPERADA=""; SI=0
while [ $# -gt 0 ]; do
  case "$1" in --huella) HUELLA_ESPERADA="$2"; shift 2;; --si) SI=1; shift;; *) echo "Opción desconocida: $1" >&2; exit 2;; esac
done
[ -f "$ARCHIVO" ] || { echo "Uso: sudo ./confiar-pc.sh autoridad-local.crt [--huella AA:BB:...]" >&2; exit 2; }
[ "$(id -u)" -eq 0 ] || { echo "ERROR: use sudo." >&2; exit 1; }
# IN-3: se trabaja sobre una copia, y lo que se instala es solo el certificado leído y comprobado, nunca el archivo recibido.
TEMPORAL="$(mktemp -d)"; trap 'rm -rf "$TEMPORAL"' EXIT
DADO="$TEMPORAL/dado.pem"; CERTIFICADO="$TEMPORAL/autoridad.crt"
cat -- "$ARCHIVO" > "$DADO"
openssl x509 -in "$DADO" -out "$CERTIFICADO" 2> /dev/null || { echo "ERROR: el archivo no es un certificado válido en formato PEM." >&2; exit 1; }
if grep -aq 'PRIVATE KEY' "$DADO"; then echo "ERROR: el archivo contiene una llave privada. Copie solo el certificado público." >&2; exit 1; fi
CUANTOS="$({ grep -ao -- '-----BEGIN [A-Z0-9 ]*CERTIFICATE-----' "$DADO" || true; } | wc -l)"
[ "$CUANTOS" -eq 1 ] || { echo "ERROR: IN-3: el archivo debe traer un solo certificado en formato PEM (trae $CUANTOS); no se instala." >&2; exit 1; }
openssl x509 -in "$CERTIFICADO" -noout -text | grep -c 'CA:TRUE' > /dev/null || { echo "ERROR: el certificado no es una autoridad; no se instala." >&2; exit 1; }
HUELLA="$(openssl x509 -in "$CERTIFICADO" -noout -fingerprint -sha256 | cut -d= -f2)"
SUJETO="$(openssl x509 -in "$CERTIFICADO" -noout -subject | sed 's/^subject= *//')"
echo "Autoridad: $SUJETO"; echo "Huella SHA-256: $HUELLA"
if [ -n "$HUELLA_ESPERADA" ]; then
  esperada="$(printf '%s' "${HUELLA_ESPERADA#SHA256:}" | tr -d ' :' | tr 'a-f' 'A-F')"; real="$(printf '%s' "$HUELLA" | tr -d ':')"
  [ "$esperada" = "$real" ] || { echo "ERROR: la huella no coincide con la esperada; no se instala." >&2; exit 1; }
elif [ "$SI" != 1 ]; then
  read -r -p "¿Es la misma huella que mostró el instalador del servidor? (si/no) " r
  [ "$r" = si ] || { echo "Cancelado."; exit 1; }
fi
NOMBRE="plataforma-$(printf '%s' "$HUELLA" | tr -d ':' | cut -c1-12 | tr 'A-F' 'a-f')"
if [ -d /usr/local/share/ca-certificates ] && command -v update-ca-certificates > /dev/null; then
  DESTINO="/usr/local/share/ca-certificates/$NOMBRE.crt"; install -m 644 "$CERTIFICADO" "$DESTINO"; update-ca-certificates > /dev/null
elif [ -d /etc/pki/ca-trust/source/anchors ] && command -v update-ca-trust > /dev/null; then
  DESTINO="/etc/pki/ca-trust/source/anchors/$NOMBRE.crt"; install -m 644 "$CERTIFICADO" "$DESTINO"; update-ca-trust extract
else
  echo "ERROR: no se reconoce el almacén de confianza del sistema (se esperaba update-ca-certificates o update-ca-trust)." >&2; exit 1
fi
echo "Listo: el sistema confía en la autoridad ($NOMBRE)."
# Chrome y otros navegadores usan su propia base NSS del usuario: se agrega si existe certutil.
if command -v certutil > /dev/null && [ -n "${SUDO_USER:-}" ]; then
  casa="$(getent passwd "$SUDO_USER" | cut -d: -f6)"
  if [ -d "$casa/.pki/nssdb" ]; then
    runuser -u "$SUDO_USER" -- certutil -d "sql:$casa/.pki/nssdb" -A -t "C,," -n "$NOMBRE" -i "$DESTINO" && echo "Agregada también a la base de navegadores de $SUDO_USER."
  fi
fi
echo "Firefox usa su propio almacén: ver LEEME.md, apartado Confianza en las PCs."
