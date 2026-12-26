#!/bin/bash
# IT-861 (DEC-316, ADR-018; SPEC-SYN-001 §6.1): pruebas de instalador/mac/autorizar-equipo.sh, sin servidor, sin red y sin
# tocar el Secure Enclave, la confianza del sistema ni Chrome: sc_auth, sudo, la conexión y la preferencia son dobles; la
# política de Chrome se escribe en un dominio de prueba propio que se borra al terminar. Corre en macOS (bash 3.2).
# Uso: ./probar-autorizar-equipo-mac.sh
set -uo pipefail
GUION="$(cd "$(dirname "$0")/.." && pwd)/mac/autorizar-equipo.sh"
T="$(mktemp -d)"; chmod 700 "$T"
DOMINIO="plataforma.pruebas.it861.$$"
export AUTORIZAR_CHROME_DOMINIO="$DOMINIO" AUTORIZAR_ESTADO="$T/estado" AUTORIZAR_LLAVERO_SISTEMA="$T/sistema.keychain"
trap 'defaults delete "$DOMINIO" >/dev/null 2>&1; rm -f "$HOME/Library/Preferences/$DOMINIO.plist"; rm -rf "$T"' EXIT
# shellcheck source=../mac/autorizar-equipo.sh
source "$GUION"; set +e +u
FALLAS=0; PASAN=0
afirmar() { if eval "$1"; then PASAN=$((PASAN + 1)); else FALLAS=$((FALLAS + 1)); printf 'FALLA  %s\n' "$2"; fi; }
DIR=https://prueba.local:8443
GUION_MD="$(cd "$(dirname "$0")/../../.." && pwd)/docs/guias/autorizar-equipo-mac.md"

# --- Dobles ---------------------------------------------------------------------------------------------
reiniciar() {
  ROOT=0; ENCLAVE=1; CONFIABLE=1; ESTADO_SERVIDOR=201; SUDO_OK=1
  : > "$T/se.txt"; : > "$T/llamadas.txt"; rm -rf "$AUTORIZAR_ESTADO" "$T/presente"; REMOVE_FALLA=0; ESTADO_DIR="$AUTORIZAR_ESTADO"
  defaults delete "$DOMINIO" >/dev/null 2>&1
}
cuenta_es_root() { [ "$ROOT" = 1 ]; }
hay_enclave() { [ "$ENCLAVE" = 1 ]; }
nombre_equipo() { printf 'Mac-PRUEBA'; }
# El llavero del sistema simulado es el archivo «presente»: add lo crea, delete-certificate lo quita, y quitar la
# configuración de confianza de un certificado que ya no está falla (como el real).
como_administrador() {
  printf 'sudo %s\n' "$*" >> "$T/llamadas.txt"; [ "$SUDO_OK" = 1 ] || return 1
  case "$*" in
    *add-trusted-cert*) : > "$T/presente" ;;
    *remove-trusted-cert*) [ "$REMOVE_FALLA" = 0 ] && [ -e "$T/presente" ] ;;
    *delete-certificate*) rm -f "$T/presente" ;;
  esac
}
confianza_presente() { [ -e "$T/presente" ]; }
servidor_confiable() { printf 'confiable %s\n' "$1" >> "$T/llamadas.txt"; [ "$CONFIABLE" = 1 ]; }
activar_equipo() { printf 'activar %s %s\n' "$1" "$2" >> "$T/llamadas.txt"; cp "$3" "$T/cuerpo-enviado.json"; printf '%s' "$ESTADO_SERVIDOR"; }
# sc_auth simulado: una línea por identidad «p-256-ne HASH none ETIQUETA CN». Anota los argumentos de cada creación.
se_crear() { printf 'se_crear %s\n' "$*" >> "$T/llamadas.txt"; printf 'p-256-ne %s none %s %s\n' "$(printf '%s' "$1" | shasum | cut -c1-40 | tr a-f A-F)" "$1" "$2" >> "$T/se.txt"; }
se_listar() { cat "$T/se.txt"; }
se_solicitud() { "$OSSL" req -new -newkey ec -pkeyopt ec_paramgen_curve:P-256 -nodes -keyout "$T/doble.key" -subj "/CN=$3/O=$ORG" -out "$2" 2>/dev/null; }
se_importar_certificado() { printf 'importar %s\n' "$1" >> "$T/llamadas.txt"; }
se_borrar() { printf 'borrar %s\n' "$1" >> "$T/llamadas.txt"; grep -v " $1 " "$T/se.txt" > "$T/se.n"; mv "$T/se.n" "$T/se.txt"; }
poner_preferencia() { printf 'preferencia %s %s\n' "$1" "$2" >> "$T/llamadas.txt"; }
quitar_preferencia() { printf 'quitar-preferencia %s\n' "$1" >> "$T/llamadas.txt"; }
pedir_cierre_navegadores() { :; }
abrir_direccion() { :; }
salida_de() { "$@" > "$T/salida.txt" 2>&1; echo $?; }
llamo() { grep -q "$1" "$T/llamadas.txt"; }

