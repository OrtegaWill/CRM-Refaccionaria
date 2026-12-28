#!/usr/bin/env bash
# IT-1139: prueba de resumen-fallas-ci.sh con un gh simulado en PATH. Los registros los genera esta misma prueba (nada copiado de corridas reales).
# Casos: (1) dotnet test con dos pruebas fallidas, (2) Docker, (3) guion del instalador, (4) corrida sin fallas, (5) una contraseña que debe salir enmascarada, (6) un registro de 5,000 líneas no pasa de 40 por trabajo.
# Uso: bash docs/herramientas/pruebas/probar-resumen-fallas-ci.sh
set -euo pipefail
AQUI="$(cd "$(dirname "$(readlink -f "$0")")" && pwd)"
RES="$AQUI/../resumen-fallas-ci.sh"
[ -f "$RES" ] || { echo "FALLA  no existe $RES" >&2; exit 1; }
T="$(mktemp -d)"; trap 'rm -rf "$T"' EXIT
pasa() { echo "PASA   $*"; }
falla() { echo "FALLA  $*" >&2; [ ! -f "$T/res.txt" ] || cat "$T/res.txt" >&2; exit 1; }
mkdir -p "$T/bin"
cat > "$T/bin/gh" <<'SIM'
#!/usr/bin/env bash
# Solo "gh run view <id> --json jobs" y "gh run view <id> --log-failed".
[ "$1 $2" = "run view" ] || { echo "gh simulado: no soporta: $*" >&2; exit 2; }
case "$*" in
  *--json*jobs*) cat "$SIM/jobs.json";;
  *--log-failed*) cat "$SIM/log.txt";;
  *) echo "gh simulado: no soporta: $*" >&2; exit 2;;
esac
SIM
chmod 755 "$T/bin/gh"; export PATH="$T/bin:$PATH"
[ "$(command -v gh)" = "$T/bin/gh" ] || falla "el gh simulado no quedó primero en PATH"
nuevo() { export SIM="$T/caso"; rm -rf "$SIM"; mkdir -p "$SIM"; : > "$SIM/log.txt"; }
# linea trabajo paso texto -> línea de «gh run view --log-failed» (trabajo, paso, marca de tiempo y texto, separados por tabuladores; con color ANSI)
linea() { printf '%s\t%s\t2026-12-28T01:02:03.4567890Z \033[31m%s\033[0m\n' "$1" "$2" "$3" >> "$SIM/log.txt"; }
jobs() {  # trabajo:conclusión ...
  local o='{"jobs":[' sep=""; for p in "$@"; do o="$o$sep{\"databaseId\":1,\"name\":\"${p%:*}\",\"conclusion\":\"${p##*:}\"}"; sep=","; done; echo "$o]}" > "$SIM/jobs.json"
}
corre() { bash "$RES" 4242 "$T/res.txt" > "$T/pantalla.txt" 2>&1 || RC=$?; }

# (1) dotnet test con dos pruebas fallidas
nuevo; jobs "Integración (taller):failure" "Frontend:success"; RC=0
linea "Integración (taller)" "Pruebas" "  Failed Plataforma.Pruebas.Taller.UnaPrueba.Caso_uno [2 s]"
linea "Integración (taller)" "Pruebas" "  Error Message:"
linea "Integración (taller)" "Pruebas" "   Assert.Equal() Failure: Expected 404, Actual 200"
linea "Integración (taller)" "Pruebas" "  Failed Plataforma.Pruebas.Taller.OtraPrueba.Caso_dos [1 s]"
linea "Integración (taller)" "Pruebas" "  Error Message:"
linea "Integración (taller)" "Pruebas" "   Assert.True() Failure"
linea "Integración (taller)" "Pruebas" "##[error]Process completed with exit code 1."
corre; [ "$RC" -eq 0 ] || falla "(1) debía salir 0 (salió $RC)"
grep -q 'Integración (taller)' "$T/res.txt" && grep -q 'Pruebas' "$T/res.txt" || falla "(1) falta el trabajo o el paso que falló"
grep -q 'Plataforma.Pruebas.Taller.UnaPrueba.Caso_uno' "$T/res.txt" && grep -q 'Plataforma.Pruebas.Taller.OtraPrueba.Caso_dos' "$T/res.txt" || falla "(1) faltan los nombres completos de las dos pruebas"
grep -q 'Expected 404, Actual 200' "$T/res.txt" || falla "(1) falta la primera línea del mensaje de la primera prueba"
! grep -q 'Frontend' "$T/res.txt" || falla "(1) no debía nombrar el trabajo que pasó"
! grep -q $'\033' "$T/res.txt" && ! grep -qE '2026-12-28T01:02' "$T/res.txt" || falla "(1) quedaron códigos ANSI o marcas de tiempo"
grep -qF "$T/res.txt" "$T/pantalla.txt" && grep -qE '1' "$T/pantalla.txt" && [ "$(wc -l < "$T/pantalla.txt")" -le 3 ] || falla "(1) la pantalla debía mostrar solo la ruta y el conteo"
pasa "(1) dotnet test: trabajo, paso, dos pruebas con nombre completo y primera línea del mensaje; sin ANSI ni marcas de tiempo"

