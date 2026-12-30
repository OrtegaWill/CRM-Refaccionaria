#!/usr/bin/env bash
# Instalador del servidor central para Linux (SPEC-INS-002, IT-715): MySQL, servicio, Caddy, llaves, clave de firma e invitaciones.
# Corre desde la carpeta del paquete, como administrador. Ayuda: ./instalar.sh --ayuda
# Códigos: 0 correcto · 1 falló un paso ya iniciado · 2 uso (parámetros) · 3 se niega sin cambiar nada · 4 instalado con aviso.
set -euo pipefail
PAQUETE="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
# shellcheck source=../linux/lib/comun.sh
. "$PAQUETE/lib/comun.sh"
# shellcheck source=../linux/lib/cifrado.sh
. "$PAQUETE/lib/cifrado.sh"
# shellcheck source=lib/central.sh
. "$PAQUETE/lib/central.sh"
# shellcheck source=lib/autoridad-central.sh
. "$PAQUETE/lib/autoridad-central.sh"

ayuda() { cat <<'AYUDA'
Uso: sudo ./instalar.sh --red local|publico --dominio D [--correo-certificado C | --ip IP] --clave-firma generar|archivo:RUTA|ninguna \
        --operador-correo C --operador-organizacion-nombre N [opciones]
  --red local|publico              dónde vive el central (obligatorio en una instalación nueva; sin él, sale con 2)
                                     publico: Let's Encrypt, puertos 80 y 443; el dominio debe resolver a una IP pública de este equipo
                                     local:   autoridad y certificado propios (90 días), solo el puerto 443, sin ACME ni internet para el certificado
  --dominio D                      nombre del central (publico: dominio con punto cuyo DNS apunta a este equipo; local: nombre del equipo, con o sin
                                   punto, que no sea una IP, localhost ni .local)
  --correo-certificado C           correo de la cuenta ACME de Let's Encrypt (solo en publico; obligatorio salvo con certificado por archivo)
  --ip IP                          solo en local: IPv4 de ESTE equipo (privada o 100.64.0.0/10 de una VPN) para entrar también por https://IP
  --cambiar-red                    permite repetir con otro --red (con la autoridad y el nombre que ya existen)
  --mostrar-autoridad              muestra la ruta y la huella de la autoridad del central (red local) y termina; no cambia nada
  --preparar-autoridad             crea la autoridad SIGUIENTE y muestra su huella (todavía no se usa); luego se agrega en cada sucursal con confiar-central
  --activar-autoridad              empieza a usar la autoridad preparada: emite el certificado con ella (sin prepararla antes, sale con 3)
  --certificado-archivo A --llave-certificado-archivo L   solo pruebas: certificado y llave propios (termina con 4)
  --operador-correo C --operador-organizacion-nombre N    primer operador y organización del proveedor (instalación nueva)
  --admin-correo C --organizacion N                       opcional: primer administrador y nombre de la organización cliente
  --clave-firma generar|archivo:RUTA|ninguna              clave de firma de versiones (instalación nueva; ver SPEC-INS-002 §2.2)
  --reemplazar-clave-firma         reemplaza la clave existente (pide confirmación escrita)
  --respaldo-destino D --respaldo-hora HH:MM --respaldo-dias N    respaldo remoto (lo configura lib/respaldo-remoto.sh)
  --mysql instalar|existente --mysql-anfitrion H --mysql-puerto P --mysql-admin-usuario U   (contraseña: PLATAFORMA_MYSQL_ADMIN_CONTRASENA)
  --paquete-mysql ARCHIVO          archivo de MySQL ya descargado (sin internet)
  --carpeta C (/opt/plataforma-central) --nombre-servicio S (plataforma-central) --base-datos B (central) --puerto-interno P (5080)
  --confirmo-base-con-datos        la base ya tiene los datos de este central
Los secretos nunca van como argumento. La clave de firma y la ceremonia: la clave se pide guardar en dos copias cifradas; escriba COPIAS HECHAS al terminarlas.
AYUDA
}

# ---------------------------------------------------------------- parámetros
CARPETA=/opt/plataforma-central; SERVICIO=""; BASE=""; PUERTO_INTERNO=""; MYSQL_MODO=""
RED=""; IP_CENTRAL=""; CAMBIAR_RED=0; MOSTRAR_AUTORIDAD=0; PREPARAR_AUT=0; ACTIVAR_AUT=0
DOMINIO=""; CORREO_CERT=""; CERT_ARCHIVO=""; LLAVE_CERT_ARCHIVO=""; OP_CORREO=""; OP_ORG=""; ADMIN_CORREO=""; ORG_CLIENTE=""
CLAVE_FIRMA=""; REEMPLAZAR_FIRMA=0; RESP_DESTINO=""; RESP_HORA=""; RESP_DIAS=""
MYSQL_ANF=""; MYSQL_PUERTO=""; MYSQL_ADMIN_USU=""; PAQUETE_MYSQL=""; CONFIRMO_BASE=0
while [ $# -gt 0 ]; do
  case "$1" in
    --ayuda|-h|--help) ayuda; exit 0;;
    --reemplazar-clave-firma) REEMPLAZAR_FIRMA=1; shift; continue;;
    --confirmo-base-con-datos) CONFIRMO_BASE=1; shift; continue;;
    --cambiar-red) CAMBIAR_RED=1; shift; continue;;
    --mostrar-autoridad) MOSTRAR_AUTORIDAD=1; shift; continue;;
    --preparar-autoridad) PREPARAR_AUT=1; shift; continue;;
    --activar-autoridad) ACTIVAR_AUT=1; shift; continue;;
  esac
  [ $# -ge 2 ] || uso "Falta el valor de $1"
  case "$1" in
    --red) RED="$2";; --ip) IP_CENTRAL="$2";; --dominio) DOMINIO="$2";; --correo-certificado) CORREO_CERT="$2";; --certificado-archivo) CERT_ARCHIVO="$2";; --llave-certificado-archivo) LLAVE_CERT_ARCHIVO="$2";;
    --operador-correo) OP_CORREO="$2";; --operador-organizacion-nombre) OP_ORG="$2";; --admin-correo) ADMIN_CORREO="$2";; --organizacion) ORG_CLIENTE="$2";;
    --clave-firma) CLAVE_FIRMA="$2";;
    --respaldo-destino) RESP_DESTINO="$2";; --respaldo-hora) RESP_HORA="$2";; --respaldo-dias) RESP_DIAS="$2";;
    --mysql) MYSQL_MODO="$2";; --mysql-anfitrion) MYSQL_ANF="$2";; --mysql-puerto) MYSQL_PUERTO="$2";; --mysql-admin-usuario) MYSQL_ADMIN_USU="$2";; --paquete-mysql) PAQUETE_MYSQL="$2";;
    --carpeta) CARPETA="$2";; --nombre-servicio) SERVICIO="$2";; --base-datos) BASE="$2";; --puerto-interno) PUERTO_INTERNO="$2";;
    *) uso "Opción desconocida: $1";;
  esac
  shift 2
