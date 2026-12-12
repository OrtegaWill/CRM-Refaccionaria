#!/usr/bin/env bash
# Antes de revisar una iteración (DEC-180, CLAUDE.md regla de exclusividad). Solo lee el repositorio.
# Lista los archivos del diff de la rama contra origin/main y revisa cada uno:
#   FUERA     no está en la reserva de la ficha (docs/iteraciones/IT-nnn.md de la rama) -> no pasa
#   CONFLICTO lo reserva otra iteración abierta en docs/estado.md (de origin/main) -> no pasa
#   OK        cubierto por la ficha y sin conflicto
# La ficha propia de la iteración no se cuenta. Las reservas son rutas, carpetas, globos (*) o nombres de archivo.
# Además avisa (AVISO) sobre defectos repetidos en las líneas que el diff AÑADE (P-17 y P-22; plan de terminación §6.2).
# El código que ya estaba no se revisa. Los avisos no cambian el resultado: quien revisa decide si cada uno es un defecto.
#   RELOJ-CS    DateTime(Offset).Now, UtcNow o Today en C#; RelojSistema o TimeProvider.System en pruebas
#   RELOJ-SQL   UTC_DATE(), NOW(), CURDATE(), CURRENT_TIMESTAMP y similares en .cs y .sql
#   RELOJ-TS    new Date(), Date.now() o performance.now() en *.spec.ts
#   JSON        JsonDocument.Parse sin using, o seguido de .RootElement (CA2026 solo sale en la CI; L43)
#   NUMERO      lectura de números en pantallas fuera de leerDecimal y leerImporte (L27)
#   PGREP       pgrep -f o pkill -f con un patrón sin ^ ni [x]: se detecta a sí mismo (la espera nunca termina)
# No se miran las líneas que son solo comentario ni este mismo guion (contiene los casos de la autoprueba).
# Uso: antes-de-revisar.sh IT-nnn rama
#      antes-de-revisar.sh --autoprueba   (un caso que dispara y uno que no por cada búsqueda)
# Variables: NO_FETCH=1 omite git fetch (que solo actualiza referencias remotas).
# Sale con 0 si pasa y con 1 si no pasa.
set -u

