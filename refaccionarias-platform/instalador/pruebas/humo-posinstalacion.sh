#!/usr/bin/env bash
# IT-931 (SPEC-INS-001 §4 y §5.1; DEC-214, DEC-276): prueba de humo después de instalar la sucursal en Linux. Una línea por comprobación
# (PASA / AVISO / FALLA con la causa) y código de salida 1 si algo falla. No escribe datos, no usa credenciales y no imprime llaves,
# contraseñas ni cuerpos de respuesta (DEC-276).
# Uso: humo-posinstalacion.sh [--carpeta /opt/plataforma] [--servicio plataforma-sucursal] [--url https://127.0.0.1:443]
#        [--huella AA:BB:..] [--version-esperada V] [--direccion-externa IP] [--puertos-cerrados 3306,3307] [--respaldo RUTA]
#        [--ruta-protegida /api/v1/...]   (repetible)   [--tipo normal|demo]   (la marca de la instalación; por omisión normal)
set -uo pipefail
CARPETA=/opt/plataforma; SERVICIO=plataforma-sucursal; URL=https://127.0.0.1:443; HUELLA_ESPERADA=""; VERSION_ESPERADA=""
EXTERNA=""; PUERTOS=""; RESPALDO=""; RUTAS=(); TIPO=normal
SYSTEMCTL="${HUMO_SYSTEMCTL:-systemctl}"
while [ $# -gt 0 ]; do
  [ $# -ge 2 ] || { echo "FALLA  falta el valor de $1" >&2; exit 2; }
  case "$1" in
    --carpeta) CARPETA="$2";; --servicio) SERVICIO="$2";; --url) URL="${2%/}";; --huella) HUELLA_ESPERADA="$2";;
    --version-esperada) VERSION_ESPERADA="$2";; --direccion-externa) EXTERNA="$2";; --puertos-cerrados) PUERTOS="$2";;
    --respaldo) RESPALDO="$2";; --ruta-protegida) RUTAS+=("$2");; --tipo) TIPO="$2";; *) echo "FALLA  opción desconocida: $1" >&2; exit 2;;
  esac; shift 2
done
case "$TIPO" in normal|demo) ;; *) echo "FALLA  --tipo debe ser normal o demo" >&2; exit 2;; esac
[ "${#RUTAS[@]}" -gt 0 ] || RUTAS=(/api/v1/core/respaldos/estado)
CA="$CARPETA/pki/autoridad-local.crt"; FALLAS=0
pasa() { echo "PASA   $*"; }
aviso() { echo "AVISO  $*"; }
falla() { echo "FALLA  $*"; FALLAS=$((FALLAS + 1)); }
# Código HTTP de una ruta, confiando solo en la autoridad local; sin credenciales y sin mostrar el cuerpo.
codigo() { curl -sS -o /dev/null -w '%{http_code}' --max-time 10 --cacert "$CA" "$URL$1" 2> /dev/null || echo 000; }
host_puerto() { local h="${URL#*://}"; h="${h%%/*}"; echo "${h%:*} ${h##*:}"; }

# 1. Servicio activo
if "$SYSTEMCTL" is-active --quiet "$SERVICIO" 2> /dev/null; then pasa "servicio activo ($SERVICIO)"; else falla "servicio inactivo ($SERVICIO)"; fi

# 2. Salud (sin sesión) y base de datos
cuerpo="$(curl -sS --max-time 10 --cacert "$CA" "$URL/api/v1/core/salud" 2> /dev/null || true)"
if [ "$(codigo /api/v1/core/salud)" = 200 ] && grep -Eq '"estado" *: *"ok"' <<< "$cuerpo"; then pasa "salud ok"; else falla "salud no responde ok"; fi
if grep -Eq '"baseDatos" *: *"ok"' <<< "$cuerpo"; then pasa "migraciones aplicadas: el servidor llegó a la base de datos"; else falla "migraciones: la base de datos no responde ok"; fi
if [ -d "$CARPETA/migraciones" ] && [ -n "$(ls -A "$CARPETA/migraciones" 2> /dev/null)" ]; then pasa "carpeta de migraciones presente"; else falla "carpeta de migraciones vacía o ausente"; fi

# 3. Versión instalada
version="$(tr -d '[:space:]' < "$CARPETA/VERSION" 2> /dev/null || true)"
if [ -z "$version" ]; then falla "versión: no hay VERSION en la carpeta"
elif [ -n "$VERSION_ESPERADA" ] && [ "$version" != "$VERSION_ESPERADA" ]; then falla "versión instalada $version distinta de la esperada $VERSION_ESPERADA"
else pasa "versión instalada $version"; fi

# 4. Certificado del servidor: vigencia y cadena hacia la autoridad local; huella de la autoridad igual a la del instalador
read -r H P <<< "$(host_puerto)"
if [ ! -f "$CA" ]; then falla "certificado: no existe la autoridad local ($CA)"; else
  hoja="$(mktemp)"; trap 'rm -f "$hoja"' EXIT
  salida="$(echo | openssl s_client -connect "$H:$P" -servername "$H" -CAfile "$CA" 2> /dev/null)"
  printf '%s\n' "$salida" | openssl x509 > "$hoja" 2> /dev/null
  if [ ! -s "$hoja" ]; then falla "certificado: el servidor no presentó certificado"; else
    if openssl x509 -in "$hoja" -noout -checkend 0 > /dev/null; then
      if openssl x509 -in "$hoja" -noout -checkend $((30 * 86400)) > /dev/null; then pasa "certificado vigente"
      else aviso "certificado vigente pero vence en 30 días o menos (DEC-214)"; fi
    else falla "certificado vencido"; fi
    if grep -q 'Verify return code: 0 ' <<< "$salida"; then pasa "certificado firmado por la autoridad local"; else falla "certificado no verifica contra la autoridad local"; fi
  fi
  real="$(openssl x509 -in "$CA" -noout -fingerprint -sha256 2> /dev/null | cut -d= -f2)"
  if [ -z "$HUELLA_ESPERADA" ]; then falla "huella: falta --huella (la que mostró el instalador)"
  elif [ "$(printf '%s' "$real" | tr -d ':' | tr 'a-f' 'A-F')" = "$(printf '%s' "$HUELLA_ESPERADA" | tr -d ': ' | tr 'a-f' 'A-F')" ]; then pasa "huella de la autoridad igual a la del instalador"
  else falla "huella distinta: la autoridad instalada es $real"; fi
