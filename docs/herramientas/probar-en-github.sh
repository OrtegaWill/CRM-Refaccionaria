#!/usr/bin/env bash
# Pruebas de integración de una rama en GitHub, sin cargar el servidor (DEC-162).
# Uso, desde el worktree y con todo subido: probar-en-github.sh 'filtro 1' ['filtro 2' ...]     (cada filtro, en su máquina)
# Ejemplo: probar-en-github.sh 'FullyQualifiedName~Integracion.Ventas.' 'FullyQualifiedName~Integracion.Caja.'
# Córrelo con run_in_background: espera solo y avisa al terminar con un resumen de las fallas. No consultes su avance.
set -u; R=repos/OrtegaWill/CRM-Refaccionaria
[ $# -gt 0 ] || { echo "Falta el filtro."; exit 2; }
rama=$(git branch --show-current); sha=$(git rev-parse HEAD)
[ -z "$(git status --porcelain --untracked-files=no)" ] || { echo "Hay cambios sin confirmar: GitHub prueba lo subido."; exit 2; }
[ "$(git ls-remote origin "refs/heads/$rama" | cut -f1)" = "$sha" ] || { echo "El último commit de $rama no está subido."; exit 2; }
filtros=$(python3 -c 'import json,sys; print(json.dumps(sys.argv[1:]))' "$@")
antes=$(date -u +%Y-%m-%dT%H:%M:%SZ)
python3 -c 'import json,sys; print(json.dumps({"ref":sys.argv[1],"inputs":{"filtros":sys.argv[2]}}))' "$rama" "$filtros" | gh api -X POST "$R/actions/workflows/pruebas.yml/dispatches" --input - >/dev/null || { echo "No se pudo lanzar (¿la rama ya trae .github/workflows/pruebas.yml de main?)."; exit 1; }
id=""; for _ in $(seq 1 20); do sleep 5; id=$(gh api "$R/actions/workflows/pruebas.yml/runs?branch=$rama&per_page=5" --jq "[.workflow_runs[]|select(.head_sha==\"$sha\" and .created_at>=\"$antes\")][0].id // empty"); [ -n "$id" ] && break; done
[ -n "$id" ] || { echo "No apareció la corrida."; exit 1; }
echo "Corrida $id de $rama ${sha:0:7}: https://github.com/OrtegaWill/CRM-Refaccionaria/actions/runs/$id"
for _ in $(seq 1 130); do [ "$(gh api "$R/actions/runs/$id" --jq .status 2>/dev/null)" = completed ] && break; sleep 20; done
gh api "$R/actions/runs/$id/jobs?per_page=50" --jq '.jobs[]|"\(.id) \(.conclusion // .status)"' | while read -r j c; do
  l=$(gh api "$R/actions/jobs/$j/logs" 2>/dev/null | sed -E 's/\x1b\[[0-9;]*m//g; s/^[0-9T:.Z-]+ //')
  echo "== $c · $(grep -m1 -oE '^FILTRO: .*' <<<"$l" | cut -c1-200) · $(grep -oE '(Passed|Failed)! .*Duration: [^-]*' <<<"$l" | tail -1)"
  [ "$c" = success ] || { grep -E 'error (CS|CA|IDE)[0-9]+' <<<"$l" | sort -u | head -5 | cut -c1-260; grep -A12 -E '^ *Failed Plataforma' <<<"$l" | cut -c1-260 | head -60; }
done
[ "$(gh api "$R/actions/runs/$id" --jq .conclusion)" = success ]
