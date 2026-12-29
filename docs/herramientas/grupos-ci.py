#!/usr/bin/env python3
"""Grupos de integración del servidor que corre la CI (DEC-242, IT-413).

Es la única lista de grupos: backend.yml arma su matriz con la salida de este guion.
Los filtros se complementan (L20, L41): «core r-z» corre lo de Core que no está en los otros dos y «modulos», todo lo
que no está en los demás; así una prueba nueva entra sola y ninguna queda fuera. Al agregar un grupo, su carpeta se
excluye en «modulos» y se agrega a GRUPO_DE_MODULO o GRUPO_DE_CARPETA_DE_PRUEBAS.

Selección por archivos cambiados (pull request):
  - Salvaguarda: Core, Compartido, Anfitrion, la solución y los archivos comunes del servidor, la base de pruebas
    de integración, .github, el instalador, migraciones de core y este guion corren TODOS los grupos.
  - Modulos/<X>/** corre el grupo de X y el de cada módulo que depende de X (ProjectReference, transitivo).
  - database/migrations/<x>/** corre el grupo del módulo de x y «migraciones y datos».
  - Pruebas/Integracion/<Carpeta>/** corre el grupo de esa carpeta y (IT-885) el de cada carpeta de pruebas que usa
    un tipo de primer nivel declarado en el archivo (escenarios, marcos y clases base compartidas: EscenarioVentas lo
    usan Caja, Fiscal, Reportes...). Se lee el archivo del repositorio; si no existe (borrado o renombrado), solo su
    carpeta: un uso que quedara en otra carpeta no compila. Un archivo que no es .cs corre TODOS.
  - Consumidores (IT-422, P2): además de los dependientes por ProjectReference, un módulo que comparte tabla o contrato
    con otro corre también el grupo del consumidor documentado (CONSUMIDORES_POR_TABLA). Hoy: Sincronizacion (bandeja
    común «syn_bandeja_salida», arquitectura-modular.md §4, fila SYN → Todos; lección del PR 259: la purga de IT-411
    rompió AC_IT021_3 de Transversales) corre también «transversales». Inventarios, Finanzas y Ventas corren también
    «verificacion» (IT-579). Un consumidor no documentado no se agrega.
    --sin-consumidores imprime lo que saldría sin esta regla (lo usa antes-de-entregar.sh para separarlos).
  - Pruebas/Unitarias, Pruebas/Arquitectura, *.md, src/frontend y lo que está fuera del servidor no agregan grupos
    (unitarias y Arquitectura corren siempre en «construir-y-probar» y «contadores»).
  - Cualquier otra ruta del servidor o de database que no se reconoce corre TODOS (por omisión, lo seguro).
  - herramientas-demo/** no agrega grupos de integración (nadie depende de ella). Herramientas de demostración (IT-449): además de los grupos, la salida «demo» (true/false) decide el trabajo
    «Servidor: herramientas de demostración» (GeneradorDemo.Pruebas y PreparadorDemo.Pruebas). Es true si cambia
    herramientas-demo/**, la solución o cualquier cosa que corre TODOS los grupos (Core, Compartido, .github, este guion),
    en el push a main (--ninguno), en --todos y en el disparo manual completo; false en los demás casos.

Uso:
  grupos-ci.py --archivos <lista|->     archivos cambiados, uno por línea
  grupos-ci.py --modulo <X>             disparo manual: módulo (Ventas, ven), grupo («caja») o vacío/«todos»
  grupos-ci.py --todos | --ninguno
  Opciones: --raiz <repositorio> (por omisión, el actual), --salida-github (escribe grupos= y resumen= en $GITHUB_OUTPUT).
Imprime en stdout el arreglo JSON de {grupo, filtro} para la matriz y en stderr el resumen.
"""
import argparse
import json
import os
import re
import sys

S = "refaccionarias-platform/src/backend/"
MIG = "refaccionarias-platform/database/migrations/"
I = "FullyQualifiedName~Integracion."
NO = "FullyQualifiedName!~Integracion."

