#!/usr/bin/env bash
# Prueba de rutas-sin-ajeno.py con un árbol de juguete (IT-1183; confirmadas a mano: IT-1222). Sin grep -P ni sed -i.
set -u
AQUI="$(cd "$(dirname "$0")" && pwd)"
HERRAMIENTA="$AQUI/../rutas-sin-ajeno.py"
PY="$(command -v python3 || command -v python)" || { echo "FALLA: no hay python3"; exit 1; }
T="$(mktemp -d "${TMPDIR:-/tmp}/rsa.XXXXXX")" || exit 1
trap 'rm -rf "$T"' EXIT
# Copia de la herramienta sin el TSV de confirmadas a su lado: los casos de IT-1183 corren sin confirmaciones (comportamiento de hoy).
mkdir -p "$T/herr"
cp "$HERRAMIENTA" "$T/herr/rutas-sin-ajeno.py" || exit 1
HERRAMIENTA="$T/herr/rutas-sin-ajeno.py"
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

cat > "$T/Pruebas/Integracion/Uno/AyudantePruebas.cs" <<'CS'
// Prueba que llama la ruta por un ayudante: la heurística no la ve.
static Task<RespuestaHttp> LeerAsync(string id) => Llamar(Base + id);
Assert.Equal(HttpStatusCode.NotFound, (await LeerAsync(deLaOtraEmpresa)).Estado);
CS

SALIDA="$("$PY" -I "$HERRAMIENTA" --raiz "$T" 2> "$T/err")"
[ -s "$T/err" ] && falla "sin archivo de confirmadas no debía avisar nada: $(cat "$T/err")"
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

# --- Confirmadas a mano (IT-1222) ---
fila() { printf '%s\t%s\t%s\t%s\t%s\t%s\n' "$1" "$2" "$3" "prueba 2026-12-28" "$4" "$5"; }
{
  echo "# MÉTODO RUTA, archivo:línea, variante, quién y cuándo, módulo, marca"
  fila "GET /cosas/{id:guid}" "Uno/AyudantePruebas.cs:3" "otra empresa" "Uno" "LeerAsync"
} > "$T/confirmadas.tsv"

# Confirmada: sale «confirmada: archivo:línea» y no cuenta en --solo-sin-prueba.
CONF="$("$PY" -I "$HERRAMIENTA" --raiz "$T" --confirmadas "$T/confirmadas.tsv" 2> "$T/err")"
printf '%s\n' "$CONF" | grep -q '^| GET /cosas/{id:guid} | Uno | Uno/Uno.Api/Rutas.cs:1 | confirmada: Uno/AyudantePruebas.cs:3 |$' || falla "la ruta confirmada no sale como confirmada"
[ -s "$T/err" ] && falla "la confirmación vigente no debía avisar: $(cat "$T/err")"
SOLO="$("$PY" -I "$HERRAMIENTA" --raiz "$T" --confirmadas "$T/confirmadas.tsv" --solo-sin-prueba 2>/dev/null | tail -n +3)"
[ "$SOLO" = "| DELETE /otras/{id:guid} | Dos | Dos/Dos.Api/Rutas.cs:1 | sin prueba |" ] || falla "con la confirmada, --solo-sin-prueba debía dejar solo DELETE /otras (dejó: $SOLO)"

# Por omisión se lee rutas-sin-ajeno-confirmadas.tsv junto al guion, si existe.
cp "$T/confirmadas.tsv" "$T/herr/rutas-sin-ajeno-confirmadas.tsv"
"$PY" -I "$HERRAMIENTA" --raiz "$T" 2>/dev/null | grep -q 'confirmada: Uno/AyudantePruebas.cs:3' || falla "sin --confirmadas debía leer el TSV junto al guion"
rm -f "$T/herr/rutas-sin-ajeno-confirmadas.tsv"

