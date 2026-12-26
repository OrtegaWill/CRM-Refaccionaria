#!/bin/bash
# Autoriza esta Mac como puesto de trabajo (IT-861; DEC-316, ADR-018; enmienda de SPEC-SYN-001 §6.1).
# La llave nace en el Secure Enclave de esta Mac y NO se puede exportar; el servidor solo guarda la huella del certificado,
# que toma de la conexión TLS. Se corre con la cuenta de siempre de la Mac, SIN sudo; pide la contraseña de administrador
# solo si hay que instalar la confianza en el servidor (--autoridad).
#
#   ./autorizar-equipo.sh --direccion https://sucursal.local:8443            (pide el código sin mostrarlo; o lo lee de la entrada estándar)
#   ./autorizar-equipo.sh --direccion https://sucursal.local:8443 --autoridad autoridad-local.crt --huella AA:BB:...
#   --codigo <8 dígitos> existe pero es INSEGURO: queda en el historial de la terminal y en «ps». Mejor no usarlo.
#   ./autorizar-equipo.sh limpiar --direccion https://sucursal.local:8443
#   Opcional: --nombre <texto> (por omisión, el nombre de la Mac).
#
# Códigos de salida: 0 listo; 1 datos mal escritos; 2 cuenta equivocada (sudo); 3 permiso de administrador cancelado;
# 4 la Mac no confía en el servidor; 5 el servidor rechazó el código; 6 no se pudo crear la identidad; 7 falló la preparación.
# Nunca usa «security import» (en la fase 0 la llave importada con -x SÍ se pudo exportar) ni sc_auth sin «-ne».
set -euo pipefail

ORG=Plataforma-Equipos
PREFIJO=plataforma-equipo
SALIDA_OK=0; SALIDA_PARAMETROS=1; SALIDA_CUENTA=2; SALIDA_PERMISO=3; SALIDA_SIN_CONFIANZA=4
SALIDA_RECHAZO=5; SALIDA_FALLO_AL_CREAR=6; SALIDA_PREPARAR=7
# Valores de «proteccion» que manda la Mac (enmienda §6.1; la migración de syn los agrega en la parte B de IT-861).
# «llavero» no está: sin Secure Enclave no se crea nada (la llave del llavero se pudo exportar en la fase 0).
PROTECCIONES_MAC="enclave"
CARPETA="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
OSSL="${OPENSSL:-/usr/bin/openssl}"
CHROME_DOMINIO="${AUTORIZAR_CHROME_DOMINIO:-com.google.Chrome}"     # la prueba usa un dominio propio
ESTADO_DIR="${AUTORIZAR_ESTADO:-$HOME/Library/Application Support/plataforma-equipo}"
LLAVERO_SISTEMA="${AUTORIZAR_LLAVERO_SISTEMA:-/Library/Keychains/System.keychain}"

aviso() { printf '%s\n' "$*"; }
error() { printf 'ERROR: %s\n' "$*" >&2; }

