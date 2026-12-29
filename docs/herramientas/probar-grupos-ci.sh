#!/usr/bin/env bash
# Prueba de grupos-ci.py (IT-413, DEC-242): casos fijos con resultado esperado, filtros iguales a los de main antes
# de IT-413 y una tabla con los archivos reales de los últimos pull requests fusionados.
# Uso, desde la raíz del repositorio: docs/herramientas/probar-grupos-ci.sh [número de PR a mostrar, 12 por omisión]
# Sale con 1 si un caso fijo no da lo esperado.
set -u
G=docs/herramientas/grupos-ci.py; S=refaccionarias-platform/src/backend; M=refaccionarias-platform/database/migrations
fallas=0
caso() {  # caso <id> <esperado: lista de grupos separada por coma, «TODOS» o «ninguno»> <archivo>...
  local id=$1 esperado=$2; shift 2
  local obtenido
  obtenido=$(printf '%s\n' "$@" | python3 "$G" --archivos - 2>/dev/null | python3 -c 'import json,sys; g=[x["grupo"] for x in json.load(sys.stdin)]; print("TODOS" if len(g)==18 else (",".join(g) or "ninguno"))')
  if [ "$obtenido" = "$esperado" ]; then echo "pasa  $id: $obtenido"; else echo "FALLA $id: esperado «${esperado}», obtenido «${obtenido}»"; fallas=$((fallas+1)); fi
}
# IT-535: Reportes consume Compras (Reportes.Api y Reportes.Aplicacion referencian Compras.Contratos), así que Compras corre también «reportes».
caso C1-compras "compras y red,reportes" $S/Modulos/Compras/Compras.Aplicacion/X.cs $S/Pruebas/Integracion/Compras/XPruebas.cs
caso C2-core TODOS $S/Modulos/Core/Core.Contratos/X.cs
caso C2-compartido TODOS $S/Compartido/X.cs
caso C2-anfitrion TODOS $S/Anfitrion.Sucursal/Program.cs
caso C2-solucion TODOS $S/Plataforma.sln
caso C2-paquetes TODOS $S/Directory.Packages.props
caso C2-github TODOS .github/workflows/frontend.yml
caso C2-instalador TODOS refaccionarias-platform/instalador/linux/instalar.sh
caso C2-guion TODOS docs/herramientas/grupos-ci.py
caso C2-base-de-pruebas TODOS $S/Pruebas/Integracion/Base/FabricaAnfitrion.cs
caso C2-migracion-core TODOS $M/core/V099__x.sql
caso C3-ventas "ventas,caja,reportes,fiscal,taller,verificacion" $S/Modulos/Ventas/Ventas.Api/X.cs
caso C3-caja "caja,reportes" $S/Modulos/Caja/Caja.Api/X.cs
# IT-581: Reportes consume Taller (Reportes.Aplicacion referencia Taller.Contratos), así que Taller corre también «reportes».
caso C3-taller "reportes,taller" $S/Modulos/Taller/Taller.Api/X.cs
# IT-579: Taller tiene su grupo; sus pruebas y su migración lo seleccionan, y lo que no es Taller sigue en «modulos».
caso IT579-pruebas-taller "taller" $S/Pruebas/Integracion/Taller/XPruebas.cs
caso IT579-migracion-taller "migraciones y datos,reportes,taller" $M/tal/V010__x.sql
caso IT579-pruebas-crm "modulos" $S/Pruebas/Integracion/Crm/XPruebas.cs
# IT-579: «verificar-datos» sigue corriendo con cambios de Inventarios, Finanzas o Ventas.
caso IT579-verificacion-inventarios "ventas,caja,inventarios,compras y red,reportes,fiscal,automotriz y terceros,taller,verificacion" $S/Modulos/Inventarios/Inventarios.Api/X.cs
# IT-587: Finanzas solo llega a Compras (Inventarios no depende de Finanzas).
caso IT579-verificacion-finanzas "ventas,caja,finanzas,compras y red,reportes,fiscal,taller,verificacion" $S/Modulos/Finanzas/Finanzas.Api/X.cs
caso IT579-verificacion-migracion-ventas "migraciones y datos,ventas,caja,reportes,fiscal,taller,verificacion" $M/ven/V010__x.sql
caso IT579-pruebas-verificacion "verificacion" $S/Pruebas/Integracion/Verificacion/XPruebas.cs
caso C3-migracion-compras "migraciones y datos,compras y red,reportes" $M/com/V010__x.sql
caso C4-desconocido TODOS $S/otra-carpeta/x.json
caso C4-pruebas-nueva-carpeta TODOS $S/Pruebas/Integracion/Nueva/XPruebas.cs
caso solo-pruebas-caja "caja" $S/Pruebas/Integracion/Caja/XPruebas.cs
caso solo-pruebas-core "core a-c,core d-p,core r-z" $S/Pruebas/Integracion/Core/XPruebas.cs
caso D5-herramientas-sin-grupos ninguno $S/herramientas-demo/GeneradorDemo/Generador.cs
caso unitarias-y-arquitectura ninguno $S/Pruebas/Unitarias/X.cs $S/Pruebas/Arquitectura/X.cs
caso documentos ninguno $S/Modulos/Caja/LEEME.md docs/estado.md refaccionarias-platform/src/frontend/x.ts
# IT-422 (P2): consumidores por tabla. Sin la regla, el primer caso daría solo «sincronizacion» (PR 259).
caso P2-syn-modulo "sincronizacion sucursal,sincronizacion central,transversales" $S/Modulos/Sincronizacion/Sincronizacion.Aplicacion/X.cs
caso P2-syn-pruebas "sincronizacion sucursal,sincronizacion central,transversales" $S/Pruebas/Integracion/Sincronizacion/Central/XPruebas.cs
caso P2-syn-migracion "sincronizacion sucursal,sincronizacion central,transversales,migraciones y datos" $M/syn/V010__x.sql
caso P2-hoja-sin-consumidores "caja,reportes" $S/Modulos/Caja/Caja.Api/X.cs
caso P2-pruebas-hoja-sin-consumidores "automotriz y terceros" $S/Pruebas/Integracion/Terceros/XPruebas.cs
n=$(python3 "$G" --modulo Sincronizacion 2>/dev/null | python3 -c 'import json,sys; print(",".join(x["grupo"] for x in json.load(sys.stdin)))')
[ "$n" = "sincronizacion sucursal,sincronizacion central,transversales" ] && echo "pasa  P2-manual Sincronizacion: $n" || { echo "FALLA P2-manual Sincronizacion: $n"; fallas=$((fallas+1)); }
n=$(python3 "$G" --sin-consumidores --archivos - <<<"$S/Modulos/Sincronizacion/X.cs" 2>/dev/null | python3 -c 'import json,sys; print(",".join(x["grupo"] for x in json.load(sys.stdin)))')
[ "$n" = "sincronizacion sucursal,sincronizacion central" ] && echo "pasa  P2-sin-consumidores: $n" || { echo "FALLA P2-sin-consumidores: $n"; fallas=$((fallas+1)); }
# IT-587: Inventarios está repartido en dos grupos; un cambio en el módulo o en sus pruebas corre los dos.
caso IT587-pruebas-inventarios "inventarios,compras y red,verificacion" $S/Pruebas/Integracion/Inventarios/XPruebas.cs
caso IT587-pruebas-compras "compras y red" $S/Pruebas/Integracion/Compras/XPruebas.cs
# IT-885: contratos compartidos corren todo; un módulo hoja no arrastra a los que no dependen de él.
caso IT885-build-props TODOS $S/Directory.Build.props
caso IT885-core-contratos TODOS $S/Modulos/Core/Core.Contratos/Eventos/X.cs
caso IT885-syn-sin-fiscal-ni-taller "sincronizacion sucursal,sincronizacion central,transversales" $S/Modulos/Sincronizacion/Sincronizacion.Api/X.cs
caso IT885-crm-hoja "modulos" $S/Modulos/Crm/Crm.Api/X.cs
caso IT885-fiscal-hoja "fiscal" $S/Modulos/Fiscal/Fiscal.Api/X.cs
# IT-885: un escenario o una clase base de Pruebas/Integracion/<Carpeta> corre también el grupo de cada carpeta que lo
# usa (antes, EscenarioVentas solo corría «ventas» aunque lo usan Caja, Fiscal, Reportes...). Repositorio de juguete.
J=$(mktemp -d "${TMPDIR:-/tmp}/grupos-ci-XXXXXX"); P=$J/$S/Pruebas/Integracion
mkdir -p $P/Ventas $P/Caja $P/Fiscal $P/Reportes $P/Base $P/Migraciones/Guiones
printf 'namespace X.Ventas;\n\npublic sealed class EscenarioVentas\n{\n    private sealed class Interna { }\n}\n' > $P/Ventas/EscenarioVentas.cs
printf 'namespace X.Ventas;\n\npublic class CobroPruebas { }\n' > $P/Ventas/CobroPruebas.cs
printf 'namespace X.Caja;\n\npublic class UsoPruebas { private readonly EscenarioVentas e = new(); }\n' > $P/Caja/UsoPruebas.cs
printf 'namespace X.Fiscal;\n\n// EscenarioVentas se menciona solo en un comentario.\npublic class CobroPruebas { Interna? i; }\n' > $P/Fiscal/CobroPruebas.cs
printf 'namespace X.Reportes;\n\n/* EscenarioVentas */\npublic class RPruebas { }\n' > $P/Reportes/RPruebas.cs
printf 'namespace X.Base;\n\npublic class Arnes { }\n' > $P/Base/Arnes.cs
printf 'namespace X.Migraciones;\n\npublic record CasoDeMigracion;\n' > $P/Migraciones/CasoDeMigracion.cs
printf 'namespace X.Caja;\n\npublic class ConArnesPruebas : Arnes { CasoDeMigracion? c; }\n' > $P/Caja/ConArnesPruebas.cs
printf 'select 1;\n' > $P/Migraciones/Guiones/0001.sql
# Escenario por método de extensión: Reportes lo llama «e.GerenteOpAsync(...)» sin escribir el nombre de su clase.
mkdir -p $P/Crm
printf 'namespace X.Crm;\n\npublic static class EscenarioOportunidades\n{\n    public static Task<string> GerenteOpAsync(\n        this Sesion e, int n) => Task.FromResult("");\n}\n' > $P/Crm/OportunidadesEscenario.cs
printf 'namespace X.Reportes;\n\npublic class CrmPruebas { async Task A(Sesion e) { await e.GerenteOpAsync(1); } }\n' > $P/Reportes/CrmPruebas.cs
printf 'namespace X.Fiscal;\n\npublic static class Propio { public static Task VendedorOpAsync(this Sesion e) => Task.CompletedTask; }\n' > $P/Fiscal/Propio.cs
printf 'namespace X.Crm;\n\npublic static class Otro { public static Task VendedorOpAsync(this Sesion e) => Task.CompletedTask; }\n' > $P/Crm/Otro.cs
printf 'namespace X.Fiscal;\n\npublic class UsoPropio { async Task A(Sesion e) { await e.VendedorOpAsync(); } }\n' > $P/Fiscal/UsoPropio.cs
juguete() {  # juguete <id> <esperado> <archivo relativo a Pruebas/Integracion>
  local obtenido
  obtenido=$(echo "$S/Pruebas/Integracion/$3" | python3 "$G" --raiz "$J" --archivos - 2>/dev/null | python3 -c 'import json,sys; g=[x["grupo"] for x in json.load(sys.stdin)]; print("TODOS" if len(g)==18 else (",".join(g) or "ninguno"))')
  [ "$obtenido" = "$2" ] && echo "pasa  $1: $obtenido" || { echo "FALLA $1: esperado «${2}», obtenido «${obtenido}»"; fallas=$((fallas+1)); }
}
juguete IT885-escenario-usado "ventas,caja,verificacion" Ventas/EscenarioVentas.cs
juguete IT885-nombre-propio-no-es-uso "ventas,verificacion" Ventas/CobroPruebas.cs
juguete IT885-borrado-solo-su-carpeta "ventas,verificacion" Ventas/Borrado.cs
juguete IT885-usado-por-migraciones "migraciones y datos,caja" Migraciones/CasoDeMigracion.cs
juguete IT885-base TODOS Base/Arnes.cs
juguete IT885-recurso-no-cs TODOS Migraciones/Guiones/0001.sql
juguete IT885-extension-usada "reportes,modulos" Crm/OportunidadesEscenario.cs
juguete IT885-extension-propia-no-es-uso "modulos" Crm/Otro.cs
rm -rf "$J"
# Y en el repositorio real: un cambio en EscenarioVentas corre al menos lo de quienes lo usan.
r=$(echo "$S/Pruebas/Integracion/Ventas/EscenarioVentas.cs" | python3 "$G" --archivos - 2>/dev/null | python3 -c 'import json,sys; g={x["grupo"] for x in json.load(sys.stdin)}; print("si" if {"ventas","caja","fiscal","reportes","taller"} <= g else sorted(g))')
[ "$r" = "si" ] && echo "pasa  IT885-escenario-real" || { echo "FALLA IT885-escenario-real: $r"; fallas=$((fallas+1)); }
# Escenarios reales por método de extensión: SegundaSucursal (Core, Ventas, Taller; también Base → todos),
# OportunidadesEscenario (Reportes) y EscenarioAutomotriz (Ventas).
for m in "Finanzas/SegundaSucursal.cs|core a-c,core d-p,core r-z,ventas,taller" "Crm/OportunidadesEscenario.cs|reportes" "Automotriz/EscenarioAutomotriz.cs|ventas"; do
  r=$(echo "$S/Pruebas/Integracion/${m%%|*}" | python3 "$G" --archivos - 2>/dev/null | python3 -c 'import json,sys; g={x["grupo"] for x in json.load(sys.stdin)}; print("si" if set(sys.argv[1].split(",")) <= g else sorted(g))' "${m##*|}")
  [ "$r" = "si" ] && echo "pasa  IT885-extension-real ${m%%|*}" || { echo "FALLA IT885-extension-real ${m%%|*}: $r"; fallas=$((fallas+1)); }
