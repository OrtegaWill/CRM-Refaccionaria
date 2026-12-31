#!/usr/bin/env bash
# IT-1195 (SPEC-INS-001 §6, hueco H5 del acta IT-1181, fila 6.04): análisis de secretos sobre los paquetes de sucursal DESEMPACADOS,
# no solo sobre el código. Uso: probar-secretos-paquete.sh <carpeta con los paquetes>.
# Aserciones: (1) los dos paquetes (Windows .zip y Linux .tar.gz, exactamente uno de cada uno) se desempacan y traen lib/;
# (2) gitleaks sale 0 sobre cada uno; (3) dos CANARIOS en cada corrida, generados al correr (nunca literales en el repositorio) y sembrados
# en lib/ de una copia desempacada: una llave privada y una cadena de conexión con «Contrasena=» (regla propia). Cada uno debe hacer fallar
# a gitleaks, y su salida debe nombrar el archivo y no traer el valor; si no, rojo.
# Si gitleaks marca algo del paquete real NO se excluye: se detiene y se avisa al coordinador.
set -euo pipefail

# Misma imagen, fijada por el mismo digest que secretos.yml e instalador-central.yml.
GITLEAKS_IMAGEN="zricethezav/gitleaks@sha256:0e99e8821643ea5b235718642b93bb32486af9c8162c8b8731f7cbdc951a7f46"

[ "$#" -eq 1 ] && [ -d "$1" ] || { echo "Uso: $0 <carpeta con los paquetes>" >&2; exit 2; }
PAQ="$(cd "$1" && pwd)"
T="$(mktemp -d)"
trap 'rm -rf "$T"' EXIT
fallos=0
falla() { echo "FALLA  $*" >&2; fallos=$((fallos + 1)); }
pasa() { echo "PASA   $*"; }

# Reglas de gitleaks: las de fábrica más una propia, porque las de fábrica no detectan «Contrasena=…» en una cadena de conexión.
# Un literal de cadena de conexión o de configuración (modo multilínea): el nombre va al inicio de una línea o tras «;» (no tras «-»: `--password=` de una opción no es una cadena)
# y el valor, de al menos 4 caracteres, es texto plano: sin paréntesis, comillas, llaves, ni marcadores o referencias a variables
# (`$X`, `%X%`, `<X>`, `[X]`, `*`). Así no marca el JS minificado de la interfaz (`acceso=Qo(...)`) ni los guiones que arman la cadena
# con variables. Limitación dicha: una contraseña real con `$`, `%` o `*` dentro de un literal no se vería con esta regla (sí con las de fábrica si aplican).
cat > "$T/gitleaks.toml" << 'REGLAS'
[extend]
useDefault = true

[[rules]]
id = "cadena-de-conexion-contrasena"
description = "Contraseña en una cadena de conexión (Contrasena=, Password= o Pwd=)"
regex = '''(?im)(?:^|;)\s*(?:contrasena|password|pwd)\s*=\s*[^;\s()`{}'"$%<>\[\]*]{4,}'''
tags = ["connection-string", "password"]
REGLAS

# gitleaks CARPETA: sale con el código de gitleaks (0 limpio, 1 hallazgo, otro = no corrió). --verbose imprime el NOMBRE del archivo
# y --redact oculta el valor: quien lee el registro de la CI sabe dónde está sin ver el secreto.
gitleaks() {
  docker run --rm -v "$1:/paquete:ro" -v "$T/gitleaks.toml:/reglas.toml:ro" "$GITLEAKS_IMAGEN" detect --no-git --source /paquete --config /reglas.toml --no-banner --verbose --redact
}

# IT-886: sin paquete no es verde. Exactamente uno de cada sistema.
mapfile -t linux < <(find "$PAQ" -maxdepth 1 -type f -name 'plataforma-*-linux-x64.tar.gz' | sort)
mapfile -t windows < <(find "$PAQ" -maxdepth 1 -type f -name 'plataforma-*-win-x64.zip' | sort)
[ "${#linux[@]}" -eq 1 ] && [ "${#windows[@]}" -eq 1 ] \
  || { echo "FALLA  se esperaba exactamente un paquete de Linux y uno de Windows en $PAQ (hay ${#linux[@]} y ${#windows[@]})" >&2; exit 1; }

