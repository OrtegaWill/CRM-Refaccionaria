#!/usr/bin/env bash
# IT-1268 (enmienda de SPEC-INS-001, DEC-342 §6; CA-31 a CA-35): la sucursal en servidor público (--red publico), de verdad: una sucursal REAL en un
# contenedor Ubuntu 24.04 con systemd y ufw, un emisor ACME de PRUEBA (Pebble, validando por el puerto 80) y dos «PC» (una permitida y una ajena).
# Prueba: las negativas con 3 sin cambiar nada (CA-33), la instalación, la cadena completa que valida una PC con solo la raíz (CA-31, CA-34), la
# lista de IP por IPv4 e IPv6 y el puerto 80 (CA-32), la renovación sin reiniciar y el aviso si falla (CA-34) y que repetir sin --red no cambia nada.
# Let's Encrypt, un VPS y el DNS real se comprueban a mano, con acta, en la primera instalación (la raíz del emisor de prueba solo vale aquí).
# Uso: probar-sucursal-publica-linux.sh --paquete P.tar.gz [--paquete-mysql F] [--solo-sintaxis]
# Cambia el equipo (crea contenedores y una red de Docker propios): corre en la VM del ejecutor o en una máquina desechable, y solo limpia lo que creó.
# Sale 0 si todo pasa, 1 si algo falla y 2 por uso. Cada comprobación imprime «PASA   …» o «FALLA  …». Datos y nombres ficticios.
set -uo pipefail
PAQUETE=""; PAQ_MYSQL=""; SOLO_SINTAXIS=0; SOLO_NEGATIVAS=0
uso() { echo "$*" >&2; echo "Uso: probar-sucursal-publica-linux.sh --paquete P.tar.gz [--paquete-mysql F] [--solo-negativas] [--solo-sintaxis]" >&2; exit 2; }
while [ $# -gt 0 ]; do
  case "$1" in
    --paquete) PAQUETE="${2:-}"; shift 2;;
    --paquete-mysql) PAQ_MYSQL="${2:-}"; shift 2;;
    --solo-sintaxis) SOLO_SINTAXIS=1; shift;;
    --solo-negativas) SOLO_NEGATIVAS=1; shift;;   # solo la sección 1 (no instala MySQL ni pide certificados): para correr rápido las mutaciones
    *) uso "Opción desconocida: $1";;
  esac
done
if [ "$SOLO_SINTAXIS" = 1 ]; then bash -n "${BASH_SOURCE[0]}" && echo "Solo sintaxis: correcta (no se montó nada)."; exit 0; fi
[ -f "$PAQUETE" ] || uso "Falta --paquete (el .tar.gz de la sucursal para Linux)"
[ -z "$PAQ_MYSQL" ] || [ -f "$PAQ_MYSQL" ] || uso "No existe --paquete-mysql $PAQ_MYSQL"
command -v docker > /dev/null 2>&1 || uso "Hace falta Docker"
exec < /dev/null   # lo que necesite entrada la recibe con su propio «<<»; docker exec -i no debe leer del terminal

PEBBLE_IMAGEN="${PEBBLE_IMAGEN:-ghcr.io/letsencrypt/pebble@sha256:0c81f05db371f436c97fb894bd6d2ab8fc9c8e2ce40f8bef8a8e15941bcd75ef}"   # Pebble v2.10.3, por su suma
ID="sp$$"; DOM="sucursal.publica.test"   # NO es nombre de Docker salvo el alias que usa el emisor de prueba para llegar a la sucursal
RED="$ID-red"; ST="$ID-sucursal"; PEB="$ID-pebble"; PC="$ID-pc"; AJENO="$ID-ajeno"; IMAGEN="$ID-imagen"
IP_S4="198.51.100.10"; IP_P4="198.51.100.20"; IP_A4="198.51.100.30"   # TEST-NET-2: «públicas» a ojos del instalador, solo dentro de esta red
IP_S6="fd00:5100::10"; IP_P6="fd00:5100::20"; IP_A6="fd00:5100::30"
FRASE="SIN INTERNET NO SE VENDE"
FALLAS=0
pasa() { echo "PASA   $*"; }
falla() { echo "FALLA  $*" >&2; FALLAS=$((FALLAS + 1)); }
parar() { echo "FALLA  $*" >&2; exit 1; }
T="$(mktemp -d)"
limpiar() { docker rm -f "$ST" "$PEB" "$PC" "$AJENO" > /dev/null 2>&1 || true; docker network rm "$RED" > /dev/null 2>&1 || true; docker rmi -f "$IMAGEN" > /dev/null 2>&1 || true; rm -rf "$T"; }
[ -n "${PLATAFORMA_PRUEBA_CONSERVAR:-}" ] || trap limpiar EXIT   # solo para depurar a mano: deja los contenedores