_CORE_DP = "DEFGHIJKLMNOP"
_CORE_AP = "ABC" + _CORE_DP
_FUERA_DE_MODULOS = ["Reportes", "Core", "Sincronizacion", "Transversales", "Anfitrion", "Base", "Migraciones", "Datos",
                     "Ventas", "Caja", "Finanzas", "Inventarios", "Compras", "Fiscal", "Automotriz", "Terceros", "Taller", "Verificacion"]

# IT-587: «inventario y compras» (335 pruebas, hasta 64 min) se parte en dos de tamaño parecido por número de pruebas.
# Estas clases de Inventarios (existencia en red, solicitudes y traspasos) van con Compras; las demás, también las
# nuevas, caen solas en «inventarios».
_RED = [f"Inventarios.{c}Pruebas." for c in ["CierreRed", "RecepcionRed", "SolicitudesRed", "SolicitudesSinRespuesta",
                                             "SucursalesRed", "TraspasosRed"]]

# IT-1127: «sincronizacion» (675 casos) pasaba los 90 minutos y se parte en dos de tamaño parecido por número de casos.
# «sincronizacion sucursal» corre la raíz de Pruebas/Integracion/Sincronizacion y estas clases de Central (línea base y
# aplicadores por módulo); «sincronizacion central», el resto de Central. Una prueba nueva cae sola en su carpeta.
_CENTRAL = "Sincronizacion.Central."
_CENTRAL_CON_SUCURSAL = [f"{_CENTRAL}{c}Pruebas." for c in [
    "LineaBase", "LineaBaseAlAdoptar", "LineaBaseCatalogoEInventarios", "LineaBaseDeCaja", "LineaBaseDeCompras",
    "LineaBaseDeCrm", "LineaBaseDeFinanzas", "LineaBaseDeFiscal", "LineaBaseDeTaller", "LineaBaseDeTerceros",
    "LineaBaseDeTipoDeUnidad", "LineaBaseDeVentas", "AplicacionDeCaja", "AplicacionDeCompras", "AplicacionDeCrm",
    "AplicacionDeFinanzas", "AplicacionDeFiscal", "AplicacionDeTaller", "AplicacionDeTerceros"]]
_SINCRONIZACION = ["sincronizacion sucursal", "sincronizacion central"]

# Mismo orden y mismos filtros que la matriz anterior de backend.yml, salvo «taller» y «verificacion», sacados de «modulos» (IT-579),
# y «sincronizacion», partido en dos (IT-1127). C8 de IT-413 lo comprueba.
GRUPOS = [
    ("core a-c", "|".join(f"{I}Core.{c}" for c in "ABC")),
    ("core d-p", "|".join(f"{I}Core.{c}" for c in _CORE_DP)),
    ("core r-z", f"{I}Core.&" + "&".join(f"{NO}Core.{c}" for c in _CORE_AP)),
    ("sincronizacion sucursal", f"{I}Sincronizacion.&{NO}{_CENTRAL}|" + "|".join(f"{I}{c}" for c in _CENTRAL_CON_SUCURSAL)),
    ("sincronizacion central", f"{I}{_CENTRAL}&" + "&".join(f"{NO}{c}" for c in _CENTRAL_CON_SUCURSAL)),
    ("transversales", f"{I}Transversales.|{I}Anfitrion.|{I}Base."),
    ("migraciones y datos", f"{I}Migraciones.|{I}Datos."),
    ("ventas", f"{I}Ventas."),
    ("caja", f"{I}Caja."),
    ("finanzas", f"{I}Finanzas."),
    ("inventarios", f"{I}Inventarios.&" + "&".join(f"{NO}{c}" for c in _RED)),
    ("compras y red", f"{I}Compras.|" + "|".join(f"{I}{c}" for c in _RED)),
    ("reportes", f"{I}Reportes."),
    ("fiscal", f"{I}Fiscal."),
    ("automotriz y terceros", f"{I}Automotriz.|{I}Terceros."),
    ("taller", f"{I}Taller."),
    ("verificacion", f"{I}Verificacion."),
    ("modulos", "&".join(f"{NO}{c}." for c in _FUERA_DE_MODULOS)),
]
NOMBRES = [g for g, _ in GRUPOS]
TODOS = "*"

