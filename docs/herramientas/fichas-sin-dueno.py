#!/usr/bin/env python3
"""Lista las fichas de docs/iteraciones con su frente, rama y PR (IT-1185, DEC-260). Solo lectura.

Uso: python3 -I docs/herramientas/fichas-sin-dueno.py [--desde N] [--sin-gh] [--entrada DIR]

Lee de origin/main, de las ramas remotas y de origin/canal-<frente>:para-<frente>.md (no hace git fetch: corralo antes).
--entrada lee todo de archivos, para la prueba: DIR/fichas/IT-*.md, DIR/ramas.txt (salida de git branch -r),
DIR/canales/<frente>.md y DIR/prs.json (salida de gh; si falta, los PR salen con ?).
"""
import argparse
import json
import os
import re
import subprocess
import sys

TOPE_PR = 300
NOMBRE_FICHA = re.compile(r"^IT-(\d+)([a-z]?)\.md$")
# iter/IT-nnn-..., docs/IT-nnn-..., docs/ficha-it-nnn...; un rango como docs/IT-1062-1063-... cuenta para los dos.
RAMA = re.compile(r"(?:^|/)(?:iter/it|docs/it|docs/ficha-it)-(\d+[a-z]?(?:-\d{3,}[a-z]?)*)(?![0-9a-z])", re.I)


def aviso(texto):
    print("AVISO: " + texto, file=sys.stderr)


def correr(args, raiz, entrada=None):
    r = subprocess.run(args, cwd=raiz, input=entrada, capture_output=True, check=True, timeout=120)
    return r.stdout


def numeros_de_rama(rama):
    m = RAMA.search(rama.strip())
    return [n.lower() for n in m.group(1).split("-")] if m else []


def leer(ruta):
    with open(ruta, encoding="utf-8-sig", errors="replace") as f:
        return f.read()


def clave(ident):
    m = re.match(r"(\d+)([a-z]?)", ident)
    return int(m.group(1)), m.group(2)


def fichas_de_git(raiz, desde):
    salida = correr(["git", "ls-tree", "--name-only", "origin/main", "docs/iteraciones/"], raiz).decode("utf-8")
    rutas = {}
    for ruta in salida.splitlines():
        m = NOMBRE_FICHA.match(ruta.rsplit("/", 1)[-1])
        if m and int(m.group(1)) >= desde:
            rutas[m.group(1) + m.group(2)] = ruta
    # Un solo proceso para todas: un git show por ficha tarda demasiado en Windows.
    pedido = "".join("origin/main:%s\n" % r for r in rutas.values()).encode("utf-8")
    datos = correr(["git", "cat-file", "--batch"], raiz, pedido)
    fichas, pos = {}, 0
    for ident in rutas:
        fin = datos.index(b"\n", pos)
        largo = int(datos[pos:fin].split()[2])
        fichas[ident] = datos[fin + 1:fin + 1 + largo].decode("utf-8-sig", errors="replace")
        pos = fin + 1 + largo + 1
    return fichas


def fichas_de_archivos(carpeta, desde):
    fichas = {}
    for nombre in os.listdir(carpeta):
        m = NOMBRE_FICHA.match(nombre)
        if m and int(m.group(1)) >= desde:
            fichas[m.group(1) + m.group(2)] = leer(os.path.join(carpeta, nombre))
    return fichas


def canales_de_git(raiz, ramas):
    canales = {}
    for rama in ramas:
        m = re.match(r"^origin/canal-([A-Za-z0-9_-]+)$", rama)
        if not m:
            continue
        frente = m.group(1)
        try:
            canales[frente] = correr(["git", "show", "%s:para-%s.md" % (rama, frente)], raiz).decode("utf-8", "replace")
        except subprocess.CalledProcessError:
            aviso("%s no tiene para-%s.md" % (rama, frente))
    return canales


def prs_de_gh(raiz):
    try:
        salida = correr(["gh", "pr", "list", "--state", "all", "--limit", str(TOPE_PR),
                         "--json", "number,state,headRefName"], raiz)
        return json.loads(salida.decode("utf-8"))
    except (OSError, ValueError, subprocess.SubprocessError) as e:
        aviso("no se pudieron leer los PR con gh (%s); la columna sale con ?" % type(e).__name__)
        return None


