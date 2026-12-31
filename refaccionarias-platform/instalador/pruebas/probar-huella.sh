#!/usr/bin/env bash
# IT-1410: pruebas de comun/huella.sh (la huella decide si el instalador acepta un paquete). Sin root, sin red, menos de 30 s.
# Comprueba: literal propio, exclusiones, --escribir, orden por bytes con locale de usuario, sensibilidad a cambios, carpeta inexistente,
# paridad con las otras cuentas de huella (linux/lib/comun.sh, demo/lib/demo-comun.sh y, si hay pwsh, windows/lib/comun.ps1) y la carpeta vacía
# (solo se registra: no se corrige en el congelamiento). Uso: probar-huella.sh
set -uo pipefail

AQUI="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
I="$(cd "$AQUI/.." && pwd)"
HUELLA_SH="$I/comun/huella.sh"
T="$(mktemp -d)"; trap 'rm -rf "$T"' EXIT
FALLAS=0
pasa() { echo "PASA   $*"; }
falla() { echo "FALLA  $*" >&2; FALLAS=$((FALLAS + 1)); }
salta() { echo "SALTA  $*"; }
igual() {  # descripcion esperado real
  if [ "$2" = "$3" ]; then pasa "$1"; else falla "$1 (esperado $2, salió $3)"; fi
}

# Literal obtenido UNA vez con python3 -I y hashlib siguiendo la regla de la cabecera de huella.sh (no con huella.sh):
# SHA-256 de las líneas "suma  ./ruta\n" ordenadas por los bytes de la ruta.
LITERAL=4819ea69bca0df3c67ae1a5c2e6dda52ff0af7b6448d2ff041614d16585dcfdd

armar() {  # carpeta: los cinco archivos fijos
  mkdir -p "$1/sub"
  printf 'uno\n' > "$1/a"; printf 'dos\n' > "$1/B"; printf 'tres\n' > "$1/sub/c.txt"
  printf 'cuatro\n' > "$1/con espacio.txt"; printf 'cinco\n' > "$1/ñ.md"
}
huella() { bash "$HUELLA_SH" "$1"; }

armar "$T/base"
H0="$(huella "$T/base")"

# 1. literal propio
igual "1 la carpeta fija da la huella literal escrita en la prueba" "$LITERAL" "$H0"

# 2. exclusiones en la raíz y en subcarpetas
cp -R "$T/base" "$T/excl"
echo ruido > "$T/excl/HUELLA"; echo ruido > "$T/excl/MANIFIESTO.sha256"; echo ruido > "$T/excl/sub/HUELLA"; echo ruido > "$T/excl/sub/MANIFIESTO.sha256"
igual "2 HUELLA y MANIFIESTO.sha256 (raíz y subcarpetas) no cambian la huella" "$H0" "$(huella "$T/excl")"

# 3. --escribir
cp -R "$T/base" "$T/esc"
S1="$(bash "$HUELLA_SH" "$T/esc" --escribir)"
M1="$(cat "$T/esc/MANIFIESTO.sha256")"
if [ "$S1" = "$H0" ] && [ "$(cat "$T/esc/HUELLA")" = "$H0" ] && [ "$(wc -l < "$T/esc/HUELLA" | tr -d ' ')" = 1 ] && grep -Eq '^[0-9a-f]{64}$' "$T/esc/HUELLA"; then
  pasa "3a --escribir crea HUELLA (una línea de 64 hex, la que imprime)"; else falla "3a --escribir no dejó una HUELLA correcta"; fi
if [ "$(grep -Ecv '^[0-9a-f]{64}  \./' "$T/esc/MANIFIESTO.sha256")" = 0 ] && [ "$(wc -l < "$T/esc/MANIFIESTO.sha256" | tr -d ' ')" = 5 ]; then
  pasa "3b MANIFIESTO.sha256 tiene 5 líneas «suma  ./ruta» con dos espacios"; else falla "3b MANIFIESTO.sha256 mal formado"; fi
RUTAS="$(sed 's/^[0-9a-f]\{64\}  //' "$T/esc/MANIFIESTO.sha256")"
if [ "$RUTAS" = "$(printf '%s\n' "$RUTAS" | LC_ALL=C sort)" ]; then pasa "3c el manifiesto va en orden por bytes ($(echo "$RUTAS" | head -2 | tr '\n' ' ')…)"; else falla "3c el manifiesto no va en orden por bytes"; fi
S2="$(bash "$HUELLA_SH" "$T/esc" --escribir)"
if [ "$S2" = "$S1" ] && [ "$(cat "$T/esc/MANIFIESTO.sha256")" = "$M1" ]; then pasa "3d correr dos veces da lo mismo"; else falla "3d dos corridas dieron distinto"; fi

# 4. orden por bytes con el locale del llamador
UTF=""
for l in en_US.UTF-8 es_MX.UTF-8 es_ES.UTF-8 C.UTF-8; do
  if grep -qixE "${l//UTF-8/utf-?8}" <<< "$(locale -a 2> /dev/null)"; then UTF="$UTF $l"; fi