done
# DEC-242: el grupo de contadores sigue disponible e intacto.
python3 "$G" --contadores | grep -q "Integracion.Datos.CuentasDeBaseDeDatosPruebas." && echo "pasa  DEC-242 contadores" || { echo "FALLA DEC-242 contadores"; fallas=$((fallas+1)); }
for m in "todos|18" "|18" "Taller|2" "tal|2" "taller|1" "Compras|2" "pos|2" "caja|1" "Catalogo|11" "Sincronizacion|3" "syn|3" "sincronizacion central|1"; do
  n=$(python3 "$G" --modulo "${m%%|*}" 2>/dev/null | python3 -c 'import json,sys; print(len(json.load(sys.stdin)))')
  [ "$n" = "${m##*|}" ] && echo "pasa  C7-manual «${m%%|*}»: $n grupos" || { echo "FALLA C7-manual «${m%%|*}»: $n"; fallas=$((fallas+1)); }
done
python3 "$G" --modulo Inexistente >/dev/null 2>&1 && { echo "FALLA C7-manual desconocido no falla"; fallas=$((fallas+1)); } || echo "pasa  C7-manual desconocido: falla"
[ "$(python3 "$G" --ninguno 2>/dev/null)" = "[]" ] && echo "pasa  C7-push: ningún grupo" || { echo "FALLA C7-push"; fallas=$((fallas+1)); }
# IT-1127: lista propia (L4) de las clases de Central que corren con «sincronizacion sucursal».
SYN_CENTRAL_CON_SUCURSAL="LineaBase LineaBaseAlAdoptar LineaBaseCatalogoEInventarios LineaBaseDeCaja LineaBaseDeCompras
LineaBaseDeCrm LineaBaseDeFinanzas LineaBaseDeFiscal LineaBaseDeTaller LineaBaseDeTerceros LineaBaseDeTipoDeUnidad
LineaBaseDeVentas AplicacionDeCaja AplicacionDeCompras AplicacionDeCrm AplicacionDeFinanzas AplicacionDeFiscal
AplicacionDeTaller AplicacionDeTerceros"
# C8: los filtros son los 14 de backend.yml antes de IT-413 (commit a004d30c); el único cambio es IT-579, que saca
# «taller» y «verificacion» de «modulos». Se leen sin PyYAML (no viene en la Mac).
python3 -c '
import importlib.util, re, subprocess, sys
s = importlib.util.spec_from_file_location("g", sys.argv[1]); g = importlib.util.module_from_spec(s); s.loader.exec_module(g)
y = subprocess.check_output(["git", "show", "a004d30c:.github/workflows/backend.yml"], text=True)
antes = re.findall(r"- grupo: (.+)\n +filtro: \"(.*)\"", y)
i = [n for n, _ in antes].index("modulos")
antes[i:i+1] = [("taller", "FullyQualifiedName~Integracion.Taller."), ("verificacion", "FullyQualifiedName~Integracion.Verificacion."),
               ("modulos", antes[i][1] + "&FullyQualifiedName!~Integracion.Taller.&FullyQualifiedName!~Integracion.Verificacion.")]