enmascarar_codigo() {
  local c="$1"
  if [ "${#c}" -lt 3 ]; then printf '********'; return; fi
  printf '%*s' $(( ${#c} - 2 )) '' | tr ' ' '*'; printf '%s' "${c: -2}"
}
normalizar_direccion() { local d="$1"; d="${d#"${d%%[![:space:]]*}"}"; d="${d%"${d##*[![:space:]]}"}"; while [ "${d%/}" != "$d" ]; do d="${d%/}"; done; printf '%s' "$d"; }
# Sin comillas, «<», «>», «&» ni «\»: la dirección se escribe en la política de Chrome (plist/JSON) y se usa en URL.
direccion_valida() { local re='^https://[^/[:space:]"<>&\\]+$'; [[ "$1" =~ $re ]]; }
codigo_valido() { [[ "$1" =~ ^[0-9]{8}$ ]]; }
proteccion_valida() { local p; for p in $PROTECCIONES_MAC; do [ "$1" = "$p" ] && return 0; done; return 1; }

# Etiqueta de las identidades de una dirección: prefijo + 8 hex de la dirección (así «autorizar de nuevo» y «limpiar»
# solo tocan las de esa dirección) + 6 hex al azar.
marca_direccion() { printf '%s' "$1" | shasum -a 256 | cut -c1-8; }
prefijo_etiqueta() { printf '%s-%s-' "$PREFIJO" "$(marca_direccion "$1")"; }

# Huella SHA-256 del certificado en DER: la misma que calcula el servidor (SHA256 de RawData del certificado de la conexión).
huella_sha256() { "$OSSL" x509 -in "$1" -outform der | shasum -a 256 | cut -d' ' -f1 | tr 'a-f' 'A-F'; }
huella_sha1() { "$OSSL" x509 -in "$1" -outform der | shasum -a 1 | cut -d' ' -f1 | tr 'a-f' 'A-F'; }

entrada_politica() { printf '{"pattern":"%s","filter":{"SUBJECT":{"O":"%s"}}}' "$1" "$ORG"; }

escapar_json() { local s="$1"; s="${s//\\/\\\\}"; s="${s//\"/\\\"}"; printf '%s' "$s" | tr -d '\000-\037'; }

# Cuerpo de la activación. La huella no viaja: el servidor la toma del certificado de la conexión.
cuerpo_activacion() {  # $1 código, $2 nombre, $3 protección
  proteccion_valida "$3" || { error "Protección no válida: $3 (se esperaba una de: $PROTECCIONES_MAC)."; return 1; }
  printf '{"codigo":"%s","descripcion":{"nombre":"%s","sistema":"macos"},"proteccion":"%s"}' "$1" "$(escapar_json "$2")" "$3"
}

#region Puntos de sustitución (la prueba los reemplaza por dobles)

cuenta_es_root() { [ "$(id -u)" = 0 ] || [ -n "${SUDO_USER:-}" ]; }
hay_enclave() { [ "$(uname -m)" = arm64 ] || system_profiler SPiBridgeDataType 2>/dev/null | grep 'T2' >/dev/null; }
nombre_equipo() { scutil --get ComputerName 2>/dev/null || hostname -s; }
como_administrador() { sudo "$@"; }

servidor_confiable() { [ "$(osascript -l JavaScript "$CARPETA/lib/conexion.js" confiable "$1" 2>/dev/null)" = CONFIABLE ]; }

# POST de activación con la identidad de esa etiqueta. Imprime el código HTTP (0 si no hubo respuesta).
# Imprime «<código> <motivo>»; el motivo (SIN_IDENTIDAD, SIN_CUERPO o el error de osascript) solo viaja cuando el código es 0.
activar_equipo() {  # $1 dirección, $2 etiqueta, $3 archivo con el cuerpo
  local r e; e="$(mktemp)"
  r="$(osascript -l JavaScript "$CARPETA/lib/conexion.js" activar "$1" "$2" "$3" 2>"$e" || true)"
  case "$r" in
    "ESTADO "*) r="${r#ESTADO }"; printf '%s' "${r%% *}"; [ "${r%% *}" = 0 ] && [ "$r" != 0 ] && printf ' %s' "${r#* }" ;;
    *) printf '0 SIN_RESPUESTA %s' "$(tr '\n' ' ' < "$e" | cut -c1-200)" ;;
  esac
  rm -f "$e"
}

# sc_auth: la llave se crea con -k p-256-ne (no exportable, en el Secure Enclave) y sin biometría (-t none).
se_crear() { sc_auth create-ctk-identity -l "$1" -k p-256-ne -t none -N "$2" -O "$ORG" >/dev/null; }
se_listar() { sc_auth list-ctk-identities 2>/dev/null || true; }   # columnas: tipo hash protección etiqueta ...
se_solicitud() { sc_auth create-ctk-csr -h "$1" -f "$2" -N "$3" -O "$ORG" >/dev/null; }
se_importar_certificado() { sc_auth import-ctk-certificate -f "$1" >/dev/null; }
se_borrar() { sc_auth delete-ctk-identity -h "$1" >/dev/null 2>&1 || true; }

poner_preferencia() { security set-identity-preference -Z "$1" -s "$2/" >/dev/null; }
quitar_preferencia() { security set-identity-preference -n -s "$1/" >/dev/null 2>&1 || true; }

pedir_cierre_navegadores() {
  if pgrep -x Safari >/dev/null 2>&1 || pgrep -x 'Google Chrome' >/dev/null 2>&1; then
    aviso 'Cierre Safari y Chrome por completo (Cmd+Q; no se cierran solos) y abra la dirección de nuevo.'
  fi
}
abrir_direccion() { open "$1/" >/dev/null 2>&1 || true; }

#endregion

hash_de_etiqueta() { se_listar | awk -v e="$1" '$4 == e { print $2; exit }'; }
etiquetas_de_direccion() { se_listar | awk -v p="$(prefijo_etiqueta "$1")" 'index($4, p) == 1 { print $4 }'; }

# Firma un certificado al año 9999 para la llave del Secure Enclave. sc_auth lo crea a un año; se sustituye sobre la
# MISMA llave con un emisor temporal (O=Plataforma-Equipos) cuya llave se borra en cuanto firma (así se probó en M1).
firmar_9999() {  # $1 solicitud, $2 salida
  local t="$1.emisor" dias
  dias=$(( ( $(date -j -u -f %Y-%m-%d 9999-12-31 +%s) - $(date +%s) ) / 86400 ))
  ( umask 077; mkdir "$t"
    printf '[req]\ndistinguished_name=dn\nprompt=no\n[dn]\nCN=Emisor temporal\nO=%s\n[ext]\nbasicConstraints=critical,CA:FALSE\nkeyUsage=critical,digitalSignature\nextendedKeyUsage=clientAuth\n' "$ORG" > "$t/r.cnf"
    "$OSSL" genpkey -algorithm EC -pkeyopt ec_paramgen_curve:P-256 -out "$t/e.key" 2>/dev/null
    "$OSSL" req -new -x509 -key "$t/e.key" -out "$t/e.pem" -config "$t/r.cnf" -days 1 2>/dev/null
    "$OSSL" x509 -req -in "$1" -CA "$t/e.pem" -CAkey "$t/e.key" -set_serial "0x$("$OSSL" rand -hex 15)" \
      -days "$dias" -extfile "$t/r.cnf" -extensions ext -out "$2" 2>/dev/null )
  local rc=$?
  rm -rf "$t"
  return $rc
}

# Crea la identidad. Deja en las variables IDENT_ETIQUETA, IDENT_HASH, IDENT_PEM y IDENT_PROTECCION.
crear_identidad() {  # $1 dirección, $2 nombre, $3 carpeta temporal
  if ! hay_enclave; then
    # Sin Secure Enclave se caería al llavero, pero en la fase 0 la llave del llavero SÍ se pudo exportar y no hay otra
    # forma probada de dejarla no exportable: no se crea nada (DEC-276: ninguna llave sale de su equipo).
    error 'Esta Mac no tiene Secure Enclave. La protección «llavero» no está disponible porque la llave quedaría exportable; no se creó nada. Avise al soporte.'
    return 1
  fi
  IDENT_PROTECCION=enclave
  IDENT_ETIQUETA="$(prefijo_etiqueta "$1")$("$OSSL" rand -hex 3)"
  local cn; cn="$(printf '%s' "$2" | tr ',=+"\\<>#;/' '-')"
  se_crear "$IDENT_ETIQUETA" "$cn" || return 1
  IDENT_HASH="$(hash_de_etiqueta "$IDENT_ETIQUETA")"
  [ -n "$IDENT_HASH" ] || return 1
  if ! { se_solicitud "$IDENT_HASH" "$3/s.csr" "$cn" && firmar_9999 "$3/s.csr" "$3/c.pem" && se_importar_certificado "$3/c.pem"; }; then
    se_borrar "$IDENT_HASH"; return 1
  fi
  IDENT_PEM="$3/c.pem"
}

# INT/TERM durante la autorización: se borra la identidad aún no activada y la carpeta temporal (con «cuerpo.json»).
IDENT_HASH=""; IDENT_ACTIVA=0; TEMPORAL_ACTUAL=""
al_interrumpir() {
  trap '' INT TERM
  error 'Interrumpido: se limpia lo creado.'
  if [ -n "$IDENT_HASH" ] && [ "$IDENT_ACTIVA" != 1 ]; then se_borrar "$IDENT_HASH"; fi
  [ -n "$TEMPORAL_ACTUAL" ] && rm -rf "$TEMPORAL_ACTUAL"
  exit "$1"
}

# Revisa el archivo de la autoridad como confiar-pc.sh: un solo certificado PEM, sin llave, que sea autoridad y con la huella dada.
revisar_autoridad() {  # $1 archivo, $2 huella esperada, $3 salida PEM
  local dado="$1" esperada real n
  [ -f "$dado" ] || { error "No existe el archivo de la autoridad: $dado"; return 1; }
  if grep -aq 'PRIVATE KEY' "$dado"; then error 'El archivo de la autoridad contiene una llave privada. Copie solo el certificado público.'; return 1; fi
  n="$({ grep -ao -- '-----BEGIN [A-Z0-9 ]*CERTIFICATE-----' "$dado" || true; } | wc -l | tr -d ' ')"
  [ "$n" = 1 ] || { error "El archivo de la autoridad debe traer un solo certificado PEM (trae $n)."; return 1; }
  "$OSSL" x509 -in "$dado" -out "$3" 2>/dev/null || { error 'El archivo de la autoridad no es un certificado PEM válido.'; return 1; }
  "$OSSL" x509 -in "$3" -noout -text | grep 'CA:TRUE' >/dev/null || { error 'El certificado no es una autoridad; no se instala.'; return 1; }
  esperada="$(printf '%s' "${2#SHA256:}" | tr -d ' :' | tr 'a-f' 'A-F')"; real="$(huella_sha256 "$3")"
  [ "$esperada" = "$real" ] || { error 'La huella de la autoridad no coincide con la esperada; no se instala.'; return 1; }
}

# Idempotente: la misma línea no se duplica (con la misma autoridad dos veces, «limpiar» la quitaba dos veces y fallaba).
anotar() {
  mkdir -p "$ESTADO_DIR"; chmod 700 "$ESTADO_DIR"
  if [ -f "$ESTADO_DIR/registro.txt" ] && grep -xF -- "$*" "$ESTADO_DIR/registro.txt" >/dev/null; then return 0; fi
  printf '%s\n' "$*" >> "$ESTADO_DIR/registro.txt"
}
desanotar() {
  [ -f "$ESTADO_DIR/registro.txt" ] || return 0
  grep -vxF -- "$*" "$ESTADO_DIR/registro.txt" > "$ESTADO_DIR/registro.tmp" || true
  mv "$ESTADO_DIR/registro.tmp" "$ESTADO_DIR/registro.txt"
  [ -s "$ESTADO_DIR/registro.txt" ] || rm -f "$ESTADO_DIR/registro.txt"
}

# Política de Chrome: agrega la entrada si no está; no toca las demás.
poner_politica() {
  local j; j="$(entrada_politica "$1")"
  if leer_politica | grep -xF "$j" >/dev/null; then return 0; fi
  defaults write "$CHROME_DOMINIO" AutoSelectCertificateForUrls -array-add "<string>$j</string>"
}
leer_politica() {  # una entrada por línea
  local t; t="$(mktemp -d)"
  if defaults export "$CHROME_DOMINIO" "$t/p.plist" 2>/dev/null; then
    local i=0 v
    while v="$(/usr/libexec/PlistBuddy -c "Print :AutoSelectCertificateForUrls:$i" "$t/p.plist" 2>/dev/null)"; do printf '%s\n' "$v"; i=$((i + 1)); done
  fi
  rm -rf "$t"
}
# Quita solo la entrada de esta dirección y vuelve a escribir las demás; comprueba que se fue (en M9 quedó puesta).
quitar_politica() {
  local j restantes v; j="$(entrada_politica "$1")"
  leer_politica | grep -xF "$j" >/dev/null || return 0
  restantes="$(leer_politica | grep -vxF "$j" || true)"
  defaults delete "$CHROME_DOMINIO" AutoSelectCertificateForUrls 2>/dev/null || true
  while IFS= read -r v; do
    [ -n "$v" ] && defaults write "$CHROME_DOMINIO" AutoSelectCertificateForUrls -array-add "<string>$v</string>"
  done <<< "$restantes"
  if leer_politica | grep -xF "$j" >/dev/null; then error 'No se pudo quitar la política de Chrome.'; return 1; fi
}

instalar_confianza() {  # $1 PEM revisado
  local sha1 antes=0; sha1="$(huella_sha1 "$1")"
  [ -f "$ESTADO_DIR/registro.txt" ] && grep -xF "confianza $sha1" "$ESTADO_DIR/registro.txt" >/dev/null && antes=1
  # Primero se anota (y se guarda el certificado público para quitarla); si luego falla la confianza, se revierte.
  { mkdir -p "$ESTADO_DIR" && chmod 700 "$ESTADO_DIR" && cp "$1" "$ESTADO_DIR/confianza-$sha1.pem" && anotar "confianza $sha1"; } \
    || { error 'No se pudo guardar el registro de la confianza; no se instaló nada.'; return 2; }
  aviso 'Se pedirá la contraseña de un administrador de esta Mac para instalar la confianza en el servidor:'
  if ! como_administrador security add-trusted-cert -d -r trustRoot -k "$LLAVERO_SISTEMA" "$1"; then
    if [ "$antes" = 0 ]; then desanotar "confianza $sha1"; rm -f "$ESTADO_DIR/confianza-$sha1.pem"; fi
    return 1
  fi
}
# ¿Sigue el certificado en el llavero del sistema? (punto de sustitución de la prueba)
confianza_presente() { security find-certificate -a -Z "$LLAVERO_SISTEMA" 2>/dev/null | grep -i "SHA-1 hash: $1" >/dev/null; }

# Borra identidades de la dirección salvo la etiqueta dada (vacía = todas).
borrar_identidades() {  # $1 dirección, $2 etiqueta a conservar
  local e h
  for e in $(etiquetas_de_direccion "$1"); do
    [ "$e" = "${2:-}" ] && continue
    h="$(hash_de_etiqueta "$e")"; [ -n "$h" ] && se_borrar "$h"
  done
}

limpiar() {  # $1 dirección
  local direccion="$1" sha1 linea
  borrar_identidades "$direccion" ""
  quitar_preferencia "$direccion"
  quitar_politica "$direccion" || return 1
  if [ -f "$ESTADO_DIR/registro.txt" ]; then
    while IFS= read -r linea; do
      case "$linea" in
        "confianza "*) sha1="${linea#confianza }"
          if confianza_presente "$sha1"; then
            aviso 'Se pedirá la contraseña de un administrador para quitar la confianza que instaló este guion:'
            # Si la configuración de confianza ya no existe, remove-trusted-cert falla: no es un error, se sigue con el certificado.
            como_administrador security remove-trusted-cert -d "$ESTADO_DIR/confianza-$sha1.pem" || aviso 'AVISO: la configuración de confianza ya no estaba; se quita el certificado.'
            como_administrador security delete-certificate -Z "$sha1" "$LLAVERO_SISTEMA" || { error "No se pudo quitar la confianza."; return 1; }
          else
            aviso "La confianza $sha1 ya no estaba en el llavero; se limpia el registro."
          fi
          rm -f "$ESTADO_DIR/confianza-$sha1.pem" ;;
      esac
    done < "$ESTADO_DIR/registro.txt"
    rm -f "$ESTADO_DIR/registro.txt"
  fi
  aviso "Limpieza terminada para $direccion. Revoque también el equipo en Administración."
}

# Lee el código de un uso sin mostrarlo (terminal) o de la entrada estándar (tubería); nunca viaja en un argumento.
leer_codigo() {
  local c=""
  if [ -t 0 ]; then
    printf 'Código de un solo uso (8 dígitos, no se muestra): ' >&2
    IFS= read -rs c || true; printf '\n' >&2
  else
    IFS= read -r c || true
  fi
  printf '%s' "$c" | tr -d '[:space:]'
}

autorizar() {  # $1 dirección, $2 código, $3 autoridad, $4 huella, $5 nombre
  local direccion codigo="$2" autoridad="$3" huella="$4" nombre="$5"
  direccion="$(normalizar_direccion "$1")"
  direccion_valida "$direccion" || { error 'La dirección debe ser https://<servidor>:<puerto>.'; return $SALIDA_PARAMETROS; }
  codigo_valido "$codigo" || { error 'El código son 8 dígitos.'; return $SALIDA_PARAMETROS; }
  aviso "Código recibido: $(enmascarar_codigo "$codigo")"

  # 1. Cuenta: la de siempre, sin sudo. Antes de usar el código.
  if cuenta_es_root; then error 'Use la cuenta de siempre de esta Mac, sin sudo.'; return $SALIDA_CUENTA; fi

  local t; t="$(mktemp -d)"; chmod 700 "$t"
  IDENT_HASH=""; IDENT_ACTIVA=0; TEMPORAL_ACTUAL="$t"
  # shellcheck disable=SC2064
  trap "rm -rf '$t'; trap - RETURN INT TERM" RETURN
  trap 'al_interrumpir 130' INT
  trap 'al_interrumpir 143' TERM

  # 2. Confianza en el servidor, solo si se dio la autoridad (con su huella).
  if [ -n "$autoridad" ]; then
    [ -n "$huella" ] || { error 'Con --autoridad hay que dar también --huella (la muestra el instalador del servidor).'; return $SALIDA_PARAMETROS; }
    revisar_autoridad "$autoridad" "$huella" "$t/autoridad.pem" || return $SALIDA_PREPARAR
    local rc=0; instalar_confianza "$t/autoridad.pem" || rc=$?
    [ "$rc" != 2 ] || return $SALIDA_PREPARAR
    [ "$rc" = 0 ] || { aviso 'Se canceló el permiso de administrador. No se cambió nada y el código sigue vigente.'; return $SALIDA_PERMISO; }
  fi

  # 3. ¿Confía esta Mac en el servidor?
  if ! servidor_confiable "$direccion"; then
    error 'Esta Mac no confía en el servidor. Dé la autoridad con --autoridad y --huella. El código no se usó.'
    return $SALIDA_SIN_CONFIANZA
  fi

  # 4. Identidad nueva en el Secure Enclave.
  [ -n "$nombre" ] || nombre="$(nombre_equipo)"
  if ! crear_identidad "$direccion" "$nombre" "$t"; then
    error 'No se pudo crear la identidad de esta Mac. El código no se usó.'
    return $SALIDA_FALLO_AL_CREAR
  fi
  aviso "Huella del equipo (SHA-256): $(huella_sha256 "$IDENT_PEM" | cut -c1-8)…"

  # 5. Activar. El cuerpo lleva el código: va a un archivo propio (600) que se borra al terminar; no se imprime.
  ( umask 077; cuerpo_activacion "$codigo" "$nombre" "$IDENT_PROTECCION" > "$t/cuerpo.json" ) || { se_borrar "$IDENT_HASH"; IDENT_HASH=""; return $SALIDA_FALLO_AL_CREAR; }
  local estado; estado="$(activar_equipo "$direccion" "$IDENT_ETIQUETA" "$t/cuerpo.json")"
  rm -f "$t/cuerpo.json"
  local motivo="${estado#* }"; [ "$motivo" = "$estado" ] && motivo=""; estado="${estado%% *}"
  if [ "$estado" != 201 ]; then
    se_borrar "$IDENT_HASH"; IDENT_HASH=""
    case "$estado" in
      0) case "$motivo" in
           SIN_IDENTIDAD*|SIN_CUERPO*) error "Falla local, no del servidor ($motivo): no se encontró la identidad o el cuerpo. El código no se gastó; vuelva a correr el guion. Si se repite, avise al soporte." ;;
           *) error "No hubo respuesta del servidor${motivo:+ ($motivo)}. Revise la red y la dirección; el código puede seguir vigente." ;;
         esac ;;
      400) error 'El servidor respondió 400: o el código no es válido, o el servidor aún no acepta este tipo de protección (enclave; llega con la parte B de IT-861). No pida otro código todavía: confirme con el administrador que el servidor está actualizado. Si lo está, entonces pida otro código.' ;;
      *) error "El servidor no aceptó el código (respuesta $estado). Pida otro código al administrador." ;;
    esac
    return $SALIDA_RECHAZO
  fi
  IDENT_ACTIVA=1

  # 6. Autorizar de nuevo: fuera las identidades anteriores de esta dirección, nunca la recién creada.
  borrar_identidades "$direccion" "$IDENT_ETIQUETA"

  # 7. Que Safari y Chrome elijan solos el certificado: preferencia de identidad (M4) y política de Chrome (M3).
  poner_preferencia "$(huella_sha1 "$IDENT_PEM")" "$direccion" || aviso 'AVISO: no se pudo guardar la preferencia de identidad; Safari preguntará qué certificado usar.'
  poner_politica "$direccion" || aviso 'AVISO: no se pudo escribir la política de Chrome; Chrome preguntará qué certificado usar.'
  aviso "Equipo autorizado (protección: $IDENT_PROTECCION)."

  # 8. Navegadores.
  pedir_cierre_navegadores
  abrir_direccion "$direccion"
  return $SALIDA_OK
}

