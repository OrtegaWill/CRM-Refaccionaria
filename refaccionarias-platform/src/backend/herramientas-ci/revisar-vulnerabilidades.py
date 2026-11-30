#!/usr/bin/env python3
"""Falla si la salida de `dotnet list package --vulnerable --include-transitive --format json` reporta algo.

IT-007 T2 (pendiente 14 de IT-001). `dotnet list package --vulnerable` siempre termina en 0; este guion lee el JSON
(estructura estable, no la redaccion en ingles del texto) y falla cerrado: una salida que no se puede interpretar,
sin proyectos, o con problemas reportados (p. ej. la fuente de paquetes no respondio) tambien falla.

Uso: revisar-vulnerabilidades.py ARCHIVO.json   (o "-" para leer la entrada estandar)
Codigos de salida: 0 sin vulnerabilidades; 1 hay vulnerabilidades; 2 salida no interpretable o con problemas.
"""
import json
import sys


def revisar(texto):
    """Devuelve (codigo, mensajes)."""
    try:
        datos = json.loads(texto)
    except ValueError:
        return 2, ["La salida no es JSON: no se puede afirmar que no haya vulnerabilidades."]
    if not isinstance(datos, dict) or not isinstance(datos.get("projects"), list) or not datos["projects"]:
        return 2, ["El JSON no trae proyectos: no se revisó nada."]

    problemas = [
        f"Problema reportado por dotnet: {p.get('text', p)}"
        for p in datos.get("problems", [])
        if isinstance(p, dict) and str(p.get("level", "error")).lower() == "error"
    ]
    hallazgos = []
    for proyecto in datos["projects"]:
        for marco in proyecto.get("frameworks", []):
            for clase in ("topLevelPackages", "transitivePackages"):
                for paquete in marco.get(clase, []):
                    for v in paquete.get("vulnerabilities", []):
                        hallazgos.append(
                            f"{paquete.get('id')} {paquete.get('resolvedVersion')} ({marco.get('framework')}, "
                            f"{'directo' if clase == 'topLevelPackages' else 'transitivo'}): "
                            f"{v.get('severity')} {v.get('advisoryurl')} en {proyecto.get('path')}"
                        )
    if hallazgos:
        return 1, ["Paquete con vulnerabilidad conocida: " + h for h in hallazgos] + problemas
    if problemas:
        return 2, problemas
    return 0, []


def main(argv):
    if len(argv) != 2:
        print(__doc__, file=sys.stderr)
        return 2
    texto = sys.stdin.read() if argv[1] == "-" else open(argv[1], encoding="utf-8").read()
    codigo, mensajes = revisar(texto)
    for mensaje in mensajes:
        print(f"::error::{mensaje}")
    if codigo == 0:
        print("Sin paquetes con vulnerabilidades conocidas (directos ni transitivos).")
    return codigo


if __name__ == "__main__":
    sys.exit(main(sys.argv))
