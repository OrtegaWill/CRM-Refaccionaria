"""Respaldo de ver-pr cuando la API de trabajos da 502: lee las comprobaciones del commit exacto."""
import json
import subprocess
import sys

R = "repos/OrtegaWill/CRM-Refaccionaria"


def api(ruta):
    return json.loads(subprocess.run(["gh", "api", ruta], check=True, capture_output=True, text=True).stdout)


for numero in sys.argv[1:]:
    pr = api(f"{R}/pulls/{numero}")
    corridas = api(f"{R}/commits/{pr['head']['sha']}/check-runs?per_page=100")["check_runs"]
    ultimas = {}
    for c in sorted(corridas, key=lambda c: c["started_at"] or ""):
        if c["conclusion"] != "cancelled":
            ultimas[c["name"]] = c
    malas = [(n[:50], c["status"], c["conclusion"]) for n, c in ultimas.items()
             if c["conclusion"] not in ("success", "skipped")] if ultimas else [("sin comprobaciones",)]
    windows = [c["conclusion"] for n, c in ultimas.items() if "indows" in n]
    # DEC-242 (IT-413): los grupos de integración que no le tocan al PR salen omitidos; contadores debe estar en verde.
    contadores = [c["conclusion"] for n, c in ultimas.items() if n.startswith("Servidor: contadores")]
    print(f"PR {numero} {pr['head']['sha'][:8]} estado={pr['mergeable_state']} borrador={pr['draft']} "
          f"nombres={len(ultimas)} windows={windows} contadores={contadores} no_verdes={malas}")
