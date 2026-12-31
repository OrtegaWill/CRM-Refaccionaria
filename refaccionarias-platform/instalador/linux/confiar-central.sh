#!/usr/bin/env bash
# Hace que el servidor de esta sucursal confíe en la autoridad de un central en red local, SOLO para el enlace (SPEC-INS-001 §2, DEC-342, IT-1265).
# La guarda en <carpeta>/pki/autoridad-central.crt; nunca toca el almacén de confianza del sistema. Ayuda: ./confiar-central.sh --ayuda
# Códigos de salida: 0 correcto; 1 guardada, pero la prueba de salud falló (en --probar: algún paso falló); 2 uso; 3 se niega sin cambiar nada.
set -euo pipefail
PAQUETE="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
# shellcheck source=lib/comun.sh
. "$PAQUETE/lib/comun.sh"

ayuda() { cat <<'AYUDA'
Uso: sudo ./confiar-central.sh --archivo A --huella H --nombre N [--ip-certificado I] [--ip-central I] [--puerto P]
     sudo ./confiar-central.sh --probar --url https://NOMBRE[:PUERTO]
     sudo ./confiar-central.sh --quitar H

  --archivo A         certificado de la autoridad del central (autoridad-central.crt). Puede llegar por cualquier medio
  --huella H          huella SHA-256 completa que muestra el central. Obligatoria. Debe llegar por OTRO medio que el archivo (en papel o por
                      teléfono). Se ignoran espacios, dos puntos, mayúsculas y el prefijo SHA256:
  --nombre N          nombre del central, el mismo con el que se instaló
  --ip-certificado I  la IP que el central incluyó con --ip, si la incluyó
  --ip-central I      IPv4 por la que ESTA sucursal llega al central (local, de la VPN o del router): se escribe en /etc/hosts
  --puerto P          puerto por el que se llega (443 por omisión)
  --probar            no cambia nada: dice PASA o FALLA en cuatro pasos. Sirve también con un central público
  --quitar H          retira la autoridad con esa huella; si no queda ninguna, también la línea de /etc/hosts
  --carpeta C         carpeta de la instalación (/opt/plataforma por omisión)

Repetir con otra autoridad la agrega sin quitar la primera (rotación; dos como máximo). Reinicia el servicio de la sucursal: corte de segundos.
AYUDA
}
uso() { printf 'ERROR: %s (use --ayuda)\n' "$*" >&2; exit 2; }
niega() { printf 'ERROR: %s No se cambió nada.\n' "$*" >&2; registrar "confiar-central SE NIEGA: $*"; exit 3; }

# ---------------------------------------------------------------- parámetros
CARPETA=/opt/plataforma; ARCHIVO=""; HUELLA=""; NOMBRE=""; IP_CERT=""; IP_CENTRAL=""; PUERTO=443; URL=""; QUITAR=""; PROBAR=0; DADAS=" "
while [ $# -gt 0 ]; do
  case "$1" in
    --ayuda|-h|--help) ayuda; exit 0;;
    --probar) PROBAR=1; DADAS="$DADAS$1 "; shift; continue;;
    --archivo|--huella|--nombre|--ip-certificado|--ip-central|--puerto|--url|--quitar|--carpeta) ;;
    *) uso "Opción desconocida: $1";;
  esac
  [ $# -ge 2 ] && [ -n "$2" ] || uso "Falta el valor de $1"
  case "$1" in
    --archivo) ARCHIVO="$2";; --huella) HUELLA="$2";; --nombre) NOMBRE="$2";; --ip-certificado) IP_CERT="$2";; --ip-central) IP_CENTRAL="$2";;
    --puerto) PUERTO="$2";; --url) URL="$2";; --quitar) QUITAR="$2";; --carpeta) CARPETA="${2%/}";;
  esac
  DADAS="$DADAS$1 "; shift 2
