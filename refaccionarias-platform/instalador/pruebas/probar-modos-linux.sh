#!/usr/bin/env bash
# IT-486 (DEC-257, DEC-258): modos de instalación 1/2/3 de instalar.sh. Parte SIN servidor ni MySQL: usa un paquete mínimo y solo comprueba lo que ocurre
# ANTES de cambiar nada (validación de --modo, menú, sin terminal, modo 3 sin demo o con datos del negocio). Lo que instala de verdad (marcas, SAT, demo)
# lo prueba probar-linux.sh (modos 1 y 2, reinstalar y actualizar) y demo/pruebas/probar-demo-linux.sh (modo 3) en la integración continua.
# Uso: sudo probar-modos-linux.sh      (no cambia nada en el equipo: todo sale con código distinto de 0 antes de instalar)
set -euo pipefail
AQUI="$(cd "$(dirname "$(readlink -f "$0")")" && pwd)"
INSTALADOR="$(dirname "$AQUI")"
[ "$(id -u)" -eq 0 ] || { echo "Use sudo (instalar.sh pide administrador)" >&2; exit 1; }
T="$(mktemp -d)"; trap 'rm -rf "$T"' EXIT; chmod 755 "$T"
pasa() { echo "PASA   $*"; }
falla() { echo "FALLA  $*" >&2; [ -f "$T/s.txt" ] && tail -15 "$T/s.txt" >&2; exit 1; }
# shellcheck source=../linux/lib/comun.sh
. "$INSTALADOR/linux/lib/comun.sh"
M="$T/paquete/plataforma-0.0.0-ci.7-linux-x64"; mkdir -p "$M/servidor" "$M/lib" "$M/migraciones/core" "$M/wwwroot"
echo "0.0.0-ci.7" > "$M/VERSION"; cp "$INSTALADOR/linux/instalar.sh" "$INSTALADOR/linux/desinstalar.sh" "$M/"; cp "$INSTALADOR/linux/lib/"*.sh "$M/lib/"
echo "SELECT 1;" > "$M/migraciones/core/0001_prueba.sql"; echo x > "$M/servidor/Plataforma.Anfitrion.Sucursal"; echo "<html></html>" > "$M/wwwroot/index.html"
calcular_huella "$M" > "$M/HUELLA"
CARPETA="$T/carpeta-no-existe"   # nunca se crea: toda negativa ocurre antes
NEGOCIO=(--sucursal-nombre "Sucursal de prueba" --sucursal-codigo S1 --organizacion "Organizacion de prueba" --razon-social "Empresa de prueba SA" --identificador-fiscal XAXX010101000
         --zona-horaria America/Mexico_City --precios-con-impuesto si --admin-nombre-acceso admin --admin-nombre "Administrador" --primera-pc-nombre PC1 --primera-pc-tipo caja)
