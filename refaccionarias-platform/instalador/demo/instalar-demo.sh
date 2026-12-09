#!/usr/bin/env bash
# INSTALACIÓN DE PRUEBAS / DEMOSTRACIÓN para Linux (SPEC-DEMO-001 §6.5, §7; IT-445). ENVUELVE al instalador real (../instalar.sh) sin modificarlo:
# comprueba el paquete y se niega ante cualquier instalación, carpeta o base que no sea DEMO (R6, §7.2); carga la base precargada con la
# opción --restaurar-base del instalador real; asigna contraseñas temporales aleatorias con el preparador y las muestra UNA sola vez, por pantalla (R5).
# Corre desde la carpeta demo/ del paquete DEMO, como administrador. Ayuda: ./instalar-demo.sh --ayuda
# Códigos de salida: 0 correcto; 2 uso incorrecto; 3 se niega (no cambió nada); 1 falló un paso después de empezar; 4 instalada con aviso (los catálogos del SAT no
# se cargaron; DEC-257). IT-486: es el MODO 3 del instalador (`instalar.sh --modo 3` llama a este guion); marca la base como demo, sin caducidad.
set -euo pipefail
AQUI="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
PAQUETE="$(cd "$AQUI/.." && pwd)"
# shellcheck source=lib/demo-comun.sh
. "$AQUI/lib/demo-comun.sh"

ayuda() { cat <<'AYUDA'
INSTALACIÓN DE PRUEBAS / DEMOSTRACIÓN. NO usar en operación: la base es ficticia y se instala aparte de cualquier instalación real.
Uso: sudo ./instalar-demo.sh --direccion D [opciones]
  --direccion D                nombre y/o IP con que las PCs abren la aplicación (varios, separados por coma). Obligatoria
  --puerto P                   puerto HTTPS (8443)
  --carpeta C                  carpeta de la instalación (/opt/plataforma-demo)
  --nombre-servicio S          servicio de systemd (plataforma-demo)
  --base-datos B               base de datos; debe empezar con demo_ (demo_plataforma)
  --mysql-puerto P             puerto del MySQL propio de la demo (3307)
  --primera-pc-nombre N        nombre de la PC que recibe el código de activación ("DEMO PC Principal")
  --primera-pc-tipo T          caja|mostrador|almacen|administracion (administracion)
  --junto-a-otra-instalacion   permite instalar en un equipo que ya tiene otra instalación (carpeta, servicio, puertos y MySQL distintos; no se toca la otra)
Los datos de la organización, la sucursal y los usuarios salen del manifiesto del paquete (demo/manifiesto-demo.json).
AYUDA
}

CARPETA=/opt/plataforma-demo; PUERTO=8443; SERVICIO=plataforma-demo; BASE=demo_plataforma; MYSQL_PUERTO=3307
DIRECCION=""; PC_NOMBRE="DEMO PC Principal"; PC_TIPO=administracion; JUNTO=0
while [ $# -gt 0 ]; do
  case "$1" in
    --ayuda|-h|--help) ayuda; exit 0;;
    --junto-a-otra-instalacion) JUNTO=1; shift; continue;;
  esac
  [ $# -ge 2 ] || { echo "Falta el valor de $1" >&2; exit 2; }
  case "$1" in
    --direccion) DIRECCION="$2";; --puerto) PUERTO="$2";; --carpeta) CARPETA="$2";; --nombre-servicio) SERVICIO="$2";;
    --base-datos) BASE="$2";; --mysql-puerto) MYSQL_PUERTO="$2";; --primera-pc-nombre) PC_NOMBRE="$2";; --primera-pc-tipo) PC_TIPO="$2";;
    *) echo "Opción desconocida: $1 (use --ayuda)" >&2; exit 2;;
  esac
  shift 2
