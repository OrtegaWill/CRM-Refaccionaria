#!/usr/bin/env bash
# IT-1139: prueba de resumen-fallas-ci.sh con un gh simulado (AC-1139-1 y AC-1139-2). No toca GitHub.
# Uso: probar-resumen-fallas-ci.sh   (opcional: RESUMEN_GUION=<otra copia del guion>, para mutaciones)
aqui=$(cd "$(dirname "$0")" && pwd)
guion=${RESUMEN_GUION:-$aqui/../resumen-fallas-ci.sh}
work=$(mktemp -d "${TMPDIR:-/tmp}/resumen-XXXXXX")
trap 'rm -rf "$work"' EXIT
mkdir -p "$work/bin"

# gh simulado: "run view" da la tabla de trabajos (ya como la daría --jq); "api" da el registro del trabajo.
cat > "$work/bin/gh" <<'GH'
#!/usr/bin/env bash
d=${FAKE_GH_DIR:?}
case "$1 $2" in
  "run view") case "$*" in
      *status*) if [ -f "$d/estado" ]; then cat "$d/estado"; else echo "completed failure"; fi ;;
      *) cat "$d/trabajos" ;;
    esac ;;
  "api "*) j=${2%/logs}
    # como el gh reciente exige la opción; con "gh-viejo" la rechaza
    if [ -e "$d/gh-viejo" ]; then [ -z "${3:-}" ] || exit 1; else [ "${3:-}" = --allow-escape-sequences ] || exit 1; fi
    cat "$d/log-${j##*/}" ;;
  *) exit 1 ;;
esac
GH
chmod +x "$work/bin/gh"

fallas=0
afirmar() { if eval "$1"; then echo "PASA   $2"; else echo "FALLA  $2"; fallas=$((fallas + 1)); fi; }
tiene() { grep -qF -- "$1" "$work/salida.txt"; }
t='2026-01-01T00:00:00.0000000Z '
registro() { while IFS= read -r l; do printf '%s%s\n' "$t" "$l"; done; }
caso() { FAKE_GH_DIR="$work/$1"; export FAKE_GH_DIR; mkdir -p "$FAKE_GH_DIR"; }
trabajo() { printf '%s\t%s\t%s\t%s\n' "$1" "$2" "${4:-failure}" "$3" >> "$FAKE_GH_DIR/trabajos"; }
# shellcheck disable=SC2034  # rc se lee dentro de las cadenas que evalúa afirmar
correr() { PATH="$work/bin:$PATH" bash "$guion" 1 "$work/salida.txt" > "$work/pantalla" 2> "$work/errores"; rc=$?; }

caso dotnet; trabajo 11 "Servidor: unitarias" "Pruebas"
registro > "$FAKE_GH_DIR/log-11" <<'L'
  Failed Ejemplo.Pruebas.CajaPruebas.AC_1_cuadra [2 s]
  Error Message:
[xUnit.net 00:00:01.00]     Ejemplo.Pruebas.CajaPruebas.BR_2_rechaza(monto: "1") [FAIL]
   Assert.Equal() Failure: valores distintos
   Expected: 10
   Actual:   12
  Stack Trace:
  Failed Ejemplo.Pruebas.CajaPruebas.BR_2_rechaza(monto: "1") [< 1 ms]
  Error Message:
   System.InvalidOperationException : sin turno abierto
##[error]Process completed with exit code 1.
L
correr
afirmar '[ $rc -eq 0 ] && grep -qF "trabajos fallidos: 1, pruebas fallidas: 2" "$work/pantalla"' "dotnet: ruta y conteo en pantalla"
afirmar 'tiene "== Servidor: unitarias (failure)" && tiene "Paso: Pruebas"' "dotnet: trabajo y paso"
afirmar 'tiene "- Ejemplo.Pruebas.CajaPruebas.AC_1_cuadra" && tiene "Assert.Equal() Failure: valores distintos"' "dotnet: primera prueba y su mensaje"
afirmar 'tiene "valores distintos | Expected: 10 | Actual:   12"' "dotnet: esperado y obtenido"
afirmar 'tiene "- Ejemplo.Pruebas.CajaPruebas.BR_2_rechaza(monto: \"1\")" && tiene "sin turno abierto"' "dotnet: segunda prueba y su mensaje"

caso docker; trabajo 22 "Integración" "Pruebas de integración"
registro > "$FAKE_GH_DIR/log-22" <<'L'
   Docker.DotNet.DockerImageNotFoundException : No such image: mysql:8.4
   Docker.DotNet.DockerImageNotFoundException : No such image: mysql:8.4
MySql.Data.MySqlClient.MySqlException: Connect Timeout expired
L
correr
afirmar 'tiene "DockerImageNotFoundException" && [ "$(grep -c DockerImageNotFoundException "$work/salida.txt")" -eq 1 ]' "Docker: el error aparece una vez"
afirmar 'tiene "Connect Timeout expired"' "Docker: tiempo agotado de MySQL"