fi

# 5. Puertos cerrados al exterior (por omisión el de MySQL de la instalación)
if [ -z "$EXTERNA" ]; then EXTERNA="$(hostname -I 2> /dev/null | tr ' ' '\n' | grep -v '^127\.' | head -1)"; fi
if [ -z "$PUERTOS" ]; then PUERTOS="$(sed -n 's/^MYSQL_PUERTO=//p' "$CARPETA/configuracion/parametros-instalacion.env" 2> /dev/null | head -1)"; PUERTOS="${PUERTOS:-3306}"; fi
if [ -z "$EXTERNA" ]; then aviso "puertos: no hay dirección externa que probar (use --direccion-externa)"; else
  IFS=',' read -ra lista <<< "$PUERTOS"
  for p in "${lista[@]}"; do
    if (exec 3<> "/dev/tcp/$EXTERNA/$p") 2> /dev/null; then falla "puerto $p abierto en $EXTERNA"; else pasa "puerto $p cerrado al exterior"; fi
  done
fi

# 6. Ruta de respaldo escribible
if [ -z "$RESPALDO" ]; then RESPALDO="$(sed -n 's/^RESP_DESTINO=//p' "$CARPETA/configuracion/parametros-instalacion.env" 2> /dev/null | head -1)"; RESPALDO="${RESPALDO:-$CARPETA/respaldos}"; fi
if [ -d "$RESPALDO" ] && prueba="$(mktemp "$RESPALDO/.humo.XXXXXX" 2> /dev/null)"; then rm -f "$prueba"; pasa "ruta de respaldo escribible ($RESPALDO)"; else falla "ruta de respaldo no escribible ($RESPALDO)"; fi

# 7. Rutas protegidas: sin credencial deben rechazar con 401 o 403, y solo con esos (IT-1250). El canal comprueba primero la PC (403, no autorizada)
# y después la sesión (401); desde una PC sin autorizar no se llega al 401.
for r in "${RUTAS[@]}"; do
  c="$(codigo "$r")"
  case "$c" in
    401|403) pasa "ruta protegida $r responde $c sin credencial";;
    *) falla "ruta protegida $r respondió $c sin credencial (debía ser 401 o 403)";;
  esac
done

# 8. Web servida (IT-1126; DEC-336): Taller encendido en lo compilado y, fuera de la demo, sin banderas.json. El servidor contesta el índice (200) a
# lo que no es de la API ni un archivo (ServidorWeb.UsarAplicacionWeb): «no hay banderas.json» es un 404 o el mismo cuerpo que el índice.
pedir_web() {  # ruta; deja CODIGO y CUERPO
  local r; r="$(curl -sS --max-time 20 --cacert "$CA" -w '\n%{http_code}' "$URL$1" 2> /dev/null)" || r=$'\n000'
  CODIGO="${r##*$'\n'}"; CUERPO="${r%$'\n'*}"
}
pedir_web /index.html; indice="$CUERPO"
principal=""
if [ "$CODIGO" = 200 ]; then principal="$(grep -oE 'src="main-[A-Za-z0-9_-]+\.js"' <<< "$indice" | head -1 | cut -d'"' -f2)"; fi
if [ -z "$principal" ]; then falla "web: el índice no responde o no enlaza el paquete principal (main-*.js)"; else
  # «banderas:{…taller:!0…}» es como el `ng build` de producción minifica `banderas: { …, taller: true }` de entorno.ts (apagado: taller:!1).
  pedir_web "/$principal"
  if [ "$CODIGO" = 200 ] && grep -Eq 'banderas:\{[^{}]*taller:!0[,}]' <<< "$CUERPO"; then pasa "web compilada con Taller encendido ($principal)"
  else falla "web sin Taller encendido en lo compilado ($principal)"; fi
fi
pedir_web /banderas.json
if [ "$CODIGO" != 200 ] && [ "$CODIGO" != 404 ]; then falla "banderas.json: el servidor respondió $CODIGO"
elif [ "$TIPO" = demo ]; then
  if grep -Eq '"taller"[[:space:]]*:[[:space:]]*false' <<< "$CUERPO"; then falla "banderas.json de la demo apaga Taller"; else pasa "banderas.json no apaga Taller (demo)"; fi
elif [ "$CODIGO" = 404 ] || [ "$CUERPO" = "$indice" ]; then pasa "sin banderas.json (instalación normal)"
else falla "existe banderas.json en una instalación normal (si es la demo, use --tipo demo)"; fi

if [ "$FALLAS" -eq 0 ]; then echo "RESULTADO: PASA"; exit 0; fi
echo "RESULTADO: FALLA ($FALLAS comprobaciones)"; exit 1
