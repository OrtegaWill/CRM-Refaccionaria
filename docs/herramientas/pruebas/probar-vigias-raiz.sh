#!/usr/bin/env bash
# Prueba de IT-1186: los vigías calculan la raíz del clon (o usan PLATAFORMA_REPO) y sin ella lo dicen y salen con error. No usa red ni GitHub.
set -u
V=$(cd "$(dirname "$0")/../vigias" && pwd)
T=$(mktemp -d) || exit 1
trap 'rm -rf "$T"' EXIT
T=$(cd "$T" && pwd -P)
export GIT_CEILING_DIRECTORIES="$T"
unset PLATAFORMA_REPO
fallas=0
mal() { echo "FALLA: $*"; fallas=$((fallas+1)); }

# Sustitutos: sleep anota dónde quedó el vigía y lo termina; gh no hace nada.
mkdir -p "$T/bin" "$T/fuera"
printf '#!/bin/sh\npwd -P > "$MARCA"\nkill $PPID\n' > "$T/bin/sleep"
printf '#!/bin/sh\nexit 0\n' > "$T/bin/gh"
chmod +x "$T/bin/sleep" "$T/bin/gh"
export PATH="$T/bin:$PATH" MARCA="$T/marca"

# Clon de juguete con los guiones dentro y un ver-pr.sh que dice LISTO.
clon() {
  mkdir -p "$1/docs/herramientas/vigias" && git init -q "$1" && cp "$V"/*.sh "$1/docs/herramientas/vigias/"
  printf 'pwd -P > "$MARCA"\necho "LISTO PR"\n' > "$1/docs/herramientas/ver-pr.sh"
}
clon "$T/clon"
clon "$T/otro"

# corre <carpeta actual> <guion> [VAR=valor]: deja la salida en $sal, el código en $cod y la raíz usada en $raiz.
corre() {
  local d=$1 g=$2; shift 2
  rm -f "$MARCA"
  sal=$(cd "$d" && env "$@" bash "$g" 2>&1); cod=$?
  raiz=$(cat "$MARCA" 2>/dev/null)
}

for g in vigia-canal.sh vigia-opencode.sh vigilar-pr.plantilla.sh; do
  cp "$V/$g" "$T/fuera/$g"
  en="$T/clon/docs/herramientas/vigias/$g"
  corre "$T/fuera" "$T/fuera/$g"
  { [ "$cod" = 2 ] && grep -q PLATAFORMA_REPO <<<"$sal" && [ -z "$raiz" ]; } || mal "$g sin variable y fuera de un clon (código $cod): $sal"
  corre "$T/fuera" "$T/fuera/$g" PLATAFORMA_REPO="$T/fuera"
  { [ "$cod" = 2 ] && [ -z "$raiz" ]; } || mal "$g con PLATAFORMA_REPO que no es el clon (código $cod)"
  corre "$T/fuera" "$T/fuera/$g" PLATAFORMA_REPO="$T/clon"
  [ "$raiz" = "$T/clon" ] || mal "$g con PLATAFORMA_REPO: raíz «$raiz»; $sal"
  corre "$T/fuera" "$en"
  [ "$raiz" = "$T/clon" ] || mal "$g llamado desde fuera del clon: raíz «$raiz»; $sal"
  corre "$T/otro" "$en"
  [ "$raiz" = "$T/clon" ] || mal "$g llamado desde otro clon: raíz «$raiz»; $sal"
  corre "$T/clon/docs" "$T/fuera/$g"
  [ "$raiz" = "$T/clon" ] || mal "copia de $g fuera del clon, lanzada desde el clon: raíz «$raiz»; $sal"
  grep -qE '/(Users|home)/' "$V/$g" && mal "$g trae una ruta de usuario"
done

[ "$fallas" = 0 ] && echo "OK: vigías sin ruta de usuario" || { echo "$fallas fallas"; exit 1; }
