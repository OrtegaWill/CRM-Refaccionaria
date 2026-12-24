#!/bin/bash
# Fase 0 en Mac (DEC-316): certificado de equipo de prueba, confianza, preferencia de identidad y limpieza.
# La llave se crea EN ESTA MAC al ejecutar. Nada se guarda en el repositorio. Lo creado se anota (sin secretos)
# en ~/Library/Application Support/fase0-equipo/creados.txt para poder limpiarlo después.
#
#   ./preparar-equipo.sh estado
#   ./preparar-equipo.sh crear [--se|--software] [--ajeno] [--llavero RUTA] [--sin-aviso]
#   ./preparar-equipo.sh confianza --servidor IP_O_NOMBRE [--puerto-http 8080]     (pide contraseña de administrador)
#   ./preparar-equipo.sh preferencia --url https://IP_O_NOMBRE:8443/ [--llavero RUTA]
#   ./preparar-equipo.sh politica-chrome --url https://IP_O_NOMBRE:8443
#   ./preparar-equipo.sh quitar-politica-chrome
#   ./preparar-equipo.sh limpiar            (borra SOLO lo que este guion creó)
#
#  --se        llave en el Secure Enclave, no exportable (sc_auth create-ctk-identity -k p-256-ne). Por omisión si hay.
#  --software  llave en el llavero de la sesión (security import -x). OJO: en macOS 27 se comprobó que la llave
#              SÍ se puede exportar pese a -x; solo --se es de verdad no exportable.
#  --sin-aviso  (solo --software) permite a Safari y Chrome usar la llave sin preguntar.
set -euo pipefail

ORG=Plataforma-Equipos
ORG_AJENA=Prueba-Ajena
ORG_SERVIDOR=Plataforma-Fase0
EST="${FASE0_ESTADO:-$HOME/Library/Application Support/fase0-equipo}"
REG="$EST/creados.txt"
CHROME_DOMINIO="${FASE0_CHROME_DOMINIO:-com.google.Chrome}"   # solo para probar el guion sin tocar Chrome
OSSL="${OPENSSL:-/usr/bin/openssl}"
LLAVERO_SESION="$HOME/Library/Keychains/login.keychain-db"
TMP=$(mktemp -d); chmod 700 "$TMP"; trap 'rm -rf "$TMP"' EXIT   # temporales; se borran al terminar

fallar() { echo; echo "ERROR: $*" >&2; exit 1; }
anotar() { mkdir -p "$EST"; chmod 700 "$EST"; echo "$*" >> "$REG"; }
huella256() { "$OSSL" x509 -in "$1" -noout -fingerprint -sha256 | cut -d= -f2; }
huella1() { "$OSSL" x509 -in "$1" -noout -fingerprint -sha1 | cut -d= -f2 | tr -d :; }
hay_se() { [ "$(uname -m)" = arm64 ] || system_profiler SPiBridgeDataType 2>/dev/null | grep 'T2' >/dev/null; }
es_admin() { id -Gn | tr ' ' '\n' | grep -x admin >/dev/null; }

# Lee opciones comunes.
SERVIDOR=""; PUERTO_HTTP=8080; URL=""; LLAVERO=""; PROT=""; AJENO=0; SIN_AVISO=0
leer_opciones() {
  while [ $# -gt 0 ]; do
    case "$1" in
      --servidor) SERVIDOR="$2"; shift ;;
      --puerto-http) PUERTO_HTTP="$2"; shift ;;
      --url) URL="$2"; shift ;;
      --llavero) LLAVERO="$2"; shift ;;
      --se) PROT=se ;;
      --software) PROT=software ;;
      --ajeno) AJENO=1 ;;
      --sin-aviso) SIN_AVISO=1 ;;
      *) fallar "opción desconocida: $1" ;;
    esac
    shift
  done
}