def titulo_y_tipo(texto, ident):
    primera = next((l for l in texto.splitlines() if l.startswith("#")), "")
    titulo = re.sub(r"^#+\s*(IT-%s\b\s*[:.—–-]*\s*)?" % ident, "", primera, flags=re.I).strip()
    m = re.search(r"\*\*(?:Tipo|Complejidad)[^*\n]*\*\*:?\s*\*{0,2}(simple|compleja)", texto, re.I)
    if not m:  # muchas fichas lo dicen en la línea del programador: «(documentación; simple; sin revisor)»
        m = re.search(r"^[-*\s]*\**(?:Estado|Programador)[^\n]*?\b(simple|complej[ao])\b", texto, re.I | re.M)
    tipo = ("simple" if m.group(1).lower() == "simple" else "compleja") if m else "—"
    return titulo.replace("|", "\\|") or "—", tipo


def main():
    ap = argparse.ArgumentParser(description="Fichas sin dueño, sin rama y sin PR (solo lectura).")
    ap.add_argument("--desde", type=int, default=0, help="número mínimo de ficha")
    ap.add_argument("--sin-gh", action="store_true", help="no consulta GitHub")
    ap.add_argument("--entrada", help="leer de una carpeta de prueba en vez de git y gh")
    a = ap.parse_args()
    sys.stdout.reconfigure(encoding="utf-8", newline="\n")
    sys.stderr.reconfigure(encoding="utf-8", newline="\n")

    prs = None
    if a.entrada:
        fichas = fichas_de_archivos(os.path.join(a.entrada, "fichas"), a.desde)
        ramas = [l.strip() for l in leer(os.path.join(a.entrada, "ramas.txt")).splitlines()]
        dir_canales = os.path.join(a.entrada, "canales")
        canales = {n[:-3]: leer(os.path.join(dir_canales, n)) for n in os.listdir(dir_canales) if n.endswith(".md")}
        ruta_prs = os.path.join(a.entrada, "prs.json")
        if not a.sin_gh:
            if os.path.exists(ruta_prs):
                prs = json.loads(leer(ruta_prs))
            else:
                aviso("no hay prs.json; la columna de PR sale con ?")
    else:
        raiz = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
        try:
            ramas = [l.strip() for l in correr(["git", "branch", "-r"], raiz).decode("utf-8").splitlines()]
            fichas = fichas_de_git(raiz, a.desde)
            canales = canales_de_git(raiz, ramas)
        except (OSError, subprocess.SubprocessError) as e:
            print("ERROR: no se pudo leer el repositorio (%s)" % e, file=sys.stderr)
            return 1
        if not a.sin_gh:
            prs = prs_de_gh(raiz)

    ramas_de, prs_de = {}, {}
    for rama in ramas:
        if " -> " in rama:
            continue
        for n in numeros_de_rama(rama):
            ramas_de.setdefault(n, []).append(rama)
    if prs is not None:
        if len(prs) >= TOPE_PR:
            aviso("gh devolvió el tope de %d PR: una ficha antigua puede salir sin PR aunque lo tuvo; use --desde" % TOPE_PR)
        for pr in sorted(prs, key=lambda p: p["number"]):
            estado = {"OPEN": "abierto", "MERGED": "fusionado"}.get(pr["state"])
            if estado:
                for n in numeros_de_rama(pr["headRefName"]):
                    prs_de.setdefault(n, []).append("#%d %s" % (pr["number"], estado))

    print("| Ficha | Título | Tipo | Frente | Rama remota | PR |")
    print("|---|---|---|---|---|---|")
    sueltas = []
    for ident in sorted(fichas, key=clave):
        titulo, tipo = titulo_y_tipo(fichas[ident], ident)
        cita = re.compile(r"(?<![A-Za-z0-9])IT-%s(?![A-Za-z0-9])" % ident, re.I)
        frentes = sorted(f for f, texto in canales.items() if cita.search(texto))
        ramas_ficha = ramas_de.get(ident, [])
        prs_ficha = prs_de.get(ident, [])
        print("| IT-%s | %s | %s | %s | %s | %s |" % (
            ident, titulo, tipo, ", ".join(frentes) or "ninguno", ", ".join(ramas_ficha) or "—",
            "?" if prs is None else (", ".join(prs_ficha) or "—")))
        if not frentes and not ramas_ficha and not prs_ficha:
            sueltas.append(ident)

    print()
    print("## Fichas sin dueño, sin rama y sin PR" + (" (PR sin consultar)" if prs is None else ""))
    print()
    for ident in sueltas:
        print("- IT-%s: %s" % (ident, titulo_y_tipo(fichas[ident], ident)[0]))
    if not sueltas:
        print("Ninguna.")
    return 0


if __name__ == "__main__":
    sys.exit(main())
