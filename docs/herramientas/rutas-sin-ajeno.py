#!/usr/bin/env python3
"""Lista las rutas con {guid} y las pruebas que las llaman con un recurso ajeno (IT-1183, IT-1222).

Solo lectura; biblioteca estándar; código de salida 0 siempre (no es una compuerta).
Uso: python3 -I rutas-sin-ajeno.py [--raiz DIR] [--modulo CARPETA] [--solo-sin-prueba] [--confirmadas ARCHIVO]
La coincidencia es por texto (heurística): una prueba "cubre" una ruta si su archivo
trae un marcador de aislamiento y una línea que acaba en el último segmento literal de la ruta
(sin subruta después; con un marcador a ±40 líneas) mientras los demás segmentos literales aparecen en el archivo. Lo confirma una persona.

Confirmadas a mano (IT-1222): un TSV (por omisión rutas-sin-ajeno-confirmadas.tsv junto a este guion, si existe)
con una fila por ruta que una persona leyó y comprobó. Columnas, separadas por tabulador:
  1 MÉTODO RUTA        como sale en la tabla, p. ej. «POST /ordenes/{id:guid}/cerrar»
  2 archivo:línea      de la prueba, relativo a <raiz>/Pruebas/Integracion (p. ej. Taller/X.cs:98)
  3 variante           «otra empresa», «otra sucursal» u «organización» (varias, separadas por coma)
  4 quién y cuándo     p. ej. «duet 2026-12-28»
  5 módulo (opcional)  carpeta de Modulos; obligatoria si la misma ruta existe en dos módulos
  6 marca (opcional)   texto que debe estar en la línea citada: el ayudante que hace la llamada
                       (p. ej. «ComplementarioAsync») o el fragmento que arma la ruta
Las líneas vacías y las que empiezan con «#» se ignoran.
«La línea nombra la ruta o un ayudante»: la línea citada contiene la marca (columna 6) o, sin marca,
el último segmento literal de la ruta (p. ej. «cerrar»). Si el archivo o la línea no existen o no la
contienen, se avisa «confirmación vencida» por la salida de errores y la ruta vuelve a «sin prueba».
Una ruta que la heurística ya cubre sale con sus pruebas; una confirmada sale «confirmada: archivo:línea»
y no se lista con --solo-sin-prueba.
"""
import argparse
import os
import re
import sys

MARCADORES = ("OtraEmpresaId", "OtraSucursal", "PlantillaDeAislamiento", "ajeno", "otra empresa")
VENTANA = 40
MAPA = re.compile(r'\.Map(Get|Post|Put|Patch|Delete)\(\s*"([^"]*\{[^}:]+:guid\}[^"]*)"')
VARIANTES = ("otra empresa", "otra sucursal", "organización")
CONFIRMADAS = os.path.join(os.path.dirname(os.path.abspath(__file__)), "rutas-sin-ajeno-confirmadas.tsv")


def leer(ruta):
    with open(ruta, encoding="utf-8", errors="replace") as f:
        return f.read()


def avisar(texto):
    sys.stderr.write(texto + "\n")


def literales(ruta):
    return [s for s in ruta.split("/") if s and "{" not in s]


def rutas_del_codigo(raiz, solo_modulo):
    base = os.path.join(raiz, "Modulos")
    salida = []
    if not os.path.isdir(base):
        avisar("aviso: no existe %s; ¿--raiz apunta a src/backend?" % base)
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


def leer_confirmadas(archivo):
    """Filas del TSV: (fila, «MÉTODO RUTA», archivo, línea, módulo, marca). Las mal formadas se avisan y se descartan."""
    filas = []
    for n, crudo in enumerate(leer(archivo).splitlines(), 1):
        if not crudo.strip() or crudo.lstrip().startswith("#"):
            continue
        cols = [c.strip() for c in crudo.split("\t")]
        cols += [""] * (6 - len(cols))
        clave, donde, variante, quien, modulo, marca = cols[:6]
        m = re.match(r"^(.+):(\d+)$", donde)
        variantes = [v.strip() for v in variante.split(",")]
        if not re.match(r"^(GET|POST|PUT|PATCH|DELETE) /\S+$", clave) or not m or not quien or not all(v in VARIANTES for v in variantes):
            avisar("aviso: %s:%d: fila de confirmadas mal formada; se ignora" % (archivo, n))
            continue
        filas.append((n, clave, m.group(1), int(m.group(2)), modulo, marca))
    return filas