estado() {
  echo "== Equipo =="
  echo "macOS: $(sw_vers -productVersion) ($(sw_vers -buildVersion))   chip: $(uname -m)   modelo: $(sysctl -n hw.model)"
  echo "Usuario: $(id -un)   administrador: $(es_admin && echo sí || echo no)"
  if hay_se; then echo "Secure Enclave: sí (Apple silicon o chip T2)"; else echo "Secure Enclave: no detectado"; fi
  echo "Administrada por MDM: $(profiles status -type enrollment 2>/dev/null | tr '\n' ' ' || echo 'no se pudo leer')"
  sysctl -n kern.hv_vmm_present 2>/dev/null | grep 1 >/dev/null && echo "MÁQUINA VIRTUAL: la prueba es ORIENTATIVA"
  echo; echo "== Navegadores =="
  for a in "Safari" "Google Chrome" "Microsoft Edge" "Firefox"; do
    p="/Applications/$a.app"; [ "$a" = Safari ] && [ ! -d "$p" ] && p="/System/Volumes/Preboot/Cryptexes/App/System/Applications/Safari.app"
    if [ -d "$p" ]; then echo "$a $(defaults read "$p/Contents/Info" CFBundleShortVersionString 2>/dev/null)"; else echo "$a: no instalado"; fi
  done
  echo; echo "== Identidades de la prueba en el Secure Enclave =="
  sc_auth list-ctk-identities 2>/dev/null | grep -E "fase0-|^Key Type" || echo "(ninguna)"
  echo; echo "== Identidades de la prueba en el llavero =="
  local tipo a b c
  if [ -f "$REG" ]; then
    while read -r tipo a b c; do
      [ "$tipo" = llavero ] || continue
      if security find-certificate -a -Z "$c" 2>/dev/null | grep -F "$a" >/dev/null; then echo "$b  SHA-1 $a  (presente en $c)"
      else echo "$b  SHA-1 $a  (YA NO ESTÁ en $c)"; fi
    done < "$REG"
  fi
  echo; echo "== Confianza del servidor de prueba (llavero del sistema) =="
  security find-certificate -a -c "Fase0" -Z /Library/Keychains/System.keychain 2>/dev/null | grep -E 'SHA-256|"alis"' || echo "(ninguna)"
  echo; echo "== Política de Chrome AutoSelectCertificateForUrls (usuario) =="
  defaults read "$CHROME_DOMINIO" AutoSelectCertificateForUrls 2>/dev/null || echo "(no hay)"
  echo; echo "== Lo que este guion creó =="
  [ -f "$REG" ] && cat "$REG" || echo "(nada)"
}

firmar_9999() {  # $1 = solicitud (CSR) ; $2 = salida. Emisor temporal: su llave se borra en cuanto firma.
  local t="$1.d"; mkdir -m 700 "$t"
  printf '[req]\ndistinguished_name=dn\nprompt=no\n[dn]\nCN=Emisor temporal fase0\nO=%s\n[ext]\nbasicConstraints=CA:FALSE\nkeyUsage=critical,digitalSignature\nextendedKeyUsage=clientAuth\n' "$ORG" > "$t/r.cnf"
  "$OSSL" genpkey -algorithm EC -pkeyopt ec_paramgen_curve:P-256 -out "$t/e.key" 2>/dev/null
  "$OSSL" req -new -x509 -key "$t/e.key" -out "$t/e.pem" -config "$t/r.cnf" -days 1 2>/dev/null
  "$OSSL" x509 -req -in "$1" -CA "$t/e.pem" -CAkey "$t/e.key" -set_serial "0x$("$OSSL" rand -hex 15)" \
    -days "$DIAS" -extfile "$t/r.cnf" -extensions ext -out "$2" 2>/dev/null
  rm -rf "$t"
}

