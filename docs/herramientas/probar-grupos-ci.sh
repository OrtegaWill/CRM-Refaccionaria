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
  obtenido=$(printf '%s\n' "$@" | python3 "$G" --archivos - 2>/dev/null | python3 -c 'import json,sys; g=[x["grupo"] for x in json.load(sys.stdin)]; print("TODOS" if len(g)==14 else (",".join(g) or "ninguno"))')
  if [ "$obtenido" = "$esperado" ]; then echo "pasa  $id: $obtenido"; else echo "FALLA $id: esperado «${esperado}», obtenido «${obtenido}»"; fallas=$((fallas+1)); fi
}
# IT-535: Reportes consume Compras (Reportes.Api y Reportes.Aplicacion referencian Compras.Contratos), así que Compras corre también «reportes».
caso C1-compras "inventario y compras,reportes" $S/Modulos/Compras/Compras.Aplicacion/X.cs $S/Pruebas/Integracion/Compras/XPruebas.cs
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
caso C3-ventas "ventas,caja,reportes,fiscal,modulos" $S/Modulos/Ventas/Ventas.Api/X.cs
caso C3-caja "caja,reportes" $S/Modulos/Caja/Caja.Api/X.cs
caso C3-taller "modulos" $S/Modulos/Taller/Taller.Api/X.cs
caso C3-migracion-compras "migraciones y datos,inventario y compras,reportes" $M/com/V010__x.sql
caso C4-desconocido TODOS $S/otra-carpeta/x.json
caso C4-pruebas-nueva-carpeta TODOS $S/Pruebas/Integracion/Nueva/XPruebas.cs
caso solo-pruebas-caja "caja" $S/Pruebas/Integracion/Caja/XPruebas.cs
caso solo-pruebas-core "core a-c,core d-p,core r-z" $S/Pruebas/Integracion/Core/XPruebas.cs
caso D5-herramientas-sin-grupos ninguno $S/herramientas-demo/GeneradorDemo/Generador.cs
caso unitarias-y-arquitectura ninguno $S/Pruebas/Unitarias/X.cs $S/Pruebas/Arquitectura/X.cs
caso documentos ninguno $S/Modulos/Caja/LEEME.md docs/estado.md refaccionarias-platform/src/frontend/x.ts
# IT-422 (P2): consumidores por tabla. Sin la regla, el primer caso daría solo «sincronizacion» (PR 259).
caso P2-syn-modulo "sincronizacion,transversales" $S/Modulos/Sincronizacion/Sincronizacion.Aplicacion/X.cs
caso P2-syn-pruebas "sincronizacion,transversales" $S/Pruebas/Integracion/Sincronizacion/Central/XPruebas.cs
caso P2-syn-migracion "sincronizacion,transversales,migraciones y datos" $M/syn/V010__x.sql
caso P2-hoja-sin-consumidores "caja,reportes" $S/Modulos/Caja/Caja.Api/X.cs
caso P2-pruebas-hoja-sin-consumidores "automotriz y terceros" $S/Pruebas/Integracion/Terceros/XPruebas.cs
n=$(python3 "$G" --modulo Sincronizacion 2>/dev/null | python3 -c 'import json,sys; print(",".join(x["grupo"] for x in json.load(sys.stdin)))')
[ "$n" = "sincronizacion,transversales" ] && echo "pasa  P2-manual Sincronizacion: $n" || { echo "FALLA P2-manual Sincronizacion: $n"; fallas=$((fallas+1)); }
n=$(python3 "$G" --sin-consumidores --archivos - <<<"$S/Modulos/Sincronizacion/X.cs" 2>/dev/null | python3 -c 'import json,sys; print(",".join(x["grupo"] for x in json.load(sys.stdin)))')
[ "$n" = "sincronizacion" ] && echo "pasa  P2-sin-consumidores: $n" || { echo "FALLA P2-sin-consumidores: $n"; fallas=$((fallas+1)); }
# DEC-242: el grupo de contadores sigue disponible e intacto.
python3 "$G" --contadores | grep -q "Integracion.Datos.CuentasDeBaseDeDatosPruebas." && echo "pasa  DEC-242 contadores" || { echo "FALLA DEC-242 contadores"; fallas=$((fallas+1)); }
for m in "todos|14" "|14" "Compras|2" "pos|2" "caja|1" "Catalogo|8" "Sincronizacion|2"; do
  n=$(python3 "$G" --modulo "${m%%|*}" 2>/dev/null | python3 -c 'import json,sys; print(len(json.load(sys.stdin)))')
  [ "$n" = "${m##*|}" ] && echo "pasa  C7-manual «${m%%|*}»: $n grupos" || { echo "FALLA C7-manual «${m%%|*}»: $n"; fallas=$((fallas+1)); }
done
python3 "$G" --modulo Inexistente >/dev/null 2>&1 && { echo "FALLA C7-manual desconocido no falla"; fallas=$((fallas+1)); } || echo "pasa  C7-manual desconocido: falla"
[ "$(python3 "$G" --ninguno 2>/dev/null)" = "[]" ] && echo "pasa  C7-push: ningún grupo" || { echo "FALLA C7-push"; fallas=$((fallas+1)); }
# C8: los filtros de los 14 grupos son los de backend.yml antes de IT-413 (commit a004d30c).
python3 -c '
import importlib.util, subprocess, sys, yaml
s = importlib.util.spec_from_file_location("g", sys.argv[1]); g = importlib.util.module_from_spec(s); s.loader.exec_module(g)
y = yaml.safe_load(subprocess.check_output(["git", "show", "a004d30c:.github/workflows/backend.yml"]))
antes = [(x["grupo"], x["filtro"]) for x in y["jobs"]["integracion"]["strategy"]["matrix"]["include"]]
sys.exit(0 if antes == g.GRUPOS else 1)' "$G" && echo "pasa  C8: los 14 filtros son idénticos a los de main" || { echo "FALLA C8: los filtros cambiaron"; fallas=$((fallas+1)); }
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