done
[[ "$CARPETA" = /* ]] && [[ "$CARPETA" =~ ^[A-Za-z0-9_./-]+$ ]] && [[ "$CARPETA" != *'..'* ]] || uso "--carpeta debe ser una ruta absoluta (letras, números y . _ / -), sin '..'"
ruta_normal "$CARPETA" || uso "--carpeta no admite componentes vacíos (//), '.' ni '..'"
CARPETA="${CARPETA%/}"; [ -n "$CARPETA" ] || uso "--carpeta no puede ser la raíz"
! carpeta_prohibida "$CARPETA" || uso "--carpeta no puede ser una ruta del sistema ni una carpeta general (use, por ejemplo, /opt/plataforma-central)"
CONF="$CARPETA/configuracion"; PARAMETROS="$CONF/parametros-instalacion.env"
# Lo omitido al repetir es lo instalado; sin instalación previa, la omisión técnica de la especificación (§4).
valor_guardado() { guardado "$PARAMETROS" "$1" || true; }  # CLAVE del archivo de parámetros
omitido() { local v; v="$(valor_guardado "$1")"; printf '%s' "${v:-$2}"; }
CORREO_DADO="$CORREO_CERT"; CERT_ARCHIVO_DADO="$CERT_ARCHIVO"; IP_DADA="$IP_CENTRAL"
VERSION_INSTALADA=""; [ -f "$CARPETA/VERSION" ] && VERSION_INSTALADA="$(tr -d '[:space:]' < "$CARPETA/VERSION")"
# IT-1264: --red. Un central instalado antes de la enmienda, sin RED, cuenta como publico y no cambia (CA-24).
case "$RED" in ""|local|publico) ;; *) uso "--red debe ser local o publico";; esac
# La restauración (restaurar.sh) devuelve los parámetros del respaldo y corre este script en una carpeta sin VERSION: no es una instalación nueva, la red es la
# guardada (o publico si el respaldo es de antes de la enmienda) y no se exige --red.
if [ -z "$VERSION_INSTALADA" ] && [ -z "$RED" ] && [ "$(valor_guardado ROL)" = central ]; then RED="$(valor_guardado RED)"; RED="${RED:-publico}"; fi
if [ -z "$VERSION_INSTALADA" ]; then
  [ -n "$RED" ] || [ "$MOSTRAR_AUTORIDAD" = 1 ] || [ "$PREPARAR_AUT" = 1 ] || [ "$ACTIVAR_AUT" = 1 ] || uso "Falta --red local|publico (sin omisión)"
else
  RED_GUARDADA="$(valor_guardado RED)"; RED_GUARDADA="${RED_GUARDADA:-publico}"
  if [ -z "$RED" ]; then RED="$RED_GUARDADA"
  elif [ "$RED" != "$RED_GUARDADA" ] && [ "$CAMBIAR_RED" = 0 ]; then
    niega "Este central ya está instalado con --red $RED_GUARDADA. Para cambiarlo repita con --cambiar-red."
  fi
fi
[ "$CAMBIAR_RED" = 0 ] || [ -n "$VERSION_INSTALADA" ] || uso "--cambiar-red solo se usa con un central ya instalado"
[ "$RED" != local ] || [ -n "$IP_CENTRAL" ] || IP_CENTRAL="$(valor_guardado IP)"
if [ "$MOSTRAR_AUTORIDAD" = 1 ]; then   # solo lee: no cambia nada
  PKI="$CARPETA/pki"; SEC="$CARPETA/secretos"
  [ "$(valor_guardado RED)" = local ] && [ -s "$PKI/autoridad-central.crt" ] || niega "Este central no está instalado en red local: no tiene autoridad propia."
  mostrar_autoridad; exit 0
fi
if [ "$PREPARAR_AUT" = 1 ] || [ "$ACTIVAR_AUT" = 1 ]; then   # IT-1266: rotación de la autoridad; solo sobre un central ya instalado en red local
  [ "$PREPARAR_AUT" = 0 ] || [ "$ACTIVAR_AUT" = 0 ] || uso "--preparar-autoridad y --activar-autoridad son dos pasos: no se dan juntos"
  [ "$(id -u)" -eq 0 ] || niega "Se necesitan permisos de administrador (root): use sudo."
  PKI="$CARPETA/pki"; SEC="$CARPETA/secretos"
  [ "$(valor_guardado RED)" = local ] && [ -s "$PKI/autoridad-central.crt" ] || niega "Este central no está instalado en red local: no tiene autoridad propia que rotar."
  DOMINIO="$(valor_guardado DOMINIO)"; IP_CENTRAL="$(valor_guardado IP)"; SERVICIO="$(valor_guardado SERVICIO)"; USUARIO_CADDY="$SERVICIO-caddy"; UNIDAD_CADDY="$SERVICIO-caddy.service"
  [[ "$SERVICIO" =~ ^[a-z][a-z0-9-]{1,24}$ ]] && [ -n "$DOMINIO" ] || niega "No se pudo leer el servicio y el dominio de $PARAMETROS."
  if [ "$PREPARAR_AUT" = 1 ]; then autoridad_preparar_siguiente; exit 0; fi
  [ -s "$PKI/autoridad-central-siguiente.crt" ] || niega "No hay una autoridad siguiente preparada: corra primero --preparar-autoridad, agréguela en cada sucursal y active después."
  autoridad_activar_siguiente
  systemctl restart "$UNIDAD_CADDY" || die "La autoridad nueva quedó activa pero Caddy no reinició: revise 'journalctl -u $UNIDAD_CADDY'."
  echo "Autoridad nueva activa. Huella:"; autoridad_huella | sed 's/^/  /'
  echo "Cuando todas las sucursales usen el certificado nuevo, retire la anterior en cada una con: confiar-central --quitar <huella anterior>."
  exit 0
fi
[ -n "$DOMINIO" ] || DOMINIO="$(valor_guardado DOMINIO)"
[ -n "$CORREO_CERT" ] || CORREO_CERT="$(valor_guardado CORREO_CERTIFICADO)"
[ -n "$SERVICIO" ] || SERVICIO="$(omitido SERVICIO plataforma-central)"
[ -n "$BASE" ] || BASE="$(omitido BASE_DATOS central)"
[ -n "$PUERTO_INTERNO" ] || PUERTO_INTERNO="$(omitido PUERTO_INTERNO 5080)"
[ -n "$MYSQL_MODO" ] || MYSQL_MODO="$(omitido MYSQL_MODO instalar)"
[ -n "$MYSQL_PUERTO" ] || MYSQL_PUERTO="$(omitido MYSQL_PUERTO 3306)"
[ -n "$RESP_DESTINO" ] || RESP_DESTINO="$(valor_guardado RESPALDO_DESTINO)"
[ -n "$RESP_HORA" ] || RESP_HORA="$(omitido RESPALDO_HORA 02:00)"
[ -n "$RESP_DIAS" ] || RESP_DIAS="$(omitido RESPALDO_DIAS 14)"
CERT_MODO="acme"; [ "$RED" != local ] || CERT_MODO="autoridad"
[ -z "$CERT_ARCHIVO" ] || CERT_MODO="archivo"
if [ "$(valor_guardado CERTIFICADO)" = archivo ] && [ "$CAMBIAR_RED" = 0 ] && { [ "$RED" = local ] || [ -z "$CORREO_CERT" ]; }; then CERT_MODO="archivo"; fi

[ -n "$DOMINIO" ] || uso "Falta --dominio"
# IT-1345: un nombre de equipo no distingue mayúsculas y la sucursal lo pasa a minúsculas; si el central lo guardara con mayúsculas, la autoridad y el certificado llevarían otro nombre y nadie podría enlazarse.
DOMINIO="${DOMINIO,,}"
if [ "$RED" = publico ]; then
  [ -z "$IP_DADA" ] || uso "--ip solo se admite con --red local"
  [[ "$DOMINIO" =~ ^[A-Za-z0-9]([A-Za-z0-9.-]*[A-Za-z0-9])?$ ]] && [[ "$DOMINIO" == *.* ]] && ! es_ip "$DOMINIO" || uso "--dominio no es un nombre de dominio válido"
  if [ "$CERT_MODO" = acme ]; then
    [ -n "$CORREO_CERT" ] || uso "Falta --correo-certificado (o --certificado-archivo con --llave-certificado-archivo)"
    [[ "$CORREO_CERT" =~ ^[A-Za-z0-9._%+-]+@[A-Za-z0-9.-]+\.[A-Za-z]{2,}$ ]] || uso "--correo-certificado no es un correo válido"
  fi
else   # local (IT-1264): el nombre del equipo; sin ACME, así que sin correo
  [ -z "$CORREO_DADO" ] || uso "--correo-certificado solo se admite con --red publico (en red local no hay ACME)"
  CORREO_CERT=""
  [[ "$DOMINIO" =~ ^[A-Za-z0-9]([A-Za-z0-9.-]*[A-Za-z0-9])?$ ]] && ! es_ip "$DOMINIO" && [ "${DOMINIO,,}" != localhost ] && [[ "${DOMINIO,,}" != *.local ]] \
    || uso "--dominio, en red local, es el nombre del equipo (con o sin punto); no admite una IP, localhost ni .local"
  [ -z "$IP_CENTRAL" ] || [[ "$IP_CENTRAL" =~ ^([0-9]{1,3}\.){3}[0-9]{1,3}$ ]] || uso "--ip debe ser una dirección IPv4"
fi
if [ -n "$CERT_ARCHIVO" ] || [ -n "$LLAVE_CERT_ARCHIVO" ]; then
  [ -f "$CERT_ARCHIVO" ] && [ -f "$LLAVE_CERT_ARCHIVO" ] || uso "--certificado-archivo y --llave-certificado-archivo deben ser dos archivos que existan"
fi
[[ "$SERVICIO" =~ ^[a-z][a-z0-9-]{1,24}$ ]] || uso "--nombre-servicio: minúsculas, números y guion (2 a 25)"
[[ "$BASE" =~ ^[A-Za-z][A-Za-z0-9_]{0,40}$ ]] || uso "--base-datos: letras, números y guion bajo"
[[ "$PUERTO_INTERNO" =~ ^[0-9]+$ ]] && [ "$PUERTO_INTERNO" -ge 1024 ] && [ "$PUERTO_INTERNO" -le 65535 ] || uso "--puerto-interno no es válido (1024 a 65535)"
[[ "$MYSQL_PUERTO" =~ ^[0-9]+$ ]] || uso "--mysql-puerto no es válido"
case "$MYSQL_MODO" in existente|instalar) ;; *) uso "--mysql debe ser existente o instalar";; esac
if [ "$MYSQL_MODO" = instalar ]; then MYSQL_ANF=127.0.0.1; else MYSQL_ANF="${MYSQL_ANF:-127.0.0.1}"; fi
[[ "$MYSQL_ANF" =~ ^[A-Za-z0-9.:-]+$ ]] || uso "--mysql-anfitrion no es válido"
[[ "$RESP_HORA" =~ ^([01][0-9]|2[0-3]):[0-5][0-9]$ ]] || uso "--respaldo-hora debe ser HH:MM (24 horas)"
[[ "$RESP_DIAS" =~ ^[0-9]+$ ]] && [ "$RESP_DIAS" -ge 1 ] && [ "$RESP_DIAS" -le 3650 ] || uso "--respaldo-dias debe ser un número de 1 a 3650"
if [ -n "$RESP_DESTINO" ]; then
  [[ "$RESP_DESTINO" = /* ]] && [[ "$RESP_DESTINO" != *'..'* ]] && [[ "$RESP_DESTINO" =~ ^[A-Za-z0-9_./\ -]+$ ]] || uso "--respaldo-destino debe ser una ruta absoluta"
  RESP_DESTINO="${RESP_DESTINO%/}"
fi
case "$CLAVE_FIRMA" in
  ""|generar|ninguna) ;;
  archivo:?*) ;;
  *) uso "--clave-firma debe ser generar, archivo:<ruta> o ninguna";;
esac
if [ -z "$VERSION_INSTALADA" ]; then   # instalación nueva
  [ -n "$CLAVE_FIRMA" ] || uso "Falta --clave-firma generar|archivo:<ruta>|ninguna (sin omisión)"
  [ -n "$OP_CORREO" ] || uso "Falta --operador-correo"
  [ -n "$OP_ORG" ] || uso "Falta --operador-organizacion-nombre"
fi
[ -z "$ADMIN_CORREO" ] || [ -n "$ORG_CLIENTE" ] || uso "--admin-correo necesita --organizacion (el nombre de la organización cliente)"
[ -z "$ORG_CLIENTE" ] || [ -n "$ADMIN_CORREO" ] || uso "--organizacion necesita --admin-correo"
if [ "$MYSQL_MODO" = existente ] && [ ! -s "$CARPETA/secretos/mysql-migracion.clave" ]; then
  [ -n "$MYSQL_ADMIN_USU" ] && [ -n "${PLATAFORMA_MYSQL_ADMIN_CONTRASENA:-}" ] || uso "Con --mysql existente use --mysql-admin-usuario y la variable PLATAFORMA_MYSQL_ADMIN_CONTRASENA (solo esta vez; no se guarda)"
fi

# La contraseña de administrador de MySQL sale del entorno de una vez: ni comando.sh ni sus hijos la heredan.
ADMIN_CLAVE_MYSQL="${PLATAFORMA_MYSQL_ADMIN_CONTRASENA:-}"; unset PLATAFORMA_MYSQL_ADMIN_CONTRASENA

# ---------------------------------------------------------------- nombres derivados
DB_SISTEMA="$SERVICIO-db"; UNIDAD="$SERVICIO.service"; UNIDAD_MYSQL="$SERVICIO-mysql.service"; UNIDAD_CADDY="$SERVICIO-caddy.service"; USUARIO_CADDY="$SERVICIO-caddy"
[ ${#DB_SISTEMA} -le 32 ] && [ ${#USUARIO_CADDY} -le 32 ] || uso "--nombre-servicio es demasiado largo"
SEC="$CARPETA/secretos"; PKI="$CARPETA/pki"; FIRMA_DIR="$SEC/firma"
ARCHIVO_ENTORNO="$CONF/servidor.env"; SERVIDOR_BIN="$CARPETA/servidor/Plataforma.Anfitrion.Central"
ARCHIVO_FIRMA="$FIRMA_DIR/firma-versiones.pem"; ARCHIVO_PUBLICA_FIRMA="$PKI/firma-versiones.pub"
APP_USUARIO="central_app"; MIG_USUARIO="central_mig"
CAMBIO_ENTORNO=0

# ---------------------------------------------------------------- validaciones del sistema (§5): se niegan con 3 antes de cambiar nada
[ "$(uname -s)" = Linux ] && [ "$(uname -m)" = x86_64 ] || niega "Sistema no soportado: el central es para Linux x86_64."
[ -d /run/systemd/system ] || niega "Sistema no soportado: se necesita systemd."
[ "$(id -u)" -eq 0 ] || niega "Se necesitan permisos de administrador (root): use sudo."
for c in openssl curl tar xz sha256sum ss runuser gzip flock stat od sed getent awk grep ldd install mktemp useradd; do
  command -v "$c" > /dev/null || niega "Falta el programa '$c'."
done
if [ "$MYSQL_MODO" = existente ]; then
  for c in mysql mysqldump; do command -v "$c" > /dev/null || niega "Falta el programa '$c' (cliente de MySQL 8.4)."; done
fi
[ -f "$PAQUETE/VERSION" ] && [ -f "$PAQUETE/HUELLA" ] && [ -d "$PAQUETE/servidor" ] && [ -d "$PAQUETE/portal" ] || niega "Esto no es la carpeta de un paquete del instalador del central."
[ "$PAQUETE" != "$CARPETA" ] || niega "Corra el instalador desde la carpeta del paquete, no desde la carpeta de la instalación."
# IT-731 (B4): el paquete se copia UNA vez a una carpeta 700 de root; la huella se calcula y todo lo demás se lee de esa copia, no del original
# (que puede estar en un volumen ajeno o cambiar durante los más de 30 minutos que puede tardar una actualización con respaldo).
PAQUETE_ORIGEN="$PAQUETE"
COPIA_PAQUETE="$(mktemp -d /var/tmp/plataforma-paquete.XXXXXX)"; chmod 700 "$COPIA_PAQUETE"   # disco, no tmpfs; root, 700
trap 'rm -rf "$COPIA_PAQUETE"' EXIT; trap 'exit 129' HUP; trap 'exit 130' INT; trap 'exit 143' TERM
cp -a "$PAQUETE_ORIGEN/." "$COPIA_PAQUETE/" || niega "No se pudo copiar el paquete a una carpeta temporal."
PAQUETE="$COPIA_PAQUETE"
VERSION="$(tr -d '[:space:]' < "$PAQUETE/VERSION")"; HUELLA="$(tr -d '[:space:]' < "$PAQUETE/HUELLA")"
[ "$(calcular_huella "$PAQUETE")" = "$HUELLA" ] || niega "El paquete está alterado o incompleto (la huella no coincide)."
! hay_fiscal_en_entorno || niega "Hay variables de datos fiscales del PAC en el entorno: el central nunca timbra (DEC-276). Quítelas."
! hay_fiscal_en_configuracion "$CARPETA" || niega "Hay certificados (CSD) o variables fiscales del PAC en $CONF: el central nunca timbra (DEC-276)."
! camino_con_enlaces "$CARPETA" || niega "Un componente de '$CARPETA' es un enlace simbólico."
! es_carpeta_de_sucursal "$CARPETA" || niega "'$CARPETA' es una instalación de sucursal: central y sucursal no comparten carpeta."
! hay_unidad_de_sucursal || niega "Esta máquina ya tiene el servicio plataforma-sucursal: central y sucursal no comparten máquina (DEC-287)."
if [ "$(valor_guardado ROL)" != "" ] && [ "$(valor_guardado ROL)" != central ]; then niega "'$CARPETA' tiene ROL=$(valor_guardado ROL), no es un central."; fi
PUERTOS_PUBLICOS="80 443"; [ "$RED" != local ] || PUERTOS_PUBLICOS="443"
for p in $PUERTOS_PUBLICOS; do
  if puerto_escucha "$p"; then
    otros="$(procesos_en_puerto "$p" | grep -vx caddy || true)"
    [ -z "$otros" ] || niega "El puerto $p lo ocupa otro proceso ($(printf '%s' "$otros" | tr '\n' ' '))."
    systemctl is-active --quiet "$UNIDAD_CADDY" 2> /dev/null || niega "El puerto $p lo ocupa un Caddy que no es el de esta instalación."
  fi
done
if [ "$RED" = publico ] && [ "$CERT_MODO" = acme ]; then
  dominio_resuelve_aqui "$DOMINIO" || niega "El dominio '$DOMINIO' no resuelve a una IP de este equipo (revise su DNS)."
  # IT-1264: en una instalación nueva o con --cambiar-red debe ser una IP PÚBLICA; al repetir o actualizar se conserva la regla de hoy (CA-24).
  if [ -z "$VERSION_INSTALADA" ] || [ "$CAMBIAR_RED" = 1 ]; then
    dominio_resuelve_a_ip_publica_aqui "$DOMINIO" || niega "El dominio '$DOMINIO' resuelve a una IP privada de este equipo, no pública. Con --red publico Let's Encrypt necesita una IP pública (use --red local si el central va en red local)."
  fi
fi
if [ "$RED" = local ]; then
  if [ -n "$IP_CENTRAL" ]; then
    ip_es_privada "$IP_CENTRAL" || niega "--ip $IP_CENTRAL es una IP pública. Use la IP privada de este equipo (10.x, 172.16-31.x, 192.168.x) o la de una VPN (100.64.0.0/10), no la del router."
    grep -qxF "$IP_CENTRAL" <<< "$(direcciones_locales)" || niega "--ip $IP_CENTRAL no es una dirección de este equipo (no use la IP del router ni la de otro equipo)."
  fi
  getent ahosts "$DOMINIO" > /dev/null 2>&1 || aviso "El nombre '$DOMINIO' no resuelve en este equipo: las sucursales necesitan un registro en el DNS o el router, o 'confiar-central --ip-central' en cada una."
  # Repetir con un nombre o IP que la autoridad ya guardada no admite: se niega y dice qué opción usar.
  if [ -s "$PKI/autoridad-central.crt" ] && ! autoridad_admite "$DOMINIO" "$IP_CENTRAL"; then
    niega "La autoridad de este central no admite el nombre '$DOMINIO'${IP_CENTRAL:+ con la IP $IP_CENTRAL}. Repita con el nombre y la IP con que se instaló, o reinstale el central (cambiar el nombre obliga a enlazar de nuevo las sucursales)."
  fi
fi
case "$CLAVE_FIRMA" in
  archivo:*) clave_firma_valida "${CLAVE_FIRMA#archivo:}" || niega "'${CLAVE_FIRMA#archivo:}' no es una clave privada ECDSA P-256 (una pública, una RSA o una P-384 no sirven).";;
esac
# Reemplazar la clave existente exige una confirmación escrita, antes de cambiar nada.
CONFIRMO_REEMPLAZO=0
if [ "$REEMPLAZAR_FIRMA" = 1 ] && [ -s "$ARCHIVO_FIRMA" ] && { [ "${CLAVE_FIRMA%%:*}" = generar ] || [ "${CLAVE_FIRMA%%:*}" = archivo ]; }; then
  echo "Se va a REEMPLAZAR la clave de firma de versiones. Hay que repetir --clave-publica-versiones en TODAS las sucursales." >&2
  echo "Para continuar escriba REEMPLAZAR:" >&2
  [ "$(leer_linea)" = "REEMPLAZAR" ] || niega "No se confirmó el reemplazo de la clave de firma."
  CONFIRMO_REEMPLAZO=1
fi
TMP_MYSQL="$(mktemp -d)"; chmod 700 "$TMP_MYSQL"
MY_ADMIN="$TMP_MYSQL/admin.cnf"; MY_APP="$TMP_MYSQL/aplicacion.cnf"; MY_MIG="$TMP_MYSQL/migracion.cnf"
CLIENTE_MYSQL="$(command -v mysql || true)"; DUMP_MYSQL="$(command -v mysqldump || true)"
mysql_app() { "$CLIENTE_MYSQL" --defaults-extra-file="$MY_APP" --default-character-set=utf8mb4 "$@"; }
mysql_mig() { "$CLIENTE_MYSQL" --defaults-extra-file="$MY_MIG" --default-character-set=utf8mb4 "$@"; }
mysql_admin() { "$CLIENTE_MYSQL" --defaults-extra-file="$MY_ADMIN" --default-character-set=utf8mb4 "$@"; }
trap 'rm -rf "$TMP_MYSQL" "$COPIA_PAQUETE"' EXIT
if [ "$MYSQL_MODO" = existente ] && [ ! -s "$SEC/mysql-migracion.clave" ]; then
  escribir_cnf_admin
  mysql_admin -e "SELECT 1" > /dev/null 2>&1 || niega "No se pudo conectar a MySQL como administrador."
  comprobar_base_elegida "$MY_ADMIN" "$CLIENTE_MYSQL"
fi
exec 9> /run/plataforma-central-instalar.lock
flock -n 9 || niega "Ya hay otra instalación del central en curso."

# ---------------------------------------------------------------- modo: nueva, igual o actualizar
if [ -z "$VERSION_INSTALADA" ]; then MODO=nueva
elif [ "$VERSION_INSTALADA" = "$VERSION" ]; then
  [ "$(tr -d '[:space:]' < "$CARPETA/HUELLA" 2> /dev/null || true)" = "$HUELLA" ] || niega "La versión $VERSION ya está instalada pero con otro contenido. Cambie el número de versión del paquete."
  MODO=igual
else MODO=actualizar; fi
if [ "$MODO" = actualizar ]; then
  # Punto de llamada de IT-716: lib/actualizar.sh define actualizar_central. Sin él, no se hace nada.
  if [ -f "$PAQUETE/lib/actualizar.sh" ]; then
    # shellcheck source=/dev/null
    . "$PAQUETE/lib/actualizar.sh"
    actualizar_central
    exit $?
  fi
  printf 'AVISO: actualizar de %s a %s necesita lib/actualizar.sh (IT-716), que este paquete aún no trae. No se cambió nada.\n' "$VERSION_INSTALADA" "$VERSION" >&2
  exit 4
fi

# ---------------------------------------------------------------- carpeta, usuario y registro
mkdir -p "$CARPETA"; mkdir -p "$SEC" "$PKI" "$CONF" "$CARPETA/registro" "$CARPETA/datos"
# Nada de enlaces ni de dueños ajenos: las carpetas de la instalación son de root.
for d in "$CARPETA" "$SEC" "$PKI" "$CONF" "$CARPETA/registro" "$CARPETA/datos"; do
  [ -d "$d" ] && [ ! -L "$d" ] || die "'$d' no es una carpeta normal (¿es un enlace?). No se sigue."
  chown root:root "$d"
done
chmod 755 "$CARPETA"; chmod 711 "$SEC"; chmod 700 "$CONF"; chmod 750 "$CARPETA/registro"
ARCHIVO_REGISTRO="$CARPETA/registro/instalacion.log"
info "Instalación $MODO de la versión $VERSION en $CARPETA (servicio $SERVICIO)"
getent passwd "$SERVICIO" > /dev/null || useradd --system --no-create-home --home-dir /nonexistent --shell /usr/sbin/nologin "$SERVICIO"
getent passwd "$USUARIO_CADDY" > /dev/null || useradd --system --no-create-home --home-dir /nonexistent --shell /usr/sbin/nologin "$USUARIO_CADDY"
chown root:"$USUARIO_CADDY" "$PKI"; chmod 750 "$PKI"

# Marca de rol y parámetros (sin secretos): el instalador de sucursal se niega sobre esta carpeta desde aquí.
escribir_si_cambia "$PARAMETROS" 600 root:root "ROL=central
SERVICIO=$SERVICIO
BASE_DATOS=$BASE
DOMINIO=$DOMINIO
CORREO_CERTIFICADO=$CORREO_CERT
CERTIFICADO=$CERT_MODO
RED=$RED
IP=$([ "$RED" = local ] && printf %s "${IP_CENTRAL:-}")
PUERTO_INTERNO=$PUERTO_INTERNO
MYSQL_MODO=$MYSQL_MODO
MYSQL_ANFITRION=$MYSQL_ANF
MYSQL_PUERTO=$MYSQL_PUERTO
RESPALDO_DESTINO=$RESP_DESTINO
RESPALDO_HORA=$RESP_HORA
RESPALDO_DIAS=$RESP_DIAS" || true

# ---------------------------------------------------------------- archivos del paquete (solo en una instalación nueva)
if [ "$MODO" = nueva ]; then
  info "Copiando el paquete a $CARPETA"
  [ -z "$(find "$PAQUETE" ! -type f ! -type d -print -quit)" ] || die "El paquete trae enlaces o archivos especiales que su huella no cubre. No se instala."
  for x in "$PAQUETE"/*; do
    n="$(basename "$x")"
    case "$n" in VERSION|HUELLA) continue;; esac
    rm -rf "${CARPETA:?}/$n"; cp -a "$x" "$CARPETA/$n"
  done
  for x in "$PAQUETE"/*; do
    n="$(basename "$x")"
    case "$n" in VERSION|HUELLA) continue;; esac
    chown -R root:root "$CARPETA/$n"
  done
  chmod 755 "$SERVIDOR_BIN"
fi

# ---------------------------------------------------------------- secretos (nunca en el paquete ni en el repositorio)
APP_CLAVE="$(secreto mysql-aplicacion.clave 32)"
MIG_CLAVE="$(secreto mysql-migracion.clave 32)"
# Las llaves del portal se generan solo si no existen: perder la adicional invalida las contraseñas del portal.
LLAVE_PORTAL="$(guardado "$ARCHIVO_ENTORNO" Plataforma__Portal__LlaveDeSecretos || true)"
CLAVE_PORTAL="$(guardado "$ARCHIVO_ENTORNO" Plataforma__Portal__ClaveAdicional || true)"
[ -n "$LLAVE_PORTAL" ] || LLAVE_PORTAL="$(openssl rand -base64 32)"
[ -n "$CLAVE_PORTAL" ] || CLAVE_PORTAL="$(openssl rand -base64 32)"
( umask 077
  printf '[client]\nhost=%s\nport=%s\nuser=%s\npassword=%s\n' "$MYSQL_ANF" "$MYSQL_PUERTO" "$APP_USUARIO" "$APP_CLAVE" > "$MY_APP"
  printf '[client]\nhost=%s\nport=%s\nuser=%s\npassword=%s\n' "$MYSQL_ANF" "$MYSQL_PUERTO" "$MIG_USUARIO" "$MIG_CLAVE" > "$MY_MIG" )

# ---------------------------------------------------------------- MySQL
if [ "$MYSQL_MODO" = instalar ]; then
  puerto_escucha "$MYSQL_PUERTO" && ! systemctl is-active --quiet "$UNIDAD_MYSQL" 2> /dev/null && die "El puerto $MYSQL_PUERTO (MySQL) está ocupado. Use --mysql-puerto."
  enlazar_libaio
  instalar_mysql_local
else
  [ -n "$CLIENTE_MYSQL" ] || die "Falta el cliente mysql."
fi
preparar_base

# ---------------------------------------------------------------- clave de firma, configuración y migraciones
poner_clave_firma() {  # ORIGEN o vacío para generar. Todo se arma en una carpeta de root y solo el mv final entra a la del servicio (sin seguir enlaces).
  local tmp pub
  [ ! -L "$FIRMA_DIR" ] && [ ! -L "$ARCHIVO_FIRMA" ] || die "$FIRMA_DIR o la clave de firma es un enlace simbólico. No se sigue."
  tmp="$(mktemp "$SEC/.firma.XXXXXX")"; pub="$(mktemp "$PKI/.publica.XXXXXX")"
  if [ -n "$1" ]; then cp "$1" "$tmp" || die "No se pudo copiar la clave de firma."
  else openssl genpkey -algorithm EC -pkeyopt ec_paramgen_curve:P-256 -out "$tmp" 2> /dev/null || die "No se pudo generar la clave de firma."; fi
  openssl pkey -in "$tmp" -pubout -out "$pub" 2> /dev/null || die "No se pudo derivar la clave pública de firma."
  chown "$SERVICIO":"$SERVICIO" "$tmp"; chmod 400 "$tmp"; chmod 644 "$pub"; chown root:root "$pub"
  if [ -s "$ARCHIVO_FIRMA" ]; then mv -f "$ARCHIVO_FIRMA" "$FIRMA_DIR/anterior-$(date -u +%Y%m%d%H%M%S).pem"; fi
  mv -fT "$tmp" "$ARCHIVO_FIRMA"; mv -fT "$pub" "$ARCHIVO_PUBLICA_FIRMA"
  rm -f "$CONF/firma-copias-confirmadas"
}
[ ! -L "$FIRMA_DIR" ] || die "$FIRMA_DIR es un enlace simbólico. No se sigue."
mkdir -p "$FIRMA_DIR"; chown "$SERVICIO":"$SERVICIO" "$FIRMA_DIR"; chmod 700 "$FIRMA_DIR"
FIRMA_NUEVA=0
case "$CLAVE_FIRMA" in
  generar|archivo:*)
    if [ ! -s "$ARCHIVO_FIRMA" ] || [ "$CONFIRMO_REEMPLAZO" = 1 ]; then
      if [ "$CLAVE_FIRMA" = generar ]; then poner_clave_firma ""; else poner_clave_firma "${CLAVE_FIRMA#archivo:}"; fi
      FIRMA_NUEVA=1
      [ "$CONFIRMO_REEMPLAZO" = 0 ] || aviso "Se reemplazó la clave de firma: repita --clave-publica-versiones con la nueva en TODAS las sucursales."
    else
      info "La clave de firma ya existe; no se reemplaza (use --reemplazar-clave-firma)."
    fi;;
esac
escribir_entorno
escribir_comando
if [ "$MODO" = nueva ]; then
info "Aplicando las migraciones (comando migrar)"
RC_MIG=0
migrar_primera_instalacion "$CONF/instalacion-incompleta" "${MYSQL_ANF:-local}:${MYSQL_PUERTO:-}:$BASE" "$MY_MIG" "$CLIENTE_MYSQL" "$BASE" "$CARPETA/comando.sh" migrar < /dev/null || RC_MIG=$?
[ "$RC_MIG" -eq 0 ] || die "$(texto_migracion_fallida "$RC_MIG")"
fi

# ---------------------------------------------------------------- servicio
if escribir_unidad || [ "$CAMBIO_ENTORNO" = 1 ]; then CAMBIO_SERVICIO=1; else CAMBIO_SERVICIO=0; fi
systemctl enable "$UNIDAD" > /dev/null 2>&1
if ! systemctl is-active --quiet "$UNIDAD"; then systemctl start "$UNIDAD"
elif [ "$CAMBIO_SERVICIO" = 1 ]; then systemctl restart "$UNIDAD"; fi

# ---------------------------------------------------------------- Caddy y cortafuegos
[ "$RED" != local ] || [ "$CERT_MODO" = archivo ] || preparar_red_local   # IT-1264: autoridad y primer certificado
instalar_caddy
[ "$RED" = local ] || abrir_puerto_publico 80
abrir_puerto_publico 443
[ "$RED" != local ] || [ "$CAMBIAR_RED" = 0 ] || cerrar_puerto_publico 80   # IT-1264: de publico a local el 80 ya no se usa

# ---------------------------------------------------------------- ceremonia de la clave de firma (§2.2)
FIRMA_TEXTO="sin clave de firma"
if [ -s "$ARCHIVO_FIRMA" ]; then
  FIRMA_HUELLA="$(huella_firma "$ARCHIVO_FIRMA")"; FIRMA_TEXTO="huella SHA-256 $FIRMA_HUELLA"
  if [ ! -e "$CONF/firma-copias-confirmadas" ]; then
    cat >&2 <<EOF

==== CLAVE DE FIRMA DE VERSIONES: custodia ====
La clave privada está en $ARCHIVO_FIRMA (solo la lee el servicio). Huella de la pública: $FIRMA_HUELLA
Si se pierde, hay que reconfigurar TODAS las sucursales. Ahora, en esta misma sesión:
  1. Saque dos copias CIFRADAS de ese archivo (por ejemplo con 'openssl enc -aes-256-cbc -pbkdf2 -salt').
  2. Guárdelas en dos lugares distintos, fuera de este servidor.
  3. Escriba COPIAS HECHAS y Enter.
EOF
    if [ "$(leer_linea)" = "COPIAS HECHAS" ]; then ( umask 077; : > "$CONF/firma-copias-confirmadas" )
    else aviso "No se confirmaron las copias de la clave de firma (COPIAS HECHAS). Se repetirá este aviso en cada corrida."; fi
  fi
fi
[ -s "$ARCHIVO_FIRMA" ] || { [ "$CLAVE_FIRMA" != ninguna ] || aviso "Sin clave de firma: el central no publica versiones hasta que la ponga (--clave-firma)."; }

# ---------------------------------------------------------------- avisos del sistema y llamadas a IT-717
[ "$CERT_MODO" != archivo ] || aviso "Certificado de PRUEBA (--certificado-archivo): no es para producción; las sucursales lo rechazarán."
revisar_ssh_y_actualizaciones
# shellcheck source=/dev/null
configurar_renovacion_certificado || aviso "La renovación diaria del certificado no quedó programada."   # IT-1266: solo en red local; en publico quita lo que hubiera
[ ! -f "$PAQUETE/lib/alerta-certificado.sh" ] || { . "$PAQUETE/lib/alerta-certificado.sh"; configurar_alerta_certificado || aviso "La alerta del certificado no quedó programada."; }
if [ -n "$RESP_DESTINO" ]; then
  if [ -f "$PAQUETE/lib/respaldo-remoto.sh" ]; then
    # shellcheck source=/dev/null
    . "$PAQUETE/lib/respaldo-remoto.sh"
    configurar_respaldo_remoto || aviso "El respaldo remoto no quedó configurado."
    [ "$RED" != local ] || aviso "$(aviso_llave_autoridad)"
  else
    aviso "El respaldo remoto ($RESP_DESTINO) necesita lib/respaldo-remoto.sh (IT-717), que este paquete aún no trae."
  fi
else
  aviso "Sin destino de respaldo (--respaldo-destino): no hay respaldo programado."
  [ "$RED" != local ] || aviso "Sin destino de respaldo, la pérdida de la llave de la autoridad obliga a reinstalar la confianza en todas las sucursales. $(aviso_llave_autoridad)"
fi

# ---------------------------------------------------------------- comprobación final (§5)
verificar_instalacion || die "La comprobación final falló. El servicio y Caddy quedan instalados; revise 'journalctl -u $UNIDAD'."
VENCE="$(vencimiento_certificado)"

# ---------------------------------------------------------------- primeros accesos (solo en una instalación nueva); su salida va solo a la terminal
if [ "$MODO" = nueva ]; then
  if [ ! -e "$CONF/primer-operador.hecho" ]; then
    echo "== Primer operador (la invitación se muestra UNA vez; guárdela ahora)"
    "$CARPETA/comando.sh" crear-operador --correo "$OP_CORREO" --organizacion-nombre "$OP_ORG" || die "No se pudo crear el primer operador. Repita con $CARPETA/comando.sh crear-operador."
    ( umask 077; : > "$CONF/primer-operador.hecho" )
  fi
  if [ -n "$ADMIN_CORREO" ] && [ ! -e "$CONF/primer-administrador.hecho" ]; then
    echo "== Primer administrador de la organización cliente"
    "$CARPETA/comando.sh" invitar-administrador --correo "$ADMIN_CORREO" --nombre "$ORG_CLIENTE" || die "No se pudo invitar al administrador. Repita con $CARPETA/comando.sh invitar-administrador."
    ( umask 077; : > "$CONF/primer-administrador.hecho" )
  fi
fi

# ---------------------------------------------------------------- la versión se anota al final: una corrida a medias se repite como nueva
if [ "$MODO" = nueva ]; then
  printf '%s\n' "$HUELLA" > "$CARPETA/HUELLA.nueva" && mv -f "$CARPETA/HUELLA.nueva" "$CARPETA/HUELLA"
  printf '%s\n' "$VERSION" > "$CARPETA/VERSION.nueva" && mv -f "$CARPETA/VERSION.nueva" "$CARPETA/VERSION"
fi
info "Central $VERSION instalado: https://$DOMINIO (salud y portal responden). Certificado vence: ${VENCE:-desconocido}. Clave de firma: $FIRMA_TEXTO."
if [ ${#AVISOS[@]} -gt 0 ]; then
  info "Terminó con ${#AVISOS[@]} aviso(s): revíselos arriba."
  exit 4
fi
exit 0
