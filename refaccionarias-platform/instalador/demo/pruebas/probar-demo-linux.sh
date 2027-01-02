#!/usr/bin/env bash
# Prueba de la variante DEMO del instalador de Linux (SPEC-DEMO-001; IT-445; CP-DEMO-301 a 304; AC-DEMO-06, 07, 08, 10, 12).
# Completa (la integración continua): instala de verdad con un paquete DEMO de prueba. Use un contenedor o una máquina de prueba.
#   sudo probar-demo-linux.sh --paquete plataforma-<v>-linux-x64.tar.gz [--puerto 8445] [--mysql-puerto 3397]
# Solo negativas (sin servidor ni MySQL; no cambia nada en el equipo): sudo probar-demo-linux.sh --solo-negativas
set -euo pipefail
PAQUETE_TGZ=""; PUERTO=8445; MYSQL_PUERTO=3397; SOLO_NEG=0
while [ $# -gt 0 ]; do
  case "$1" in
    --solo-negativas) SOLO_NEG=1; shift; continue;;
    --paquete) PAQUETE_TGZ="$2";; --puerto) PUERTO="$2";; --mysql-puerto) MYSQL_PUERTO="$2";;
    *) echo "Opción desconocida: $1" >&2; exit 2;;
  esac; shift 2
done
[ "$SOLO_NEG" = 1 ] || [ -f "$PAQUETE_TGZ" ] || { echo "Falta --paquete" >&2; exit 2; }
[ "$(id -u)" -eq 0 ] || { echo "Use sudo" >&2; exit 1; }
[ -z "$PAQUETE_TGZ" ] || PAQUETE_TGZ="$(readlink -f "$PAQUETE_TGZ")"
AQUI="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
INSTALADOR="$(dirname "$(dirname "$AQUI")")"
T="$(mktemp -d)"; chmod 755 "$T"
CARPETA=/opt/prueba-demo; SERVICIO=prueba-demo; BASE=demo_prueba
PID_OCUPANTE=0; PID_PS=0
pasa() { echo "PASA   $*"; }
falla() { echo "FALLA  $*" >&2; [ -f "$T/salida.txt" ] && tail -30 "$T/salida.txt" >&2; exit 1; }
limpiar() {
  set +e
  [ "$PID_OCUPANTE" -gt 0 ] && kill "$PID_OCUPANTE" 2> /dev/null
  [ "$PID_PS" -gt 0 ] && kill "$PID_PS" 2> /dev/null
  if [ -d "$T/base" ]; then
    b="$(ls -d "$T"/base/*/ 2> /dev/null | head -1)"
    for c in "$CARPETA:$SERVICIO" /opt/prueba-demo-gen:prueba-demo-gen; do
      [ -n "$b" ] && [ -d "${c%%:*}" ] && "$b/desinstalar.sh" --carpeta "${c%%:*}" --nombre-servicio "${c##*:}" --borrar-todo --confirmo-borrar-todo > /dev/null 2>&1
    done
  fi
  rm -f /usr/lib/systemd/system/prueba-demo-unidad.service; rm -rf /opt/prueba-demo-prod "${T:?}"
}
trap limpiar EXIT