BASICOS=(--direccion localhost --carpeta "$CARPETA" --puerto 8499 --nombre-servicio prueba-modos --base-datos prueba_modos)
correr() {  # código esperado, texto esperado, argumentos...: sin terminal (stdin y stdout no son terminal)
  local esperado="$1" texto="$2"; shift 2; local rc=0
  ( cd "$M" && ./instalar.sh "$@" ) < /dev/null > "$T/s.txt" 2>&1 || rc=$?
  [ "$rc" -eq "$esperado" ] || falla "código $rc, esperado $esperado: instalar.sh $*"
  grep -qF -- "$texto" "$T/s.txt" || falla "falta «$texto» en la salida de: instalar.sh $*"
  [ ! -e "$CARPETA" ] || falla "se creó la carpeta de la instalación: no debía cambiar nada ($*)"
}
# Corre instalar.sh bajo un pseudo-terminal, escribe las respuestas (separadas por |; EOF = Ctrl+D) y deja la salida en $SALIDA. Devuelve su código.
terminal() {
  python3 -I - "$M" "$@" <<'PY'
import os, pty, sys, time, select
carpeta, lineas, args = sys.argv[1], sys.argv[2].split("|") if len(sys.argv) > 2 else [], sys.argv[3:]
PY
}
terminal() {  # "resp1|resp2|…" argumentos...; "EOF" al final de las respuestas cierra la entrada (Ctrl+D)
  local resp="$1"; shift
  python3 -I -c '
import os, pty, sys, time, select
carpeta, resp, args = sys.argv[1], sys.argv[2], sys.argv[3:]
pid, fd = pty.fork()
if pid == 0:
    os.chdir(carpeta); os.execv("./instalar.sh", ["./instalar.sh"] + args)
salida = b""
def leer(seg):
    global salida
    fin = time.time() + seg
    while time.time() < fin:
        r, _, _ = select.select([fd], [], [], 0.1)
        if r:
            try:
                d = os.read(fd, 4096)
            except OSError:
                return False
            if not d: return False
            salida += d
    return True
leer(1.0)
for r in resp.split("|"):
    if r == "EOF":
        os.write(fd, b"\x04")
    else:
        os.write(fd, r.encode() + b"\n")
    if not leer(0.7): break
leer(1.0)
_, estado = os.waitpid(pid, 0)
open(os.environ["SALIDA"], "wb").write(salida)
sys.exit(os.waitstatus_to_exitcode(estado))
' "$M" "$resp" "$@"
}
echo "== AC-INS-257-01: --modo solo acepta 1, 2 o 3 exactos"
for malo in 0 4 01 " 1" "1 " uno "" 12 -1 1.0; do
  rc=0; ( cd "$M" && ./instalar.sh "${NEGOCIO[@]}" "${BASICOS[@]}" --modo "$malo" ) < /dev/null > "$T/s.txt" 2>&1 || rc=$?
  [ "$rc" -eq 2 ] || falla "--modo '$malo' debía salir con 2 y salió con $rc"
  grep -qF -- "--modo debe ser 1, 2 o 3" "$T/s.txt" || falla "--modo '$malo': falta el mensaje"
  [ ! -e "$CARPETA" ] || falla "--modo '$malo' cambió algo"
done
pasa "AC-INS-257-01: 0, 4, 01, ' 1', '1 ', uno, vacío, 12, -1 y 1.0 salen con 2 sin cambiar nada"

echo "== AC-INS-257-02: sin terminal y sin --modo, instalación nueva: se detiene"
correr 2 "Indique --modo 1|2|3 (no hay terminal para preguntar)" "${NEGOCIO[@]}" "${BASICOS[@]}"
pasa "AC-INS-257-02: sin terminal y sin --modo sale con 2 y no cambia nada"

echo "== AC-INS-257-03: el menú pide 1, 2 o 3, repite ante lo inválido y no tiene opción por omisión"
rc=0; SALIDA="$T/s.txt" terminal "|x|9|0|EOF" "${NEGOCIO[@]}" "${BASICOS[@]}" || rc=$?
[ "$rc" -eq 3 ] || falla "menú: Enter vacío, x, 9, 0 y Ctrl+D debían salir con 3 y salió con $rc"
[ "$(grep -c "Respuesta no válida" "$T/s.txt")" -ge 4 ] || falla "menú: debía rechazar las cuatro respuestas inválidas"
grep -q "Entrada cerrada" "$T/s.txt" || falla "menú: Ctrl+D debía decir que no se cambió nada"
[ ! -e "$CARPETA" ] || falla "menú: Ctrl+D cambió algo"
pasa "AC-INS-257-03: Enter vacío y respuestas inválidas se repiten (sin opción por omisión); Ctrl+D sale con 3"
rc=0; SALIDA="$T/s.txt" terminal "3" "${BASICOS[@]}" || rc=$?
[ "$rc" -eq 3 ] || falla "menú: la respuesta 3 en un paquete sin demo debía salir con 3 y salió con $rc"
grep -q "no trae la demo" "$T/s.txt" || falla "menú: la respuesta 3 debía llegar al modo 3 (sin demo en este paquete mínimo)"
pasa "AC-INS-257-03: la respuesta 3 del menú entra al modo 3 (y se niega sin demo, código 3)"
rc=0; SALIDA="$T/s.txt" terminal " 1|1 | 2 |	3|EOF" "${NEGOCIO[@]}" "${BASICOS[@]}" || rc=$?
[ "$rc" -eq 3 ] && [ "$(grep -c "Respuesta no válida" "$T/s.txt")" -ge 4 ] || falla "menú: ' 1', '1 ', ' 2 ' y tabulador debían rechazarse (paridad exacta con -Modo) y repetir la pregunta (rc=$rc)"
grep -q "Entrada cerrada" "$T/s.txt" && [ ! -e "$CARPETA" ] || falla "menú: con respuestas con espacios debía seguir preguntando hasta Ctrl+D sin cambiar nada"
pasa "AC-INS-257-03: el menú no recorta espacios: ' 1', '1 ', ' 2 ' se rechazan y se repite la pregunta"