# --- Ningún camino deja la llave exportable -------------------------------------------------------------
afirmar '! grep -vE "^[[:space:]]*#" "$GUION" | grep -qE "security +import|import-ctk-identities|create-keypair|pkcs12"' \
  'el guion no importa llaves ni crea llaves fuera del Secure Enclave (security import -x se pudo exportar en la fase 0)'
afirmar 'grep -qE "create-ctk-identity .*-k p-256-ne " "$GUION" && ! grep -qE "create-ctk-identity .*-k p-(256|384|521) " "$GUION"' \
  'sc_auth crea la llave con -k p-256-ne (no exportable), nunca con un tipo exportable'

reiniciar
afirmar '[ "$(salida_de autorizar "$DIR" 12345678 "" "" "")" = 0 ]' 'autorizar con todo bien sale con 0'
afirmar 'llamo "se_crear plataforma-equipo-"' 'la identidad se crea en el Secure Enclave con la etiqueta de la dirección'
afirmar 'grep -q "\"proteccion\":\"enclave\"" "$T/cuerpo-enviado.json"' 'la Mac con Secure Enclave manda proteccion enclave'
afirmar 'grep -q "\"sistema\":\"macos\"" "$T/cuerpo-enviado.json" && ! grep -q huella "$T/cuerpo-enviado.json"' 'el cuerpo lleva sistema macos y no lleva huella'
afirmar 'grep -q "Equipo autorizado (protección: enclave)" "$T/salida.txt"' 'dice la protección obtenida'
afirmar '! grep -q 12345678 "$T/salida.txt" && grep -q "\*\*\*\*\*\*78" "$T/salida.txt"' 'el código nunca se imprime completo'
afirmar 'llamo "preferencia " && [ "$(leer_politica)" = "$(entrada_politica "$DIR")" ]' 'deja preferencia de identidad y política de Chrome'

# --- Sin Secure Enclave: no cae a una llave exportable y lo dice ---------------------------------------
reiniciar; ENCLAVE=0
afirmar '[ "$(salida_de autorizar "$DIR" 12345678 "" "" "")" = 6 ]' 'sin Secure Enclave sale con 6'
afirmar 'grep -q "no tiene Secure Enclave" "$T/salida.txt" && grep -q "llavero" "$T/salida.txt"' 'sin Secure Enclave dice por qué no usa el llavero'
afirmar '! llamo se_crear && ! llamo activar' 'sin Secure Enclave no crea identidad ni usa el código'

