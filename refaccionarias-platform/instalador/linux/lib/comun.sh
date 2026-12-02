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

# Los respaldos se nombran plataforma-<servicio>-<sucursal>-AAAAMMDD-HHMMSS.respaldo: la conservación y "el último correcto" se calculan por
# servicio y sucursal, así que dos sucursales (o dos servicios) pueden compartir destino sin tocarse, aunque un código sea prefijo del otro (S1, S10).
MINIMO_RESPALDOS=7   # la conservación deja siempre al menos estos respaldos recientes, pasen o no de los días: protege de un salto del reloj
# Código de sucursal para un nombre de archivo: la parte legible (letras y números; lo demás, un _) más los 8 primeros hexadecimales del SHA-256 del código
# exacto. Así S-1, S.1 y S_1 dan nombres distintos, también con acentos o mayúsculas, e iguales en Linux y Windows.
sucursal_para_archivo() {
  local legible hash
  legible="$(printf '%s' "$1" | tr -cs 'A-Za-z0-9' '_')"
  hash="$(printf '%s' "$1" | sha256sum | cut -c1-8)"
  printf '%s_%s' "$legible" "$hash"
}
# listar_respaldos DESTINO SERVICIO SUCURSAL_ARCHIVO: nombres válidos de ese servicio y sucursal, del más viejo al más reciente.
listar_respaldos() {
  local f
  find "$1" -maxdepth 1 -type f -name "plataforma-$2-$3-*.respaldo" -printf '%f\n' | LC_ALL=C sort | while IFS= read -r f; do
    if [[ "$f" =~ ^plataforma-"$2"-"$3"-[0-9]{8}-[0-9]{6}\.respaldo$ ]]; then printf '%s\n' "$f"; fi
  done
}
# aplicar_conservacion DESTINO SERVICIO SUCURSAL_ARCHIVO DIAS MINIMO: borra los de más de DIAS días (por la fecha del nombre) que no estén entre
# los MINIMO más recientes; imprime cuántos borró. Nunca toca archivos de otro servicio o sucursal ni los que no son respaldos.
aplicar_conservacion() {
  local limite n i f marca borrados=0; local -a todos
  limite="$(date -u -d "-$4 days" +%Y%m%d-%H%M%S)"
  mapfile -t todos < <(listar_respaldos "$1" "$2" "$3")
  n=${#todos[@]}
  for ((i = 0; i < n - $5; i++)); do
    f="${todos[$i]}"; marca="${f%.respaldo}"; marca="${marca: -15}"
    if [[ "$marca" < "$limite" ]]; then rm -f "$1/$f" && borrados=$((borrados + 1)); fi
  done
  printf '%s\n' "$borrados"
}
# version_menor A B: 0 si la versión A es estrictamente menor que B (orden natural de números y letras; "1.0" < "1.0-ci.1").
version_menor() { [ "$1" != "$2" ] && [ "$(printf '%s\n%s\n' "$1" "$2" | LC_ALL=C sort -V | head -1)" = "$1" ]; }

# ---- Bases de datos (SPEC-INS-001 §2.1): una base es "vacía" solo si no tiene NADA, y solo una base vacía recibe una restauración.
# base_vacia CNF MYSQL BASE: 0 si no tiene tablas, vistas, rutinas, eventos ni disparadores; 1 si tiene algo; 2 si no se pudo comprobar.
base_vacia() {
  local n
  n="$("$2" --defaults-extra-file="$1" -N -e "SELECT (SELECT COUNT(*) FROM information_schema.tables WHERE table_schema='$3') + (SELECT COUNT(*) FROM information_schema.routines WHERE routine_schema='$3') + (SELECT COUNT(*) FROM information_schema.events WHERE event_schema='$3') + (SELECT COUNT(*) FROM information_schema.triggers WHERE trigger_schema='$3')" 2> /dev/null)" || return 2
  [[ "$n" =~ ^[0-9]+$ ]] || return 2
  [ "$n" -eq 0 ]
}
# vaciar_base CNF MYSQL BASE: deja la base recién creada y sin nada.
vaciar_base() {
  "$2" --defaults-extra-file="$1" -e "DROP DATABASE IF EXISTS \`$3\`; CREATE DATABASE \`$3\` CHARACTER SET utf8mb4 COLLATE utf8mb4_0900_ai_ci;" > /dev/null 2>&1
}
# cargar_en_base_vacia CNF MYSQL BASE ARCHIVO.sql.gz: comprueba que la base está vacía ANTES de tocarla (1: tiene algo; 2: no se pudo comprobar; en ambos
# casos no se toca) y solo entonces marca BASE_CARGADA=1 (el instalador la vaciará si algo falla después) y carga el volcado.
cargar_en_base_vacia() {
  local rc=0
  base_vacia "$1" "$2" "$3" || rc=$?
  [ "$rc" -eq 0 ] || return "$rc"
  BASE_CARGADA=1
  cargar_base "$1" "$2" "$3" "$4" || return 3
}
# vaciar_si_cargada CNF MYSQL BASE CODIGO_DE_SALIDA: si el instalador cargó la base y terminó con error, la deja vacía (en un MySQL existente la base no se
# va con la carpeta, y una base a medias haría fallar la repetición).
vaciar_si_cargada() {
  if [ "$4" -ne 0 ] && [ "${BASE_CARGADA:-0}" = 1 ]; then vaciar_base "$1" "$2" "$3" || true; fi
}