# ---------------------------------------------------------------- montaje
cat > "$T/Dockerfile" << 'DOCKER'
FROM ubuntu:24.04
ENV container=docker DEBIAN_FRONTEND=noninteractive
RUN apt-get update && apt-get install -y --no-install-recommends systemd systemd-sysv dbus ca-certificates curl openssl iproute2 iptables ufw netcat-openbsd \
      libaio1t64 libnuma1 libncurses6 tar xz-utils gzip procps sudo cron util-linux && rm -rf /var/lib/apt/lists/*
STOPSIGNAL SIGRTMIN+3
CMD ["/sbin/init"]
DOCKER
docker build -q -t "$IMAGEN" "$T" > /dev/null || parar "no se pudo construir la imagen de prueba"
docker network create "$RED" > /dev/null || parar "no se pudo crear la red de Docker"
# El emisor de prueba (Pebble): valida por el 80, con certificados de 150 s para ver una renovación en minutos y no en meses.
mkdir -p "$T/peb"
cat > "$T/peb/pebble.json" << 'JSON'
{ "pebble": { "listenAddress": "0.0.0.0:14000", "managementListenAddress": "0.0.0.0:15000",
  "certificate": "test/certs/localhost/cert.pem", "privateKey": "test/certs/localhost/key.pem",
  "httpPort": 80, "tlsPort": 443, "ocspResponderURL": "", "externalAccountBindingRequired": false,
  "retryAfter": { "authz": 1, "order": 1 }, "keyAlgorithm": "ecdsa",
  "profiles": { "default": { "description": "de prueba", "validityPeriod": 150 } } } }
JSON
docker run -d --name "$PEB" --network "$RED" --network-alias pebble -e PEBBLE_VA_NOSLEEP=1 -v "$T/peb:/cfg:ro" "$PEBBLE_IMAGEN" -config /cfg/pebble.json > /dev/null \
  || parar "no arrancó el emisor de prueba (Pebble)"
arrancar() {  # nombre [alias]
  docker run -d --name "$1" --hostname "$1" --network "$RED" ${2:+--network-alias "$2"} --privileged --cgroupns=host -v /sys/fs/cgroup:/sys/fs/cgroup:rw \
    --tmpfs /run --tmpfs /run/lock --tmpfs /opt:rw,exec,size=4g "$IMAGEN" /sbin/init > /dev/null || parar "no arrancó el contenedor $1"
}
arrancar "$ST" "$DOM"; arrancar "$PC"; arrancar "$AJENO"
for c in "$ST" "$PC" "$AJENO"; do
  for _ in $(seq 1 60); do e="$(docker exec "$c" systemctl is-system-running 2> /dev/null)"; [ "$e" = running ] || [ "$e" = degraded ] && break; sleep 1; done
done
se() { docker exec -i -e PLATAFORMA_VM_DESECHABLE=1 "$ST" "$@"; }
pc() { docker exec -i "$PC" "$@"; }
ajeno() { docker exec -i "$AJENO" "$@"; }
# Direcciones «públicas» (TEST-NET-2 e IPv6 ULA) en la red de Docker, mismo segmento; y el dominio apuntando a la sucursal en cada uno.
for par in "$ST:$IP_S4:$IP_S6" "$PC:$IP_P4:$IP_P6" "$AJENO:$IP_A4:$IP_A6"; do
  c="${par%%:*}"; r="${par#*:}"; a4="${r%%:*}"; a6="${r#*:}"
  docker exec "$c" bash -c "sysctl -qw net.ipv6.conf.eth0.disable_ipv6=0 && ip addr add $a4/24 dev eth0 && ip -6 addr add $a6/64 dev eth0 nodad && printf '%s %s\n%s %s\n' '$IP_S4' '$DOM' '$IP_S6' '$DOM' >> /etc/hosts" \
    || parar "no se pudieron poner las direcciones en $c"
done
# ufw como lo dejaría un VPS bien cuidado: activo, niega la entrada, cubre IPv6 y deja el SSH (aquí, ninguno: se entra con docker exec).
ufw_base() { se bash -c "ufw --force reset > /dev/null; sed -i 's/^IPV6=.*/IPV6=yes/' /etc/default/ufw; ufw default deny incoming > /dev/null; ufw default allow outgoing > /dev/null; ufw --force enable > /dev/null" ; }
ufw_base || parar "no se pudo preparar ufw en la sucursal"
# La raíz de confianza del emisor de prueba (la de la conexión al directorio) y, después, la raíz que firma los certificados que emite.
docker cp "$PEB:/test/certs/pebble.minica.pem" "$T/minica.pem" 2> /dev/null || docker cp "$PEB:/test/certs/pebble.minica.pem" "$T/minica.pem" || parar "no se copió la raíz del directorio del emisor de prueba"
# La raíz con la que firma lo que emite Pebble cambia en cada corrida: se pide a su API de administración. El paquete de raíces (la del directorio más
# esa) es lo único que sabe la sucursal y las PC: nada del sistema.
for _ in $(seq 1 30); do curl -sk "https://$(docker inspect -f '{{(index .NetworkSettings.Networks "'"$RED"'").IPAddress}}' "$PEB"):15000/roots/0" > "$T/raiz.pem" 2> /dev/null; grep -q 'BEGIN CERTIFICATE' "$T/raiz.pem" && break; sleep 1; done
grep -q 'BEGIN CERTIFICATE' "$T/raiz.pem" || parar "no se pudo leer la raíz de los certificados del emisor de prueba"
cat "$T/minica.pem" "$T/raiz.pem" > "$T/raices.pem"
docker cp "$PAQUETE" "$ST:/root/sucursal.tar.gz" && docker cp "$T/raices.pem" "$ST:/root/minica.pem" || parar "no se copiaron los archivos a la sucursal"
se bash -c 'mkdir /root/p && tar -xzf /root/sucursal.tar.gz -C /root/p' || parar "no se desempacó el paquete"
MYSQL_S=(); if [ -n "$PAQ_MYSQL" ]; then docker cp "$PAQ_MYSQL" "$ST:/root/mysql.tar.xz" || parar "no se copió MySQL"; MYSQL_S=(--paquete-mysql /root/mysql.tar.xz); fi
for _ in $(seq 1 30); do grep -q newOrder <<< "$(se bash -c "curl -sk https://pebble:14000/dir" 2> /dev/null)" && break; sleep 1; done
grep -q newOrder <<< "$(se bash -c "curl -s --cacert /root/minica.pem https://pebble:14000/dir")" || parar "el emisor de prueba no responde en https://pebble:14000/dir"

