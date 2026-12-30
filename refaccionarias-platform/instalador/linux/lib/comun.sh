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

# IT-1269: MySQL pide libaio.so.1 y, desde Ubuntu 24.04, el paquete libaio1t64 solo trae libaio.so.1t64. Crea ese enlace si falta; nunca cambia
# un libaio.so.1 que ya exista (ni un enlace colgando). Siempre devuelve 0: si no se pudo, la revisión con ldd de instalar_mysql_local lo dice.
enlazar_libaio() {  # [carpeta de bibliotecas]
  local d="${1:-/usr/lib/x86_64-linux-gnu}"
  [ -e "$d/libaio.so.1t64" ] || return 0
  if [ -e "$d/libaio.so.1" ] || [ -L "$d/libaio.so.1" ]; then return 0; fi
  if ln -s libaio.so.1t64 "$d/libaio.so.1" 2> /dev/null; then info "Se creó el enlace $d/libaio.so.1 -> libaio.so.1t64, que MySQL necesita."
  else info "No se pudo crear el enlace $d/libaio.so.1 -> libaio.so.1t64."; fi
  return 0
}

# IT-1278: bibliotecas que el sistema no tiene para los programas de MySQL que el instalador ejecuta (el servidor y el cliente: sin las del cliente
# falla «No se pudo proteger la cuenta administradora» en vez de decir qué falta). Imprime los nombres que ldd da como «not found», sin repetir y
# en orden, separados por un espacio; no imprime nada si no falta ninguna. Siempre devuelve 0; no instala nada.
bibliotecas_faltantes() {  # carpeta de MySQL (la que tiene bin/)
  local d="$1" p
  for p in mysqld mysql mysqldump; do
    [ -f "$d/bin/$p" ] || continue
    ldd "$d/bin/$p" 2> /dev/null | awk '/not found/ {print $1}'
  done | LC_ALL=C sort -u | tr '\n' ' ' | sed 's/ *$//'
  return 0
}

# Huella del contenido de una carpeta de paquete: misma regla que comun/huella.sh.
calcular_huella() {
  ( cd "$1" && find . -type f ! -name HUELLA ! -name MANIFIESTO.sha256 -print0 | LC_ALL=C sort -z | xargs -0 sha256sum | sha256sum | cut -d' ' -f1 )
}

# IT-759: el outbound-proxy de algunos runners de GitHub escucha en 127.0.0.2:443; no es de nadie de aquí. Solo ese caso (127.0.0.2 y,
# si ss muestra el proceso, que sea outbound-proxy) se descuenta; cualquier otro listener, en cualquier otra IP, sigue ocupando el puerto.
puerto_ocupado() { ss -ltnpH "sport = :$1" 2>/dev/null | awk '$4 == "127.0.0.2:'"$1"'" && ($0 ~ /outbound-proxy/ || $0 !~ /users:/) {next} {print}' | grep -q .; }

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

