#!/usr/bin/env bash
# Prueba de rutas-sin-ajeno.py con un árbol de juguete (IT-1183). Sin grep -P ni sed -i.
set -u
AQUI="$(cd "$(dirname "$0")" && pwd)"
HERRAMIENTA="$AQUI/../rutas-sin-ajeno.py"
PY="$(command -v python3 || command -v python)" || { echo "FALLA: no hay python3"; exit 1; }
T="$(mktemp -d "${TMPDIR:-/tmp}/rsa.XXXXXX")" || exit 1
trap 'rm -rf "$T"' EXIT
FALLAS=0
falla() { echo "FALLA: $1"; FALLAS=$((FALLAS + 1)); }

mkdir -p "$T/Modulos/Uno/Uno.Api" "$T/Modulos/Dos/Dos.Api" "$T/Pruebas/Integracion/Uno"
cat > "$T/Modulos/Uno/Uno.Api/Rutas.cs" <<'CS'
grupo.MapGet("/cosas/{id:guid}", Leer);
grupo.MapPut("/cosas/{id:guid}/cerrar", Cerrar);
grupo.MapPost("/cosas/{id:guid}/plantilla", Plantilla);
grupo.MapGet("/cosas", Listar);
CS
cat > "$T/Modulos/Dos/Dos.Api/Rutas.cs" <<'CS'
grupo.MapDelete("/otras/{id:guid}", Borrar);
CS
cat > "$T/Pruebas/Integracion/Uno/UnoPruebas.cs" <<'CS'
// ajeno: otra empresa
var r = await Llamar("/api/v1/uno/cosas/" + ajeno + "/cerrar");
var p = await Llamar("/api/v1/uno/cosas/" + ajeno + "/plantilla"); // PlantillaDeAislamiento
CS

SALIDA="$("$PY" -I "$HERRAMIENTA" --raiz "$T")"
ESPERADA='| Ruta | Módulo | Archivo:línea | Pruebas que la cubren |
|---|---|---|---|
| GET /otras/{id:guid} | Dos | Dos/Dos.Api/Rutas.cs:1 | sin prueba |
| GET /cosas/{id:guid} | Uno | Uno/Uno.Api/Rutas.cs:1 | sin prueba |
| PUT /cosas/{id:guid}/cerrar | Uno | Uno/Uno.Api/Rutas.cs:2 | UnoPruebas.cs:2 |
| POST /cosas/{id:guid}/plantilla | Uno | Uno/Uno.Api/Rutas.cs:3 | UnoPruebas.cs:3 |'
ESPERADA="$(printf '%s' "$ESPERADA" | sed 's/^| GET \/otras/| DELETE \/otras/')"
# La ruta sin {guid} (/cosas) no se lista; los módulos salen en orden alfabético (Dos antes que Uno).
[ "$SALIDA" = "$ESPERADA" ] || { falla "la tabla no es la esperada"; echo "--- obtenida"; echo "$SALIDA"; echo "--- esperada"; echo "$ESPERADA"; }

SOLO="$("$PY" -I "$HERRAMIENTA" --raiz "$T" --solo-sin-prueba | tail -n +3)"
[ "$(printf '%s\n' "$SOLO" | wc -l | tr -d ' ')" = "2" ] || falla "--solo-sin-prueba debía dejar 2 filas"
printf '%s' "$SOLO" | grep -q 'cerrar' && falla "--solo-sin-prueba dejó una ruta cubierta"

UNO="$("$PY" -I "$HERRAMIENTA" --raiz "$T" --modulo Uno | tail -n +3)"
[ "$(printf '%s\n' "$UNO" | wc -l | tr -d ' ')" = "3" ] || falla "--modulo Uno debía dar 3 filas"

ANTES="$(find "$T" -type f | sort | cksum)"
"$PY" -I "$HERRAMIENTA" --raiz "$T" > /dev/null
[ "$ANTES" = "$(find "$T" -type f | sort | cksum)" ] || falla "la herramienta escribió en el árbol"
AVISO="$("$PY" -I "$HERRAMIENTA" --raiz "$T/no-existe" 2>&1 > /dev/null)"; RC=$?
[ "$RC" = "0" ] || falla "debe salir con 0 aun sin árbol (salió con $RC)"
case "$AVISO" in *"aviso: no existe"*) ;; *) falla "sin árbol debía avisar por la salida de errores" ;; esac

if [ "$FALLAS" -eq 0 ]; then echo "PASA: rutas-sin-ajeno (4 casos del árbol de juguete y las opciones)"; exit 0; fi
echo "FALLARON $FALLAS comprobaciones"; exit 1