# El instalador, con todos los datos del negocio; los parámetros de red van aparte. Imprime «rc=N» al final.
NEGOCIO=(--sucursal-nombre "Sucursal publica de prueba" --sucursal-codigo P1 --organizacion "Organizacion de prueba" --razon-social "Empresa de prueba SA"
         --identificador-fiscal XAXX010101000 --moneda MXN --zona-horaria America/Mexico_City --precios-con-impuesto si --admin-nombre-acceso admin
         --admin-nombre "Administrador de prueba" --primera-pc-nombre "Caja de prueba" --primera-pc-tipo caja "${MYSQL_S[@]}" --modo 1)
RED_BUENA=(--red publico --direccion "$DOM" --correo-certificado operador@prueba.test --permitir-desde "$IP_P4/32,$IP_P6/128"
           --confirmo-sin-internet "$FRASE" --acme-url https://pebble:14000/dir --acme-raiz /root/minica.pem)
inst() {  # argumentos de red; deja la salida en $T/sal.txt y el código en RC
  se bash -c "cd /root/p/plataforma-* && ./instalar.sh $(printf '%q ' "${NEGOCIO[@]}") $(printf '%q ' "$@")" > "$T/sal.txt" 2>&1; RC=$?
}
sin_cambios() { se bash -c '[ ! -e /opt/plataforma ] && [ ! -e /etc/systemd/system/plataforma-sucursal.service ] && [ ! -e /etc/systemd/system/plataforma-sucursal-emisor.service ] && ! id plataforma-sucursal-emisor > /dev/null 2>&1'; }
espera() {  # descripción código_esperado causa_en_el_texto argumentos…
  local d="$1" rc="$2" texto="$3"; shift 3
  inst "$@"
  if [ "$RC" != "$rc" ]; then falla "$d: debía salir con $rc y salió $RC ($(tail -2 "$T/sal.txt" | tr '\n' ' '))"; return; fi
  grep -qiE "$texto" "$T/sal.txt" || { falla "$d: salió $RC pero el motivo no dice «$texto» ($(tail -2 "$T/sal.txt" | tr '\n' ' '))"; return; }
  sin_cambios || { falla "$d: se negó pero cambió algo (existe /opt/plataforma, una unidad o el usuario del emisor)"; return; }
  pasa "$d (sale $RC y no cambia nada)"
}
PERMITE="$IP_P4/32,$IP_P6/128"
sin() { local o; for o in "$@"; do :; done; }   # (ayuda para leer)

# ---------------------------------------------------------------- 1. CA-33: se niega, sin cambiar nada, en cada caso (y ninguna opción lo salta)
espera "1a sin --permitir-desde" 3 "permitir-desde" --red publico --direccion "$DOM" --correo-certificado operador@prueba.test --confirmo-sin-internet "$FRASE" --acme-url https://pebble:14000/dir --acme-raiz /root/minica.pem
espera "1b con 0.0.0.0/0" 3 "todo internet" --red publico --direccion "$DOM" --correo-certificado operador@prueba.test --permitir-desde "$IP_P4/32,0.0.0.0/0" --confirmo-sin-internet "$FRASE"
espera "1c con ::/0" 3 "todo internet" --red publico --direccion "$DOM" --correo-certificado operador@prueba.test --permitir-desde "::/0" --confirmo-sin-internet "$FRASE"
for amplia in "203.0.113.7/0" "2001:db8::/0" "128.0.0.0/1" "8000::/1"; do   # B1: por longitud de prefijo, con cualquier dirección
  espera "1t con $amplia (equivale a abrir media internet o todo)" 3 "todo internet" --red publico --direccion "$DOM" --correo-certificado operador@prueba.test --permitir-desde "$IP_P4/32,$amplia" --confirmo-sin-internet "$FRASE"
done
espera "1d con un rango mal escrito" 3 "no es una IP" --red publico --direccion "$DOM" --correo-certificado operador@prueba.test --permitir-desde "198.51.100.300/24" --confirmo-sin-internet "$FRASE"
espera "1e sin la confirmación de que sin internet no se vende" 3 "sin internet" --red publico --direccion "$DOM" --correo-certificado operador@prueba.test --permitir-desde "$PERMITE"
espera "1f con la confirmación mal escrita" 3 "sin internet" --red publico --direccion "$DOM" --correo-certificado operador@prueba.test --permitir-desde "$PERMITE" --confirmo-sin-internet "sin internet no se vende"
espera "1g con una IP en lugar del dominio" 2 "UN solo dominio" --red publico --direccion "$IP_S4" --correo-certificado operador@prueba.test --permitir-desde "$PERMITE" --confirmo-sin-internet "$FRASE"
espera "1h con dos dominios" 2 "UN solo dominio" --red publico --direccion "$DOM,otro.publica.test" --correo-certificado operador@prueba.test --permitir-desde "$PERMITE" --confirmo-sin-internet "$FRASE"
espera "1i sin correo del certificado" 2 "correo-certificado" --red publico --direccion "$DOM" --permitir-desde "$PERMITE" --confirmo-sin-internet "$FRASE"
espera "1j con --puerto distinto del 443" 2 "443" --red publico --direccion "$DOM" --correo-certificado operador@prueba.test --permitir-desde "$PERMITE" --confirmo-sin-internet "$FRASE" --puerto 8443
espera "1k las opciones de publico con --red local" 2 "solo se usan con --red publico" --red local --direccion "$DOM" --permitir-desde "$PERMITE"
# Cortafuegos
se ufw disable > /dev/null 2>&1
espera "1l con el cortafuegos apagado" 3 "apagado" "${RED_BUENA[@]}"
ufw_base
se ufw allow 443/tcp > /dev/null 2>&1
espera "1m con una regla previa que abre el 443 a todos" 3 "cualquiera" "${RED_BUENA[@]}"
ufw_base
se bash -c "ufw allow 440:450/tcp > /dev/null"
espera "1n con una regla previa que abre un rango que incluye el 443" 3 "cualquiera" "${RED_BUENA[@]}"
ufw_base
se bash -c "ufw default allow incoming > /dev/null"
espera "1o con ufw que no niega la entrada por omisión" 3 "niega por omisión" "${RED_BUENA[@]}"
ufw_base
se bash -c "sed -i 's/^IPV6=.*/IPV6=no/' /etc/default/ufw && ufw reload > /dev/null"
espera "1p con ufw sin IPv6" 3 "IPv6" "${RED_BUENA[@]}"
ufw_base
# El dominio debe resolver a una IP pública de ESTE equipo
se bash -c "sed -i '/$DOM/d' /etc/hosts" 2> /dev/null || se bash -c "grep -v '$DOM' /etc/hosts > /tmp/h && cat /tmp/h > /etc/hosts"
espera "1q con un dominio que no resuelve a una IP pública de este equipo" 3 "no resuelve a una IP pública" "${RED_BUENA[@]}"
se bash -c "printf '%s %s\n%s %s\n' '$IP_S4' '$DOM' '$IP_S6' '$DOM' >> /etc/hosts"
# El modo 3 no va en publico
RED_M3=("${RED_BUENA[@]}"); NEG_AUX=("${NEGOCIO[@]}")
# (el modo 3 trae su propia organización: se prueba por separado, sin los datos del negocio)
se bash -c "cd /root/p/plataforma-* && ./instalar.sh --modo 3 $(printf '%q ' "${RED_M3[@]}")" > "$T/sal.txt" 2>&1; RC=$?
{ [ "$RC" = 3 ] && grep -qi "demostración" "$T/sal.txt" && sin_cambios; } && pasa "1r el modo 3 (demostración) no se instala en publico (sale 3 y no cambia nada)" || falla "1r el modo 3 en publico debía negarse con 3 sin cambiar nada (salió $RC)"


# CA-35 (simulado): una sucursal YA instalada antes de esta versión (sin RED guardada) y repetida sin --red sigue como local: no exige lista, correo ni
# confirmación. Se deja un estado «instalado» mínimo y se mira que el instalador NO se niegue por la red (lo que pase después, con ese estado falso, da igual).
se bash -c 'mkdir -p /opt/plataforma/configuracion && echo 0.0.0-anterior > /opt/plataforma/VERSION && echo 0 > /opt/plataforma/HUELLA && printf "SERVICIO=plataforma-sucursal\n" > /opt/plataforma/configuracion/parametros-instalacion.env'
inst --direccion "$DOM"
if grep -qiE "permitir-desde|--red|cambiar-red|correo-certificado|SIN INTERNET|publico" "$T/sal.txt"; then falla "1s una sucursal instalada sin RED guardada, repetida sin --red, no debía pedir nada de la red pública ($(head -3 "$T/sal.txt" | tr '\n' ' '))"
else pasa "1s una sucursal ya instalada sin RED, repetida sin --red, sigue como local (no pide lista, correo ni confirmación)"; fi
se bash -c 'rm -rf /opt/plataforma'

if [ "$SOLO_NEGATIVAS" = 1 ]; then
  if [ "$FALLAS" = 0 ]; then echo "Todas las negativas pasaron."; exit 0; fi
  echo "$FALLAS negativas fallaron." >&2; exit 1
fi

# ---------------------------------------------------------------- 2. instalar en publico
inst "${RED_BUENA[@]}"
if [ "$RC" != 0 ] && [ "$RC" != 4 ]; then tail -30 "$T/sal.txt" >&2; se journalctl -u plataforma-sucursal-emisor -n 30 --no-pager >&2 || true; parar "2 la sucursal en publico debía instalarse con 0 o 4 y salió $RC"; fi
pasa "2 la sucursal se instaló en publico con el certificado del emisor de prueba (sale $RC)"
se bash -c 'systemctl is-active --quiet plataforma-sucursal-emisor && systemctl is-active --quiet plataforma-sucursal && systemctl is-enabled --quiet plataforma-sucursal-certificado-publico.timer' \
  && pasa "2a el servidor, el emisor y la tarea de conversión están activos" || falla "2a el servidor, el emisor o la tarea de conversión no están activos"
se bash -c '[ ! -e /opt/plataforma/pki/autoridad-local.crt ] && [ ! -e /opt/plataforma/secretos/autoridad-local.key ]' && pasa "2b no se creó una autoridad local" || falla "2b se creó una autoridad local en publico"
se bash -c "grep -q '^RED=publico\$' /opt/plataforma/configuracion/parametros-instalacion.env && grep -q '^PERMITIR_DESDE=' /opt/plataforma/configuracion/parametros-instalacion.env" && pasa "2c quedó guardado RED=publico y la lista permitida" || falla "2c no quedó guardada la red ni la lista"
# El 443 es del servidor (sin proxy delante, ADR-018): el único proceso que escucha en el 443; el 80 no escucha nadie.
ESCUCHA443="$(se bash -c "ss -ltnpH 'sport = :443'" | grep -o 'users:(([^)]*)' | head -2 | tr '\n' ' ')"
ESCUCHA80="$(se bash -c "ss -ltnpH 'sport = :80'" | grep -o 'users:(([^)]*)' | head -2 | tr '\n' ' ')"
{ grep -q 'Plataforma.Anfi' <<< "$ESCUCHA443" && ! grep -q caddy <<< "$ESCUCHA443"; } && pasa "2d en el 443 escucha el servidor y no el emisor (sin proxy delante)" || falla "2d en el 443 debía escuchar solo el servidor ($ESCUCHA443)"
{ grep -q caddy <<< "$ESCUCHA80" && ! grep -q 'Plataforma.Anfi' <<< "$ESCUCHA80"; } && pasa "2e en el 80 escucha solo el emisor, no el servidor" || falla "2e en el 80 debía escuchar solo el emisor ($ESCUCHA80)"

docker cp "$T/raices.pem" "$PC:/root/raiz.pem" && docker cp "$T/raices.pem" "$AJENO:/root/raiz.pem" || parar "no se copió la raíz a las PC"
salud() { "$1" bash -c "curl -s --max-time 8 --cacert /root/raiz.pem $2 https://$DOM/api/v1/core/salud"; }

# ---------------------------------------------------------------- 3. CA-31: una PC sin confiar-pc abre la aplicación sin advertencia
S="$(salud pc "")"
grep -q '"estado":"ok"' <<< "$S" && pasa "3a una PC permitida, con solo la raíz pública (sin confiar-pc), abre la API sin advertencia de certificado" || falla "3a la PC permitida no pudo abrir la API: «$S»"
H="$(pc bash -c "curl -s --max-time 8 --cacert /root/raiz.pem https://$DOM/ | grep -ci '<html'")"
[ "${H:-0}" -ge 1 ] && pasa "3b la aplicación web abre en https://$DOM/" || falla "3b la aplicación web no abrió"
# Cadena completa (hoja + intermedio) sin que la PC tenga el intermedio: validar solo contra la raíz.
V="$(pc bash -c "echo | openssl s_client -connect $IP_S4:443 -servername $DOM -CAfile /root/raiz.pem -verify_return_error 2>&1 | grep -E 'Verification|Verify return code'" )"
grep -q 'Verify return code: 0' <<< "$V" || grep -q 'Verification: OK' <<< "$V" && pasa "3c la PC valida la cadena con solo la raíz (el servidor entrega la hoja y el intermedio)" || falla "3c la cadena no valida con solo la raíz: $V"
# Un equipo no autorizado no entra (el método anterior sigue pidiendo equipo autorizado).
E="$(pc bash -c "curl -s --max-time 8 --cacert /root/raiz.pem -o /dev/null -w '%{http_code}' -X POST -H 'Content-Type: application/json' -d '{}' https://$DOM/api/v1/core/sesiones")"
case "$E" in 400|401|403|404|422) pasa "3d una PC sin equipo autorizado no abre sesión ($E)";; *) falla "3d una PC sin equipo autorizado debía ser rechazada y recibió $E";; esac

