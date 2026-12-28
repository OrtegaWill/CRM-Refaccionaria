#!/usr/bin/env bash
# IT-1139: resume en un archivo corto por qué falló una corrida de la CI (40 líneas como máximo por trabajo).
# Uso: resumen-fallas-ci.sh <id-de-corrida> [salida]   (por omisión /tmp/fallas-<id>.txt). Solo lectura; bash 3.2.
# Sale 0 solo si pudo leer todo: 1 si gh falla, 3 si la corrida no ha terminado, 4 si un registro está vacío o ilegible o no hay trabajo que explique la falla.
set -u
id=${1:-}
case "$id" in ''|*[!0-9]*) echo "uso: $(basename "$0") <id-de-corrida> [salida]" >&2; exit 2 ;; esac
salida=${2:-/tmp/fallas-$id.txt}
export GH_REPO=${GH_REPO:-OrtegaWill/CRM-Refaccionaria}

work=$(mktemp -d "${TMPDIR:-/tmp}/fallas-XXXXXX") || exit 1
trap 'rm -rf "$work"' EXIT

if ! estado=$(gh run view "$id" --json status,conclusion --jq '.status + " " + (.conclusion // "")'); then
  echo "no pude leer la corrida $id con gh" >&2; exit 1
fi
read -r situacion final <<EOT
$estado
EOT
if [ "$situacion" != completed ]; then
  echo "corrida en curso ($situacion): todavía no hay resumen" > "$salida"
  echo "$salida: corrida en curso ($situacion)" >&2
  exit 3
fi

if ! gh run view "$id" --json jobs --jq '.jobs[]
  | select(.conclusion=="failure" or .conclusion=="timed_out" or .conclusion=="cancelled")
  | [.databaseId, .name, .conclusion, ([.steps[] | select(.conclusion=="failure" or .conclusion=="timed_out" or .conclusion=="cancelled") | .name] | join(", "))]
  | @tsv' > "$work/trabajos"; then
  echo "no pude leer la corrida $id con gh" >&2; exit 1
fi

