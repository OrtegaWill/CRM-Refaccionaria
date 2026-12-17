#!/usr/bin/env bash
# IT-516 (DEC-261; SPEC-SYN-002 §8.5): la clave pública de versiones del central. Sin servidor ni MySQL: las llaves se generan al vuelo, se prueban
# leer_clave_publica (lib/comun.sh), la negativa de instalar.sh antes de cambiar nada y la configuración que escribe (bloques extraídos de instalar.sh).
# Uso: probar-clave-versiones-linux.sh      (no necesita administrador ni cambia nada en el equipo)
set -euo pipefail
INSTALADOR="$(dirname "$(cd "$(dirname "$(readlink -f "$0")")" && pwd)")"
T="$(mktemp -d)"; trap 'rm -rf "$T"' EXIT
pasa() { echo "PASA   $*"; }
falla() { echo "FALLA  $*" >&2; exit 1; }
# shellcheck source=../linux/lib/comun.sh
. "$INSTALADOR/linux/lib/comun.sh"

openssl genpkey -algorithm EC -pkeyopt ec_paramgen_curve:P-256 -out "$T/central.pem" 2> /dev/null
openssl pkey -in "$T/central.pem" -pubout -out "$T/central.pub"
openssl pkey -in "$T/central.pem" -pubout -outform DER -out "$T/central.der"
ESPERADA="$(base64 -w0 "$T/central.der")"
openssl genpkey -algorithm EC -pkeyopt ec_paramgen_curve:P-384 2> /dev/null | openssl pkey -pubout -out "$T/p384.pub"
openssl genpkey -algorithm RSA -pkeyopt rsa_keygen_bits:2048 2> /dev/null | openssl pkey -pubout -out "$T/rsa.pub"
cat "$T/central.pub" "$T/central.pem" > "$T/ambas.pem"
echo "esto no es una clave" > "$T/basura.pub"
# Mismo encabezado y tamaño, pero el punto (todo ceros) no está en la curva.
{ head -c 27 "$T/central.der"; head -c 64 /dev/zero; } | base64 -w0 > "$T/fuera.pub"
: > "$T/vacia.pub"

[ "$(leer_clave_publica "$T/central.pub")" = "$ESPERADA" ] || falla "PEM: no devolvió la clave en base64"
printf '%s\r\n' "$ESPERADA" > "$T/una-linea.pub"
[ "$(leer_clave_publica "$T/una-linea.pub")" = "$ESPERADA" ] || falla "base64 en una línea: no la aceptó"
sed 's/$/\r/' "$T/central.pub" > "$T/crlf.pub"
[ "$(leer_clave_publica "$T/crlf.pub")" = "$ESPERADA" ] || falla "PEM con fin de línea de Windows: no la aceptó"
pasa "acepta la pública P-256 en PEM (LF o CRLF) o en base64"

codigo() { local rc=0; leer_clave_publica "$1" > "$T/s.txt" || rc=$?; [ ! -s "$T/s.txt" ] || falla "$1: imprimió una clave rechazada"; echo "$rc"; }
for f in p384.pub rsa.pub basura.pub fuera.pub vacia.pub no-existe.pub; do [ "$(codigo "$T/$f")" = 1 ] || falla "$f debía rechazarse con 1"; done
for f in central.pem ambas.pem; do [ "$(codigo "$T/$f")" = 2 ] || falla "$f (con llave privada) debía rechazarse con 2"; done
pasa "rechaza P-384, RSA, basura, punto fuera de la curva, vacío, inexistente y cualquier archivo con llave privada"

# instalar.sh se niega antes de cambiar nada.
M="$T/paquete"; mkdir -p "$M/lib"; cp "$INSTALADOR/linux/instalar.sh" "$M/"; cp "$INSTALADOR/linux/lib/"*.sh "$M/lib/"
negar() {  # archivo texto
  local rc=0; "$M/instalar.sh" --carpeta "$T/no-se-crea" --clave-publica-versiones "$1" > "$T/s.txt" 2>&1 || rc=$?
  [ "$rc" = 2 ] && grep -qF -- "$2" "$T/s.txt" && [ ! -e "$T/no-se-crea" ] || { cat "$T/s.txt" >&2; falla "instalar.sh con $1: código $rc"; }
}
negar "$T/central.pem" "trae una llave PRIVADA"
negar "$T/rsa.pub" "no es una clave pública ECDSA P-256"
negar "" "no es una clave pública ECDSA P-256"
pasa "instalar.sh sale con 2 sin cambiar nada ante una llave privada, otra clase de clave o un valor vacío"

# La configuración: el bloque que guarda o conserva la clave y escribir_entorno, tal como están en instalar.sh.
BLOQUE="$(sed -n '/^ARCHIVO_PUBLICA_VERSIONES=/,/^fi$/p' "$INSTALADOR/linux/instalar.sh")"
FUNCION="$(sed -n '/^escribir_entorno() {/,/^}$/p' "$INSTALADOR/linux/instalar.sh")"
[ -n "$BLOQUE" ] && [ -n "$FUNCION" ] || falla "no se encontraron los bloques en instalar.sh"
mkdir -p "$T/pki" "$T/conf"
configurar() {  # dada(0|1) clave
  BLOQUE="$BLOQUE" FUNCION="$FUNCION" LIB="$INSTALADOR/linux/lib/comun.sh" T="$T" DADA="$1" CLAVE="$2" bash -c '
    set -euo pipefail; . "$LIB"
    # Sin ser administrador no se puede dar el archivo a root.
    chown() { :; }
    PKI="$T/pki"; SEC="$T/conf"; ARCHIVO_ENTORNO="$T/conf/servidor.env"; CLAVE_VERSIONES_DADA="$DADA"; CLAVE_VERSIONES="$CLAVE"
    CADENA=x; PUERTO=1; CARPETA="$T"; PFX_CLAVE=x; LLAVE_MAESTRA=x; ARCHIVO_LLAVE_ENLACE="$T/enlace/enlace-central.key"; MYSQL_ANF=x; MYSQL_PUERTO=1; BASE=x; MIG_USUARIO=x; MIG_CLAVE=x
    eval "$BLOQUE"; eval "$FUNCION"; escribir_entorno false || true'
}
VARIABLE=Plataforma__Sincronizacion__Versiones__ClavePublicaDeFirma
configurar 0 ""
! grep -q "$VARIABLE" "$T/conf/servidor.env" && [ ! -e "$T/pki/versiones-central.pub" ] || falla "sin la clave no debía configurarse nada"
pasa "sin la opción la configuración queda como antes"
configurar 1 "$ESPERADA"
grep -qxF "$VARIABLE=$ESPERADA" "$T/conf/servidor.env" || falla "la clave dada no llegó a la configuración del servicio"
configurar 0 ""
grep -qxF "$VARIABLE=$ESPERADA" "$T/conf/servidor.env" || falla "al repetir sin la opción se perdió la clave instalada"
pasa "la clave dada llega a la configuración y se conserva al reinstalar o actualizar sin la opción"
echo "basura" > "$T/pki/versiones-central.pub"
if configurar 0 "" > "$T/s.txt" 2>&1; then falla "una clave guardada dañada debía detener el instalador"; fi
grep -q "está dañada" "$T/s.txt" || falla "falta el aviso de clave dañada"
pasa "una clave guardada dañada detiene el instalador con su aviso"