# ---------------------------------------------------------------- 4. CA-32: la lista de IP, por IPv4 e IPv6, y el puerto 80
a4="$(ajeno bash -c "curl -s --max-time 6 --cacert /root/raiz.pem -o /dev/null -w '%{http_code}' https://$DOM/api/v1/core/salud; echo \" rc=\$?\"")"
grep -q 'rc=28' <<< "$a4" && pasa "4a una IPv4 fuera de la lista no llega al 443 (se agota la espera)" || falla "4a una IPv4 fuera de la lista debía agotar la espera y dio: $a4"
a6="$(ajeno bash -c "curl -6 -s --max-time 6 --cacert /root/raiz.pem --resolve $DOM:443:[$IP_S6] -o /dev/null -w '%{http_code}' https://$DOM/api/v1/core/salud; echo \" rc=\$?\"")"
grep -q 'rc=28' <<< "$a6" && pasa "4b una IPv6 fuera de la lista no llega al 443 (se agota la espera)" || falla "4b una IPv6 fuera de la lista debía agotar la espera y dio: $a6"
p6="$(pc bash -c "curl -6 -s --max-time 8 --cacert /root/raiz.pem --resolve $DOM:443:[$IP_S6] https://$DOM/api/v1/core/salud")"
grep -q '"estado":"ok"' <<< "$p6" && pasa "4c la PC de la lista entra también por IPv6" || falla "4c la PC de la lista debía entrar por IPv6: «$p6»"
for quien in pc ajeno; do
  for ruta in "" api/v1/core/salud api/v1/core/sesiones/permisos; do
    r80="$($quien bash -c "curl -s --max-time 6 -w ' codigo=%{http_code}' http://$DOM/$ruta")"
    if [ "$r80" = " codigo=404" ]; then pasa "4d en el 80 «/$ruta» solo responde 404 vacío del emisor; ni la aplicación ni la API ($quien)"; else falla "4d en el 80 «/$ruta» debía responder solo 404 vacío y dio: $r80 ($quien)"; fi
  done