done
if [ -z "$UTF" ]; then salta "4 sin locale UTF-8 instalado: no se puede comprobar el orden por bytes bajo un locale de usuario"
else
  for l in $UTF; do
    igual "4 con LANG=LC_ALL=$l la huella es la de LC_ALL=C" "$H0" "$(LANG="$l" LC_ALL="$l" bash "$HUELLA_SH" "$T/base")"
  done
  # Que el locale distinga: con ese locale, un sort sin LC_ALL=C ordena distinto (si no, la prueba no probaría nada).
  read -r l1 _ <<< "$UTF"
  if [ "$(printf 'a\nB\n' | LC_ALL="$l1" sort | head -1)" = a ]; then pasa "4 (control) con $l1 un sort sin LC_ALL=C pone «a» antes que «B»: el caso distingue"
  else salta "4 (control) con $l1 el sort ya ordena por bytes: el caso no distingue en este equipo"; fi
fi

# 5. sensibilidad: un byte, un nombre, una carpeta
cp -R "$T/base" "$T/byte"; printf 'unO\n' > "$T/byte/a"
[ "$(huella "$T/byte")" != "$H0" ] && pasa "5a cambiar un byte cambia la huella" || falla "5a cambiar un byte no cambió la huella"
cp -R "$T/base" "$T/nombre"; mv "$T/nombre/a" "$T/nombre/aa"
[ "$(huella "$T/nombre")" != "$H0" ] && pasa "5b renombrar un archivo cambia la huella" || falla "5b renombrar no cambió la huella"
cp -R "$T/base" "$T/mueve"; mv "$T/mueve/a" "$T/mueve/sub/a"
[ "$(huella "$T/mueve")" != "$H0" ] && pasa "5c mover un archivo de carpeta cambia la huella" || falla "5c mover no cambió la huella"

# 6. carpeta inexistente
bash "$HUELLA_SH" "$T/noexiste" > /dev/null 2>&1; RC=$?
if [ "$RC" != 0 ] && [ ! -e "$T/noexiste" ]; then pasa "6 carpeta inexistente: sale $RC y no crea nada"; else falla "6 carpeta inexistente debía salir distinto de 0 sin crear nada (salió $RC)"; fi
bash "$HUELLA_SH" > /dev/null 2>&1; RC=$?
[ "$RC" != 0 ] && pasa "6b sin argumento sale $RC" || falla "6b sin argumento debía fallar"

# 7. paridad con las otras cuentas
H_LINUX="$( ( source "$I/linux/lib/comun.sh" > /dev/null 2>&1; calcular_huella "$T/base" ) 2> /dev/null )"
if [ -z "$H_LINUX" ]; then falla "7a no se pudo cargar calcular_huella de linux/lib/comun.sh (¿exige root o tiene efectos?)"
else igual "7a calcular_huella (linux/lib/comun.sh) da la misma huella" "$H0" "$H_LINUX"; fi
H_DEMO="$( ( source "$I/demo/lib/demo-comun.sh" > /dev/null 2>&1; demo_huella_migraciones "$T/base" ) 2> /dev/null )"
if [ -z "$H_DEMO" ]; then falla "7b no se pudo cargar demo_huella_migraciones de demo/lib/demo-comun.sh"
else igual "7b demo_huella_migraciones (demo/lib/demo-comun.sh) da la misma huella" "$H0" "$H_DEMO"; fi
if command -v pwsh > /dev/null 2>&1; then
  H_PS="$(pwsh -NoProfile -Command ". '$I/windows/lib/comun.ps1'; Huella-Carpeta '$T/base'" 2> /dev/null | tail -1)"
  igual "7c Huella-Carpeta (windows/lib/comun.ps1, pwsh) da la misma huella" "$H0" "$H_PS"
else salta "7c pwsh no está instalado: no se compara con Huella-Carpeta (windows/lib/comun.ps1)"; fi

# 8. carpeta vacía: solo registrar
mkdir "$T/vacia"
V_SH="$(huella "$T/vacia" 2>&1)"
V_LX="$( ( source "$I/linux/lib/comun.sh" > /dev/null 2>&1; calcular_huella "$T/vacia" ) 2>&1 )"
V_DM="$( ( source "$I/demo/lib/demo-comun.sh" > /dev/null 2>&1; demo_huella_migraciones "$T/vacia" ) 2>&1 )"
V_NL="$(printf '\n' | sha256sum | cut -d' ' -f1)"
V_VACIO="$(printf '' | sha256sum | cut -d' ' -f1)"
echo "INFO   8 carpeta vacía: huella.sh=$V_SH · calcular_huella=$V_LX · demo_huella_migraciones=$V_DM · suma de «\\n»=$V_NL · suma de nada=$V_VACIO"
if [ "$V_SH" = "$V_LX" ]; then pasa "8 carpeta vacía: huella.sh y calcular_huella dan lo mismo en este equipo"
else echo "CONOCIDO 8 carpeta vacía: huella.sh y calcular_huella difieren en este equipo (se registra; no se corrige en el congelamiento)"; fi

if [ "$FALLAS" = 0 ]; then echo "Todas las pruebas de huella.sh pasaron."; exit 0; fi
echo "$FALLAS pruebas de huella.sh fallaron." >&2; exit 1
