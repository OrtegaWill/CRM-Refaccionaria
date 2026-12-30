#!/usr/bin/env bash
# IT-1267 (enmienda de SPEC-INS-002, DEC-342; CA-25 a CA-28): un central REAL y una sucursal REAL, cada uno en su contenedor Ubuntu 24.04 con systemd,
# recorren de punta a punta el enlace en red local: instalar los dos, confiar en la autoridad del central (con la huella por otro medio que el archivo),
# enlazar, ver latidos y un evento en el central, renovar el certificado y pasar el humo. Cada combinación de red es un montaje distinto.
# Uso: probar-red-local-extremo.sh --combinacion A|B1|B2|C1 --paquete-central P.tar.gz --paquete-sucursal P.tar.gz [--por-ip] [--paquete-mysql F] [--solo-sintaxis]
# --por-ip (solo con B1): el central se instala con --ip y la sucursal también lo enlaza por https://IP.
# Cambia el equipo (crea contenedores y redes de Docker propios): corre en la VM del ejecutor o en una máquina desechable, y solo limpia lo que creó.
# Sale 0 si todo pasa, 1 si algo falla y 2 por uso. Cada comprobación imprime «PASA   …» o «FALLA  …». Datos y nombres ficticios.
set -uo pipefail
AQUI="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
COMBINACION=""; POR_IP=0; PAQ_CENTRAL=""; PAQ_SUCURSAL=""; PAQ_MYSQL=""; SOLO_SINTAXIS=0
uso() { echo "$*" >&2; echo "Uso: probar-red-local-extremo.sh --combinacion A|B1|B2|C1 --paquete-central P --paquete-sucursal P [--paquete-mysql F] [--solo-sintaxis]" >&2; exit 2; }
while [ $# -gt 0 ]; do
  case "$1" in
    --combinacion) COMBINACION="${2:-}"; shift 2;;
    --por-ip) POR_IP=1; shift;;
    --paquete-central) PAQ_CENTRAL="${2:-}"; shift 2;;
    --paquete-sucursal) PAQ_SUCURSAL="${2:-}"; shift 2;;
    --paquete-mysql) PAQ_MYSQL="${2:-}"; shift 2;;
    --solo-sintaxis) SOLO_SINTAXIS=1; shift;;
    *) uso "Opción desconocida: $1";;
  esac
done
case "$COMBINACION" in A|B1|B2|C1) ;; *) uso "--combinacion debe ser A, B1, B2 o C1";; esac
[ "$POR_IP" = 0 ] || [ "$COMBINACION" = B1 ] || uso "--por-ip solo va con la combinación B1"
if [ "$SOLO_SINTAXIS" = 1 ]; then bash -n "${BASH_SOURCE[0]}" && echo "Solo sintaxis: correcta (no se montó nada)."; exit 0; fi
[ -f "$PAQ_CENTRAL" ] || uso "Falta --paquete-central (el .tar.gz del central)"
[ -f "$PAQ_SUCURSAL" ] || uso "Falta --paquete-sucursal (el .tar.gz de la sucursal)"
[ -z "$PAQ_MYSQL" ] || [ -f "$PAQ_MYSQL" ] || uso "No existe --paquete-mysql $PAQ_MYSQL"
command -v docker > /dev/null 2>&1 || uso "Hace falta Docker"
exec < /dev/null   # lo que necesite entrada la recibe con su propio «<<» o «<<<»; docker exec -i no debe leer del terminal

ID="xr$$"; NOMBRE_CENTRAL="central.red-local.test"   # NO es nombre ni alias de Docker: confiar-central se niega si ya resuelve a otra IP.
OPCION_IP=(); CERT_IP=()
UNA_RED=0; case "$COMBINACION" in A|C1) UNA_RED=1;; esac   # A y C1: central y sucursal en la misma red
[ "$COMBINACION" != C1 ] || NOMBRE_CENTRAL="central.publico.test"
CT="$ID-central"; ST="$ID-sucursal"; AJENO="$ID-ajeno"; OTRO="$ID-otro"; RED_C="$ID-red-c"; RED_S="$ID-red-s"; ROUTER="$ID-router"; IMAGEN="$ID-imagen"
FALLAS=0
pasa() { echo "PASA   $*"; }
falla() { echo "FALLA  $*" >&2; FALLAS=$((FALLAS + 1)); }
parar() { echo "FALLA  $*" >&2; exit 1; }   # lo que sigue depende de lo que falló
T="$(mktemp -d)"
limpiar() { docker rm -f "$CT" "$ST" "$ROUTER" "$AJENO" "$OTRO" > /dev/null 2>&1 || true; docker network rm "$RED_C" "$RED_S" > /dev/null 2>&1 || true; docker rmi -f "$IMAGEN" > /dev/null 2>&1 || true; rm -rf "$T"; }
trap limpiar EXIT