# Vencida: la línea ya no existe, o no nombra la ruta ni el ayudante. Aviso por stderr, vuelve a «sin prueba», sale con 0.
for vieja in "Uno/AyudantePruebas.cs:99|LeerAsync" "Uno/AyudantePruebas.cs:1|LeerAsync" "Uno/NoExiste.cs:3|LeerAsync" "Uno/AyudantePruebas.cs:3|"; do
  fila "GET /cosas/{id:guid}" "${vieja%%|*}" "otra empresa" "Uno" "${vieja#*|}" > "$T/vencida.tsv"
  VEN="$("$PY" -I "$HERRAMIENTA" --raiz "$T" --confirmadas "$T/vencida.tsv" --solo-sin-prueba 2> "$T/err")"; RC=$?
  [ "$RC" = "0" ] || falla "con una confirmación vencida debe salir con 0 (salió con $RC)"
  grep -q 'confirmación vencida' "$T/err" || falla "$vieja: faltó el aviso «confirmación vencida»"
  printf '%s\n' "$VEN" | grep -q '^| GET /cosas/{id:guid} | Uno | .* | sin prueba |$' || falla "$vieja: la ruta vencida debía volver a «sin prueba»"
done

# Fila mal formada (sin «archivo:línea», variante desconocida, método raro, sin quién): aviso por stderr, se ignora, sale con 0.
for mala in "GET /cosas/{id:guid}	Uno/AyudantePruebas.cs	otra empresa	prueba 2026-12-28	Uno	LeerAsync" \
            "GET /cosas/{id:guid}	Uno/AyudantePruebas.cs:3	otro planeta	prueba 2026-12-28	Uno	LeerAsync" \
            "TRAER /cosas/{id:guid}	Uno/AyudantePruebas.cs:3	otra empresa	prueba 2026-12-28	Uno	LeerAsync" \
            "GET /cosas/{id:guid}	Uno/AyudantePruebas.cs:3	otra empresa		Uno	LeerAsync"; do
  printf '%b\n' "$mala" > "$T/mala.tsv"
  MAL="$("$PY" -I "$HERRAMIENTA" --raiz "$T" --confirmadas "$T/mala.tsv" --solo-sin-prueba 2> "$T/err")"; RC=$?
  [ "$RC" = "0" ] || falla "con una fila mal formada debe salir con 0 (salió con $RC)"
  grep -q 'mal formada' "$T/err" || falla "fila mal formada sin aviso: $mala"
  printf '%s\n' "$MAL" | grep -q '^| GET /cosas/{id:guid} | Uno | .* | sin prueba |$' || falla "con la fila mal formada la ruta debía seguir en «sin prueba»: $mala"
done

# Archivo de confirmadas ausente: avisa y la tabla es la de hoy.
AUS="$("$PY" -I "$HERRAMIENTA" --raiz "$T" --confirmadas "$T/no-hay.tsv" 2> "$T/err")"; RC=$?
[ "$RC" = "0" ] || falla "sin el archivo de confirmadas debe salir con 0 (salió con $RC)"
[ "$AUS" = "$ESPERADA" ] || falla "sin el archivo de confirmadas la tabla debía ser la de hoy"
grep -q 'no existe el archivo de confirmadas' "$T/err" || falla "sin el archivo de confirmadas debía avisar"

# La misma ruta en dos módulos: sin la columna módulo no se confirma ninguna.
mkdir -p "$T/Modulos/Tres/Tres.Api"
echo 'grupo.MapGet("/cosas/{id:guid}", Leer);' > "$T/Modulos/Tres/Tres.Api/Rutas.cs"
fila "GET /cosas/{id:guid}" "Uno/AyudantePruebas.cs:3" "otra empresa" "" "LeerAsync" > "$T/ambigua.tsv"
AMB="$("$PY" -I "$HERRAMIENTA" --raiz "$T" --confirmadas "$T/ambigua.tsv" 2> "$T/err")"
printf '%s' "$AMB" | grep -q 'confirmada' && falla "una ruta de dos módulos sin columna módulo no debía confirmarse"
grep -q 'falta la columna módulo' "$T/err" || falla "la ruta de dos módulos debía avisar que falta el módulo"
CON="$("$PY" -I "$HERRAMIENTA" --raiz "$T" --confirmadas "$T/confirmadas.tsv" 2>/dev/null)"
printf '%s\n' "$CON" | grep -q '^| GET /cosas/{id:guid} | Tres | .* | sin prueba |$' || falla "la confirmación del módulo Uno no debía cubrir el de Tres"
rm -rf "$T/Modulos/Tres"

if [ "$FALLAS" -eq 0 ]; then echo "PASA: rutas-sin-ajeno (4 casos del árbol de juguete, las opciones y las confirmadas a mano)"; exit 0; fi
echo "FALLARON $FALLAS comprobaciones"; exit 1