# Grupo rápido que corre siempre, antes que nada: cuenta rutas, permisos, series, módulos, migraciones y cuentas.
CONTADORES = "|".join(f"FullyQualifiedName~{c}" for c in [
    "Integracion.Datos.CuentasDeBaseDeDatosPruebas.",
    ".LecturaHistorica",
    "Integracion.Core.CanalDePeticionesPruebas.",
    "Integracion.Core.AdministracionDeUsuariosPruebas.",
    "Integracion.Core.AdministracionDeRolesPruebas.",
    "Integracion.Transversales.PrimeraConfiguracionPruebas.",
    "Integracion.Transversales.SeriesDeFolioPruebas.",
    "Integracion.Transversales.ModulosPruebas.",
    "Integracion.Transversales.RolesDeOrigenPruebas.",
    "Integracion.Sincronizacion.RegistroDePermisosPruebas.",
])

GRUPO_DE_MODULO = {
    "Core": TODOS, "Sincronizacion": _SINCRONIZACION, "Ventas": "ventas", "Caja": "caja", "Finanzas": "finanzas",
    "Inventarios": ["inventarios", "compras y red"], "Compras": "compras y red", "Reportes": "reportes",
    "Fiscal": "fiscal", "Automotriz": "automotriz y terceros", "Terceros": "automotriz y terceros",
    "Catalogo": "modulos", "Crm": "modulos", "Taller": "taller",
}
MODULO_DE_MIGRACION = {
    "core": "Core", "syn": "Sincronizacion", "ter": "Terceros", "cat": "Catalogo", "inv": "Inventarios",
    "com": "Compras", "ven": "Ventas", "pos": "Caja", "fin": "Finanzas", "crm": "Crm", "rep": "Reportes",
    "fis": "Fiscal", "aut": "Automotriz", "tal": "Taller",
}
GRUPO_DE_CARPETA_DE_PRUEBAS = {
    "Core": ["core a-c", "core d-p", "core r-z"], "Sincronizacion": _SINCRONIZACION,
    "Transversales": ["transversales"], "Anfitrion": ["transversales"],
    "Migraciones": ["migraciones y datos"], "Datos": ["migraciones y datos"],
    "Ventas": ["ventas"], "Caja": ["caja"], "Finanzas": ["finanzas"], "Inventarios": ["inventarios", "compras y red"],
    "Compras": ["compras y red"], "Reportes": ["reportes"], "Fiscal": ["fiscal"],
    "Automotriz": ["automotriz y terceros"], "Terceros": ["automotriz y terceros"],
    "Catalogo": ["modulos"], "Crm": ["modulos"], "Taller": ["taller"], "Rendimiento": ["modulos"],
    "Verificacion": ["verificacion"],
}
# Módulo (o carpeta de pruebas de integración) -> grupos de consumidores que comparten su tabla o su contrato y no se
# ven en los ProjectReference. Solo lo documentado en docs/ (arquitectura-modular.md §4); no se inventan consumidores.
# IT-579: las pruebas de «verificar-datos» (Verificacion) revisan datos de inventario, finanzas y ventas.
CONSUMIDORES_POR_TABLA = {"Sincronizacion": {"transversales"}, "Inventarios": {"verificacion"},
                          "Finanzas": {"verificacion"}, "Ventas": {"verificacion"}}
USAR_CONSUMIDORES = True

HERRAMIENTAS_DEMO = S + "herramientas-demo/"
INTEGRACION = S + "Pruebas/Integracion/"
RAIZ = "."

# Rutas que corren todo aunque estén fuera del servidor.
SALVAGUARDA = (".github/", "refaccionarias-platform/instalador/", "docs/herramientas/grupos-ci.py")


