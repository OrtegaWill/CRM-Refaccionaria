"""Respaldo de ver-pr cuando la API de trabajos da 502: lee las comprobaciones del commit exacto."""
import json
import subprocess
import sys

R = "repos/OrtegaWill/CRM-Refaccionaria"

# IT-1356 (y la exigencia de Linux del instalador): lo que debe estar en «success», por nombre exacto, cuando el commit tiene comprobaciones de
# esos flujos (instalador.yml e instalador-demo.yml). Windows se exige también con el PR en borrador (decisión del coordinador, 2026-12-30):
# falla cerrado, y la línea ya imprime borrador=. Un test lee los dos flujos y avisa si cambian los nombres o la matriz [powershell, pwsh].
FILTRO_INSTALADOR = "Filtro: ¿el PR toca el instalador?"
EXIGIDOS = {
    "instalador": [
        "Linux: instalar, reinstalar, actualizar, respaldar (MySQL instalar)",
        "Linux: instalar, reinstalar, actualizar, respaldar (MySQL instalar, Ubuntu 24.04)",
        "Linux: instalar, reinstalar, actualizar, respaldar (MySQL existente)",
        "Linux: instalar, reinstalar, actualizar, respaldar (MySQL existente, Ubuntu 24.04)",
        "Windows: instalar, reinstalar, actualizar (powershell)",
        "Windows: instalar, reinstalar, actualizar (pwsh)",
    ],
    "instalador-demo": [
        "Linux: instalación DEMO de punta a punta",
        "Windows: instalación DEMO de punta a punta (powershell)",
        "Windows: instalación DEMO de punta a punta (pwsh)",
    ],
}


def exigidos_que_faltan(corridas):
    """Nombres exigidos sin ninguno en verde dentro de una corrida sin cancelados del mismo commit.

    Un flujo cuenta si el commit tiene alguna comprobación con uno de sus nombres (omitida incluida). Un verde de una corrida que tiene algún
    cancelado no prueba nada (la matriz pudo quedarse sin expandir). Excepción DEC-321: si el filtro del instalador pasó y todo lo del flujo
    salió omitido, el PR no toca el instalador y no hay nada que exigir.
    """
    con_cancelados = {c["check_suite"]["id"] for c in corridas if c["conclusion"] == "cancelled"}
    filtro_ok = any(c["name"] == FILTRO_INSTALADOR and c["conclusion"] == "success" for c in corridas)
    faltan = []
    for nombres in EXIGIDOS.values():
        propias = [c for c in corridas if c["name"] in nombres]
        if not propias:
            continue
        if filtro_ok and all(c["conclusion"] == "skipped" for c in propias):
            continue
        for n in nombres:
            if not any(c["name"] == n and c["conclusion"] == "success" and c["check_suite"]["id"] not in con_cancelados for c in corridas):
                faltan.append(n)
    return faltan



def api(ruta):
    return json.loads(subprocess.run(["gh", "api", ruta], check=True, capture_output=True, text=True).stdout)


for numero in sys.argv[1:]:
    pr = api(f"{R}/pulls/{numero}")
    respuesta = api(f"{R}/commits/{pr['head']['sha']}/check-runs?per_page=100")
    corridas = respuesta["check_runs"]
    ultimas = {}
    for c in sorted(corridas, key=lambda c: c["started_at"] or ""):
        if c["conclusion"] != "cancelled":
            ultimas[c["name"]] = c
    # IT-1291: la corrida de «listo» (IT-421) omite Linux con los nombres del borrador; esos omitidos no prueban nada.
    listo = {c["check_suite"]["id"] for c in corridas
             if c["name"].startswith("Servidor: elegir grupos") and c["conclusion"] == "skipped"}
    utiles = [c for c in corridas if not (c["conclusion"] == "skipped" and c["check_suite"]["id"] in listo)]
    finales = {c["name"]: c for c in sorted(utiles, key=lambda c: c["started_at"] or "")}
    # Rojo o en curso cuenta aunque otra corrida del mismo commit pasara; cancelado, solo si es el último de su
    # nombre (una matriz cancelada sin expandir se repite con otro nombre).
    malas = [c for c in utiles if c["conclusion"] not in ("success", "skipped", "cancelled")]
    malas += [c for n, c in finales.items() if c["conclusion"] == "cancelled" and "${{" not in n]
    malas = list(dict.fromkeys((c["name"][:50], c["status"], c["conclusion"]) for c in malas))
    if any(c["name"].startswith("Servidor") for c in corridas) and not any(
            c["name"].startswith("Servidor: contadores") and c["conclusion"] == "success" for c in corridas):
        malas.append(("Servidor: contadores", "sin ninguno en verde"))
    for n in exigidos_que_faltan(corridas):
        malas.append((n[:50], "sin ninguno en verde"))
    if respuesta["total_count"] > len(corridas):
        malas.append(("lista cortada", len(corridas), respuesta["total_count"]))
    if not corridas:
        malas.append(("sin comprobaciones",))
    windows = [c["conclusion"] for n, c in ultimas.items() if "indows" in n]
    # DEC-242 (IT-413): los grupos de integración que no le tocan al PR salen omitidos; contadores debe estar en verde.
    contadores = [c["conclusion"] for n, c in ultimas.items() if n.startswith("Servidor: contadores")]
    print(f"PR {numero} {pr['head']['sha'][:8]} estado={pr['mergeable_state']} borrador={pr['draft']} "
          f"nombres={len(ultimas)} windows={windows} contadores={contadores} no_verdes={malas}")