i = [n for n, _ in antes].index("inventario y compras")
red = ["Integracion.Inventarios.%sPruebas." % c for c in ["CierreRed", "RecepcionRed", "SolicitudesRed", "SolicitudesSinRespuesta", "SucursalesRed", "TraspasosRed"]]
antes[i:i+1] = [("inventarios", "FullyQualifiedName~Integracion.Inventarios." + "".join("&FullyQualifiedName!~" + c for c in red)),
               ("compras y red", "FullyQualifiedName~Integracion.Compras." + "".join("|FullyQualifiedName~" + c for c in red))]
i = [n for n, _ in antes].index("sincronizacion")
central = "Integracion.Sincronizacion.Central."
con_sucursal = [central + c + "Pruebas." for c in sys.argv[2].split()]
antes[i:i+1] = [("sincronizacion sucursal", antes[i][1] + "&FullyQualifiedName!~" + central + "".join("|FullyQualifiedName~" + c for c in con_sucursal)),
               ("sincronizacion central", "FullyQualifiedName~" + central + "".join("&FullyQualifiedName!~" + c for c in con_sucursal))]
sys.exit(0 if antes == g.GRUPOS else 1)' "$G" "$SYN_CENTRAL_CON_SUCURSAL" && echo "pasa  C8: filtros iguales a los de antes de IT-413; «taller» y «verificacion» salen de «modulos»; «inventario y compras» y «sincronizacion» van en dos" || { echo "FALLA C8: los filtros cambiaron"; fallas=$((fallas+1)); }
# IT-579: la suma de los grupos cubre cada clase de integración (leída del código) una sola vez, y el grupo que la corre
# es el que selecciona un cambio en su carpeta. Evalúa los filtros como «dotnet test»: «|» une, «&» cruza, ~ y !~.
python3 - "$G" "$S/Pruebas/Integracion" <<'PY' || fallas=$((fallas+1))
import collections, importlib.util, pathlib, re, sys
s = importlib.util.spec_from_file_location("g", sys.argv[1]); g = importlib.util.module_from_spec(s); s.loader.exec_module(g)
def termino(t, nombre):
    propiedad, op, valor = re.fullmatch(r"(FullyQualifiedName)(!?~)(.+)", t).groups()
    return (valor in nombre) == (op == "~")
