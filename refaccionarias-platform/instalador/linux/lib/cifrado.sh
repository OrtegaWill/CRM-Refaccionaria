#!/usr/bin/env bash
# Cifrado y verificación de los respaldos (SPEC-INS-001 §2.1; NFR-PRO-03). Se carga con "source"; no se ejecuta solo.
# Solo OpenSSL y el shell: ningún paquete adicional. Formato del archivo .respaldo (el mismo en Windows, ver windows/lib/cifrado.ps1):
#   "Salted__" + sal de 8 bytes + AES-256-CBC (llave e IV con PBKDF2-HMAC-SHA256, 1 vuelta: la clave de recuperación es una llave
#   aleatoria de 256 bits, no una contraseña de persona) + etiqueta HMAC-SHA256 de 32 bytes sobre todo lo anterior (cifrar y luego autenticar).
# La clave de recuperación son 64 hexadecimales. Ni ella ni la llave de la etiqueta pasan como argumento de un proceso (ps): van por
# archivos temporales 600 o por la entrada estándar.

# Convierte hexadecimales a bytes por la salida estándar.
hex_a_binario() { printf "$(printf '%s' "$1" | sed 's/../\\x&/g')"; }
# Bytes de la entrada estándar a hexadecimales en una línea.
binario_a_hex() { od -An -vtx1 | tr -d ' \n'; }

