"""Prueba de comprobar-checks.py (IT-1291). Uso: python probar-comprobar-checks.py [guion]

Sin red: sustituye subprocess.run por las respuestas de muestra. Sale con 1 si algún caso falla.
"""
import contextlib
import io
import json
import pathlib
import runpy
import subprocess
import sys
from types import SimpleNamespace

GUION = sys.argv[1] if len(sys.argv) > 1 else str(pathlib.Path(__file__).resolve().parent.parent / "comprobar-checks.py")

ELEGIR = "Servidor: elegir grupos de integración"
COMPILAR = "Servidor: compilar una vez (Release)"
PROBAR = "Servidor: compilar, analizar y probar"
CONTADORES = "Servidor: contadores (Arquitectura, rutas, permisos, series, módulos y cuentas)"
GRUPO = "Servidor: integración (ventas)"
MATRIZ = "Servidor: integración (${{ matrix.grupo }})"
DEMO = "Servidor: herramientas de demostración"
WINDOWS = "Servidor (Windows): compilar sin advertencias, pruebas unitarias y de arquitectura"
SECRETOS = "secretos"
LINUX = [ELEGIR, COMPILAR, PROBAR, CONTADORES, GRUPO, DEMO]


def check(nombre, conclusion, suite, inicio):
    """conclusion None = todavía en curso."""
    return {"name": nombre, "conclusion": conclusion, "status": "in_progress" if conclusion is None else "completed",
            "started_at": f"2026-12-29T{inicio:02d}:00:00Z", "check_suite": {"id": suite}}


def borrador(suite=100, inicio=10, **cambios):
    """Corrida del borrador: Linux en verde salvo lo que se cambie; Windows omitido."""
    claves = {"elegir": ELEGIR, "compilar": COMPILAR, "probar": PROBAR, "contadores": CONTADORES, "grupo": GRUPO, "demo": DEMO}
    conclusiones = {n: "success" for n in LINUX}
    for clave, valor in cambios.items():
        conclusiones[claves[clave]] = valor
    return [check(n, c, suite, inicio) for n, c in conclusiones.items()] + [check(WINDOWS, "skipped", suite, inicio)]


def listo(suite=200, inicio=14):
    """Corrida de «listo» (IT-421): solo Windows; los de Linux salen omitidos y la matriz, sin expandir."""
    omitidos = [ELEGIR, COMPILAR, PROBAR, CONTADORES, MATRIZ, DEMO]
    return [check(n, "skipped", suite, inicio) for n in omitidos] + [check(WINDOWS, "success", suite, inicio)]


SEC_OK = [check(SECRETOS, "success", 900, 9)]
TODO_CANCELADO = dict(elegir="cancelled", compilar="cancelled", probar="cancelled", contadores="cancelled",
                      grupo="cancelled", demo="cancelled")

# (número, descripción, ¿verde?, checks, total_count o None si no hay más de los recibidos)
CASOS = [
    (1, "contadores rojo + listo", False, SEC_OK + borrador(contadores="failure") + listo(), None),
    (2, "compilar, analizar y probar rojo + listo", False, SEC_OK + borrador(probar="failure") + listo(), None),
    (3, "herramientas de demostración rojo + listo", False, SEC_OK + borrador(demo="failure") + listo(), None),
    (4, "contadores en curso + listo", False, SEC_OK + borrador(contadores=None) + listo(), None),
    (5, "compilar, analizar y probar cancelado, contadores verde + listo", False,
     SEC_OK + borrador(probar="cancelled") + listo(), None),
    (6, "todo el borrador cancelado + listo", False, SEC_OK + borrador(**TODO_CANCELADO) + listo(), None),
    (7, "solo la corrida de listo", False, SEC_OK + listo(), None),
    (8, "rojo y luego verde en otra corrida del mismo commit", False,
     SEC_OK + borrador(probar="failure") + borrador(suite=300, inicio=12), None),
    (9, "grupo de integración rojo + listo", False, SEC_OK + borrador(grupo="failure") + listo(), None),
    (10, "total_count 120 con menos checks recibidos", False, SEC_OK + borrador() + listo(), 120),
    (11, "sin checks", False, [], None),
    (12, "rojo fuera del servidor (secretos)", False, [check(SECRETOS, "failure", 900, 9)] + borrador() + listo(), None),
    (13, "borrador verde + listo", True, SEC_OK + borrador() + listo(), None),
    (14, "cancelada, repetida en verde, demostración omitida porque no le toca + listo", True,
     SEC_OK + borrador(**TODO_CANCELADO) + borrador(suite=300, inicio=12, demo="skipped") + listo(), None),
    (15, "solo documentación, sin servidor; cancelado y luego omitido por el filtro", True,
     SEC_OK + [check("instalador", "cancelled", 400, 10), check("instalador", "skipped", 500, 12),
               check("Filtro", "success", 500, 12)], None),
    (16, "borrador verde, sin listo", True, SEC_OK + borrador(), None),
    (17, "compilar, analizar y probar en curso, contadores verde + listo", False,
     SEC_OK + borrador(probar=None) + listo(), None),
    (18, "secretos cancelado y sin repetir", False,
     [check(SECRETOS, "cancelled", 900, 9)] + borrador() + listo(), None),
    (19, "matriz sin expandir cancelada y repetida en verde", True,
     SEC_OK + [check(MATRIZ, "cancelled", 100, 10)] + borrador(suite=300, inicio=12) + listo(), None),
]


def correr(checks, total):
    def falso(orden, **_):
        ruta = orden[-1]
        if "/pulls/" in ruta:
            cuerpo = {"head": {"sha": "0123456789abcdef"}, "mergeable_state": "clean", "draft": False}
        else:
            cuerpo = {"total_count": len(checks) if total is None else total, "check_runs": checks}
        return SimpleNamespace(stdout=json.dumps(cuerpo), returncode=0)

    original, argumentos, salida = subprocess.run, sys.argv, io.StringIO()
    subprocess.run, sys.argv = falso, [GUION, "1"]
    try:
        with contextlib.redirect_stdout(salida):
            runpy.run_path(GUION, run_name="__main__")
    finally:
        subprocess.run, sys.argv = original, argumentos
    return salida.getvalue().strip()


sys.stdout.reconfigure(encoding="utf-8")
fallas = []
for numero, descripcion, verde, checks, total in CASOS:
    try:
        linea = correr(checks, total)
        obtenido = linea.endswith("no_verdes=[]")
        detalle = linea.split("no_verdes=", 1)[1]
    except Exception as error:  # un guion que revienta no pasa ningún caso
        obtenido, detalle = None, repr(error)
    bien = obtenido is verde
    if not bien:
        fallas.append(numero)
    print(f"{'PASA ' if bien else 'FALLA'} {numero:2} {descripcion} (esperado {'verde' if verde else 'NO'}) "
          f"no_verdes={detalle[:120]}")
print(f"{len(CASOS) - len(fallas)} de {len(CASOS)} casos pasan; fallan: {fallas or 'ninguno'}")
sys.exit(1 if fallas else 0)