# Lo que no debe cambiar cuando algo se niega: archivos de /opt y de systemd, y los puertos a la escucha.
foto() { { find /opt /etc/systemd/system -maxdepth 3 -printf '%p %y %s %T@\n' 2> /dev/null | LC_ALL=C sort; ss -ltn 2> /dev/null | awk 'NR>1 {print $4}' | LC_ALL=C sort; } | sha256sum | cut -d' ' -f1; }
# niega "descripción" "texto que debe salir" args...: el instalador DEMO sale con 3, dice por qué y no cambia nada.
niega() {
  local desc="$1" texto="$2"; shift 2
  local antes despues salida rc=0
  antes="$(foto)"
  salida="$(cd "$DEMO" && ./instalar-demo.sh "$@" 2>&1)" || rc=$?
  despues="$(foto)"
  [ "$rc" -eq 3 ] || falla "$desc: debía negarse con código 3 y salió con $rc: $salida"
  grep -qF -- "$texto" <<< "$salida" || falla "$desc: se negó, pero no por la razón esperada ('$texto'): $salida"
  [ "$antes" = "$despues" ] || falla "$desc: se negó pero CAMBIÓ algo en el equipo"
  pasa "$desc: se niega y no cambia nada"
}
huella_de() { "$INSTALADOR/comun/huella.sh" "$1" --escribir > /dev/null; }
copia_de() {  # copia el paquete DEMO a $T/<nombre>; deja COPIA_RAIZ y COPIA_DEMO
  local destino="${T:?}/${1:?}"
  rm -rf "$destino"; mkdir -p "$destino"; cp -a "$DEMO_RAIZ" "$destino/"; COPIA_RAIZ="$destino/$(basename "$DEMO_RAIZ")"; COPIA_DEMO="$COPIA_RAIZ/demo"
}
armar_manifiesto() {  # carpeta-del-paquete volcado destino
  python3 -I - "$1" "$2" "$3" <<'PY'
import hashlib, json, subprocess, sys
raiz, volcado, destino = sys.argv[1:4]
huella = subprocess.run("find . -type f ! -name HUELLA ! -name MANIFIESTO.sha256 -print0 | LC_ALL=C sort -z | xargs -0 sha256sum | sha256sum | cut -d' ' -f1",
                        shell=True, cwd=raiz + "/migraciones", capture_output=True, text=True, check=True).stdout.strip()
m = {"formato": 1, "versionBackend": "prueba", "versionFrontend": "prueba", "commit": "0" * 40, "huellaMigraciones": huella, "versionGenerador": "0.0.0",
     "generadoEn": "2026-01-01T00:00:00Z", "historial": {"desde": "2026-01-01", "hasta": "2026-03-16", "dias": 75, "semilla": 1},
     "organizacion": {"nombre": "DEMO Organizacion de prueba", "razonSocial": "DEMO Empresa de prueba SA de CV", "identificadorFiscal": "XAXX010101000",
                      "zonaHoraria": "America/Mexico_City", "moneda": "MXN", "preciosConImpuesto": True},
     "sucursal": {"codigo": "S1", "nombre": "DEMO Matriz"},
     "usuarios": [{"nombreAcceso": "demo.admin", "nombre": "DEMO Administrador", "rol": "Administrador de empresa", "activo": True}],
     "conteos": {}, "validacion": {"violaciones": 0, "reglas": 0}, "sha256Volcado": hashlib.sha256(open(volcado, "rb").read()).hexdigest()}
json.dump(m, open(destino, "w", encoding="utf-8"), indent=1)
PY
}
paquete_demo_desde() {  # carpeta-del-paquete-normal volcado: deja el paquete DEMO en DEMO_RAIZ (con empaquetar-demo.sh, como en una regeneración)
  armar_manifiesto "$1" "$2" "$T/manifiesto-demo.json"
  mkdir -p "$T/prep"; cp "$AQUI/preparador-simulado.sh" "$T/prep/Plataforma.Herramientas.PreparadorDemo"; chmod 755 "$T/prep/Plataforma.Herramientas.PreparadorDemo"
  tar -C "$(dirname "$1")" --owner=0 --group=0 -czf "$T/plataforma-9.9.9-linux-x64.tar.gz" "$(basename "$1")"
  "$INSTALADOR/demo/empaquetar-demo.sh" --paquete "$T/plataforma-9.9.9-linux-x64.tar.gz" --volcado "$2" --manifiesto "$T/manifiesto-demo.json" \
    --preparador "$T/prep" --salida "$T/demo-paquete" > /dev/null
  mkdir -p "$T/demo-extraido"; tar -xzf "$(ls "$T"/demo-paquete/instalacion-demo-*-linux-x64.tar.gz)" -C "$T/demo-extraido"
  DEMO_RAIZ="$(ls -d "$T"/demo-extraido/*/ | head -1)"; DEMO_RAIZ="${DEMO_RAIZ%/}"
}