# ---------------------------------------------------------------- montaje: imagen con systemd, red y dos contenedores
cat > "$T/Dockerfile" << 'DOCKER'
FROM ubuntu:24.04
ENV container=docker DEBIAN_FRONTEND=noninteractive
RUN apt-get update && apt-get install -y --no-install-recommends systemd systemd-sysv dbus ca-certificates curl openssl iproute2 iptables python3 \
      libaio1t64 libnuma1 libncurses6 tar xz-utils gzip procps sudo cron util-linux && rm -rf /var/lib/apt/lists/*
STOPSIGNAL SIGRTMIN+3
CMD ["/sbin/init"]
DOCKER
docker build -q -t "$IMAGEN" "$T" > /dev/null || parar "no se pudo construir la imagen de prueba"
docker network create "$RED_C" > /dev/null || parar "no se pudo crear la red de Docker"
[ "$UNA_RED" = 1 ] || docker network create "$RED_S" > /dev/null || parar "no se pudo crear la segunda red de Docker"
arrancar() {  # nombre red
  docker run -d --name "$1" --hostname "$1" --network "$2" --privileged --cgroupns=host -v /sys/fs/cgroup:/sys/fs/cgroup:rw \
    --tmpfs /run --tmpfs /run/lock --tmpfs /opt:rw,exec,size=3g "$IMAGEN" /sbin/init > /dev/null || parar "no arrancó el contenedor $1"
}
if [ "$UNA_RED" = 1 ]; then arrancar "$CT" "$RED_C"; arrancar "$ST" "$RED_C"; RED_DE_LA_SUCURSAL="$RED_C"
else  # B1: la sucursal y el central en redes distintas; solo el router está en las dos y reenvía
  arrancar "$CT" "$RED_C"; arrancar "$ST" "$RED_S"; arrancar "$ROUTER" "$RED_C"; RED_DE_LA_SUCURSAL="$RED_S"
  if [ "$COMBINACION" = B2 ]; then arrancar "$AJENO" "$RED_S"; arrancar "$OTRO" "$RED_C"; fi
  docker network connect "$RED_S" "$ROUTER" || parar "no se conectó el router a la red de la sucursal"
  docker exec "$ROUTER" sysctl -qw net.ipv4.ip_forward=1 || parar "el router no pudo reenviar paquetes"
fi
for c in "$CT" "$ST"; do
  for _ in $(seq 1 60); do [ "$(docker exec "$c" systemctl is-system-running 2> /dev/null)" = running ] || [ "$(docker exec "$c" systemctl is-system-running 2> /dev/null)" = degraded ] && break; sleep 1; done
done
ce() { docker exec -i -e PLATAFORMA_VM_DESECHABLE=1 "$CT" "$@"; }   # en el central
se() { docker exec -i -e PLATAFORMA_VM_DESECHABLE=1 "$ST" "$@"; }   # en la sucursal
ip_en() { docker inspect -f '{{(index .NetworkSettings.Networks "'"$2"'").IPAddress}}' "$1"; }
IP_CENTRAL="$(ip_en "$CT" "$RED_C")"
[ -n "$IP_CENTRAL" ] || parar "no se pudo leer la IP del central"
if [ "$UNA_RED" = 0 ]; then
  SUBRED_C="$(docker network inspect -f '{{(index .IPAM.Config 0).Subnet}}' "$RED_C")"; SUBRED_S="$(docker network inspect -f '{{(index .IPAM.Config 0).Subnet}}' "$RED_S")"
  ROUTER_EN_C="$(ip_en "$ROUTER" "$RED_C")"; ROUTER_EN_S="$(ip_en "$ROUTER" "$RED_S")"
  [ -n "$SUBRED_C" ] && [ -n "$SUBRED_S" ] && [ -n "$ROUTER_EN_C" ] && [ -n "$ROUTER_EN_S" ] || parar "no se pudieron leer las redes y las IP del router"
fi
# Lo que la sucursal alcanza: en A y B1, el central; en B2, el router por el 8443 (DNAT al 443 del central).
IP_ALCANCE="$IP_CENTRAL"; PUERTO_CENTRAL=443; SUFIJO=""; OPC_PUERTO=()
if [ "$COMBINACION" = B2 ]; then
  IP_SUCURSAL="$(ip_en "$ST" "$RED_S")"; IP_OTRO="$(ip_en "$OTRO" "$RED_C")"
  [ -n "$IP_SUCURSAL" ] && [ -n "$IP_OTRO" ] || parar "no se pudieron leer las IP de la sucursal y de «otro»"
  IP_ALCANCE="$ROUTER_EN_S"; PUERTO_CENTRAL=8443; SUFIJO=":8443"; OPC_PUERTO=(--puerto 8443)
fi
# B1: la ruta de ida y la de vuelta pasan por el router. B2: el router traduce 8443 -> 443 y solo deja pasar a la sucursal. En A no hay nada que poner ni quitar.
router() { docker exec "$ROUTER" "$@"; }
dnat_a() {  # IP destino del 443: borra la regla anterior y pone la nueva
  dnat_quitar
  router iptables -w -t nat -A PREROUTING -p tcp -d "$ROUTER_EN_S" --dport 8443 -j DNAT --to-destination "$1:443" \
    && router iptables -w -t nat -A POSTROUTING -p tcp -d "$1" --dport 443 -j MASQUERADE
}
dnat_quitar() { router iptables -w -t nat -F PREROUTING; router iptables -w -t nat -F POSTROUTING; }
rutas_poner() {
  case "$COMBINACION" in
    B1) se ip route replace "$SUBRED_C" via "$ROUTER_EN_S" && ce ip route replace "$SUBRED_S" via "$ROUTER_EN_C";;
    B2) dnat_a "$IP_CENTRAL";;
  esac
}
rutas_quitar() {
  case "$COMBINACION" in
    B1) se ip route del "$SUBRED_C" via "$ROUTER_EN_S" && ce ip route del "$SUBRED_S" via "$ROUTER_EN_C";;
    B2) dnat_quitar;;
  esac
}
if [ "$COMBINACION" = B2 ]; then  # solo la sucursal puede usar el 443 detrás del router (se llena antes del DNAT: FORWARD ve ya el destino traducido)
  router iptables -w -I FORWARD -p tcp --dport 443 ! -s "$IP_SUCURSAL" -j DROP || parar "no se pudo poner el filtro por origen en el router"
fi
rutas_poner || parar "no se pudieron poner las rutas o el DNAT del router"
[ "$POR_IP" = 0 ] || { OPCION_IP=(--ip "$IP_CENTRAL"); CERT_IP=(--ip-certificado "$IP_CENTRAL"); }
docker cp "$PAQ_CENTRAL" "$CT:/root/central.tar.gz" && docker cp "$PAQ_SUCURSAL" "$ST:/root/sucursal.tar.gz" || parar "no se copiaron los paquetes"
ce bash -c 'mkdir /root/p && tar -xzf /root/central.tar.gz -C /root/p' && se bash -c 'mkdir /root/p && tar -xzf /root/sucursal.tar.gz -C /root/p' || parar "no se desempacaron los paquetes"
MYSQL_C=(); MYSQL_S=(--mysql instalar)
if [ -n "$PAQ_MYSQL" ]; then
  docker cp "$PAQ_MYSQL" "$CT:/root/mysql.tar.xz" && docker cp "$PAQ_MYSQL" "$ST:/root/mysql.tar.xz" || parar "no se copió el paquete de MySQL"
  MYSQL_C=(--paquete-mysql /root/mysql.tar.xz); MYSQL_S+=(--paquete-mysql /root/mysql.tar.xz)
fi
CARPETA_C=/opt/plataforma-central; CARPETA_S=/opt/plataforma
sql_c() { ce bash -c "P=\$(cat $CARPETA_C/secretos/mysql-administrador.clave); $CARPETA_C/mysql/bin/mysql -uroot -p\"\$P\" -h127.0.0.1 -P3306 central -N 2> /dev/null" ; }
sql_s() { se bash -c "P=\$(cat $CARPETA_S/secretos/mysql-administrador.clave); $CARPETA_S/mysql/bin/mysql -uroot -p\"\$P\" -h127.0.0.1 -P3306 plataforma -N 2> /dev/null"; }
# /etc/hosts de un contenedor es un montaje: se reescribe su contenido, no se reemplaza el archivo.
hosts_poner() { se bash -c "cp /etc/hosts /root/h.tmp && printf '%s\n' '$1' >> /root/h.tmp && cat /root/h.tmp > /etc/hosts"; }
hosts_quitar() { se bash -c "grep -vF '$1' /etc/hosts > /root/h.tmp; cat /root/h.tmp > /etc/hosts"; }

# C1: una raíz de prueba (solo existe en estos contenedores) en el almacén del sistema de los dos y un certificado de ella para el nombre del central.
ARGS_RED=(--red local --dominio "$NOMBRE_CENTRAL")
if [ "$COMBINACION" = C1 ]; then
  ( cd "$T" && openssl req -x509 -newkey ec -pkeyopt ec_paramgen_curve:prime256v1 -nodes -keyout raiz.key -out raiz.crt -subj "/CN=Raiz de prueba xr" -days 2 2> /dev/null \
    && openssl req -newkey ec -pkeyopt ec_paramgen_curve:prime256v1 -nodes -keyout central.key -out central.csr -subj "/CN=$NOMBRE_CENTRAL" 2> /dev/null \
    && printf 'subjectAltName=DNS:%s\n' "$NOMBRE_CENTRAL" > ext.cnf && openssl x509 -req -in central.csr -CA raiz.crt -CAkey raiz.key -CAcreateserial -out central.crt -days 2 -extfile ext.cnf 2> /dev/null ) \
    || parar "C1: no se creó la raíz de prueba ni el certificado"
  for c in "$CT" "$ST"; do
    docker cp "$T/raiz.crt" "$c:/usr/local/share/ca-certificates/raiz-xr.crt" && docker exec "$c" update-ca-certificates > /dev/null 2>&1 || parar "C1: no se instaló la raíz de prueba en $c"
  done
  docker cp "$T/central.crt" "$CT:/root/central.crt" && docker cp "$T/central.key" "$CT:/root/central.key" && docker cp "$T/raiz.crt" "$CT:/root/raiz.crt" || parar "C1: no se copió el certificado al central"
  ARGS_RED=(--red publico --dominio "$NOMBRE_CENTRAL" --certificado-archivo /root/central.crt --llave-certificado-archivo /root/central.key)
fi

# ---------------------------------------------------------------- 1. instalar los dos (en paralelo: tardan unos minutos cada uno)
( ce bash -c "cd /root/p/plataforma-central-* && ./instalar.sh ${ARGS_RED[*]} --clave-firma ninguna --operador-correo operador@prueba.test --operador-organizacion-nombre 'Proveedor de prueba' ${OPCION_IP[*]} ${MYSQL_C[*]}" > "$T/central.txt" 2>&1; echo $? > "$T/central.rc" ) &
PID_C=$!
( se bash -c "cd /root/p/plataforma-* && ./instalar.sh --sucursal-nombre 'Sucursal de prueba' --sucursal-codigo S1 --direccion sucursal.red-local.test --organizacion 'Organizacion de prueba' --razon-social 'Empresa de prueba SA' --identificador-fiscal XAXX010101000 --moneda MXN --zona-horaria America/Mexico_City --precios-con-impuesto si --admin-nombre-acceso admin --admin-nombre 'Administrador de prueba' --primera-pc-nombre 'Caja de prueba' --primera-pc-tipo caja ${MYSQL_S[*]} --modo 1" > "$T/sucursal.txt" 2>&1; echo $? > "$T/sucursal.rc" ) &
PID_S=$!
wait "$PID_C" "$PID_S"
RC_C="$(cat "$T/central.rc")"; RC_S="$(cat "$T/sucursal.rc")"
{ [ "$RC_C" = 0 ] || [ "$RC_C" = 4 ]; } || { tail -25 "$T/central.txt" >&2; parar "paso 1: el central (--red local) debía instalarse con 0 o 4 y salió $RC_C"; }
{ [ "$RC_S" = 0 ] || [ "$RC_S" = 4 ]; } || { tail -25 "$T/sucursal.txt" >&2; parar "paso 1: la sucursal debía instalarse con 0 o 4 y salió $RC_S"; }
pasa "1 el central en red local y la sucursal se instalaron (códigos $RC_C y $RC_S: solo avisos)"

if [ "$COMBINACION" != C1 ]; then
# ---------------------------------------------------------------- 2. la autoridad y su huella, por otro medio que el archivo
ce cat "$CARPETA_C/pki/autoridad-central.crt" > "$T/autoridad.crt" || parar "paso 2: no se pudo sacar autoridad-central.crt del central"
HUELLA="$(openssl x509 -in "$T/autoridad.crt" -noout -fingerprint -sha256 | cut -d= -f2)"
MOSTRADA="$(ce bash -c "cd /root/p/plataforma-central-* && ./instalar.sh --mostrar-autoridad" 2> /dev/null | sed -n '/Huella/,$p' | tail -n +2 | tr -d ' \n:')"
[ -n "$HUELLA" ] && [ "${MOSTRADA^^}" = "$(printf '%s' "$HUELLA" | tr -d ':')" ] || parar "paso 2: la huella que muestra el central ($MOSTRADA) no coincide con la del archivo ($HUELLA)"
pasa "2 la huella que muestra el central coincide con la del archivo de la autoridad"
docker cp "$T/autoridad.crt" "$ST:/root/autoridad.crt" || parar "paso 2: no se copió la autoridad a la sucursal"
fi

if [ "$COMBINACION" = C1 ]; then
  # C1: el central usa un certificado público (raíz de prueba en el almacén del sistema). Falla antes: con la autoridad de OTRO central guardada,
  # la sucursal solo confía en ella y el certificado del central no valida (FALLA 3). Tras --quitar, vale el almacén del sistema.
  R="permitted;DNS:$NOMBRE_CENTRAL, excluded;DNS:.$NOMBRE_CENTRAL, excluded;IP:0.0.0.0/0.0.0.0, excluded;IP:0:0:0:0:0:0:0:0/0:0:0:0:0:0:0:0"
  printf '[req]\ndistinguished_name=dn\nprompt=no\nx509_extensions=v3\n[dn]\nCN=Autoridad de otro central\n[v3]\nbasicConstraints=critical,CA:TRUE,pathlen:0\nkeyUsage=critical,keyCertSign,cRLSign\nextendedKeyUsage=serverAuth\nsubjectKeyIdentifier=hash\nnameConstraints=critical,%s\n' "$R" > "$T/ajena.cnf"
  openssl genrsa -out "$T/ajena.key" 2048 2> /dev/null && openssl req -x509 -new -key "$T/ajena.key" -sha256 -days 2 -config "$T/ajena.cnf" -out "$T/ajena.crt" 2> /dev/null || parar "C1: no se creó la autoridad de otro central"
  HUELLA_AJENA="$(openssl x509 -in "$T/ajena.crt" -noout -fingerprint -sha256 | cut -d= -f2)"
  docker cp "$T/ajena.crt" "$ST:/root/ajena.crt" || parar "C1: no se copió la autoridad ajena"
  SALIDA_AJENA="$(se bash -c "cd /root/p/plataforma-* && ./confiar-central.sh --archivo /root/ajena.crt --huella '$HUELLA_AJENA' --nombre $NOMBRE_CENTRAL --ip-central $IP_ALCANCE" 2>&1)"; RC_AJENA=$?
  if [ "$RC_AJENA" = 1 ] && grep -q 'FALLA  3\.' <<< "$SALIDA_AJENA"; then pasa "falla antes (C1): con la autoridad de otro central guardada, confiar-central sale 1 con «FALLA  3.»"
  else echo "$SALIDA_AJENA" >&2; falla "falla antes (C1): con la autoridad de otro central guardada debía salir 1 con «FALLA  3.» (salió $RC_AJENA)"; fi
else
# ---------------------------------------------------------------- 3 y 4. falla antes: sin confiar-central la sucursal no puede
hosts_poner "$IP_ALCANCE $NOMBRE_CENTRAL # temporal xr"
SALIDA_PROBAR="$(se bash -c "cd /root/p/plataforma-* && ./confiar-central.sh --probar --url https://$NOMBRE_CENTRAL$SUFIJO" 2>&1)"; RC_PROBAR=$?
if [ "$RC_PROBAR" = 1 ] && grep -q 'FALLA  3\.' <<< "$SALIDA_PROBAR" && grep -q 'falta confiar-central' <<< "$SALIDA_PROBAR"; then
  pasa "falla antes: sin confiar-central, --probar sale 1 con «FALLA  3.» y «falta confiar-central»"
else echo "$SALIDA_PROBAR" >&2; falla "falla antes: sin confiar-central, --probar debía salir 1 con «FALLA  3.» y «falta confiar-central» (salió $RC_PROBAR)"; fi
SALIDA_ENLACE="$(se bash -c "$CARPETA_S/comando.sh enlazar-central --url https://$NOMBRE_CENTRAL$SUFIJO --codigo 00000000" 2>&1)"; RC_ENLACE=$?
if [ "$RC_ENLACE" != 0 ] && grep -q 'central_no_disponible' <<< "$SALIDA_ENLACE"; then
  pasa "falla antes: sin confiar-central, enlazar-central falla por certificado (syn.enlace.central_no_disponible)"
else echo "$SALIDA_ENLACE" >&2; falla "falla antes: sin confiar-central, enlazar-central debía fallar por certificado (salió $RC_ENLACE)"; fi
hosts_quitar "# temporal xr"
fi

if [ "$COMBINACION" = C1 ]; then
  SALIDA_QUITAR="$(se bash -c "cd /root/p/plataforma-* && ./confiar-central.sh --quitar '$HUELLA_AJENA'" 2>&1)"; RC_QUITAR=$?
  [ "$RC_QUITAR" = 0 ] || { echo "$SALIDA_QUITAR" >&2; parar "C1: --quitar debía salir 0 (salió $RC_QUITAR)"; }
  hosts_quitar "$NOMBRE_CENTRAL"; hosts_poner "$IP_ALCANCE $NOMBRE_CENTRAL"   # el nombre del central en el equipo de la sucursal (--add-host del montaje)
  SALIDA_PROBAR="$(se bash -c "cd /root/p/plataforma-* && ./confiar-central.sh --probar --url https://$NOMBRE_CENTRAL" 2>&1)"; RC_PROBAR=$?
  if [ "$RC_PROBAR" = 0 ] && [ "$(grep -c '^PASA   [1-4]\.' <<< "$SALIDA_PROBAR")" = 4 ]; then pasa "6 (C1) tras --quitar, --probar sale 0 con PASA 1. a 4. con el almacén del sistema"
  else echo "$SALIDA_PROBAR" >&2; parar "paso 6 (C1): --probar debía salir 0 con PASA 1. a 4. (salió $RC_PROBAR)"; fi
else
# ---------------------------------------------------------------- 5 y 6. confiar-central con la huella y probar
if [ "$UNA_RED" = 0 ]; then
  # Falla antes: sin la ruta, la autoridad queda guardada (se verificó el archivo con la huella) pero la prueba de salud falla en el paso 2 (el 443 no responde).
  rutas_quitar || parar "paso 5: no se pudo quitar la ruta"
  SALIDA_SIN_RUTA="$(se bash -c "cd /root/p/plataforma-* && ./confiar-central.sh --archivo /root/autoridad.crt --huella '$HUELLA' --nombre $NOMBRE_CENTRAL ${CERT_IP[*]} --ip-central $IP_ALCANCE ${OPC_PUERTO[*]}" 2>&1)"; RC_SIN_RUTA=$?
  if [ "$RC_SIN_RUTA" = 1 ] && grep -q 'FALLA  2\.' <<< "$SALIDA_SIN_RUTA" && se test -s "$CARPETA_S/pki/autoridad-central.crt"; then
    pasa "falla antes: sin la ruta (o el DNAT) del router, confiar-central sale 1 con «FALLA  2.» y la autoridad queda guardada"
  else echo "$SALIDA_SIN_RUTA" >&2; falla "falla antes: sin la ruta, confiar-central debía salir 1 con «FALLA  2.» y dejar la autoridad guardada (salió $RC_SIN_RUTA)"; fi
  if [ "$COMBINACION" = B2 ]; then
    # «otro»: un servidor TLS de OTRA autoridad con el mismo nombre. El DNAT apuntado allí debe fallar en el paso 3 (certificado no válido con la autoridad guardada).
    docker exec "$OTRO" bash -c "cd /root && openssl req -x509 -newkey ec -pkeyopt ec_paramgen_curve:prime256v1 -nodes -keyout ca.key -out ca.crt -subj /CN=Otra-autoridad -days 2 2> /dev/null \
      && openssl req -newkey ec -pkeyopt ec_paramgen_curve:prime256v1 -nodes -keyout s.key -out s.csr -subj /CN=$NOMBRE_CENTRAL 2> /dev/null \
      && printf 'subjectAltName=DNS:$NOMBRE_CENTRAL\n' > ext && openssl x509 -req -in s.csr -CA ca.crt -CAkey ca.key -CAcreateserial -out s.crt -days 2 -extfile ext 2> /dev/null" || parar "no se creó el servidor TLS de «otro»"
    docker exec -d "$OTRO" bash -c "cd /root && exec openssl s_server -accept 443 -cert s.crt -key s.key -www" || parar "no arrancó el servidor TLS de «otro»"
    sleep 2; dnat_a "$IP_OTRO" || parar "paso 5: no se pudo apuntar el DNAT a «otro»"
    SALIDA_OTRO="$(se bash -c "cd /root/p/plataforma-* && ./confiar-central.sh --archivo /root/autoridad.crt --huella '$HUELLA' --nombre $NOMBRE_CENTRAL --ip-central $IP_ALCANCE ${OPC_PUERTO[*]}" 2>&1)"; RC_OTRO=$?
    if [ "$RC_OTRO" = 1 ] && grep -q 'FALLA  3\.' <<< "$SALIDA_OTRO"; then pasa "falla antes: con el DNAT hacia otro servidor (otra autoridad), confiar-central sale 1 con «FALLA  3.»"
    else echo "$SALIDA_OTRO" >&2; falla "falla antes: con el DNAT hacia «otro», confiar-central debía salir 1 con «FALLA  3.» (salió $RC_OTRO)"; fi
  fi
  rutas_poner || parar "paso 5: no se pudo reponer la ruta o el DNAT"
fi
SALIDA_CONFIAR="$(se bash -c "cd /root/p/plataforma-* && ./confiar-central.sh --archivo /root/autoridad.crt --huella '$HUELLA' --nombre $NOMBRE_CENTRAL ${CERT_IP[*]} --ip-central $IP_ALCANCE ${OPC_PUERTO[*]}" 2>&1)"; RC_CONFIAR=$?
if [ "$RC_CONFIAR" = 0 ] && grep -q 'Listo. Para enlazar' <<< "$SALIDA_CONFIAR"; then pasa "5 confiar-central guarda la autoridad (sale 0 y dice «Listo. Para enlazar»)"
else echo "$SALIDA_CONFIAR" >&2; parar "paso 5: confiar-central debía salir 0 con «Listo. Para enlazar» (salió $RC_CONFIAR)"; fi
SALIDA_PROBAR="$(se bash -c "cd /root/p/plataforma-* && ./confiar-central.sh --probar --url https://$NOMBRE_CENTRAL$SUFIJO" 2>&1)"; RC_PROBAR=$?
if [ "$RC_PROBAR" = 0 ] && [ "$(grep -c '^PASA   [1-4]\.' <<< "$SALIDA_PROBAR")" = 4 ]; then pasa "6 --probar sale 0 con PASA 1. a 4."
else echo "$SALIDA_PROBAR" >&2; parar "paso 6: --probar debía salir 0 con PASA 1. a 4. (salió $RC_PROBAR)"; fi

if [ "$POR_IP" = 1 ]; then
  SALIDA_POR_IP="$(se bash -c "cd /root/p/plataforma-* && ./confiar-central.sh --probar --url https://$IP_CENTRAL" 2>&1)"; RC_POR_IP=$?
  if [ "$RC_POR_IP" = 0 ] && [ "$(grep -c '^PASA   [1-4]\.' <<< "$SALIDA_POR_IP")" = 4 ]; then pasa "6 --probar también sale 0 con PASA 1. a 4. por https://IP (el certificado lleva la IP)"
  else echo "$SALIDA_POR_IP" >&2; parar "paso 6: --probar por https://IP debía salir 0 con PASA 1. a 4. (salió $RC_POR_IP)"; fi
fi

if [ "$COMBINACION" = B2 ]; then
  # El filtro por origen: desde «ajeno» (misma red que la sucursal) el 8443 del router no abre; desde la sucursal sí (el paso 6 ya lo probó).
  if docker exec "$AJENO" timeout 5 bash -c "</dev/tcp/$ROUTER_EN_S/8443" 2> /dev/null; then falla "B2: desde «ajeno» el puerto 8443 del router no debía abrir"
  else pasa "B2: desde «ajeno» el 8443 del router no abre (filtro por origen) y desde la sucursal sí"; fi
fi
fi

# ---------------------------------------------------------------- 7. sembrar en el central lo que el portal no permite (D-1) y generar el código de 8 dígitos
ORG="$(sql_s <<< "SELECT BIN_TO_UUID(id) FROM core_organizacion")"; NOMBRE_ORG="$(sql_s <<< "SELECT nombre FROM core_organizacion")"
EMP="$(sql_s <<< "SELECT BIN_TO_UUID(id) FROM core_empresa")"; SUC="$(sql_s <<< "SELECT BIN_TO_UUID(id) FROM core_sucursal")"
[ -n "$ORG" ] && [ -n "$EMP" ] && [ -n "$SUC" ] || parar "paso 7: no se pudieron leer los identificadores de la sucursal"
CODIGO="$(printf '%08d' $(( (RANDOM * 32768 + RANDOM) % 100000000 )))"
sql_c << SQL > /dev/null
INSERT INTO core_organizacion (id, nombre, creado_en) VALUES (UUID_TO_BIN('$ORG'), '$NOMBRE_ORG', UTC_TIMESTAMP(3));
INSERT INTO core_empresa (id, organizacion_id, razon_social, identificador_fiscal, moneda, zona_horaria, precios_con_impuesto, creado_en) VALUES (UUID_TO_BIN('$EMP'), UUID_TO_BIN('$ORG'), 'Empresa de prueba SA', 'XAXX010101000', 'MXN', 'America/Mexico_City', 1, UTC_TIMESTAMP(3));
INSERT INTO core_sucursal (id, empresa_id, codigo, nombre, creado_en) VALUES (UUID_TO_BIN('$SUC'), UUID_TO_BIN('$EMP'), 'S1', 'Sucursal de prueba', UTC_TIMESTAMP(3));
SET @enlace = UUID_TO_BIN(UUID());
INSERT INTO syn_sucursal_enlace (id, organizacion_id, empresa_id, sucursal_id, estado, modo, epoca, creado_en, actualizado_en, version) VALUES (@enlace, UUID_TO_BIN('$ORG'), UUID_TO_BIN('$EMP'), UUID_TO_BIN('$SUC'), 'porEnlazar', 'nueva', 1, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3), 1);
INSERT INTO syn_codigo_enlace (id, enlace_id, resumen, modo, vence_en, creado_en) VALUES (UUID_TO_BIN(UUID()), @enlace, UNHEX(SHA2('$CODIGO',256)), 'nueva', DATE_ADD(UTC_TIMESTAMP(3), INTERVAL 15 MINUTE), UTC_TIMESTAMP(3));
SQL
[ "$(sql_c <<< "SELECT COUNT(*) FROM syn_codigo_enlace")" = 1 ] || parar "paso 7: no quedó el código de enlace sembrado en el central"
pasa "7 el central tiene la organización, la empresa, la sucursal y un código de enlace de 8 dígitos (sembrados por SQL, D-1)"

# ---------------------------------------------------------------- 8. enlazar, con un intervalo de latido corto para no esperar un minuto por cada uno
se bash -c "mkdir -p /etc/systemd/system/plataforma-sucursal.service.d && printf '[Service]\nEnvironment=Plataforma__Sincronizacion__Enlace__IntervaloSegundos=5\n' > /etc/systemd/system/plataforma-sucursal.service.d/xr.conf && systemctl daemon-reload && systemctl restart plataforma-sucursal" \
  || parar "paso 8: no se pudo poner el intervalo corto de latido en la sucursal"
URL_ENLACE="https://$NOMBRE_CENTRAL$SUFIJO"; [ "$POR_IP" = 0 ] || URL_ENLACE="https://$IP_CENTRAL"
SALIDA_ENLACE="$(se bash -c "$CARPETA_S/comando.sh enlazar-central --url $URL_ENLACE --codigo $CODIGO" 2>&1)"; RC_ENLACE=$?
if [ "$RC_ENLACE" = 0 ] && grep -q 'Sucursal enlazada con el central' <<< "$SALIDA_ENLACE"; then pasa "8 enlazar-central ($URL_ENLACE) sale 0: «Sucursal enlazada con el central»"
else echo "$SALIDA_ENLACE" >&2; parar "paso 8: enlazar-central debía salir 0 y decir «Sucursal enlazada con el central» (salió $RC_ENLACE)"; fi
se bash -c "systemctl restart plataforma-sucursal" || parar "paso 8: no reinició la sucursal tras el enlace"

# ---------------------------------------------------------------- 9. dos latidos distintos y crecientes, posteriores al alta
ENLAZADO_EN="$(sql_c <<< "SELECT DATE_FORMAT(enlazado_en, '%Y-%m-%d %H:%i:%s.%f') FROM syn_sucursal_enlace")"
latido() { sql_c <<< "SELECT DATE_FORMAT(ultimo_latido_en, '%Y-%m-%d %H:%i:%s.%f') FROM syn_estado_sucursal"; }
[ -n "$ENLAZADO_EN" ] || parar "paso 9: no se pudo leer la hora del alta (enlazado_en); sin ella no se puede exigir que los latidos sean posteriores"
L1=""; L2=""
for _ in $(seq 1 120); do
  v="$(latido)"
  if [ -n "$v" ] && [[ "$v" > "$ENLAZADO_EN" ]]; then
    if [ -z "$L1" ]; then L1="$v"; elif [[ "$v" > "$L1" ]]; then L2="$v"; break; fi
  fi
  sleep 3
done
if [ -n "$L1" ] && [ -n "$L2" ] && [[ "$L2" > "$L1" ]]; then pasa "9 el central recibe dos latidos distintos y crecientes, posteriores al alta ($L1 y $L2)"
else se bash -c "journalctl -u plataforma-sucursal --no-pager -n 400 2> /dev/null | grep -iE 'enlace|latido|central|certificado|ssl|tls' | tail -12 | cut -c1-260; grep -n NOMBRE_ /dev/null; cat /etc/hosts | tail -3" >&2 || true
  falla "9 el central debía recibir dos latidos distintos y crecientes posteriores al alta (alta $ENLAZADO_EN; vio «$L1» y «$L2»)"; fi

# ---------------------------------------------------------------- 10. un evento: se activa una PC en la sucursal y su evento llega al central
CODIGO_PC="$(se bash -c "$CARPETA_S/comando.sh codigo-primera-pc --nombre 'Caja de extremo' --tipo caja" 2>&1 | grep -o 'activación: [0-9]*' | grep -o '[0-9]*$')"
[ -n "$CODIGO_PC" ] || parar "paso 10: no se obtuvo el código de activación de la PC"
ACTIVACION="$(se bash -c "
  cd /root && openssl ecparam -name prime256v1 -genkey -noout -out k.pem && openssl ec -in k.pem -pubout -outform DER -out pub.der 2> /dev/null
  python3 - '$CODIGO_PC' << 'PY'
import sys, base64, json
d = open('/root/pub.der', 'rb').read()[-64:]
b = lambda x: base64.urlsafe_b64encode(x).rstrip(b'=').decode()
open('/root/cuerpo.json', 'w').write(json.dumps({'codigo': sys.argv[1], 'clavePublica': {'kty': 'EC', 'crv': 'P-256', 'x': b(d[:32]), 'y': b(d[32:])}}))
PY
  curl -sS --cacert $CARPETA_S/pki/autoridad-local.crt --resolve sucursal.red-local.test:443:127.0.0.1 -H 'Content-Type: application/json' -d @/root/cuerpo.json -o /root/act.out -w '%{http_code}' https://sucursal.red-local.test/api/v1/syn/activacion" 2>&1)"
[ "$ACTIVACION" = 201 ] || parar "paso 10: la activación de la PC debía responder 201 y respondió $ACTIVACION"
EVENTOS=0
for _ in $(seq 1 40); do EVENTOS="$(sql_c <<< "SELECT COUNT(*) FROM syn_bandeja_entrada WHERE tipo = 'syn.pc.actualizada'")"; [ "${EVENTOS:-0}" -ge 1 ] && break; sleep 3; done
if [ "${EVENTOS:-0}" -ge 1 ]; then pasa "10 la PC activada en la sucursal (201) publicó syn.pc.actualizada y el central la tiene en su bandeja de entrada ($EVENTOS)"
else falla "10 el central debía tener al menos un syn.pc.actualizada en su bandeja de entrada"; fi

if [ "$COMBINACION" != C1 ]; then   # C1: el certificado es del emisor de prueba, no de la autoridad del central: no hay renovación propia
# ---------------------------------------------------------------- 11. renovar el certificado del central: serie nueva, la misma autoridad en la sucursal y otro latido
dias_servidos() {  # días que le quedan al certificado SERVIDO (no al archivo en disco)
  se bash -c "f=\$(echo | openssl s_client -connect $NOMBRE_CENTRAL:$PUERTO_CENTRAL -servername $NOMBRE_CENTRAL 2> /dev/null | openssl x509 -noout -enddate 2> /dev/null | cut -d= -f2); [ -n \"\$f\" ] && echo \$(( (\$(date -u -d \"\$f\" +%s) - \$(date -u +%s)) / 86400 ))"
}
serie_servida() { se bash -c "echo | openssl s_client -connect $NOMBRE_CENTRAL:$PUERTO_CENTRAL -servername $NOMBRE_CENTRAL 2> /dev/null | openssl x509 -noout -serial 2> /dev/null"; }
hosts_poner "$IP_ALCANCE $NOMBRE_CENTRAL # temporal xr"
HASH_ANTES="$(se sha256sum "$CARPETA_S/pki/autoridad-central.crt" | cut -d' ' -f1)"
# Parte 1: dejar al central con un certificado corto (10 días) emitido por la misma autoridad y reiniciar Caddy para que lo SIRVA.
ce bash -s << 'CORTO' > "$T/corto.txt" 2>&1
set -e
C=/opt/plataforma-central; PKI=$C/pki; SEC=$C/secretos; SV=plataforma-central; DOM=central.red-local.test
d=/root/corto; rm -rf $d; mkdir -p $d
openssl ecparam -name prime256v1 -genkey -noout -out $d/llave
openssl req -new -key $d/llave -subj "/CN=$DOM" -out $d/sol
printf 'subjectAltName = DNS:%s\nbasicConstraints = critical, CA:FALSE\nkeyUsage = critical, digitalSignature\nextendedKeyUsage = serverAuth\n' "$DOM" > $d/ext
openssl x509 -req -in $d/sol -CA $PKI/autoridad-central.crt -CAkey $SEC/autoridad/autoridad-central.llave -CAcreateserial -CAserial $d/serie -days 10 -sha256 -extfile $d/ext -out $d/crt 2> /dev/null
install -m 640 -o root -g $SV-caddy $d/llave $SEC/certificado.llave; install -m 644 $d/crt $PKI/central.crt
systemctl restart $SV-caddy.service; sleep 3
CORTO
[ "$?" = 0 ] || { cat "$T/corto.txt" >&2; parar "11 no se pudo dejar el certificado corto en el central"; }
# La serie «antes» se lee del certificado SERVIDO después de instalar el corto y reiniciar Caddy: así solo cambia si la renovación de verdad reinicia Caddy.
SERIE_ANTES="$(serie_servida)"
DIAS_ANTES="$(dias_servidos)"
{ [ -n "$SERIE_ANTES" ] && [ "${DIAS_ANTES:-99}" -le 11 ]; } || parar "11 el central debía servir el certificado corto antes de renovar (serie «$SERIE_ANTES», días «$DIAS_ANTES»)"
# Parte 2: la renovación real (la unidad del temporizador).
ce bash -s << 'RENOVAR' > "$T/renovar.txt" 2>&1
set -e
SV=plataforma-central
systemctl start $SV-renovar-certificado.service
test "$(systemctl show -p Result --value $SV-renovar-certificado.service)" = success
RENOVAR
RC_RENOVAR=$?
[ "$RC_RENOVAR" = 0 ] || { cat "$T/renovar.txt" >&2; falla "11 la renovación del certificado debía terminar con éxito (salió $RC_RENOVAR)"; }
sleep 3
SERIE_DESPUES="$(serie_servida)"
HASH_DESPUES="$(se sha256sum "$CARPETA_S/pki/autoridad-central.crt" | cut -d' ' -f1)"
DIAS="$(dias_servidos)"
L3=""; for _ in $(seq 1 30); do v="$(latido)"; [ -n "$v" ] && [[ "$v" > "$L2" ]] && { L3="$v"; break; }; sleep 3; done
if [ "$RC_RENOVAR" = 0 ] && [ -n "$SERIE_DESPUES" ] && [ "$SERIE_DESPUES" != "$SERIE_ANTES" ] && [ "${DIAS:-0}" -ge 85 ] && [ "$HASH_DESPUES" = "$HASH_ANTES" ] && [ -n "$L3" ]; then
  pasa "11 el certificado se renovó (serie distinta, $DIAS días), la sucursal conserva la misma autoridad y el central recibió otro latido"
else falla "11 tras renovar: serie $SERIE_ANTES → $SERIE_DESPUES, días $DIAS (≥85), autoridad de la sucursal igual: $([ "$HASH_DESPUES" = "$HASH_ANTES" ] && echo sí || echo no), latido nuevo: «$L3»"; fi
hosts_quitar "# temporal xr"
fi

# ---------------------------------------------------------------- 12. humo del central
docker cp "$AQUI/humo-central.sh" "$CT:/root/humo-central.sh" || parar "paso 12: no se copió humo-central.sh"
OPC_HUMO=(); [ "$COMBINACION" != C1 ] || OPC_HUMO=(--cacert /root/raiz.crt)
SALIDA_HUMO="$(ce bash /root/humo-central.sh --dominio "$NOMBRE_CENTRAL" "${OPC_HUMO[@]}" --carpeta "$CARPETA_C" --nombre-servicio plataforma-central 2>&1)"; RC_HUMO=$?
if [ "$RC_HUMO" = 0 ] && ! grep -q '^FALLA' <<< "$SALIDA_HUMO"; then pasa "12 humo-central.sh en red local sale 0, sin líneas FALLA"
else echo "$SALIDA_HUMO" >&2; falla "12 humo-central.sh debía salir 0 sin líneas FALLA (salió $RC_HUMO)"; fi

[ "$FALLAS" -eq 0 ] || { echo "Fallaron $FALLAS comprobaciones de la combinación $COMBINACION." >&2; exit 1; }
echo "Todas las pruebas de la combinación $COMBINACION (red local de punta a punta) pasaron."
