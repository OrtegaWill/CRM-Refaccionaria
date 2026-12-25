# Entorno común de los guiones (Mac de desarrollo y Linux). Se carga con: . "$(dirname "$0")/entorno.sh"
# Compatible con bash 3.2, el de macOS. Todo se puede cambiar con las variables PLATAFORMA_*.
herramientas=$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)
# Carpeta principal del repositorio (la del coordinador), aunque el guion se corra desde un worktree.
repo=${PLATAFORMA_REPO:-$(git -C "$herramientas" worktree list --porcelain | sed -n '1s/^worktree //p')}
wt=${PLATAFORMA_WT:-$HOME/wt}
tmp=${PLATAFORMA_TMP:-/tmp/claude-$(id -u)}
mkdir -p "$tmp" 2>/dev/null
# IT-890: la carpeta temporal guarda sellos y la cadena del MySQL; solo se usa si es una carpeta propia (no enlace, mismo dueño) y queda en 700.
if [ -L "$tmp" ] || [ ! -d "$tmp" ] || [ ! -O "$tmp" ] || ! chmod 700 "$tmp" 2>/dev/null; then
  echo "entorno.sh: «${tmp}» no es una carpeta tuya (enlace, dueño distinto o sin permiso); me niego a usarla. Define PLATAFORMA_TMP con una carpeta propia." >&2; exit 1
fi
if [ -x /opt/dotnet/dotnet ]; then export PATH=/opt/dotnet:$PATH DOTNET_ROOT=/opt/dotnet; fi
export MSBUILDDISABLENODEREUSE=1
# Valores seguros por omisión contra la ráfaga de carga (IT-758): sin GC de servidor, sin VBCSCompiler residente, 2 workers.
export DOTNET_gcServer=${DOTNET_gcServer:-0} UseSharedCompilation=${UseSharedCompilation:-false} VITEST_MAX_WORKERS=${VITEST_MAX_WORKERS:-2}
# En la Mac, un solo trabajo pesado a la vez (docs/cola-de-trabajo.md); en Linux, dos filas de pruebas (DEC-105).
if [ "$(uname)" = Darwin ]; then filas=${PLATAFORMA_FILAS:-1}; else filas=${PLATAFORMA_FILAS:-2}; fi
# candado [-n | -w segundos] archivo [orden...]  (como flock -o; 75 = ocupado)
candado() { python3 -I "$herramientas/candado.py" "$@"; }
archivo_de_fila() { if [ "$1" -eq 1 ]; then echo "$tmp/pruebas.lock"; else echo "$tmp/pruebas$1.lock"; fi; }
carga() { # carga de 1 y de 5 minutos
  if [ -r "${LOADAVG_FILE:-/proc/loadavg}" ]; then awk '{print $1, $2}' "${LOADAVG_FILE:-/proc/loadavg}"
  else sysctl -n vm.loadavg | awk '{print $2, $3}'; fi
}
memoria_mb() { # memoria disponible en MB
  if [ -r "${MEMINFO_FILE:-/proc/meminfo}" ]; then awk '/MemAvailable/{print int($2/1024)}' "${MEMINFO_FILE:-/proc/meminfo}"
  else echo $(( $(sysctl -n hw.memsize) / 1048576 * $(memory_pressure | awk -F': *' '/free percentage/{print int($2)}') / 100 )); fi
}