done
solo_con() {  # modo opciones-permitidas...
  local modo="$1" o; shift
  for o in $DADAS; do case " $* " in *" $o "*) ;; *) uso "$o no va con $modo";; esac; done
}
normalizar_huella() {  # deja 64 hexadecimales en mayúsculas, o falla
  local h; h="$(printf '%s' "$1" | tr -d '[:space:]' | tr '[:lower:]' '[:upper:]')"
  h="${h#SHA256:}"; h="${h//:/}"
  [[ "$h" =~ ^[0-9A-F]{64}$ ]] || return 1
  printf '%s' "$h"
}
es_ipv4() {
  local parte; local -a partes
  [[ "$1" =~ ^[0-9]{1,3}(\.[0-9]{1,3}){3}$ ]] || return 1
  IFS=. read -ra partes <<< "$1"
  for parte in "${partes[@]}"; do [[ "$parte" =~ ^(0|[1-9][0-9]*)$ ]] && [ "$parte" -le 255 ] || return 1; done
}
es_nombre() { [ ${#1} -le 253 ] && [[ "$1" =~ ^[a-z0-9]([a-z0-9-]{0,61}[a-z0-9])?(\.[a-z0-9]([a-z0-9-]{0,61}[a-z0-9])?)*$ ]] && ! [[ "$1" =~ ^[0-9.]+$ ]]; }
es_puerto() { [[ "$1" =~ ^[1-9][0-9]{0,4}$ ]] && [ "$1" -le 65535 ]; }
minusculas() { printf '%s' "$1" | tr '[:upper:]' '[:lower:]'; }

[[ "$CARPETA" =~ ^/[A-Za-z0-9_./-]+$ ]] && [[ "$CARPETA" != *'..'* ]] || uso "--carpeta debe ser una ruta absoluta (letras, números y . _ / -)"
if [ "$PROBAR" = 1 ]; then
  solo_con --probar --probar --url --carpeta
  [ -n "$URL" ] || uso "Falta --url"
  resto="$(minusculas "$URL")"; [[ "$resto" == https://* ]] || uso "--url debe empezar con https://"
  resto="${resto#https://}"; resto="${resto%/}"; NOMBRE="${resto%%:*}"
  [ "$NOMBRE" = "$resto" ] || PUERTO="${resto#*:}"
  es_nombre "$NOMBRE" || es_ipv4 "$NOMBRE" || uso "--url debe ser https://NOMBRE[:PUERTO]"
elif [ -n "$QUITAR" ]; then
  solo_con --quitar --quitar --carpeta
  HUELLA="$(normalizar_huella "$QUITAR")" || uso "--quitar pide la huella completa: 64 dígitos hexadecimales"
else
  solo_con --archivo --archivo --huella --nombre --ip-certificado --ip-central --puerto --carpeta
  [ -n "$ARCHIVO" ] || uso "Falta --archivo"
  [ -n "$HUELLA" ] || uso "Falta --huella: pídala a quien administra el central, por otro medio que el archivo. No hay forma de omitirla"
  [ -n "$NOMBRE" ] || uso "Falta --nombre"
  HUELLA="$(normalizar_huella "$HUELLA")" || uso "--huella debe traer la huella completa: 64 dígitos hexadecimales"
  NOMBRE="$(minusculas "$NOMBRE")"
  es_nombre "$NOMBRE" || uso "--nombre no es un nombre de equipo válido (para una IP use --ip-certificado)"
  [ -z "$IP_CERT" ] || es_ipv4 "$IP_CERT" || uso "--ip-certificado no es una IPv4"
  [ -z "$IP_CENTRAL" ] || es_ipv4 "$IP_CENTRAL" || uso "--ip-central no es una IPv4"
  [ -f "$ARCHIVO" ] || uso "No existe el archivo $ARCHIVO"
fi
es_puerto "$PUERTO" || uso "El puerto debe ser un número de 1 a 65535"
for c in openssl curl getent od timeout; do command -v "$c" > /dev/null || niega "Falta el programa '$c'."; done

PKI="$CARPETA/pki"; GUARDADO="$PKI/autoridad-central.crt"; HOSTS=/etc/hosts; MARCA="# plataforma confiar-central $CARPETA"
T="$(mktemp -d)"; trap 'rm -rf "$T"' EXIT; atrapar_senales
mkdir "$T/vacia"

# ---------------------------------------------------------------- lectura del certificado (sobre sus bytes, no sobre el texto que imprime openssl)
hexadecimal() { od -An -v -tx1 "$1" | tr -d ' \n'; }
# leer_tlv HEX: deja la etiqueta en ETIQUETA, el contenido en VALOR y lo que sigue en RESTO; falla si el DER no es válido.
leer_tlv() {
  local h="$1" n largo
  [ ${#h} -ge 4 ] || return 1
  ETIQUETA="${h:0:2}"; n=$((16#${h:2:2})); h="${h:4}"
  if [ "$n" -ge 128 ]; then
    largo=$((n - 128)); { [ "$largo" -ge 1 ] && [ "$largo" -le 3 ] && [ ${#h} -ge $((largo * 2)) ]; } || return 1
    n=$((16#${h:0:largo*2})); h="${h:largo*2}"
  fi
  [ ${#h} -ge $((n * 2)) ] || return 1
  VALOR="${h:0:n*2}"; RESTO="${h:n*2}"
}
# extension DER OID-EN-HEX: «critica valor» de esa extensión en EXT_CRITICA y EXT_VALOR. 1 si no está; 2 si está repetida o no se entiende.
extension() {
  local h lista oid critica veces=0
  h="$(hexadecimal "$1")"; EXT_CRITICA=0; EXT_VALOR=""
  leer_tlv "$h" && leer_tlv "$VALOR" || return 2       # Certificate, TBSCertificate
  h="$VALOR"; lista=""
  while [ -n "$h" ]; do leer_tlv "$h" || return 2; h="$RESTO"; [ "$ETIQUETA" != a3 ] || lista="$VALOR"; done
  [ -n "$lista" ] || return 1
  leer_tlv "$lista" || return 2; lista="$VALOR"
  while [ -n "$lista" ]; do
    leer_tlv "$lista" || return 2; lista="$RESTO"
    leer_tlv "$VALOR" || return 2; oid="$VALOR"; critica=0
    leer_tlv "$RESTO" || return 2
    if [ "$ETIQUETA" = 01 ]; then [ "$VALOR" = 00 ] || critica=1; leer_tlv "$RESTO" || return 2; fi
    [ "$oid" = "$2" ] || continue
    veces=$((veces + 1)); EXT_CRITICA=$critica; EXT_VALOR="$VALOR"
  done
  [ "$veces" -ne 0 ] || return 1
  [ "$veces" -eq 1 ] || return 2
}
# restricciones VALOR: una línea por subárbol: «admite|excluye dns|ip HEX». Falla con cualquier otra cosa.
restricciones() {
  local lados sub lado tipo
  leer_tlv "$1" && [ "$ETIQUETA" = 30 ] && [ -z "$RESTO" ] || return 1
  lados="$VALOR"
  while [ -n "$lados" ]; do
    leer_tlv "$lados" || return 1; lados="$RESTO"
    case "$ETIQUETA" in a0) lado=admite;; a1) lado=excluye;; *) return 1;; esac
    sub="$VALOR"
    while [ -n "$sub" ]; do
      leer_tlv "$sub" && [ "$ETIQUETA" = 30 ] || return 1; sub="$RESTO"
      leer_tlv "$VALOR" && [ -z "$RESTO" ] || return 1
      case "$ETIQUETA" in 82) tipo=dns;; 87) tipo=ip;; *) return 1;; esac
      printf '%s %s %s\n' "$lado" "$tipo" "$VALOR"
    done
  done
}
huella_de() { openssl x509 -in "$1" -outform DER 2> /dev/null | sha256sum | cut -c1-64 | tr 'a-f' 'A-F'; }
con_puntos() { printf '%s' "$1" | sed 's/../&:/g; s/:$//'; }
fecha_de() { openssl x509 -in "$1" -noout "$2" | cut -d= -f2; }

# comprobar_autoridad ARCHIVO: deja en $T/autoridad.crt solo el certificado leído y comprobado; se niega si algo no es exacto.
comprobar_autoridad() {
  local dado="$T/dado.pem" crt="$T/autoridad.crt" real ahora desde hasta critica obtenidas esperadas nombre_hex sub_hex ip_hex="" o rc
  head -c 65537 -- "$1" > "$dado"
  [ "$(wc -c < "$dado")" -le 65536 ] || niega "El archivo es demasiado grande para ser un certificado."
  ! grep -aq 'PRIVATE KEY' "$dado" || niega "El archivo trae una llave privada. Pida solo el certificado público de la autoridad, y avise al central: esa llave ya no es segura."
  [ "$({ grep -ao -- '-----BEGIN ' "$dado" || true; } | wc -l)" -eq 1 ] && grep -aq -- '-----BEGIN CERTIFICATE-----' "$dado" \
    || niega "El archivo debe traer un solo certificado en formato PEM, y nada más."
  openssl x509 -in "$dado" -out "$crt" 2> /dev/null && openssl x509 -in "$crt" -outform DER -out "$T/autoridad.der" 2> /dev/null || niega "El archivo no es un certificado válido en formato PEM."
  real="$(huella_de "$crt")"
  [ "$real" = "$HUELLA" ] || niega "La huella no coincide. La del archivo es $(con_puntos "$real"). No use este archivo: confirme los dos con el central."
  rc=0; extension "$T/autoridad.der" 551d13 || rc=$?
  [ "$rc" = 0 ] && leer_tlv "$EXT_VALOR" && leer_tlv "$VALOR" && [ "$ETIQUETA$VALOR" = 01ff ] || niega "El certificado no es una autoridad."
  ahora="$(date -u +%s)"; desde="$(date -u -d "$(fecha_de "$crt" -startdate)" +%s)"; hasta="$(date -u -d "$(fecha_de "$crt" -enddate)" +%s)"
  [ "$ahora" -ge "$desde" ] && [ "$ahora" -lt "$hasta" ] \
    || niega "La autoridad no está vigente: vale del $(date -u -d "@$desde" '+%F %T') al $(date -u -d "@$hasta" '+%F %T') UTC, y este equipo dice que es $(date -u -d "@$ahora" '+%F %T') UTC. Si la fecha del equipo está mal, corríjala."
  openssl verify -CAfile "$crt" "$crt" > /dev/null 2>&1 || niega "El certificado no es una autoridad raíz válida (no está firmado por sí mismo)."

  rc=0; extension "$T/autoridad.der" 551d1e || rc=$?; critica=$EXT_CRITICA
  [ "$rc" != 1 ] || niega "La autoridad no limita los nombres: serviría para suplantar cualquier sitio."
  [ "$rc" = 0 ] && obtenidas="$(restricciones "$EXT_VALOR" | LC_ALL=C sort)" && [ -n "$obtenidas" ] || niega "No se entiende la restricción de nombres de la autoridad."
  [ "$critica" = 1 ] || niega "La restricción de nombres de la autoridad no es crítica: un programa podría ignorarla."
  nombre_hex="$(printf '%s' "$NOMBRE" | od -An -v -tx1 | tr -d ' \n')"
  # IT-1335: lo que emite el central (aut_restricciones, en central/lib/autoridad-central.sh) y nada más, ya ordenado. Admitir un nombre admite también
  # sus subdominios: «excluye dns .nombre» los quita.
  sub_hex="2e$nombre_hex"
  if [ -n "$IP_CERT" ]; then
    for o in ${IP_CERT//./ }; do ip_hex="$ip_hex$(printf '%02x' "$o")"; done
    esperadas="admite dns $nombre_hex"$'\n'"admite ip ${ip_hex}ffffffff"$'\n'"excluye dns $sub_hex"
  else
    esperadas="admite dns $nombre_hex"$'\n'"excluye dns $sub_hex"$'\n'"excluye ip $(printf '0%.0s' $(seq 16))"
  fi
  esperadas="$esperadas"$'\n'"excluye ip $(printf '0%.0s' $(seq 64))"
  [ "$obtenidas" = "$esperadas" ] || niega "La autoridad no está limitada exactamente a lo dado (nombre $NOMBRE, sin sus subdominios; IP: ${IP_CERT:-ninguna}, con las demás IPv4 e IPv6 excluidas). Trae: $(describir "$obtenidas"). Revise --nombre e --ip-certificado con el central."
}
describir() {  # las restricciones obtenidas, legibles y sin caracteres de control
  local lado tipo valor crudo i texto=""
  while read -r lado tipo valor; do
    if [ "$tipo" = dns ]; then valor="$(printf '%b' "$(printf '%s' "$valor" | sed 's/../\\x&/g')" | LC_ALL=C tr -c 'A-Za-z0-9._*-' '?')"
    elif [ ${#valor} -eq 16 ]; then
      crudo="$valor"; valor=""
      for i in 0 2 4 6 8 10 12 14; do valor="$valor$((16#${crudo:i:2}))"; case "$i" in 6) valor="$valor/";; 14) ;; *) valor="$valor.";; esac; done
    fi
    texto="$texto${texto:+; }$lado $tipo $valor"
  done <<< "$1"
  printf '%s' "$texto"
}
# separar_guardadas: deja cada autoridad guardada en $T/guardada-N.crt y cuántas hay en GUARDADAS; falla si el archivo no se entiende.
separar_guardadas() {
  local i
  GUARDADAS=0; [ -e "$GUARDADO" ] || [ -L "$GUARDADO" ] || return 0
  [ -f "$GUARDADO" ] && [ -r "$GUARDADO" ] && ! grep -aq 'PRIVATE KEY' "$GUARDADO" || return 1
  GUARDADAS="$({ grep -ac -- '^-----BEGIN CERTIFICATE-----' "$GUARDADO" || true; })"
  [ "$GUARDADAS" -ge 1 ] && [ "$GUARDADAS" -le 2 ] || return 1
  awk -v base="$T/guardada-" '/^-----BEGIN CERTIFICATE-----/ {n++} n {print > (base n ".crt")}' "$GUARDADO"
  # Lo escribe solo este guion: si no es exactamente lo que habría escrito, el servidor tampoco lo aceptaría.
  : > "$T/exacto.crt"
  for i in $(seq "$GUARDADAS"); do openssl x509 -in "$T/guardada-$i.crt" >> "$T/exacto.crt" 2> /dev/null || return 1; done
  cmp -s "$T/exacto.crt" "$GUARDADO"
}

# ---------------------------------------------------------------- resolución de nombres
resolver() { timeout 20 getent ahosts "$1" 2> /dev/null | awk '{print $1}' | LC_ALL=C sort -u || true; }
# La línea propia es la que TERMINA en la marca: la de /opt/plataforma2 contiene la de /opt/plataforma y es ajena.
FIN_MARCA="$(printf '%s' "$MARCA" | sed 's/[.]/\\./g')\$"
# hosts se lee byte por byte (LC_ALL=C y -a): sin eso, grep descarta las líneas ajenas que no son UTF-8 o traen un NUL, y al reescribir se perderían.
linea_propia() { LC_ALL=C grep -aE -- "$FIN_MARCA" "$HOSTS" 2> /dev/null || true; }
sin_propia() { LC_ALL=C grep -avE -- "$FIN_MARCA" "$HOSTS" || [ $? -eq 1 ]; }  # 1: no queda ninguna; 2: no se pudo leer
# otras_ips NOMBRE: a qué IP resuelve sin contar la línea que escribió este guion.
otras_ips() {
  local propia; propia="$(linea_propia | awk '{print $1}' | head -1)"
  if [ -z "$propia" ]; then resolver "$1"; return; fi
  { sin_propia | LC_ALL=C sed 's/#.*//' | LC_ALL=C awk -v n="$1" '{for (i = 2; i <= NF; i++) if (tolower($i) == n) print $1}'
    # systemd-resolved también contesta con lo de /etc/hosts: la IP de la línea propia no cuenta como ajena.
    timeout 20 getent -s dns ahosts "$1" 2> /dev/null | awk '{print $1}' | grep -vxF -- "$propia" || true; } | LC_ALL=C sort -u
}
# IT-1307: escribe el contenido de ARCHIVO sobre el mismo hosts SIN vaciarlo antes (cat > lo trunca: con el disco lleno quedaba recortado) y luego ajusta el
# largo. Mismo archivo: conserva propietario y permisos. Sin renombrar: en un contenedor /etc/hosts es un montaje.
poner_en_hosts() { dd if="$1" of="$HOSTS" conv=notrunc status=none && truncate -s "$(wc -c < "$1")" "$HOSTS" && cmp -s "$1" "$HOSTS"; }
escribir_hosts() {  # [línea]: quita la propia y, si se da, agrega la nueva. Si falla, hosts se repone desde una copia de antes
  local previo="" rc=1  # con «|| …» del que llama, set -e no corta aquí dentro
  sin_propia > "$T/hosts" || return 1
  if [ -n "${1:-}" ]; then printf '%s\n' "$1" >> "$T/hosts" || return 1
  # grep le pone salto a una última línea que no lo traía: si esa línea es ajena, se le quita.
  elif [ "$(tail -c 1 "$HOSTS" | od -An -tx1 | tr -d ' \n')" != 0a ] && ! LC_ALL=C grep -aqE -- "$FIN_MARCA" <(tail -n 1 "$HOSTS"); then
    truncate -s -1 "$T/hosts" || return 1
  fi
  # La copia va fuera de $T, que la trampa de salida borra.
  previo="$(mktemp)" && cp "$HOSTS" "$previo" || { [ -z "$previo" ] || rm -f "$previo"; return 1; }
  ignorar_senales; trap '' QUIT PIPE  # una señal a media escritura dejaría hosts a medias (dd hereda que se ignoran)
  if poner_en_hosts "$T/hosts"; then rm -f "$previo"; rc=0
  elif cmp -s "$previo" "$HOSTS" || poner_en_hosts "$previo"; then info "AVISO: $HOSTS sigue como estaba; queda una copia en $previo."
  else info "AVISO: $HOSTS puede haber quedado incompleto; cópiele encima la copia íntegra $previo."; fi
  atrapar_senales; trap - QUIT PIPE
  return "$rc"
}

# ---------------------------------------------------------------- los cuatro pasos (propuesta §5.4)
paso() { printf '%-6s %s. %s\n' "$1" "$2" "$3"; }
faltantes() { local i; for i in $(seq "$1" 4); do paso FALLA "$i" "No se pudo comprobar: falló un paso anterior."; done; return 1; }
# probar NOMBRE PUERTO ARCHIVO-DE-AUTORIDADES|"": con archivo confía SOLO en él; sin archivo, en el almacén del sistema, como el servidor.
probar() {
  local nombre="$1" puerto="$2" confianza="$3" ips error vence codigo quien="el almacén del sistema"
  local -a tls=(-connect "$1:$2") web=()
  ips="$(resolver "$nombre" | tr '\n' ' ')"; ips="${ips% }"
  if [ -z "$ips" ]; then paso FALLA 1 "$nombre no resuelve. Falta un registro en el DNS o --ip-central."; faltantes 2; return 1; fi
  paso PASA 1 "$nombre resuelve a $ips"
  if ! timeout 10 bash -c 'exec 3<> "/dev/tcp/$1/$2"' _ "$nombre" "$puerto" 2> /dev/null; then
    paso FALLA 2 "El puerto $puerto de $nombre ($ips) no responde. Revise VPN, ruta, reenvío o cortafuegos."; faltantes 3; return 1
  fi
  paso PASA 2 "El puerto $puerto responde"
  if es_ipv4 "$nombre"; then tls+=(-noservername -verify_ip "$nombre"); else tls+=(-servername "$nombre" -verify_hostname "$nombre"); fi
  if [ -n "$confianza" ]; then
    # --capath a una carpeta vacía: sin eso curl suma las raíces del sistema a las de --cacert.
    quien="la autoridad guardada, y solo ella"; tls+=(-CAfile "$confianza" -no-CApath); web=(--cacert "$confianza" --capath "$T/vacia")
    ! openssl s_client -help 2>&1 | grep -c -- '-no-CAstore' > /dev/null || tls+=(-no-CAstore)
  fi
  if ! timeout 20 openssl s_client "${tls[@]}" -verify_return_error < /dev/null > "$T/tls.txt" 2>&1; then
    error="$(sed -n 's/^verify error:num=\([0-9]*\):.*/\1/p' "$T/tls.txt" | head -1)"
    case "$error" in
      9) error="el certificado todavía no es válido: revise el reloj de este equipo ($(date -u '+%F %T') UTC) y el del central.";;
      10) error="el certificado está vencido, o el reloj de este equipo está mal ($(date -u '+%F %T') UTC).";;
      62|64) error="el certificado es de otro nombre o de otra IP.";;
      47|48) error="la autoridad no puede emitir certificados para $nombre.";;
      2|18|19|20|21|7) if [ -n "$confianza" ]; then error="lo firmó otra autoridad, no la guardada."; else error="lo firmó una autoridad en la que este equipo no confía. Si el central está en red local, falta confiar-central."; fi;;
      '') error="no se completó la conexión TLS.";;
      *) error="error $error de OpenSSL.";;
    esac
    paso FALLA 3 "Certificado de $nombre contra $quien: $error"; faltantes 4; return 1
  fi
  vence="$(openssl x509 -in "$T/tls.txt" -noout -enddate 2> /dev/null | cut -d= -f2)"
  paso PASA 3 "Certificado válido según $quien; vence el $(date -u -d "$vence" +%F 2> /dev/null || echo '(no se pudo leer)')"
  codigo="$(curl -q -sS --noproxy '*' --proto '=https' --max-time 20 "${web[@]}" -o "$T/salud.txt" -w '%{http_code}' "https://$nombre:$puerto/api/v1/salud" 2> "$T/curl.txt" || true)"
  if ! grep -aq '"modo":"central"' "$T/salud.txt" 2> /dev/null; then
    paso FALLA 4 "La salud no responde modo=central (código ${codigo:-000}): contesta otro servidor. Revise el reenvío o la dirección."; return 1
  elif [ "$codigo" != 200 ]; then
    paso FALLA 4 "El central contesta, pero no está sano (código $codigo). Revíselo en el central."; return 1
  fi
  paso PASA 4 "La salud responde modo=central"
}

# ---------------------------------------------------------------- --probar
if [ "$PROBAR" = 1 ]; then
  confianza=""
  if [ -d "$PKI" ] && ! [ -x "$PKI" ]; then echo "ERROR: use sudo: sin él no se puede ver qué autoridad está guardada." >&2; exit 1; fi
  if [ -e "$GUARDADO" ] || [ -L "$GUARDADO" ]; then
    if ! separar_guardadas; then
      paso FALLA 3 "El archivo $GUARDADO está dañado: el enlace está detenido. Apártelo y repita confiar-central con --archivo."; exit 1
    fi
    confianza="$GUARDADO"
  fi
  if probar "$NOMBRE" "$PUERTO" "$confianza"; then exit 0; else exit 1; fi
fi

# ---------------------------------------------------------------- comprobar todo, antes de cambiar nada
[ -n "$QUITAR" ] || comprobar_autoridad "$ARCHIVO"
[ "$(id -u)" -eq 0 ] || niega "Se necesitan permisos de administrador (root): use sudo."
PARAMETROS="$CARPETA/configuracion/parametros-instalacion.env"
[ -f "$PARAMETROS" ] && [ -d "$PKI" ] && [ -f "$CARPETA/configuracion/servidor.env" ] || niega "$CARPETA no es una instalación de sucursal (¿falta --carpeta?)."
! grep -qx 'ROL=central' "$PARAMETROS" || niega "$CARPETA es un servidor central; esto se corre en la sucursal."
[ -d "$CARPETA/registro" ] && ARCHIVO_REGISTRO="$CARPETA/registro/confiar-central.log"
SERVICIO="$(guardado "$PARAMETROS" SERVICIO)"; [[ "$SERVICIO" =~ ^[a-z][a-z0-9-]{1,24}$ ]] || niega "La configuración guardada de la instalación está incompleta."
[ ! -e "$CARPETA/actualizacion-en-curso" ] || niega "Hay una actualización sin resolver ($CARPETA/actualizacion-en-curso)."
grep -qxF "Plataforma__Sincronizacion__AutoridadDelCentral=$GUARDADO" "$CARPETA/configuracion/servidor.env" \
  || niega "La versión instalada todavía no sabe usar la autoridad del central. Actualice la sucursal y repita."
separar_guardadas || niega "El archivo $GUARDADO está dañado: el enlace está detenido. Apártelo (mv) y repita."

reiniciar() {  # solo si está en marcha: no arranca un servicio que alguien dejó detenido
  systemctl is-active --quiet "$SERVICIO.service" || { info "El servicio $SERVICIO está detenido; tomará el cambio al arrancar."; return 0; }
  info "Reiniciando $SERVICIO (corte de segundos)..."
  systemctl restart "$SERVICIO.service"
}
# Desde $T/nuevo.crt, con un temporal en la misma carpeta y un renombrado: el servicio nunca lee un archivo a medias. 644 de root (es público, y pki/ no la
# abre cualquiera): con el grupo del servicio, tras restaurar en otro equipo, donde ese grupo tiene otro número, no se podría leer.
guardar() {
  local tmp; tmp="$(mktemp "$PKI/.autoridad-central.XXXXXX")"
  cat "$T/nuevo.crt" > "$tmp" && chown root:root "$tmp" && chmod 644 "$tmp" && mv -f "$tmp" "$GUARDADO" || { rm -f "$tmp"; return 1; }
}

if [ -n "$QUITAR" ]; then
  encontrada=0; hosts_pendiente=0; : > "$T/nuevo.crt"
  for i in $(seq "$GUARDADAS"); do
    if [ "$(huella_de "$T/guardada-$i.crt")" = "$HUELLA" ]; then encontrada=1; else openssl x509 -in "$T/guardada-$i.crt" >> "$T/nuevo.crt"; fi
  done
  [ "$encontrada" = 1 ] || niega "No está guardada ninguna autoridad con esa huella."
  if [ -s "$T/nuevo.crt" ]; then
    guardar || die "No se pudo escribir $GUARDADO."
    info "Se retiró la autoridad; queda la otra."
  else
    rm -f "$GUARDADO"; [ -z "$(linea_propia)" ] || escribir_hosts || hosts_pendiente=1
    info "Se retiró la autoridad del central. El enlace valida ahora como el sistema operativo: solo sirve con un central público."
  fi
  reiniciar || die "La autoridad se retiró, pero el servicio $SERVICIO no se pudo reiniciar: hágalo a mano para que deje de usarla."
  [ "$hosts_pendiente" = 0 ] || die "La autoridad se retiró, pero no se pudo quitar de $HOSTS la línea «$MARCA»: bórrela a mano."
  exit 0
fi

YA_ESTA=0; : > "$T/nuevo.crt"
for i in $(seq "$GUARDADAS"); do
  [ "$(huella_de "$T/guardada-$i.crt")" != "$HUELLA" ] || YA_ESTA=1
  openssl x509 -in "$T/guardada-$i.crt" >> "$T/nuevo.crt"
done
if [ "$YA_ESTA" = 0 ]; then
  [ "$GUARDADAS" -lt 2 ] || niega "Ya hay dos autoridades guardadas. Retire primero la anterior con --quitar <huella>."
  cat "$T/autoridad.crt" >> "$T/nuevo.crt"
fi
LINEA_HOSTS=""
if [ -n "$IP_CENTRAL" ]; then
  otras="$(otras_ips "$NOMBRE")"
  ajenas="$(printf '%s\n' "$otras" | grep -vxF -- "$IP_CENTRAL" | tr '\n' ' ' || true)"; ajenas="${ajenas%"${ajenas##*[! ]}"}"
  [ -z "$ajenas" ] || niega "$NOMBRE ya resuelve a otra IP ($ajenas), no a $IP_CENTRAL. Corrija el DNS o esa línea de $HOSTS y repita."
  if [ -z "$otras" ] || [ -n "$(linea_propia)" ]; then LINEA_HOSTS="$IP_CENTRAL $NOMBRE $MARCA"; fi
fi

# ---------------------------------------------------------------- guardar, hosts, reiniciar y probar
info "Autoridad del central: $(con_puntos "$HUELLA"); limitada a $NOMBRE${IP_CERT:+ y $IP_CERT}; vence el $(date -u -d "$(fecha_de "$T/autoridad.crt" -enddate)" +%F)"
if [ "$YA_ESTA" = 1 ]; then info "Ya estaba guardada."
else guardar || die "No se pudo escribir $GUARDADO."; info "Guardada en $GUARDADO, solo para el enlace."; fi
if [ -n "$LINEA_HOSTS" ]; then escribir_hosts "$LINEA_HOSTS" || die "Se guardó la autoridad, pero no se pudo escribir $HOSTS."; info "$HOSTS: $IP_CENTRAL $NOMBRE"
elif [ -n "$IP_CENTRAL" ]; then info "$NOMBRE ya resuelve a $IP_CENTRAL; $HOSTS no se cambió."; fi
reiniciar || die "Se guardó la autoridad, pero el servicio $SERVICIO no se pudo reiniciar. Revise: journalctl -u $SERVICIO"
DESTINO="$NOMBRE"
if [ -n "$IP_CERT" ] && [ -z "$(resolver "$NOMBRE")" ]; then DESTINO="$IP_CERT"; info "$NOMBRE no resuelve aquí: se prueba por la IP del certificado."; fi
if probar "$DESTINO" "$PUERTO" "$GUARDADO"; then
  sufijo=""; [ "$PUERTO" = 443 ] || sufijo=":$PUERTO"
  info "Listo. Para enlazar: sudo $CARPETA/comando.sh enlazar-central --url https://$DESTINO$sufijo --codigo <código>"
  exit 0
fi
info "La autoridad quedó guardada, pero la prueba falló (vea arriba). Corrija y repita con: --probar --url https://$DESTINO:$PUERTO"
exit 1