crear() {
  [ "$(id -u)" = 0 ] && fallar "No lo corras con sudo: el certificado debe quedar en tu sesión de siempre."
  [ -n "$PROT" ] || { hay_se && PROT=se || PROT=software; }
  local o="$ORG" pre="Equipo"; [ $AJENO = 1 ] && { o="$ORG_AJENA"; pre="Otro"; }
  local corto; corto=$("$OSSL" rand -hex 3 | tr a-f A-F)
  local cn="$pre-$corto" etiqueta="fase0-equipo-$corto"; [ $AJENO = 1 ] && etiqueta="fase0-ajeno-$corto"
  DIAS=$(( ( $(date -j -u -f %Y-%m-%d 9999-12-31 +%s) - $(date +%s) ) / 86400 ))
  local t="$TMP/crear"; mkdir -m 700 "$t"
  if [ "$PROT" = se ]; then
    [ -z "$LLAVERO" ] || fallar "--llavero no aplica a --se (el Secure Enclave no está en un archivo de llavero)."
    sc_auth create-ctk-identity -l "$etiqueta" -k p-256-ne -t none -N "$cn" -O "$o" >/dev/null
    local hk; hk=$(sc_auth list-ctk-identities | awk -v l="$etiqueta" '$4==l {print $2}')
    [ -n "$hk" ] || fallar "No se creó la identidad en el Secure Enclave."
    # sc_auth la crea con vigencia de 1 año: se sustituye el certificado por uno al año 9999 sobre la MISMA llave.
    sc_auth create-ctk-csr -h "$hk" -f "$t/s.csr" -N "$cn" -O "$o"
    firmar_9999 "$t/s.csr" "$t/c.pem"
    sc_auth import-ctk-certificate -f "$t/c.pem"
    cp "$t/c.pem" "$EST/$etiqueta.pem" 2>/dev/null || { mkdir -p "$EST"; cp "$t/c.pem" "$EST/$etiqueta.pem"; }
    anotar "ctk $hk $(huella1 "$t/c.pem") $etiqueta"
  else
    local kc="${LLAVERO:-$LLAVERO_SESION}"
    printf '[req]\ndistinguished_name=dn\nprompt=no\n[dn]\nCN=%s\nO=%s\n[ext]\nbasicConstraints=CA:FALSE\nkeyUsage=critical,digitalSignature\nextendedKeyUsage=clientAuth\n' "$cn" "$o" > "$t/r.cnf"
    ( umask 077
      # RSA 2048: el importador de macOS falló con llaves EC en .p12 (probado en macOS 27).
      "$OSSL" genpkey -algorithm RSA -pkeyopt rsa_keygen_bits:2048 -out "$t/k.pem" 2>/dev/null
      "$OSSL" req -new -x509 -key "$t/k.pem" -out "$t/c.pem" -config "$t/r.cnf" -extensions ext -days "$DIAS" 2>/dev/null
      local pw; pw=$("$OSSL" rand -hex 16)
      "$OSSL" pkcs12 -export -in "$t/c.pem" -inkey "$t/k.pem" -name "$etiqueta" -out "$t/i.p12" -passout "pass:$pw" \
        -keypbe PBE-SHA1-3DES -certpbe PBE-SHA1-3DES -macalg sha1
      rm -f "$t/k.pem"
      local apps=()
      [ $SIN_AVISO = 1 ] && apps=(-T "/Applications/Safari.app" -T "/Applications/Google Chrome.app")
      # -x: la llave queda como NO extraíble en el llavero.
      security import "$t/i.p12" -k "$kc" -f pkcs12 -P "$pw" -x ${apps[@]+"${apps[@]}"} >/dev/null )
    mkdir -p "$EST"; cp "$t/c.pem" "$EST/$etiqueta.pem"
    anotar "llavero $(huella1 "$t/c.pem") $etiqueta $kc"   # la ruta del llavero va al final (puede tener espacios)
  fi
  local h; h=$(huella256 "$t/c.pem")
  echo; echo "Certificado de equipo creado ($PROT) para el usuario $(id -un)."
  echo "  Sujeto:  $("$OSSL" x509 -in "$t/c.pem" -noout -subject | sed 's/^subject=//')"
  echo "  Vence:   $("$OSSL" x509 -in "$t/c.pem" -noout -enddate | cut -d= -f2)"
  echo "  Huella SHA-256: $h"
  echo "  Primeros 8: $(echo "$h" | tr -d : | cut -c1-8)"
  [ "$PROT" = software ] && echo "  AVISO: con --software la llave se puede exportar del llavero (comprobado en macOS 27). Anótalo."
  echo "Cierra Safari y Chrome por completo (Cmd+Q) antes de abrir la página de prueba."
}

confianza() {
  [ -n "$SERVIDOR" ] || fallar "Falta --servidor"
  local t="$TMP/confianza"; mkdir -m 700 "$t"
  curl -fsS "http://$SERVIDOR:$PUERTO_HTTP/confianza/certificado.cer" -o "$t/c.cer"
  "$OSSL" x509 -inform der -in "$t/c.cer" -out "$t/c.pem"
  "$OSSL" x509 -in "$t/c.pem" -noout -subject | grep "O *= *$ORG_SERVIDOR" >/dev/null || fallar "No es el certificado del servidor de prueba."
  echo "Certificado PÚBLICO de confianza: $("$OSSL" x509 -in "$t/c.pem" -noout -subject)"
  echo "Huella SHA-256: $(huella256 "$t/c.pem")"
  read -r -p "¿Es la misma huella que muestra la ventana del servidor? (si/no) " r
  [ "$r" = si ] || { echo "Cancelado. No se instaló nada."; exit 1; }
  echo "Se pedirá la contraseña de un administrador de esta Mac:"
  sudo security add-trusted-cert -d -r trustRoot -k /Library/Keychains/System.keychain "$t/c.pem"
  anotar "confianza $(huella1 "$t/c.pem")"
  echo "Confianza instalada en el llavero del sistema."
}