def cumple(filtro, nombre):
    return any(all(termino(t, nombre) for t in parte.split("&")) for parte in filtro.split("|"))
raiz = pathlib.Path(sys.argv[2]); clases = {}
for f in sorted(raiz.rglob("*.cs")):
    rel = f.relative_to(raiz)
    if {"bin", "obj"} & set(rel.parts):
        continue
    texto = f.read_text(encoding="utf-8-sig")
    ns = re.search(r"^namespace\s+([\w.]+)", texto, re.M)
    for c in re.findall(r"^(?:(?:public|internal|sealed|abstract|static|partial)\s+)*(?:class|record)\s+(\w+)", texto, re.M):
        clases.setdefault(f"{ns.group(1)}.{c}" if ns else c, [rel.parts[0], False])
        if re.search(r"^\s*\[(?:Fact|Theory)\b", texto, re.M):
            clases[f"{ns.group(1)}.{c}" if ns else c][1] = True
mal, cuenta = [], collections.Counter()
for nombre, (carpeta, con_pruebas) in sorted(clases.items()):
    en = [n for n, filtro in g.GRUPOS if cumple(filtro, nombre + ".Prueba")]
    esperados = g.GRUPO_DE_CARPETA_DE_PRUEBAS.get(carpeta)  # sin carpeta declarada, un cambio corre todos
    if len(en) != 1:
        mal.append(f"{nombre}: la corren {len(en)} grupos {en}")
    elif esperados and en[0] not in esperados:
        mal.append(f"{nombre}: la corre «{en[0]}», pero un cambio en {carpeta}/ selecciona {esperados}")
    elif con_pruebas:
        cuenta[en[0]] += 1