echo "== AC-INS-257-05 y 08: modo 3"
correr 3 "no trae la demo" --modo 3 "${BASICOS[@]}"
pasa "AC-INS-257-05: un paquete sin demo/ se niega con 3"
for opcion in --organizacion --razon-social --identificador-fiscal --zona-horaria --precios-con-impuesto --sucursal-nombre --sucursal-codigo --admin-nombre-acceso --admin-nombre --moneda; do
  valor=x; [ "$opcion" != --precios-con-impuesto ] || valor=si; [ "$opcion" != --moneda ] || valor=MXN
  correr 2 "El modo 3 trae su propia organización: no admite $opcion" --modo 3 "${BASICOS[@]}" "$opcion" "$valor"
done
correr 2 "El modo 3 no admite --mysql" --modo 3 "${BASICOS[@]}" --mysql existente
pasa "AC-INS-257-08: el modo 3 con cualquier dato del negocio o con --mysql sale con 2, sin cambiar nada"
echo "== --restaurar-base solo admite --modo 3"
: | gzip > "$T/v.sql.gz"
correr 2 "--restaurar-base solo admite --modo 3" --modo 1 "${NEGOCIO[@]}" "${BASICOS[@]}" --restaurar-base "$T/v.sql.gz"
pasa "--restaurar-base con --modo 1 o 2 sale con 2"
echo "== Revisor de IT-486: --modo 3 --restaurar-base con datos del negocio, a mano, sale con 2; el envoltorio de la demo sí los pasa"
: > "$T/vacio.sql.gz"
rc=0; ( cd "$M" && ./instalar.sh "${NEGOCIO[@]}" "${BASICOS[@]}" --modo 3 --restaurar-base "$T/vacio.sql.gz" ) < /dev/null > "$T/s.txt" 2>&1 || rc=$?
[ "$rc" -eq 2 ] && grep -q "trae su propia organización" "$T/s.txt" || falla "--modo 3 --restaurar-base con datos del negocio debía salir con 2 (salió con $rc)"
grep -q 'PLATAFORMA_DEMO_ENVOLTORIO=1 ./instalar.sh' "$INSTALADOR/demo/instalar-demo.sh" || falla "el envoltorio de la demo debe marcar PLATAFORMA_DEMO_ENVOLTORIO para pasar los datos de su manifiesto"
pasa "--modo 3 con --restaurar-base a mano rechaza los datos del negocio (2); solo el envoltorio de la demo los pasa"
BLOQUE="$(sed -n '/^COMPROBAR_BASE=0; DESTINO_CONOCIDO=0$/,/^fi$/p' "$INSTALADOR/linux/instalar.sh")"; [ -n "$BLOQUE" ] || falla "no se encontró el bloque COMPROBAR_BASE"
for m in 3 2; do
  r="$(BLOQUE="$BLOQUE" MODO_INST=$m bash -c 'destino_guardado() { return 0; }; sucursal_guardada() { return 0; }; MODO=nueva; RESTAURAR_BASE=x; PARAMETROS_GUARDADOS=p; BASE=b; MYSQL_MODO=i; MYSQL_ANF=a; MYSQL_PUERTO=1; SUC_CODIGO=S; FISCAL=F; eval "$BLOQUE"; echo $COMPROBAR_BASE')"
  [ "$m" = 3 ] && esperado=1 || esperado=0
  [ "$r" = "$esperado" ] || falla "modo $m con la configuración de la misma sucursal guardada: COMPROBAR_BASE debía ser $esperado y es $r"
