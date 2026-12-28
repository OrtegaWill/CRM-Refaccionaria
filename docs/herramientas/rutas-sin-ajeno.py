#!/usr/bin/env python3
"""Lista las rutas con {guid} y las pruebas que las llaman con un recurso ajeno (IT-1183).

Solo lectura; biblioteca estándar; código de salida 0 siempre (no es una compuerta).
Uso: python3 -I rutas-sin-ajeno.py [--raiz DIR] [--modulo CARPETA] [--solo-sin-prueba]
La coincidencia es por texto (heurística): una prueba "cubre" una ruta si su archivo
trae un marcador de aislamiento y una línea que acaba en el último segmento literal de la ruta
(sin subruta después; con un marcador a ±40 líneas) mientras los demás segmentos literales aparecen en el archivo. Lo confirma una persona.
"""
import argparse
import os
import re
import sys

MARCADORES = ("OtraEmpresaId", "OtraSucursal", "PlantillaDeAislamiento", "ajeno", "otra empresa")
VENTANA = 40
MAPA = re.compile(r'\.Map(Get|Post|Put|Patch|Delete)\(\s*"([^"]*\{[^}:]+:guid\}[^"]*)"')


def leer(ruta):
    with open(ruta, encoding="utf-8", errors="replace") as f:
        return f.read()


def literales(ruta):
    return [s for s in ruta.split("/") if s and "{" not in s]


def rutas_del_codigo(raiz, solo_modulo):
    base = os.path.join(raiz, "Modulos")
    salida = []
    if not os.path.isdir(base):
        sys.stderr.write("aviso: no existe %s; ¿--raiz apunta a src/backend?\n" % base)
        return salida
    for modulo in sorted(os.listdir(base)):
        if solo_modulo and modulo != solo_modulo:
            continue
        mdir = os.path.join(base, modulo)
        if not os.path.isdir(mdir):
            continue
        for api in sorted(os.listdir(mdir)):
            if not api.endswith(".Api"):
                continue
            adir = os.path.join(mdir, api)
            for nombre in sorted(os.listdir(adir)):
                if not nombre.endswith(".cs"):
                    continue
                for n, linea in enumerate(leer(os.path.join(adir, nombre)).splitlines(), 1):
                    m = MAPA.search(linea)
                    if m:
                        salida.append((modulo, m.group(1).upper(), m.group(2), "%s/%s/%s:%d" % (modulo, api, nombre, n)))
    return salida


def pruebas_con_marcador(raiz):
    base = os.path.join(raiz, "Pruebas", "Integracion")
    archivos = []
    for carpeta, _, nombres in os.walk(base):
        for nombre in sorted(nombres):
            if nombre.endswith(".cs"):
                texto = leer(os.path.join(carpeta, nombre))
                if any(k.lower() in texto.lower() for k in MARCADORES):
                    archivos.append((os.path.relpath(os.path.join(carpeta, nombre), raiz).replace(os.sep, "/"), texto))
    return sorted(archivos)


def termina_ahi(linea, ultimo):
    """La línea llama a la ruta que acaba en `ultimo`, no a una subruta (/x/{id}/otra)."""
    for m in re.finditer(r"(?<![\w-])" + re.escape(ultimo) + r"(?![\w-])", linea):
        if not re.search(r"/[A-Za-z][\w-]*", linea[m.end():]):
            return True
    return False


def cubren(ruta, archivos):
    lit = literales(ruta)
    if not lit:
        return []
    ultimo, previos = lit[-1], lit[:-1]
    hallazgos = []
    for nombre, texto in archivos:
        if not all(p in texto for p in previos):
            continue
        lineas = texto.splitlines()
        for n, linea in enumerate(lineas, 1):
            if termina_ahi(linea, ultimo):
                # el marcador debe estar cerca (±VENTANA líneas), no solo en el mismo archivo
                cerca = "\n".join(lineas[max(0, n - 1 - VENTANA):n + VENTANA]).lower()
                if any(k.lower() in cerca for k in MARCADORES):
                    hallazgos.append("%s:%d" % (os.path.basename(nombre), n))
                    break
    return hallazgos


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--raiz", default=".", help="carpeta src/backend")
    ap.add_argument("--modulo")
    ap.add_argument("--solo-sin-prueba", action="store_true")
    a = ap.parse_args()
    archivos = pruebas_con_marcador(a.raiz)
    print("| Ruta | Módulo | Archivo:línea | Pruebas que la cubren |")
    print("|---|---|---|---|")
    for modulo, metodo, ruta, donde in rutas_del_codigo(a.raiz, a.modulo):
        pruebas = cubren(ruta, archivos)
        if a.solo_sin_prueba and pruebas:
            continue
        print("| %s %s | %s | %s | %s |" % (metodo, ruta, modulo, donde, ", ".join(pruebas) if pruebas else "sin prueba"))
    return 0


if __name__ == "__main__":
    sys.exit(main())