# HMAC-SHA256 (RFC 2104) de la entrada estándar con una llave de 32 bytes dada en hexadecimales; imprime el resultado en hexadecimales.
# Se arma con SHA-256 de OpenSSL porque "openssl dgst -hmac" exige la llave como argumento, y un argumento se ve en la lista de procesos.
hmac_sha256() {
  local llave="$1" i b ipad="" opad=""
  [ "${#llave}" -eq 64 ] || return 2
  llave="${llave}$(printf '%064d' 0)"
  for ((i = 0; i < 128; i += 2)); do
    b=$((16#${llave:i:2}))
    ipad+="$(printf '%02x' $((b ^ 0x36)))"; opad+="$(printf '%02x' $((b ^ 0x5c)))"
  done
  local interno
  interno="$( { hex_a_binario "$ipad"; cat; } | openssl dgst -sha256 -binary | binario_a_hex)"
  { hex_a_binario "$opad"; hex_a_binario "$interno"; } | openssl dgst -sha256 -r | cut -d' ' -f1
}

# Llave de la etiqueta, derivada de la clave de recuperación (hexadecimales): HMAC(clave, "plataforma-respaldo-etiqueta-v1").
llave_etiqueta() { printf '%s' 'plataforma-respaldo-etiqueta-v1' | hmac_sha256 "$1"; }

clave_valida() { [[ "$1" =~ ^[0-9a-f]{64}$ ]]; }
# Clave de recuperación nueva (64 hexadecimales).
clave_nueva() { openssl rand -hex 32; }
# La clave como la teclea una persona (mayúsculas, con guiones, espacios o saltos) a su forma normal.
clave_normalizar() { printf '%s' "$1" | tr -d ' \t\r\n-' | tr 'A-F' 'a-f'; }
# La clave en grupos de 8 para mostrarla y copiarla en papel.
clave_para_mostrar() { printf '%s' "$1" | tr 'a-f' 'A-F' | sed 's/.\{8\}/&-/g; s/-$//'; }

# cifrar_archivo ENTRADA SALIDA CLAVE: deja SALIDA cifrada y autenticada.
cifrar_archivo() {
  local pf rc=0; pf="$(mktemp)"; chmod 600 "$pf"; printf '%s' "$3" > "$pf"
  openssl enc -aes-256-cbc -pbkdf2 -iter 1 -md sha256 -salt -pass "file:$pf" -in "$1" -out "$2" || rc=$?
  rm -f "$pf"
  [ "$rc" -eq 0 ] || return "$rc"
  local etiqueta; etiqueta="$(hmac_sha256 "$(llave_etiqueta "$3")" < "$2")" || return 1
  hex_a_binario "$etiqueta" >> "$2"
}

# descifrar_archivo ENTRADA SALIDA CLAVE: falla (y no deja SALIDA) si el archivo está truncado, alterado o la clave no es la suya.
# El mensaje de la causa sale por la salida de error. IT-731 (C-1): ENTRADA se lee UNA sola vez, a una copia en una carpeta 700 de quien corre;
# el tamaño, la etiqueta y el descifrado se hacen sobre esa copia, así que un volumen ajeno no puede cambiarla entre la verificación y el uso.
descifrar_archivo() {
  local entrada="$1" salida="$2" clave="$3" d rc=0
  clave_valida "$clave" || { echo "La clave de recuperación no tiene el formato esperado (64 caracteres hexadecimales)." >&2; return 1; }
  # La copia va junto a SALIDA (carpeta 700 del llamador, que ya se limpia con sus señales), no en /tmp: una señal no deja la clave ni el respaldo en claro allí.
  d="$(mktemp -d "$(dirname "$salida")/.descifrar.XXXXXX")" || { echo "No se pudo crear una carpeta temporal para descifrar." >&2; return 1; }
  chmod 700 "$d"
  cat -- "$entrada" > "$d/copia" 2> /dev/null || { rm -rf "$d"; echo "No se pudo leer el respaldo." >&2; return 1; }
  chmod 600 "$d/copia"
  _descifrar_copia "$d/copia" "$salida" "$clave" "$d" || rc=$?
  rm -rf "$d"
  return "$rc"
}
# Uso interno de descifrar_archivo: COPIA ya es local y estable.
_descifrar_copia() {
  local entrada="$1" salida="$2" clave="$3" d="$4" tam
  tam="$(stat -c %s "$entrada" 2> /dev/null || echo 0)"
  [ "$tam" -ge 64 ] || { echo "El respaldo está incompleto: es demasiado corto." >&2; return 1; }
  # La etiqueta cubre TODO lo anterior (encabezado, sal y texto): se comprueba antes de leer cualquier otra cosa del archivo.
  local guardada calculada
  guardada="$(tail -c 32 "$entrada" | binario_a_hex)"
  calculada="$(head -c -32 "$entrada" | hmac_sha256 "$(llave_etiqueta "$clave")")"
  [ "$guardada" = "$calculada" ] || { echo "El respaldo está alterado o truncado, o la clave de recuperación no es la suya (la etiqueta de autenticación no coincide)." >&2; return 1; }
  [ "$(head -c 8 "$entrada")" = "Salted__" ] || { echo "El archivo no es un respaldo de la plataforma." >&2; return 1; }
  local pf rc=0; pf="$d/clave"; ( umask 077; printf '%s' "$clave" > "$pf" )
  head -c -32 "$entrada" | openssl enc -d -aes-256-cbc -pbkdf2 -iter 1 -md sha256 -pass "file:$pf" -out "$salida" 2> /dev/null || rc=$?
  rm -f "$pf"
  [ "$rc" -eq 0 ] || { rm -f "$salida"; echo "No se pudo descifrar el respaldo." >&2; return 1; }
}

# verificar_contenido CARPETA: el contenido ya extraído está completo: cada archivo coincide con MANIFIESTO.sha256, el volcado de la
# base se descomprime entero y termina con la marca de mysqldump ("Dump completed").
verificar_contenido() {
  local c="$1"
  [ -f "$c/MANIFIESTO.sha256" ] && [ -f "$c/base.sql.gz" ] || { echo "Al respaldo le faltan partes (manifiesto o base de datos)." >&2; return 1; }
  # IT-731 (C-2): solo archivos regulares y carpetas (ni enlaces ni archivos especiales) y nada fuera del manifiesto.
  [ -z "$(find "$c" -mindepth 1 \( -name '*\\*' -o -name $'*\n*' \) -print -quit)" ] || { echo "El respaldo trae archivos con barra invertida o salto de línea en el nombre: no es un respaldo de la plataforma." >&2; return 1; }
  [ -z "$(find "$c" -mindepth 1 ! -type f ! -type d -print -quit)" ] || { echo "El respaldo trae enlaces o archivos especiales: no es un respaldo de la plataforma." >&2; return 1; }
  [ "$(cd "$c" && find . -type f ! -path ./MANIFIESTO.sha256 | LC_ALL=C sort)" = "$(sed 's/^[0-9a-f]*  //' "$c/MANIFIESTO.sha256" | LC_ALL=C sort)" ] \
    || { echo "El respaldo trae archivos que su manifiesto no declara, o le faltan." >&2; return 1; }
  ( cd "$c" && sha256sum --quiet -c MANIFIESTO.sha256 ) > /dev/null 2>&1 || { echo "El contenido del respaldo no coincide con su manifiesto." >&2; return 1; }
  gzip -t "$c/base.sql.gz" 2> /dev/null || { echo "El volcado de la base de datos está dañado." >&2; return 1; }
  gunzip -c "$c/base.sql.gz" | tail -n 3 | grep -q 'Dump completed' || { echo "El volcado de la base de datos está incompleto." >&2; return 1; }
}

# abrir_respaldo ARCHIVO CLAVE CARPETA: descifra, extrae en CARPETA (vacía) y verifica. 0 solo si el respaldo se puede restaurar.
abrir_respaldo() {
  local archivo="$1" clave="$2" carpeta="$3" tgz
  tgz="$(mktemp "$carpeta/.descifrado.XXXXXX")"
  descifrar_archivo "$archivo" "$tgz" "$clave" || { rm -f "$tgz"; return 1; }
  tar -xzf "$tgz" --no-same-owner --no-same-permissions -C "$carpeta" 2> /dev/null || { rm -f "$tgz"; echo "El respaldo descifrado no se pudo abrir (está dañado)." >&2; return 1; }
  rm -f "$tgz"
  verificar_contenido "$carpeta"
}