done
pasa "el modo 3 siempre comprueba la base vacía, aunque haya una configuración guardada de la misma sucursal (instalación previa fallada)"
echo "== Revisor de IT-489 (menor 1): la demo solo sobre base vacía; el tipo solo se fija sobre una base que esta corrida comprobó vacía"
INST="$INSTALADOR/linux/instalar.sh"
FUN="$(sed -n '/^comprobar_base_elegida() {/,/^}$/p' "$INST")"; [ -n "$FUN" ] || falla "no se encontró comprobar_base_elegida"
for estado in misma_sucursal ajena otra_sucursal desconocido sin_sucursal; do
  rc=0; LIB="$INSTALADOR/linux/lib/comun.sh" FUN="$FUN" ESTADO="$estado" bash -c 'set -euo pipefail; . "$LIB"; clasificar_base() { printf "%s" "$ESTADO"; }
    BASE=b SUC_CODIGO=S1 FISCAL=X CONFIRMO_BASE=1 DESTINO_CONOCIDO=0 MODO_INST=3; eval "$FUN"; comprobar_base_elegida cnf cli' > "$T/s.txt" 2>&1 || rc=$?
  [ "$rc" -eq 3 ] || falla "modo 3 con la base en estado '$estado' (aun con --confirmo-base-con-datos) debía salir con 3 y salió con $rc"
  grep -q "solo se instala sobre una base vacía" "$T/s.txt" || falla "modo 3 con '$estado': falta el mensaje de base no vacía"
done
rc=0; LIB="$INSTALADOR/linux/lib/comun.sh" FUN="$FUN" ESTADO=vacia bash -c 'set -euo pipefail; . "$LIB"; clasificar_base() { printf "%s" "$ESTADO"; }
  BASE=b SUC_CODIGO=S1 FISCAL=X CONFIRMO_BASE=0 DESTINO_CONOCIDO=0 MODO_INST=3; eval "$FUN"; comprobar_base_elegida cnf cli' > "$T/s.txt" 2>&1 || rc=$?
