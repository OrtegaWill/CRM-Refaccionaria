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


FILTRO = "Filtro: ¿el PR toca el instalador?"
INST_LINUX = ["Linux: instalar, reinstalar, actualizar, respaldar (MySQL instalar)",
              "Linux: instalar, reinstalar, actualizar, respaldar (MySQL instalar, Ubuntu 24.04)",
              "Linux: instalar, reinstalar, actualizar, respaldar (MySQL existente)",
              "Linux: instalar, reinstalar, actualizar, respaldar (MySQL existente, Ubuntu 24.04)"]
INST_WIN = ["Windows: instalar, reinstalar, actualizar (powershell)", "Windows: instalar, reinstalar, actualizar (pwsh)"]
INST_MATRIZ = "Windows: instalar, reinstalar, actualizar (${{ matrix.shell }})"
DEMO_LINUX = ["Linux: instalación DEMO de punta a punta"]
DEMO_WIN = ["Windows: instalación DEMO de punta a punta (powershell)", "Windows: instalación DEMO de punta a punta (pwsh)"]
DEMO_MATRIZ = "Windows: instalación DEMO de punta a punta (${{ matrix.shell }})"


def flujo_borrador(linux, win, suite, inicio=10, **estado):
    """Borrador de un flujo del instalador: su filtro y sus Linux en verde (salvo `estado[nombre]`), Windows omitido (DEC-109)."""
    return ([check(FILTRO, "success", suite, inicio)] + [check(n, estado.get(n, "success"), suite, inicio) for n in linux]
            + [check(n, "skipped", suite, inicio) for n in win])


def flujo_listo(linux, win, matriz, suite, inicio=14, windows=None, cancelado=False):
    """Corrida de «listo»: Linux omitidos y Windows en verde (o los que se den); `cancelado` = la matriz de Windows sin expandir, cancelada."""
    comp = [check(FILTRO, "success", suite, inicio)] + [check(n, "skipped", suite, inicio) for n in linux]
    if cancelado:
        return comp + [check(matriz, "cancelled", suite, inicio)]
    return comp + [check(n, "success", suite, inicio) for n in (win if windows is None else windows)]