# IT-1418: las pruebas rápidas del paquete DEMO (huella, programas, empaquetar y validar) corren aquí, donde la CI ya ejecuta --solo-negativas en cada PR
# que toca el instalador (sin tocar los flujos). Se corren como quien llamó con sudo (la CI es un usuario del ejecutor que lee el área de trabajo) y
# ANTES de las negativas de siempre; si una falla, este guion falla con su nombre y su salida.
if [ "$SOLO_NEG" = 1 ]; then
  echo "== Pruebas rápidas del paquete DEMO (IT-1410 a IT-1413)"
  USUARIO_RAPIDAS=()
  if [ -n "${SUDO_USER:-}" ] && [ "$SUDO_USER" != root ]; then USUARIO_RAPIDAS=(runuser -u "$SUDO_USER" --); else echo "AVISO: SUDO_USER sin fijar; las pruebas rápidas corren como root"; fi
  for rapida in "$INSTALADOR/pruebas/probar-huella.sh" "$AQUI/probar-programas-demo.sh" "$AQUI/probar-empaquetar-demo.sh" "$AQUI/probar-validar-paquete-demo.sh"; do
    nombre="$(basename "$rapida")"
    if "${USUARIO_RAPIDAS[@]}" bash "$rapida" > "$T/rapida-$nombre.txt" 2>&1; then
      pasa "$nombre ($(grep -c '^PASA' "$T/rapida-$nombre.txt") líneas PASA)"
    else
      tail -25 "$T/rapida-$nombre.txt" >&2; falla "$nombre"
    fi
  done
fi

if [ "$SOLO_NEG" = 1 ]; then
  echo "== Paquete mínimo de prueba (sin servidor real): solo para las negativas"
  M="$T/minimo/plataforma-0.0.0-ci.7-linux-x64"; mkdir -p "$M/servidor" "$M/lib" "$M/migraciones/core" "$M/wwwroot"
  echo "0.0.0-ci.7" > "$M/VERSION"; cp "$INSTALADOR/linux/instalar.sh" "$INSTALADOR/linux/desinstalar.sh" "$M/"; cp "$INSTALADOR/linux/lib/"*.sh "$M/lib/"
  echo "SELECT 1;" > "$M/migraciones/core/0001_prueba.sql"; echo x > "$M/servidor/Plataforma.Anfitrion.Sucursal"; echo "<html></html>" > "$M/wwwroot/index.html"
  huella_de "$M"
  printf 'volcado de prueba\n' | gzip > "$T/volcado.sql.gz"