# Líneas añadidas de un diff unificado con -U0 (entrada estándar): archivo <tab> número <tab> texto.
anadidas() {
  awk '/^diff --git /{h=0; next}
       !h && /^\+\+\+ /{f=substr($0,5); sub(/\t$/,"",f); sub(/^b\//,"",f); next}
       /^@@ /{h=1; match($0,/\+[0-9]+/); n=substr($0,RSTART+1,RLENGTH-1)+0; next}
       h && /^\+/{print f "\t" n "\t" substr($0,2); n++}'
}

I='(^|[^A-Za-z0-9_])' # inicio de palabra
re_reloj_cs="${I}DateTime(Offset)?\.(Now|UtcNow|Today)([^A-Za-z0-9_]|\$)"
re_reloj_cs_pruebas="${I}(new +RelojSistema *\(|TimeProvider\.System)"
re_reloj_sql="${I}((UTC_DATE|UTC_TIME|UTC_TIMESTAMP|CURDATE|CURTIME|NOW|SYSDATE|LOCALTIME|LOCALTIMESTAMP) *\(|CURRENT_(DATE|TIME|TIMESTAMP)([^A-Za-z0-9_]|\$))"
re_reloj_ts="${I}(new +Date *\( *\)|Date\.now *\(|performance\.now *\()"
re_json="${I}JsonDocument\.Parse(Async)? *\("
re_numero="${I}((Number|parseFloat|parseInt) *\(|valueAsNumber)|\(Number\)|type=[\"']number[\"']"
re_pgrep="${I}(pgrep|pkill)( +-[A-Za-z0-9]+)* +(-[A-Za-z]*f[A-Za-z]*|--full)( +-[A-Za-z0-9-]+)* +([\"']([^^[\"']|\[[^]]{2})|[^-\"' ^[])"

# buscar(archivo, línea): imprime el nombre de cada búsqueda que la línea dispara.
buscar() {
  local f=$1 t=$2 pruebas=0
  t=${t#"${t%%[![:space:]]*}"}
  [[ $f == */antes-de-revisar.sh ]] && return
  case $t in '//'*|'/*'*|'*'*|'<!--'*) return;; esac
  case $f in *.sql) [[ $t == --* ]] && return;; *.sh|*.py|*.yml|*.yaml) [[ $t == '#'* ]] && return;; esac
  [[ /$f == */Pruebas/* || /$f == */Pruebas.*/* ]] && pruebas=1
  case $f in
    *.cs)
      if [[ $f != */Compartido/IReloj.cs ]]; then
        if [[ $t =~ $re_reloj_cs ]] || { [ $pruebas = 1 ] && [[ $t =~ $re_reloj_cs_pruebas ]]; }; then echo RELOJ-CS; fi
      fi
      [[ $t =~ $re_reloj_sql ]] && echo RELOJ-SQL
      [[ $t =~ $re_json ]] && { [[ $t == *.RootElement* ]] || [[ ! $t =~ ${I}using[[:space:]] ]]; } && echo JSON;;
    *.sql) [[ $t =~ $re_reloj_sql ]] && echo RELOJ-SQL;;
    *.spec.ts) [[ $t =~ $re_reloj_ts ]] && echo RELOJ-TS;;
    *.ts|*.html)
      case /$f in
        */bibliotecas/nucleo/comun/decimal.ts|*/bibliotecas/nucleo/comun/importe.ts) ;;
        */frontend/aplicacion/*|*/frontend/bibliotecas/*) [[ $t =~ $re_numero ]] && echo NUMERO;;
      esac;;
    *.sh|*.yml|*.yaml|*.py) [[ $t =~ $re_pgrep ]] && echo PGREP;;
  esac
  return 0
}

consejo() {
  case $1 in
    RELOJ-CS) echo "usa IReloj (en pruebas, el reloj del escenario; para plazos de espera, Stopwatch)";;
    RELOJ-SQL) echo "pasa la fecha como parámetro desde IReloj";;
    RELOJ-TS) echo "fija el reloj de la prueba (reloj inyectado o temporizadores simulados)";;
    JSON) echo "usa JsonElement.Parse, o using sobre el documento";;
    NUMERO) echo "lo que escribe una persona se lee con leerDecimal o leerImporte";;
    PGREP) echo "ancla el patrón con ^ o escribe [d]otnet";;
  esac
}

# Lee la salida de anadidas() e imprime los avisos, a lo más MAX por búsqueda.
avisar() {
  local f n t id max=10 total=0
  local ids="" k mas
  local c_RELOJ_CS=0 c_RELOJ_SQL=0 c_RELOJ_TS=0 c_JSON=0 c_NUMERO=0 c_PGREP=0 # sin arreglos asociativos: bash 3.2
  while IFS=$'\t' read -r f n t; do
    for id in $(buscar "$f" "$t"); do
      k=c_${id//-/_}; [ "${!k}" -eq 0 ] && ids="$ids $id"
      eval "$k=$((${!k}+1))"; total=$((total+1))
      [ "${!k}" -le $max ] && printf 'AVISO %s %s:%s: %s\n' "$id" "$f" "$n" "${t:0:140}"
    done
  done
  [ $total -eq 0 ] && return
  for id in $ids; do
    k=c_${id//-/_}; mas=$((${!k}-max))
    [ $mas -gt 0 ] && echo "AVISO $id: y $mas línea(s) más"
    echo "AVISO $id (${!k}): $(consejo "$id")"
  done
  echo "AVISOS: $total en líneas añadidas (no cambian el resultado)"
}

# Cubre(token, archivo): ruta exacta, carpeta, prefijo con _ o ., glob con * o ?, o nombre de archivo sin carpeta.
# Las reservas son relativas a distintas carpetas del repositorio (raíz, refaccionarias-platform, src/backend...),
# así que el archivo se compara también con sus sufijos que empiezan en una carpeta.
cubre_ruta() {
  local t=${1%/} f=$2
  case $t in *[*?]*) [[ $f == $t ]]; return;; esac
  [[ $f == "$t" || $f == "$t"/* || $f == "$t"_* || $f == "$t".* ]] && return 0
  [[ $t != */* && ${f##*/} == "$t" ]]
}
cubre() {
  local r=$2
  while :; do
    cubre_ruta "$1" "$r" && return 0
    case $r in */*) r=${r#*/};; *) return 1;; esac
  done
}

