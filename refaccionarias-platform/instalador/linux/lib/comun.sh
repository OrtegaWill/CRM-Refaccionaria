#!/usr/bin/env bash
# Funciones comunes de los guiones de Linux (SPEC-INS-001). Se carga con "source"; no se ejecuta solo.

die() { printf 'ERROR: %s\n' "$*" >&2; registrar "ERROR: $*"; exit 1; }
info() { printf '%s\n' "$*"; registrar "$*"; }
registrar() { [ -n "${ARCHIVO_REGISTRO:-}" ] && [ -d "$(dirname "$ARCHIVO_REGISTRO")" ] && printf '%s %s\n' "$(date -u +%FT%TZ)" "$*" >> "$ARCHIVO_REGISTRO" || true; }

# Cadena aleatoria alfanumérica de N caracteres (para contraseñas: sin signos que exijan comillas).
aleatorio() { openssl rand -base64 96 | tr -dc 'A-Za-z0-9' | cut -c1-"$1"; }

# Identificador UUID versión 7 en 32 hexadecimales (orden de tiempo; ADR-004), para BINARY(16).
uuid7() {
  local ms r variante
  ms="$(date +%s%3N)"; r="$(openssl rand -hex 10)"
  variante="$(printf '%x' $(( (0x${r:3:1} & 0x3) | 0x8 )))"
  printf '%012x7%s%s%s\n' "$ms" "${r:0:3}" "$variante" "${r:4:15}"
}

# Literal de texto para SQL: entre comillas simples, con la barra y la comilla duplicadas.
sql_cadena() {
  local v="$1"
  if printf '%s' "$v" | LC_ALL=C grep -q '[[:cntrl:]]'; then die "Un valor tiene caracteres de control: no se acepta."; fi
  v="${v//\\/\\\\}"; v="${v//\'/\'\'}"
  printf "'%s'" "$v"
}

es_ip() { [[ "$1" =~ ^([0-9]{1,3}\.){3}[0-9]{1,3}$ ]] || [[ "$1" == *:* ]]; }

# Huella del contenido de una carpeta de paquete: misma regla que comun/huella.sh.
calcular_huella() {
  ( cd "$1" && find . -type f ! -name HUELLA ! -name MANIFIESTO.sha256 -print0 | LC_ALL=C sort -z | xargs -0 sha256sum | sha256sum | cut -d' ' -f1 )
}

puerto_ocupado() { ss -ltn "sport = :$1" 2>/dev/null | tail -n +2 | grep -q .; }

# Descarga de la lista descargas.txt: imprime "archivo|url|suma" de la clave.
descarga() { grep "^$1|" "$2" | head -1 | cut -d'|' -f2-; }

verificar_suma() {  # archivo suma
  local real; real="$(sha256sum "$1" | cut -d' ' -f1)"
  [ "$real" = "$2" ] || die "La suma SHA-256 de $(basename "$1") no coincide con la esperada; no se usa."
}

# Escribe un archivo solo si cambió su contenido. Devuelve 0 si lo cambió, 1 si ya estaba igual.
escribir_si_cambia() {  # destino modo propietario contenido
  local destino="$1" modo="$2" prop="$3" contenido="$4" tmp
  tmp="$(mktemp "${destino}.XXXXXX")"
  printf '%s\n' "$contenido" > "$tmp"
  if [ -f "$destino" ] && cmp -s "$tmp" "$destino"; then
    rm -f "$tmp"
    chmod "$modo" "$destino"; chown "$prop" "$destino"
    return 1
  fi
  chmod "$modo" "$tmp"; chown "$prop" "$tmp"
  mv -f "$tmp" "$destino"
  return 0
}

# ---- Respaldos (SPEC-INS-001 §2.1): lo que comparten el respaldo previo a una actualización y el respaldo programado.
# volcar_base CNF MYSQLDUMP BASE DESTINO.sql.gz: volcado completo (con rutinas, disparadores y eventos) comprimido; credenciales por archivo CNF.
volcar_base() {
  local rc=0
  ( set -o pipefail; umask 077; "$2" --defaults-extra-file="$1" --single-transaction --routines --triggers --events --no-tablespaces --set-gtid-purged=OFF "$3" | gzip > "$4" ) || rc=$?
  if [ "$rc" -ne 0 ] || [ ! -s "$4" ]; then rm -f "$4"; return 1; fi
}
# cargar_base CNF MYSQL BASE ARCHIVO.sql.gz: recrea la base vacía y carga el volcado.
cargar_base() {
  "$2" --defaults-extra-file="$1" --default-character-set=utf8mb4 -e "DROP DATABASE IF EXISTS \`$3\`; CREATE DATABASE \`$3\` CHARACTER SET utf8mb4 COLLATE utf8mb4_0900_ai_ci;" \
    && gunzip -c "$4" | "$2" --defaults-extra-file="$1" --default-character-set=utf8mb4 "$3"
}
# mismo_volumen RUTA RUTA: 0 si las dos rutas (que deben existir) están en el mismo sistema de archivos.
mismo_volumen() { [ "$(stat -c %d "$1")" = "$(stat -c %d "$2")" ]; }