else
  echo "== Volcado de prueba: instalación real con una organización DEMO, volcado y desinstalación"
  mkdir -p "$T/base"; tar -xzf "$PAQUETE_TGZ" -C "$T/base"
  M="$(ls -d "$T"/base/*/ | head -1)"; M="${M%/}"
  ( cd "$M" && ./instalar.sh --modo 1 --sucursal-nombre "DEMO Matriz" --sucursal-codigo S1 --direccion "localhost" --puerto $((PUERTO + 1)) --carpeta /opt/prueba-demo-gen \
      --nombre-servicio prueba-demo-gen --base-datos demo_gen --organizacion "DEMO Organizacion de prueba" --razon-social "DEMO Empresa de prueba SA de CV" \
      --identificador-fiscal XAXX010101000 --moneda MXN --zona-horaria America/Mexico_City --precios-con-impuesto si --admin-nombre-acceso demo.admin \
      --admin-nombre "DEMO Administrador" --primera-pc-nombre "DEMO PC" --primera-pc-tipo administracion --mysql instalar --mysql-puerto $((MYSQL_PUERTO + 1)) ) > "$T/gen.txt" 2>&1 \
    || { tail -30 "$T/gen.txt" >&2; falla "no se pudo instalar la base de prueba del volcado"; }
  c="$T/gen.cnf"; ( umask 077; printf '[client]\nhost=127.0.0.1\nport=%s\nuser=plataforma_mig\npassword=%s\n' $((MYSQL_PUERTO + 1)) "$(cat /opt/prueba-demo-gen/secretos/mysql-migracion.clave)" > "$c" )
  /opt/prueba-demo-gen/mysql/bin/mysqldump --defaults-extra-file="$c" --single-transaction --routines --triggers --no-tablespaces --set-gtid-purged=OFF demo_gen | gzip > "$T/volcado.sql.gz"
  rm -f "$c"; [ -s "$T/volcado.sql.gz" ] || falla "el volcado de prueba quedó vacío"
  "$M/desinstalar.sh" --carpeta /opt/prueba-demo-gen --nombre-servicio prueba-demo-gen --borrar-todo --confirmo-borrar-todo > /dev/null 2>&1 || falla "no se pudo desinstalar la base de prueba"
  pasa "volcado de prueba listo"
fi
paquete_demo_desde "$M" "$T/volcado.sql.gz"
DEMO="$DEMO_RAIZ/demo"
JUNTO=(); [ "$SOLO_NEG" = 1 ] && JUNTO=(--junto-a-otra-instalacion)   # un equipo de desarrollo puede tener otra instalación; esta parte no lo evalúa
BASICOS=(--direccion localhost --puerto "$PUERTO" --carpeta "$CARPETA" --nombre-servicio "$SERVICIO" --base-datos "$BASE" --mysql-puerto "$MYSQL_PUERTO")

echo "== AC-DEMO-08 / CP-DEMO-302: cada caso de §7.2 se niega y no cambia nada"
niega "base sin el prefijo demo_ (M7)" "no empieza con demo_" "${BASICOS[@]}" "${JUNTO[@]}" --base-datos plataforma
niega "carpeta de producción por omisión (M8)" "es la de una instalación de producción" "${BASICOS[@]}" "${JUNTO[@]}" --carpeta /opt/plataforma
niega "servicio de producción por omisión" "es el de omisión de producción" "${BASICOS[@]}" "${JUNTO[@]}" --nombre-servicio plataforma-sucursal
mkdir -p /opt/prueba-demo-prod/configuracion; printf 'BASE=plataforma\nSERVICIO=plataforma-sucursal\n' > /opt/prueba-demo-prod/configuracion/parametros-instalacion.env
niega "carpeta con una instalación cuya base no es DEMO (M8)" "no es DEMO" "${BASICOS[@]}" "${JUNTO[@]}" --carpeta /opt/prueba-demo-prod
niega "carpeta de producción con // y . (se normaliza antes de comparar)" "es la de una instalación de producción" "${BASICOS[@]}" "${JUNTO[@]}" --carpeta //opt//plataforma/.
niega "carpeta raíz" "no puede ser el destino" "${BASICOS[@]}" "${JUNTO[@]}" --carpeta //
niega "carpeta existente con contenido (/etc)" "no está vacía" "${BASICOS[@]}" "${JUNTO[@]}" --carpeta /etc
niega "carpeta existente con contenido (/root)" "no está vacía" "${BASICOS[@]}" "${JUNTO[@]}" --carpeta /root
printf '[Service]\n' > /usr/lib/systemd/system/prueba-demo-unidad.service
niega "servicio ya definido en /usr/lib/systemd/system" "ya existe el servicio" "${BASICOS[@]}" "${JUNTO[@]}" --nombre-servicio prueba-demo-unidad
rm -f /usr/lib/systemd/system/prueba-demo-unidad.service
python3 -c "import socket,time; s=socket.socket(); s.setsockopt(socket.SOL_SOCKET, socket.SO_REUSEADDR,1); s.bind(('0.0.0.0',$PUERTO)); s.listen(); time.sleep(600)" &
PID_OCUPANTE=$!; sleep 1
niega "puerto HTTPS ocupado" "está ocupado" "${BASICOS[@]}" "${JUNTO[@]}"
kill "$PID_OCUPANTE"; wait "$PID_OCUPANTE" 2> /dev/null || true; PID_OCUPANTE=0