(cd "$PAQ" && sha256sum -c ./*.sha256 > /dev/null) || { echo "FALLA  la suma .sha256 de los paquetes no coincide" >&2; exit 1; }

mkdir "$T/linux" "$T/windows"
tar -xzf "${linux[0]}" -C "$T/linux"
unzip -q "${windows[0]}" -d "$T/windows"

# 1. Los dos se desempacan y contienen lib/.
for so in linux windows; do
  [ -d "$(find "$T/$so" -mindepth 2 -maxdepth 2 -type d -name lib -print -quit)" ] \
    || falla "1: el paquete de $so desempacado no trae lib/"
done
[ "$fallos" -eq 0 ] && pasa "1 los dos paquetes se desempacan y traen lib/"

# 2. gitleaks limpio sobre cada paquete sin sembrar.
for so in linux windows; do
  rc=0; gitleaks "$T/$so" > "$T/gl-$so.txt" 2>&1 || rc=$?
  if [ "$rc" -eq 0 ]; then pasa "2 gitleaks sale 0 sobre el paquete de $so"
  else cat "$T/gl-$so.txt" >&2; falla "2: gitleaks salió $rc sobre el paquete de $so (no se excluye nada: avisar al coordinador)"; fi
done

# 3. Canarios: copias con secretos falsos generados ahora (nada literal en el repositorio) sembrados en lib/. gitleaks debe salir 1, la salida debe
# NOMBRAR el archivo y NO traer el valor (--redact): un registro de CI que dice «leaks found» sin decir dónde no sirve para arreglarlo.
# Canario A: una llave privada RSA. Canario B: una cadena de conexión con «Contrasena=» (la regla propia). Canario C: «Password=» en su propia línea de un archivo de configuración.
canario() { # canario SISTEMA NOMBRE_DEL_CANARIO ARCHIVO_CON_EL_SECRETO VALOR_QUE_NO_DEBE_SALIR
  local so="$1" nombre="$2" archivo="$3" valor="$4" rc=0
  [ -s "$archivo" ] || { falla "3: el canario $nombre no se generó"; return; }
  gitleaks "$T/canario-$so" > "$T/gl-canario-$so-$nombre.txt" 2>&1 || rc=$?
  if [ "$rc" -ne 1 ]; then
    falla "3: gitleaks salió $rc sobre el canario $nombre de $so (debía salir 1): el análisis no detecta ese secreto sembrado"
  elif ! grep -q "$(basename "$archivo")" "$T/gl-canario-$so-$nombre.txt"; then
    falla "3: la salida de gitleaks no nombra el archivo del canario $nombre de $so (se pierde el dónde)"
  elif grep -qF -- "$valor" "$T/gl-canario-$so-$nombre.txt"; then
    falla "3: la salida de gitleaks muestra el valor del canario $nombre de $so (debe ir redactado)"
  else
    pasa "3 el canario $nombre sembrado en lib/ del paquete de $so hace fallar a gitleaks, se nombra el archivo y el valor no sale"
  fi
}
for so in linux windows; do
  lib="$(find "$T/$so" -mindepth 2 -maxdepth 2 -type d -name lib -print -quit)"
  [ -n "$lib" ] || { falla "3: no hay lib/ donde sembrar los canarios ($so)"; continue; }
  # Llave privada: el valor que no debe salir es una línea del cuerpo en base64.
  cp -a "$T/$so" "$T/canario-$so"
  clib="$(find "$T/canario-$so" -mindepth 2 -maxdepth 2 -type d -name lib -print -quit)"
  openssl genrsa 2048 2> /dev/null > "$clib/canario-llave.pem"
  canario "$so" "llave" "$clib/canario-llave.pem" "$(sed -n 3p "$clib/canario-llave.pem")"
  # Cadena de conexión: contraseña aleatoria generada ahora.
  rm -rf "$T/canario-$so"; cp -a "$T/$so" "$T/canario-$so"
  clib="$(find "$T/canario-$so" -mindepth 2 -maxdepth 2 -type d -name lib -print -quit)"
  clave="$(openssl rand -hex 12)"
  printf 'Server=localhost;Database=plataforma;User Id=app;Contrasena=%s;\n' "$clave" > "$clib/canario-cadena.txt"
  canario "$so" "cadena de conexión" "$clib/canario-cadena.txt" "$clave"
  # Contraseña en su propia línea de un archivo de configuración (no tras «;»): la regla debe verla también (modo multilínea).
  rm -rf "$T/canario-$so"; cp -a "$T/$so" "$T/canario-$so"
  clib="$(find "$T/canario-$so" -mindepth 2 -maxdepth 2 -type d -name lib -print -quit)"
  clave="$(openssl rand -hex 12)"
  printf 'Host=localhost\nPassword=%s\nPuerto=3306\n' "$clave" > "$clib/canario-linea.ini"
  canario "$so" "contraseña en línea propia" "$clib/canario-linea.ini" "$clave"
done

[ "$fallos" -eq 0 ] || { echo "Fallaron $fallos aserciones de IT-1195." >&2; exit 1; }
echo "Todas las pruebas de IT-1195 (secretos en el paquete desempacado) pasaron."