def completo(linux, win, matriz, s=600):
    return flujo_borrador(linux, win, s) + flujo_listo(linux, win, matriz, s + 100)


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
    # IT-1356: el instalador y la demo exigen, por nombre exacto, sus Linux y sus dos Windows en verde (también con el PR en borrador).
    (20, "instalador: borrador verde, sin listo", False, SEC_OK + flujo_borrador(INST_LINUX, INST_WIN, 600), None),
    (21, "demo: borrador verde, sin listo", False, SEC_OK + flujo_borrador(DEMO_LINUX, DEMO_WIN, 600), None),
    (22, "instalador: listo cancelado antes de expandir Windows", False,
     SEC_OK + flujo_borrador(INST_LINUX, INST_WIN, 600) + flujo_listo(INST_LINUX, INST_WIN, INST_MATRIZ, 700, cancelado=True), None),
    (23, "demo: listo cancelado antes de expandir Windows", False,
     SEC_OK + flujo_borrador(DEMO_LINUX, DEMO_WIN, 600) + flujo_listo(DEMO_LINUX, DEMO_WIN, DEMO_MATRIZ, 700, cancelado=True), None),
    (24, "instalador: falta (powershell)", False,
     SEC_OK + flujo_borrador(INST_LINUX, INST_WIN, 600) + flujo_listo(INST_LINUX, INST_WIN, INST_MATRIZ, 700, windows=INST_WIN[1:]), None),
    (25, "instalador: falta (pwsh)", False,
     SEC_OK + flujo_borrador(INST_LINUX, INST_WIN, 600) + flujo_listo(INST_LINUX, INST_WIN, INST_MATRIZ, 700, windows=INST_WIN[:1]), None),
    (26, "demo: falta un intérprete", False,
     SEC_OK + flujo_borrador(DEMO_LINUX, DEMO_WIN, 600) + flujo_listo(DEMO_LINUX, DEMO_WIN, DEMO_MATRIZ, 700, windows=DEMO_WIN[:1]), None),
    (27, "instalador: Linux verde solo en una corrida cancelada; listo con Windows verde", False,
     SEC_OK + flujo_borrador(INST_LINUX, INST_WIN, 600) + [check(INST_MATRIZ, "cancelled", 600, 11)]
     + flujo_listo(INST_LINUX, INST_WIN, INST_MATRIZ, 700), None),
    (28, "demo: Linux verde solo en una corrida cancelada; listo con Windows verde", False,
     SEC_OK + flujo_borrador(DEMO_LINUX, DEMO_WIN, 600) + [check(DEMO_MATRIZ, "cancelled", 600, 11)]
     + flujo_listo(DEMO_LINUX, DEMO_WIN, DEMO_MATRIZ, 700), None),
    (29, "instalador: listo cancelado y repetido en verde", True,
     SEC_OK + flujo_borrador(INST_LINUX, INST_WIN, 600) + flujo_listo(INST_LINUX, INST_WIN, INST_MATRIZ, 700, cancelado=True)
     + flujo_listo(INST_LINUX, INST_WIN, INST_MATRIZ, 800, inicio=16), None),
    (30, "DEC-321: borrador y listo con todo omitido salvo el filtro", True,
     SEC_OK + [check(FILTRO, "success", 600, 10)] + [check(n, "skipped", 600, 10) for n in INST_LINUX + INST_WIN]
     + [check(n, "skipped", 700, 14) for n in INST_LINUX + INST_WIN], None),
    (31, "instalador: borrador verde; listo con los dos Windows verdes y la corrida cancelada (matriz Linux), sin repetir", False,
     SEC_OK + flujo_borrador(INST_LINUX, INST_WIN, 600)
     + flujo_listo(INST_LINUX, INST_WIN, INST_MATRIZ, 700) + [check("Linux: otra matriz sin expandir ${{ matrix.so }}", "cancelled", 700, 14)], None),
    (32, "instalador: uno de los cuatro Linux en rojo", False,
     SEC_OK + flujo_borrador(INST_LINUX, INST_WIN, 600, **{INST_LINUX[2]: "failure"}) + flujo_listo(INST_LINUX, INST_WIN, INST_MATRIZ, 700), None),
    (33, "instalador: falta uno de los cuatro Linux", False,
     SEC_OK + [c for c in completo(INST_LINUX, INST_WIN, INST_MATRIZ) if c["name"] != INST_LINUX[3] or c["conclusion"] != "success"], None),
    (34, "instalador completo: Linux, filtro y Windows en verde", True, SEC_OK + completo(INST_LINUX, INST_WIN, INST_MATRIZ), None),
    (35, "demo completa: Linux y Windows en verde", True, SEC_OK + completo(DEMO_LINUX, DEMO_WIN, DEMO_MATRIZ), None),
    (36, "demo: Linux en rojo", False,
     SEC_OK + flujo_borrador(DEMO_LINUX, DEMO_WIN, 600, **{DEMO_LINUX[0]: "failure"}) + flujo_listo(DEMO_LINUX, DEMO_WIN, DEMO_MATRIZ, 700), None),
    (37, "instalador y demo completos a la vez", True,
     SEC_OK + completo(INST_LINUX, INST_WIN, INST_MATRIZ, 600) + completo(DEMO_LINUX, DEMO_WIN, DEMO_MATRIZ, 800), None),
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


def flujos_vigentes():
    """AC-1356-3: los nombres exigidos existen en los flujos reales y la matriz de Windows sigue siendo [powershell, pwsh]."""
    raiz = pathlib.Path(GUION).resolve().parent.parent.parent / ".github" / "workflows"
    problemas = []
    if not raiz.is_dir():
        return ["no se encontró .github/workflows junto al guion"]
    inst = (raiz / "instalador.yml").read_text(encoding="utf-8")
    demo = (raiz / "instalador-demo.yml").read_text(encoding="utf-8")
    for texto, archivo, plantillas in (
        (inst, "instalador.yml", ['"Linux: instalar, reinstalar, actualizar, respaldar (MySQL ${{ matrix.mysql }}${{ matrix.so == \'ubuntu-24.04\' && \', Ubuntu 24.04\' || \'\' }})"',
                                  '"Windows: instalar, reinstalar, actualizar (${{ matrix.shell }})"', "mysql: [instalar, existente]",
                                  "so: [ubuntu-latest, ubuntu-24.04]", "shell: [powershell, pwsh]"]),
        (demo, "instalador-demo.yml", ['"Linux: instalación DEMO de punta a punta"', '"Windows: instalación DEMO de punta a punta (${{ matrix.shell }})"',
                                       "shell: [powershell, pwsh]"]),
    ):
        problemas += [f"{archivo} ya no contiene {p}" for p in plantillas if p not in texto]
    return problemas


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
problemas = flujos_vigentes()
print(f"{'PASA ' if not problemas else 'FALLA'} AC-1356-3 los flujos reales conservan los nombres y la matriz que exige el guion {problemas or ''}")
if problemas:
    fallas.append("AC-1356-3")
print(f"{len(CASOS) - len(fallas)} de {len(CASOS)} casos pasan; fallan: {fallas or 'ninguno'}")
sys.exit(1 if fallas else 0)
