#!/usr/bin/env bash
# Instalador del servidor de sucursal para Linux (SPEC-INS-001). Repetible: con la misma versión no cambia nada; con otra,
# respalda, migra y reinicia, y si la migración falla restaura el respaldo. Corre desde la carpeta del paquete, como administrador.
# Ayuda: ./instalar.sh --ayuda
set -euo pipefail
PAQUETE="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
# shellcheck source=lib/comun.sh
. "$PAQUETE/lib/comun.sh"
# shellcheck source=lib/cifrado.sh
. "$PAQUETE/lib/cifrado.sh"
# shellcheck source=lib/red-publica.sh
. "$PAQUETE/lib/red-publica.sh"

ayuda() { cat <<'AYUDA'
Uso: sudo ./instalar.sh --sucursal-nombre N --sucursal-codigo C --direccion D \
        --organizacion O --razon-social R --identificador-fiscal F --zona-horaria Z --precios-con-impuesto si|no \
        --admin-nombre-acceso U --admin-nombre N --primera-pc-nombre N --primera-pc-tipo T [opciones]

Modo de instalación (solo en una instalación nueva; DEC-257 y DEC-258):
  --modo 1|2|3           1 = base limpia · 2 = base limpia con los catálogos del SAT · 3 = base de DEMOSTRACIÓN completa (datos ficticios, incluye los
                         catálogos del SAT; solo sobre base vacía; trae su propia organización: no admite los datos del negocio). Sin --modo y con
                         terminal, se pregunta; sin terminal se detiene (código 2). Al reinstalar o actualizar nunca se pregunta y --modo se ignora.
Códigos de salida: 0 correcto · 1 falló un paso ya iniciado · 2 uso (parámetros) · 3 se niega sin cambiar nada (modo 3, menú cancelado) · 4 instalada con aviso
(los catálogos del SAT no se cargaron: el aviso final trae el comando para repetir).

Parámetros de SPEC-INS-001 §4:
  --sucursal-nombre N    nombre de la sucursal
  --direccion D          nombre y/o IP con que las PCs abren la aplicación; varios separados por coma ("servidor,192.168.1.10").
                         El certificado los lleva todos (más localhost y 127.0.0.1)
  --puerto P             puerto HTTPS (443 por omisión)
  --mysql existente|instalar   usar un MySQL 8.4 que ya existe o instalarlo (por omisión: instalar)
  --carpeta C            carpeta de la instalación (/opt/plataforma por omisión)
Al reinstalar o actualizar, el puerto y las opciones de respaldo que se omitan son los instalados (DEC-209); si no se pueden leer, se piden.
Datos del negocio (no se inventan; se piden siempre, aunque solo se usan en la primera instalación, con el comando
primera-configuracion del servidor):
  --organizacion --razon-social --identificador-fiscal --zona-horaria --precios-con-impuesto --sucursal-codigo
  --admin-nombre-acceso --admin-nombre   primer administrador (su contraseña temporal de 48 horas se muestra al final)
  --moneda ISO           opcional: sin ella rige la del servidor
Primera PC (el instalador la registra y muestra su código de activación):
  --primera-pc-nombre N --primera-pc-tipo T     --emitir-codigo   (también en una reinstalación o actualización)
Base elegida en una instalación nueva (SPEC-INS-001 §5.1): vacía, sigue; con datos de otra aplicación o de otra sucursal, se niega sin cambiar nada;
con datos de esta misma sucursal (mismo código e identificador fiscal), avisa y solo sigue con:
  --confirmo-base-con-datos     (no salta las negativas)
Si la base ya tiene datos, se respalda en <carpeta>/respaldos antes de migrar; si la migración falla, se devuelve ese respaldo (DEC-212, N-01).
Autoridad local (DEC-212, N-03): solo admite los nombres de --direccion, localhost y las IP locales (10/8, 127/8, 172.16/12, 192.168/16) o dadas.
  --renovar-autoridad    crea una autoridad nueva (con otros nombres, o para limitar una creada antes de DEC-212). Después hay que volver a
                         correr confiar-pc en CADA PC: la autoridad anterior deja de servir
Red (SPEC-INS-001, enmienda DEC-342; solo Linux):
  --red local|publico    local (por omisión): autoridad propia y confiar-pc en cada PC. publico: servidor en internet (VPS) con certificado público
                         renovado solo, SIN proxy delante. Una sucursal ya instalada sin --red sigue como estaba. Cambiar de una a otra exige --cambiar-red
  En publico (todo obligatorio; sin una de estas condiciones se niega con 3 y no cambia nada):
  --direccion DOMINIO    UN solo dominio público que resuelva a una IP pública de este equipo
  --correo-certificado C correo para el aviso de la autoridad de certificados
  --permitir-desde L     lista de IP o rangos que pueden llegar al 443 (203.0.113.7,198.51.100.0/24). Sin lista no se instala; no admite 0.0.0.0/0 ni ::/0
  --confirmo-sin-internet "SIN INTERNET NO SE VENDE"   sin internet las PC de este servidor NO venden; hay que escribir esa frase (sin terminal, aquí)
  Requisito: ufw ACTIVO y negando por omisión la entrada, en IPv4 e IPv6; con --red publico SOLO se admite ufw (firewalld u otro se niega). El instalador no lo activa. Detalle en el LEEME.
  --acme-url URL --acme-raiz ARCHIVO   (pruebas) emisor ACME propio y su raíz; sin ellos se usa Let's Encrypt
Versiones del central (SPEC-SYN-002 §8.5; ver LEEME, «Clave pública de versiones»):
  --clave-publica-versiones ARCHIVO   clave PÚBLICA (PEM) con la que esta sucursal verifica las versiones que publica el central. Sin ella la
                         instalación funciona, pero toda versión se rechaza. Al reinstalar o actualizar sin la opción se conserva la instalada
Otras opciones:
  --nombre-servicio S    nombre del servicio de systemd (plataforma-sucursal)
  --base-datos B         nombre de la base (plataforma)
  --mysql-anfitrion H --mysql-puerto P           (existente: dónde está; instalar: puerto en que queda, 3306)
  --mysql-admin-usuario U                        (existente, solo la primera vez) y la contraseña en la variable de entorno
                                                  PLATAFORMA_MYSQL_ADMIN_CONTRASENA (nunca como argumento)
  --paquete-mysql ARCHIVO   archivo de MySQL ya descargado (sin internet)
  --mysql-host-usuario H    (o "H1 H2") desde dónde se conecta el usuario de la aplicación (existente remoto)
Respaldo programado (SPEC-INS-001 §2.1; se agrega también a una instalación existente):
  --respaldo-destino D   carpeta de un disco o recurso de red DISTINTO al de los datos (ya montada). Sin ella no se programa respaldo
  --respaldo-hora HH:MM  hora del respaldo diario (02:00 por omisión)
  --respaldo-dias N      días que se conservan (14 por omisión); nunca se borra el último respaldo correcto
  La clave de recuperación se genera una vez y se muestra al terminar: guárdela FUERA de este servidor. restaurar.sh la pide.
  --restaurar-base A     (lo usa restaurar.sh) carga el volcado A en la base nueva y no crea la configuración inicial
AYUDA
}

# ---------------------------------------------------------------- parámetros
CARPETA=/opt/plataforma; PUERTO=443; MYSQL_MODO=instalar; SERVICIO=plataforma-sucursal; BASE=plataforma
DIRECCION=""; SUC_NOMBRE=""; SUC_CODIGO=""; ORG=""; RAZON=""; FISCAL=""; MONEDA=""; ZONA=""; PRECIOS=""
PC_NOMBRE=""; PC_TIPO=""; ADMIN_USU=""; ADMIN_NOM=""; EMITIR=0; MYSQL_ANF=""; MYSQL_PUERTO=""; MYSQL_ADMIN_USU=""; PAQUETE_MYSQL=""; MYSQL_HOST_USU=""
RESP_DESTINO=""; RESP_HORA="02:00"; RESP_DIAS=14; RESTAURAR_BASE=""; CONFIRMO_BASE=0; RENOVAR_AUTORIDAD=0
ARCHIVO_CLAVE_VERSIONES=""; CLAVE_VERSIONES_DADA=0; CLAVE_VERSIONES=""
RED=""; RED_DADA=0; CAMBIAR_RED=0; PERMITIR_DESDE=""; PERMITIR_DADA=0; CORREO_CERT=""; CORREO_DADO=0; ACME_URL=""; ACME_RAIZ=""; CONFIRMO_SIN_INTERNET=""
MODO_DADO=""; MODO_PARAM=0; OPCIONES_DADAS=(); JUNTO_DEMO=0   # DEC-257: modo de instalación (1, 2 o 3)
PUERTO_DADO=0; RESP_DESTINO_DADO=0; RESP_HORA_DADA=0; RESP_DIAS_DADO=0   # DEC-209 (R5): lo omitido al actualizar se toma de lo instalado
while [ $# -gt 0 ]; do
  case "$1" in
    --ayuda|-h|--help) ayuda; exit 0;;
    --emitir-codigo) EMITIR=1; shift; continue;;
    --confirmo-base-con-datos) CONFIRMO_BASE=1; shift; continue;;
    --renovar-autoridad) RENOVAR_AUTORIDAD=1; shift; continue;;
    --cambiar-red) CAMBIAR_RED=1; shift; continue;;
    --junto-a-otra-instalacion) JUNTO_DEMO=1; OPCIONES_DADAS+=("$1"); shift; continue;;   # solo lo usa el modo 3
  esac
  [ $# -ge 2 ] || { echo "Falta el valor de $1" >&2; exit 2; }
  OPCIONES_DADAS+=("$1")
  case "$1" in
    --modo) MODO_DADO="$2"; MODO_PARAM=1;;
    --red) RED="$2"; RED_DADA=1;; --permitir-desde) PERMITIR_DESDE="$2"; PERMITIR_DADA=1;; --correo-certificado) CORREO_CERT="$2"; CORREO_DADO=1;;
    --acme-url) ACME_URL="$2";; --acme-raiz) ACME_RAIZ="$2";; --confirmo-sin-internet) CONFIRMO_SIN_INTERNET="$2";;
    --carpeta) CARPETA="$2";; --puerto) PUERTO="$2"; PUERTO_DADO=1;; --mysql) MYSQL_MODO="$2";; --nombre-servicio) SERVICIO="$2";;
    --base-datos) BASE="$2";; --direccion) DIRECCION="$2";; --sucursal-nombre) SUC_NOMBRE="$2";; --sucursal-codigo) SUC_CODIGO="$2";;
    --organizacion) ORG="$2";; --razon-social) RAZON="$2";; --identificador-fiscal) FISCAL="$2";; --moneda) MONEDA="$2";;
    --zona-horaria) ZONA="$2";; --precios-con-impuesto) PRECIOS="$2";; --primera-pc-nombre) PC_NOMBRE="$2";; --primera-pc-tipo) PC_TIPO="$2";; --admin-nombre-acceso) ADMIN_USU="$2";; --admin-nombre) ADMIN_NOM="$2";;
    --mysql-anfitrion) MYSQL_ANF="$2";; --mysql-puerto) MYSQL_PUERTO="$2";; --mysql-admin-usuario) MYSQL_ADMIN_USU="$2";;
    --clave-publica-versiones) ARCHIVO_CLAVE_VERSIONES="$2"; CLAVE_VERSIONES_DADA=1;;
    --paquete-mysql) PAQUETE_MYSQL="$2";; --mysql-host-usuario) MYSQL_HOST_USU="$2";;
    --respaldo-destino) RESP_DESTINO="$2"; RESP_DESTINO_DADO=1;; --respaldo-hora) RESP_HORA="$2"; RESP_HORA_DADA=1;; --respaldo-dias) RESP_DIAS="$2"; RESP_DIAS_DADO=1;; --restaurar-base) RESTAURAR_BASE="$2";;
    *) echo "Opción desconocida: $1 (use --ayuda)" >&2; exit 2;;
  esac
  shift 2
done

# DEC-257: --modo debe ser exactamente 1, 2 o 3 (nada de espacios, ceros a la izquierda ni palabras).
if [ "$MODO_PARAM" = 1 ]; then
  case "$MODO_DADO" in 1|2|3) ;; *) echo "--modo debe ser 1, 2 o 3 (dado: '$MODO_DADO')" >&2; exit 2;; esac