principal() {
  local orden=autorizar direccion="" codigo="" autoridad="" huella="" nombre="" codigo_en_argumento=0
  if [ "${1:-}" = limpiar ]; then orden=limpiar; shift; fi
  while [ $# -gt 0 ]; do
    case "$1" in
      --direccion|--codigo|--autoridad|--huella|--nombre)
        [ $# -ge 2 ] || { error "Falta el valor de $1."; return $SALIDA_PARAMETROS; }
        case "$1" in --direccion) direccion="$2" ;; --codigo) codigo="$2"; codigo_en_argumento=1 ;; --autoridad) autoridad="$2" ;; --huella) huella="$2" ;; --nombre) nombre="$2" ;; esac
        shift 2 ;;
      -h|--help) sed -n '2,15p' "${BASH_SOURCE[0]}"; return $SALIDA_OK ;;
      *) error "Opción desconocida: $1"; return $SALIDA_PARAMETROS ;;
    esac
  done
  if [ "$orden" = limpiar ]; then
    direccion="$(normalizar_direccion "$direccion")"
    direccion_valida "$direccion" || { error 'La dirección debe ser https://<servidor>:<puerto>.'; return $SALIDA_PARAMETROS; }
    if cuenta_es_root; then error 'Use la cuenta de siempre de esta Mac, sin sudo.'; return $SALIDA_CUENTA; fi
    limpiar "$direccion" || return $SALIDA_PREPARAR
    return $SALIDA_OK
  fi
  if [ "$codigo_en_argumento" = 1 ]; then
    error 'AVISO: --codigo deja el código en el historial de la terminal y en la lista de procesos (ps); es inseguro. Omita --codigo y el guion lo pide sin mostrarlo.'
  else
    # Se valida la dirección antes de pedir el código para no pedirlo en vano.
    direccion_valida "$(normalizar_direccion "$direccion")" || { error 'La dirección debe ser https://<servidor>:<puerto>.'; return $SALIDA_PARAMETROS; }
    codigo="$(leer_codigo)"
  fi
  autorizar "$direccion" "$codigo" "$autoridad" "$huella" "$nombre"
}

# Cargado con «source» (la prueba) solo define las funciones.
if [ "${BASH_SOURCE[0]}" = "$0" ]; then
  set +e; principal "$@"; exit $?
fi
