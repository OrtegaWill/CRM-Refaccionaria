#!/usr/bin/env python3
"""IT-1415: cada opción que una guía de instalación cita junto a un guion existe en ese guion.

Quien instala copia los comandos de la guía; una opción que cambió de nombre sale con «Opción desconocida» frente al cliente. Esta herramienta de
SOLO LECTURA toma, de cada guía de la tabla de abajo, las opciones `--algo` (bash) y `-Algo` (PowerShell) que aparecen DENTRO DEL MISMO TROZO DE CÓDIGO
(un `…` o una línea de bloque cercado, más la línea siguiente si esta termina en «\\») después del nombre de un guion, hasta el siguiente nombre de guion, y las busca en los patrones `case` del guion bash o en el
`param(...)` del .ps1. No corrige ninguna guía.

Uso: python3 -I comprobar-opciones-guia.py [--raiz <raíz del repositorio>]
Salidas: 0 todo existe · 1 hay opciones que faltan (una línea «FALTA <guía>:<línea> <guion> <opción>» por cada una) · 2 un guion de la tabla no existe.
"""
import glob
import os
import re
import sys

I = "refaccionarias-platform/instalador/"
D = I + "demo/"
# guía -> guiones (rutas o comodines relativos a la raíz). Se declara aquí, no se deduce: una guía nueva se agrega a mano.
TABLA = {
    "docs/Demo-BD/guia-instalacion-demo.md": [D + "instalar-demo.sh", D + "instalar-demo.ps1", D + "regenerar-demo.sh", I + "linux/instalar.sh",
                                              I + "linux/desinstalar.sh", I + "linux/restablecer-limpia.sh", I + "windows/instalar.ps1",
                                              I + "windows/desinstalar.ps1", I + "windows/restablecer-limpia.ps1"],
    I + "demo/LEEME.md": [D + "instalar-demo.sh", D + "instalar-demo.ps1", D + "regenerar-demo.sh", D + "empaquetar-demo.sh"],
    "docs/guias/instalacion-central-linux.md": [I + "central/*.sh"],
    I + "central/LEEME.md": [I + "central/*.sh"],
    "docs/guias/instalacion-sucursal-linux.md": [I + "linux/*.sh"],   # solo se lee
    "docs/guias/instalar-sucursal-windows.md": [I + "windows/*.ps1"],   # solo se lee
}

NOMBRE = re.compile(r"(?:[\w.~-]*/)*([A-Za-z][\w-]*\.(?:sh|ps1))\b")
OPC_BASH = re.compile(r"(?<![\w-])(--[a-z][a-z0-9-]*)")
OPC_PS = re.compile(r"(?<![\w-])(-[A-Z][A-Za-z0-9]*)")


def opciones_bash(texto):
    """Opciones reconocidas por un guion bash: patrones de `case` («--x)», «--x|») y comparaciones directas con «--x»."""
    ops = set()
    for m in re.finditer(r"(?<![\w-])(--[a-z][a-z0-9-]*)(?=\s*[|)])", texto):
        ops.add(m.group(1))
    for m in re.finditer(r"""=\s*["']?(--[a-z][a-z0-9-]*)["']?(?:\s|\]|;|$)""", texto):
        ops.add(m.group(1))
    return ops


def opciones_ps(texto):
    """Parámetros del primer bloque `param(...)` de un .ps1 (sin distinguir mayúsculas) y sus alias."""
    ini = re.search(r"\bparam\s*\(", texto, re.IGNORECASE)
    if not ini:
        return set()
    prof, i = 0, ini.end() - 1
    for j in range(i, len(texto)):
        if texto[j] == "(":
            prof += 1
        elif texto[j] == ")":
            prof -= 1
            if prof == 0:
                bloque = texto[i:j]
                break
    else:
        bloque = texto[i:]
    ops = {"-" + m.group(1).lower() for m in re.finditer(r"\$([A-Za-z]\w*)", bloque)}
    for m in re.finditer(r"Alias\(([^)]*)\)", bloque, re.IGNORECASE):
        ops |= {"-" + a.lower() for a in re.findall(r"[A-Za-z]\w*", m.group(1))}
    return ops


def reconocidas(ruta, cache={}):
    if ruta not in cache:
        with open(ruta, encoding="utf-8-sig", errors="replace") as f:
            t = f.read()
        cache[ruta] = opciones_ps(t) if ruta.endswith(".ps1") else opciones_bash(t)
    return cache[ruta]


def opciones_de(segmento, ps):
    if ps:
        return [m.group(1) for m in OPC_PS.finditer(segmento)]
    return [m.group(1) for m in OPC_BASH.finditer(segmento)]


def main(argv):
    raiz = "."
    if argv[:1] == ["--raiz"] and len(argv) == 2:
        raiz = argv[1]
    elif argv:
        print("Uso: comprobar-opciones-guia.py [--raiz <raíz del repositorio>]", file=sys.stderr)
        return 2
    faltan_guiones = False
    por_guia = {}
    for guia, patrones in TABLA.items():
        guiones = []
        for p in patrones:
            hallados = sorted(glob.glob(os.path.join(raiz, p)))
            if not hallados:
                print(f"NO EXISTE el guion de la tabla: {p}", file=sys.stderr)
                faltan_guiones = True
            guiones += hallados
        por_guia[guia] = guiones
    if faltan_guiones:
        return 2
    faltas = 0
    for guia, guiones in por_guia.items():
        ruta_guia = os.path.join(raiz, guia)
        if not os.path.isfile(ruta_guia):
            print(f"NO EXISTE la guía de la tabla: {guia}", file=sys.stderr)
            return 2
        por_nombre = {}
        for g in guiones:
            por_nombre.setdefault(os.path.basename(g), []).append(g)
        with open(ruta_guia, encoding="utf-8-sig") as f:
            lineas = f.read().splitlines()
        cercado = False
        for n, linea in enumerate(lineas):
            if linea.lstrip().startswith("```"):
                cercado = not cercado
                continue
            # Trozos de código de la línea: toda la línea en un bloque cercado; si no, cada `…`.
            if cercado:
                trozos = [(0, len(linea))]
                sig = lineas[n + 1] if linea.rstrip().endswith("\\") and n + 1 < len(lineas) else ""
            else:
                trozos = [(m.start(1), m.end(1)) for m in re.finditer(r"`([^`\n]+)`", linea)]
                sig = ""
            for ini, fin_trozo in trozos:
                texto = linea[ini:fin_trozo] + ((" " + sig) if sig else "")
                todas = list(NOMBRE.finditer(texto))
                for k, m in enumerate(todas):
                    if m.group(1) not in por_nombre:
                        continue   # un guion de otra guía (p. ej. confiar-central.sh en la del central): sus opciones no son de esta tabla
                    fin = todas[k + 1].start() if k + 1 < len(todas) else len(texto)
                    nombre = m.group(1)
                    ps = nombre.endswith(".ps1")
                    for opcion in dict.fromkeys(opciones_de(texto[m.end():fin], ps)):
                        clave = opcion.lower() if ps else opcion
                        if not any(clave in reconocidas(r) for r in por_nombre[nombre]):
                            print(f"FALTA {guia}:{n + 1} {nombre} {opcion}")
                            faltas += 1
    return 1 if faltas else 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
