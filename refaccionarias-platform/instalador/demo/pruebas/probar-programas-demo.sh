#!/usr/bin/env bash
# IT-1411: empaquetar-demo.sh y regenerar-demo.sh comprueban los programas que usan ANTES de empezar (salida 2, el nombre del programa en el
# mensaje y nada en --salida). Sin root, sin Docker, sin red. Cada caso corre el guion con un PATH propio (enlaces a todo lo necesario
# salvo el programa que se prueba). Uso: probar-programas-demo.sh
set -uo pipefail
AQUI="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
DEMO="$(cd "$AQUI/.." && pwd)"
BASH_BIN="$(command -v bash)"
T="$(mktemp -d)"; trap 'rm -rf "$T"' EXIT
FALLAS=0
pasa() { echo "PASA   $*"; }
falla() { echo "FALLA  $*" >&2; FALLAS=$((FALLAS + 1)); }

# Programas que usan los dos guiones y lo que ellos invocan antes de la comprobación (más los que se prueban).
TODOS="env dirname basename mktemp rm mkdir cat tr find head wc sort xargs cut sed grep git tar gzip python3 sha256sum openssl zip unzip mv cp date uname readlink id ls true false dotnet docker"
camino() {  # carpeta-del-PATH programa-ausente...: enlaces a todo salvo lo ausente y lo que no exista en el equipo
  local d="$1"; shift; mkdir -p "$d"
  local p ausente x
  for p in $TODOS; do
    ausente=0; for x in "$@"; do [ "$x" = "$p" ] && ausente=1; done
    [ "$ausente" = 0 ] || continue
    if [ "$p" = dotnet ] || [ "$p" = docker ] || [ "$p" = zip ] || [ "$p" = unzip ]; then printf '#!/bin/sh\nexit 0\n' > "$d/$p"; chmod +x "$d/$p"; continue; fi   # no se usan: solo tienen que existir (zip y unzip pueden no estar instalados en el equipo)
    x="$(command -v "$p" 2> /dev/null || true)"; [ -n "$x" ] && [ -x "$x" ] && ln -sf "$x" "$d/$p"
  done
}

# Entradas mínimas: la comprobación de programas ocurre antes de abrirlas.
echo x > "$T/v.sql.gz"; echo '{}' > "$T/m.json"; mkdir "$T/prep"; : > "$T/plataforma-1.0-win-x64.zip"; : > "$T/plataforma-1.0-linux-x64.tar.gz"

empaquetar() {  # nombre-del-caso paquete programa-ausente...
  local caso="$1" paq="$2"; shift 2
  local sal="$T/sal-$caso"; rm -rf "$T/p-$caso"; camino "$T/p-$caso" "$@"
  local out rc
  out="$(PATH="$T/p-$caso" "$BASH_BIN" "$DEMO/empaquetar-demo.sh" --paquete "$paq" --volcado "$T/v.sql.gz" --manifiesto "$T/m.json" --preparador "$T/prep" --salida "$sal" 2>&1)"; rc=$?
  local vacia=1; [ ! -d "$sal" ] || [ -z "$(ls -A "$sal")" ] || vacia=0
  if [ "$rc" = 2 ] && grep -q "Falta el programa '$1'" <<< "$out" && [ "$vacia" = 1 ]; then pasa "empaquetar-demo.sh sin $1 ($(basename "$paq")): sale 2, nombra el programa y --salida queda sin archivos"
  else falla "empaquetar-demo.sh sin $1 ($(basename "$paq")): debía salir 2 con «Falta el programa '$1'» y --salida vacía (salió $rc; vacía=$vacia; ${out:0:120})"; fi
}
empaquetar unzip "$T/plataforma-1.0-win-x64.zip" unzip
empaquetar zip "$T/plataforma-1.0-win-x64.zip" zip
empaquetar sha256sum "$T/plataforma-1.0-linux-x64.tar.gz" sha256sum
empaquetar python3 "$T/plataforma-1.0-linux-x64.tar.gz" python3
empaquetar tar "$T/plataforma-1.0-linux-x64.tar.gz" tar
# Con el paquete de Linux, zip y unzip NO se piden: no debe quejarse de ellos (sigue y falla después por el paquete vacío, con otro mensaje).
OUT="$(PATH="$(camino "$T/p-lx" zip unzip; echo "$T/p-lx")" "$BASH_BIN" "$DEMO/empaquetar-demo.sh" --paquete "$T/plataforma-1.0-linux-x64.tar.gz" --volcado "$T/v.sql.gz" --manifiesto "$T/m.json" --preparador "$T/prep" --salida "$T/sal-lx" 2>&1)"
if grep -q "Falta el programa" <<< "$OUT"; then falla "empaquetar-demo.sh con paquete de Linux no debía pedir zip ni unzip (${OUT:0:120})"; else pasa "empaquetar-demo.sh con paquete de Linux no pide zip ni unzip"; fi

