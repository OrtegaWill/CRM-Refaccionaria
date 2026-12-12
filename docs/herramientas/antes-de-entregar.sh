#!/usr/bin/env bash
# Antes de entregar una iteración (IT-422, P1 de DEC-247). Se corre en el worktree del programador.
# Falla (código 1) si: el árbol no está limpio; el diff contra origin/main sale de los archivos reservados de la ficha;
# dotnet format --verify-no-changes falla (solo si el diff toca .cs); hay archivos sueltos sospechosos.
# Además imprime los grupos de CI del diff y los de CONSUMIDORES que deben correrse completos (encargo-base regla 7).
# No compila ni corre pruebas: la compilación Release -warnaserror debe constar en el reporte (L16).
# Uso: antes-de-entregar.sh <IT-nnn> [--seco]     --seco: no ejecuta format ni nada pesado (para probar el guion).
# Variables: BASE (origen del diff, origin/main por omisión), SLN (solución para format).
set -u
. "$(dirname "$0")/entorno.sh"
it=${1:-}; seco=0; [ "${2:-}" = "--seco" ] && seco=1
[ -z "$it" ] && { echo "Uso: antes-de-entregar.sh <IT-nnn> [--seco]"; exit 2; }
raiz=$(git rev-parse --show-toplevel) || exit 2
cd "$raiz" || exit 2
base=${BASE:-origin/main}; ficha=docs/iteraciones/$it.md
fallas=0; falla() { echo "FALLA: $*"; fallas=$((fallas+1)); }; aviso() { echo "AVISO: $*"; }

# 1. Árbol limpio (incluye archivos sin seguimiento).
sucio=$(git status --porcelain)
[ -n "$sucio" ] && { falla "git status no está limpio:"; echo "$sucio" | sed 's/^/    /'; }

# 2. Diff dentro de la reserva de la ficha.
cambiados=(); while IFS= read -r l; do cambiados+=("$l"); done < <(git diff --name-only "$base"...HEAD 2>/dev/null)
[ "${#cambiados[@]}" -eq 0 ] && aviso "el diff contra $base está vacío (¿falta el commit o el origen?)"
if [ ! -f "$ficha" ]; then
  aviso "no existe $ficha: no se puede comprobar la reserva"
else
  fuera=$(printf '%s\n' ${cambiados[@]+"${cambiados[@]}"} | python3 -I -c '
import fnmatch, re, sys
ficha, it = sys.argv[1], sys.argv[2]
texto = open(ficha, encoding="utf-8").read()
m = re.search(r"^##\s+Archivos reservados.*?$(.*?)(?=^##\s|\Z)", texto, re.S | re.M)
if not m:
    print("#SIN_SECCION"); sys.exit(0)
def expandir(t):
    b = re.search(r"\{([^{}]*)\}", t)
    if not b: return [t]
    return [x for o in b.group(1).split(",") for x in expandir(t[:b.start()] + o + t[b.end():])]
pats = []
for tok in re.findall(r"`([^`]+)`", m.group(1)):
    if "…" in tok or ("/" not in tok and "." not in tok): continue
    for p in expandir(tok.strip()):
        pats.append(p.rstrip("/"))
if not pats:
    print("#SIN_PATRONES"); sys.exit(0)
def ok(f):
    if f == "docs/iteraciones/%s.md" % it: return True
    for p in pats:
        for q in (p, "refaccionarias-platform/" + p, "refaccionarias-platform/src/backend/" + p):
            if fnmatch.fnmatch(f, q) or f.startswith(q + "/") or f == q: return True
        if fnmatch.fnmatch(f, "*/" + p) or ("/" + p + "/") in ("/" + f): return True
    return False
for f in sys.stdin.read().split("\n"):
    if f and not ok(f): print(f)
' "$ficha" "$it")
  case "$fuera" in
    "#SIN_SECCION") aviso "la ficha no tiene sección «Archivos reservados»: no se pudo interpretar la reserva" ;;
    "#SIN_PATRONES") aviso "la sección de reserva de la ficha no trae rutas entre comillas invertidas: no se pudo interpretar" ;;
    "") echo "ok: ${#cambiados[@]} archivo(s) del diff dentro de la reserva" ;;
    *) falla "archivos fuera de la reserva de $it (detente y avisa al coordinador):"; echo "$fuera" | sed 's/^/    /' ;;
  esac