echo "== AC-DEMO-12 / CP-DEMO-304: paquete de otra versión, volcado alterado o paquete alterado"
DEMO_SALVA="$DEMO"
copia_de otra-huella
python3 -I - "$COPIA_DEMO/manifiesto-demo.json" <<'PY'
import json, sys
m = json.load(open(sys.argv[1], encoding="utf-8")); m["huellaMigraciones"] = "0" * 64
json.dump(m, open(sys.argv[1], "w", encoding="utf-8"))
PY
huella_de "$COPIA_RAIZ"; DEMO="$COPIA_DEMO"
niega "manifiesto con otra huellaMigraciones (M10)" "otra versión del esquema" "${BASICOS[@]}" "${JUNTO[@]}"
copia_de volcado-alterado; printf 'extra' >> "$COPIA_DEMO/demo.sql.gz"; huella_de "$COPIA_RAIZ"; DEMO="$COPIA_DEMO"
niega "volcado alterado (suma distinta a la del manifiesto)" "volcado demo.sql.gz está alterado" "${BASICOS[@]}" "${JUNTO[@]}"
copia_de paquete-alterado; printf 'extra' >> "$COPIA_DEMO/demo.sql.gz"; DEMO="$COPIA_DEMO"
niega "paquete alterado sin recalcular la huella" "alterado o incompleto" "${BASICOS[@]}" "${JUNTO[@]}"
DEMO="$DEMO_SALVA"

if [ "$SOLO_NEG" = 1 ]; then echo "== Solo negativas: terminó bien"; exit 0; fi

# Solo las dos líneas de la marca: el comando real puede escribir además líneas del registro del anfitrión en la salida estándar.
marca_actual() { "$CARPETA/comando.sh" marca-instalacion leer 2> /dev/null | grep -aE '^(tipo|catalogos)=' | tr -d '\r' | tr '\n' ' '; }
echo "== AC-DEMO-06 y AC-DEMO-07 / CP-DEMO-301: instalación limpia"
( while true; do ps -eo args >> "$T/ps.txt"; sleep 0.2; done ) &
PID_PS=$!
rc=0; ( cd "$DEMO" && ./instalar-demo.sh "${BASICOS[@]}" ) > "$T/salida.txt" 2>&1 || rc=$?
kill "$PID_PS" 2> /dev/null; wait "$PID_PS" 2> /dev/null || true; PID_PS=0
cat "$T/salida.txt"
[ "$rc" -eq 0 ] || falla "la instalación DEMO salió con código $rc"; pasa "instalación DEMO: código 0"
grep -q 'verificar-datos: PASA' "$T/salida.txt" || falla "verificar-datos no pasó"; pasa "verificar-datos: PASA"
[ "$(marca_actual)" = "tipo=demo catalogos=cargados " ] || falla "AC-INS-257-05: la demo debía quedar marcada demo y con los catálogos cargados | salida cruda: $("$CARPETA/comando.sh" marca-instalacion leer 2>&1 | head -8 | cat -A | tr '\n' '~')"
pasa "AC-INS-257-05: el modo 3 deja la base marcada demo, con los catálogos del SAT cargados"
curl -fsS --max-time 10 --cacert "$CARPETA/pki/autoridad-local.crt" --connect-to "localhost:$PUERTO:127.0.0.1:$PUERTO" "https://localhost:$PUERTO/api/v1/core/salud" | grep -q '"estado":"ok"' || falla "la salud no es ok"; pasa "salud: ok"
grep -q 'INSTALACIÓN DE PRUEBAS / DEMOSTRACIÓN' "$T/salida.txt" || falla "faltan las advertencias DEMO en pantalla"; pasa "advertencias DEMO visibles"