def dependencias(raiz):
    """Módulo -> módulos de los que depende, leído de los ProjectReference de Modulos/<X>/**/*.csproj."""
    base = os.path.join(raiz, S, "Modulos")
    deps = {}
    if not os.path.isdir(base):
        return deps
    for modulo in sorted(os.listdir(base)):
        carpeta = os.path.join(base, modulo)
        if not os.path.isdir(carpeta):
            continue
        usa = deps.setdefault(modulo, set())
        for d, _, archivos in os.walk(carpeta):
            for a in archivos:
                if a.endswith(".csproj"):
                    with open(os.path.join(d, a), encoding="utf-8-sig") as f:
                        texto = f.read()
                    for ref in re.findall(r'ProjectReference\s+Include="([^"]+)"', texto):
                        # ../../Ventas/Ventas.Contratos/Plataforma.Ventas.Contratos.csproj -> Ventas
                        destino = os.path.relpath(os.path.normpath(os.path.join(d, ref.replace("\\", "/"))), base)
                        otro = destino.split(os.sep)[0]
                        if otro not in ("..", modulo) and os.path.isdir(os.path.join(base, otro)):
                            usa.add(otro)
    return deps


def dependientes(modulo, deps):
    """El módulo y todos los que dependen de él, directa o transitivamente."""
    resultado, pendientes = {modulo}, [modulo]
    while pendientes:
        m = pendientes.pop()
        for otro, usa in deps.items():
            if m in usa and otro not in resultado:
                resultado.add(otro)
                pendientes.append(otro)
    return resultado


def grupos_de_modulo(modulo, deps):
    g = set()
    for m in dependientes(modulo, deps):
        x = GRUPO_DE_MODULO.get(m, "modulos")  # un módulo nuevo entra en «modulos» (L41)
        if x == TODOS:
            return {TODOS}
        g.update(x if isinstance(x, list) else [x])  # un módulo puede repartirse en varios grupos (IT-587)
    if USAR_CONSUMIDORES:
        for m in dependientes(modulo, deps) | {modulo}:
            g |= CONSUMIDORES_POR_TABLA.get(m, set())
    return g


_TIPO = re.compile(r"^(?:(?:public|internal|sealed|abstract|static|partial|file|readonly|ref)\s+)*"
                   r"(?:class|record(?:\s+struct|\s+class)?|struct|interface|enum)\s+(\w+)", re.M)
# Método de extensión: el escenario se usa como «e.GerenteOpAsync(...)» sin escribir el nombre de su clase (IT-885).
_EXTENSION = re.compile(r"\b(\w+)\s*(?:<[^>()]*>)?\s*\(\s*this\s")
_HAY_THIS = re.compile(r"\(\s*this\s")
USAR_EXTENSIONES = True
_USOS = {}


def _declarados(texto):
    """Tipos de primer nivel y nombres de métodos de extensión que declara un texto."""
    return set(_TIPO.findall(texto)), set(_EXTENSION.findall(texto)) if USAR_EXTENSIONES else set()


def _sin_comentarios(texto):
    texto = re.sub(r"/\*.*?\*/", "", texto, flags=re.S)
    return "\n".join(x for x in texto.splitlines() if not x.lstrip().startswith("//"))


def _textos_de_pruebas():
    """Carpeta de Pruebas/Integracion -> (texto sin comentarios de sus .cs, tipos de primer nivel que declara)."""
    if not _USOS:
        base = os.path.join(RAIZ, INTEGRACION)
        for carpeta in sorted(os.listdir(base)) if os.path.isdir(base) else []:
            partes = []
            for d, subdirs, archivos in os.walk(os.path.join(base, carpeta)):
                subdirs[:] = [x for x in subdirs if x not in ("bin", "obj")]
                for a in sorted(archivos):
                    if a.endswith(".cs"):
                        with open(os.path.join(d, a), encoding="utf-8-sig") as f:
                            partes.append(_sin_comentarios(f.read()))
            texto = "\n".join(partes)
            _USOS[carpeta] = (texto, _declarados(texto))
    return _USOS


