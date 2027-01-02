#!/usr/bin/env bash
# Regeneración de la instalación DEMO en un solo comando (SPEC-DEMO-001 §7.3). Usa el CLI congelado del generador (§6.1).
# Uso: regenerar-demo.sh --semilla N --fin AAAA-MM-DD --version X --salida <carpeta fuera del repositorio> [--dias 75] [--volumen propuesta|archivo.json] [--rids "linux-x64 win-x64"] [--web <carpeta ya compilada>]
# Pasos: compila Release; levanta un MySQL 8.4 de trabajo (proyecto de Compose propio, que borra al terminar; DEC-103); crea demo_gen_<fecha>;
# generar (carga también los catálogos del SAT dentro de la base, IT-471; el ZIP sigue viajando en el paquete para el instalador normal); validar (falla con violaciones, también si faltan catálogos); volcar; arma el paquete normal con comun/empaquetar.sh y le agrega demo/. La contraseña del MySQL de trabajo
# IT-1414: valida cada paquete al terminarlo con validar-paquete-demo.sh; si uno no pasa, sale con 6 y lo borra de --salida (los códigos 1, 2 y 5 siguen igual).
# vive solo en el entorno de este proceso. Resultado: <salida>/instalacion-demo-<versión>-<rid>.{tar.gz|zip}.
set -euo pipefail
semilla=""; fin=""; version=""; salida=""; dias=75; volumen=propuesta; rids="linux-x64 win-x64"; web=""
while [ $# -gt 0 ]; do
  [ $# -ge 2 ] || { echo "Falta el valor de $1" >&2; exit 2; }
  case "$1" in
    --semilla) semilla="$2";; --fin) fin="$2";; --version) version="$2";; --salida) salida="$2";; --dias) dias="$2";;
    --volumen) volumen="$2";; --rids) rids="$2";; --web) web="$2";;
    *) echo "Opción desconocida: $1" >&2; exit 2;;
  esac; shift 2
done
[[ "$semilla" =~ ^[0-9]+$ ]] || { echo "Falta --semilla (entero)" >&2; exit 2; }
[[ "$fin" =~ ^[0-9]{4}-[0-9]{2}-[0-9]{2}$ ]] || { echo "Falta --fin AAAA-MM-DD" >&2; exit 2; }
[[ "$version" =~ ^[0-9A-Za-z][0-9A-Za-z._+-]*$ ]] || { echo "Falta --version" >&2; exit 2; }
[[ "$dias" =~ ^[0-9]+$ ]] || { echo "--dias no es válido" >&2; exit 2; }
[ -n "$salida" ] || { echo "Falta --salida" >&2; exit 2; }
for r in $rids; do case "$r" in linux-x64|win-x64) ;; *) echo "--rids: linux-x64 y/o win-x64" >&2; exit 2;; esac; done
programas="dotnet docker python3 gzip openssl sha256sum tar"
case " $rids " in *" win-x64 "*) programas="$programas zip unzip";; esac   # IT-1411: el paquete de Windows se arma y se revisa con zip y unzip
for c in $programas; do command -v "$c" > /dev/null || { echo "Falta el programa '$c'." >&2; exit 2; }; done