echo "== AC-DEMO-07 / CP-DEMO-303: contraseñas y código solo por pantalla (M9)"
CLAVE="$(grep -oE 'SIM-[0-9a-f]{16}' "$T/salida.txt" | head -1)"; [ -n "$CLAVE" ] || falla "la pantalla no mostró la contraseña temporal"
CODIGO="$(sed -n 's/^Código de activación: \([0-9]\{8\}\)$/\1/p' "$T/salida.txt" | head -1)"; [ -n "$CODIGO" ] || falla "la pantalla no mostró el código de la PC"
[ "$(grep -cF "$CLAVE" "$T/salida.txt")" -eq 1 ] || falla "la contraseña salió más de una vez en pantalla"
pasa "la pantalla mostró la contraseña y el código una sola vez"
[ -s "$CARPETA/registro/instalacion-demo.log" ] || falla "no existe registro/instalacion-demo.log"
for secreto in "$CLAVE" "$CODIGO"; do
  if grep -rIlF -- "$secreto" "$CARPETA/registro" "$CARPETA/configuracion" "$CARPETA/secretos" 2> /dev/null | grep -q .; then falla "un secreto quedó en archivos de la instalación"; fi
  if grep -qF -- "$secreto" "$T/ps.txt"; then falla "un secreto apareció en la lista de procesos"; fi
  if journalctl --no-pager 2> /dev/null | grep -qF -- "$secreto"; then falla "un secreto apareció en journalctl"; fi
done
pasa "ni el registro, ni la configuración, ni la lista de procesos, ni journalctl tienen la contraseña ni el código"
grep -q 'verificar-datos: PASA' "$CARPETA/registro/instalacion-demo.log" || falla "el registro DEMO no dice los resultados"; pasa "registro DEMO con pasos y resultados"

echo "== Otra instalación en el equipo y carpeta ya instalada (§7.2, DEMO-D6)"
niega "segunda demo sin --junto-a-otra-instalacion (D6)" "ya tiene otra instalación" --direccion localhost --puerto $((PUERTO + 10)) --carpeta /opt/prueba-demo-2 --nombre-servicio prueba-demo-2 --base-datos demo_prueba2 --mysql-puerto $((MYSQL_PUERTO + 10))
niega "carpeta ya instalada" "ya tiene una instalación" "${BASICOS[@]}" --junto-a-otra-instalacion
# IT-486 (AC-INS-257-04, DEC-257): sobre una carpeta ya instalada el instalador único NO es la demo: --modo se ignora con un AVISO, no se pregunta ni se carga demo, y
# como no es una instalación nueva exige los datos del negocio (código 2, sin cambiar nada). La negativa «ya tiene una instalación» es de instalar-demo.sh (arriba).
rc=0; ( cd "$DEMO_RAIZ" && ./instalar.sh --modo 3 "${BASICOS[@]}" --junto-a-otra-instalacion ) < /dev/null > "$T/modo3.txt" 2>&1 || rc=$?
{ [ "$rc" -eq 2 ] && grep -q "AVISO: --modo se ignora al reinstalar o actualizar" "$T/modo3.txt" && grep -q "Faltan parámetros" "$T/modo3.txt"; } || { tail -5 "$T/modo3.txt" >&2; falla "AC-INS-257-04: instalar.sh --modo 3 sobre una carpeta instalada debía ignorar el modo y salir con 2 por faltar los datos del negocio (salió con $rc)"; }
[ "$(marca_actual)" = "tipo=demo catalogos=cargados " ] || falla "AC-INS-257-04: la marca de la demo cambió"
pasa "AC-INS-257-04: instalar.sh --modo 3 sobre una carpeta instalada ignora el modo, no carga demo y no cambia nada"
echo "== Terminó bien"