done

# ---------------------------------------------------------------- 5. CA-34: renovar sin reiniciar y avisar si falla
serie_servida() { pc bash -c "echo | openssl s_client -connect $IP_S4:443 -servername $DOM 2> /dev/null | openssl x509 -noout -serial" | cut -d= -f2; }
SERIE0="$(serie_servida)"; PID0="$(se systemctl show -p MainPID --value plataforma-sucursal)"
[ -n "$SERIE0" ] && [ -n "$PID0" ] && [ "$PID0" != 0 ] || parar "5 no se pudo leer la serie servida ni el proceso del servidor"
# Los certificados de Pebble duran 150 s; Caddy renueva al pasar 2/3. Al reiniciar el EMISOR, revisa de inmediato (el servidor no se toca).
sleep 110
se systemctl restart plataforma-sucursal-emisor
SERIE1="$SERIE0"
for _ in $(seq 1 60); do
  se systemctl start plataforma-sucursal-certificado-publico.service > /dev/null 2>&1 || true   # lo que haría el temporizador cada hora
  SERIE1="$(serie_servida)"; [ "$SERIE1" != "$SERIE0" ] && break; sleep 3
done
PID1="$(se systemctl show -p MainPID --value plataforma-sucursal)"
[ "$SERIE1" != "$SERIE0" ] && [ "$PID1" = "$PID0" ] && pasa "5a el certificado se renovó (serie $SERIE0 → $SERIE1) y el servidor lo sirvió sin reiniciar (mismo proceso $PID1)" \
  || falla "5a el certificado debía renovarse y servirse sin reiniciar (serie $SERIE0 → $SERIE1; proceso $PID0 → $PID1)"