regenerar() {  # nombre-del-caso rids programa-ausente...
  local caso="$1" rids="$2"; shift 2
  rm -rf "$T/r-$caso"; camino "$T/r-$caso" "$@"
  local out rc
  out="$(PATH="$T/r-$caso" "$BASH_BIN" "$DEMO/regenerar-demo.sh" --semilla 1 --fin 2026-01-31 --version 0.0.0-t --salida "$T/rs-$caso" --rids "$rids" 2>&1)"; rc=$?
  echo "$rc|$out"
}
for prog in unzip zip openssl sha256sum tar; do
  R="$(regenerar "$prog" "linux-x64 win-x64" "$prog")"; rc="${R%%|*}"; out="${R#*|}"
  if [ "$rc" = 2 ] && grep -q "Falta el programa '$prog'" <<< "$out" && [ ! -e "$T/rs-$prog" ]; then pasa "regenerar-demo.sh sin $prog: sale 2 antes de compilar y nombra el programa"
  else falla "regenerar-demo.sh sin $prog debía salir 2 con «Falta el programa '$prog'» (salió $rc; ${out:0:120})"; fi
done
# Solo linux-x64: zip y unzip no se piden. Se prueba así: sin zip ni unzip en el PATH pero con todo lo demás, un «dotnet» de relleno que deja una
# marca y sale 1. Si el guion pidiera zip/unzip, saldría 2 con «Falta el programa» sin llegar a dotnet (no habría marca).
rm -rf "$T/r-lx"; camino "$T/r-lx" zip unzip
MARCA="$T/marca-dotnet"; rm -f "$MARCA"
printf '#!/bin/sh\necho llamado > "%s"\nexit 1\n' "$MARCA" > "$T/r-lx/dotnet"; chmod +x "$T/r-lx/dotnet"
OUT="$(PATH="$T/r-lx" "$BASH_BIN" "$DEMO/regenerar-demo.sh" --semilla 1 --fin 2026-01-31 --version 0.0.0-t --salida "$T/rs-lx" --rids linux-x64 2>&1)"; RC=$?
if [ -f "$MARCA" ] && [ "$RC" = 1 ] && ! grep -q "Falta el programa" <<< "$OUT"; then
  pasa "regenerar-demo.sh con --rids linux-x64 y sin zip ni unzip llega a dotnet (no los pide)"
else falla "regenerar-demo.sh con --rids linux-x64 sin zip/unzip debía llegar a dotnet (marca=$([ -f "$MARCA" ] && echo si || echo no); salió $RC; ${OUT:0:120})"; fi
# Control del caso anterior: con win-x64 y los mismos programas, sí los pide y NO llega a dotnet.
rm -f "$MARCA"
OUT="$(PATH="$T/r-lx" "$BASH_BIN" "$DEMO/regenerar-demo.sh" --semilla 1 --fin 2026-01-31 --version 0.0.0-t --salida "$T/rs-lx2" --rids "linux-x64 win-x64" 2>&1)"; RC=$?
if [ ! -f "$MARCA" ] && [ "$RC" = 2 ] && grep -q "Falta el programa 'zip'" <<< "$OUT"; then pasa "(control) con win-x64 y sin zip se detiene con «Falta el programa 'zip'» sin llegar a dotnet"
else falla "(control) con win-x64 sin zip debía detenerse en la comprobación (salió $RC; ${OUT:0:120})"; fi

if [ "$FALLAS" = 0 ]; then echo "Todas las pruebas de programas del demo pasaron."; exit 0; fi
echo "$FALLAS pruebas fallaron." >&2; exit 1