fi
# Los datos del negocio se exigen después de saber el modo: el modo 3 trae su propia organización y no los admite.
exigir_negocio() {
faltan=""
for par in SUC_NOMBRE:--sucursal-nombre SUC_CODIGO:--sucursal-codigo DIRECCION:--direccion ORG:--organizacion RAZON:--razon-social \
           FISCAL:--identificador-fiscal ZONA:--zona-horaria PRECIOS:--precios-con-impuesto ADMIN_USU:--admin-nombre-acceso ADMIN_NOM:--admin-nombre \
           PC_NOMBRE:--primera-pc-nombre PC_TIPO:--primera-pc-tipo; do
  nombre_variable="${par%%:*}"
  [ -n "${!nombre_variable}" ] || faltan="$faltan ${par#*:}"
done
[ -z "$faltan" ] || { echo "Faltan parámetros:$faltan (use --ayuda)" >&2; exit 2; }
  case "$PRECIOS" in si) PRECIOS_TXT=true;; no) PRECIOS_TXT=false;; *) echo "--precios-con-impuesto debe ser si o no" >&2; exit 2;; esac
}
[[ "$PUERTO" =~ ^[0-9]+$ ]] && [ "$PUERTO" -ge 1 ] && [ "$PUERTO" -le 65535 ] || { echo "--puerto no es válido" >&2; exit 2; }
case "$MYSQL_MODO" in existente|instalar) ;; *) echo "--mysql debe ser existente o instalar" >&2; exit 2;; esac
[ -z "$MONEDA" ] || [[ "$MONEDA" =~ ^[A-Z]{3}$ ]] || { echo "--moneda debe ser un código de tres letras mayúsculas (ISO 4217)" >&2; exit 2; }
[[ "$SERVICIO" =~ ^[a-z][a-z0-9-]{1,24}$ ]] || { echo "--nombre-servicio: minúsculas, números y guion (2 a 25)" >&2; exit 2; }
[[ "$BASE" =~ ^[A-Za-z][A-Za-z0-9_]{0,40}$ ]] || { echo "--base-datos: letras, números y guion bajo" >&2; exit 2; }
[[ "$CARPETA" = /* ]] || { echo "--carpeta debe ser una ruta absoluta" >&2; exit 2; }
[[ "$CARPETA" =~ ^[A-Za-z0-9_./-]+$ ]] || { echo "--carpeta: solo letras, números y . _ / -" >&2; exit 2; }
[[ "$CARPETA" != *'..'* ]] || { echo "--carpeta no admite '..'" >&2; exit 2; }
[[ "$RESP_HORA" =~ ^([01][0-9]|2[0-3]):[0-5][0-9]$ ]] || { echo "--respaldo-hora debe ser HH:MM (24 horas)" >&2; exit 2; }
[[ "$RESP_DIAS" =~ ^[0-9]+$ ]] && [ "$RESP_DIAS" -ge 1 ] && [ "$RESP_DIAS" -le 3650 ] || { echo "--respaldo-dias debe ser un número de 1 a 3650" >&2; exit 2; }
if [ -n "$RESP_DESTINO" ]; then
  [[ "$RESP_DESTINO" = /* ]] && [[ "$RESP_DESTINO" != *'..'* ]] && [[ "$RESP_DESTINO" =~ ^[A-Za-z0-9_./\ -]+$ ]] || { echo "--respaldo-destino debe ser una ruta absoluta (letras, números, espacio y . _ / -)" >&2; exit 2; }
  RESP_DESTINO="${RESP_DESTINO%/}"
fi
if [ "$CLAVE_VERSIONES_DADA" = 1 ]; then
  rc=0; CLAVE_VERSIONES="$(leer_clave_publica "$ARCHIVO_CLAVE_VERSIONES")" || rc=$?
  [ "$rc" != 2 ] || { echo "--clave-publica-versiones: $ARCHIVO_CLAVE_VERSIONES trae una llave PRIVADA. Esa se queda en el central; aquí va solo la pública. No se cambió nada." >&2; exit 2; }
  [ "$rc" = 0 ] || { echo "--clave-publica-versiones: '$ARCHIVO_CLAVE_VERSIONES' no existe o no es una clave pública ECDSA P-256 (PEM). No se cambió nada." >&2; exit 2; }
fi
[ -z "$RESTAURAR_BASE" ] || [ -f "$RESTAURAR_BASE" ] || { echo "--restaurar-base: no existe $RESTAURAR_BASE" >&2; exit 2; }
if [ -z "$MYSQL_PUERTO" ]; then MYSQL_PUERTO=3306; fi
[[ "$MYSQL_PUERTO" =~ ^[0-9]+$ ]] || { echo "--mysql-puerto no es válido" >&2; exit 2; }
if [ "$MYSQL_MODO" = instalar ]; then MYSQL_ANF=127.0.0.1; elif [ -z "$MYSQL_ANF" ]; then MYSQL_ANF=127.0.0.1; fi
FISCAL="$(printf '%s' "$FISCAL" | tr -d '[:space:]' | tr '[:lower:]' '[:upper:]')"

# Direcciones del certificado: las dadas, más localhost y 127.0.0.1.
SAN_DNS=(); SAN_IP=()
IFS=',' read -ra dadas <<< "$DIRECCION"
for d in "${dadas[@]}"; do
  d="$(printf '%s' "$d" | tr -d '[:space:]')"; [ -n "$d" ] || continue
  [[ "$d" =~ ^[A-Za-z0-9.:-]+$ ]] || { echo "--direccion: '$d' no es un nombre ni una IP" >&2; exit 2; }
  if es_ip "$d"; then SAN_IP+=("$d"); else SAN_DNS+=("$d"); fi
done
[ $(( ${#SAN_DNS[@]} + ${#SAN_IP[@]} )) -gt 0 ] || { echo "--direccion está vacía" >&2; exit 2; }
HOSTS_VERIFICACION=("${SAN_DNS[@]}" "${SAN_IP[@]}")
SAN_DNS+=(localhost); SAN_IP+=(127.0.0.1)
SAN_TEXTO="$(printf 'DNS:%s\n' "${SAN_DNS[@]}" | sort -u | tr '\n' ',')$(printf 'IP:%s\n' "${SAN_IP[@]}" | sort -u | tr '\n' ',')"

# ---------------------------------------------------------------- validaciones del sistema (§5)
[ "$(id -u)" -eq 0 ] || die "Se necesitan permisos de administrador (root): use sudo."
[ "$(uname -s)" = Linux ] && [ "$(uname -m)" = x86_64 ] || die "Sistema no soportado: este paquete es para Linux x86_64."
[ -d /run/systemd/system ] || die "Sistema no soportado: se necesita systemd."
for c in openssl curl tar sha256sum ss runuser gzip flock stat od sed; do
  command -v "$c" > /dev/null || die "Falta el programa '$c'."
done
if [ "$MYSQL_MODO" = existente ]; then
  for c in mysql mysqldump; do command -v "$c" > /dev/null || die "Falta el programa '$c' (cliente de MySQL 8.4)."; done
fi
[ -f "$PAQUETE/VERSION" ] && [ -f "$PAQUETE/HUELLA" ] && [ -d "$PAQUETE/servidor" ] || die "Esto no es la carpeta de un paquete del instalador."
VERSION="$(tr -d '[:space:]' < "$PAQUETE/VERSION")"; HUELLA="$(tr -d '[:space:]' < "$PAQUETE/HUELLA")"
[ "$(calcular_huella "$PAQUETE")" = "$HUELLA" ] || die "El paquete está alterado o incompleto (la huella no coincide)."

DB_USU="$SERVICIO"; DB_SISTEMA="$SERVICIO-db"; UNIDAD="$SERVICIO.service"; UNIDAD_MYSQL="$SERVICIO-mysql.service"
[ ${#DB_SISTEMA} -le 32 ] || die "--nombre-servicio es demasiado largo (el usuario de MySQL del sistema pasa de 32 caracteres)."
SEC="$CARPETA/secretos"; PKI="$CARPETA/pki"; CONF="$CARPETA/configuracion"; RESP="$CARPETA/respaldos"
grep -qsx 'ROL=central' "$CONF/parametros-instalacion.env" && { echo "ERROR: '$CARPETA' es un servidor central (ROL=central). No se cambió nada." >&2; exit 3; }
ARCHIVO_ENTORNO="$CONF/servidor.env"; CA_CRT="$PKI/autoridad-local.crt"
SERVIDOR_BIN="$CARPETA/servidor/Plataforma.Anfitrion.Sucursal"
APP_USUARIO="plataforma_app"   # cuenta de OPERAR: solo datos, tabla por tabla (IT-055); la concede el comando "migrar"
MIG_USUARIO="plataforma_mig"   # cuenta de MIGRAR: dueña de la estructura; solo la usan "migrar", "primera-configuracion" y el respaldo

INSTALADO_VERSION=""; INSTALADO_HUELLA=""
[ -f "$CARPETA/VERSION" ] && INSTALADO_VERSION="$(tr -d '[:space:]' < "$CARPETA/VERSION")"
[ -f "$CARPETA/HUELLA" ] && INSTALADO_HUELLA="$(tr -d '[:space:]' < "$CARPETA/HUELLA")"
if [ -z "$INSTALADO_VERSION" ]; then MODO=nueva
elif [ "$INSTALADO_VERSION" = "$VERSION" ]; then
  [ "$INSTALADO_HUELLA" = "$HUELLA" ] || die "La versión $VERSION ya está instalada pero con otro contenido. Cambie el número de versión del paquete."
  MODO=igual
else MODO=actualizar; fi
# IT-155 (A1): una actualización cortada (apagón, reinicio, error al copiar o mover) deja la marca "actualizacion-en-curso", escrita después del
# respaldo previo y antes de mover nada. Si la versión anotada no es la de destino, no terminó: esta corrida devuelve primero la versión y la
# base anteriores (modo recuperar). Si ya es la de destino, terminó y solo faltó quitar la marca.
MARCA_ACTUALIZACION="$CARPETA/actualizacion-en-curso"; RESPALDO=""
leer_marca() { sed -n "s/^$1=//p" "$MARCA_ACTUALIZACION" | head -1; }
if [ -f "$MARCA_ACTUALIZACION" ]; then
  if [ -n "$INSTALADO_VERSION" ] && [ "$INSTALADO_VERSION" = "$(leer_marca DESTINO)" ]; then
    rm -f "$MARCA_ACTUALIZACION"
  else
    INSTALADO_VERSION="$(leer_marca PREVIA)"; INSTALADO_HUELLA="$(leer_marca PREVIA_HUELLA)"; RESPALDO="$(leer_marca RESPALDO)"
    [ -n "$INSTALADO_VERSION" ] && [ -n "$RESPALDO" ] || die "La marca $MARCA_ACTUALIZACION está incompleta: no se sabe a qué versión volver. Ver LEEME, sección Recuperación."
    MODO=recuperar
  fi
fi
# ---------------------------------------------------------------- red: local o publico (IT-1268; enmienda DEC-342). Todo se decide antes de cambiar nada.
niega_red() { printf 'NO SE INSTALÓ: %s\nNo se cambió nada.\n' "$*" >&2; exit 3; }
valor_param() { { sed -n "s/^$1=//p" "$CONF/parametros-instalacion.env" 2> /dev/null || true; } | head -1; }
RED_GUARDADA="local"; [ -z "$INSTALADO_VERSION" ] || { r="$(valor_param RED)"; [ -z "$r" ] || RED_GUARDADA="$r"; }   # CA-35: sin RED guardada, local
if [ "$RED_DADA" = 1 ]; then
  case "$RED" in local|publico) ;; *) echo "--red debe ser local o publico" >&2; exit 2;; esac
else
  RED="$RED_GUARDADA"
fi
if [ -n "$INSTALADO_VERSION" ] && [ "$RED" != "$RED_GUARDADA" ] && [ "$CAMBIAR_RED" = 0 ]; then
  niega_red "esta sucursal está instalada como '$RED_GUARDADA' y se pidió '$RED'. Para cambiarla repita con --cambiar-red (las PC tendrán que autorizarse de nuevo; ver el LEEME)."
fi
[ "$CAMBIAR_RED" = 0 ] || [ -n "$INSTALADO_VERSION" ] || { echo "--cambiar-red solo sirve en una sucursal ya instalada" >&2; exit 2; }
if [ "$RED" = local ]; then
  [ "$PERMITIR_DADA" = 0 ] && [ "$CORREO_DADO" = 0 ] && [ -z "$ACME_URL$ACME_RAIZ$CONFIRMO_SIN_INTERNET" ] \
    || { echo "--permitir-desde, --correo-certificado, --acme-url, --acme-raiz y --confirmo-sin-internet solo se usan con --red publico" >&2; exit 2; }
fi
if [ "$RED" = publico ]; then
  # Lo omitido al actualizar o repetir es lo instalado (como el puerto y el respaldo, DEC-209).
  [ "$PERMITIR_DADA" = 1 ] || { PERMITIR_DESDE="$(valor_param PERMITIR_DESDE)"; }
  [ "$CORREO_DADO" = 1 ] || { CORREO_CERT="$(valor_param CORREO_CERT)"; }
  [ -n "$ACME_URL" ] || ACME_URL="$(valor_param ACME_URL)"; [ -n "$ACME_RAIZ" ] || ACME_RAIZ="$(valor_param ACME_RAIZ)"
  [ -n "$DIRECCION" ] && [[ "$DIRECCION" != *,* ]] && rp_dominio_valido "$DIRECCION" \
    || { echo "--direccion en publico lleva UN solo dominio público (no una IP, ni localhost, ni .local, ni varias separadas por coma): '$DIRECCION'" >&2; exit 2; }
  rp_correo_valido "$CORREO_CERT" || { echo "--correo-certificado es obligatorio en publico y debe ser un correo válido" >&2; exit 2; }
  [ "$PUERTO" = 443 ] || { echo "En publico el puerto es el 443 (https://<dominio>); --puerto $PUERTO no se admite" >&2; exit 2; }
  [ -z "$ACME_URL" ] || [[ "$ACME_URL" =~ ^https://[A-Za-z0-9.:/_-]+$ ]] || { echo "--acme-url debe ser una dirección https" >&2; exit 2; }
  [ -z "$ACME_RAIZ" ] || [ -f "$ACME_RAIZ" ] || { echo "--acme-raiz: no existe $ACME_RAIZ" >&2; exit 2; }
  [ "$MODO_PARAM" = 0 ] || [ "$MODO_DADO" != 3 ] || niega_red "el modo 3 (demostración) no se instala en publico: la demo es para una PC de pruebas, no para internet."
  # Controles que no se negocian: ninguno tiene opción que lo salte.
  [ -n "${PERMITIR_DESDE//[[:space:],]/}" ] || niega_red "falta --permitir-desde: sin la lista de IP o rangos que pueden llegar al 443 no se instala (sin excepciones)."
  LISTA_PERMITIDA="$(rp_lista_permitida "$PERMITIR_DESDE" 2>&1)" || niega_red "--permitir-desde: $LISTA_PERMITIDA."
  PERMITIR_DESDE="$(tr '\n' ',' <<< "$LISTA_PERMITIDA" | sed 's/,$//')"
  causa="$(rp_cortafuegos_comprobar "$PUERTO" 2>&1)" || niega_red "$causa. En publico el cortafuegos debe estar ACTIVO y negar por omisión la entrada (IPv4 e IPv6), sin una regla que abra el $PUERTO a todos; el instalador no lo activa. Antes de activarlo, permita el SSH (por ejemplo: ufw allow from <su IP> to any port 22 proto tcp; ufw default deny incoming; ufw enable)."
  rp_dominio_resuelve_a_ip_publica_aqui "$DIRECCION" || niega_red "el dominio '$DIRECCION' no resuelve a una IP pública de ESTE equipo (revise el DNS; con una IP privada o de otro equipo la autoridad de certificados no puede validarlo)."
  if puerto_ocupado 80 && ! systemctl is-active --quiet "$SERVICIO-emisor.service" 2> /dev/null; then niega_red "el puerto 80 lo ocupa otro programa; el emisor de certificados lo necesita libre."; fi
  if [ "$MODO" = nueva ] || [ "$CAMBIAR_RED" = 1 ]; then
    FRASE="SIN INTERNET NO SE VENDE"
    if [ -z "$CONFIRMO_SIN_INTERNET" ] && [ -t 0 ]; then
      echo "En esta modalidad, si el servidor pierde internet, las PC NO podrán vender (se pierde la venta sin conexión)."
      printf 'Para seguir escriba exactamente %s: ' "$FRASE"; IFS= read -r CONFIRMO_SIN_INTERNET || true
    fi
    [ "$CONFIRMO_SIN_INTERNET" = "$FRASE" ] || niega_red "falta la confirmación: sin internet las PC de este servidor no venden. Repita con --confirmo-sin-internet \"$FRASE\" (o escríbala cuando se pida)."
  fi
fi

# ---------------------------------------------------------------- modo de instalación (DEC-257, DEC-258)
# Solo una instalación NUEVA elige modo, antes de cambiar nada. Reinstalar, actualizar o recuperar nunca preguntan ni cargan la demo.
MODO_INST=""
if [ "$MODO" = nueva ]; then
  MODO_INST="$MODO_DADO"
  if [ -n "$RESTAURAR_BASE" ]; then
    # restaurar.sh (equipo nuevo desde un respaldo) no lleva modo; el instalador de la demo (instalar-demo.sh) pasa --modo 3 con su volcado.
    case "$MODO_INST" in ""|3) ;; *) echo "--restaurar-base solo admite --modo 3 (o ningún modo)." >&2; exit 2;; esac
    # Con --modo 3 el que trae los datos del negocio es el envoltorio de la demo (instalar-demo.sh, que marca PLATAFORMA_DEMO_ENVOLTORIO); a mano, no se admiten.
    if [ "$MODO_INST" = 3 ] && [ -z "${PLATAFORMA_DEMO_ENVOLTORIO:-}" ]; then
      for o in "${OPCIONES_DADAS[@]}"; do
        case "$o" in --organizacion|--razon-social|--identificador-fiscal|--zona-horaria|--precios-con-impuesto|--sucursal-nombre|--sucursal-codigo|--admin-nombre-acceso|--admin-nombre|--moneda)
          echo "El modo 3 trae su propia organización: no admite $o (datos del negocio)." >&2; exit 2;; esac
      done
    fi
  elif [ -z "$MODO_INST" ]; then
    if [ -t 0 ] && [ -t 1 ]; then
      while :; do
        printf '%s\n' "Modo de instalación:" "  1) Base limpia" "  2) Base limpia con los catálogos del SAT" \
          "  3) Base de DEMOSTRACIÓN completa (datos ficticios; incluye los catálogos del SAT)"
        printf '%s' "Elija 1, 2 o 3: "
        respuesta=""; IFS= read -r respuesta || { echo; echo "Entrada cerrada: no se cambió nada." >&2; exit 3; }
        case "$respuesta" in 1|2|3) MODO_INST="$respuesta"; break;; *) echo "Respuesta no válida: escriba solo 1, 2 o 3." >&2;; esac
      done
    else
      echo "Indique --modo 1|2|3 (no hay terminal para preguntar)." >&2; exit 2
    fi
  fi
else
  [ -z "$MODO_DADO" ] || echo "AVISO: --modo se ignora al reinstalar o actualizar: no se pregunta el modo ni se carga la demo."
fi
if [ "$MODO_INST" = 3 ] && [ -z "$RESTAURAR_BASE" ]; then
  # Modo 3: la demo completa la instala instalar-demo (misma lógica y mismas negativas, §7 de SPEC-DEMO-001). No admite datos del negocio.
  DEMO_ARGS=()
  i=0
  while [ $i -lt ${#OPCIONES_DADAS[@]} ]; do
    o="${OPCIONES_DADAS[$i]}"
    case "$o" in
      --modo) ;;
      --junto-a-otra-instalacion) DEMO_ARGS+=("$o");;
      --direccion|--puerto|--carpeta|--nombre-servicio|--base-datos|--mysql-puerto|--primera-pc-nombre|--primera-pc-tipo)
        case "$o" in --direccion) v="$DIRECCION";; --puerto) v="$PUERTO";; --carpeta) v="$CARPETA";; --nombre-servicio) v="$SERVICIO";; --base-datos) v="$BASE";;
                     --mysql-puerto) v="$MYSQL_PUERTO";; --primera-pc-nombre) v="$PC_NOMBRE";; *) v="$PC_TIPO";; esac
        DEMO_ARGS+=("$o" "$v");;
      --organizacion|--razon-social|--identificador-fiscal|--zona-horaria|--precios-con-impuesto|--sucursal-nombre|--sucursal-codigo|--admin-nombre-acceso|--admin-nombre|--moneda)
        echo "El modo 3 trae su propia organización: no admite $o (datos del negocio)." >&2; exit 2;;
      *) echo "El modo 3 no admite $o." >&2; exit 2;;
    esac
    i=$((i+1))
  done
  [ -f "$PAQUETE/demo/instalar-demo.sh" ] && [ -f "$PAQUETE/demo/demo.sql.gz" ] || { echo "ERROR: este paquete no trae la demo (carpeta demo/). No se cambió nada." >&2; exit 3; }
  exec "$PAQUETE/demo/instalar-demo.sh" "${DEMO_ARGS[@]}"
fi
exigir_negocio
BASE_VACIA_VERIFICADA=0; SAT_FALLO=0; SAT_DESTINO=""

# IT-155 (A6): al reinstalar, actualizar o recuperar, la base y su MySQL deben ser los guardados por la instalación. Una opción omitida toma su
# valor de omisión y, si no es el guardado, se prepararía otra base (vacía) con la misma carpeta. Se niega antes de cambiar nada.
PARAMETROS_GUARDADOS="$CARPETA/configuracion/parametros-instalacion.env"
if [ "$MODO" != nueva ] && [ -f "$PARAMETROS_GUARDADOS" ]; then
  for par in BASE:--base-datos MYSQL_MODO:--mysql MYSQL_ANF:--mysql-anfitrion MYSQL_PUERTO:--mysql-puerto SERVICIO:--nombre-servicio; do
    clave="${par%%:*}"; guardado="$(sed -n "s/^$clave=//p" "$PARAMETROS_GUARDADOS" | head -1)"
    [ -z "$guardado" ] || [ "$guardado" = "${!clave}" ] \
      || die "${par#*:} vale '${!clave}' (dado u omitido) pero esta instalación usa '$guardado' ($PARAMETROS_GUARDADOS). Repita con ${par#*:} $guardado; no se cambió nada."
  done
fi
# DEC-209 (R5): al reinstalar, actualizar o recuperar se conservan el puerto y las opciones de respaldo instalados; antes de cambiar nada.
if [ "$MODO" != nueva ]; then
  conservar_opciones "$PARAMETROS_GUARDADOS"
  RESP_DESTINO="${RESP_DESTINO%/}"
fi
# ¿La versión instalada era de una sola cuenta? Sin migrar.env lo era; pero esta ejecución crea migrar.env, y si la actualización falla y se restaura, el
# archivo se queda. Por eso, antes de crearlo se deja la marca secretos/una-cuenta, que se conserva al restaurar y se borra solo cuando una
# actualización (o la misma versión) termina bien. Era de una sola cuenta si no hay migrar.env o si existe la marca. Una instalación nueva nunca la deja.
UNA_CUENTA_MARCA="$CARPETA/secretos/una-cuenta"
ERA_UNA_CUENTA=0
if [ "$MODO" = actualizar ]; then
  if [ ! -f "$CARPETA/secretos/migrar.env" ]; then
    [ -d "$CARPETA/secretos" ] && { : > "$UNA_CUENTA_MARCA"; chmod 600 "$UNA_CUENTA_MARCA"; sync "$UNA_CUENTA_MARCA" 2> /dev/null || true; }
    ERA_UNA_CUENTA=1
  elif [ -e "$UNA_CUENTA_MARCA" ]; then ERA_UNA_CUENTA=1; fi
elif [ "$MODO" = recuperar ]; then
  # La marca una-cuenta se escribió antes de crear migrar.env y solo la borra una actualización que termina bien.
  if [ -e "$UNA_CUENTA_MARCA" ] || [ ! -f "$CARPETA/secretos/migrar.env" ]; then ERA_UNA_CUENTA=1; fi
fi

# DEC-143: el prefijo de los folios lleva el código de la sucursal (S1V-000001), así que un código NUEVO mide 7 letras o números como máximo.
# Una instalación anterior conserva el suyo aunque sea más largo: el servidor le crea las series que falten sin renumerar nada.
# IT-155 (A4): restaurar (--restaurar-base) reinstala una sucursal que ya existía con el código de su respaldo, aunque sea más largo.
if [ "$MODO" = nueva ] && [ -z "$RESTAURAR_BASE" ]; then
  [[ "$SUC_CODIGO" =~ ^[A-Za-z0-9]{1,7}$ ]] || die "--sucursal-codigo: de 1 a 7 letras o números, sin espacios ni signos (el prefijo de los folios lo lleva)."
fi

# Destino del respaldo (SPEC-INS-001 §2.1): debe existir, admitir escritura y estar en OTRO volumen que los datos.
# Un destino conservado (omitido al actualizar) que hoy no cumple no detiene la actualización ni la recuperación: se conserva y se avisa; el respaldo
# diario lo rechaza mientras siga así.
destino_no_apto() {  # mensaje
  [ "$MODO" != nueva ] && [ "$RESP_DESTINO_DADO" = 0 ] || die "$1"
  echo "AVISO: $1 Se conserva el destino instalado; corríjalo, porque el respaldo programado fallará." >&2
}
if [ -n "$RESP_DESTINO" ]; then
  ancestro="$CARPETA"; while [ ! -e "$ancestro" ]; do ancestro="$(dirname "$ancestro")"; done
  if [ ! -d "$RESP_DESTINO" ]; then destino_no_apto "--respaldo-destino: $RESP_DESTINO no existe. Monte primero el disco o el recurso de red."
  elif [ ! -w "$RESP_DESTINO" ]; then destino_no_apto "--respaldo-destino: no se puede escribir en $RESP_DESTINO."
  elif mismo_volumen "$RESP_DESTINO" "$ancestro"; then
    destino_no_apto "--respaldo-destino: $RESP_DESTINO está en el mismo volumen que los datos ($CARPETA). Un respaldo ahí no protege contra la falla del disco: use otra unidad, un disco externo o un recurso de red (DEC-121)."
  fi
fi

# Puerto: debe estar libre, salvo que ya lo use este mismo servicio.
if puerto_ocupado "$PUERTO" && ! { systemctl is-active --quiet "$UNIDAD" 2>/dev/null && grep -qs "ASPNETCORE_URLS=.*:$PUERTO\$" "$ARCHIVO_ENTORNO" 2>/dev/null; }; then
  die "El puerto $PUERTO está ocupado por otro programa. Elija otro con --puerto."
fi

# Autoridad local (DEC-212, N-03): si ya existe y no admite alguna dirección dada, se niega antes de cambiar nada. Nunca se reemplaza sola.
NOMBRES_CA="$PKI/autoridad-local.nombres"
if [ "$RENOVAR_AUTORIDAD" = 0 ] && [ -s "$CA_CRT" ] && [ -s "$NOMBRES_CA" ] && ! faltan_ca="$(autoridad_admite "$NOMBRES_CA" "${HOSTS_VERIFICACION[@]}")"; then
  die "N-03 (DEC-212): la autoridad local de esta instalación no admite $(printf '%s' "$faltan_ca" | tr '\n' ' ')(admite: $(tr '\n' ' ' < "$NOMBRES_CA")). No se cambió nada. Use las direcciones de siempre o repita con --renovar-autoridad; con ella hay que volver a correr confiar-pc en cada PC (ver LEEME, «Autoridad local y sus nombres»)."
fi

# ---------------------------------------------------------------- base elegida en una instalación nueva (SPEC-INS-001 §5.1, D-23)
# Restaurar ya exige base vacía; actualizar y reinstalar (con la configuración guardada de esta carpeta para esa base y sucursal) no cambian.
COMPROBAR_BASE=0; DESTINO_CONOCIDO=0
if [ "$MODO" = nueva ] && { [ -z "$RESTAURAR_BASE" ] || [ "$MODO_INST" = 3 ]; }; then   # el modo 3 (demo) también comprueba que la base esté vacía
  COMPROBAR_BASE=1
  if destino_guardado "$PARAMETROS_GUARDADOS" "$BASE" "$MYSQL_MODO" "$MYSQL_ANF" "$MYSQL_PUERTO"; then
    DESTINO_CONOCIDO=1
    # El modo 3 (demo) nunca se salta la comprobación: solo va sobre base vacía, aunque una instalación previa fallada dejara la configuración guardada.
    [ "$MODO_INST" = 3 ] || ! sucursal_guardada "$PARAMETROS_GUARDADOS" "$SUC_CODIGO" "$FISCAL" || COMPROBAR_BASE=0
  fi
fi
comprobar_base_elegida() {  # CNF CLIENTE: sigue o termina con la negativa; no cambia nada
  local estado sin_cambios="No se cambió nada en la base ni en sus cuentas."
  estado="$(clasificar_base "$1" "$2" "$BASE" "$SUC_CODIGO" "$FISCAL")"
  # Estructura sin sucursales: solo es propia si es el resto de una instalación de esta carpeta sobre esta base que falló a medias.
  if [ "$estado" = sin_sucursal ]; then if [ "$DESTINO_CONOCIDO" = 1 ]; then estado=vacia; else estado=otra_sucursal; fi; fi
  # DEC-257: el modo 3 (demo) solo va sobre base vacía; cualquier otra cosa se niega con código 3 sin cambiar nada.
  if [ "${MODO_INST:-}" = 3 ] && [ "$estado" != vacia ]; then
    registrar "ERROR: modo 3: la base '$BASE' no está vacía (estado: $estado)"
    echo "ERROR: el modo 3 (demostración) solo se instala sobre una base vacía y la base '$BASE' tiene datos (o no se pudo comprobar). $sin_cambios" >&2; exit 3
  fi
  case "$estado" in
    vacia) ;;
    ajena) die "SPEC-INS-001 §5.1: la base '$BASE' tiene datos de otra aplicación; no se instala sobre ella. $sin_cambios Elija una base vacía con --base-datos." ;;
    otra_sucursal) die "SPEC-INS-001 §5.1: la base '$BASE' tiene datos de otra sucursal (no coinciden el código '$SUC_CODIGO' y el identificador fiscal); no se instala sobre ella. $sin_cambios Elija una base vacía con --base-datos." ;;
    misma_sucursal)
      [ "$CONFIRMO_BASE" = 1 ] || die "SPEC-INS-001 §5.1: la base '$BASE' ya tiene datos de esta sucursal (código '$SUC_CODIGO' y mismo identificador fiscal). $sin_cambios Si es la base correcta, repita con --confirmo-base-con-datos."
      info "AVISO: la base '$BASE' ya tiene datos de esta sucursal; se instala sobre ellos porque se dio --confirmo-base-con-datos." ;;
    *) die "SPEC-INS-001 §5.1: no se pudo comprobar qué tiene la base '$BASE' (error de conexión o una cuenta sin permiso para ver todo su contenido). $sin_cambios Use una cuenta administradora: --mysql-admin-usuario y PLATAFORMA_MYSQL_ADMIN_CONTRASENA." ;;
  esac
}
# En un MySQL existente se comprueba aquí, antes de crear nada. El que instala este guion se comprueba al arrancarlo, antes de preparar la base.
if [ "$COMPROBAR_BASE" = 1 ] && [ "$MYSQL_MODO" = existente ]; then
  TMP_CLASE="$(mktemp -d)"; chmod 700 "$TMP_CLASE"; atrapar_senales; trap 'rm -rf "$TMP_CLASE"' EXIT
  if [ -n "$MYSQL_ADMIN_USU" ] && [ -n "${PLATAFORMA_MYSQL_ADMIN_CONTRASENA:-}" ]; then
    usuario_clase="$MYSQL_ADMIN_USU"; clave_clase="$PLATAFORMA_MYSQL_ADMIN_CONTRASENA"
  elif [ -s "$SEC/mysql-migracion.clave" ]; then usuario_clase="$MIG_USUARIO"; clave_clase="$(cat "$SEC/mysql-migracion.clave")"
  else die "SPEC-INS-001 §5.1: para comprobar qué tiene la base '$BASE' antes de instalar use --mysql-admin-usuario y la variable PLATAFORMA_MYSQL_ADMIN_CONTRASENA (no se guarda). No se cambió nada."; fi
  ( umask 077; printf '[client]\nhost=%s\nport=%s\nuser=%s\npassword=%s\n' "$MYSQL_ANF" "$MYSQL_PUERTO" "$usuario_clase" "$clave_clase" > "$TMP_CLASE/clase.cnf" )
  comprobar_base_elegida "$TMP_CLASE/clase.cnf" "$(command -v mysql)"
  rm -rf "$TMP_CLASE"; trap - EXIT; unset clave_clase
fi

mkdir -p "$CARPETA"; chmod 755 "$CARPETA"
mkdir -p "$SEC" "$PKI" "$CONF" "$RESP" "$CARPETA/registro" "$CARPETA/datos" "$CARPETA/archivos"
chmod 700 "$SEC" "$CONF" "$RESP"
chmod 750 "$CARPETA/registro"   # DEC-212 (N-02, paridad con Windows): el registro de instalación solo lo lee el administrador
ARCHIVO_REGISTRO="$CARPETA/registro/instalacion.log"
info "Instalación $MODO de la versión $VERSION en $CARPETA (servicio $SERVICIO)"

getent passwd "$SERVICIO" > /dev/null || useradd --system --no-create-home --home-dir /nonexistent --shell /usr/sbin/nologin "$SERVICIO"
chown root:"$SERVICIO" "$PKI"; chmod 750 "$PKI"
# Los archivos adjuntos (core_archivo) viven fuera de "servidor", que cambia en cada actualización; el respaldo los incluye.
chown -R "$SERVICIO":"$SERVICIO" "$CARPETA/archivos"; chmod 750 "$CARPETA/archivos"

# IT-725: la llave privada del enlace con el central vive en una carpeta propia, fuera de "servidor" (que es de root, no la puede escribir el
# servicio y cada actualización la mueve a "previa"). Carpeta aparte de "archivos" (adjuntos): otro propósito, otro permiso (700) y no se sirve ni se
# comparte. El respaldo no la incluye todavía (pendiente anotado en el LEEME). La actualización y la vuelta atrás no la tocan; desinstalar
# conservando datos la conserva, y --borrar-todo la borra con la carpeta.
CARPETA_LLAVE_ENLACE="$CARPETA/enlace"; ARCHIVO_LLAVE_ENLACE="$CARPETA_LLAVE_ENLACE/enlace-central.key"
install -d -m 700 -o "$SERVICIO" -g "$SERVICIO" "$CARPETA_LLAVE_ENLACE"
chown "$SERVICIO":"$SERVICIO" "$CARPETA_LLAVE_ENLACE"; chmod 700 "$CARPETA_LLAVE_ENLACE"
# Instalación anterior a IT-725: si la llave quedó en la ruta vieja, pasa a la nueva ANTES de que la actualización mueva "servidor" a "previa".
# Seguridad: "enlace/" es del servicio, que podría plantar enlaces simbólicos; root NUNCA escribe ahí. La copia la hace el propio servicio
# (runuser) con noclobber, que se niega ante cualquier archivo o enlace ya presente; el origen debe ser un archivo regular, no un enlace.
LLAVE_ENLACE_VIEJA="$CARPETA/servidor/datos/enlace-central.key"
if [ -L "$LLAVE_ENLACE_VIEJA" ] || { [ -e "$LLAVE_ENLACE_VIEJA" ] && [ ! -f "$LLAVE_ENLACE_VIEJA" ]; }; then
  die "La llave del enlace en $LLAVE_ENLACE_VIEJA no es un archivo regular (¿enlace simbólico?). No se tocó; revísela a mano."
elif [ -f "$LLAVE_ENLACE_VIEJA" ]; then
  if [ ! -e "$ARCHIVO_LLAVE_ENLACE" ] && [ ! -L "$ARCHIVO_LLAVE_ENLACE" ]; then
    runuser -u "$SERVICIO" -- sh -c 'umask 077; set -C; cat > "$1.nuevo" && chmod 600 "$1.nuevo" && mv -T "$1.nuevo" "$1"' _ "$ARCHIVO_LLAVE_ENLACE" < "$LLAVE_ENLACE_VIEJA" \
      || die "No se pudo mover la llave del enlace a $ARCHIVO_LLAVE_ENLACE (¿hay un archivo o enlace plantado en $CARPETA_LLAVE_ENLACE?)."
    rm -f "$LLAVE_ENLACE_VIEJA"
    info "La llave del enlace con el central pasó de $LLAVE_ENLACE_VIEJA a $ARCHIVO_LLAVE_ENLACE."
  else
    # Carpeta de root que respaldo.sh no copia (solo copia secretos, pki, configuracion y archivos): la llave vieja no debe entrar al respaldo.
    install -d -m 700 -o root -g root "$CARPETA/enlace-previo"
    mv -f "$LLAVE_ENLACE_VIEJA" "$CARPETA/enlace-previo/enlace-central.key.vieja" && chown root:root "$CARPETA/enlace-previo/enlace-central.key.vieja" && chmod 600 "$CARPETA/enlace-previo/enlace-central.key.vieja"
    info "Ya había una llave del enlace en $ARCHIVO_LLAVE_ENLACE: se conserva esa. La de la ruta vieja se guardó en $CARPETA/enlace-previo/enlace-central.key.vieja (no se borró)."
  fi
fi

# ---------------------------------------------------------------- secretos (nunca en el paquete ni en el repositorio)
secreto() {  # archivo longitud -> imprime el valor; lo crea (600) si no existe
  if [ ! -s "$SEC/$1" ]; then ( umask 077; aleatorio "$2" > "$SEC/$1" ); fi
  chmod 600 "$SEC/$1"
  cat "$SEC/$1"
}
APP_CLAVE="$(secreto mysql-aplicacion.clave 32)"
MIG_CLAVE="$(secreto mysql-migracion.clave 32)"
PFX_CLAVE="$(secreto certificado.clave 32)"

# Llave maestra de los secretos que viven cifrados en la base (SPEC-FIS-001 §6.1 punto 14, C3): 32 bytes al azar fuera de la base. Solo la lee el servicio (modo 600); la carpeta de
# secretos le deja pasar hasta ella, sin listar, y los demás archivos siguen siendo solo de root. Nunca se reemplaza: sin la anterior, lo cifrado ya no abre. Entra en el respaldo cifrado.
LLAVE_MAESTRA="$SEC/datos-protegidos.clave"
if [ ! -e "$LLAVE_MAESTRA" ]; then ( umask 077; head -c 32 /dev/urandom > "$LLAVE_MAESTRA.nueva" ); mv -f "$LLAVE_MAESTRA.nueva" "$LLAVE_MAESTRA"; fi
[ "$(stat -c %s "$LLAVE_MAESTRA")" = 32 ] || die "La llave maestra $LLAVE_MAESTRA no mide 32 bytes. No se reemplaza sola: recupérela de un respaldo."
chown "$SERVICIO":"$SERVICIO" "$LLAVE_MAESTRA"; chmod 600 "$LLAVE_MAESTRA"
chown root:"$SERVICIO" "$SEC"; chmod 710 "$SEC"

# ---------------------------------------------------------------- MySQL
TMP_MYSQL="$(mktemp -d)"; chmod 700 "$TMP_MYSQL"
BASE_CARGADA=0
# Al salir, también por una señal del sistema: ver salida_del_instalador (lib/comun.sh).
atrapar_senales
trap salida_del_instalador EXIT
MY_ADMIN="$TMP_MYSQL/admin.cnf"; MY_APP="$TMP_MYSQL/aplicacion.cnf"; MY_MIG="$TMP_MYSQL/migracion.cnf"
( umask 077
  printf '[client]\nhost=%s\nport=%s\nuser=%s\npassword=%s\n' "$MYSQL_ANF" "$MYSQL_PUERTO" "$APP_USUARIO" "$APP_CLAVE" > "$MY_APP" )
( umask 077
  printf '[client]\nhost=%s\nport=%s\nuser=%s\npassword=%s\n' "$MYSQL_ANF" "$MYSQL_PUERTO" "$MIG_USUARIO" "$MIG_CLAVE" > "$MY_MIG" )
mysql_app() { "$CLIENTE_MYSQL" --defaults-extra-file="$MY_APP" --default-character-set=utf8mb4 "$@"; }
mysql_mig() { "$CLIENTE_MYSQL" --defaults-extra-file="$MY_MIG" --default-character-set=utf8mb4 "$@"; }
mysql_admin() { "$CLIENTE_MYSQL" --defaults-extra-file="$MY_ADMIN" --default-character-set=utf8mb4 "$@"; }
CLIENTE_MYSQL="$(command -v mysql || true)"; DUMP_MYSQL="$(command -v mysqldump || true)"

esperar_mysql() {  # comando de prueba, segundos
  local i; for i in $(seq 1 "$2"); do "${@:1:1}" "${@:3}" > /dev/null 2>&1 && return 0; sleep 1; done; return 1
}

instalar_mysql_local() {
  local faltan mdir="$CARPETA/mysql" ddir="$CARPETA/datos/mysql" err="$CARPETA/datos/mysql-error.log" sock clave_root
  sock="$ddir/mysql.sock"
  clave_root="$(secreto mysql-administrador.clave 32)"
  if [ ! -x "$mdir/bin/mysqld" ]; then
    local linea archivo url suma origen
    linea="$(descarga mysql-linux "$PAQUETE/descargas.txt")"; IFS='|' read -r archivo url suma <<< "$linea"
    if [ -n "$PAQUETE_MYSQL" ]; then origen="$PAQUETE_MYSQL"; [ -f "$origen" ] || die "No existe $PAQUETE_MYSQL"
    else
      origen="$CARPETA/descargas/$archivo"; mkdir -p "$CARPETA/descargas"
      [ -f "$origen" ] || { info "Descargando MySQL ($archivo)..."; curl -fsSL --retry 4 --retry-delay 5 --retry-all-errors -o "$origen.parcial" "$url" || die "No se pudo descargar MySQL. Sin internet, use --paquete-mysql con el archivo $archivo."; mv "$origen.parcial" "$origen"; }
    fi
    verificar_suma "$origen" "$suma"
    info "Instalando MySQL en $mdir"
    rm -rf "$mdir.parcial"; mkdir -p "$mdir.parcial"; tar -xJf "$origen" -C "$mdir.parcial" --strip-components=1; mv "$mdir.parcial" "$mdir"
  fi
  faltan="$(bibliotecas_faltantes "$mdir")"
  if [ -n "$faltan" ]; then
    die "A MySQL le faltan bibliotecas del sistema: $faltan. El instalador no instala paquetes del sistema. En Ubuntu 24.04 o más nuevo: apt-get install -y libaio1t64 libnuma1; en Ubuntu 22.04: apt-get install -y libaio1 libnuma1. Después repita la instalación: el enlace libaio.so.1 -> libaio.so.1t64 lo crea el instalador."
  fi
  getent passwd "$DB_SISTEMA" > /dev/null || useradd --system --no-create-home --home-dir /nonexistent --shell /usr/sbin/nologin "$DB_SISTEMA"
  local cnf
  cnf="[mysqld]
basedir=$mdir
datadir=$ddir
socket=$sock
pid-file=$ddir/mysql.pid
log-error=$err
port=$MYSQL_PUERTO
bind-address=127.0.0.1
mysqlx=OFF
character-set-server=utf8mb4"
  escribir_si_cambia "$mdir/my.cnf" 644 root:root "$cnf" || true
  touch "$err"; chown "$DB_SISTEMA" "$err"; chmod 640 "$err"
  chown root:"$DB_SISTEMA" "$CARPETA/datos"; chmod 750 "$CARPETA/datos"
  # IN-4: la marca existe desde antes de inicializar hasta que la cuenta administradora queda protegida. Mientras existe, la base de la
  # plataforma no se ha creado: si una corrida se cortó en ese tramo, la carpeta de datos (a medias o sin proteger) se rehace.
  local nuevo=0 pendiente="$CARPETA/datos/mysql-sin-proteger"
  if [ -e "$pendiente" ]; then
    # Revisión de IT-242: con la marca, la base de la plataforma aún no se creó. Si su carpeta ya existe, la marca no es de confiar: no se borra nada.
    [ ! -e "$ddir/$BASE" ] || die "IN-4: está la marca $pendiente pero MySQL ya tiene la base '$BASE' ($ddir/$BASE); no se rehace su carpeta de datos ni se borra nada. Ver LEEME, Recuperación."
    info "IN-4: una corrida anterior no terminó de inicializar MySQL; se rehace su carpeta de datos, que aún no tiene datos."
    systemctl stop "$UNIDAD_MYSQL" > /dev/null 2>&1 || true
    ! systemctl is-active --quiet "$UNIDAD_MYSQL" || die "IN-4: no se pudo detener MySQL para rehacer su carpeta de datos."
    rm -rf "$ddir"
  fi
  if [ ! -d "$ddir/mysql" ]; then
    info "Inicializando la base de datos de MySQL"
    : > "$pendiente"; sync "$pendiente" "$CARPETA/datos" 2> /dev/null || true
    rm -rf "$ddir"; mkdir -p "$ddir"; chown "$DB_SISTEMA" "$ddir"; chmod 750 "$ddir"
    runuser -u "$DB_SISTEMA" -- "$mdir/bin/mysqld" --defaults-file="$mdir/my.cnf" --initialize-insecure --user="$DB_SISTEMA" \
      || { tail -20 "$err" >&2; die "No se pudo inicializar MySQL."; }
    nuevo=1
  fi
  local unidad
  unidad="[Unit]
Description=MySQL de la plataforma ($SERVICIO)
After=network.target

[Service]
User=$DB_SISTEMA
ExecStart=$mdir/bin/mysqld --defaults-file=$mdir/my.cnf
Restart=on-failure
LimitNOFILE=65535
TimeoutSec=600
NoNewPrivileges=true
PrivateTmp=true

[Install]
WantedBy=multi-user.target"
  escribir_si_cambia "/etc/systemd/system/$UNIDAD_MYSQL" 644 root:root "$unidad" && systemctl daemon-reload
  systemctl enable "$UNIDAD_MYSQL" > /dev/null 2>&1
  systemctl is-active --quiet "$UNIDAD_MYSQL" || systemctl start "$UNIDAD_MYSQL"
  CLIENTE_MYSQL="$mdir/bin/mysql"; DUMP_MYSQL="$mdir/bin/mysqldump"
  # La contraseña de root va en un archivo, nunca como argumento (se vería en la lista de procesos).
  ( umask 077; printf '[client]\nsocket=%s\nuser=root\npassword=%s\n' "$sock" "$clave_root" > "$TMP_MYSQL/root-socket.cnf" )
  esperar_mysql "$mdir/bin/mysqladmin" 90 --socket="$sock" -uroot ping || esperar_mysql "$mdir/bin/mysqladmin" 5 --defaults-extra-file="$TMP_MYSQL/root-socket.cnf" ping \
    || { tail -20 "$err" >&2; die "MySQL no arrancó."; }
  if [ "$nuevo" = 1 ]; then
    "$CLIENTE_MYSQL" --socket="$sock" -uroot <<< "ALTER USER 'root'@'localhost' IDENTIFIED BY '$clave_root';" || die "No se pudo proteger la cuenta administradora de MySQL."
    rm -f "$pendiente" || die "IN-4: no se pudo quitar la marca $pendiente."
    sync "$CARPETA/datos" 2> /dev/null || true   # revisión de IT-242: el retiro de la marca también se baja al disco
  fi
  ( umask 077; printf '[client]\nsocket=%s\nuser=root\npassword=%s\n' "$sock" "$clave_root" > "$MY_ADMIN" )
}

preparar_base() {
  local anfitrion_usuario
  if mysql_mig -e "SELECT 1" "$BASE" > /dev/null 2>&1; then info "La base '$BASE' y sus dos cuentas ya existen."; return; fi
  if [ "$MYSQL_MODO" = existente ]; then
    [ -n "$MYSQL_ADMIN_USU" ] && [ -n "${PLATAFORMA_MYSQL_ADMIN_CONTRASENA:-}" ] \
      || die "Para preparar la base y sus dos cuentas (operar y migrar) en un MySQL existente, o para pasar una instalación de una sola cuenta a dos, use --mysql-admin-usuario y la variable PLATAFORMA_MYSQL_ADMIN_CONTRASENA (solo esta vez; no se guarda)."
    ( umask 077; printf '[client]\nhost=%s\nport=%s\nuser=%s\npassword=%s\n' "$MYSQL_ANF" "$MYSQL_PUERTO" "$MYSQL_ADMIN_USU" "$PLATAFORMA_MYSQL_ADMIN_CONTRASENA" > "$MY_ADMIN" )
  fi
  local intento
  for intento in 1 2 3 4 5 6 7 8 9 10; do mysql_admin -e "SELECT 1" > "$TMP_MYSQL/admin.txt" 2>&1 && break; sleep 3; done
  mysql_admin -e "SELECT 1" > "$TMP_MYSQL/admin.txt" 2>&1 || die "No se pudo conectar a MySQL como administrador: $(tail -2 "$TMP_MYSQL/admin.txt")"
  local version; version="$(mysql_admin -N -e 'SELECT VERSION()')"
  [[ "$version" == 8.4.* ]] || die "Se necesita MySQL 8.4; el servidor responde $version."
  anfitrion_usuario="${MYSQL_HOST_USU:-localhost 127.0.0.1}"
  # IT-093: a una cuenta que ya existe no se le cambia la contraseña (puede ser de otra sucursal en el mismo MySQL). Se comprueba antes de crear nada.
  local par cuenta rc
  for par in "$APP_USUARIO:$MY_APP" "$MIG_USUARIO:$MY_MIG"; do
    cuenta="${par%%:*}"; rc=0
    cuenta_utilizable "$MY_ADMIN" "$CLIENTE_MYSQL" "$cuenta" "${par#*:}" "$anfitrion_usuario" || rc=$?
    case "$rc" in
      0) ;;
      1) die "IT-093: la cuenta '$cuenta' ya existe en este MySQL y su contraseña no es la de esta instalación. No se cambió ni la cuenta ni la base. Ponga su contraseña en $SEC/ (ver LEEME, Recuperación) o, si ya nadie la usa, pida a quien administra MySQL que la borre, y repita." ;;
      *) die "IT-093: no se pudo comprobar si la cuenta '$cuenta' ya existe; no se cambió nada en MySQL." ;;
    esac
  done
  local en_permisos trasladar=""
  en_permisos="$(base_en_permisos "$MY_ADMIN" "$CLIENTE_MYSQL" "$BASE")" || die "IN-5: no se pudo leer partial_revokes de este MySQL; no se cambió nada."
  # IN-5: una cuenta de operar que ya existía (instalación de una sola cuenta) pasa lo que tiene al nombre escapado; una cuenta nueva no tiene nada.
  if [ "$en_permisos" != "$BASE" ] && mysql_app -e "SELECT 1" > /dev/null 2>&1; then
    trasladar="$(permisos_sin_escapar "$MY_APP" "$CLIENTE_MYSQL" "$BASE")" || die "IN-5: no se pudieron leer los privilegios de la cuenta de operar; no se cambió nada."
  fi
  info "Creando la base '$BASE' y las cuentas '$APP_USUARIO' (operar) y '$MIG_USUARIO' (migrar)"
  local sql; sql="$(sql_cuentas "$BASE" "$anfitrion_usuario" "$APP_USUARIO" "$APP_CLAVE" "$MIG_USUARIO" "$MIG_CLAVE" "$en_permisos" "$trasladar")"
  mysql_admin <<< "$sql" || die "No se pudo crear la base ni las cuentas de la aplicación."
  mysql_mig -e "SELECT 1" "$BASE" > /dev/null 2>&1 || die "La cuenta de migrar no puede conectarse a '$BASE'."
  # La cuenta de operar no recibe nada aquí: el comando "migrar" le concede sus privilegios tabla por tabla al terminar de migrar (IT-055).
}

if [ "$MYSQL_MODO" = instalar ]; then
  puerto_ocupado "$MYSQL_PUERTO" && ! systemctl is-active --quiet "$UNIDAD_MYSQL" 2>/dev/null && die "El puerto $MYSQL_PUERTO (MySQL) está ocupado. Use --mysql-puerto."
  enlazar_libaio
  instalar_mysql_local
  [ "$COMPROBAR_BASE" = 0 ] || comprobar_base_elegida "$MY_ADMIN" "$CLIENTE_MYSQL"
else
  [ -n "$CLIENTE_MYSQL" ] || die "Falta el cliente mysql."
fi
preparar_base

# ---------------------------------------------------------------- certificado local (ADR-016 §10)
emitir_certificado_servidor() {  # la emisión es la común (lib/comun.sh), la misma de la tarea diaria de renovación (DEC-314, ADR-018 decisión 9)
  emitir_certificado_servidor_comun "$PKI" "$SEC" "$CA_CRT" "$SAN_TEXTO" "${SAN_DNS[0]}" "$PFX_CLAVE" "$SERVICIO" 730 || return 1
  CERT_CAMBIO=1
}
CERT_CAMBIO=0; AUTORIDAD_SIN_LIMITE=0; AUTORIDAD_RENOVADA=0
if [ "$RED" = publico ]; then
  HUELLA_CA=""; VENCE_CA=""   # en publico no hay autoridad local
fi
# DEC-212 (N-03): la autoridad solo admite los nombres y rangos locales de la sucursal (nameConstraints crítica). Se crea si falta o si se pide
# con --renovar-autoridad; una autoridad creada antes (sin la lista de nombres) se conserva y se avisa: reemplazarla obliga a repetir confiar-pc.
if [ "$RED" = publico ]; then
  :   # el certificado público lo emite y lo renueva el emisor (más abajo, preparar_certificado_publico)
elif [ "$RENOVAR_AUTORIDAD" = 1 ] && [ -s "$CA_CRT" ]; then
  info "N-03: se reemplaza la autoridad local por --renovar-autoridad. Las PC dejan de confiar en el servidor hasta volver a correr confiar-pc."
  rm -f "$SEC/autoridad-local.key" "$SEC/autoridad-local.srl" "$CA_CRT" "$NOMBRES_CA"; AUTORIDAD_RENOVADA=1
fi
if [ "$RED" = publico ]; then
  :
elif [ ! -s "$SEC/autoridad-local.key" ] || [ ! -s "$CA_CRT" ]; then
  info "Creando la autoridad local de la sucursal (la llave no sale de este servidor; solo admite: $(nombres_autoridad "${HOSTS_VERIFICACION[@]}" | tr '\n' ' '))"
  nombres_autoridad "${HOSTS_VERIFICACION[@]}" > "$PKI/.autoridad.nombres"
  ( umask 077
    openssl genrsa -out "$SEC/autoridad-local.key" 3072 2> /dev/null
    openssl req -x509 -new -key "$SEC/autoridad-local.key" -sha256 -days 3650 -out "$CA_CRT" -subj "/CN=Autoridad local - $SUC_NOMBRE" \
      -addext "basicConstraints=critical,CA:true,pathlen:0" -addext "keyUsage=critical,keyCertSign,cRLSign" -addext "subjectKeyIdentifier=hash" \
      -addext "nameConstraints=$(restriccion_openssl < "$PKI/.autoridad.nombres")" ) || die "No se pudo crear la autoridad local."
  mv -f "$PKI/.autoridad.nombres" "$NOMBRES_CA"; chmod 644 "$CA_CRT" "$NOMBRES_CA"; rm -f "$PKI/servidor.pfx" "$PKI/servidor.crt"
elif [ ! -s "$NOMBRES_CA" ]; then
  AUTORIDAD_SIN_LIMITE=1
fi
if [ "$RED" = local ]; then
renovar=0
[ -s "$PKI/servidor.pfx" ] || renovar=1
[ "$(cat "$PKI/servidor.san" 2>/dev/null || true)" = "$SAN_TEXTO" ] || renovar=1
if [ "$renovar" = 0 ] && ! openssl x509 -in "$PKI/servidor.crt" -noout -checkend $((30*86400)) > /dev/null; then renovar=1; fi
if [ "$renovar" = 1 ]; then info "Emitiendo el certificado del servidor para: $SAN_TEXTO"; emitir_certificado_servidor; fi
HUELLA_CA="$(openssl x509 -in "$CA_CRT" -noout -fingerprint -sha256 | cut -d= -f2)"
VENCE_CERT="$(date -u -d "$(openssl x509 -in "$PKI/servidor.crt" -noout -enddate | cut -d= -f2)" +%F)"
VENCE_CA="$(date -u -d "$(openssl x509 -in "$CA_CRT" -noout -enddate | cut -d= -f2)" +%F)"
fi


# ---------------------------------------------------------------- publico: emisor de certificados, cortafuegos y conversión (IT-1268)
# Un Caddy aparte usa SOLO el puerto 80 (y solo mientras valida; sin proxy: Kestrel sirve el 443, ADR-018 decisión 12) para obtener y renovar el
# certificado público; una tarea de root lo convierte en pki/servidor.pfx, que el servidor toma sin reiniciar y entrega con su cadena completa.
USUARIO_EMISOR="$SERVICIO-emisor"; UNIDAD_EMISOR="$SERVICIO-emisor.service"; PUERTO_LOCAL_EMISOR=18443
abrir_publico() {  # ufw: cada rango al 443 y el 80 para el emisor; se anota para que desinstalar.sh cierre solo lo que se abrió
  local r reglas g pto srv zona z; reglas="$(ufw show added 2> /dev/null || true)"
  # IT-1268 (B2): al acortar --permitir-desde se QUITAN las reglas propias que ya no están en la lista (las anotadas en cortafuegos.abierto con este
  # servicio y este puerto, y que ufw muestra con el comentario del servicio); nunca las ajenas.
  if [ -f "$CONF/cortafuegos.abierto" ]; then
    while read -r g pto srv zona; do
      [ "$g" = ufwdesde ] && [ "$pto" = "$PUERTO" ] && [ "$srv" = "$SERVICIO" ] && [ -n "$zona" ] || continue
      grep -qxF "$zona" <<< "$LISTA_PERMITIDA" && continue
      z="${zona%/32}"; z="${z%/128}"   # ufw muestra una IP sola sin /32 ni /128
      if grep -qxF "ufw allow from $z to any port $PUERTO proto tcp comment '$SERVICIO'" <<< "$reglas"; then
        ufw delete allow from "$zona" to any port "$PUERTO" proto tcp > /dev/null || die "ufw no pudo quitar la regla de $zona al puerto $PUERTO."
        info "ufw: $zona ya no puede llegar al puerto $PUERTO (se quitó de la lista)."
      fi
      sed -i "\#^ufwdesde $PUERTO $SERVICIO $zona\$#d" "$CONF/cortafuegos.abierto"
    done < "$CONF/cortafuegos.abierto"
    reglas="$(ufw show added 2> /dev/null || true)"
  fi
  while IFS= read -r r; do
    [ -n "$r" ] || continue
    z="${r%/32}"; z="${z%/128}"
    if ! grep -qxF "ufw allow from $z to any port $PUERTO proto tcp comment '$SERVICIO'" <<< "$reglas"; then
      ufw allow from "$r" to any port "$PUERTO" proto tcp comment "$SERVICIO" > /dev/null || die "ufw no pudo permitir $r al puerto $PUERTO."
    fi
    grep -qxF "ufwdesde $PUERTO $SERVICIO $r" "$CONF/cortafuegos.abierto" 2> /dev/null || ( umask 077; printf 'ufwdesde %s %s %s\n' "$PUERTO" "$SERVICIO" "$r" >> "$CONF/cortafuegos.abierto" )
  done <<< "$LISTA_PERMITIDA"
  if ! grep -qxF "ufw allow 80/tcp comment '$SERVICIO'" <<< "$reglas"; then ufw allow 80/tcp comment "$SERVICIO" > /dev/null || die "ufw no pudo abrir el puerto 80 para el emisor de certificados."; fi
  anotar_puerto "ufw 80 $SERVICIO"
  info "ufw: el 443 solo para: $(tr '\n' ' ' <<< "$LISTA_PERMITIDA"); el 80, para el emisor de certificados."
}
localizar_caddy_emisor() {  # imprime la ruta del Caddy del emisor, con la suma comprobada
  local linea archivo url suma origen tmp bin="$CARPETA/emisor/caddy"
  [ -x "$bin" ] && { printf '%s' "$bin"; return 0; }
  linea="$(descarga caddy-linux "$PAQUETE/descargas.txt")"; IFS='|' read -r archivo url suma <<< "$linea"
  [ -n "$archivo" ] || die "Falta caddy-linux en descargas.txt."
  origen="$CARPETA/descargas/$archivo"; mkdir -p "$CARPETA/descargas"
  [ -f "$origen" ] || { info "Descargando Caddy ($archivo)..." >&2; curl -fsSL --retry 4 --retry-delay 5 --retry-all-errors -o "$origen.parcial" "$url" || die "No se pudo descargar Caddy."; mv "$origen.parcial" "$origen"; }
  verificar_suma "$origen" "$suma"
  tmp="$(mktemp -d)"; tar -xzf "$origen" -C "$tmp" caddy || die "El archivo de Caddy no trae el binario."
  install -m 755 -o root -g root "$tmp/caddy" "$bin"; rm -rf "$tmp"
  printf '%s' "$bin"
}
preparar_certificado_publico() {
  local bin caddyfile unidad temporizador conv recargar=0 i f hecho=0
  [ -z "$INSTALADO_VERSION" ] || [ "$RED_GUARDADA" = publico ] || { rm -f "$PKI/servidor.pfx" "$PKI/servidor.crt" "$PKI/servidor.san"; CERT_CAMBIO=1; }   # de local a público: el servidor no adopta en caliente uno que vence antes
  abrir_publico
  install -d -m 755 -o root -g root "$CARPETA/emisor"
  bin="$(localizar_caddy_emisor)" || die "No se pudo preparar el emisor de certificados (Caddy)."
  [ -x "$bin" ] || die "El Caddy del emisor no quedó instalado en $bin."
  getent passwd "$USUARIO_EMISOR" > /dev/null || useradd --system --no-create-home --home-dir /nonexistent --shell /usr/sbin/nologin "$USUARIO_EMISOR"
  install -d -m 755 -o root -g root "$CARPETA/emisor"
  install -d -m 700 -o "$USUARIO_EMISOR" -g "$USUARIO_EMISOR" "$CARPETA/emisor/datos" "$CARPETA/emisor/config"
  # El sitio de Caddy vive en un puerto local y solo en 127.0.0.1; el 80 es de otro sitio que responde 404 a todo menos a la validación.
  caddyfile="# Emisor de certificados de la sucursal (IT-1268). Lo escribe instalar.sh; no se edita a mano. Solo obtiene y renueva el certificado.
{
	admin off
	auto_https disable_redirects
	storage file_system $CARPETA/emisor/datos
	cert_issuer acme {
		$( [ -z "$ACME_URL" ] || echo "dir $ACME_URL" )
		$( [ -z "$ACME_RAIZ" ] || echo "trusted_roots $CARPETA/emisor/acme-raiz.pem" )
		email $CORREO_CERT
		disable_tlsalpn_challenge
	}
}
$DIRECCION:$PUERTO_LOCAL_EMISOR {
	bind 127.0.0.1
	respond 404
}
# El 80 lo escucha el emisor y a todo lo que no sea una validación responde 404 vacío: ni la aplicación ni la API. (Con el sitio solo en 127.0.0.1,
# el 80 también quedaba solo en 127.0.0.1 y la autoridad de certificados no podía validar.)
http://:80 {
	respond 404
}"
  # El emisor corre sin privilegios: su configuración y la raíz de su emisor van en su carpeta (la configuración de la instalación es solo de root).
  if [ -n "$ACME_RAIZ" ]; then
    [ "$ACME_RAIZ" = "$CARPETA/emisor/acme-raiz.pem" ] || { install -m 644 -o root -g root "$ACME_RAIZ" "$CARPETA/emisor/acme-raiz.pem" && ACME_RAIZ="$CARPETA/emisor/acme-raiz.pem"; recargar=1; }
  fi
  escribir_si_cambia "$CARPETA/emisor/emisor.Caddyfile" 644 root:root "$caddyfile" && recargar=1
  escribir_si_cambia "$CONF/emisor.conf" 600 root:root "SERVICIO=$(printf '%q' "$SERVICIO")
DOMINIO=$(printf '%q' "$DIRECCION")" || true
  unidad="[Unit]
Description=Emisor del certificado público de la sucursal ($SERVICIO)
After=network-online.target
Wants=network-online.target

[Service]
User=$USUARIO_EMISOR
Environment=XDG_DATA_HOME=$CARPETA/emisor/datos XDG_CONFIG_HOME=$CARPETA/emisor/config
ExecStart=$bin run --config $CARPETA/emisor/emisor.Caddyfile --adapter caddyfile
Restart=on-failure
RestartSec=10
AmbientCapabilities=CAP_NET_BIND_SERVICE
CapabilityBoundingSet=CAP_NET_BIND_SERVICE
NoNewPrivileges=true
PrivateTmp=true
ProtectHome=true
ProtectSystem=strict
ReadWritePaths=$CARPETA/emisor

[Install]
WantedBy=multi-user.target"
  escribir_si_cambia "/etc/systemd/system/$UNIDAD_EMISOR" 644 root:root "$unidad" && recargar=1
  # La conversión (root): el instalador la corre una vez y el temporizador cada hora.
  mkdir -p "$CARPETA/lib"; chmod 755 "$CARPETA/lib"
  for f in renovar-certificado-publico.sh lib/comun.sh; do
    if ! cmp -s "$PAQUETE/$f" "$CARPETA/$f" 2> /dev/null; then
      cp "$PAQUETE/$f" "$CARPETA/$f.nuevo"; chown root:root "$CARPETA/$f.nuevo"; chmod 700 "$CARPETA/$f.nuevo"; mv -f "$CARPETA/$f.nuevo" "$CARPETA/$f"
    fi
    chown root:root "$CARPETA/$f"; chmod 700 "$CARPETA/$f"
  done
  conv="[Unit]
Description=Conversión del certificado público al servidor.pfx de la sucursal ($SERVICIO)

[Service]
Type=oneshot
User=root
ExecStart=$CARPETA/renovar-certificado-publico.sh
Nice=10
IOSchedulingClass=idle"
  temporizador="[Unit]
Description=Conversión horaria del certificado público de la sucursal ($SERVICIO)

[Timer]
OnCalendar=hourly
RandomizedDelaySec=300
Persistent=true

[Install]
WantedBy=timers.target"
  escribir_si_cambia "/etc/systemd/system/$SERVICIO-certificado-publico.service" 644 root:root "$conv" && recargar=1
  escribir_si_cambia "/etc/systemd/system/$SERVICIO-certificado-publico.timer" 644 root:root "$temporizador" && recargar=1
  [ "$recargar" = 0 ] || systemctl daemon-reload
  systemctl enable "$UNIDAD_EMISOR" > /dev/null 2>&1
  if systemctl is-active --quiet "$UNIDAD_EMISOR"; then [ "$recargar" = 0 ] || systemctl restart "$UNIDAD_EMISOR"; else systemctl start "$UNIDAD_EMISOR"; fi
  # Primera emisión (o certificado ausente): Kestrel necesita el PFX para arrancar. Se espera al emisor y se convierte.
  if [ ! -s "$PKI/servidor.pfx" ]; then
    info "Pidiendo el certificado público de $DIRECCION (el emisor usa el puerto 80; puede tardar un par de minutos)"
    for i in $(seq 1 90); do
      if "$CARPETA/renovar-certificado-publico.sh" > /dev/null 2>&1; then hecho=1; break; fi
      systemctl is-active --quiet "$UNIDAD_EMISOR" || { sleep 2; continue; }
      sleep 2
    done
    if [ "$hecho" = 0 ]; then
      journalctl -u "$UNIDAD_EMISOR" -n 25 --no-pager >&2 || true
      die "No se obtuvo el certificado público de $DIRECCION en 3 minutos. Revise que el DNS apunte a este equipo, que el puerto 80 llegue desde internet (cortafuegos del proveedor) y los límites de la autoridad de certificados; el registro del emisor está arriba. Repita el instalador cuando esté corregido."
    fi
    CERT_CAMBIO=1
  else
    "$CARPETA/renovar-certificado-publico.sh" > /dev/null 2>&1 || info "AVISO: la conversión del certificado público no adoptó uno nuevo (ver $CARPETA/registro/renovar-certificado.log)."
  fi
  systemctl enable "$SERVICIO-certificado-publico.timer" > /dev/null 2>&1
  systemctl is-active --quiet "$SERVICIO-certificado-publico.timer" || systemctl start "$SERVICIO-certificado-publico.timer"
  VENCE_CERT="$(date -u -d "$(openssl x509 -in "$PKI/servidor.crt" -noout -enddate | cut -d= -f2)" +%F)"
  info "Certificado público vigente hasta el $VENCE_CERT; el emisor lo renueva solo y la tarea horaria lo convierte para el servidor."
}
quitar_emisor_publico() {  # al volver a local (--cambiar-red): el emisor y la tarea ya no hacen falta; las reglas de ufw se dejan (más estrictas) y se avisa
  local u
  for u in "$UNIDAD_EMISOR" "$SERVICIO-certificado-publico.timer" "$SERVICIO-certificado-publico.service"; do systemctl disable --now "$u" 2> /dev/null || true; done
}

# ---------------------------------------------------------------- cortafuegos: solo el puerto elegido
# IT-496: solo se anota lo que abre este instalador (gestor puerto servicio [zona]); desinstalar.sh no cierra nada que no esté anotado.
anotar_puerto() {
  grep -qxF "$1" "$CONF/cortafuegos.abierto" 2> /dev/null || ( umask 077; printf '%s\n' "$1" >> "$CONF/cortafuegos.abierto" )
}
abrir_puerto() {
  local reglas regla zona ajena
  if command -v ufw > /dev/null && ufw status 2>/dev/null | grep -q '^Status: active'; then
    reglas="$(ufw show added 2> /dev/null)" || { ufw allow "$PUERTO/tcp" comment "$SERVICIO" > /dev/null && info "ufw: puerto $PUERTO abierto."; return; }
    regla="$(grep -E "^ufw allow $PUERTO/tcp( |\$)" <<< "$reglas" || true)"
    # IT-504: un limit, deny o reject del mismo puerto lo puso otro; "ufw allow" lo reemplazaría y al desinstalar se perdería.
    ajena="$(grep -E "^ufw (limit|deny|reject)( log(-all)?)? $PUERTO(/tcp)?( |\$)" <<< "$reglas" || true)"
    if [ -z "$regla" ] && [ -n "$ajena" ]; then
      info "AVISO: ufw ya tiene una regla limit, deny o reject para el puerto $PUERTO; no se cambió. Si las demás PC no llegan al servidor, revísela con ufw status."
    elif [ -z "$regla" ]; then
      ufw allow "$PUERTO/tcp" comment "$SERVICIO" > /dev/null && anotar_puerto "ufw $PUERTO $SERVICIO" && info "ufw: puerto $PUERTO abierto."
    elif [ "$regla" = "ufw allow $PUERTO/tcp comment '$SERVICIO'" ]; then
      anotar_puerto "ufw $PUERTO $SERVICIO"; info "ufw: puerto $PUERTO abierto."
    else
      info "ufw: el puerto $PUERTO ya estaba abierto por otra regla; no se cambió."
    fi
  elif command -v firewall-cmd > /dev/null && firewall-cmd --state > /dev/null 2>&1; then
    if firewall-cmd --permanent --query-port="$PUERTO/tcp" > /dev/null 2>&1; then
      firewall-cmd --reload > /dev/null && info "firewalld: el puerto $PUERTO ya estaba abierto."
    else
      zona="$(firewall-cmd --get-default-zone 2> /dev/null || true)"
      firewall-cmd --permanent --add-port="$PUERTO/tcp" > /dev/null && { [ -z "$zona" ] || anotar_puerto "firewalld $PUERTO $SERVICIO $zona"; } \
        && firewall-cmd --reload > /dev/null && info "firewalld: puerto $PUERTO abierto."
    fi
  else
    info "No hay un cortafuegos activo (ufw o firewalld); no se cambió nada."
  fi
}
if [ "$RED" = publico ]; then preparar_certificado_publico; else [ "$RED_GUARDADA" != publico ] || [ -z "$INSTALADO_VERSION" ] || quitar_emisor_publico; abrir_puerto; fi

# ---------------------------------------------------------------- clave pública de versiones del central (IT-516)
# Vive en pki/ (el respaldo y la restauración ya la llevan). La dada reemplaza; sin la opción se conserva la instalada.
ARCHIVO_PUBLICA_VERSIONES="$PKI/versiones-central.pub"
if [ "$CLAVE_VERSIONES_DADA" = 1 ]; then
  escribir_si_cambia "$ARCHIVO_PUBLICA_VERSIONES" 644 root:root "$CLAVE_VERSIONES" || true
elif [ -f "$ARCHIVO_PUBLICA_VERSIONES" ]; then
  CLAVE_VERSIONES="$(leer_clave_publica "$ARCHIVO_PUBLICA_VERSIONES")" \
    || die "La clave pública de versiones guardada ($ARCHIVO_PUBLICA_VERSIONES) está dañada. Repita con --clave-publica-versiones."
fi

# ---------------------------------------------------------------- configuración y servicio
CADENA="Server=$MYSQL_ANF;Port=$MYSQL_PUERTO;Database=$BASE;User ID=$APP_USUARIO;Password=$APP_CLAVE;"
escribir_entorno() {  # true|false: ejecutar las migraciones al arrancar (el instalador siempre pasa false)
  local contenido cambio=1
  contenido="ASPNETCORE_ENVIRONMENT=Production
ASPNETCORE_URLS=https://*:$PUERTO
DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1
Plataforma__BaseDatos__CadenaConexion=\"$CADENA\"
Plataforma__Migraciones__Ruta=$CARPETA/migraciones
Plataforma__Migraciones__EjecutarAlArrancar=$1
Plataforma__Https__Certificado=$PKI/servidor.pfx
Plataforma__Https__Contrasena=$PFX_CLAVE
Plataforma__Web__Ruta=$CARPETA/wwwroot
Plataforma__Archivos__Ruta=$CARPETA/archivos
Plataforma__Sincronizacion__ArchivoDeClaveDelEnlace=$ARCHIVO_LLAVE_ENLACE
Plataforma__Sincronizacion__AutoridadDelCentral=$PKI/autoridad-central.crt
Plataforma__Secretos__ArchivoDeLlave=$LLAVE_MAESTRA"
  [ -z "$CLAVE_VERSIONES" ] || contenido="$contenido
Plataforma__Sincronizacion__Versiones__ClavePublicaDeFirma=$CLAVE_VERSIONES"
  escribir_si_cambia "$ARCHIVO_ENTORNO" 600 root:root "$contenido" && cambio=0
  # La cadena de migrar NO va en el entorno del servicio: solo la cargan los comandos "migrar" y "primera-configuracion" (comando.sh).
  escribir_si_cambia "$SEC/migrar.env" 600 root:root "Plataforma__BaseDatos__CadenaConexionMigrar=\"Server=$MYSQL_ANF;Port=$MYSQL_PUERTO;Database=$BASE;User ID=$MIG_USUARIO;Password=$MIG_CLAVE;\"" && cambio=0
  return $cambio
}
escribir_unidad() {
  local despues="network.target"
  [ "$MYSQL_MODO" = instalar ] && despues="network.target $UNIDAD_MYSQL"
  local unidad="[Unit]
Description=Servidor de sucursal de la plataforma ($SERVICIO)
After=$despues
$( [ "$MYSQL_MODO" = instalar ] && echo "Requires=$UNIDAD_MYSQL" )

[Service]
User=$SERVICIO
WorkingDirectory=$CARPETA/servidor
EnvironmentFile=$ARCHIVO_ENTORNO
ExecStart=$SERVIDOR_BIN
Restart=on-failure
RestartSec=5
AmbientCapabilities=CAP_NET_BIND_SERVICE
NoNewPrivileges=true
PrivateTmp=true
ProtectHome=true

[Install]
WantedBy=multi-user.target"
  escribir_si_cambia "/etc/systemd/system/$UNIDAD" 644 root:root "$unidad" && systemctl daemon-reload && return 0
  return 1
}

comando_servidor() {  # el comando del servidor (codigo-primera-pc, desbloquear-usuario) con la configuración del servicio
  local contenido="#!/usr/bin/env bash
# Corre un comando del servidor con la configuración del servicio. Uso: sudo $CARPETA/comando.sh codigo-primera-pc --nombre ... (ver LEEME)
set -euo pipefail
[ \"\$(id -u)\" -eq 0 ] || { echo 'Use sudo.' >&2; exit 1; }
set -a; . \"$ARCHIVO_ENTORNO\"
case \"\${1:-}\" in migrar|primera-configuracion) . \"$SEC/migrar.env\";; esac
set +a
cd \"$CARPETA/servidor\"
exec runuser -u $SERVICIO -- \"$SERVIDOR_BIN\" \"\$@\""
  escribir_si_cambia "$CARPETA/comando.sh" 700 root:root "$contenido" || true
}

# ---------------------------------------------------------------- verificación (§5)
curl_ca() {
  if [ "$RED" = publico ]; then curl -fsS --max-time 10 ${ACME_RAIZ:+--cacert "$ACME_RAIZ"} "$@"; else curl -fsS --max-time 10 --cacert "$CA_CRT" "$@"; fi
}
esperar_salud() {  # segundos
  local i salud h_local=localhost
  [ "$RED" != publico ] || h_local="$DIRECCION"   # el certificado público lleva solo el dominio, no «localhost»
  for i in $(seq 1 "$1"); do
    # Un servidor que se cae al arrancar (migración rota, configuración mala) y se reinicia varias veces no se espera más.
    [ "$(systemctl show -p NRestarts --value "$UNIDAD" 2>/dev/null || echo 0)" -ge 2 ] && return 1
    systemctl is-active --quiet "$UNIDAD" || { sleep 1; continue; }
    salud="$(curl_ca --connect-to "$h_local:$PUERTO:127.0.0.1:$PUERTO" "https://$h_local:$PUERTO/api/v1/core/salud" 2>/dev/null || true)"
    printf '%s' "$salud" | grep -q '"estado":"ok"' && return 0
    sleep 1
  done
  return 1
}
verificar_instalacion() {
  local h h_local=localhost
  [ "$RED" != publico ] || h_local="$DIRECCION"
  esperar_salud 60 || { journalctl -u "$UNIDAD" -n 30 --no-pager >&2 || true; return 1; }
  for h in "${HOSTS_VERIFICACION[@]}"; do
    curl_ca --connect-to "$h:$PUERTO:127.0.0.1:$PUERTO" "https://$h:$PUERTO/api/v1/core/salud" | grep -q '"estado":"ok"' || { echo "Salud no responde ok en $h (¿el certificado lleva ese nombre?)" >&2; return 1; }
    curl_ca --connect-to "$h:$PUERTO:127.0.0.1:$PUERTO" "https://$h:$PUERTO/" | grep -ci '<html' > /dev/null || { echo "La aplicación web no responde en $h" >&2; return 1; }
  done
  curl_ca --connect-to "$h_local:$PUERTO:127.0.0.1:$PUERTO" "https://$h_local:$PUERTO/una/ruta/de/la/aplicacion" | grep -ci '<html' > /dev/null || { echo "La aplicación web no cae a index.html" >&2; return 1; }
  systemctl is-enabled --quiet "$UNIDAD" || { echo "El servicio no está habilitado para arrancar con el sistema" >&2; return 1; }
  [ "$MYSQL_MODO" = existente ] || systemctl is-enabled --quiet "$UNIDAD_MYSQL" || { echo "MySQL no está habilitado para arrancar con el sistema" >&2; return 1; }
  return 0
}

# ---------------------------------------------------------------- despliegue de archivos
copiar_version() {  # deja el contenido del paquete en la carpeta; lo anterior queda en "previa"
  # Cada paso se comprueba: dentro de un "if" bash no aplica set -e, y una copia a medias debe llevar a la restauración (IT-155).
  # Orden: primero TODO lo anterior pasa a "previa" y después entra lo nuevo; así lo que no está en "previa" nunca se movió.
  local nuevo="$CARPETA/.nuevo" previa="$CARPETA/previa" x
  rm -rf "$nuevo" "$previa" && mkdir -p "$nuevo" "$previa" || return 1
  for x in servidor wwwroot migraciones; do cp -a "$PAQUETE/$x" "$nuevo/$x" || return 1; done
  for x in servidor wwwroot migraciones VERSION HUELLA; do if [ -e "$CARPETA/$x" ]; then mv "$CARPETA/$x" "$previa/$x" || return 1; fi; done
  for x in servidor wwwroot migraciones; do mv "$nuevo/$x" "$CARPETA/$x" || return 1; done
  rmdir "$nuevo" && chown -R root:root "$CARPETA/servidor" "$CARPETA/wwwroot" "$CARPETA/migraciones" && chmod 755 "$SERVIDOR_BIN"
}
anotar() {  # versión huella: primero la huella y al final la versión, cada una por archivo nuevo y mv (la versión anotada es la que manda)
  if [ -n "$2" ]; then printf '%s\n' "$2" > "$CARPETA/HUELLA.nueva" && mv -f "$CARPETA/HUELLA.nueva" "$CARPETA/HUELLA" || return 1
  else rm -f "$CARPETA/HUELLA"; fi
  printf '%s\n' "$1" > "$CARPETA/VERSION.nueva" && mv -f "$CARPETA/VERSION.nueva" "$CARPETA/VERSION" || return 1
  sync "$CARPETA/VERSION" 2> /dev/null || true
}
anotar_version() { anotar "$VERSION" "$HUELLA"; }
escribir_marca_actualizacion() {  # IT-155 (A1): después del respaldo previo y antes de mover nada
  ( umask 077; printf 'PREVIA=%s\nPREVIA_HUELLA=%s\nDESTINO=%s\nRESPALDO=%s\n' "$INSTALADO_VERSION" "$INSTALADO_HUELLA" "$VERSION" "$RESPALDO" > "$MARCA_ACTUALIZACION.nueva" )
  sync "$RESPALDO" "$MARCA_ACTUALIZACION.nueva" 2> /dev/null || true
  mv -f "$MARCA_ACTUALIZACION.nueva" "$MARCA_ACTUALIZACION"; sync "$CARPETA" 2> /dev/null || true
}

respaldar_base() {  # imprime la ruta del respaldo
  local destino="$RESP/$(date -u +%Y%m%d-%H%M%S)-v$INSTALADO_VERSION.sql.gz"
  volcar_base "$MY_MIG" "$DUMP_MYSQL" "$BASE" "$destino" || return 1
  printf '%s\n' "$destino"
}
restaurar_base() {  # ruta del respaldo
  cargar_base "$MY_MIG" "$CLIENTE_MYSQL" "$BASE" "$1"
}
# Tras restaurar la versión anterior, la cuenta de operar queda como esa versión la espera (IT-055):
#  - si era de una sola cuenta, recupera todo a nivel de base (la próxima actualización vuelve a converger);
#  - si ya era de dos, no se le da más: se converge con la versión restaurada (su comando "migrar" concede y quita según sus propias declaraciones).
# Un paso que falla es un error claro: nunca se sigue en silencio con privilegios que no son los de esa versión.
devolver_cuenta_unica() {
  local h sql="" en_permisos anfitrion_usuario="${MYSQL_HOST_USU:-localhost 127.0.0.1}"
  en_permisos="$(base_en_permisos "$MY_MIG" "$CLIENTE_MYSQL" "$BASE")" || die "Se restauró la versión $INSTALADO_VERSION pero no se pudo leer partial_revokes para devolver sus privilegios a la cuenta de operar; el servicio no se reinició. Ver LEEME, sección Recuperación."
  for h in $anfitrion_usuario; do sql="$sql GRANT ALL PRIVILEGES ON \`$en_permisos\`.* TO '$APP_USUARIO'@'$h';"; done
  mysql_mig <<< "$sql" || die "Se restauró la versión $INSTALADO_VERSION pero no se pudo devolver a la cuenta de operar los privilegios de una sola cuenta; el servicio no se reinició. Ver LEEME, sección Recuperación."
}
converger_cuentas_restauradas() {
  "$CARPETA/comando.sh" migrar > "$TMP_MYSQL/converger.txt" 2>&1 \
    || { tail -10 "$TMP_MYSQL/converger.txt" >&2; die "Se restauró la versión $INSTALADO_VERSION pero no se pudieron reajustar los privilegios de la cuenta de operar; el servicio no se reinició. Ver LEEME, sección Recuperación."; }
  registrar "privilegios reajustados con la versión restaurada"
}
restaurar_privilegios() { if [ "$ERA_UNA_CUENTA" = 1 ]; then devolver_cuenta_unica; else converger_cuentas_restauradas; fi; }
restaurar_archivos() {  # también tras una copia cortada (IT-155): lo que alcanzó a pasar a "previa" vuelve; lo que no, nunca se movió
  local previa="$CARPETA/previa" x
  for x in servidor wwwroot migraciones; do
    if [ -e "$previa/$x" ]; then { rm -rf "${CARPETA:?}/$x" && mv "$previa/$x" "$CARPETA/$x"; } || return 1; fi
    [ -e "$CARPETA/$x" ] || { echo "Falta $CARPETA/$x y no está en $previa." >&2; return 1; }
  done
  rm -rf "${CARPETA:?}/.nuevo" "$previa/VERSION" "$previa/HUELLA"
  anotar "$INSTALADO_VERSION" "$INSTALADO_HUELLA"
}
# IT-155: antes de recuperar, la base tal como está (puede tener datos capturados después del corte) se vuelca y se conserva; con el servicio
# detenido. Si no se puede, no se restaura nada y el servicio queda detenido y sin arranque automático (DEC-214, punto 4). Deja la ruta en BASE_CONSERVADA. IT-255 (IN-6): también antes de volver atrás tras una
# actualización fallida, porque entre el arranque de la versión nueva y la restauración las PC pudieron capturar.
# conservar_base_actual [recuperar|volver-atras]
conservar_base_actual() {
  local momento="${1:-recuperar}" texto
  case "$momento" in recuperar) texto="recuperar" ;; volver-atras) texto="volver a la versión anterior" ;; *) die "conservar_base_actual: momento desconocido '$momento'" ;; esac
  # DEC-214 (4): el arranque automático se quita ANTES de detener y volcar: un apagón, reinicio o Ctrl+C a medio volcado no debe levantar la
  # versión sin terminar. Lo devuelve arrancar_y_verificar al restaurar.
  local sin_quitar=0
  systemctl disable "$UNIDAD" > /dev/null 2>&1 || sin_quitar=1
  systemctl stop "$UNIDAD" 2> /dev/null || true
  ! systemctl is-active --quiet "$UNIDAD" || die "No se pudo detener el servicio; no se restauró nada. Ver LEEME, sección Recuperación."
  [ "$sin_quitar" = 0 ] || die "No se pudo quitar el arranque automático del servicio; no se volcó ni se restauró nada. El servicio quedó detenido: no reinicie el equipo antes de recuperar. Corrija la causa y vuelva a correr el instalador. Ver LEEME, sección Recuperación."
  BASE_CONSERVADA="$RESP/$(date -u +%Y%m%d-%H%M%S)-$$-antes-de-$momento.sql.gz"
  if ! volcar_base "$MY_MIG" "$DUMP_MYSQL" "$BASE" "$BASE_CONSERVADA"; then
    # DEC-214 (4): no se vuelve a arrancar (sería la versión sin terminar); el arranque automático ya está quitado.
    die "No se pudo volcar la base actual antes de $texto; no se restauró nada y la marca $MARCA_ACTUALIZACION sigue. El servicio quedó DETENIDO y no arranca solo (DEC-214). Remedio: corrija la causa (espacio en disco, MySQL en marcha, el error de arriba) y vuelva a correr el instalador: repite el volcado y devuelve la versión anterior. No arranque el servicio a mano. Ver LEEME, sección Recuperación."
  fi
  sync "$BASE_CONSERVADA" 2> /dev/null || true
  info "La base actual se conservó antes de $texto en: $BASE_CONSERVADA"
}
# Devuelve la versión anterior y su base del respaldo previo; termina siempre con error (la actualización no se hizo). Lo usan la actualización
# fallida y la recuperación de una actualización cortada. La marca se quita solo cuando la versión anterior ya responde.
volver_a_la_previa() {  # mensaje final
  systemctl stop "$UNIDAD" 2> /dev/null || true
  restaurar_archivos || die "No se pudieron restaurar los archivos de la versión anterior (están en $CARPETA/previa). Ver LEEME, sección Recuperación."
  [ -f "$RESPALDO" ] || die "No está el respaldo previo $RESPALDO; no se tocó la base. Ver LEEME, sección Recuperación."
  restaurar_base "$RESPALDO" || die "No se pudo restaurar la base. El respaldo está en $RESPALDO; ver LEEME, sección Recuperación."
  restaurar_privilegios
  # Con habilitar: tras desinstalar con la marca, la unidad se vuelve a escribir sin habilitar.
  if ! arrancar_y_verificar; then
    # H2 (IT-300): con la marca puesta la próxima corrida reemplaza la base; no puede quedar un servicio en el que las PC sigan capturando.
    local sin_quitar=0
    systemctl disable "$UNIDAD" > /dev/null 2>&1 || sin_quitar=1
    systemctl stop "$UNIDAD" 2> /dev/null || true
    if [ "$sin_quitar" = 1 ] || systemctl is-active --quiet "$UNIDAD"; then
      die "H2: se restauró, pero la versión anterior no responde, y NO se pudo dejar el servicio detenido y sin arranque automático: hágalo a mano antes de que alguien capture. La marca $MARCA_ACTUALIZACION sigue. Ver LEEME, sección Recuperación."
    fi
    die "H2: se restauró, pero la versión anterior no responde. El servicio quedó DETENIDO y sin arranque automático, y la marca $MARCA_ACTUALIZACION sigue. Corrija la causa y vuelva a correr el instalador. No arranque el servicio a mano. Ver LEEME, sección Recuperación."
  fi
  rm -f "$MARCA_ACTUALIZACION"
  die "$1"
}

migrar_base() {  # comando "migrar" del servidor: aplica las migraciones pendientes y termina (el servicio sigue en solo verificar)
  "$CARPETA/comando.sh" migrar > "$TMP_MYSQL/migrar.txt" 2>&1 || { tail -15 "$TMP_MYSQL/migrar.txt" >&2; registrar "migrar falló"; return 1; }
  registrar "migrar: $(tail -1 "$TMP_MYSQL/migrar.txt")"
}
# Marca de la instalación (IT-489, DEC-257 y DEC-258): tipo (productiva|demo) y estado de los catálogos (no_solicitados|cargados|pendientes).
marca_leer() { "$CARPETA/comando.sh" marca-instalacion leer 2> /dev/null | sed -n "s/^$1=//p" | head -1; }
marca_fijar() {
  "$CARPETA/comando.sh" marca-instalacion fijar "$@" > "$TMP_MYSQL/marca.txt" 2>&1 || { tail -5 "$TMP_MYSQL/marca.txt" >&2; registrar "marca-instalacion fijar $*: falló"; return 1; }
  registrar "marca-instalacion fijar $*"
}
# Solo una base que ESTA corrida comprobó vacía y cargó se marca demo: nunca se fija el tipo sobre una base con datos que no corresponda.
marcar_demo() {
  [ "$BASE_VACIA_VERIFICADA" = 1 ] || die "No se marcó la base como demo porque esta corrida no comprobó que estuviera vacía (no se fija el tipo sobre datos ajenos)."
  marca_fijar --tipo demo || die "No se pudo marcar la base como demostración."
}
# Catálogos del SAT que viajan con la versión (SPEC-FIS-001 §6.1 punto 15; DEC-257, DEC-258). Se cargan en una instalación nueva con modo 2 o 3, y al
# reinstalar o actualizar SOLO si la marca de la instalación es «cargados» (nunca si es «pendientes» o «no solicitados»). Repetir el mismo archivo no
# cambia nada. Un fallo no deshace la instalación: sigue la versión anterior, la marca queda «pendientes», se avisa al final y el código de salida es 4.
cargar_catalogos() {
  local origen="$PAQUETE/catalogos/catalogos-sat.zip" destino="$CARPETA/catalogos/catalogos-sat.zip" quiero=0 marca
  if [ "$MODO" = nueva ] && [ -n "$MODO_INST" ]; then
    [ "$MODO_INST" = 1 ] || quiero=1
  else
    marca="$(marca_leer catalogos)"; [ "$marca" = cargados ] && quiero=1
  fi
  if [ "$quiero" = 0 ]; then info "Catálogos del SAT: no se cargan en esta corrida."; return 0; fi
  if [ ! -f "$origen" ]; then
    info "Este paquete no trae catálogos del SAT: no se cargan."
    [ "$MODO" != nueva ] || { marca_fijar --catalogos pendientes || true; SAT_FALLO=1; SAT_DESTINO="$destino"; }
    return 0
  fi
  install -d -m 755 -o root -g root "$CARPETA/catalogos"
  install -m 644 -o root -g root "$origen" "$destino"
  SAT_DESTINO="$destino"
  if "$CARPETA/comando.sh" cargar-catalogos-fiscales "$destino" > "$TMP_MYSQL/catalogos.txt" 2>&1; then
    registrar "catálogos del SAT: al día"
    info "Catálogos del SAT al día."
    marca_fijar --catalogos cargados || true
  else
    tail -5 "$TMP_MYSQL/catalogos.txt" >&2
    registrar "catálogos del SAT: no se cargaron"
    SAT_FALLO=1
    [ "$MODO" != nueva ] || marca_fijar --catalogos pendientes || true
  fi
}
# DEC-212 (N-01): una instalación nueva sobre una base que ya tiene datos la respalda antes de migrar, como la actualización; si la migración
# falla, se devuelve ese respaldo y la base queda como estaba. Deja la ruta en RESPALDO_INSTALACION (vacía si la base no tenía nada).
RESPALDO_INSTALACION=""
respaldar_antes_de_migrar() {
  local rc=0
  base_vacia "$MY_MIG" "$CLIENTE_MYSQL" "$BASE" || rc=$?
  case "$rc" in
    0) return 0 ;;
    1) ;;
    *) die "N-01 (DEC-212): no se pudo comprobar si la base '$BASE' tiene datos; no se migró nada." ;;
  esac
  RESPALDO_INSTALACION="$RESP/$(date -u +%Y%m%d-%H%M%S)-$$-antes-de-instalar.sql.gz"
  volcar_base "$MY_MIG" "$DUMP_MYSQL" "$BASE" "$RESPALDO_INSTALACION" \
    || die "N-01 (DEC-212): la base '$BASE' ya tiene datos y no se pudo respaldar antes de migrar; no se migró nada."
  sync "$RESPALDO_INSTALACION" "$RESP" 2> /dev/null || true
  info "N-01: la base '$BASE' ya tiene datos; respaldo antes de migrar: $RESPALDO_INSTALACION"
}
migrar_instalacion_nueva() {
  # IT-1279: base vacía → marca de instalación incompleta; si falla, la base queda recreada y vacía y el reintento sí es repetible.
  local rc_mig=0
  migrar_primera_instalacion "$CARPETA/instalacion-incompleta" "${MYSQL_ANF:-local}:${MYSQL_PUERTO:-}:$BASE" "$MY_MIG" "$CLIENTE_MYSQL" "$BASE" migrar_base || rc_mig=$?
  [ "$rc_mig" -ne 0 ] || return 0
  [ -n "$RESPALDO_INSTALACION" ] || die "$(texto_migracion_fallida "$rc_mig")"
  restaurar_base "$RESPALDO_INSTALACION" \
    || die "Las migraciones fallaron y no se pudo devolver la base a como estaba. Su respaldo está en $RESPALDO_INSTALACION; ver LEEME, sección Recuperación."
  registrar "N-01: base devuelta desde $RESPALDO_INSTALACION"
  die "Las migraciones fallaron; la base '$BASE' se devolvió a como estaba antes de migrar (respaldo: $RESPALDO_INSTALACION). Corrija la causa y vuelva a correr el instalador (es repetible)."
}
configurar_primera_vez() {  # comando "primera-configuracion": organización, empresa, sucursal y primer administrador (BR-CORE-001)
  # §5.1: si la sucursal ya está en la base, se conserva su organización; con otro nombre el comando crearía una segunda organización y sucursal.
  local organizacion
  organizacion="$(organizacion_de_la_sucursal "$MY_MIG" "$CLIENTE_MYSQL" "$BASE" "$SUC_CODIGO" "$FISCAL")" || die "No se pudo comprobar si la sucursal ya está en la base; no se creó la configuración inicial."
  if [ -n "$organizacion" ] && [ "$organizacion" != "$ORG" ]; then info "La sucursal ya está en la base: se conserva su organización registrada."; else organizacion="$ORG"; fi
  local args=(primera-configuracion --organizacion "$organizacion" --empresa "$RAZON" --rfc "$FISCAL" --sucursal-codigo "$SUC_CODIGO" --sucursal-nombre "$SUC_NOMBRE"
              --zona "$ZONA" --admin-nombre-acceso "$ADMIN_USU" --admin-nombre "$ADMIN_NOM" --precios-con-impuesto "$PRECIOS_TXT")
  [ -z "$MONEDA" ] || args+=(--moneda "$MONEDA")
  local rc=0
  echo
  echo "== Primer administrador (la contraseña temporal sale solo por pantalla, no se guarda en el registro) =="
  "$CARPETA/comando.sh" "${args[@]}" || rc=$?
  case "$rc" in
    0) registrar "primera-configuracion: creada";;
    4) registrar "primera-configuracion: ya estaba configurado";;
    *) die "No se pudo crear la configuración inicial (código $rc); vea el mensaje del servidor.";;
  esac
}

# ---------------------------------------------------------------- respaldo programado (SPEC-INS-001 §2.1, DEC-121)
# Parámetros de la instalación (sin secretos): con ellos restaurar.sh reinstala un equipo nuevo sin volver a pedirlos.
guardar_parametros() {
  local p="" k v
  for k in RED PERMITIR_DESDE CORREO_CERT ACME_URL ACME_RAIZ SUC_NOMBRE SUC_CODIGO DIRECCION ORG RAZON FISCAL MONEDA ZONA PRECIOS PC_NOMBRE PC_TIPO ADMIN_USU ADMIN_NOM PUERTO MYSQL_MODO SERVICIO BASE MYSQL_PUERTO MYSQL_ANF RESP_DESTINO RESP_HORA RESP_DIAS; do
    v="${!k}"; p="$p$k=$v"$'\n'
  done
  escribir_si_cambia "$CONF/parametros-instalacion.env" 600 root:root "${p%$'\n'}" || true
}
RESPALDO_CAMBIO=0; CLAVE_RECUPERACION_NUEVA=""
configurar_respaldo() {
  [ -n "$RESP_DESTINO" ] || { info "Sin --respaldo-destino: no se programa respaldo. Agréguelo corriendo el instalador de nuevo con ese parámetro."; return 0; }
  local clave
  if [ ! -s "$SEC/respaldo.clave" ]; then
    clave="$(clave_nueva)"; ( umask 077; printf '%s' "$clave" > "$SEC/respaldo.clave" ); chmod 600 "$SEC/respaldo.clave"
    CLAVE_RECUPERACION_NUEVA="$clave"; RESPALDO_CAMBIO=1
  fi
  mkdir -p "$CARPETA/lib"; chmod 755 "$CARPETA/lib"
  local f
  # Se reemplazan con un archivo nuevo y mv (otro inodo): un respaldo que esté leyendo el guion anterior no lo ve cambiar a medias.
  for f in respaldo.sh lib/comun.sh lib/cifrado.sh; do
    if ! cmp -s "$PAQUETE/$f" "$CARPETA/$f" 2> /dev/null; then
      cp "$PAQUETE/$f" "$CARPETA/$f.nuevo"; chown root:root "$CARPETA/$f.nuevo"; chmod 700 "$CARPETA/$f.nuevo"; mv -f "$CARPETA/$f.nuevo" "$CARPETA/$f"; RESPALDO_CAMBIO=1
    fi
    chown root:root "$CARPETA/$f"; chmod 700 "$CARPETA/$f"
  done
  local conf
  conf="SERVICIO=$(printf '%q' "$SERVICIO")
SUCURSAL=$(printf '%q' "$SUC_CODIGO")
BASE=$(printf '%q' "$BASE")
DESTINO=$(printf '%q' "$RESP_DESTINO")
DIAS=$RESP_DIAS
MYSQL_ANF=$(printf '%q' "$MYSQL_ANF")
MYSQL_PUERTO=$MYSQL_PUERTO"
  escribir_si_cambia "$CONF/respaldo.conf" 600 root:root "$conf" && RESPALDO_CAMBIO=1
  local unidad temporizador
  unidad="[Unit]
Description=Respaldo cifrado de la plataforma ($SERVICIO)
After=$UNIDAD

[Service]
Type=oneshot
ExecStart=$CARPETA/respaldo.sh
Nice=10
IOSchedulingClass=idle"
  temporizador="[Unit]
Description=Respaldo diario de la plataforma ($SERVICIO)

[Timer]
OnCalendar=*-*-* $RESP_HORA:00
Persistent=true

[Install]
WantedBy=timers.target"
  local recargar=0
  escribir_si_cambia "/etc/systemd/system/$SERVICIO-respaldo.service" 644 root:root "$unidad" && recargar=1 && RESPALDO_CAMBIO=1
  escribir_si_cambia "/etc/systemd/system/$SERVICIO-respaldo.timer" 644 root:root "$temporizador" && recargar=1 && RESPALDO_CAMBIO=1
  [ "$recargar" = 0 ] || systemctl daemon-reload
  systemctl enable "$SERVICIO-respaldo.timer" > /dev/null 2>&1
  systemctl is-active --quiet "$SERVICIO-respaldo.timer" && [ "$recargar" = 0 ] || systemctl restart "$SERVICIO-respaldo.timer"
  info "Respaldo diario a las $RESP_HORA en $RESP_DESTINO, conservado $RESP_DIAS días."
}

# ---------------------------------------------------------------- renovación diaria del certificado del servidor (DEC-314, ADR-018 decisión 9)
# Independiente del respaldo: se programa aunque no haya --respaldo-destino. Corre como root; la llave de la autoridad solo la lee esta tarea.
configurar_renovacion_certificado() {
  mkdir -p "$CARPETA/lib"; chmod 755 "$CARPETA/lib"
  local f recargar=0 conf unidad temporizador
  # Archivo nuevo y mv (otro inodo): una renovación en curso no ve cambiar su guion a medias.
  for f in renovar-certificado.sh lib/comun.sh; do
    if ! cmp -s "$PAQUETE/$f" "$CARPETA/$f" 2> /dev/null; then
      cp "$PAQUETE/$f" "$CARPETA/$f.nuevo"; chown root:root "$CARPETA/$f.nuevo"; chmod 700 "$CARPETA/$f.nuevo"; mv -f "$CARPETA/$f.nuevo" "$CARPETA/$f"
    fi
    chown root:root "$CARPETA/$f"; chmod 700 "$CARPETA/$f"
  done
  conf="SERVICIO=$(printf '%q' "$SERVICIO")"
  escribir_si_cambia "$CONF/renovar-certificado.conf" 600 root:root "$conf" || true
  unidad="[Unit]
Description=Renovación del certificado del servidor de la plataforma ($SERVICIO)

[Service]
Type=oneshot
User=root
ExecStart=$CARPETA/renovar-certificado.sh
Nice=10
IOSchedulingClass=idle"
  temporizador="[Unit]
Description=Renovación diaria del certificado del servidor de la plataforma ($SERVICIO)

[Timer]
OnCalendar=*-*-* 04:30:00
Persistent=true

[Install]
WantedBy=timers.target"
  escribir_si_cambia "/etc/systemd/system/$SERVICIO-renovar-certificado.service" 644 root:root "$unidad" && recargar=1
  escribir_si_cambia "/etc/systemd/system/$SERVICIO-renovar-certificado.timer" 644 root:root "$temporizador" && recargar=1
  [ "$recargar" = 0 ] || systemctl daemon-reload
  systemctl enable "$SERVICIO-renovar-certificado.timer" > /dev/null 2>&1
  systemctl is-active --quiet "$SERVICIO-renovar-certificado.timer" && [ "$recargar" = 0 ] || systemctl restart "$SERVICIO-renovar-certificado.timer"
  info "Renovación diaria del certificado del servidor a las 04:30 (la tarea renueva cuando quedan menos de 60 días)."
}

# ---------------------------------------------------------------- flujo
# El servicio siempre queda en "solo verificar" (ADR-014 D5); las migraciones las aplica el comando "migrar" con el servicio detenido.
HUBO_CAMBIO_DE_CONFIGURACION=0
# El respaldo y esta instalación o actualización no pueden coincidir (un respaldo a media actualización sería de una base a medias): se toma el
# candado del respaldo con espera acotada y se suelta antes del primer respaldo.
exec 8> "$CARPETA/datos/respaldo.lock"
flock -w 1800 8 || die "Hay un respaldo en curso desde hace más de 30 minutos. Espere a que termine y repita."
escribir_unidad && HUBO_CAMBIO_DE_CONFIGURACION=1 || true
escribir_entorno false && HUBO_CAMBIO_DE_CONFIGURACION=1 || true
comando_servidor

arrancar_y_verificar() { systemctl enable "$UNIDAD" > /dev/null 2>&1; systemctl restart "$UNIDAD"; verificar_instalacion; }

CODIGO_PENDIENTE=0
case "$MODO" in
  nueva)
    rm -f "$UNA_CUENTA_MARCA"
    systemctl stop "$UNIDAD" 2> /dev/null || true
    copiar_version
    if [ -n "$RESTAURAR_BASE" ]; then
      # Equipo nuevo desde un respaldo (restaurar.sh): la base debe estar vacía; el volcado ya trae la configuración inicial.
      info "Cargando la base de datos del respaldo"
      rc_carga=0; cargar_en_base_vacia "$MY_MIG" "$CLIENTE_MYSQL" "$BASE" "$RESTAURAR_BASE" || rc_carga=$?
      case "$rc_carga" in
        0) BASE_VACIA_VERIFICADA=1;;
        1) die "La base '$BASE' no está vacía (tiene tablas, vistas, rutinas, eventos o disparadores): no se restaura encima de datos existentes y no se tocó. Use una base vacía o elija otra con --base-datos." ;;
        2) die "No se pudo comprobar si la base '$BASE' está vacía; no se tocó." ;;
        *) die "No se pudo cargar la base de datos del respaldo." ;;
      esac
    fi
    # D-P5: desde aquí la base tiene datos de esta instalación; con la configuración guardada, repetirla tras una falla no pide confirmación.
    [ -n "$RESTAURAR_BASE" ] || guardar_parametros
    [ -n "$RESTAURAR_BASE" ] || respaldar_antes_de_migrar
    migrar_instalacion_nueva
    if [ -n "$RESTAURAR_BASE" ]; then
      # Época nueva de sincronización (SPEC-SYN-002 §8.9; IT-618) ANTES de arrancar el servicio: el respaldo vuelve a usar secuencias que el central ya
      # recibió; con el servicio arriba en la época vieja, una venta nueva podría quedar marcada como enviada sin viajar. Sin red; sin enlace no hace nada.
      info "Época nueva de sincronización (antes de arrancar el servicio)"
      "$CARPETA/comando.sh" nueva-epoca || die "No se pudo subir la época de sincronización (nueva-epoca); el servicio no se arrancó. Corrija la causa y repita la restauración."
    fi
    [ -n "$RESTAURAR_BASE" ] || configurar_primera_vez
    arrancar_y_verificar || { journalctl -u "$UNIDAD" -n 40 --no-pager >&2 || true; die "El servidor no arrancó sano o la verificación falló. Corrija la causa y vuelva a correr el instalador (es repetible)."; }
    anotar_version
    [ "$MODO_INST" != 3 ] || marcar_demo
    [ -n "$RESTAURAR_BASE" ] || CODIGO_PENDIENTE=1
    ;;
  igual)
    info "Misma versión ($VERSION): no se cambian archivos ni datos."
    cambios=$HUBO_CAMBIO_DE_CONFIGURACION
    [ "$CERT_CAMBIO" = 1 ] && cambios=1
    systemctl enable "$UNIDAD" > /dev/null 2>&1
    if ! systemctl is-active --quiet "$UNIDAD"; then systemctl start "$UNIDAD"; elif [ "$cambios" = 1 ]; then systemctl restart "$UNIDAD"; fi
    verificar_instalacion || die "La verificación falló."
    rm -f "$UNA_CUENTA_MARCA"
    ;;
  actualizar)
    info "Actualizando de $INSTALADO_VERSION a $VERSION"
    # IT-155 (A2): el servicio se detiene ANTES del respaldo previo, para que el respaldo tenga todo lo capturado hasta la parada.
    systemctl stop "$UNIDAD" 2> /dev/null || true
    RESPALDO="$(respaldar_base)" || { systemctl start "$UNIDAD" 2> /dev/null || true; die "No se pudo hacer el respaldo previo; no se cambió nada."; }
    info "Respaldo previo: $RESPALDO"
    # IT-155 (A1): lo que quede en "previa" es de una actualización anterior; si se cortara esta, la recuperación no debe confundirlo con lo suyo.
    rm -rf "$CARPETA/previa"
    escribir_marca_actualizacion
    if copiar_version && migrar_base && arrancar_y_verificar && anotar_version; then
      rm -f "$UNA_CUENTA_MARCA" "$MARCA_ACTUALIZACION"
      info "Actualización a $VERSION terminada."
      # DEC-209 (R6): solo con la actualización terminada. No poder depurar no la deshace.
      conservar_previos "$RESP" "$RESPALDO" > /dev/null || echo "AVISO: no se pudieron depurar los respaldos previos de $RESP." >&2
    else
      journalctl -u "$UNIDAD" -n 40 --no-pager >&2 || true
      info "La actualización falló: se restaura el respaldo previo y la versión $INSTALADO_VERSION."
      # IT-255 (IN-6): lo capturado con la versión nueva antes de la falla se conserva en un volcado antes de restaurar encima.
      conservar_base_actual volver-atras
      volver_a_la_previa "La actualización a $VERSION falló y se restauró la versión $INSTALADO_VERSION con su base. La base que había antes de volver atrás quedó en $BASE_CONSERVADA."
    fi
    ;;
  recuperar)
    info "IT-155: la actualización de $INSTALADO_VERSION a $(leer_marca DESTINO) quedó cortada a medias (apagón, reinicio o error). Se devuelven la versión $INSTALADO_VERSION y su base del respaldo previo ($RESPALDO)."
    [ -f "$RESPALDO" ] || die "No está el respaldo previo $RESPALDO; no se tocó nada. Ver LEEME, sección Recuperación."
    conservar_base_actual
    volver_a_la_previa "Se recuperó la versión $INSTALADO_VERSION con su base tras la actualización cortada. La base que había antes de recuperar quedó en $BASE_CONSERVADA. Vuelva a correr el instalador para actualizar."
    ;;
esac

# IT-589: después de cambiar archivos, la demo recupera sus banderas y ninguna otra instalación las conserva.
banderas_demo "$CARPETA" "$(marca_leer tipo || true)"
# IT-591: el adaptador de CFDI Express (sandbox) solo en la demo; si cambió, el servicio se reinicia con él y debe volver sano.
if fiscal_demo "/etc/systemd/system/$UNIDAD.d/fiscal-demo.conf" "$(marca_leer tipo || true)"; then
  systemctl daemon-reload && systemctl restart "$UNIDAD" && verificar_instalacion \
    || die "El servicio no volvió sano tras ajustar la facturación de la demo (IT-591). Vea: journalctl -u $UNIDAD"
fi

# ---------------------------------------------------------------- catálogos del SAT: con el servicio ya sano, y antes del primer respaldo
cargar_catalogos

# ---------------------------------------------------------------- respaldo programado: con el servicio ya sano (el primer respaldo informa a su base)
guardar_parametros
configurar_respaldo
[ "$RED" = publico ] || configurar_renovacion_certificado
flock -u 8; exec 8>&-
PRIMER_RESPALDO_FALLO=0
if [ -n "$RESP_DESTINO" ] && [ "$RESPALDO_CAMBIO" = 1 ]; then
  info "Haciendo el primer respaldo para comprobar el destino y la clave."
  "$CARPETA/respaldo.sh" || PRIMER_RESPALDO_FALLO=1
fi

# ---------------------------------------------------------------- primera configuración (DEC-101)
if [ "$CODIGO_PENDIENTE" = 1 ] || [ "$EMITIR" = 1 ]; then
  echo
  echo "== Código de activación de la primera PC (un solo uso, 15 minutos; no se guarda en el registro) =="
  "$CARPETA/comando.sh" codigo-primera-pc --nombre "$PC_NOMBRE" --tipo "$PC_TIPO" --sucursal "$SUC_CODIGO" \
    || die "El servidor no entregó el código (ver su mensaje). Repita con: sudo $CARPETA/comando.sh codigo-primera-pc --nombre ... --tipo ... --sucursal $SUC_CODIGO [--confirmar]"
fi

echo
info "Instalación terminada. Versión $VERSION, servicio $SERVICIO, https://${HOSTS_VERIFICACION[0]}:$PUERTO/"
if [ "$RED" = publico ]; then
  echo "Sucursal en servidor público: https://$DIRECCION/ (certificado público; las PC NO necesitan confiar-pc)."
  echo "Solo pueden llegar al 443 las IP o rangos de --permitir-desde: $(tr '\n' ' ' <<< "$LISTA_PERMITIDA")"
  echo "RECUERDE: sin internet las PC de este servidor NO venden. Si cambió de local a público, autorice de nuevo cada PC (ver LEEME.md)."
else
echo "Autoridad local (copie a las PCs el archivo, nunca la llave): $CA_CRT"
echo "Huella SHA-256 de la autoridad (compárela en la PC antes de confiar): $HUELLA_CA"
echo "Siguiente paso en cada PC: confiar-pc (ver LEEME.md)."
fi
if [ -n "$CLAVE_VERSIONES" ]; then
  info "Clave pública de versiones del central configurada (SHA-256 $(huella_clave_publica "$CLAVE_VERSIONES"))."
else
  info "Sin clave pública de versiones: esta sucursal rechazará toda versión que publique el central. Para ponerla, vuelva a correr este instalador con --clave-publica-versiones ARCHIVO."
fi
# DEC-314 (ADR-018 decisión 9): una tarea diaria renueva el certificado del servidor; el instalador solo lo hace si falta, cambió la dirección o vence en menos de 30 días.
if [ "$RED" = publico ]; then echo "Certificado público vigente hasta el $VENCE_CERT. El emisor lo renueva solo y una tarea horaria lo convierte; si falla, deja el aviso en registro/alertas.log."
else echo "Certificado del servidor vigente hasta el $VENCE_CERT (autoridad local: hasta el $VENCE_CA). Se renueva solo cada día desde 60 días antes; si la renovación falla, revise el registro de la tarea (LEEME, «Vigencia y renovación del certificado del servidor»)."
fi
if [ "$AUTORIDAD_RENOVADA" = 1 ]; then
  echo "AVISO (N-03): la autoridad local es NUEVA. Corra confiar-pc en CADA PC con el archivo y la huella de arriba; hasta entonces no abren la aplicación con confianza." >&2
fi
if [ "$AUTORIDAD_SIN_LIMITE" = 1 ]; then
  echo "AVISO (DEC-212, N-03): la autoridad local de esta instalación se creó sin límite de nombres; las PC confían en ella para cualquier sitio. No se cambia sola: repita con --renovar-autoridad cuando pueda volver a correr confiar-pc en cada PC (LEEME, «Autoridad local y sus nombres»)." >&2
fi
if [ "$PRIMER_RESPALDO_FALLO" = 1 ]; then
  echo "ADVERTENCIA: el primer respaldo falló (ver arriba). Corrija el destino y pruebe con: sudo $CARPETA/respaldo.sh" >&2
fi
if [ -n "$CLAVE_RECUPERACION_NUEVA" ]; then
  echo
  echo "== CLAVE DE RECUPERACIÓN DE LOS RESPALDOS (se muestra una sola vez; no se guarda en el registro) =="
  echo "   $(clave_para_mostrar "$CLAVE_RECUPERACION_NUEVA")"
  echo "Guárdela FUERA de este servidor (papel en un lugar seguro, gestor de contraseñas). Sin ella un respaldo no se puede restaurar en otro equipo."
fi
if [ "$SAT_FALLO" = 1 ]; then
  echo >&2
  echo "================================================================" >&2
  echo "AVISO: CATÁLOGOS SAT PENDIENTES. La instalación terminó, pero los catálogos del SAT no se cargaron (la aplicación avisa al administrador)." >&2
  echo "Para repetir la carga: sudo $CARPETA/comando.sh cargar-catalogos-fiscales ${SAT_DESTINO:-$CARPETA/catalogos/catalogos-sat.zip}" >&2
  echo "================================================================" >&2
  exit 4
fi