V2="$(pc bash -c "echo | openssl s_client -connect $IP_S4:443 -servername $DOM -CAfile /root/raiz.pem -verify_return_error 2>&1 | grep -E 'Verification|Verify return code'")"
grep -qE 'Verify return code: 0|Verification: OK' <<< "$V2" && pasa "5b tras la renovación la cadena sigue completa para una PC con solo la raíz" || falla "5b tras renovar la cadena no valida: $V2"
# Si la renovación falla: se conserva el vigente y se avisa. Se apaga el emisor de prueba y se espera a que el vigente (150 s) esté por vencer.
docker pause "$PEB" > /dev/null 2>&1 || parar "5c no se pudo pausar el emisor de prueba"   # pausar, no parar: al arrancar de nuevo cambiaría de raíz
se systemctl stop plataforma-sucursal-emisor
se bash -c ": > /opt/plataforma/registro/alertas.log; rm -rf /opt/plataforma/emisor/datos/certificates/*/$DOM.nueva 2> /dev/null; true"
SERIE2="$(serie_servida)"
se systemctl start plataforma-sucursal-certificado-publico.service > /dev/null 2>&1; RCF=$?
ALERTA="$(se bash -c 'cat /opt/plataforma/registro/alertas.log 2> /dev/null')"
SERIE3="$(serie_servida)"
{ [ "$RCF" != 0 ] && grep -qi 'ALERTA certificado' <<< "$ALERTA" && [ "$SERIE3" = "$SERIE2" ]; } \
  && pasa "5c sin renovación nueva, la tarea falla, deja el aviso en registro/alertas.log y el servidor conserva el vigente" \
  || falla "5c la tarea debía fallar, dejar el aviso y conservar el vigente (rc=$RCF; alerta=«$ALERTA»; serie $SERIE2 → $SERIE3)"