vacios = [n for n, _ in g.GRUPOS if not cuenta[n]]
if mal or vacios or not clases:
    print("FALLA IT579-cobertura:", *mal[:20], f"grupos sin clases: {vacios}" if vacios else "", sep="\n  ")
    sys.exit(1)
print(f"pasa  IT579-cobertura: {len(clases)} clases, cada una en un solo grupo; archivos con pruebas por clase: "
      + ", ".join(f"{n} {cuenta[n]}" for n, _ in g.GRUPOS))
PY
# IT-1127: cada archivo con clases de Pruebas/Integracion/Sincronizacion va en una y solo una de las dos mitades, y en la
# que dice la lista de arriba (la raíz y esas clases, «sucursal»; el resto de Central, «central»).
python3 - "$G" "$S/Pruebas/Integracion/Sincronizacion" "$SYN_CENTRAL_CON_SUCURSAL" <<'PY' || fallas=$((fallas+1))
import importlib.util, pathlib, re, sys
s = importlib.util.spec_from_file_location("g", sys.argv[1]); g = importlib.util.module_from_spec(s); s.loader.exec_module(g)
def cumple(filtro, nombre):
    def termino(t):
        op, valor = re.fullmatch(r"FullyQualifiedName(!?~)(.+)", t).groups()
        return (valor in nombre) == (op == "~")
    return any(all(termino(t) for t in parte.split("&")) for parte in filtro.split("|"))