def carpetas_que_usan(ruta):
    """Otras carpetas de Pruebas/Integracion que usan un tipo de primer nivel o un método de extensión del archivo (IT-885).

    None si no se puede decidir (declara un parámetro «this» cuyo método no se reconoce): quien llama corre todo."""
    propia = ruta[len(INTEGRACION):].split("/")[0]
    archivo = os.path.join(RAIZ, ruta)
    if not os.path.isfile(archivo):
        return set()
    with open(archivo, encoding="utf-8-sig") as f:
        texto_propio = _sin_comentarios(f.read())
    tipos, metodos = _declarados(texto_propio)
    if USAR_EXTENSIONES and _HAY_THIS.search(texto_propio) and len(_HAY_THIS.findall(texto_propio)) != len(_EXTENSION.findall(texto_propio)):
        return None
    if not tipos and not metodos:
        return set()
    usan = set()
    for c, (texto, (tipos_c, metodos_c)) in _textos_de_pruebas().items():
        if c == propia:
            continue
        # Un nombre que la otra carpeta también declara (AislamientoPruebas en Core y en Fiscal) es el suyo, no un uso.
        ajenos = sorted(tipos - tipos_c)
        if ajenos and re.search(r"\b(?:" + "|".join(ajenos) + r")\b", texto):
            usan.add(c)
            continue
        llamadas = sorted(metodos - metodos_c)
        if llamadas and re.search(r"\b(?:" + "|".join(llamadas) + r")\s*(?:<[^>()]*>)?\s*\(", texto):
            usan.add(c)
    return usan


def clasificar(ruta, deps):
    """Conjunto de grupos (o {TODOS}) que pide un archivo cambiado, y el motivo."""
    if ruta.startswith(SALVAGUARDA):
        return {TODOS}, "salvaguarda"
    if ruta.endswith(".md"):
        return set(), "documento"
    if ruta.startswith(S):
        resto = ruta[len(S):].split("/")
        if resto[0] == "Modulos" and len(resto) > 2:
            return grupos_de_modulo(resto[1], deps), f"módulo {resto[1]}"
        if resto[0] == "herramientas-demo":  # nadie del servidor depende de ellas; las prueba su propio trabajo (IT-449)
            return set(), "herramientas de demostración"
        if resto[0] == "Pruebas" and len(resto) > 2 and resto[1] in ("Unitarias", "Arquitectura"):
            return set(), "corren siempre"
        if resto[0] == "Pruebas" and len(resto) > 3 and resto[1] == "Integracion" and resto[2] in GRUPO_DE_CARPETA_DE_PRUEBAS:
            if not ruta.endswith(".cs"):
                return {TODOS}, "recurso de pruebas"  # un guion o un .json puede leerlo cualquier carpeta
            usan = carpetas_que_usan(ruta)
            if usan is None:
                return {TODOS}, f"pruebas {resto[2]} con métodos de extensión que no se pueden leer"
            carpetas = {resto[2]} | usan
            if any(c not in GRUPO_DE_CARPETA_DE_PRUEBAS for c in carpetas):
                return {TODOS}, f"pruebas {resto[2]} usadas en Base u otra carpeta sin grupo"
            g = set()
            for c in carpetas:
                g |= set(GRUPO_DE_CARPETA_DE_PRUEBAS[c])
                if USAR_CONSUMIDORES:
                    g |= CONSUMIDORES_POR_TABLA.get(c, set())
            return g, f"pruebas {resto[2]}" + (" y quien las usa" if len(carpetas) > 1 else "")
        return {TODOS}, "común del servidor"
    if ruta.startswith(MIG):
        codigo = ruta[len(MIG):].split("/")[0]
        modulo = MODULO_DE_MIGRACION.get(codigo)
        if modulo is None or "/" not in ruta[len(MIG):]:
            return {TODOS}, "migración desconocida"
        return grupos_de_modulo(modulo, deps) | {"migraciones y datos"}, f"migración {codigo}"
    if ruta.startswith("refaccionarias-platform/database/"):
        return {TODOS}, "base de datos"
    return set(), "fuera del servidor"


