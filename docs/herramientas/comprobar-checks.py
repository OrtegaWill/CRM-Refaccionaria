"""Respaldo de ver-pr cuando la API de trabajos da 502: lee las comprobaciones del commit exacto."""
import json
import subprocess
import sys

R = "repos/OrtegaWill/CRM-Refaccionaria"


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
    if respuesta["total_count"] > len(corridas):
        malas.append(("lista cortada", len(corridas), respuesta["total_count"]))
    if not corridas:
        malas.append(("sin comprobaciones",))
    windows = [c["conclusion"] for n, c in ultimas.items() if "indows" in n]
    # DEC-242 (IT-413): los grupos de integración que no le tocan al PR salen omitidos; contadores debe estar en verde.
    contadores = [c["conclusion"] for n, c in ultimas.items() if n.startswith("Servidor: contadores")]
    print(f"PR {numero} {pr['head']['sha'][:8]} estado={pr['mergeable_state']} borrador={pr['draft']} "
          f"nombres={len(ultimas)} windows={windows} contadores={contadores} no_verdes={malas}")