# (2) Docker
nuevo; jobs "Integración (caja):failure"; RC=0
linea "Integración (caja)" "Pruebas" "System.Exception: algo"
linea "Integración (caja)" "Pruebas" "Docker.DotNet.DockerImageNotFoundException: No such image: mysql:8.4"
corre; [ "$RC" -eq 0 ] || falla "(2) debía salir 0"
grep -q 'DockerImageNotFoundException' "$T/res.txt" || falla "(2) falta la causa de Docker"
pasa "(2) Docker: la causa DockerImageNotFoundException sale en el resumen"

# (3) guion del instalador
nuevo; jobs "Central en Linux: probar-central-linux.sh:failure"; RC=0
linea "Central en Linux: probar-central-linux.sh" "probar-central-linux.sh" "PASA   CA-1 instalación nueva"
linea "Central en Linux: probar-central-linux.sh" "probar-central-linux.sh" "FALLA  CA-3: MySQL debe escuchar solo en 127.0.0.1"
corre; [ "$RC" -eq 0 ] || falla "(3) debía salir 0"
grep -q 'FALLA  CA-3: MySQL debe escuchar solo en 127.0.0.1' "$T/res.txt" || falla "(3) falta la línea FALLA del guion"
pasa "(3) guion del instalador: la línea FALLA sale en el resumen"

# (4) corrida sin fallas
nuevo; jobs "Backend:success" "Frontend:skipped"; RC=0
corre; [ "$RC" -eq 0 ] || falla "(4) debía salir 0"
grep -qi 'sin trabajos fallidos' "$T/res.txt" || falla "(4) debía decir «sin trabajos fallidos»"
pasa "(4) sin fallas: «sin trabajos fallidos» y sale 0"

# (5) una contraseña generada por la prueba sale enmascarada
nuevo; jobs "Integración (finanzas):failure"; RC=0
SECRETO="clave-generada-$(date +%s%N)"
linea "Integración (finanzas)" "Pruebas" "Server=127.0.0.1;Password=$SECRETO;Database=x  Connect Timeout expired"
linea "Integración (finanzas)" "Pruebas" "Authorization: Bearer $SECRETO"
linea "Integración (finanzas)" "Pruebas" "token=$SECRETO pwd=$SECRETO Contrasena: $SECRETO"
corre; [ "$RC" -eq 0 ] || falla "(5) debía salir 0"
! grep -qF "$SECRETO" "$T/res.txt" "$T/pantalla.txt" || falla "(5) el valor secreto salió en el resumen"
grep -q 'Connect Timeout' "$T/res.txt" || falla "(5) falta la línea de tiempo agotado"
pasa "(5) Password, pwd, Contrasena, token y Authorization salen enmascarados y el resto de la línea se conserva"

# (6) un registro de 5,000 líneas no pasa de 40 por trabajo
nuevo; jobs "Integración (ventas):failure"; RC=0
for i in $(seq 1 5000); do linea "Integración (ventas)" "Pruebas" "  Failed Plataforma.Pruebas.Ventas.Prueba$i [1 s]"; done
corre; [ "$RC" -eq 0 ] || falla "(6) debía salir 0"
[ "$(wc -l < "$T/res.txt")" -le 40 ] || falla "(6) el resumen tiene $(wc -l < "$T/res.txt") líneas y el tope es 40 por trabajo"
awk 'length($0) > 200 { exit 1 }' "$T/res.txt" || falla "(6) hay líneas de más de 200 caracteres"
pasa "(6) un registro de 5,000 líneas da un resumen de $(wc -l < "$T/res.txt") líneas (tope 40 por trabajo)"
# (7) el registro aún no está disponible: el paso sale de la lista de pasos de la corrida y se avisa
nuevo; RC=0
echo '{"jobs":[{"databaseId":1,"name":"Servidor: integración (x)","conclusion":"failure","steps":[{"name":"Preparar","conclusion":"success"},{"name":"Pruebas de integración","conclusion":"failure"}]}]}' > "$SIM/jobs.json"
corre; [ "$RC" -eq 0 ] || falla "(7) debía salir 0"
grep -q 'Paso: Pruebas de integración' "$T/res.txt" && grep -qi 'registro del trabajo no está disponible' "$T/res.txt" || falla "(7) falta el paso de la lista o el aviso de registro no disponible"
pasa "(7) sin registro: el paso sale de la lista de pasos y se avisa"
echo "El resumen de fallas cumple AC-1139-1 y AC-1139-2"