def vencida(raiz, ruta, archivo, linea, marca):
    """None si la cita vale; si no, el motivo por el que venció."""
    if os.path.isabs(archivo) or ".." in archivo.replace("\\", "/").split("/"):
        return "la ruta del archivo debe ser relativa a Pruebas/Integracion"
    camino = os.path.join(raiz, "Pruebas", "Integracion", *archivo.split("/"))
    if not os.path.isfile(camino):
        return "no existe el archivo"
    lineas = leer(camino).splitlines()
    if linea < 1 or linea > len(lineas):
        return "el archivo no tiene esa línea"
    lit = literales(ruta)
    buscado = marca or (lit[-1] if lit else "")
    if not buscado or buscado not in lineas[linea - 1]:
        return "la línea no contiene «%s»" % buscado
    return None


def confirmaciones(raiz, archivo, rutas):
    """(módulo, «MÉTODO RUTA») -> «archivo:línea» de las confirmaciones vigentes de las rutas listadas."""
    vigentes = {}
    if not archivo:
        return vigentes
    if not os.path.isfile(archivo):
        avisar("aviso: no existe el archivo de confirmadas %s; se sigue sin él" % archivo)
        return vigentes
    modulos_de = {}
    for modulo, metodo, ruta, _ in rutas:
        modulos_de.setdefault("%s %s" % (metodo, ruta), set()).add(modulo)
    for n, clave, donde, linea, modulo, marca in leer_confirmadas(archivo):
        modulos = modulos_de.get(clave)
        if not modulos or (modulo and modulo not in modulos):
            continue  # la ruta no está en esta corrida (otro --modulo, o ya no existe)
        if not modulo and len(modulos) > 1:
            avisar("aviso: %s:%d: «%s» existe en %s; falta la columna módulo" % (archivo, n, clave, ", ".join(sorted(modulos))))
            continue
        motivo = vencida(raiz, clave.split(" ", 1)[1], donde, linea, marca)
        if motivo:
            avisar("confirmación vencida: %s (%s:%d) cita %s:%d: %s; vuelve a «sin prueba»" % (clave, archivo, n, donde, linea, motivo))
            continue
        for m in ([modulo] if modulo else modulos):
            vigentes.setdefault((m, clave), "%s:%d" % (donde, linea))
    return vigentes


def main():
    ap = argparse.ArgumentParser(description="Rutas con {guid} y sus pruebas de recurso ajeno (solo lectura; sale con 0).")
    ap.add_argument("--raiz", default=".", help="carpeta src/backend")
    ap.add_argument("--modulo")
    ap.add_argument("--solo-sin-prueba", action="store_true")
    ap.add_argument(
        "--confirmadas", metavar="ARCHIVO",
        help="TSV de rutas confirmadas a mano (por omisión rutas-sin-ajeno-confirmadas.tsv junto al guion, si existe); columnas en el encabezado del guion")
    a = ap.parse_args()
    archivo = a.confirmadas if a.confirmadas is not None else (CONFIRMADAS if os.path.isfile(CONFIRMADAS) else None)
    archivos = pruebas_con_marcador(a.raiz)
    rutas = rutas_del_codigo(a.raiz, a.modulo)
    confirmadas = confirmaciones(a.raiz, archivo, rutas)
    print("| Ruta | Módulo | Archivo:línea | Pruebas que la cubren |")
    print("|---|---|---|---|")
    for modulo, metodo, ruta, donde in rutas:
        pruebas = cubren(ruta, archivos)
        confirmada = confirmadas.get((modulo, "%s %s" % (metodo, ruta)))
        if a.solo_sin_prueba and (pruebas or confirmada):
            continue
        cubre = ", ".join(pruebas) if pruebas else ("confirmada: " + confirmada if confirmada else "sin prueba")
        print("| %s %s | %s | %s | %s |" % (metodo, ruta, modulo, donde, cubre))
    return 0


if __name__ == "__main__":
    sys.exit(main())