# --- La huella que calcula el guion es la del servidor: SHA-256 del certificado en DER --------------------
"$OSSL" req -x509 -newkey ec -pkeyopt ec_paramgen_curve:P-256 -nodes -keyout "$T/h.key" -subj "/CN=Huella/O=$ORG" -days 1 -out "$T/h.pem" 2>/dev/null
"$OSSL" x509 -in "$T/h.pem" -outform der -out "$T/h.der"
afirmar '[ "$(huella_sha256 "$T/h.pem")" = "$(shasum -a 256 "$T/h.der" | cut -c1-64 | tr a-f A-F)" ]' 'huella SHA-256 = SHA256(RawData) del certificado'
afirmar '[ "$(huella_sha256 "$T/h.pem")" = "$("$OSSL" x509 -in "$T/h.pem" -noout -fingerprint -sha256 | cut -d= -f2 | tr -d :)" ]' 'huella igual a la de openssl'

# --- La protección solo puede ser de la lista ------------------------------------------------------------
afirmar 'cuerpo_activacion 12345678 Mac enclave >/dev/null 2>&1' 'acepta enclave'
for p in llavero software tpm archivo ENCLAVE "" "enclave x"; do
  afirmar '! cuerpo_activacion 12345678 Mac "$p" >/dev/null 2>&1' "rechaza la protección «$p»"
done
afirmar '[ "$(cuerpo_activacion 12345678 "Mac \"uno\"" enclave)" = "{\"codigo\":\"12345678\",\"descripcion\":{\"nombre\":\"Mac \\\"uno\\\"\",\"sistema\":\"macos\"},\"proteccion\":\"enclave\"}" ]' 'cuerpo JSON exacto y con comillas escapadas'

# --- Datos, cuenta, confianza y rechazo -----------------------------------------------------------------
reiniciar
afirmar '[ "$(salida_de autorizar http://prueba.local:8443 12345678 "" "" "")" = 1 ]' 'dirección sin https sale con 1'
afirmar '[ "$(salida_de autorizar "$DIR" 1234567 "" "" "")" = 1 ]' 'código de 7 dígitos sale con 1'
afirmar '[ "$(salida_de autorizar "$DIR" 12345678 "$T/h.pem" "" "")" = 1 ]' '--autoridad sin --huella sale con 1'
ROOT=1; afirmar '[ "$(salida_de autorizar "$DIR" 12345678 "" "" "")" = 2 ] && ! llamo se_crear' 'con sudo sale con 2 sin crear nada'
reiniciar; CONFIABLE=0
afirmar '[ "$(salida_de autorizar "$DIR" 12345678 "" "" "")" = 4 ] && ! llamo se_crear' 'sin confianza sale con 4 sin crear nada'
reiniciar; ESTADO_SERVIDOR=409
afirmar '[ "$(salida_de autorizar "$DIR" 12345678 "" "" "")" = 5 ] && llamo "^borrar " && [ ! -s "$T/se.txt" ]' 'rechazo: sale con 5 y borra la identidad recién creada'

# --- Autoridad: se revisa antes de instalar; con permiso cancelado no se usa el código -------------------
"$OSSL" req -x509 -newkey ec -pkeyopt ec_paramgen_curve:P-256 -nodes -keyout "$T/a.key" -subj "/CN=Autoridad prueba" -addext basicConstraints=critical,CA:TRUE -days 1 -out "$T/a.pem" 2>/dev/null
HA="$(huella_sha256 "$T/a.pem")"
reiniciar
afirmar '[ "$(salida_de autorizar "$DIR" 12345678 "$T/a.pem" 00AA "")" = 7 ] && ! llamo sudo' 'huella equivocada: sale con 7 sin pedir administrador'
cat "$T/a.pem" "$T/a.key" > "$T/con-llave.pem"
afirmar '[ "$(salida_de autorizar "$DIR" 12345678 "$T/con-llave.pem" "$HA" "")" = 7 ] && ! llamo sudo' 'autoridad con llave privada: no se instala'
reiniciar; SUDO_OK=0
afirmar '[ "$(salida_de autorizar "$DIR" 12345678 "$T/a.pem" "$HA" "")" = 3 ] && ! llamo se_crear' 'permiso cancelado: sale con 3 sin crear nada'
reiniciar
afirmar '[ "$(salida_de autorizar "$DIR" 12345678 "$T/a.pem" "$HA" "")" = 0 ] && llamo "sudo security add-trusted-cert -d -r trustRoot"' 'instala la confianza con add-trusted-cert'