raiz = pathlib.Path(sys.argv[2]); pendientes = {c + "Pruebas" for c in sys.argv[3].split()}
mitades = {n: f for n, f in g.GRUPOS if n.startswith("sincronizacion")}
mal, cuenta = [], {n: 0 for n in mitades}
if sorted(mitades) != ["sincronizacion central", "sincronizacion sucursal"]:
    mal.append(f"mitades: {sorted(mitades)}")
for f in sorted(raiz.rglob("*.cs")):
    rel = f.relative_to(raiz)
    if {"bin", "obj"} & set(rel.parts):
        continue
    texto = f.read_text(encoding="utf-8-sig")
    ns = re.search(r"^namespace\s+([\w.]+)", texto, re.M).group(1)
    casos = len(re.findall(r"^\s*\[(?:Fact\b|InlineData\b|MemberData\b)", texto, re.M))
    for i, c in enumerate(re.findall(r"^(?:(?:public|internal|sealed|abstract|static|partial)\s+)*(?:class|record)\s+(\w+)", texto, re.M)):
        esperado = "sincronizacion sucursal" if len(rel.parts) == 1 or c in pendientes else "sincronizacion central"
        pendientes.discard(c)
        en = [n for n, filtro in mitades.items() if cumple(filtro, f"{ns}.{c}.Prueba")]
        if en != [esperado]:
            mal.append(f"{rel.as_posix()} ({c}): la corren {en}, se esperaba «{esperado}»")
        elif i == 0:
            cuenta[esperado] += casos