aqui="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
plataforma="$(cd "$aqui/../.." && pwd)"
raiz_repo="$(git -C "$plataforma" rev-parse --show-toplevel 2> /dev/null || echo "$plataforma")"
mkdir -p "$salida"; salida="$(cd "$salida" && pwd)"
case "$salida/" in "$raiz_repo"/*) echo "--salida debe estar FUERA del repositorio (el paquete DEMO no se versiona)." >&2; exit 2;; esac
HD="$plataforma/src/backend/herramientas-demo"
[ -f "$HD/GeneradorDemo/Plataforma.Herramientas.GeneradorDemo.csproj" ] || { echo "No está el generador ($HD/GeneradorDemo); lo entrega IT-443/IT-444." >&2; exit 1; }

proyecto="demo-gen-$$"; trabajo="$(mktemp -d)"; base="demo_gen_${fin//-/}"
limpiar() { set +e; docker compose -p "$proyecto" -f "$trabajo/compose.yml" down -v > /dev/null 2>&1; rm -rf "$trabajo"; }
trap limpiar EXIT

echo "== Compilación (Release)"
dotnet build "$HD/GeneradorDemo/Plataforma.Herramientas.GeneradorDemo.csproj" --configuration Release -warnaserror --nologo -v quiet

echo "== MySQL de trabajo (proyecto de Compose $proyecto)"
MYSQL_ROOT_PASSWORD="$(openssl rand -hex 16)"; export MYSQL_ROOT_PASSWORD
cat > "$trabajo/compose.yml" <<'YML'
services:
  mysql:
    image: mysql:8.4
    environment:
      MYSQL_ROOT_PASSWORD: ${MYSQL_ROOT_PASSWORD}
    ports:
      - "127.0.0.1::3306"
YML
docker compose -p "$proyecto" -f "$trabajo/compose.yml" up -d > /dev/null
puerto="$(docker compose -p "$proyecto" -f "$trabajo/compose.yml" port mysql 3306 | awk -F: '{print $NF}')"
listo=0
for _ in $(seq 1 60); do
  if docker compose -p "$proyecto" -f "$trabajo/compose.yml" exec -T -e MYSQL_PWD="$MYSQL_ROOT_PASSWORD" mysql mysql -h127.0.0.1 -uroot -e "SELECT 1" > /dev/null 2>&1; then listo=1; break; fi
  sleep 3
done
[ "$listo" = 1 ] || { echo "El MySQL de trabajo no arrancó." >&2; exit 1; }
docker compose -p "$proyecto" -f "$trabajo/compose.yml" exec -T -e MYSQL_PWD="$MYSQL_ROOT_PASSWORD" mysql mysql -h127.0.0.1 -uroot \
  -e "CREATE DATABASE \`$base\` CHARACTER SET utf8mb4 COLLATE utf8mb4_0900_ai_ci"
PLATAFORMA_DEMO_MYSQL="Server=127.0.0.1;Port=$puerto;Database=$base;User ID=root;Password=$MYSQL_ROOT_PASSWORD;"; export PLATAFORMA_DEMO_MYSQL

# IT-730: sin mysqldump en el anfitrión (p. ej. una Mac sin cliente de MySQL) y sin PLATAFORMA_DEMO_MYSQLDUMP, se usa el del MySQL de trabajo.
# El envoltorio vive en $trabajo (lo borra limpiar). Recibe de Volcador.cs --defaults-extra-file=<cnf 0600> y lo pasa al contenedor por la entrada
# estándar, con host/port apuntando al propio contenedor; la contraseña no va en la línea de órdenes ni en el registro.
if [ -n "${PLATAFORMA_DEMO_MYSQLDUMP:-}" ]; then
  echo "== mysqldump: se usa PLATAFORMA_DEMO_MYSQLDUMP ($PLATAFORMA_DEMO_MYSQLDUMP)"
elif command -v mysqldump > /dev/null; then
  echo "== mysqldump: el del anfitrión"
else
  echo "== mysqldump: no hay en el anfitrión; se usa el del contenedor MySQL de trabajo"
  cat > "$trabajo/mysqldump-contenedor.sh" <<'ENVOLTORIO'
#!/usr/bin/env bash
set -euo pipefail
cnf=""; resto=()
for a in "$@"; do
  case "$a" in --defaults-extra-file=*) cnf="${a#--defaults-extra-file=}";; *) resto+=("$a");; esac
done
[ -f "$cnf" ] || { echo "mysqldump-contenedor: falta --defaults-extra-file" >&2; exit 2; }
# El archivo de opciones viaja por la entrada estándar; dentro del contenedor se escribe con umask 077 y se borra al salir.
{ grep -Ev '^(host|port)=' "$cnf"; printf 'host="127.0.0.1"\nport=3306\n'; } |
  docker compose -p "$DEMO_COMPOSE_PROYECTO" -f "$DEMO_COMPOSE_ARCHIVO" exec -T mysql sh -c \
    'umask 077; c="$(mktemp)"; trap "rm -f \"$c\"" EXIT HUP INT TERM; cat > "$c"; mysqldump --defaults-extra-file="$c" "$@"' sh ${resto[@]+"${resto[@]}"}
ENVOLTORIO
  chmod 700 "$trabajo/mysqldump-contenedor.sh"
  DEMO_COMPOSE_PROYECTO="$proyecto"; DEMO_COMPOSE_ARCHIVO="$trabajo/compose.yml"; export DEMO_COMPOSE_PROYECTO DEMO_COMPOSE_ARCHIVO
  PLATAFORMA_DEMO_MYSQLDUMP="$trabajo/mysqldump-contenedor.sh"; export PLATAFORMA_DEMO_MYSQLDUMP
fi

gen=(dotnet run --no-build --configuration Release --project "$HD/GeneradorDemo/Plataforma.Herramientas.GeneradorDemo.csproj" --)
obra="$salida/trabajo-$base"; rm -rf "$obra"; mkdir -p "$obra"
echo "== generar"; "${gen[@]}" generar --base "$base" --semilla "$semilla" --dias "$dias" --fin "$fin" --volumen "$volumen" --salida "$obra"
echo "== validar";  "${gen[@]}" validar --base "$base" --salida "$obra" || { echo "La validación tiene violaciones (código $?); no se arma el paquete. Vea $obra/validacion.md" >&2; exit 5; }
echo "== volcar";   "${gen[@]}" volcar --base "$base" --salida "$obra"
[ -s "$obra/demo.sql.gz" ] && [ -s "$obra/manifiesto-demo.json" ] || { echo "El generador no dejó demo.sql.gz y manifiesto-demo.json en $obra" >&2; exit 1; }

# IT-471 (orden de Ortega, 2026-12-09): el volcado lleva los catálogos del SAT dentro de la base; el manifiesto lo declara (17 catálogos, filas > 0).
python3 - "$obra/manifiesto-demo.json" <<'PY' || { echo "El manifiesto no declara los 17 catálogos del SAT dentro de la base (IT-471)." >&2; exit 1; }
import json, sys
c = json.load(open(sys.argv[1], encoding="utf-8")).get("catalogosSat")
sys.exit(0 if c and len(c["catalogos"]) == 17 and all(v > 0 for v in c["catalogos"].values()) and sum(c["catalogos"].values()) == c["filas"] else 1)
PY

for rid in $rids; do
  echo "== Paquete normal ($rid)"
  args=(--rid "$rid" --version "$version" --salida "$obra/paquetes")
  [ -z "$web" ] || args+=(--web "$web")
  "$plataforma/instalador/comun/empaquetar.sh" "${args[@]}"
  echo "== Preparador ($rid)"
  dotnet publish "$HD/PreparadorDemo/Plataforma.Herramientas.PreparadorDemo.csproj" -c Release -r "$rid" --self-contained true \
    -p:DebugType=None -p:DebugSymbols=false -o "$obra/preparador-$rid" --nologo -v quiet
  [ "$rid" = linux-x64 ] && ext=tar.gz || ext=zip
  "$aqui/empaquetar-demo.sh" --paquete "$obra/paquetes/plataforma-$version-$rid.$ext" --volcado "$obra/demo.sql.gz" \
    --manifiesto "$obra/manifiesto-demo.json" --preparador "$obra/preparador-$rid" --salida "$salida"
  # IT-454 (DEC-252, AC-454-5): la demo también lleva los catálogos del SAT (solo datos de catálogo; lo fiscal sigue apagado). El paquete normal ya los trae
  # por omisión; aquí se comprueba que el ZIP que viaja en la demo es idéntico al versionado.
  esperado="$(sha256sum "$aqui/../catalogos/catalogos-sat.zip" | cut -d' ' -f1)"
  verif="$(mktemp -d)"
  # GNU tar necesita --wildcards para el comodín; bsdtar (macOS) no lo conoce y ya lo interpreta (IT-730).
  comodin=(); [[ "$(tar --version 2>&1)" == *'GNU tar'* ]] && comodin=(--wildcards)
  if [ "$rid" = linux-x64 ]; then tar -xzf "$salida/instalacion-demo-$version-$rid.tar.gz" -C "$verif" ${comodin[@]+"${comodin[@]}"} '*/catalogos/catalogos-sat.zip'
  else unzip -q "$salida/instalacion-demo-$version-$rid.zip" '*/catalogos/catalogos-sat.zip' -d "$verif"; fi
  [ "$(sha256sum "$verif"/*/catalogos/catalogos-sat.zip | cut -d' ' -f1)" = "$esperado" ] || { echo "El paquete DEMO ($rid) no lleva el ZIP de catálogos del SAT versionado (IT-454)." >&2; rm -rf "$verif"; exit 1; }
  rm -rf "$verif"
  # IT-1414 (SPEC-DEMO-001 §7.3): cada paquete se valida al terminarlo; uno que no pasa no queda a mano para copiarse.
  paquete="$salida/instalacion-demo-$version-$rid.$ext"
  if ! "$aqui/validar-paquete-demo.sh" "$paquete"; then
    echo "El paquete DEMO ($rid) no pasó la validación; vea las líneas FALLA." >&2
    rm -f "$paquete" "$paquete.sha256"; exit 6
  fi
done
echo "Listo. Paquetes en $salida (informes de generación en $obra)."