[ "$rc" -eq 0 ] || falla "modo 3 con la base vacía debía seguir (salió con $rc)"
pasa "modo 3: base con datos de otra aplicación, de otra sucursal, de esta sucursal (aun con confirmación), sin sucursal o no comprobable sale con 3; la vacía sigue"
MARCAR="$(sed -n '/^marca_fijar() {/,/^}$/p;/^marcar_demo() {/,/^}$/p' "$INST")"; [ -n "$MARCAR" ] || falla "no se encontraron marca_fijar y marcar_demo"
mkdir -p "$T/falso"; printf '#!/usr/bin/env bash\necho "$@" >> "%s/llamadas.txt"\n' "$T" > "$T/falso/comando.sh"; chmod +x "$T/falso/comando.sh"; : > "$T/llamadas.txt"
rc=0; LIB="$INSTALADOR/linux/lib/comun.sh" MARCAR="$MARCAR" bash -c 'set -euo pipefail; . "$LIB"; CARPETA="$1"; TMP_MYSQL="$2"; BASE_VACIA_VERIFICADA=0; eval "$MARCAR"; marcar_demo' _ "$T/falso" "$T" > "$T/s.txt" 2>&1 || rc=$?
[ "$rc" -ne 0 ] && [ ! -s "$T/llamadas.txt" ] || falla "marcar_demo sin base comprobada vacía debía negarse sin llamar a marca-instalacion (rc=$rc)"
LIB="$INSTALADOR/linux/lib/comun.sh" MARCAR="$MARCAR" bash -c 'set -euo pipefail; . "$LIB"; CARPETA="$1"; TMP_MYSQL="$2"; BASE_VACIA_VERIFICADA=1; eval "$MARCAR"; marcar_demo' _ "$T/falso" "$T" > "$T/s.txt" 2>&1 || falla "marcar_demo con la base comprobada vacía debía marcar"
grep -qx "marca-instalacion fijar --tipo demo" "$T/llamadas.txt" || falla "marcar_demo no llamó a «marca-instalacion fijar --tipo demo»"
[ "$(grep -c -- 'fijar --tipo' "$INST")" -le 2 ] && [ "$(grep -c 'marca_fijar --tipo' "$INST")" -eq 1 ] || falla "el instalador fija el tipo en más de un lugar (solo marcar_demo puede)"
pasa "el tipo solo se fija con marcar_demo y esta se niega sin que la corrida haya comprobado la base vacía"
echo "== IT-589: banderas.json solo en la instalación marcada demo"
mkdir -p "$T/inst/wwwroot"; B="$T/inst/wwwroot/banderas.json"
banderas_demo "$T/inst" demo
[ "$(cat "$B")" = '{"banderas":{"taller":true,"fis":true}}' ] || falla "la demo debía escribir taller y fis encendidas"
for tipo in productiva "" DEMO demo2; do
  banderas_demo "$T/inst" demo; banderas_demo "$T/inst" "$tipo"
  [ ! -e "$B" ] || falla "con la marca '$tipo' no debe quedar banderas.json"
done
grep -qx 'banderas_demo "$CARPETA" "$(marca_leer tipo || true)"' "$INST" || falla "instalar.sh no ajusta las banderas según la marca"
[ "$(grep -c 'banderas_demo' "$INST")" -eq 1 ] || falla "instalar.sh escribe las banderas en más de un lugar"
grep -q '^banderas_demo "$CARPETA" productiva' "$INSTALADOR/linux/restablecer-limpia.sh" || falla "restablecer a limpia no quita las banderas"
[ -z "$(find "$INSTALADOR/comun" "$INSTALADOR/demo" -name banderas.json)" ] || falla "ningún paquete debe traer banderas.json"
pasa "IT-589: solo la marca exacta demo escribe banderas.json; las demás lo quitan"
# IT-1124 (DEC-336): ningún guion ni archivo de paquete apaga Taller. Los .md quedan fuera (pueden explicar cómo apagarlo en una instalación de prueba).
APAGA='taller\\*"+[[:space:]]*:[[:space:]]*false'
# IT-1126 (Q-028): las dos pruebas del humo escriben el apagado a propósito (es lo que el humo debe rechazar). Se excluyen esos dos archivos por su
# ruta exacta, nunca por nombre ni con comodines: uno igual en otra carpeta sigue contando.
apagan_taller() {  # carpeta del instalador
  { grep -rIilE --exclude='*.md' -- "$APAGA" "$1" || true; } | { grep -vxF -e "$1/pruebas/probar-humo-linux.sh" -e "$1/pruebas/probar-humo-windows.ps1" || true; }
}
hallados="$(apagan_taller "$INSTALADOR")"
[ -z "$hallados" ] || falla "IT-1124: estos archivos del instalador apagan Taller: $hallados"
pasa "IT-1124: ningún guion ni archivo del instalador apaga Taller"
# IT-1126: el control sigue fallando para todo lo demás. Árbol de mentira cuyo contenido es el de las propias pruebas del humo.
CONTROL="$T/control"
for d in pruebas/probar-humo-linux.sh pruebas/probar-humo-windows.ps1 pruebas/humo-posinstalacion.sh linux/probar-humo-linux.sh windows/probar-humo-windows.ps1 otra/pruebas/probar-humo-linux.sh; do
  mkdir -p "$CONTROL/$(dirname "$d")"
  case "$d" in *.ps1) cp "$AQUI/probar-humo-windows.ps1" "$CONTROL/$d";; *) cp "$AQUI/probar-humo-linux.sh" "$CONTROL/$d";; esac