# ---- Clave pública de versiones del central (IT-516, DEC-261; SPEC-SYN-002 §8.5). La sucursal solo activa versiones firmadas con su pareja privada.
# leer_clave_publica ARCHIVO: imprime la clave en base64 (SubjectPublicKeyInfo, una línea) de un PEM «PUBLIC KEY» o de ese mismo base64.
# 1 si no es una pública ECDSA P-256; 2 si el archivo trae una llave privada (nunca debe llegar a una sucursal).
leer_clave_publica() {
  local texto b64 hex
  [ -f "$1" ] && [ "$(wc -c < "$1")" -le 4096 ] || return 1
  texto="$(tr -d '\r\000' < "$1")"
  [[ "$texto" != *'PRIVATE KEY'* ]] || return 2
  if [[ "$texto" == *'-----BEGIN PUBLIC KEY-----'*'-----END PUBLIC KEY-----'* ]]; then
    texto="${texto#*-----BEGIN PUBLIC KEY-----}"; texto="${texto%%-----END PUBLIC KEY-----*}"
  fi
  b64="$(printf '%s' "$texto" | tr -d '[:space:]')"
  [[ "$b64" =~ ^[A-Za-z0-9+/]+={0,2}$ ]] || return 1
  # P-256 sin comprimir: 91 bytes con este encabezado fijo; openssl comprueba además que el punto esté en la curva.
  hex="$(printf '%s' "$b64" | base64 -d 2> /dev/null | od -An -v -tx1 | tr -d ' \n')" || return 1
  [ ${#hex} -eq 182 ] && [[ "$hex" == 3059301306072a8648ce3d020106082a8648ce3d03010703420004* ]] || return 1
  printf '%s' "$b64" | base64 -d | openssl pkey -pubin -inform DER -noout > /dev/null 2>&1 || return 1
  printf '%s' "$b64"
}
# huella_clave_publica BASE64: SHA-256 de la clave, para compararla con la del central.
huella_clave_publica() { printf '%s' "$1" | base64 -d | sha256sum | cut -d' ' -f1; }

# ---- Respaldos (SPEC-INS-001 §2.1): lo que comparten el respaldo previo a una actualización y el respaldo programado.
# volcar_base CNF MYSQLDUMP BASE DESTINO.sql.gz: volcado completo (con rutinas, disparadores y eventos) comprimido; credenciales por archivo CNF.
# H1 (IT-300): se escribe en DESTINO.parcial y solo un volcado completo y bajado al disco toma el nombre final; un corte nunca deja un respaldo truncado.
volcar_base() {
  local rc=0 parcial="$4.parcial"
  ( set -o pipefail; umask 077; "$2" --defaults-extra-file="$1" --single-transaction --routines --triggers --events --no-tablespaces --set-gtid-purged=OFF "$3" | gzip > "$parcial" ) || rc=$?
  if [ "$rc" -ne 0 ] || [ ! -s "$parcial" ] || ! sync "$parcial" 2> /dev/null || ! mv -f "$parcial" "$4"; then rm -f "$parcial"; return 1; fi
  sync "$(dirname "$4")" 2> /dev/null || true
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
# Límite residual aceptado (IT-1304): entre la segunda lectura de migrar_primera_instalacion y este DROP DATABASE queda una ventana de milisegundos; un DROP no
# cabe en una transacción ni se puede condicionar en MySQL. Se reduce al mínimo (las dos lecturas van juntas, justo antes) pero no se elimina.
vaciar_base() {
  "$2" --defaults-extra-file="$1" -e "DROP DATABASE IF EXISTS \`$3\`; CREATE DATABASE \`$3\` CHARACTER SET utf8mb4 COLLATE utf8mb4_0900_ai_ci;" > /dev/null 2>&1
}
# ---- Instalación inicial incompleta (IT-1279). Una migración inicial puede fallar a medias (p. ej. el tiempo de un disco lento): el DDL de MySQL no se
# deshace y el reintento chocaría con «Table … already exists». El instalador deja una MARCA (un archivo con «anfitrión:puerto:base») cuando va a migrar una
# base que estaba VACÍA y la quita solo cuando todas las migraciones terminaron. REGLA: ante la duda, NO se borra. La base se recrea solo si lo que tiene lo
# creó ESTA misma corrida (marca puesta aquí, base vacía al empezar); una marca de una corrida anterior solo sirve si la base sigue vacía, y si no, se aborta.
marca_incompleta_hay() {  # ARCHIVO IDENTIDAD: 0 si la marca existe y es de ese anfitrión, puerto y base
  [ -f "$1" ] && [ "$(cat "$1" 2> /dev/null)" = "$2" ]
}
marca_incompleta_poner() { ( umask 077; printf '%s' "$2" > "$1" ); }  # ARCHIVO IDENTIDAD
marca_incompleta_quitar() { rm -f "$1"; }
# migrar_primera_instalacion MARCA IDENTIDAD CNF MYSQL BASE COMANDO [ARGUMENTOS…]: corre el comando de migrar y devuelve su código (2: no se pudo comprobar la
# base; 3: no se pudo recrear; 4: la marca es de una corrida anterior y la base ya no está vacía: no se borra nada).
#  · base vacía → pone la marca; termina bien → la quita; falla y la marca se puso en ESTA corrida → recrea la base vacía (la marca sigue para el reintento);
#  · marca de una corrida anterior (IDENTIDAD igual): si la base está vacía sigue; si tiene algo (una carga a mano, una corrida cortada) → ABORTA sin borrar;
#  · base con datos, marca de otro anfitrión/puerto/base, o cargada de un respaldo (BASE_CARGADA=1) → no marca y no borra jamás.
migrar_primera_instalacion() {
  local marca="$1" ident="$2" cnf="$3" my="$4" base="$5" rc=0 propia=0
  shift 5
  if [ "${BASE_CARGADA:-0}" = 1 ]; then
    marca_incompleta_quitar "$marca"
  else
    base_vacia "$cnf" "$my" "$base" || rc=$?
    case "$rc" in
      0) marca_incompleta_poner "$marca" "$ident"; propia=1 ;;
      1) if marca_incompleta_hay "$marca" "$ident"; then
           info "ERROR: la base '$base' quedó de una instalación inicial anterior que no terminó, pero ya tiene tablas (una corrida cortada o datos cargados a mano). No se borró nada. Si no tiene nada que conservar, bórrela (DROP DATABASE) y repita el instalador."
           return 4
         fi ;;
      *) info "No se pudo comprobar si la base '$base' está vacía; no se migró nada."; return 2 ;;
    esac
  fi
  rc=0
  "$@" || rc=$?
  if [ "$rc" -eq 0 ]; then marca_incompleta_quitar "$marca"; return 0; fi
  if [ "$propia" = 1 ]; then
    # IT-1304: entre la falla y el DROP otro proceso pudo llenar la base. Se vuelve a comprobar justo antes de borrar; ante la duda NO se borra.
    local antes despues motivo=""
    if ! antes="$(base_instantanea "$cnf" "$my" "$base")"; then motivo="no se pudo leer lo que hay en la base"
    elif ! datos_solo_de_migraciones "$antes"; then motivo="tiene filas que no son de las migraciones (datos cargados por otro medio)"
    else
      base_antes_de_borrar
      if ! despues="$(base_instantanea "$cnf" "$my" "$base")"; then motivo="no se pudo volver a leer la base antes de borrarla"
      elif [ "$antes" != "$despues" ]; then motivo="cambió entre la falla y el borrado (alguien la está usando)"
      fi
    fi
    if [ -n "$motivo" ]; then
      info "ERROR: la instalación inicial falló, pero NO se recreó la base '$base': $motivo. No se borró nada. Si no tiene nada que conservar, bórrela (DROP DATABASE) y repita el instalador."
      return 4
    fi
    vaciar_base "$cnf" "$my" "$base" && info "La instalación inicial quedó incompleta: la base '$base' se recreó vacía; al repetir el instalador empieza limpia." \
      || { info "No se pudo recrear la base '$base' tras el fallo; bórrela y repita."; return 3; }
  fi
  return "$rc"
}
# texto_migracion_fallida CODIGO: el texto con el que el instalador termina cuando migrar_primera_instalacion devolvió CODIGO (IT-1304: no decir «se recreó
# vacía» cuando no se borró nada). 4 = no se borró; 3 = no se pudo recrear; 2 = no se pudo comprobar; otro = la migración falló y la base se recreó vacía.
texto_migracion_fallida() {
  case "$1" in
    4) printf '%s' "Las migraciones fallaron (o la base ya tenía algo) y NO se borró nada: la base conserva lo que tenía. Lea el mensaje de arriba, conserve o bórrela a mano (DROP DATABASE) y repita el instalador.";;
    3) printf '%s' "Las migraciones fallaron y no se pudo recrear la base vacía: bórrela a mano (DROP DATABASE) y repita el instalador.";;
    2) printf '%s' "No se pudo comprobar la base: no se migró nada ni se borró nada. Corrija el acceso a MySQL y repita el instalador.";;
    *) printf '%s' "Las migraciones fallaron. La base era nueva y se recreó vacía: corrija la causa (si fue lentitud del disco, ver el mensaje de arriba) y repita el instalador.";;
  esac
}
# base_antes_de_borrar: punto de enganche que no hace nada; las pruebas lo redefinen para simular una carga ajena entre la falla y el borrado (IT-1304).
base_antes_de_borrar() { :; }
# base_instantanea CNF MYSQL BASE: imprime «objetos N» (rutinas, eventos, disparadores y vistas) y una línea «tabla filas» por tabla (conteo exacto, en orden).
# Falla (1) si algo no se pudo leer: quien la use no debe borrar.
base_instantanea() {
  local cnf="$1" my="$2" base="$3" objetos tablas t n out
  objetos="$("$my" --defaults-extra-file="$cnf" -N -e "SELECT (SELECT COUNT(*) FROM information_schema.routines WHERE routine_schema='$base') + (SELECT COUNT(*) FROM information_schema.events WHERE event_schema='$base') + (SELECT COUNT(*) FROM information_schema.triggers WHERE trigger_schema='$base') + (SELECT COUNT(*) FROM information_schema.views WHERE table_schema='$base')" 2> /dev/null)" || return 1
  [[ "$objetos" =~ ^[0-9]+$ ]] || return 1
  tablas="$("$my" --defaults-extra-file="$cnf" -N -e "SELECT table_name FROM information_schema.tables WHERE table_schema='$base' AND table_type='BASE TABLE' ORDER BY table_name" 2> /dev/null)" || return 1
  out="objetos $objetos"$'\n'
  while IFS= read -r t; do
    [ -n "$t" ] || continue
    n="$("$my" --defaults-extra-file="$cnf" -N -e "SELECT COUNT(*) FROM \`$base\`.\`${t//\`/\`\`}\`" 2> /dev/null)" || return 1
    [[ "$n" =~ ^[0-9]+$ ]] || return 1
    out+="$t $n"$'\n'
  done <<< "$tablas"
  printf '%s' "$out"
}
# datos_solo_de_migraciones INSTANTANEA: 0 si toda tabla con filas es una tabla de control («<módulo>_migracion») o es de un módulo que ya tiene filas en su
# tabla de control (las migraciones siembran permisos, roles y parámetros); 1 si hay filas de otro origen o algo ilegible (ante la duda, no se borra).
datos_solo_de_migraciones() {
  local -A filas=(); local linea t n m
  while read -r t n; do [ "$t" = objetos ] || filas["$t"]="$n"; done <<< "$1"
  [ "$(awk '$1 == "objetos" {print $2}' <<< "$1")" = 0 ] || return 1
  for t in "${!filas[@]}"; do
    n="${filas[$t]}"
    [ "$n" -gt 0 ] || continue
    [[ "$t" == *_migracion ]] && continue
    m="${t%%_*}_migracion"
    [ "${filas[$m]:-0}" -gt 0 ] || return 1
  done
  return 0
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

# ---- Base elegida en una instalación nueva (SPEC-INS-001 §5.1, D-23). Nada de esto cambia la base ni las cuentas.
# La condición SQL de «la misma sucursal» (D-P4): mismo código Y mismo identificador fiscal, sin distinguir mayúsculas.
sql_misma_sucursal() {  # CODIGO FISCAL
  local c f
  c="$(sql_cadena "$1")" || return 1
  f="$(sql_cadena "$2")" || return 1
  printf 's.codigo COLLATE utf8mb4_0900_as_ci = %s AND e.identificador_fiscal COLLATE utf8mb4_0900_as_ci = %s' "$c" "$f"
}
# clasificar_base CNF MYSQL BASE CODIGO FISCAL: imprime vacia (o no existe), ajena (datos de otra aplicación), sin_sucursal (estructura de la plataforma
# sin ninguna sucursal), otra_sucursal, misma_sucursal o indeterminada (error, o una cuenta que no alcanza a ver todo lo que la base puede tener).
clasificar_base() {
  local -a q=("$2" "--defaults-extra-file=$1" --default-character-set=utf8mb4 -N -B -e)
  local yo n rc=0 condicion total propias
  # Sin estos privilegios information_schema calla objetos y una base con datos parecería vacía.
  yo="CONCAT('''', REPLACE(CURRENT_USER(), '@', '''@'''), '''')"
  n="$("${q[@]}" "SELECT COUNT(DISTINCT p.t) FROM (SELECT PRIVILEGE_TYPE t FROM information_schema.user_privileges WHERE GRANTEE = $yo UNION ALL SELECT PRIVILEGE_TYPE FROM information_schema.schema_privileges WHERE GRANTEE = $yo AND '$3' LIKE TABLE_SCHEMA) p WHERE p.t IN ('SELECT','EXECUTE','EVENT','TRIGGER')" 2> /dev/null)" || { echo indeterminada; return 0; }
  [ "$n" = 4 ] || { echo indeterminada; return 0; }
  base_vacia "$1" "$2" "$3" || rc=$?
  case "$rc" in 0) echo vacia; return 0;; 1) ;; *) echo indeterminada; return 0;; esac
  n="$("${q[@]}" "SELECT COUNT(*) FROM information_schema.tables WHERE table_schema = '$3' AND table_type = 'BASE TABLE' AND table_name IN ('core_migracion','core_empresa','core_sucursal')" 2> /dev/null)" || { echo indeterminada; return 0; }
  [[ "$n" =~ ^[0-9]+$ ]] || { echo indeterminada; return 0; }
  [ "$n" -eq 3 ] || { echo ajena; return 0; }
  condicion="$(sql_misma_sucursal "$4" "$5")" || { echo indeterminada; return 0; }
  n="$("${q[@]}" "SELECT CONCAT(COUNT(*), ' ', COALESCE(SUM($condicion), 0)) FROM \`$3\`.core_sucursal s LEFT JOIN \`$3\`.core_empresa e ON e.id = s.empresa_id" 2> /dev/null)" || { echo indeterminada; return 0; }
  [[ "$n" =~ ^[0-9]+\ [0-9]+$ ]] || { echo indeterminada; return 0; }
  total="${n% *}"; propias="${n#* }"
  if [ "$total" -eq 0 ]; then echo sin_sucursal; elif [ "$propias" -gt 0 ]; then echo misma_sucursal; else echo otra_sucursal; fi
}
# organizacion_de_la_sucursal CNF MYSQL BASE CODIGO FISCAL: nombre de la organización de esa sucursal en la base (nada si no está); falla si no se puede leer.
organizacion_de_la_sucursal() {
  local condicion
  condicion="$(sql_misma_sucursal "$4" "$5")" || return 1
  "$2" --defaults-extra-file="$1" --default-character-set=utf8mb4 -N -B -r -e "SELECT o.nombre FROM \`$3\`.core_sucursal s JOIN \`$3\`.core_empresa e ON e.id = s.empresa_id JOIN \`$3\`.core_organizacion o ON o.id = e.organizacion_id WHERE $condicion ORDER BY s.creado_en LIMIT 1" 2> /dev/null
}
# D-P5: «instalación nueva» es la que no tiene en esta carpeta la configuración guardada de esa misma base.
guardado() { sed -n "s/^$2=//p" "$1" 2> /dev/null | head -1; }
destino_guardado() {  # ARCHIVO BASE MODO ANFITRION PUERTO: 0 si la configuración guardada es de esa misma base
  [ -f "$1" ] && [ "$(guardado "$1" BASE)" = "$2" ] && [ "$(guardado "$1" MYSQL_MODO)" = "$3" ] \
    && [ "$(guardado "$1" MYSQL_ANF)" = "$4" ] && [ "$(guardado "$1" MYSQL_PUERTO)" = "$5" ]
}
sucursal_guardada() {  # ARCHIVO CODIGO FISCAL
  local c f; c="$(guardado "$1" SUC_CODIGO)"; f="$(guardado "$1" FISCAL)"
  [ "${c^^}" = "${2^^}" ] && [ "$f" = "$3" ]
}

# ---- Cuentas de un MySQL que ya existe y señales del sistema (IT-093).
# cuenta_utilizable CNF_ADMIN MYSQL CUENTA CNF_CUENTA "H1 H2": 0 si la cuenta no existe en esos orígenes, o si existe y acepta la contraseña de esta
# instalación (CNF_CUENTA); 1 si existe con otra contraseña (es de otro: no se toca); 2 si no se pudo comprobar. No cambia nada.
cuenta_utilizable() {
  local h lista="" n
  for h in $5; do lista="$lista${lista:+,}$(sql_cadena "$h")"; done
  n="$("$2" --defaults-extra-file="$1" -N -e "SELECT COUNT(*) FROM mysql.user WHERE User=$(sql_cadena "$3") AND Host IN ($lista)" 2> /dev/null)" || return 2
  [[ "$n" =~ ^[0-9]+$ ]] || return 2
  [ "$n" -eq 0 ] && return 0
  "$2" --defaults-extra-file="$4" -e "SELECT 1" > /dev/null 2>&1 || return 1
}
# IN-5: en GRANT y REVOKE ... ON `base`.*, "_" es un comodín (daría también las bases parecidas) salvo que se escape. Con partial_revokes=ON el
# nombre ya es literal y escaparlo nombraría otra base.
# base_en_permisos CNF MYSQL BASE: imprime el nombre tal como va en esas sentencias. Devuelve distinto de cero si no se puede saber.
base_en_permisos() {
  local p
  p="$("$2" "--defaults-extra-file=$1" -N -B -e 'SELECT @@GLOBAL.partial_revokes' 2> /dev/null)" || return 1
  case "$p" in
    0) printf '%s\n' "${3//_/\\_}" ;;
    1) printf '%s\n' "$3" ;;
    *) return 1 ;;
  esac
}
# permisos_sin_escapar CNF_DE_LA_CUENTA MYSQL BASE: lo que la cuenta (que ve sus propios privilegios) tiene concedido sobre el nombre sin escapar, en
# una lista separada por comas; nada si no tiene.
permisos_sin_escapar() {
  "$2" "--defaults-extra-file=$1" -N -B -e "SELECT IFNULL(GROUP_CONCAT(DISTINCT PRIVILEGE_TYPE SEPARATOR ', '), '') FROM information_schema.schema_privileges WHERE TABLE_SCHEMA = $(sql_cadena "$3")" 2> /dev/null
}
# sql_cuentas BASE "H1 H2" CUENTA_APP CLAVE_APP CUENTA_MIG CLAVE_MIG BASE_EN_PERMISOS [PRIVILEGIOS_A_TRASLADAR]: la base y las dos cuentas. A una cuenta
# que ya existe nunca se le cambia la contraseña. El último dato es lo que la cuenta de operar ya tiene sobre el nombre sin escapar (instalación de una
# sola cuenta): pasa al nombre escapado, porque la cuenta de migrar que se crea aquí no podría retirarlo. Va antes de la de migrar: si algo falla, la
# cuenta de migrar aún no sirve y al repetir se vuelve a pasar por aquí.
sql_cuentas() {
  local h sql="CREATE DATABASE IF NOT EXISTS \`$1\` CHARACTER SET utf8mb4 COLLATE utf8mb4_0900_ai_ci;"
  for h in $2; do
    sql="$sql CREATE USER IF NOT EXISTS '$3'@'$h' IDENTIFIED BY '$4';"
    if [ -n "${8:-}" ] && [ "$7" != "$1" ]; then
      sql="$sql GRANT $8 ON \`$7\`.* TO '$3'@'$h'; REVOKE IF EXISTS ALL PRIVILEGES ON \`$1\`.* FROM '$3'@'$h';"
    fi
  done
  for h in $2; do
    sql="$sql CREATE USER IF NOT EXISTS '$5'@'$h' IDENTIFIED BY '$6';
         GRANT ALL PRIVILEGES ON \`$7\`.* TO '$5'@'$h' WITH GRANT OPTION;"
  done
  printf '%s\n' "$sql"
}
# Una señal del sistema (Ctrl+C, apagado, terminal cerrada) termina por la misma salida que un error, para que corra la limpieza de la trampa EXIT con un
# código distinto de cero. Sin esto bash corre EXIT con el código de la última orden, que puede ser 0.
# IT-628: solo la primera señal sale; una segunda (p. ej. el TERM de terminar_hijo tras un Ctrl+C a todo el grupo) que llegue ya en la limpieza, antes
# de ignorar_senales, no corta la trampa EXIT (con "exit" dentro de ella la base cargada quedaba sin vaciar).
SALIENDO=0
salir_por_senal() { [ "$SALIENDO" = 1 ] && return 0; SALIENDO=1; exit "$1"; }
atrapar_senales() { trap 'salir_por_senal 129' HUP; trap 'salir_por_senal 130' INT; trap 'salir_por_senal 143' TERM; }
# Mientras se limpia, una segunda señal no la corta a la mitad.
ignorar_senales() { trap '' HUP INT TERM; }
# correr_hijo ORDEN...: corre la orden y espera con "wait", para que una señal que llega solo a este guion se atienda de inmediato (con la orden en primer
# plano bash espera a que termine, y una carga completa seguiría adelante). La trampa EXIT de quien llama debe empezar por terminar_hijo.
# "trap - INT QUIT" devuelve al hijo esas señales, que bash le quita a lo que corre en segundo plano.
HIJO=""
correr_hijo() {
  local rc=0
  ( trap - INT QUIT; exec "$@" ) <&0 &
  HIJO=$!
  wait "$HIJO" || rc=$?
  HIJO=""
  return $rc
}
# terminar_hijo: si la orden de correr_hijo sigue viva, le pide terminar y espera a que haga su propia limpieza.
terminar_hijo() {
  [ -n "${HIJO:-}" ] || return 0
  kill -TERM "$HIJO" 2> /dev/null || true
  wait "$HIJO" 2> /dev/null || true
  HIJO=""
}
# Salida del instalador: temporales fuera; y si falla una restauración después de cargar la base, esa base (que estaba vacía y la cargó este instalador) se
# vacía para que la restauración se pueda repetir (en un MySQL existente la base no se va con la carpeta).
salida_del_instalador() {
  local rc=$?
  ignorar_senales
  [ "${BASE_CARGADA:-0}" = 1 ] && [ -f "$MY_MIG" ] && vaciar_si_cargada "$MY_MIG" "$CLIENTE_MYSQL" "$BASE" "$rc"
  rm -rf "$TMP_MYSQL"
  return $rc
}

# ---- DEC-209, R5: al actualizar (o reinstalar sobre una instalación) el puerto y las opciones de respaldo omitidos son los instalados, nunca los de omisión.
# leer_opcion ARCHIVO CLAVE PATRON: imprime el valor guardado; 1 si no se puede leer (sin archivo, sin la clave o con un valor no válido).
leer_opcion() {
  local linea v
  linea="$(grep -m1 "^$2=" "$1" 2> /dev/null)" || return 1
  v="${linea#*=}"
  [[ "$v" =~ $3 ]] && [[ "$v" != *'..'* ]] || return 1
  printf '%s' "$v"
}
# conservar_opciones ARCHIVO: usa y deja PUERTO, RESP_DESTINO, RESP_HORA y RESP_DIAS; lo dado (PUERTO_DADO, RESP_DESTINO_DADO, RESP_HORA_DADA,
# RESP_DIAS_DADO) manda. Lo omitido que no se pueda leer detiene la corrida y se pide. La hora y los días solo hacen falta si hay (o puede haber) destino.
conservar_opciones() {
  local v faltan="" destino_ilegible=0 nota=""
  local puerto='^([1-9][0-9]{0,3}|[1-5][0-9]{4}|6[0-4][0-9]{3}|65[0-4][0-9]{2}|655[0-2][0-9]|6553[0-5])$'
  local destino='^(/[A-Za-z0-9_./ -]*)?$' hora='^([01][0-9]|2[0-3]):[0-5][0-9]$' dias='^([1-9][0-9]{0,2}|[12][0-9]{3}|3[0-5][0-9]{2}|36[0-4][0-9]|3650)$'
  if [ "$PUERTO_DADO" = 0 ]; then
    if v="$(leer_opcion "$1" PUERTO "$puerto")"; then PUERTO="$v"; else faltan="$faltan --puerto"; fi
  fi
  if [ "$RESP_DESTINO_DADO" = 0 ]; then
    if v="$(leer_opcion "$1" RESP_DESTINO "$destino")"; then RESP_DESTINO="$v"
    else destino_ilegible=1; faltan="$faltan --respaldo-destino"; nota=' (--respaldo-destino "" si esta instalación no tiene respaldo programado)'; fi
  fi
  if [ "$RESP_HORA_DADA" = 0 ]; then
    if v="$(leer_opcion "$1" RESP_HORA "$hora")"; then RESP_HORA="$v"
    elif [ "$destino_ilegible" = 1 ] || [ -n "$RESP_DESTINO" ]; then faltan="$faltan --respaldo-hora"; fi
  fi
  if [ "$RESP_DIAS_DADO" = 0 ]; then
    if v="$(leer_opcion "$1" RESP_DIAS "$dias")"; then RESP_DIAS="$v"
    elif [ "$destino_ilegible" = 1 ] || [ -n "$RESP_DESTINO" ]; then faltan="$faltan --respaldo-dias"; fi
  fi
  [ -z "$faltan" ] || die "DEC-209 (R5): no se pueden leer las opciones instaladas ($1). Repita dando:$faltan$nota. No se cambió nada."
}

# ---- DEC-209, R6: respaldos previos a una actualización (AAAAMMDD-HHMMSS-v<versión>.sql.gz). Los «antes-de-recuperar» y lo demás no se tocan.
RESPALDOS_PREVIOS=3
# conservar_previos CARPETA RECIEN: deja el recién hecho (nunca se borra, diga lo que diga el reloj) y los más recientes por su nombre, hasta
# RESPALDOS_PREVIOS en total; imprime cuántos borró. Si el recién hecho no está, no borra nada y falla.
conservar_previos() {
  local n i borrados=0 recien; local -a otros
  [ -f "$2" ] || return 1
  recien="$(basename "$2")"
  mapfile -t otros < <(find "$1" -maxdepth 1 -type f -name '*.sql.gz' -printf '%f\n' | grep -E '^[0-9]{8}-[0-9]{6}-v.+\.sql\.gz$' | grep -vxF -- "$recien" | LC_ALL=C sort)
  n=${#otros[@]}
  # H1 (IT-300): los parciales que dejó un apagón no son respaldos; se quitan aquí, con una actualización ya terminada.
  find "$1" -maxdepth 1 -type f -name '*.sql.gz.parcial' -delete || return 1
  for ((i = 0; i < n - (RESPALDOS_PREVIOS - 1); i++)); do
    rm -f -- "$1/${otros[$i]}" || return 1
    borrados=$((borrados + 1))
  done
  printf '%s\n' "$borrados"
}

# ---- Autoridad local con nombres limitados (DEC-212, N-03; ADR-016 §10). Las PC confían en ella solo para los nombres dados en --direccion,
# localhost, las IP de los rangos locales y las IP dadas fuera de ellos. La lista se guarda junto a la autoridad (pki/autoridad-local.nombres) con
# el mismo formato en Linux y en Windows: «DNS:nombre» o «IP:dirección/prefijo», una por línea y ordenadas.
RANGOS_LOCALES=(10.0.0.0/8 127.0.0.0/8 172.16.0.0/12 192.168.0.0/16 ::1/128)
MASCARA_IPV6=ffff:ffff:ffff:ffff:ffff:ffff:ffff:ffff
# ipv4_local IP: 0 si la IPv4 está en un rango local (10/8, 127/8, 172.16/12, 192.168/16).
ipv4_local() {
  local a b c d; IFS=. read -r a b c d <<< "$1"
  [ "$a" = 10 ] || [ "$a" = 127 ] || { [ "$a" = 172 ] && [ "$b" -ge 16 ] && [ "$b" -le 31 ]; } || { [ "$a" = 192 ] && [ "$b" = 168 ]; }
}
# nombres_autoridad DIRECCIÓN...: las restricciones que necesita una autoridad para esas direcciones (y siempre localhost y los rangos locales).
nombres_autoridad() {
  local d
  { printf 'IP:%s\n' "${RANGOS_LOCALES[@]}"; printf 'DNS:localhost\n'
    for d in "$@"; do
      d="$(printf '%s' "$d" | tr '[:upper:]' '[:lower:]')"
      if [[ "$d" == *:* ]]; then [ "$d" = ::1 ] || printf 'IP:%s/128\n' "$d"
      elif [[ "$d" =~ ^([0-9]{1,3}\.){3}[0-9]{1,3}$ ]]; then ipv4_local "$d" || printf 'IP:%s/32\n' "$d"
      else printf 'DNS:%s\n' "$d"; fi
    done; } | LC_ALL=C sort -u
}
# autoridad_admite ARCHIVO DIRECCIÓN...: 0 si la autoridad de ARCHIVO admite todas; si no, imprime las que faltan y devuelve 1.
autoridad_admite() {
  local faltan
  faltan="$(nombres_autoridad "${@:2}" | grep -vxF -f "$1" || true)"
  [ -z "$faltan" ] || { printf '%s\n' "$faltan"; return 1; }
}
# restriccion_openssl < LISTA: la extensión nameConstraints (crítica) para openssl, con las máscaras que pide su formato.
restriccion_openssl() {
  local linea texto="critical" ip prefijo m i
  while IFS= read -r linea; do
    case "$linea" in
      DNS:*) texto="$texto,permitted;$linea" ;;
      IP:*:*) texto="$texto,permitted;${linea%/*}/$MASCARA_IPV6" ;;
      IP:*)
        ip="${linea#IP:}"; prefijo="${ip#*/}"; ip="${ip%/*}"; m=""
        for i in 0 1 2 3; do
          if [ "$prefijo" -ge 8 ]; then m="$m.255"; prefijo=$((prefijo - 8)); else m="$m.$(( (256 - (1 << (8 - prefijo))) % 256 ))"; prefijo=0; fi
        done
        texto="$texto,permitted;IP:$ip/${m#.}" ;;
    esac
  done
  printf '%s\n' "$texto"
}

# IT-589 (DEC-269, DEC-270): banderas.json junto a index.html. Solo la instalación marcada demo lo tiene; los permisos los sigue aplicando el servidor.
# Cualquier otra marca, también vacía o ilegible, lo quita. Taller va encendido en lo compilado (DEC-336): el archivo de la demo solo hace falta para
# facturación (fis); se conserva taller en true por redundancia.
banderas_demo() {  # carpeta-de-la-instalación tipo-de-la-marca
  local archivo="$1/wwwroot/banderas.json"
  if [ "$2" != demo ]; then rm -f "$archivo"; return 0; fi
  printf '%s\n' '{"banderas":{"taller":true,"fis":true}}' > "$archivo" && chmod 644 "$archivo"
}

# IT-591 (DEC-271): solo la instalación marcada demo configura el adaptador de CFDI Express, y solo en el ambiente «test» del proveedor
# (sandbox). Va en un complemento de systemd aparte (<unidad>.d/fiscal-demo.conf): la instalación normal no lo tiene. Sin llave: la llave
# sk_test_ la captura el dueño en Configuración fiscal → Proveedor y el servidor la guarda cifrada en su base.
FISCAL_DEMO_CONTENIDO='[Service]
Environment=Plataforma__Fiscal__CfdiExpress__Activo=true
Environment=Plataforma__Fiscal__CfdiExpress__Ambiente=test
Environment=Plataforma__Fiscal__CfdiExpress__UrlBase=https://api.cfdi.express
Environment=Plataforma__Fiscal__CfdiExpress__VigenciaClaveHoras=72'
fiscal_demo() {  # archivo-del-complemento tipo-de-la-marca. Devuelve 0 si cambió (hay que recargar systemd y reiniciar), 1 si no.
  local archivo="$1"
  if [ "$2" != demo ]; then
    [ -e "$archivo" ] || return 1
    rm -f "$archivo"; rmdir "$(dirname "$archivo")" 2> /dev/null || true; return 0
  fi
  [ -f "$archivo" ] && [ "$(cat "$archivo")" = "$FISCAL_DEMO_CONTENIDO" ] && return 1
  mkdir -p "$(dirname "$archivo")" && printf '%s\n' "$FISCAL_DEMO_CONTENIDO" > "$archivo" && chmod 644 "$archivo"
}

# DEC-314, ADR-018 decisión 9: emisión del certificado del servidor. La usan el instalador y la tarea diaria de renovación, para que no haya
# dos copias que diverjan. Emite con la autoridad local de la instalación un certificado nuevo (730 días de omisión) para los nombres de
# SAN_TEXTO ("DNS:a,DNS:b,IP:x,", el formato de pki/servidor.san). Escribe servidor.pfx, servidor.crt y servidor.san con un temporal en la
# misma carpeta y un renombrado encima: quien los lea (el servicio web) nunca ve un archivo a medias, y si algo falla no se toca ninguno.
# Primero se renombra el .pfx y al final el .crt: si algo se corta entre los dos, el .crt sigue viejo y la tarea lo vuelve a intentar.
# Uso: emitir_certificado_servidor_comun PKI SEC CA_CRT SAN_TEXTO CN CLAVE_PFX GRUPO_DEL_SERVICIO [DIAS]
emitir_certificado_servidor_comun() {
  local pki="$1" sec="$2" ca_crt="$3" san_texto="$4" cn="$5" pfx_clave="$6" grupo="$7" dias="${8:-730}"
  local cfg="$pki/.servidor.cnf" alt="" nd=1 ni=1 e fin_ca resta
  local -a elementos
  # Un certificado no puede durar más que su autoridad: con una autoridad que vence antes de los $dias días, se acota y se avisa.
  fin_ca="$(date -u -d "$(openssl x509 -in "$ca_crt" -noout -enddate | cut -d= -f2)" +%s)" || return 1
  resta=$(( (fin_ca - $(date -u +%s)) / 86400 - 1 ))
  if [ "$resta" -lt 1 ]; then printf 'ERROR: la autoridad local ya venció o vence en menos de un día; no se puede emitir el certificado del servidor.\n' >&2; return 1; fi
  if [ "$resta" -lt "$dias" ]; then
    printf 'AVISO: la autoridad local vence antes de %s días; el certificado del servidor se emite por %s días (hasta la vigencia de la autoridad). Renueve la autoridad con --renovar-autoridad cuando pueda repetir confiar-pc en cada PC.\n' "$dias" "$resta" >&2
    registrar "AVISO: certificado del servidor acotado a $resta días por la vigencia de la autoridad"
    dias="$resta"
  fi
  IFS=',' read -ra elementos <<< "$san_texto"
  for e in "${elementos[@]}"; do
    case "$e" in
      DNS:?*) alt="${alt}DNS.$nd = ${e#DNS:}"$'\n'; nd=$((nd+1));;
      IP:?*) alt="${alt}IP.$ni = ${e#IP:}"$'\n'; ni=$((ni+1));;
    esac
  done
  # Los temporales con llave o contraseña se borran al salir de este bloque aunque openssl falle a la mitad.
  ( trap 'rm -f "$pki/.pfx.clave" "$pki/.servidor.key" "$pki/.servidor.csr" "$cfg" "$pki/.servidor.crt.nuevo" "$pki/.servidor.pfx.nuevo" "$pki/.servidor.san.nuevo"' EXIT
    umask 077
    printf '[req]\ndistinguished_name=dn\nprompt=no\n[dn]\nCN=%s\n[ext]\nbasicConstraints=critical,CA:false\nkeyUsage=critical,digitalSignature,keyEncipherment\nextendedKeyUsage=serverAuth\nsubjectKeyIdentifier=hash\nauthorityKeyIdentifier=keyid\nsubjectAltName=@alt\n[alt]\n%s' "$cn" "$alt" > "$cfg" || exit 1
    openssl genrsa -out "$pki/.servidor.key" 2048 2> /dev/null || exit 1
    openssl req -new -key "$pki/.servidor.key" -out "$pki/.servidor.csr" -config "$cfg" || exit 1
    openssl x509 -req -in "$pki/.servidor.csr" -CA "$ca_crt" -CAkey "$sec/autoridad-local.key" -CAcreateserial -CAserial "$sec/autoridad-local.srl" \
      -out "$pki/.servidor.crt.nuevo" -days "$dias" -sha256 -extfile "$cfg" -extensions ext 2> /dev/null || exit 1
    printf '%s' "$pfx_clave" > "$pki/.pfx.clave" || exit 1
    openssl pkcs12 -export -inkey "$pki/.servidor.key" -in "$pki/.servidor.crt.nuevo" -certfile "$ca_crt" -out "$pki/.servidor.pfx.nuevo" -passout "file:$pki/.pfx.clave" || exit 1
    printf '%s\n' "$san_texto" > "$pki/.servidor.san.nuevo" || exit 1
    chown root:"$grupo" "$pki/.servidor.pfx.nuevo" || exit 1; chmod 640 "$pki/.servidor.pfx.nuevo" || exit 1
    chmod 644 "$pki/.servidor.crt.nuevo" "$pki/.servidor.san.nuevo" || exit 1
    mv -f "$pki/.servidor.pfx.nuevo" "$pki/servidor.pfx" || exit 1
    mv -f "$pki/.servidor.crt.nuevo" "$pki/servidor.crt" || exit 1
    mv -f "$pki/.servidor.san.nuevo" "$pki/servidor.san" || exit 1 ) || return 1
}