fi

# 3. Archivos sueltos sospechosos (en el diff y sin seguimiento): vacíos, nice, *.orig, *.log, binarios.
revisar=(); while IFS= read -r l; do revisar+=("$l"); done < <( { printf '%s\n' ${cambiados[@]+"${cambiados[@]}"}; git ls-files --others --exclude-standard; } | sort -u | grep -v '^$')
for f in ${revisar[@]+"${revisar[@]}"}; do
  [ -f "$f" ] || continue
  b=$(basename "$f")
  case "$b" in nice|*.orig|*.rej|*.log|*.swp|*~|nohup.out) falla "archivo suelto sospechoso: $f"; continue ;; esac
  [ ! -s "$f" ] && { case "$b" in .gitkeep|__init__.py) ;; *) falla "archivo vacío: $f" ;; esac; continue; }
  if ! git diff --no-index --numstat /dev/null "$f" 2>/dev/null | grep -qv '^-'; then
    case "$f" in *.png|*.jpg|*.ico|*.woff*|*.svg|*/instalador/catalogos/catalogos-sat.zip) ;; *) falla "archivo binario: $f" ;; esac
  fi
done

# 4. Formato, solo si el diff toca .cs.
if printf '%s\n' ${cambiados[@]+"${cambiados[@]}"} | grep -q '\.cs$'; then
  if [ "$seco" -eq 1 ]; then echo "seco: se omite dotnet format (el diff toca .cs)"
  else
    sln=${SLN:-refaccionarias-platform/src/backend/Plataforma.sln}
    if (cd "$(dirname "$sln")" && dotnet format "$(basename "$sln")" --verify-no-changes --no-restore >"$tmp/format-$it.log" 2>&1); then
      echo "ok: dotnet format sin cambios"; rm -f "$tmp/format-$it.log"
    else falla "dotnet format --verify-no-changes falla (¿compilaste antes? salida en $tmp/format-$it.log)"; fi
  fi
else echo "ok: el diff no toca .cs, no se corre dotnet format"; fi

# 5. Grupos de CI del diff y de consumidores (grupos-ci.py).
G=docs/herramientas/grupos-ci.py
if [ -f "$G" ] && [ "${#cambiados[@]}" -gt 0 ]; then
  nombres() { python3 -I -c 'import json,sys; print(", ".join(x["grupo"] for x in json.load(sys.stdin)) or "ninguno")'; }
  con=$(printf '%s\n' ${cambiados[@]+"${cambiados[@]}"} | python3 "$G" --archivos - 2>/dev/null | nombres)
  sin=$(printf '%s\n' ${cambiados[@]+"${cambiados[@]}"} | python3 "$G" --sin-consumidores --archivos - 2>/dev/null | nombres)
  echo "Grupos de CI del diff (correr COMPLETOS antes de entregar o dejar a la CI y decirlo): $con"
  if [ "$con" != "$sin" ]; then
    extra=$(python3 -I -c 'import sys; a=set(sys.argv[1].split(", ")); print(", ".join(x for x in sys.argv[2].split(", ") if x not in a))' "$sin" "$con")
    echo "  de ellos, CONSUMIDORES (comparten tabla o contrato; lección PR 259): $extra"
  fi
else echo "(sin grupos: diff vacío o grupos-ci.py ausente)"; fi
echo "Recordatorio: debe constar la compilación Release -warnaserror y el reporte con «Limpieza: sin procesos ni contenedores propios»."

if [ "$fallas" -eq 0 ]; then echo "PASA: antes-de-entregar $it"; exit 0; fi
echo "NO PASA: $fallas falla(s)"; exit 1
