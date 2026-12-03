#!/usr/bin/env bash
# Antes de revisar una iteración (DEC-180, CLAUDE.md regla de exclusividad). Solo lee el repositorio.
# Lista los archivos del diff de la rama contra origin/main y revisa cada uno:
#   FUERA     no está en la reserva de la ficha (docs/iteraciones/IT-nnn.md de la rama) -> no pasa
#   CONFLICTO lo reserva otra iteración abierta en docs/estado.md (de origin/main) -> no pasa
#   OK        cubierto por la ficha y sin conflicto
# La ficha propia de la iteración no se cuenta. Las reservas son rutas, carpetas, globos (*) o nombres de archivo.
# Uso: antes-de-revisar.sh IT-nnn rama
# Variables: NO_FETCH=1 omite git fetch (que solo actualiza referencias remotas).
# Sale con 0 si pasa y con 1 si no pasa.
set -u
it=${1:?Uso: antes-de-revisar.sh IT-nnn rama}; rama=${2:?Falta la rama}
raiz=$(git rev-parse --show-toplevel) || exit 1
[ "${NO_FETCH:-0}" = 1 ] || git -C "$raiz" fetch -q origin 2>/dev/null
ref=$rama; git -C "$raiz" rev-parse -q --verify "origin/$rama" >/dev/null && ref=origin/$rama
base=origin/main; git -C "$raiz" rev-parse -q --verify "$base" >/dev/null || base=main

# Cubre(token, archivo): ruta exacta, carpeta, prefijo con _ o ., glob con * o ?, o nombre de archivo sin carpeta.
# Las reservas son relativas a distintas carpetas del repositorio (raíz, refaccionarias-platform, src/backend...),
# así que el archivo se compara también con sus sufijos que empiezan en una carpeta.
cubre_ruta() {
  local t=${1%/} f=$2
  case $t in *[*?]*) [[ $f == $t ]]; return;; esac
  [[ $f == "$t" || $f == "$t"/* || $f == "$t"_* || $f == "$t".* ]] && return 0
  [[ $t != */* && ${f##*/} == "$t" ]]
}
cubre() {
  local r=$2
  while :; do
    cubre_ruta "$1" "$r" && return 0
    case $r in */*) r=${r#*/};; *) return 1;; esac
  done
}

ficha=$(git -C "$raiz" show "$ref:docs/iteraciones/$it.md" 2>/dev/null) || ficha=$(cat "$raiz/docs/iteraciones/$it.md" 2>/dev/null) || { echo "NO PASA: no hay ficha $it en $ref"; exit 1; }
mias=$(printf '%s\n' "$ficha" | awk '/^## Archivos reservados/{s=1;next} /^## /{s=0} s' | grep -o '`[^`]*`' | tr -d '`')
estado=$(git -C "$raiz" show "$base:docs/estado.md" 2>/dev/null) || { echo "NO PASA: no se pudo leer docs/estado.md de $base"; exit 1; }
# Filas de iteraciones abiertas: id y reservas (columna 6 de la tabla).
abiertas=$(printf '%s\n' "$estado" | awk -F'|' '/^## Iteraciones abiertas/{s=1;next} /^## /{s=0} s && /^\| IT-/{match($2,/IT-[0-9]+/); print substr($2,RSTART,RLENGTH) "\t" $6}')
diff=$(git -C "$raiz" diff --name-only "$base...$ref" 2>/dev/null) || { echo "NO PASA: no hay diff contra $base"; exit 1; }

malos=0; total=0
while IFS= read -r f; do
  [ -n "$f" ] || continue
  [ "$f" = "docs/iteraciones/$it.md" ] && continue
  total=$((total+1))
  otra=""
  while IFS=$'\t' read -r oid reservas; do
    [ "$oid" = "$it" ] && continue
    for t in $(printf '%s\n' "$reservas" | grep -o '`[^`]*`' | tr -d '`'); do
      cubre "$t" "$f" && { otra=$oid; break 2; }
    done
  done <<<"$abiertas"
  if [ -n "$otra" ]; then echo "CONFLICTO $f (reservado por $otra)"; malos=$((malos+1)); continue; fi
  ok=0
  while IFS= read -r t; do [ -n "$t" ] && cubre "$t" "$f" && { ok=1; break; }; done <<<"$mias"
  if [ "$ok" = 1 ]; then echo "OK $f"; else echo "FUERA $f (no está en la reserva de $it)"; malos=$((malos+1)); fi
done <<<"$diff"

if [ "$malos" -eq 0 ]; then echo "PASA: $total archivo(s) del diff de $rama cubiertos por la reserva de $it, sin conflicto"; exit 0; fi
echo "NO PASA: $malos de $total archivo(s) fuera de la reserva o en conflicto"
exit 1