# --- Autorizar de nuevo: solo se borran las identidades anteriores de esa dirección ---------------------
reiniciar
salida_de autorizar "https://otra.local:8443" 12345678 "" "" "" >/dev/null
salida_de autorizar "$DIR" 12345678 "" "" "" >/dev/null; primera="$(etiquetas_de_direccion "$DIR")"
salida_de autorizar "$DIR" 12345678 "" "" "" >/dev/null; segunda="$(etiquetas_de_direccion "$DIR")"
afirmar '[ "$(printf "%s\n" "$segunda" | wc -l | tr -d " ")" = 1 ] && [ "$segunda" != "$primera" ]' 'queda una sola identidad de la dirección, la nueva'
afirmar '[ -n "$(etiquetas_de_direccion https://otra.local:8443)" ]' 'no toca las identidades de otra dirección'
afirmar '[ "$(leer_politica | grep -c prueba.local)" = 1 ]' 'no duplica la entrada de la política'

# --- Limpiar: identidad, preferencia, política (solo la suya) y confianza --------------------------------
reiniciar
defaults write "$DOMINIO" AutoSelectCertificateForUrls -array-add '<string>{"pattern":"https://ajena.local","filter":{}}</string>'
salida_de autorizar "$DIR" 12345678 "$T/a.pem" "$HA" "" >/dev/null
afirmar '[ -n "$(etiquetas_de_direccion "$DIR")" ] && [ "$(leer_politica | wc -l | tr -d " ")" = 2 ]' 'antes de limpiar hay identidad y dos entradas de política'
: > "$T/llamadas.txt"
afirmar '[ "$(salida_de limpiar "$DIR")" = 0 ]' 'limpiar sale con 0'
afirmar '[ -z "$(etiquetas_de_direccion "$DIR")" ]' 'limpiar borra la identidad'
afirmar 'llamo "quitar-preferencia $DIR"' 'limpiar quita la preferencia de identidad'
afirmar '[ "$(leer_politica)" = "{\"pattern\":\"https://ajena.local\",\"filter\":{}}" ]' 'limpiar quita solo su entrada de la política de Chrome'
afirmar 'llamo "sudo security remove-trusted-cert -d" && llamo "sudo security delete-certificate -Z "' 'limpiar quita la confianza que instaló'
afirmar '[ ! -e "$AUTORIZAR_ESTADO/registro.txt" ]' 'limpiar deja vacío el registro'


# --- (1) El código no viaja en un argumento: se lee sin eco o de la entrada estándar ----------------------
reiniciar
afirmar '[ "$(printf "12345678\n" | salida_de principal --direccion "$DIR")" = 0 ] && grep -q "\"codigo\":\"12345678\"" "$T/cuerpo-enviado.json" && ! grep -q "inseguro" "$T/salida.txt"' 'sin --codigo lee el código de la entrada estándar, sin aviso'
reiniciar
afirmar '[ "$(printf "" | salida_de principal --direccion "$DIR")" = 1 ] && ! llamo se_crear && ! llamo activar' 'sin código en la entrada: sale con 1 sin crear nada'
afirmar '[ "$(printf "12345678\n" | salida_de principal --direccion http://x.local:1)" = 1 ] && ! llamo se_crear' 'dirección mala: sale con 1 antes de leer el código'
reiniciar
afirmar '[ "$(salida_de principal --direccion "$DIR" --codigo 12345678 </dev/null)" = 0 ] && grep -q "inseguro" "$T/salida.txt" && grep -q "(ps)" "$T/salida.txt"' '--codigo funciona pero avisa que es inseguro (historial y ps)'
afirmar '! grep -E "^# +\./autorizar-equipo.sh .*--codigo [0-9]{8}" "$GUION" && ! grep -E "autorizar-equipo.sh .*--codigo [0-9]{8}" "$GUION_MD"' 'ni el guion ni la guía muestran el código en la línea de comandos'