def pide_demo(archivos, deps):
    """True si algún archivo cambiado pide el trabajo de las herramientas de demostración (IT-449)."""
    for a in archivos:
        if a.startswith(HERRAMIENTAS_DEMO) and not a.endswith(".md"):
            return True
        if TODOS in clasificar(a, deps)[0]:
            return True
    return False


def por_archivos(archivos, deps):
    elegidos, motivos = set(), {}
    for a in archivos:
        g, motivo = clasificar(a, deps)
        if g:
            motivos.setdefault(motivo, 0)
            motivos[motivo] += 1
        elegidos |= g
    if TODOS in elegidos:
        elegidos = set(NOMBRES)
    return elegidos, ", ".join(f"{m} ({n})" for m, n in sorted(motivos.items())) or "sin cambios de integración"


def por_modulo(texto, deps):
    t = (texto or "").strip()
    if t in ("", "todos", "*"):
        return set(NOMBRES), "suite completa"
    if t in NOMBRES:
        return {t}, f"grupo {t}"
    modulos = {m.lower(): m for m in set(GRUPO_DE_MODULO) | set(deps)}
    modulo = modulos.get(t.lower()) or MODULO_DE_MIGRACION.get(t.lower())
    if modulo is None:
        raise SystemExit(f"Módulo o grupo desconocido: {t!r}. Grupos: {', '.join(NOMBRES)}")
    g = grupos_de_modulo(modulo, deps)
    return (set(NOMBRES) if TODOS in g else g), f"módulo {modulo} y sus dependientes"


def main():
    p = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    m = p.add_mutually_exclusive_group(required=True)
    m.add_argument("--archivos")
    m.add_argument("--modulo")
    m.add_argument("--todos", action="store_true")
    m.add_argument("--ninguno", action="store_true")
    m.add_argument("--contadores", action="store_true", help="imprime el filtro del grupo de contadores")
    p.add_argument("--raiz", default=".")
    p.add_argument("--sin-consumidores", action="store_true", help="no agrega los consumidores por tabla (IT-422)")
    p.add_argument("--imprimir-demo", action="store_true", help="imprime true/false (¿corre el trabajo de herramientas de demostración?) en vez de la matriz")
    p.add_argument("--salida-github", action="store_true")
    a = p.parse_args()
    global USAR_CONSUMIDORES, RAIZ
    USAR_CONSUMIDORES = not a.sin_consumidores
    RAIZ = a.raiz
    if a.contadores:
        print(CONTADORES)
        return
    deps = dependencias(a.raiz)
    if a.todos:
        elegidos, motivo, demo = set(NOMBRES), "suite completa", True
    elif a.ninguno:
        elegidos, motivo, demo = set(), "solo compilación, Arquitectura y contadores", True  # push a main (IT-449)
    elif a.modulo is not None:
        elegidos, motivo = por_modulo(a.modulo, deps)
        demo = len(elegidos) == len(NOMBRES)
    else:
        f = sys.stdin if a.archivos == "-" else open(a.archivos, encoding="utf-8")
        archivos = [x.strip() for x in f if x.strip()]
        elegidos, motivo = por_archivos(archivos, deps)
        demo = pide_demo(archivos, deps)
    if a.imprimir_demo:
        print("true" if demo else "false")
        return
    matriz = [{"grupo": g, "filtro": f} for g, f in GRUPOS if g in elegidos]
    resumen = f"{len(matriz)} de {len(GRUPOS)} grupos ({motivo}): " + (", ".join(x["grupo"] for x in matriz) or "ninguno") + ("; herramientas de demostración" if demo else "")
    salida = json.dumps(matriz, ensure_ascii=False, separators=(",", ":"))
    print(salida)
    print(resumen, file=sys.stderr)
    if a.salida_github:
        with open(os.environ["GITHUB_OUTPUT"], "a", encoding="utf-8") as o:
            o.write(f"grupos={salida}\nresumen={resumen}\ndemo={str(demo).lower()}\n")


if __name__ == "__main__":
    main()