caso instalador; trabajo 33 "Instalador Linux" "Probar instalador"
{ printf '%s\033[36;1mfalla() { echo "FALLA  eco del guion"; }\033[0m\n' "$t"
  printf '%s\033[31mFALLA  no creó el servicio\033[0m\n' "$t"; } > "$FAKE_GH_DIR/log-33"
correr
afirmar 'tiene "FALLA  no creó el servicio" && ! tiene "eco del guion" && ! grep -q "$(printf "\033")" "$work/salida.txt" && ! tiene "2026-01-01"' "instalador: FALLA sin colores, marcas de tiempo ni eco"

touch "$work/instalador/gh-viejo"; caso instalador; correr
afirmar 'tiene "FALLA  no creó el servicio"' "gh sin la opción de secuencias de escape: también lee el registro"

caso sinlog; trabajo 77 "Sin registro" "Correr"
correr
afirmar '[ $rc -eq 4 ] && tiene "registro vacío o ilegible"' "registro que no baja: lo dice y sale con error"

caso vacio; trabajo 78 "Vacío" "Correr"; : > "$FAKE_GH_DIR/log-78"
correr
afirmar '[ $rc -eq 4 ] && tiene "registro vacío o ilegible"' "registro vacío: error"

caso binario; trabajo 79 "Binario" "Correr"; printf 'PK\003\004\000\001\377\376\n\000\000\n' > "$FAKE_GH_DIR/log-79"
correr
afirmar '[ $rc -eq 4 ] && tiene "registro vacío o ilegible"' "registro binario: error"

caso cancelado; trabajo 80 "Cancelado" "" cancelled; : > "$FAKE_GH_DIR/log-80"
trabajo 81 "Con registro" "Correr"; echo "${t}FALLA  algo real" > "$FAKE_GH_DIR/log-81"
correr
afirmar '[ $rc -eq 4 ] && tiene "== Cancelado (cancelled)" && tiene "registro vacío o ilegible" && tiene "FALLA  algo real"' "trabajo cancelado sin registro: error, y resume los demás"

caso curso; echo "in_progress " > "$FAKE_GH_DIR/estado"; : > "$FAKE_GH_DIR/trabajos"
correr
afirmar '[ $rc -eq 3 ] && tiene "corrida en curso" && grep -qF "corrida en curso" "$work/errores" && ! tiene "sin trabajos fallidos"' "corrida en curso: no la da por verde"

caso cola; echo "queued " > "$FAKE_GH_DIR/estado"; : > "$FAKE_GH_DIR/trabajos"
correr
afirmar '[ $rc -eq 3 ] && tiene "corrida en curso (queued)"' "corrida en cola: igual"

caso sintrabajos; echo "completed startup_failure" > "$FAKE_GH_DIR/estado"; : > "$FAKE_GH_DIR/trabajos"
correr
afirmar '[ $rc -eq 4 ] && tiene "terminó en startup_failure"' "falla sin trabajos: no la da por verde"

caso verde; : > "$FAKE_GH_DIR/trabajos"; echo "completed success" > "$FAKE_GH_DIR/estado"
correr
afirmar '[ $rc -eq 0 ] && tiene "sin trabajos fallidos" && grep -qF "sin trabajos fallidos" "$work/pantalla"' "sin fallas: lo dice y sale 0"

caso secreto; trabajo 44 "Secretos" "Correr"
g="g$$x$RANDOM"
registro > "$FAKE_GH_DIR/log-44" <<L
FALLA  Server=db;Password=${g}a;Database=x
FALLA  pwd=${g}b y MYSQL_PASSWORD="${g}c con espacio"
FALLA  Contrasena de root: ${g}d
FALLA  {"token": "${g}e"} --token ${g}f
FALLA  Authorization: Bearer ${g}h
L
correr
afirmar '! tiene "$g" && tiene "Password=***;Database=x" && tiene "Authorization: ***"' "secretos: enmascarados"

caso largo; trabajo 55 "Grande" "Pruebas"; trabajo 66 "Otro" "Pruebas"
awk -v t="$t" 'BEGIN{for(i=1;i<=1000;i++){print t "  Failed E.P.prueba_" i " [1 ms]"; print t "  Error Message:"; print t "   fallo " i; printf "%s##[error]distinto %c%c\n", t, 97+i%26, 97+int(i/26)%26; print t "   Tipo" i "Exception: " sprintf("%0300d", i)}}' > "$FAKE_GH_DIR/log-55"
cp "$FAKE_GH_DIR/log-55" "$FAKE_GH_DIR/log-66"
correr
afirmar '[ "$(wc -l < "$FAKE_GH_DIR/log-55")" -eq 5000 ]' "largo: el registro de prueba tiene 5,000 líneas"
afirmar 'awk "/^== /{n=0} {n++; if (n>40 || length(\$0)>200) m=1} END{exit m}" "$work/salida.txt" && [ "$(grep -c "^== " "$work/salida.txt")" -eq 2 ]' "largo: 40 líneas como máximo por trabajo y 200 caracteres por línea"
afirmar 'tiene "Pruebas fallidas: 1000" && tiene "más sin listar"' "largo: dice cuántas no caben"

if [ "$fallas" -eq 0 ]; then echo "TODO PASA"; else echo "$fallas FALLAS"; exit 1; fi
