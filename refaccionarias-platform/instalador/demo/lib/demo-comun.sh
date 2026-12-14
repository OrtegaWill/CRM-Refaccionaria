#!/usr/bin/env bash
# Funciones de la variante DEMO del instalador de Linux (SPEC-DEMO-001 §7). Las verificaciones no cambian nada: solo leen.

# Se niega (código 3) sin haber cambiado nada.
demo_niega() { printf 'SE NIEGA (instalación DEMO, SPEC-DEMO-001 §7.2): %s\nNo se cambió nada.\n' "$*" >&2; exit 3; }
# Registro de la instalación DEMO: pasos y resultados, NUNCA contraseñas, códigos ni claves. Antes de que exista la carpeta del registro no escribe.
DEMO_PENDIENTE=()
demo_log() {
  local linea; linea="$(date -u +%FT%TZ) $*"
  if [ -d "${CARPETA:-/nonexistent}/registro" ]; then
    if [ "${#DEMO_PENDIENTE[@]}" -gt 0 ]; then printf '%s\n' "${DEMO_PENDIENTE[@]}" >> "$CARPETA/registro/instalacion-demo.log"; DEMO_PENDIENTE=(); fi
    printf '%s\n' "$linea" >> "$CARPETA/registro/instalacion-demo.log"
  else DEMO_PENDIENTE+=("$linea"); fi
}
# Filtro en memoria de la salida del instalador real: oculta contraseñas, códigos y claves si algún día las imprime (con --restaurar-base no las imprime).
demo_filtrar_salida() {
  awk 'BEGIN { siguiente = 0 }
    siguiente == 1 { siguiente = 0; print "   (oculto por la variante DEMO)"; fflush(); next }
    /^== .*(CLAVE DE RECUPERACI)/ { print; siguiente = 1; fflush(); next }
    /^(Contraseña temporal|Código de activación):/ { print "(oculto por la variante DEMO)"; fflush(); next }
    { print; fflush() }'
}
demo_json() {  # archivo ruta.separada.por.puntos
  python3 -I -c '
import json, sys
d = json.load(open(sys.argv[1], encoding="utf-8"))
for k in sys.argv[2].split("."):
    d = d[k]
print(str(d).lower() if isinstance(d, bool) else d)' "$1" "$2"
}
demo_verificar_requisitos() {
  [ "$(id -u)" -eq 0 ] || demo_niega "se necesita un administrador (use sudo)."
  [ "$(uname -m)" = x86_64 ] || demo_niega "se necesita un equipo x86_64."
  [ -d /run/systemd/system ] || demo_niega "se necesita systemd."
  local c
  for c in openssl curl tar gzip ss python3 runuser sha256sum awk; do command -v "$c" > /dev/null || demo_niega "falta el programa '$c' (ver instalador/LEEME.md, requisitos; la variante DEMO además necesita python3)."; done
  local libre; libre="$(df -Pk "$(dirname "${CARPETA:-/opt}")" 2>/dev/null | awk 'NR==2 {print $4}')"
  [[ "${libre:-0}" =~ ^[0-9]+$ ]] && [ "${libre:-0}" -ge 2097152 ] || demo_niega "se necesitan al menos 2 GB libres en el disco de la instalación."
}
demo_verificar_paquete() {  # carpeta-del-paquete carpeta-demo
  local p="$1" d="$2" f
  for f in "$p/VERSION" "$p/HUELLA" "$p/instalar.sh" "$p/lib/comun.sh" "$d/demo.sql.gz" "$d/manifiesto-demo.json"; do [ -f "$f" ] || demo_niega "el paquete DEMO está incompleto: falta $f."; done
  # shellcheck source=/dev/null
  . "$p/lib/comun.sh"
  [ "$(calcular_huella "$p")" = "$(tr -d '[:space:]' < "$p/HUELLA")" ] || demo_niega "el paquete está alterado o incompleto (la huella no coincide)."
  python3 -I -c 'import json,sys; json.load(open(sys.argv[1], encoding="utf-8"))' "$d/manifiesto-demo.json" 2> /dev/null || demo_niega "el manifiesto no es un JSON válido."
  [ "$(demo_json "$d/manifiesto-demo.json" formato)" = 1 ] || demo_niega "el manifiesto es de un formato que este instalador no conoce."
  [ "$(sha256sum "$d/demo.sql.gz" | cut -d' ' -f1)" = "$(demo_json "$d/manifiesto-demo.json" sha256Volcado)" ] || demo_niega "el volcado demo.sql.gz está alterado (su suma no coincide con el manifiesto)."
  # AC-DEMO-12 / M10: una base de otra versión del esquema no se carga.
  local huella_mig; huella_mig="$(demo_huella_migraciones "$p/migraciones")"
  [ "$huella_mig" = "$(demo_json "$d/manifiesto-demo.json" huellaMigraciones)" ] || demo_niega "la huella de las migraciones del manifiesto no es la de este paquete: el respaldo es de otra versión del esquema."
}
# Misma cuenta que comun/huella.sh aplicada a la carpeta de migraciones (el paquete no lleva huella.sh).
demo_huella_migraciones() {
  ( cd "$1" && find . -type f ! -name HUELLA ! -name MANIFIESTO.sha256 -print0 | LC_ALL=C sort -z | xargs -0 sha256sum | sha256sum | cut -d' ' -f1 )
}
demo_cargar_manifiesto() {
  local m="$1" u
  M_ORG="$(demo_json "$m" organizacion.nombre)"; M_RAZON="$(demo_json "$m" organizacion.razonSocial)"; M_FISCAL="$(demo_json "$m" organizacion.identificadorFiscal)"
  M_ZONA="$(demo_json "$m" organizacion.zonaHoraria)"; M_MONEDA="$(demo_json "$m" organizacion.moneda)"
  case "$(demo_json "$m" organizacion.preciosConImpuesto)" in true) M_PRECIOS=si;; *) M_PRECIOS=no;; esac
  M_SUC_CODIGO="$(demo_json "$m" sucursal.codigo)"; M_SUC_NOMBRE="$(demo_json "$m" sucursal.nombre)"
  M_DESDE="$(demo_json "$m" historial.desde)"; M_HASTA="$(demo_json "$m" historial.hasta)"
  # IT-588 (DEC-270): el paquete es de demostración por su manifiesto del generador, no por «DEMO» en los nombres.
  [ -n "$M_ORG" ] && [ -n "$(demo_json "$m" versionGenerador)" ] || demo_niega "el manifiesto no es de un paquete de demostración (sin organización o sin versionGenerador)."
  u="$(python3 -I -c '