# ---------------------------------------------------------------- 6. repetir
docker unpause "$PEB" > /dev/null 2>&1; sleep 3
inst "${RED_BUENA[@]}"
{ [ "$RC" = 0 ] || [ "$RC" = 4 ]; } && pasa "6a repetir con las mismas opciones sale con $RC y no pide nada" || { tail -15 "$T/sal.txt" >&2; falla "6a repetir con las mismas opciones salió $RC"; }
inst --red local --direccion "$DOM"
if [ "$RC" = 3 ] && grep -q "cambiar-red" "$T/sal.txt"; then pasa "6b repetir con otra red sin --cambiar-red se niega con 3 y dice qué usar"; else falla "6b repetir con --red local sin --cambiar-red debía salir con 3 y salió $RC"; fi
inst --direccion "$DOM"
{ [ "$RC" = 0 ] || [ "$RC" = 4 ]; } && grep -q "https://$DOM/" "$T/sal.txt" && pasa "6c repetir sin --red conserva lo instalado (publico, con la lista guardada)" || { tail -15 "$T/sal.txt" >&2; falla "6c repetir sin --red debía conservar publico y salió $RC"; }

# 6d (B2): acortar --permitir-desde quita la regla propia del rango que ya no está y no toca la otra ni las ajenas.
se bash -c 'ufw allow from 192.0.2.77 to any port 2222 proto tcp comment ajena > /dev/null'   # regla ajena: no debe tocarse
inst "${RED_BUENA[@]}" --permitir-desde "$IP_P4/32,$IP_P6/128,192.0.2.0/24"
ANTES="$(se bash -c 'ufw show added')"
inst "${RED_BUENA[@]}" --permitir-desde "$IP_P4/32"
DESPUES="$(se bash -c 'ufw show added')"; ANOTADAS="$(se bash -c 'cat /opt/plataforma/configuracion/cortafuegos.abierto')"
if grep -q '192.0.2.0/24' <<< "$ANTES" && ! grep -q '192.0.2.0/24' <<< "$DESPUES" && ! grep -q "$IP_P6" <<< "$DESPUES" && grep -qE "from $IP_P4(/32)? to any port 443" <<< "$DESPUES" \
   && grep -q "from 192.0.2.77 to any port 2222" <<< "$DESPUES" && ! grep -q '192.0.2.0/24' <<< "$ANOTADAS" && grep -q "ufwdesde 443 plataforma-sucursal $IP_P4" <<< "$ANOTADAS"; then
  pasa "6d al acortar la lista se quitan las reglas de los rangos que ya no están; queda la de $IP_P4 y la ajena no se toca"