# expandir_llaves(token): imprime una ruta por cada combinación de {a,b} (igual que antes-de-entregar.sh; bash 3.2).
# Toma el último «{» antes del primer «}», así que las llaves anidadas se resuelven de dentro hacia fuera.
expandir_llaves() {
  local t=$1 cabeza pre dentro post o
  case $t in *\{*\}*) ;; *) printf '%s\n' "$t"; return;; esac
  cabeza=${t%%\}*}
  case $cabeza in *\{*) ;; *) printf '%s\n' "$t"; return;; esac
  pre=${cabeza%\{*}
  dentro=${cabeza#"$pre"\{}
  post=${t#"$cabeza"\}}
  local IFS=,
  for o in $dentro; do expandir_llaves "$pre$o$post"; done
}

autoprueba() {
  local fallas=0 total=0
  caso() { # esperado (búsqueda o -), archivo, línea
    local sale; sale=$(buscar "$2" "$3" | tr '\n' ' '); sale=${sale% }; total=$((total+1))
    if [ "${sale:--}" = "$1" ]; then echo "bien  $1  $2: $3"; else echo "MAL   esperaba $1 y salió ${sale:--}  $2: $3"; fallas=$((fallas+1)); fi
  }
  local api=b/src/backend/Modulos/Ventas/X.cs pru=b/src/backend/Pruebas/Integracion/XPruebas.cs
  local pan=r/src/frontend/aplicacion/src/app/x/x.ts esp=r/src/frontend/aplicacion/src/app/x/x.spec.ts sh=docs/herramientas/x.sh
  caso RELOJ-CS "$api" 'var hoy = DateTime.Now;'
  caso -        "$api" 'var hoy = reloj.Ahora;'
  caso RELOJ-CS "$pru" 'var limite = DateTimeOffset.UtcNow.AddHours(1);'
  caso -        "$pru" '// DateTime.Now no se usa aquí'
  caso RELOJ-CS "$pru" 'var m = new EjecutorMigraciones(cadena, ruta, new RelojSistema());'
  caso -        "$api" 'servicios.AddSingleton<IReloj>(new RelojSistema());'
  caso RELOJ-SQL "$pru" '"INSERT INTO t (creado_en) VALUES (UTC_TIMESTAMP(3))"'
  caso RELOJ-SQL "$api" '"SELECT 1 FROM t WHERE vence < UTC_DATE()"'
  caso RELOJ-SQL database/migrations/x/1.sql 'creado_en DATETIME(3) DEFAULT CURRENT_TIMESTAMP(3),'
  caso -        "$api" '"SELECT 1 FROM t WHERE vence < @hoy"'
  caso -        database/migrations/x/1.sql '-- sin NOW() en esta tabla'
  caso RELOJ-TS "$esp" 'const latido = Date.now() - 200_000;'
  caso RELOJ-TS "$esp" 'const hoy = new Date();'
  caso -        "$esp" "const hoy = new Date('2026-11-30T12:00:00Z');"
  caso JSON     "$pru" 'var raiz = JsonDocument.Parse(texto).RootElement;'
  caso JSON     "$pru" '_ = JsonDocument.Parse("{}");'
  caso -        "$pru" 'using var json = JsonDocument.Parse(texto);'
  caso -        "$pru" 'var raiz = JsonElement.Parse(texto);'
  caso NUMERO   "$pan" 'const cantidad = Number(this.texto());'
  caso NUMERO   "$pan" 'const importe = parseFloat(texto.replace(",", "."));'
  caso NUMERO   r/src/frontend/aplicacion/src/app/x/x.html '<input type="number" />'
  caso -        "$pan" 'const importe = leerImporte(texto);'
  caso -        "$pan" 'if (Number.isNaN(valor)) return;'
  caso -        r/src/frontend/bibliotecas/nucleo/comun/decimal.ts 'return Number(signo * centavos) / 100;'
  caso -        "$esp" 'expect(Number(celda)).toBe(1);'
  caso PGREP    "$sh" 'while pgrep -f "dotnet test" >/dev/null; do sleep 5; done'
  caso PGREP    .github/workflows/x.yml "run: pkill -9 -f 'ng serve'"
  caso PGREP    "$sh" 'pgrep -af dotnet'
  caso -        "$sh" 'while pgrep -f "^dotnet test" >/dev/null; do sleep 5; done'
  caso -        "$sh" 'pgrep -f "[d]otnet test"'
  caso -        "$sh" 'pgrep -x dotnet'
  caso -        "$sh" '# pgrep -f "dotnet test" se detecta a sí misma'
  # Solo cuentan las líneas añadidas: ni las quitadas ni las que ya estaban.
  local d sale
  d=$'diff --git a/x.sh b/x.sh\n--- a/x.sh\n+++ b/x.sh\n@@ -3 +3,2 @@ pgrep -f viejo\n-pgrep -f quitado\n+echo nuevo\n+pgrep -f nuevo'
  sale=$(printf '%s\n' "$d" | anadidas | avisar | grep -c '^AVISO PGREP x\.sh:4: pgrep -f nuevo$'); total=$((total+1))
  if [ "$sale" = 1 ] && [ "$(printf '%s\n' "$d" | anadidas | avisar | tail -n1)" = "AVISOS: 1 en líneas añadidas (no cambian el resultado)" ]; then
    echo "bien  diff: solo la línea añadida, con su número"; else echo "MAL   diff: líneas añadidas"; fallas=$((fallas+1)); fi
  # Llaves de la reserva (IT-535): una ruta por combinación; sin llaves, el token no cambia.
  local ex esperado
  for caso_llaves in "docs/a/{x,y}.cs|docs/a/x.cs docs/a/y.cs" "src/{a,b}/{c,d}.cs|src/a/c.cs src/a/d.cs src/b/c.cs src/b/d.cs" "sin/llaves.md|sin/llaves.md"; do
    t=${caso_llaves%%|*}; esperado=${caso_llaves#*|}; total=$((total+1))
    ex=$(expandir_llaves "$t" | tr '\n' ' '); ex=${ex% }
    if [ "$ex" = "$esperado" ]; then echo "bien  llaves: $t"; else echo "MAL   llaves: $t dio «${ex}»"; fallas=$((fallas+1)); fi
  done
  # Una reserva con llaves cubre sus rutas y no cubre una ruta ajena.
  total=$((total+1))
  if cubre "docs/a/x.cs" "docs/a/x.cs" && ! cubre "docs/b/x.cs" "docs/a/x.cs"; then echo "bien  llaves: cubre solo lo expandido"; else echo "MAL   llaves: cubre"; fallas=$((fallas+1)); fi
  echo "AUTOPRUEBA: $((total-fallas)) de $total casos bien"
  [ $fallas -eq 0 ]
}
[ "${1:-}" = --autoprueba ] && { autoprueba; exit; }

it=${1:?Uso: antes-de-revisar.sh IT-nnn rama}; rama=${2:?Falta la rama}
raiz=$(git rev-parse --show-toplevel) || exit 1
[ "${NO_FETCH:-0}" = 1 ] || git -C "$raiz" fetch -q origin 2>/dev/null
ref=$rama; git -C "$raiz" rev-parse -q --verify "origin/$rama" >/dev/null && ref=origin/$rama
base=origin/main; git -C "$raiz" rev-parse -q --verify "$base" >/dev/null || base=main


ficha=$(git -C "$raiz" show "$ref:docs/iteraciones/$it.md" 2>/dev/null) || ficha=$(cat "$raiz/docs/iteraciones/$it.md" 2>/dev/null) || { echo "NO PASA: no hay ficha $it en $ref"; exit 1; }
mias=$(printf '%s\n' "$ficha" | awk '/^## Archivos reservados/{s=1;next} /^## /{s=0} s' | grep -o '`[^`]*`' | tr -d '`' | while IFS= read -r x; do expandir_llaves "$x"; done)
estado=$(git -C "$raiz" show "$base:docs/estado.md" 2>/dev/null) || { echo "NO PASA: no se pudo leer docs/estado.md de $base"; exit 1; }
# Filas de iteraciones abiertas: id y reservas (columna 6 de la tabla).
abiertas=$(printf '%s\n' "$estado" | awk -F'|' '/^## Iteraciones abiertas/{s=1;next} /^## /{s=0} s && /^\| IT-/{match($2,/IT-[0-9]+/); print substr($2,RSTART,RLENGTH) "\t" $6}')
diff=$(git -C "$raiz" diff --name-only "$base...$ref" 2>/dev/null) || { echo "NO PASA: no hay diff contra $base"; exit 1; }

malos=0; total=0
while IFS= read -r f; do
  [ -n "$f" ] || continue
  [ "$f" = "docs/iteraciones/$it.md" ] && continue
  total=$((total+1))
  otra=""
  while IFS=$'\t' read -r oid reservas; do
    [ "$oid" = "$it" ] && continue
    for t in $(printf '%s\n' "$reservas" | grep -o '`[^`]*`' | tr -d '`' | while IFS= read -r x; do expandir_llaves "$x"; done); do
      cubre "$t" "$f" && { otra=$oid; break 2; }
    done
  done <<<"$abiertas"
  if [ -n "$otra" ]; then echo "CONFLICTO $f (reservado por $otra)"; malos=$((malos+1)); continue; fi
  ok=0
  while IFS= read -r t; do [ -n "$t" ] && cubre "$t" "$f" && { ok=1; break; }; done <<<"$mias"
  if [ "$ok" = 1 ]; then echo "OK $f"; else echo "FUERA $f (no está en la reserva de $it)"; malos=$((malos+1)); fi
done <<<"$diff"

git -C "$raiz" -c core.quotePath=false diff -U0 --no-color --no-ext-diff --src-prefix=a/ --dst-prefix=b/ "$base...$ref" | anadidas | avisar

if [ "$malos" -eq 0 ]; then echo "PASA: $total archivo(s) del diff de $rama cubiertos por la reserva de $it, sin conflicto"; exit 0; fi
echo "NO PASA: $malos de $total archivo(s) fuera de la reserva o en conflicto"
exit 1