# --- (2) El 400 del servidor por protección no admitida se distingue del código inválido -----------------
reiniciar; ESTADO_SERVIDOR=400
afirmar '[ "$(salida_de autorizar "$DIR" 12345678 "" "" "")" = 5 ] && grep -q "aún no acepta este tipo de protección" "$T/salida.txt" && grep -q "No pida otro código todavía" "$T/salida.txt" && [ ! -s "$T/se.txt" ]' '400: dice que puede ser el tipo de protección, no pide otro código y borra la identidad'
reiniciar; ESTADO_SERVIDOR=409
afirmar '[ "$(salida_de autorizar "$DIR" 12345678 "" "" "")" = 5 ] && grep -q "Pida otro código" "$T/salida.txt" && ! grep -q "aún no acepta" "$T/salida.txt"' 'otro rechazo: pide otro código'
reiniciar; ESTADO_SERVIDOR="0 SIN_IDENTIDAD"
afirmar '[ "$(salida_de autorizar "$DIR" 12345678 "" "" "")" = 5 ] && grep -q "Falla local" "$T/salida.txt" && grep -q "SIN_IDENTIDAD" "$T/salida.txt" && ! grep -q "Pida otro código" "$T/salida.txt" && [ ! -s "$T/se.txt" ]' 'SIN_IDENTIDAD: falla local, no pide otro código'
reiniciar; ESTADO_SERVIDOR="0 SIN_CUERPO"
afirmar '[ "$(salida_de autorizar "$DIR" 12345678 "" "" "")" = 5 ] && grep -q "Falla local" "$T/salida.txt" && grep -q "SIN_CUERPO" "$T/salida.txt"' 'SIN_CUERPO: falla local'
reiniciar; ESTADO_SERVIDOR="0 SIN_RESPUESTA tiempo agotado"
afirmar '[ "$(salida_de autorizar "$DIR" 12345678 "" "" "")" = 5 ] && grep -q "No hubo respuesta del servidor (SIN_RESPUESTA tiempo agotado)" "$T/salida.txt" && ! grep -q "Falla local" "$T/salida.txt"' 'respuesta 0: dice que no hubo respuesta y conserva el motivo'

