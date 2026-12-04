#!/usr/bin/env bash
# Arma, verifica y sube una tanda (DEC-198, P4):
#   armar-tanda.sh <letra> <base> "<título>" <IT-nnn> [IT-nnn ...]
# <base> es la rama de la que parte la tanda (origin/main o la tanda anterior).
# Los conflictos en docs/ se resuelven con la versión de main; cualquier otro detiene el guion.
set -u
[ $# -ge 4 ] || { sed -n 2,5p "$0"; exit 1; }
letra=$1; base=$2; titulo=$3; shift 3
repo=/root/CRM-Refaccionaria; W=/root/wt/TANDA-$letra
rama=iter/tanda-${letra,,}-$(date +%F)
S=/tmp/claude-0/tanda-$letra; mkdir -p "$S"
export MSBUILDDISABLENODEREUSE=1 DOTNET_ROOT=/opt/dotnet PATH=/opt/dotnet:$PATH

unir() { # rama
  git merge -q --no-edit "$1" >/dev/null 2>&1 && return 0
  for f in $(git diff --name-only --diff-filter=U); do case $f in docs/*) git show "origin/main:$f" > "$f"; git add "$f";; esac; done
  [ -z "$(git diff --name-only --diff-filter=U)" ] || { echo "conflicto al unir $1:"; git diff --name-only --diff-filter=U; return 1; }
  git commit -q --no-edit
}
paso() { # nombre candado orden...
  local n=$1 c=$2; shift 2
  flock -o -w 900 "/tmp/claude-0/$c.lock" "$@" > "$S/$n.log" 2>&1 || { echo "$n falla: $S/$n.log"; exit 3; }
  echo "$n: bien"
}

git -C "$repo" fetch -q || exit 2
git -C "$repo" worktree add -q "$W" -b "$rama" "$base" || exit 2
cd "$W" || exit 2
for it in "$@"; do unir "$(git -C "/root/wt/$it" branch --show-current)" || exit 2; echo "unida $it"; done
unir origin/main || exit 2
cd "$W/refaccionarias-platform/src/backend" || exit 2
paso compilar compilar dotnet build Plataforma.sln -c Release -warnaserror -m:2
paso formato compilar dotnet format Plataforma.sln --verify-no-changes
paso arquitectura pruebas timeout 500 dotnet test Pruebas/Arquitectura -c Release
cd "$W/refaccionarias-platform/src/frontend" || exit 2
[ -f package.json ] || cd aplicacion || exit 2
[ -d node_modules ] || paso dependencias compilar npm ci
paso pantallas compilar npm run verificar
cd "$repo" && bash docs/herramientas/antes-de-subir.sh "$rama" | tail -1 | grep -q ^PASA || { echo "antes-de-subir no pasa"; exit 4; }
git -C "$W" push -q -u origin "$rama" || exit 5
cd "$W" && gh pr create --draft --base main --head "$rama" --title "$titulo" --body "Iteraciones: $*. Fichas en docs/iteraciones.

🤖 Generated with [Claude Code](https://claude.com/claude-code)" | tail -1
