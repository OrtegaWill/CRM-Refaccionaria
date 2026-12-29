#!/usr/bin/env bash
# IT-1271: crea con openssl las autoridades y los certificados de prueba, y el plan de casos. Las llaves nacen al correr y no salen de la
# carpeta dada. No toca ningún almacén. Uso: preparar.sh <carpeta nueva>
set -euo pipefail
mkdir "$1"; cd "$1"
CENTRAL=central.it1271.test; AJENO=ajeno.it1271.test
SIN4='excluded;IP:0.0.0.0/0.0.0.0'; SIN6='excluded;IP:0:0:0:0:0:0:0:0/0:0:0:0:0:0:0:0'
SOLO_IP='permitted;IP:127.0.0.2/255.255.255.255'

autoridad() {  # nombre [restricción]
  { printf '[req]\ndistinguished_name=dn\nprompt=no\nx509_extensions=v3\n[dn]\nCN=IT-1271 autoridad de prueba %s\n[v3]\n' "$1"
    printf 'basicConstraints=critical,CA:true,pathlen:0\nkeyUsage=critical,keyCertSign,cRLSign\nextendedKeyUsage=serverAuth\nsubjectKeyIdentifier=hash\n'
    [ $# -lt 2 ] || printf 'nameConstraints=critical,permitted;DNS:%s%s\n' "$CENTRAL" "$2"; } > "ca-$1.cnf"
  openssl req -x509 -newkey rsa:3072 -nodes -keyout "ca-$1.key" -out "ca-$1.crt" -sha256 -days 2 -config "ca-$1.cnf" 2> /dev/null
}
autoridad sinip  ",$SIN4,$SIN6"
autoridad conip  ",$SOLO_IP"
autoridad conip6 ",$SOLO_IP,$SIN6"
autoridad noip   ""
autoridad solo4  ",$SIN4"
autoridad libre

PUERTO=44300; : > plan.tsv
# id|grupo|autoridad|CN|SAN (vacío: sin SAN)|destino|esperado|descripción
caso() {
  PUERTO=$((PUERTO + 1))
  { printf '[req]\ndistinguished_name=dn\nprompt=no\n[dn]\nCN=%s\n[ext]\nbasicConstraints=critical,CA:false\nkeyUsage=critical,digitalSignature,keyEncipherment\n' "$4"
    printf 'extendedKeyUsage=serverAuth\nauthorityKeyIdentifier=keyid\n'
    [ -z "$5" ] || printf 'subjectAltName=%s\n' "$5"; } > "$1.cnf"
  openssl req -new -newkey rsa:2048 -nodes -keyout "$1.key" -out "$1.csr" -config "$1.cnf" 2> /dev/null
  openssl x509 -req -in "$1.csr" -CA "ca-$3.crt" -CAkey "ca-$3.key" -CAcreateserial -out "$1.crt" -days 1 -sha256 -extfile "$1.cnf" -extensions ext 2> /dev/null
  printf '%s\t%s\t%s\thttps://%s:%s/\t%s\t%s\n' "$1" "$2" "$3" "$6" "$PUERTO" "$7" "$8" >> plan.tsv
}
# Los de la ficha.
caso f01 ficha sinip  $CENTRAL "DNS:$CENTRAL" $CENTRAL acepta  "Nombre del central"
caso f02 ficha sinip  $AJENO   "DNS:$AJENO"   $AJENO   rechaza "Otro nombre"
caso f03 ficha sinip  $CENTRAL "DNS:$CENTRAL,IP:127.0.0.2" 127.0.0.2 rechaza "Autoridad sin --ip: una IPv4"
caso f04 ficha sinip  $CENTRAL "DNS:$CENTRAL,IP:::1"       "[::1]"   rechaza "Autoridad sin --ip: una IPv6"
caso f05 ficha conip  $CENTRAL "DNS:$CENTRAL,IP:127.0.0.2" 127.0.0.2 acepta  "Autoridad con --ip: esa IP"
caso f06 ficha conip  $CENTRAL "DNS:$CENTRAL,IP:127.0.0.3" 127.0.0.3 rechaza "Autoridad con --ip: otra IPv4"
caso f07 ficha conip  $CENTRAL "DNS:$CENTRAL,IP:::1"       "[::1]"   rechaza "Autoridad con --ip: una IPv6"
caso f08 ficha noip   $CENTRAL "DNS:$CENTRAL,IP:127.0.0.2" 127.0.0.2 anota   "Autoridad que no menciona las IP: una IPv4"
caso f09 ficha solo4  $CENTRAL "DNS:$CENTRAL,IP:::1"       "[::1]"   anota   "Autoridad que excluye IPv4 y no IPv6: una IPv6"
# Añadidos: la otra forma de escribir «solo esa IP» (excluye además ::/0) y certificados ajenos disfrazados.
caso a01 extra conip  $CENTRAL "DNS:$CENTRAL" $CENTRAL acepta  "Con --ip: nombre del central"
caso a02 extra conip  $AJENO   "DNS:$AJENO"   $AJENO   rechaza "Con --ip: otro nombre"
caso a03 extra conip6 $CENTRAL "DNS:$CENTRAL,IP:127.0.0.2" 127.0.0.2 acepta  "Con --ip y ::/0 excluida: esa IP"
caso a04 extra conip6 $CENTRAL "DNS:$CENTRAL,IP:127.0.0.3" 127.0.0.3 rechaza "Con --ip y ::/0 excluida: otra IPv4"
caso a05 extra conip6 $CENTRAL "DNS:$CENTRAL,IP:::1"       "[::1]"   rechaza "Con --ip y ::/0 excluida: una IPv6"
caso a06 extra sinip  $CENTRAL "DNS:$CENTRAL,DNS:$AJENO" $AJENO rechaza "Sin --ip: central y otro nombre juntos"
caso a07 extra sinip  $AJENO   ""             $AJENO   rechaza "Sin --ip: otro nombre solo en el CN, sin SAN"
caso a08 extra conip  $AJENO   "IP:127.0.0.2" $AJENO   rechaza "Con --ip: otro nombre solo en el CN, SAN con la IP admitida"
# Controles: lo mismo, firmado por una autoridad sin restricciones. Si aceptan, un rechazo de arriba solo se debe a la restricción.
caso c02 control libre $AJENO  "DNS:$AJENO"   $AJENO   acepta "Control: otro nombre"
caso c03 control libre $CENTRAL "DNS:$CENTRAL,IP:127.0.0.2" 127.0.0.2 acepta "Control: una IPv4"
caso c06 control libre $CENTRAL "DNS:$CENTRAL,IP:127.0.0.3" 127.0.0.3 acepta "Control: otra IPv4"
caso c04 control libre $CENTRAL "DNS:$CENTRAL,IP:::1"       "[::1]"   acepta "Control: una IPv6"
caso c07 control libre $AJENO  ""             $AJENO   anota  "Control: otro nombre solo en el CN, sin SAN"
caso c08 control libre $AJENO  "IP:127.0.0.2" $AJENO   anota  "Control: otro nombre solo en el CN, SAN con una IP"
for a in sinip conip conip6 noip solo4 libre; do echo "== $a"; openssl x509 -in "ca-$a.crt" -noout -text | grep -A8 'Name Constraints' | grep -E 'Constraints|Permitted|Excluded|DNS:|IP:' || echo 'sin restricciones'; done
