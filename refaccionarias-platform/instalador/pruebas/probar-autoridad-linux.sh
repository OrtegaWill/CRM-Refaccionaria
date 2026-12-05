#!/usr/bin/env bash
# DEC-212 (N-03): la autoridad local solo admite los nombres de --direccion, localhost y las IP locales o dadas. Prueba las funciones de
# lib/comun.sh y, con openssl, que un certificado con otro nombre o con una IP pública NO valida contra esa autoridad. No necesita instalar ni
# ser administrador; las llaves se generan al correr. La corre probar-linux.sh. Uso: probar-autoridad-linux.sh [carpeta con lib/comun.sh]
set -euo pipefail
DIR="${1:-$(dirname "$(readlink -f "$0")")/../linux}"
# shellcheck source=../linux/lib/comun.sh
. "$DIR/lib/comun.sh"
T="$(mktemp -d)"; trap 'rm -rf "$T"' EXIT
pasa() { echo "PASA   $*"; }
falla() { echo "FALLA  $*" >&2; exit 1; }

esperado='DNS:localhost
DNS:servidor
IP:10.0.0.0/8
IP:127.0.0.0/8
IP:172.16.0.0/12
IP:192.168.0.0/16
IP:198.51.100.7/32
IP:::1/128
IP:fd00::5/128'
[ "$(nombres_autoridad Servidor 192.168.1.10 198.51.100.7 fd00::5 localhost 127.0.0.1 ::1)" = "$esperado" ] || falla "N-03: la lista de nombres no es la esperada"
pasa "N-03: la lista lleva los nombres dados, localhost, los rangos locales y solo las IP dadas fuera de ellos"
[ "$(nombres_autoridad servidor | restriccion_openssl)" = 'critical,permitted;DNS:localhost,permitted;DNS:servidor,permitted;IP:10.0.0.0/255.0.0.0,permitted;IP:127.0.0.0/255.0.0.0,permitted;IP:172.16.0.0/255.240.0.0,permitted;IP:192.168.0.0/255.255.0.0,permitted;IP:::1/ffff:ffff:ffff:ffff:ffff:ffff:ffff:ffff' ] \
  || falla "N-03: la extensión para openssl no es la esperada"
pasa "N-03: la extensión es crítica y lleva las máscaras de cada rango"

nombres_autoridad servidor 192.168.1.10 > "$T/nombres"
autoridad_admite "$T/nombres" servidor 10.20.30.40 172.31.0.1 localhost > /dev/null || falla "N-03: no admitió un nombre dado o IP locales"
! autoridad_admite "$T/nombres" otro > /dev/null || falla "N-03: admitió un nombre que no se dio"
! autoridad_admite "$T/nombres" 172.32.0.1 > /dev/null || falla "N-03: admitió una IP fuera de los rangos locales"
[ "$(autoridad_admite "$T/nombres" servidor otro 203.0.113.9 || true)" = $'DNS:otro\nIP:203.0.113.9/32' ] || falla "N-03: no dijo qué direcciones faltan"
: > "$T/vacia"; ! autoridad_admite "$T/vacia" servidor > /dev/null || falla "N-03: una lista vacía admitió algo"
pasa "N-03: la autoridad guardada admite solo lo suyo y dice qué falta"

# Con openssl, como lo hace instalar.sh: autoridad con la extensión y certificados de servidor firmados por ella.
openssl genrsa -out "$T/ca.key" 2048 2> /dev/null
openssl req -x509 -new -key "$T/ca.key" -sha256 -days 2 -out "$T/ca.crt" -subj "/CN=Autoridad local - prueba" \
  -addext "basicConstraints=critical,CA:true,pathlen:0" -addext "keyUsage=critical,keyCertSign,cRLSign" -addext "subjectKeyIdentifier=hash" \
  -addext "nameConstraints=$(restriccion_openssl < "$T/nombres")"
openssl x509 -in "$T/ca.crt" -noout -text | grep -c 'X509v3 Name Constraints: critical' > /dev/null || falla "N-03: la autoridad no lleva la restricción crítica"
hoja() {  # cn alternativos -> 0 si valida contra la autoridad
  printf '[req]\ndistinguished_name=dn\nprompt=no\n[dn]\nCN=%s\n[ext]\nbasicConstraints=critical,CA:false\nextendedKeyUsage=serverAuth\nsubjectAltName=%s\n' "$1" "$2" > "$T/h.cnf"
  openssl genrsa -out "$T/h.key" 2048 2> /dev/null
  openssl req -new -key "$T/h.key" -out "$T/h.csr" -config "$T/h.cnf"
  openssl x509 -req -in "$T/h.csr" -CA "$T/ca.crt" -CAkey "$T/ca.key" -CAcreateserial -CAserial "$T/ca.srl" -out "$T/h.crt" -days 1 -extfile "$T/h.cnf" -extensions ext 2> /dev/null
  openssl verify -CAfile "$T/ca.crt" "$T/h.crt" > /dev/null 2>&1
}
hoja servidor "DNS:servidor,DNS:localhost,IP:127.0.0.1,IP:192.168.1.10" || falla "N-03: el certificado propio no validó"
! hoja www.ejemplo.com "DNS:www.ejemplo.com" || falla "N-03: la autoridad validó un nombre ajeno"
! hoja servidor "DNS:servidor,IP:203.0.113.9" || falla "N-03: la autoridad validó una IP pública que no se dio"
pasa "N-03: con openssl, un nombre ajeno o una IP pública no dada no validan; los propios sí"
