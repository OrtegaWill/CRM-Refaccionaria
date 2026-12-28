#!/usr/bin/env bash
# Prueba de con-mysql-pruebas.sh (IT-921): con bash -x la cadena no sale en stdout ni stderr. Sin Docker real: docker de mentira en el PATH.
# Uso, desde la raíz del repositorio: docs/herramientas/probar-con-mysql-pruebas.sh   Sale con 1 si un caso no da lo esperado.
# Mutación que debe morir: quitar el «set +x» de con-mysql-pruebas.sh (caso X1-sin-eco: la clave aparece en la traza).
set -u
G=$(cd "$(dirname "$0")" && pwd)/con-mysql-pruebas.sh
T=$(mktemp -d "${TMPDIR:-/tmp}/conmysql-prueba.XXXXXX"); trap 'rm -rf "$T"' EXIT
CLAVE=CLAVE-FICTICIA-123; fallas=0
mkdir -p "$T/bin" "$T/home" "$T/tmp"; chmod 700 "$T/tmp"
# Docker de mentira: «ps» devuelve un id, así que el guion no arranca mysql-pruebas.
printf '#!/usr/bin/env bash\n[ "$1" = ps ] && echo fake-id\nexit 0\n' >"$T/bin/docker"; chmod +x "$T/bin/docker"
# Cadena ficticia en un .env temporal (PLATAFORMA_MYSQL_ENV), no la real.
printf "PLATAFORMA_MYSQL_PRUEBAS='Server=x;Port=3306;Password=%s'\n" "$CLAVE" >"$T/cadena.env"
ok() { echo "pasa  $1"; }
falla() { echo "FALLA $1"; fallas=$((fallas+1)); }

# X1: con bash -x y la cadena cargada, la clave no aparece en stdout ni stderr, y la traza sí está activa.
env -u PLATAFORMA_MYSQL_PRUEBAS PATH="$T/bin:$PATH" HOME="$T/home" PLATAFORMA_TMP="$T/tmp" PLATAFORMA_MYSQL_ENV="$T/cadena.env" \
  bash -x "$G" true >"$T/sal1" 2>&1; r=$?
if [ "$r" != 0 ]; then falla "X1-sin-eco: código $r, esperado 0"; tail -5 "$T/sal1" | sed 's/^/        /'
elif grep -qF -- "$CLAVE" "$T/sal1"; then falla "X1-sin-eco (IT-921): la clave aparece en la salida con bash -x"; grep -F -- "$CLAVE" "$T/sal1" | sed 's/^/        /' | sed "s/$CLAVE/***/g"
elif ! grep -q '^+ ' "$T/sal1"; then falla "X1-sin-eco: la prueba no tiene traza (bash -x no activo); no es válida"
else ok "X1-sin-eco: clave ausente con bash -x"; fi

# X2: sin la variable ni archivo de cadena, sale con código 2 y dice qué falta.
env -u PLATAFORMA_MYSQL_PRUEBAS -u PLATAFORMA_MYSQL_ENV PATH="$T/bin:$PATH" HOME="$T/home" PLATAFORMA_TMP="$T/tmp" \
  bash "$G" true >"$T/sal2" 2>&1; r=$?
if [ "$r" = 2 ] && grep -qF 'Falta PLATAFORMA_MYSQL_PRUEBAS' "$T/sal2"; then ok "X2-sin-cadena: código 2"
else falla "X2-sin-cadena: esperado código 2 con «Falta PLATAFORMA_MYSQL_PRUEBAS», obtenido $r"; fi

echo "fallas: $fallas"
[ "$fallas" = 0 ]