import json, sys
d = json.load(open(sys.argv[1], encoding="utf-8"))
for u in d["usuarios"]:
    if u.get("activo") and "dministrador" in u.get("rol", ""):
        print(u["nombreAcceso"] + "\t" + u["nombre"]); break' "$m")"
  [ -n "$u" ] || demo_niega "el manifiesto no trae un administrador activo."
  M_ADMIN_ACCESO="${u%%$'\t'*}"; M_ADMIN_NOMBRE="${u#*$'\t'}"
}
# §7.2: cada caso se niega sin cambiar nada.
demo_verificar_proteccion() {
  case "$BASE" in demo_*) ;; *) demo_niega "la base '$BASE' no empieza con demo_ (R6).";; esac
  [ "$CARPETA" != / ] || demo_niega "la carpeta '/' no puede ser el destino de una instalación."
  case "$CARPETA" in /opt/plataforma|/opt/plataforma/*) demo_niega "la carpeta '$CARPETA' es la de una instalación de producción.";; esac
  case "$SERVICIO" in plataforma-sucursal|plataforma) demo_niega "el servicio '$SERVICIO' es el de omisión de producción.";; esac
  local env="$CARPETA/configuracion/parametros-instalacion.env" b
  if [ -f "$env" ]; then
    b="$(sed -n 's/^BASE=//p' "$env" | head -1)"
    case "$b" in demo_*) demo_niega "la carpeta '$CARPETA' ya tiene una instalación DEMO (base '$b'). Desinstálela primero con desinstalar.sh; esta variante nunca instala encima.";;
                 *) demo_niega "la carpeta '$CARPETA' tiene una instalación cuya base ('$b') no es DEMO.";; esac
  fi
  [ ! -e "$CARPETA/VERSION" ] || demo_niega "la carpeta '$CARPETA' ya tiene una instalación."
  # Debe ser una carpeta propia: inexistente o vacía (nunca /etc, /root ni una carpeta con contenido).
  if [ -e "$CARPETA" ]; then
    [ -d "$CARPETA" ] || demo_niega "'$CARPETA' existe y no es una carpeta."
    [ -z "$(ls -A -- "$CARPETA" 2> /dev/null)" ] || demo_niega "la carpeta '$CARPETA' no está vacía: la demo solo se instala en una carpeta nueva o vacía."
  fi
  local dir_unidad
  for dir_unidad in /etc/systemd/system /usr/lib/systemd/system /lib/systemd/system; do
    [ ! -e "$dir_unidad/$SERVICIO.service" ] || demo_niega "ya existe el servicio '$SERVICIO' ($dir_unidad)."
  done
  if [ "$JUNTO" != 1 ]; then
    local otras="" u
    for u in /etc/systemd/system/*.service /usr/lib/systemd/system/*.service /lib/systemd/system/*.service; do
      [ -f "$u" ] || continue
      grep -q 'Plataforma\.Anfitrion\.Sucursal' "$u" 2> /dev/null && otras="$otras $(basename "$u")"
    done
    [ -d /opt/plataforma ] && otras="$otras /opt/plataforma"
    [ -z "$otras" ] || demo_niega "este equipo ya tiene otra instalación (${otras# }). Para instalar la demo junto a ella, repita con --junto-a-otra-instalacion (no se toca la otra)."
  fi
  puerto_ocupado "$PUERTO" && demo_niega "el puerto $PUERTO está ocupado."
  puerto_ocupado "$MYSQL_PUERTO" && demo_niega "el puerto $MYSQL_PUERTO (MySQL propio de la demo) está ocupado."
  return 0
}