done
[ -n "$DIRECCION" ] || { echo "Falta --direccion (use --ayuda)" >&2; exit 2; }
[[ "$PUERTO" =~ ^[0-9]+$ ]] && [ "$PUERTO" -ge 1 ] && [ "$PUERTO" -le 65535 ] || { echo "--puerto no es válido" >&2; exit 2; }
[[ "$MYSQL_PUERTO" =~ ^[0-9]+$ ]] && [ "$MYSQL_PUERTO" -ge 1 ] && [ "$MYSQL_PUERTO" -le 65535 ] || { echo "--mysql-puerto no es válido" >&2; exit 2; }
[ "$PUERTO" != "$MYSQL_PUERTO" ] || { echo "--puerto y --mysql-puerto deben ser distintos" >&2; exit 2; }
[[ "$SERVICIO" =~ ^[a-z][a-z0-9-]{1,24}$ ]] || { echo "--nombre-servicio: minúsculas, números y guion (2 a 25)" >&2; exit 2; }
[[ "$BASE" =~ ^[A-Za-z][A-Za-z0-9_]{0,40}$ ]] || { echo "--base-datos: letras, números y guion bajo" >&2; exit 2; }
[[ "$CARPETA" = /* ]] && [[ "$CARPETA" =~ ^[A-Za-z0-9_./-]+$ ]] && [[ "$CARPETA" != *'..'* ]] || { echo "--carpeta: ruta absoluta con letras, números y . _ / -" >&2; exit 2; }
CARPETA="$(realpath -m -- "$CARPETA")"   # sin // ni ./ antes de comparar con las rutas de producción
case "$PC_TIPO" in caja|mostrador|almacen|administracion) ;; *) echo "--primera-pc-tipo: caja, mostrador, almacen o administracion" >&2; exit 2;; esac

# ---------------------------------------------------------------- verificaciones: NINGUNA cambia nada (§7.1 paso 1, §7.2)
demo_verificar_requisitos
demo_verificar_paquete "$PAQUETE" "$AQUI"
demo_cargar_manifiesto "$AQUI/manifiesto-demo.json"
demo_verificar_proteccion

echo "================================================================"
echo " INSTALACIÓN DE PRUEBAS / DEMOSTRACIÓN — no usar en operación"
echo " Datos ficticios. Base '$BASE', carpeta '$CARPETA', servicio '$SERVICIO', puertos $PUERTO (HTTPS) y $MYSQL_PUERTO (MySQL propio)."
echo " Organización: $M_ORG · sucursal $M_SUC_CODIGO. Historial del $M_DESDE al $M_HASTA."
echo "================================================================"
case "$PC_NOMBRE" in DEMO*) ;; *) echo "AVISO: el nombre de la PC no empieza con DEMO (R4)." >&2;; esac

# ---------------------------------------------------------------- instalador real, con la base precargada
demo_log "inicio: servicio=$SERVICIO base=$BASE carpeta=$CARPETA puerto=$PUERTO mysql-puerto=$MYSQL_PUERTO paquete=$(tr -d '[:space:]' < "$PAQUETE/VERSION")"
ARGS=(--sucursal-nombre "$M_SUC_NOMBRE" --sucursal-codigo "$M_SUC_CODIGO" --direccion "$DIRECCION" --puerto "$PUERTO" --carpeta "$CARPETA"
      --nombre-servicio "$SERVICIO" --base-datos "$BASE" --organizacion "$M_ORG" --razon-social "$M_RAZON" --identificador-fiscal "$M_FISCAL"
      --moneda "$M_MONEDA" --zona-horaria "$M_ZONA" --precios-con-impuesto "$M_PRECIOS" --admin-nombre-acceso "$M_ADMIN_ACCESO" --admin-nombre "$M_ADMIN_NOMBRE"
      --primera-pc-nombre "$PC_NOMBRE" --primera-pc-tipo "$PC_TIPO" --mysql instalar --mysql-puerto "$MYSQL_PUERTO"
      --modo 3 --restaurar-base "$AQUI/demo.sql.gz")
echo "== Instalador real (con la base DEMO precargada)"
rc=0
( cd "$PAQUETE" && PLATAFORMA_DEMO_ENVOLTORIO=1 ./instalar.sh "${ARGS[@]}" ) 2>&1 | demo_filtrar_salida || rc=${PIPESTATUS[0]}
SAT_PENDIENTE=0
[ "$rc" -ne 4 ] || { SAT_PENDIENTE=1; rc=0; echo "AVISO: la instalación sigue, pero los catálogos del SAT quedaron pendientes (ver el aviso de arriba)." >&2; demo_log "catálogos SAT: pendientes"; }
[ "$rc" -ne 3 ] || { demo_log "instalador real: se niega (3)"; echo "ERROR: el instalador se negó a instalar la demo (la base no está vacía); no se cambió nada." >&2; exit 3; }
[ "$rc" -eq 0 ] || { demo_log "instalador real: falló ($rc)"; echo "ERROR: el instalador real falló (código $rc). Vea $CARPETA/registro/instalacion.log. Corrija la causa; para empezar de cero use desinstalar.sh --borrar-todo." >&2; exit 1; }
demo_log "instalador real: correcto"

# ---------------------------------------------------------------- verificación de datos y salud
echo "== Verificación de datos"
vd="$("$CARPETA/comando.sh" verificar-datos 2>&1)" || { echo "$vd" >&2; demo_log "verificar-datos: FALLA"; echo "ERROR: verificar-datos no pasó." >&2; exit 1; }
printf '%s\n' "$vd" | grep -q 'Resultado: PASA' || { echo "$vd" >&2; demo_log "verificar-datos: sin PASA"; echo "ERROR: verificar-datos no dijo PASA." >&2; exit 1; }
demo_log "verificar-datos: PASA"; echo "verificar-datos: PASA"
salud="$(curl -fsS --max-time 15 --cacert "$CARPETA/pki/autoridad-local.crt" --connect-to "localhost:$PUERTO:127.0.0.1:$PUERTO" "https://localhost:$PUERTO/api/v1/core/salud" 2>/dev/null || true)"
printf '%s' "$salud" | grep -q '"estado":"ok"' || { demo_log "salud: falla"; echo "ERROR: la salud del servidor no respondió ok." >&2; exit 1; }
demo_log "salud: ok"; echo "salud: ok"

# ---------------------------------------------------------------- contraseñas temporales y código de la PC: solo por pantalla
PREP="$AQUI/preparador/Plataforma.Herramientas.PreparadorDemo"
[ -x "$PREP" ] || { demo_log "preparador: no está"; echo "ERROR: falta el preparador de contraseñas ($PREP)." >&2; exit 1; }
install -d -m 755 "$CARPETA/demo"; cp -a "$AQUI/preparador" "$CARPETA/demo/"; cp "$AQUI/manifiesto-demo.json" "$CARPETA/demo/"
chmod -R go+rX "$CARPETA/demo"
echo
echo "== Contraseñas temporales (se muestran UNA sola vez; no se guardan en ningún archivo)"
rc=0
( set -a; . "$CARPETA/configuracion/servidor.env"; set +a
  cd "$CARPETA/servidor"
  exec runuser -u "$SERVICIO" -- "$CARPETA/demo/preparador/Plataforma.Herramientas.PreparadorDemo" preparar --manifiesto "$CARPETA/demo/manifiesto-demo.json" ) || rc=$?
[ "$rc" -eq 0 ] || { demo_log "preparador: falló ($rc)"; echo "ERROR: el preparador de contraseñas falló (código $rc); no se muestra ninguna contraseña. Repita: $AQUI/instalar-demo.sh después de desinstalar, o corra el preparador a mano." >&2; exit 1; }
demo_log "preparador: contraseñas asignadas (no se registran)"

echo
echo "== Código de activación de la primera PC (un solo uso, 15 minutos; no se guarda)"
rc=0
"$CARPETA/comando.sh" codigo-primera-pc --nombre "$PC_NOMBRE" --tipo "$PC_TIPO" --sucursal "$M_SUC_CODIGO" --confirmar || rc=$?
[ "$rc" -eq 0 ] || { demo_log "codigo-primera-pc: falló ($rc)"; echo "ERROR: no se obtuvo el código de la PC (código $rc)." >&2; exit 1; }
demo_log "codigo-primera-pc: emitido (no se registra)"

# ---------------------------------------------------------------- pantalla final
huella_ca="$(openssl x509 -in "$CARPETA/pki/autoridad-local.crt" -noout -fingerprint -sha256 2>/dev/null | cut -d= -f2 || true)"
echo
echo "================================================================"
echo " INSTALACIÓN DE DEMOSTRACIÓN TERMINADA — datos ficticios, no usar en operación"
echo " URL: https://${DIRECCION%%,*}:$PUERTO/"
echo " Autoridad local: $CARPETA/pki/autoridad-local.crt   Huella SHA-256: $huella_ca"
echo " Las contraseñas y el código de arriba no se volverán a mostrar. Para regenerarlas: desinstalar y volver a instalar."
echo "================================================================"
demo_log "fin: correcto"
[ "$SAT_PENDIENTE" = 0 ] || exit 4