preferencia() {
  [ -n "$URL" ] || fallar "Falta --url (por ejemplo https://192.168.1.50:8443/)"
  local linea sha
  linea=$(grep -E '^(ctk|llavero) ' "$REG" 2>/dev/null | grep -v 'fase0-ajeno-' | tail -1) || true
  [ -n "$linea" ] || fallar "Primero crea el certificado con: $0 crear"
  sha=$(echo "$linea" | awk '{print ($1=="ctk") ? $3 : $2}')
  local kc=(); [ -n "$LLAVERO" ] && kc=("$LLAVERO")
  security set-identity-preference -Z "$sha" -s "$URL" ${kc[@]+"${kc[@]}"}
  anotar "preferencia $URL ${LLAVERO:-}"
  echo "Preferencia de identidad guardada para $URL:"
  security get-identity-preference -s "$URL" -Z ${kc[@]+"${kc[@]}"} 2>&1 | grep -E 'SHA-1|alis' || true
}

json_politica() { printf '{"pattern":"%s","filter":{"SUBJECT":{"O":"%s"}}}' "${1%/}" "$ORG"; }

politica_chrome() {
  [ -n "$URL" ] || fallar "Falta --url (por ejemplo https://192.168.1.50:8443)"
  local j; j=$(json_politica "$URL")
  if defaults read "$CHROME_DOMINIO" AutoSelectCertificateForUrls 2>/dev/null | grep -F "${URL%/}" >/dev/null; then
    echo "Ya existe una entrada para ${URL%/}; no se agrega otra."; return
  fi
  # Se pasa como <string> de plist: si no, defaults intenta leer el JSON como diccionario. Agrega; no borra lo que haya.
  defaults write "$CHROME_DOMINIO" AutoSelectCertificateForUrls -array-add "<string>$j</string>"
  anotar "chrome $j"
  echo "Política escrita (preferencias del usuario, Mac sin administrar). Cierra Chrome (Cmd+Q) y mira chrome://policy"
}

quitar_politica_chrome() {
  local t="$TMP/politica"; mkdir -m 700 "$t"
  defaults export "$CHROME_DOMINIO" "$t/p.plist" 2>/dev/null || { echo "Chrome no tiene preferencias."; return; }
  local n i v cambio=0
  n=$(/usr/libexec/PlistBuddy -c "Print :AutoSelectCertificateForUrls" "$t/p.plist" 2>/dev/null | grep -c '"pattern"' || true)
  for (( i=n-1; i>=0; i-- )); do
    v=$(/usr/libexec/PlistBuddy -c "Print :AutoSelectCertificateForUrls:$i" "$t/p.plist")
    if grep -qxF "chrome $v" "$REG" 2>/dev/null; then
      /usr/libexec/PlistBuddy -c "Delete :AutoSelectCertificateForUrls:$i" "$t/p.plist"; echo "Quito: $v"; cambio=1
    fi
  done
  if [ $cambio = 1 ]; then
    if [ "$(/usr/libexec/PlistBuddy -c "Print :AutoSelectCertificateForUrls" "$t/p.plist" | grep -c '"pattern"' || true)" = 0 ]; then
      /usr/libexec/PlistBuddy -c "Delete :AutoSelectCertificateForUrls" "$t/p.plist"
    fi
    defaults import "$CHROME_DOMINIO" "$t/p.plist"
  fi
  [ -f "$REG" ] && { grep -v '^chrome ' "$REG" > "$REG.n" || true; mv "$REG.n" "$REG"; }
}

limpiar() {
  [ -f "$REG" ] || { echo "Este guion no ha creado nada en este usuario."; return; }
  quitar_politica_chrome
  while read -r tipo a b c; do
    case "$tipo" in
      ctk) echo "Borro del Secure Enclave: $c"; sc_auth delete-ctk-identity -h "$a" || true ;;
      llavero) echo "Borro del llavero: $b"; security delete-identity -Z "$a" "$c" || true ;;
      preferencia) echo "Quito la preferencia de identidad de $a"
                   if [ -n "${b:-}" ]; then security set-identity-preference -n -s "$a" "$b${c:+ $c}" || true
                   else security set-identity-preference -n -s "$a" || true; fi ;;
      confianza) echo "Quito la confianza $a (pide contraseña de administrador)"
                 sudo security delete-certificate -Z "$a" /Library/Keychains/System.keychain || true ;;
    esac
  done < "$REG"
  rm -f "$EST"/fase0-*.pem "$REG"
  rmdir "$EST" 2>/dev/null || true
  echo "Limpieza terminada. Solo se quitó lo que creó este guion."
}

orden="${1:-}"; [ $# -gt 0 ] && shift
leer_opciones "$@"
case "$orden" in
  estado) estado ;;
  crear) crear ;;
  confianza) confianza ;;
  preferencia) preferencia ;;
  politica-chrome) politica_chrome ;;
  quitar-politica-chrome) quitar_politica_chrome ;;
  limpiar) limpiar ;;
  *) sed -n '2,18p' "$0"; exit 2 ;;
esac
