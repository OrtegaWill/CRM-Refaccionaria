#!/usr/bin/env bash
# Lista los árboles de la carpeta de worktrees ($PLATAFORMA_WT, ~/wt) ya integrados en origin/main, sin cambios locales y sin reserva en docs/estado.md.
# No borra nada: imprime las órdenes para que las revise y ejecute Ortega (DEC-199, P10; L51). No borra ramas.
. "$(dirname "$0")/entorno.sh"
cd "$repo" || exit 1
git fetch -q origin || exit 1
ok=0; sin=0; cambios=0; reservados=0
while read -r w; do
  case $w in "$wt"/*) ;; *) continue;; esac
  if grep -qF "\`$w\`" docs/estado.md; then reservados=$((reservados+1)); continue; fi
  if ! git merge-base --is-ancestor "$(git -C "$w" rev-parse HEAD)" origin/main 2>/dev/null; then sin=$((sin+1)); continue; fi
  if [ -n "$(git -C "$w" status --porcelain 2>/dev/null)" ]; then cambios=$((cambios+1)); continue; fi
  echo "git -C $repo worktree remove $w"; ok=$((ok+1))
done < <(git worktree list --porcelain | sed -n 's/^worktree //p')
echo "# integrados y limpios: $ok · sin integrar: $sin · con cambios locales: $cambios · con reserva: $reservados" >&2