if pendientes:
    mal.append(f"clases de la lista que ya no existen: {sorted(pendientes)}")
if mal or not all(cuenta.values()):
    print("FALLA IT1127-reparto:", *mal[:20], f"casos: {cuenta}", sep="\n  ")
    sys.exit(1)
print(f"pasa  IT1127-reparto: unión completa y sin solapes; casos por mitad: {cuenta}")
PY
# IT-449: la salida «demo» decide el trabajo de las herramientas de demostración.
demo() {  # demo <id> <esperado true|false> <archivo>...
  local id=$1 esperado=$2; shift 2
  local obtenido; obtenido=$(printf '%s\n' "$@" | python3 "$G" --archivos - --imprimir-demo 2>/dev/null)
  [ "$obtenido" = "$esperado" ] && echo "pasa  $id: demo=$obtenido" || { echo "FALLA $id: esperado «${esperado}», obtenido «${obtenido}»"; fallas=$((fallas+1)); }
}
demo D1-herramientas true $S/herramientas-demo/GeneradorDemo/Generador.cs
demo D1-pruebas-herramientas true $S/herramientas-demo/PreparadorDemo.Pruebas/XPruebas.cs
demo D2-solucion true $S/Plataforma.sln
demo D2-core true $S/Modulos/Core/Core.Contratos/X.cs
demo D2-workflow true .github/workflows/backend.yml
demo D3-hoja-caja false $S/Modulos/Caja/Caja.Api/X.cs
demo D3-documento-de-herramientas false $S/herramientas-demo/LEEME.md
demo D3-documentos false docs/estado.md
demo D3-unitarias false $S/Pruebas/Unitarias/X.cs
for m in "--ninguno|true" "--todos|true" "--modulo Caja|false" "--modulo todos|true"; do
  n=$(python3 "$G" ${m%%|*} --imprimir-demo 2>/dev/null)
  [ "$n" = "${m##*|}" ] && echo "pasa  D4 «${m%%|*}»: demo=$n" || { echo "FALLA D4 «${m%%|*}»: $n"; fallas=$((fallas+1)); }
done
echo
echo "| PR | Rama | Archivos | Grupos que corre |"
echo "|---|---|---|---|"
for c in $(git log --merges --first-parent --format=%H -n "${1:-12}" a004d30c --grep '^Merge pull request'); do
  pr=$(git log -1 --format=%s "$c" | grep -oE '#[0-9]+'); rama=$(git log -1 --format=%s "$c" | sed -E 's|.*/iter/||; s|.*from [^/]*/||')
  n=$(git diff --name-only "$c^1...$c^2" | wc -l)
  r=$(git diff --name-only "$c^1...$c^2" | python3 "$G" --archivos - 2>&1 >/dev/null)
  echo "| $pr | $rama | $n | $r |"
done
echo
[ "$fallas" -eq 0 ] && echo "TODO PASA" || { echo "$fallas FALLAS"; exit 1; }
