# Raíz del clon (IT-1186): PLATAFORMA_REPO; si no está definida, el clon de este guion y, si el guion es una copia fuera del clon, el de la carpeta actual.
r=${PLATAFORMA_REPO:-}
[ -n "$r" ] || r=$(git -C "$(dirname "${BASH_SOURCE[0]:-$0}")" rev-parse --show-toplevel 2>/dev/null)
[ -n "$r" ] || r=$(git rev-parse --show-toplevel 2>/dev/null)
if [ -z "$r" ] || [ ! -d "$r/docs/herramientas" ]; then echo "vigilar-pr: no encuentro el clon de la plataforma; define PLATAFORMA_REPO=<raíz del clon> o lánzalo desde el clon" >&2; exit 2; fi
cd "$r" || exit 1
for i in $(seq 1 60); do o=$(bash docs/herramientas/ver-pr.sh 638 2>&1 | grep -E "^(LISTO|NO) PR"); case "$o" in LISTO*) gh pr merge 638 --merge >/dev/null 2>&1; gh pr view 638 --json state -q .state 2>&1 | grep -v -E 'hint|^  -'; exit 0;; esac; sleep 165; done; echo timeout; echo "$o" | cut -c1-250
# Plantilla: sustituir 638 por el número del PR (sed 's/638/N/g') y lanzar con run_in_background. Fusiona solo si ver-pr.sh imprime LISTO y verifica MERGED. La copia puede quedar fuera del clon si se lanza desde el clon o con PLATAFORMA_REPO.
