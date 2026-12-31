#!/usr/bin/env python3
"""Lista las citas «…» de uno o varios .md que no aparecen en los textos de las pantallas (IT-1430).

Solo lectura: no edita nada. Uso:
  python3 -I docs/herramientas/citas-contra-pantallas.py [--estricto] [--fuentes DIR]... RUTA...
RUTA es un archivo .md o una carpeta (se recorre en orden alfabético;
al recorrer una carpeta se omiten GUIA-DE-ESTILO.md, PLANTILLA-CAPITULO.md y README.md del manual).
Salida: una línea `ruta:línea: «cita»` por cita sin coincidencia y un resumen final.
Código de salida: 0 siempre; con --estricto, 1 si hay citas sin coincidencia; 2 si falta
un argumento o una ruta no existe.
"""
import os
import re
import sys

RAIZ = os.path.abspath(os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", ".."))
FRONTEND = "refaccionarias-platform/src/frontend"
DIRS_PANTALLAS = [FRONTEND + "/aplicacion/src/app", FRONTEND + "/bibliotecas", FRONTEND + "/portal"]
PERMISOS = "refaccionarias-platform/docs/02-requirements/permisos.md"
MANUAL = "refaccionarias-platform/docs/manual-usuario"
EXCLUIDAS = ("manual-usuario/GUIA-DE-ESTILO.md", "manual-usuario/PLANTILLA-CAPITULO.md", "manual-usuario/README.md")
MINIMO = 4
TRAMO_MIN = 4
VENTANA = 300
ABRE, CIERRA = "\u00ab", "\u00bb"
PUNTOS = "\u2026"
VARIABLE = re.compile(r"\{[^{}]*\}|\([^()]*\)|\u00ab[^\u00ab\u00bb]*\u00bb|\d+")


def normaliza(texto):
    return re.sub(r"\s+", " ", texto).strip()


def lee(ruta):
    with open(ruta, encoding="utf-8-sig", errors="replace") as f:
        return f.read()


def archivos_pantalla(carpeta):
    salida = []
    for base, dirs, nombres in os.walk(carpeta):
        dirs[:] = sorted(d for d in dirs if d != "node_modules")
        for n in sorted(nombres):
            if n.endswith(".spec.ts"):
                continue
            if n.endswith(".ts") or n.endswith(".html"):
                salida.append(os.path.join(base, n))
    return salida


def titulos_manual(carpeta):
    textos = []
    for base, dirs, nombres in os.walk(carpeta):
        dirs.sort()
        for n in sorted(nombres):
            if n.endswith(".md"):
                for linea in lee(os.path.join(base, n)).splitlines():
                    m = re.match(r"#{1,2}\s+(.*)", linea)
                    if m:
                        textos.append(m.group(1))
    return "\n".join(textos)


def carga_fuentes(carpetas):
    fuentes = []
    if carpetas is None:
        rutas = []
        for d in DIRS_PANTALLAS:
            ruta = os.path.join(RAIZ, d)
            if os.path.isdir(ruta):
                rutas.extend(archivos_pantalla(ruta))
        for r in rutas:
            fuentes.append(normaliza(lee(r)))
        permisos = os.path.join(RAIZ, PERMISOS)
        if os.path.isfile(permisos):
            fuentes.append(normaliza(lee(permisos)))
        manual = os.path.join(RAIZ, MANUAL)
        if os.path.isdir(manual):
            fuentes.append(normaliza(titulos_manual(manual)))
    else:
        for d in carpetas:
            for r in archivos_pantalla(d):
                fuentes.append(normaliza(lee(r)))
    return [f for f in fuentes if f]


def extrae_citas(texto):
    citas = []
    profundidad = 0
    inicio = 0
    linea_ini = 1
    linea = 1
    for i, c in enumerate(texto):
        if c == "\n":
            linea += 1
            if profundidad and texto.startswith("\n", i + 1):
                profundidad = 0
        elif c == ABRE:
            if profundidad == 0:
                inicio = i + 1
                linea_ini = linea
            profundidad += 1
        elif c == CIERRA and profundidad > 0:
            profundidad -= 1
            if profundidad == 0:
                citas.append((linea_ini, texto[inicio:i]))
    return citas


def tramos(cita):
    partes = VARIABLE.split(cita)
    return [p.strip() for p in partes if len(p.strip()) >= TRAMO_MIN]


def en_ventana(fuente, partes):
    inicio = fuente.find(partes[0])
    while inicio != -1:
        pos = inicio + len(partes[0])
        fin = pos
        ok = True
        for p in partes[1:]:
            j = fuente.find(p, pos)
            if j == -1:
                return False
            pos = fin = j + len(p)
        if ok and fin - inicio <= VENTANA:
            return True
        inicio = fuente.find(partes[0], inicio + 1)
    return False


def coincide(cita, fuentes):
    if any(cita in f for f in fuentes):
        return True
    if not VARIABLE.search(cita):
        return False
    partes = tramos(cita)
    if not partes:
        return True
    for f in fuentes:
        if all(p in f for p in partes) and en_ventana(f, partes):
            return True
    return False


def md_de(ruta):
    if os.path.isfile(ruta):
        return [ruta]
    salida = []
    for base, dirs, nombres in os.walk(ruta):
        dirs.sort()
        for n in sorted(nombres):
            if n.endswith(".md"):
                completa = os.path.join(base, n)
                absoluta = os.path.abspath(completa).replace(os.sep, "/")
                if any(absoluta.endswith("/" + e) for e in EXCLUIDAS):
                    continue
                salida.append(completa)
    return salida


def main(argv):
    estricto = False
    carpetas = None
    rutas = []
    i = 0
    while i < len(argv):
        a = argv[i]
        if a == "--estricto":
            estricto = True
        elif a == "--fuentes":
            carpetas = [] if carpetas is None else carpetas
            i += 1
            if i >= len(argv):
                print("Falta la carpeta de --fuentes.", file=sys.stderr)
                return 2
            carpetas.append(argv[i])
        else:
            rutas.append(a)
        i += 1
    if not rutas:
        print("Falta al menos una RUTA.", file=sys.stderr)
        return 2
    for r in rutas:
        if not os.path.exists(r):
            print("No existe: " + r, file=sys.stderr)
            return 2
    if carpetas is not None:
        for d in carpetas:
            if not os.path.isdir(d):
                print("No existe: " + d, file=sys.stderr)
                return 2
    fuentes = carga_fuentes(carpetas)
    revisadas = 0
    sin = 0
    for ruta in rutas:
        for archivo in md_de(ruta):
            for linea, cruda in extrae_citas(lee(archivo)):
                cita = normaliza(cruda)
                if PUNTOS in cita:
                    cita = cita.split(PUNTOS, 1)[0].strip()
                if len(cita) < MINIMO:
                    continue
                revisadas += 1
                if not coincide(cita, fuentes):
                    sin += 1
                    print("%s:%d: %s%s%s" % (archivo.replace(os.sep, "/"), linea, ABRE, normaliza(cruda), CIERRA))
    print("Citas: %d revisadas, %d sin coincidencia." % (revisadas, sin))
    return 1 if (estricto and sin) else 0


if __name__ == "__main__":
    for flujo in (sys.stdout, sys.stderr):
        try:
            flujo.reconfigure(encoding="utf-8")
        except Exception:
            pass
    sys.exit(main(sys.argv[1:]))