# --- (3) Registro de la confianza: idempotente, revierte y limpiar tolera lo ya quitado -----------------
reiniciar
salida_de autorizar "$DIR" 12345678 "$T/a.pem" "$HA" "" >/dev/null; salida_de autorizar "$DIR" 12345678 "$T/a.pem" "$HA" "" >/dev/null
afirmar '[ "$(grep -c "^confianza " "$AUTORIZAR_ESTADO/registro.txt")" = 1 ]' 'la misma autoridad dos veces deja una sola línea en el registro'
: > "$T/llamadas.txt"
afirmar '[ "$(salida_de limpiar "$DIR")" = 0 ] && [ "$(grep -c "remove-trusted-cert" "$T/llamadas.txt")" = 1 ] && [ ! -e "$T/presente" ] && [ ! -e "$AUTORIZAR_ESTADO/registro.txt" ]' 'limpiar tras dos autorizaciones sale con 0 y quita la confianza una sola vez'
reiniciar
salida_de autorizar "$DIR" 12345678 "$T/a.pem" "$HA" "" >/dev/null; rm -f "$T/presente"; : > "$T/llamadas.txt"
afirmar '[ "$(salida_de limpiar "$DIR")" = 0 ] && ! llamo "remove-trusted-cert" && [ ! -e "$AUTORIZAR_ESTADO/registro.txt" ]' 'limpiar con el certificado ya quitado sale con 0 y limpia el registro'
reiniciar
salida_de autorizar "$DIR" 12345678 "$T/a.pem" "$HA" "" >/dev/null; REMOVE_FALLA=1
afirmar '[ "$(salida_de limpiar "$DIR")" = 0 ] && [ ! -e "$T/presente" ]' 'si la configuración de confianza ya no estaba, limpiar igual quita el certificado'
reiniciar; SUDO_OK=0
salida_de autorizar "$DIR" 12345678 "$T/a.pem" "$HA" "" >/dev/null
afirmar '[ ! -e "$AUTORIZAR_ESTADO/registro.txt" ] && ! ls "$AUTORIZAR_ESTADO"/confianza-*.pem >/dev/null 2>&1' 'si falla add-trusted-cert se revierte el registro y el certificado guardado'
reiniciar
salida_de autorizar "$DIR" 12345678 "$T/a.pem" "$HA" "" >/dev/null; SUDO_OK=0
salida_de autorizar "$DIR" 12345678 "$T/a.pem" "$HA" "" >/dev/null
afirmar '[ "$(grep -c "^confianza " "$AUTORIZAR_ESTADO/registro.txt")" = 1 ] && ls "$AUTORIZAR_ESTADO"/confianza-*.pem >/dev/null 2>&1' 'un fallo posterior no borra el registro de una confianza ya instalada'
reiniciar; ESTADO_DIR=/dev/null/no
afirmar '[ "$(salida_de autorizar "$DIR" 12345678 "$T/a.pem" "$HA" "")" = 7 ] && ! llamo add-trusted-cert && ! llamo activar' 'sin poder anotar no se confía: sale con 7 sin tocar el sistema ni usar el código'
ESTADO_DIR="$AUTORIZAR_ESTADO"

# --- Observaciones: dirección sin caracteres peligrosos, sin «llavero», INT/TERM ---------------------------
for d in 'https://a"b.local:1' 'https://a<b.local:1' 'https://a>b.local:1' 'https://a&b.local:1' 'https://a\b.local:1'; do
  afirmar '! direccion_valida "$d"' "la dirección «$d» no es válida"
done
afirmar 'direccion_valida https://sucursal.local:8443' 'la dirección normal sí es válida'
afirmar '! proteccion_valida llavero && ! grep -q "^PROTECCIONES_MAC=.*llavero" "$GUION"' 'llavero ya no está entre las protecciones'
reiniciar
( IDENT_HASH=HASHX; IDENT_ACTIVA=0; TEMPORAL_ACTUAL="$T/tmp-int"; mkdir "$TEMPORAL_ACTUAL"; al_interrumpir 130 ) >/dev/null 2>&1; rc=$?
afirmar '[ "$rc" = 130 ] && llamo "borrar HASHX" && [ ! -e "$T/tmp-int" ]' 'al interrumpir se borra la identidad no activada y la carpeta temporal'
reiniciar
( IDENT_HASH=HASHX; IDENT_ACTIVA=1; TEMPORAL_ACTUAL=""; al_interrumpir 143 ) >/dev/null 2>&1
afirmar '! llamo "borrar HASHX"' 'al interrumpir no se borra una identidad ya activada'
reiniciar
( activar_equipo() { cp "$3" "$T/cuerpo-enviado.json"; sleep 4 & wait $!; printf 201; }; autorizar "$DIR" 12345678 "" "" "" ) >/dev/null 2>&1 &
pid=$!; sleep 2; kill -TERM "$pid" 2>/dev/null; wait "$pid" 2>/dev/null; rc=$?
afirmar '[ "$rc" = 143 ] && llamo "^borrar " && [ ! -s "$T/se.txt" ]' 'TERM real durante la activación: sale con 143 y borra la identidad'
sleep 3   # el «sleep 4» del doble termina solo

printf '\n%s pasan, %s fallan\n' "$PASAN" "$FALLAS"
[ "$FALLAS" = 0 ]