else falla "6d la lista acortada debía quitar solo los rangos sobrantes (RC=$RC; antes=«$(grep 443 <<< "$ANTES" | tr '\n' ';')» después=«$(grep -E '443|2222' <<< "$DESPUES" | tr '\n' ';')»)"; fi

# 7 desinstalar: cierra solo lo que abrió (las reglas por rango y el 80), quita el emisor y deja la regla ajena.
se bash -c 'cd /root/p/plataforma-* && ./desinstalar.sh' > "$T/des.txt" 2>&1; RCD=$?
UFWF="$(se bash -c 'ufw show added')"
if [ "$RCD" = 0 ] && ! grep -q "comment 'plataforma-sucursal'" <<< "$UFWF" && grep -q "from 192.0.2.77 to any port 2222" <<< "$UFWF" \
   && ! se bash -c 'systemctl is-active --quiet plataforma-sucursal-emisor.service || systemctl is-enabled --quiet plataforma-sucursal-certificado-publico.timer 2> /dev/null'; then
  pasa "7 desinstalar.sh sale 0, cierra las reglas propias (443 por rango y 80), detiene el emisor y la tarea de conversión, y deja la regla ajena"
else tail -8 "$T/des.txt" >&2; falla "7 desinstalar.sh debía cerrar solo lo propio (rc=$RCD; ufw=«$(tr '\n' ';' <<< "$UFWF")»)"; fi

echo
if [ "$FALLAS" = 0 ]; then echo "Todas las pruebas de la sucursal en servidor público pasaron."; exit 0; fi
echo "$FALLAS comprobaciones fallaron." >&2; exit 1