cat > "$work/resumir.awk" <<'AWK'
# Tapa lo que siga a una clave sensible, aunque la CI ya lo haya enmascarado.
function tapar(s,    res, low, clave, resto, n, c, fin) {
  res = ""
  while (1) {
    low = tolower(s)
    if (!match(low, /password|passwd|pwd|contrasena|contraseña|token|secret|authorization/)) break
    clave = substr(low, RSTART, RLENGTH)
    n = RSTART + RLENGTH - 1
    res = res substr(s, 1, n); s = substr(s, n + 1)
    if (clave == "authorization") {
      if (match(s, /^["']?[ \t]*[:=]/)) return res substr(s, 1, RLENGTH) " ***"
      continue
    }
    # separador pegado a la clave (Password=, "token": ), opción (--token x) o frase (Contrasena de root: x)
    if (!match(s, /^[A-Za-z0-9_]*["']?[ \t]*[:=]+[ \t]*/) &&
        !(res ~ /--[A-Za-z_-]*$/ && match(s, /^[A-Za-z0-9_-]*[ \t]+/)) &&
        !(clave ~ /^contrase/ && match(s, /^[^:=]*[:=][ \t]*/) && RLENGTH <= 40)) continue
    res = res substr(s, 1, RLENGTH); s = substr(s, RLENGTH + 1)
    c = substr(s, 1, 1)
    if (c == "\"" || c == "'") {
      fin = index(substr(s, 2), c)
      res = res c "***"; s = fin ? substr(s, fin + 1) : ""
    } else if (match(s, /^[^ \t;,&"']+/)) {
      res = res "***"; s = substr(s, RLENGTH + 1)
    }
  }
  s = res s
  gsub(/gh[pousr]_[A-Za-z0-9]+/, "***", s)
  gsub(/:\/\/[^\/ :@]+:[^\/ @]+@/, "://***@", s)
  return s
}
function corto(s) { s = tapar(s); return length(s) > 200 ? substr(s, 1, 197) "..." : s }
function recortar(s) { sub(/^[ \t]+/, "", s); sub(/[ \t]+$/, "", s); return s }
function prueba(nombre) { if (!(nombre in visto)) { visto[nombre] = 1; orden[++np] = nombre } }
function otro(cat, clave, texto) {
  if (clave in claves) return
  claves[clave] = 1
  if (ncat[cat] < (cat == 2 ? 6 : 4)) linea[cat, ++ncat[cat]] = recortar(texto)
}
{
  sub(/\r$/, "")
  if (index($0, "\033[36;1m")) next          # eco del guion del paso, no es salida
  gsub(/\033\[[0-9;]*[A-Za-z]/, "")
  sub(/^\357\273\277/, "")
  sub(/^[0-9][0-9][0-9][0-9]-[0-9][0-9]-[0-9][0-9]T[0-9:.]+Z ?/, "")
  xunit = ($0 ~ /^\[xUnit\.net /)

  if (espera != "" && !xunit && $0 !~ /^[ \t]*$/) {
    if ($0 ~ /^ +Error Message:/) listo = 1
    else if (listo == 1) { msg[espera] = recortar($0); listo = 2; vistas = 0 }
    else if (listo == 2 && ++vistas <= 6 && $0 !~ /^ +Stack Trace:|^  (Failed|Passed) /) {
      if ($0 ~ /^ *(Expected|Actual) *:/) msg[espera] = msg[espera] " | " recortar($0)
    } else espera = ""
  }

  if ($0 ~ /^  Failed .+ \[[^][]*(ms|s|m|h)\]$/) {
    t = substr($0, 10); sub(/ \[[^][]*\]$/, "", t); prueba(t); espera = t; listo = 0; next
  }
  if (xunit && $0 ~ / \[FAIL\]$/) {
    t = $0; sub(/^\[[^]]*\] +/, "", t); sub(/ \[FAIL\]$/, "", t); prueba(t); next
  }
  if ($0 ~ /^ *FAIL  .*(\.spec\.| > )/) {    # vitest
    t = recortar($0); sub(/^FAIL +/, "", t); prueba(t); espera = t; listo = 1; next
  }

  k = $0; gsub(/[0-9]+/, "N", k)
  if ($0 ~ /FALLA /) otro(2, k, $0)
  else if ($0 ~ /##\[error\]/) otro(1, k, $0)
  else if ($0 ~ /error [A-Z]+[0-9]+:/) { match(k, /error [A-Z]+N:.*/); otro(3, substr(k, RSTART), $0) }
  else if (match($0, /DockerImageNotFoundException|No such image|Cannot connect to the Docker daemon|Error response from daemon|toomanyrequests/)) otro(4, "docker:" substr($0, RSTART, RLENGTH), $0)
  else if (match($0, /Connect Timeout|Command Timeout|exceeded the maximum execution time|[Tt]imed out|The operation was canceled/)) otro(5, "tiempo:" substr($0, RSTART, RLENGTH), $0)
  else if ($0 ~ /ERROR [0-9]+ \(/) otro(6, k, $0)
  else if (match($0, /[A-Za-z0-9_.]*(Exception|Error) ?:/)) { t = substr($0, RSTART, RLENGTH); sub(/ ?:$/, "", t); otro(7, "tipo:" t, $0) }
}
END {
  print corto("== " ENVIRON["TRABAJO"] " (" ENVIRON["CONCLUSION"] ")")
  print corto("Paso: " (ENVIRON["PASO"] == "" ? "(sin paso marcado)" : ENVIRON["PASO"]))
  no = 0
  for (c = 1; c <= 7; c++) for (i = 1; i <= ncat[c]; i++) if (no < 16) otros[++no] = linea[c, i]
  if (np) {
    caben = int((40 - 2 - no - 2) / 2)
    print "Pruebas fallidas: " np
    for (i = 1; i <= np && i <= caben; i++) {
      print corto("- " orden[i])
      if (orden[i] in msg) print corto("    " msg[orden[i]])
    }
    if (np > caben) print "  (" (np - caben) " más sin listar)"
  }
  for (i = 1; i <= no; i++) print corto(otros[i])
  if (!np && !no) print "(sin líneas reconocidas: ver el registro completo)"
  print np + 0 >> ENVIRON["CUENTA"]
}
AWK

: > "$salida" || exit 1
: > "$work/cuenta"
n=0
ilegibles=0
tab=$(printf '\t')
while IFS="$tab" read -r jid nombre conclusion paso; do
  [ -n "$jid" ] || continue
  n=$((n + 1))
  # El gh reciente se niega a entregar un registro con colores sin --allow-escape-sequences; el viejo no conoce la opción.
  ruta="repos/$GH_REPO/actions/jobs/$jid/logs"
  if ! gh api "$ruta" --allow-escape-sequences > "$work/registro" 2>/dev/null < /dev/null &&
     ! gh api "$ruta" > "$work/registro" 2>/dev/null < /dev/null; then
    : > "$work/registro"
  fi
  # Todo registro de GitHub trae marcas de tiempo: sin ninguna, está vacío, no bajó o no es un registro.
  if ! LC_ALL=C grep -aqE '^.{0,3}[0-9]{4}-[0-9]{2}-[0-9]{2}T[0-9]{2}:' "$work/registro"; then
    ilegibles=$((ilegibles + 1))
    printf '== %s (%s)\nPaso: %s\nregistro vacío o ilegible\n' "$nombre" "$conclusion" "${paso:-(sin paso marcado)}" | cut -c1-200 >> "$salida"
    continue
  fi
  TRABAJO=$nombre CONCLUSION=$conclusion PASO=$paso CUENTA="$work/cuenta" LC_ALL=C \
    awk -f "$work/resumir.awk" "$work/registro" >> "$salida" || exit 1
done < "$work/trabajos"

if [ "$n" -eq 0 ]; then
  case "$final" in
    success|skipped|neutral) echo "sin trabajos fallidos" > "$salida"; echo "$salida: sin trabajos fallidos" ;;
    *) echo "la corrida terminó en $final sin trabajos fallidos que leer" > "$salida"
       echo "$salida: la corrida terminó en $final sin trabajos fallidos que leer" >&2; exit 4 ;;
  esac
else
  echo "$salida: trabajos fallidos: $n, pruebas fallidas: $(awk '{s+=$1} END{print s+0}' "$work/cuenta")"
  if [ "$ilegibles" -gt 0 ]; then
    echo "$salida: registro vacío o ilegible en $ilegibles trabajo(s)" >&2
    exit 4
  fi
fi