done
obtenidos="$(apagan_taller "$CONTROL" | sed "s|^$CONTROL/||" | LC_ALL=C sort | tr '\n' ' ')"
[ "$obtenidos" = "linux/probar-humo-linux.sh otra/pruebas/probar-humo-linux.sh pruebas/humo-posinstalacion.sh windows/probar-humo-windows.ps1 " ] \
  || falla "IT-1126: el control de Taller solo debía excluir las dos pruebas del humo por su ruta; detectó: $obtenidos"
pasa "IT-1126: cualquier otro archivo que apague Taller sigue haciendo fallar el control"
echo "== IT-591: adaptador de CFDI Express (sandbox) solo en la instalación marcada demo, sin llave y solo en test"
C="$T/unidad.service.d/fiscal-demo.conf"
fiscal_demo "$C" demo || falla "la demo debía escribir el complemento fiscal (y avisar que cambió)"
grep -qx 'Environment=Plataforma__Fiscal__CfdiExpress__Activo=true' "$C" || falla "la demo debía activar el adaptador"
grep -qx 'Environment=Plataforma__Fiscal__CfdiExpress__Ambiente=test' "$C" || falla "IT-591 mutación 3: la demo solo admite el ambiente test"
[ "$(grep -c 'Ambiente=' "$C")" -eq 1 ] || falla "IT-591 mutación 3: un solo ambiente en el complemento"
! grep -qiE 'sk_(test|live)_|ArchivoDeLlave|Llave' "$C" || falla "IT-591 mutación 2: el complemento no lleva llave ni ruta de llave"
! fiscal_demo "$C" demo || falla "repetir la demo sin cambios no debe pedir reinicio"
for tipo in productiva "" DEMO demo2; do
  fiscal_demo "$C" demo || true
  fiscal_demo "$C" "$tipo" || falla "con la marca '$tipo' debía quitar el complemento (y avisar que cambió)"
  [ ! -e "$C" ] || falla "IT-591 mutación 1: con la marca '$tipo' no debe quedar el adaptador configurado"
  ! fiscal_demo "$C" "$tipo" || falla "sin complemento y sin demo no hay nada que reiniciar"
done
[ "$(grep -c 'fiscal_demo ' "$INST")" -eq 1 ] && grep -q 'fiscal_demo "/etc/systemd/system/$UNIDAD.d/fiscal-demo.conf" "$(marca_leer tipo || true)"' "$INST" || falla "instalar.sh debe ajustar el adaptador según la marca, en un solo lugar"
! grep -q 'CfdiExpress' "$INST" || falla "IT-591 mutación 1: instalar.sh no escribe el adaptador fuera de fiscal_demo"
grep -q 'fiscal_demo "/etc/systemd/system/$UNIDAD.d/fiscal-demo.conf" productiva' "$INSTALADOR/linux/restablecer-limpia.sh" || falla "restablecer a limpia no quita el adaptador"
grep -q 'rm -rf "/etc/systemd/system/$SERVICIO.service.d"' "$INSTALADOR/linux/desinstalar.sh" || falla "desinstalar no quita el complemento"
[ -z "$(grep -rlE 'sk_(test|live)_[A-Za-z0-9]' "$INSTALADOR" --exclude-dir=pruebas 2> /dev/null)" ] || falla "IT-591 mutación 2: el instalador contiene una llave"
pasa "IT-591: solo la marca exacta demo configura el adaptador (test, sin llave); las demás lo quitan"
echo "== Terminó bien"
