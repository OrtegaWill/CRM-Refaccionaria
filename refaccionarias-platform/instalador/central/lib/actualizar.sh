#!/usr/bin/env bash
# Actualizar y volver atrás del central (SPEC-INS-002 §4.1 punto 1, IT-716). Se carga con "source" desde instalar.sh, que llama a actualizar_central
# cuando el paquete trae otra versión que la instalada; este archivo no ejecuta nada al cargarse. Copia adaptada del modelo de la sucursal
# (SPEC-INS-001 §2: respaldo previo, marca de actualización en curso, volver atrás con volcado, IT-155, IT-255, DEC-214, H2).
# Regla (DEC-265): no escribe los textos de una llave privada ni de las variables fiscales del PAC.
# Orden: marca -> candado -> respaldo previo -> marca y centinela -> previa/ -> parámetros, entorno, migrar, arranque y verificación.
# Límites conocidos (revisión, sin cambiar): un corte tras escribir la HUELLA nueva recupera una actualización ya completa (seguro: vuelve a la
# anterior y se repite); tras un kill -9 queda en /tmp el TMP_MYSQL de instalar.sh con los .cnf en una carpeta 700 de root; y el criterio 10 de la
# prueba (respaldo remoto) es débil hasta que IT-717 aporte lib/respaldo-remoto.sh.
# Si algo falla desde la marca: volcado antes-de-volver-atras, archivos y base anteriores, y sale con 1.

act_marca() { sed -n "s/^$1=//p" "$MARCA" | head -1; }
act_sync() { sync "$@" 2> /dev/null || true; }
# act_poner DESTINO CONTENIDO: archivo .nueva, mv y sync (un corte nunca deja el destino a medias).
act_poner() {
  printf '%s\n' "$2" > "$1.nueva" && act_sync "$1.nueva" && mv -f "$1.nueva" "$1" && act_sync "$CARPETA"
}
# El mismo texto, byte a byte, que escribe instalar.sh en el archivo de parámetros: si difiere, repetir la versión cambiaría la suma.
act_texto_parametros() {
  printf '%s' "ROL=central
SERVICIO=$SERVICIO
BASE_DATOS=$BASE
DOMINIO=$DOMINIO
CORREO_CERTIFICADO=$CORREO_CERT
CERTIFICADO=$CERT_MODO
RED=$RED
IP=$([ "$RED" = local ] && printf %s "${IP_CENTRAL:-}")
PUERTO_INTERNO=$PUERTO_INTERNO
MYSQL_MODO=$MYSQL_MODO
MYSQL_ANFITRION=$MYSQL_ANF
MYSQL_PUERTO=$MYSQL_PUERTO
RESPALDO_DESTINO=$RESP_DESTINO
RESPALDO_HORA=$RESP_HORA
RESPALDO_DIAS=$RESP_DIAS"
}

# Lo que se lee de la instalación (nunca se genera): contraseñas de MySQL y llaves del portal. Falta alguno: 3 sin detener nada.
act_cargar_secretos() {
  APP_CLAVE="$(cat "$SEC/mysql-aplicacion.clave")"; MIG_CLAVE="$(cat "$SEC/mysql-migracion.clave")"
  LLAVE_PORTAL="$(guardado "$ARCHIVO_ENTORNO" Plataforma__Portal__LlaveDeSecretos || true)"
  CLAVE_PORTAL="$(guardado "$ARCHIVO_ENTORNO" Plataforma__Portal__ClaveAdicional || true)"
  [ -n "$APP_CLAVE" ] && [ -n "$MIG_CLAVE" ] && [ -n "$LLAVE_PORTAL" ] && [ -n "$CLAVE_PORTAL" ] \
    || niega "Faltan las contraseñas de MySQL o las llaves del portal de la instalación; no se generan nuevas al actualizar."
  ( umask 077
    printf '[client]\nhost=%s\nport=%s\nuser=%s\npassword=%s\n' "$MYSQL_ANF" "$MYSQL_PUERTO" "$APP_USUARIO" "$APP_CLAVE" > "$MY_APP"
    printf '[client]\nhost=%s\nport=%s\nuser=%s\npassword=%s\n' "$MYSQL_ANF" "$MYSQL_PUERTO" "$MIG_USUARIO" "$MIG_CLAVE" > "$MY_MIG" )
}
# Con --mysql instalar el cliente es el de la carpeta (en el VPS puede no haber uno en el PATH) y su unidad debe estar activa.
act_preparar_mysql() {
  local i
  if [ "$MYSQL_MODO" = instalar ]; then
    CLIENTE_MYSQL="$CARPETA/mysql/bin/mysql"; DUMP_MYSQL="$CARPETA/mysql/bin/mysqldump"
    [ -x "$CLIENTE_MYSQL" ] && [ -x "$DUMP_MYSQL" ] || niega "Faltan mysql y mysqldump en $CARPETA/mysql/bin."
    systemctl is-active --quiet "$UNIDAD_MYSQL" || systemctl start "$UNIDAD_MYSQL" || niega "No se pudo arrancar $UNIDAD_MYSQL."
  fi
  [ -n "$CLIENTE_MYSQL" ] && [ -n "$DUMP_MYSQL" ] || niega "Faltan los programas mysql y mysqldump."
  for i in $(seq 1 90); do mysql_mig -e "SELECT 1" "$BASE" > /dev/null 2>&1 && return 0; sleep 1; done
  niega "La cuenta de migrar no puede conectarse a la base '$BASE'."
}

# IT-731 (B2): la huella del paquete solo cubre archivos regulares; un enlace, un FIFO o un dispositivo se copiaría sin que la huella lo notara.
# Se acepta solo lo que la huella cubre: archivos regulares y carpetas.
act_rechazar_especiales() {  # carpeta
  local r; r="$(find "$1" ! -type f ! -type d -print -quit)" || return 1   # si find falla, se rechaza (falla cerrada)
  [ -z "$r" ]
}
# IT-731 (B3): el respaldo previo de la marca es SIEMPRE <respaldos>/<fecha>-<hora>-v<versión>.sql.gz: sin otra ruta, sin carpetas ni "..".
act_respaldo_valido() {  # ruta
  local r="$1" base
  [[ "$r" == "$RESP"/* ]] || return 1
  base="${r#"$RESP"/}"
  [[ "$base" =~ ^[0-9]{8}-[0-9]{6}-v[0-9A-Za-z][0-9A-Za-z._+-]*\.sql\.gz$ ]] && [[ "$base" != *..* ]]
}

# IT-735: los drop-ins de endurecimiento de Caddy y MySQL; la actualización los reaplica y, si falla, los devuelve (o los quita si no existían).
act_ruta_dropin() { printf '/etc/systemd/system/%s.d/endurecimiento.conf' "$1"; }

# ---------------------------------------------------------------- archivos: primero todo lo nuevo a .nuevo, luego lo anterior a previa/ y al final lo nuevo
act_mover_archivos() {
  local nuevo="$CARPETA/.nuevo" x n par rel org
  local -a nombres=() nuevos=()
  rm -rf "$nuevo"; mkdir -p "$nuevo"
  act_rechazar_especiales "$PAQUETE" || { echo "El paquete trae enlaces o archivos especiales que su huella no cubre." >&2; return 1; }
  ( umask 077; mkdir -p "$PREVIA_DIR/copias" ); chmod 700 "$PREVIA_DIR"; chown root:root "$PREVIA_DIR"
  for x in "$PAQUETE"/*; do
    n="${x##*/}"
    case "$n" in
      VERSION|HUELLA) continue;;
      datos|secretos|configuracion|pki|respaldos|registro|mysql|caddy-datos|previa|proxy|descargas|comando.sh|actualizacion-en-curso) echo "El paquete trae '$n', que es de la instalación." >&2; return 1;;
    esac
    nombres+=("$n"); if [ ! -e "$CARPETA/$n" ] && [ ! -L "$CARPETA/$n" ]; then nuevos+=("$n"); fi
    cp -a "$x" "$nuevo/$n" || return 1
  done
  act_rechazar_especiales "$nuevo" || { echo "La copia del paquete trae enlaces o archivos especiales." >&2; return 1; }
  chmod -R go-w "$nuevo" || return 1
  # Copia de lo que la actualización reescribe: con ella se devuelven tal cual.
  for par in "configuracion/servidor.env=$ARCHIVO_ENTORNO" "configuracion/parametros-instalacion.env=$PARAMETROS" "secretos/migrar.env=$SEC/migrar.env" \
             "comando.sh=$CARPETA/comando.sh" "proxy/Caddyfile=$CARPETA/proxy/Caddyfile" \
             "unidades/$UNIDAD=/etc/systemd/system/$UNIDAD" "unidades/$UNIDAD_CADDY=/etc/systemd/system/$UNIDAD_CADDY" \
             "unidades/$UNIDAD_CADDY.d/endurecimiento.conf=$(act_ruta_dropin "$UNIDAD_CADDY")" "unidades/$UNIDAD_MYSQL.d/endurecimiento.conf=$(act_ruta_dropin "$UNIDAD_MYSQL")"; do
    rel="${par%%=*}"; org="${par#*=}"
    [ -f "$org" ] || continue
    mkdir -p "$PREVIA_DIR/copias/$(dirname "$rel")" && cp -p "$org" "$PREVIA_DIR/copias/$rel" || return 1
  done
  # Drop-ins que todavía no existen (instalación anterior a IT-735): si la actualización falla, se quitan al volver atrás.
  : > "$PREVIA_DIR/.dropins-nuevos"
  for n in "$UNIDAD_CADDY" "$UNIDAD_MYSQL"; do [ -e "$(act_ruta_dropin "$n")" ] || printf '%s\n' "$n" >> "$PREVIA_DIR/.dropins-nuevos"; done
  : > "$PREVIA_DIR/.copias-listas"
  : > "$PREVIA_DIR/.nuevos"; for n in "${nuevos[@]}"; do printf '%s\n' "$n" >> "$PREVIA_DIR/.nuevos"; done
  : > "$PREVIA_DIR/.nombres.nueva"; for n in "${nombres[@]}"; do printf '%s\n' "$n" >> "$PREVIA_DIR/.nombres.nueva"; done
  act_sync "$PREVIA_DIR/.copias-listas" "$PREVIA_DIR/.nuevos" "$PREVIA_DIR/.nombres.nueva"
  mv -f "$PREVIA_DIR/.nombres.nueva" "$PREVIA_DIR/.nombres" || return 1
  for n in "${nombres[@]}"; do
    if [ -e "$CARPETA/$n" ] || [ -L "$CARPETA/$n" ]; then mv "$CARPETA/$n" "$PREVIA_DIR/$n" || return 1; fi
  done
  for n in "${nombres[@]}"; do mv "$nuevo/$n" "$CARPETA/$n" || return 1; done
  rmdir "$nuevo" || return 1
  for n in "${nombres[@]}"; do chown -R root:root "$CARPETA/$n" || return 1; done
  chmod 755 "$SERVIDOR_BIN"
}
# Devuelve lo de previa/. Sirve también tras una copia cortada: lo que alcanzó a pasar a previa/ vuelve; lo que no, nunca se movió.
act_restaurar_archivos() {
  local n f rel dest
  ACT_CADDYFILE_CAMBIO=0; ACT_UNIDAD_CADDY_CAMBIO=0; ACT_MYSQL_CAMBIO=0
  rm -rf "${CARPETA:?}/.nuevo"
  if [ -f "$PREVIA_DIR/.nombres" ]; then
    while IFS= read -r n; do
      [ -n "$n" ] || continue
      if [ -e "$PREVIA_DIR/$n" ] || [ -L "$PREVIA_DIR/$n" ]; then
        rm -rf "${CARPETA:?}/$n" && mv "$PREVIA_DIR/$n" "$CARPETA/$n" || return 1
      elif grep -qxF -- "$n" "$PREVIA_DIR/.nuevos" 2> /dev/null; then
        rm -rf "${CARPETA:?}/$n" || return 1
      fi
    done < "$PREVIA_DIR/.nombres"
  fi
  if [ -f "$PREVIA_DIR/.copias-listas" ]; then
    while IFS= read -r -d '' f; do
      rel="${f#"$PREVIA_DIR"/copias/}"
      case "$rel" in unidades/*) dest="/etc/systemd/system/${rel#unidades/}";; *) dest="$CARPETA/$rel";; esac
      if ! cmp -s "$f" "$dest"; then
        if [ "$rel" = proxy/Caddyfile ]; then ACT_CADDYFILE_CAMBIO=1; fi
        if [ "$rel" = "unidades/$UNIDAD_CADDY" ] || [ "$rel" = "unidades/$UNIDAD_CADDY.d/endurecimiento.conf" ]; then ACT_UNIDAD_CADDY_CAMBIO=1; fi
        if [ "$rel" = "unidades/$UNIDAD_MYSQL.d/endurecimiento.conf" ]; then ACT_MYSQL_CAMBIO=1; fi
      fi
      mkdir -p "$(dirname "$dest")" && cp -p "$f" "$dest.restaurando" && mv -f "$dest.restaurando" "$dest" || return 1
    done < <(find "$PREVIA_DIR/copias" -type f -print0)
  fi
  if [ -f "$PREVIA_DIR/.dropins-nuevos" ]; then
    while IFS= read -r n; do
      [ -n "$n" ] || continue
      if [ -e "$(act_ruta_dropin "$n")" ]; then
        rm -f "$(act_ruta_dropin "$n")" || return 1
        if [ "$n" = "$UNIDAD_CADDY" ]; then ACT_UNIDAD_CADDY_CAMBIO=1; else ACT_MYSQL_CAMBIO=1; fi
      fi
    done < "$PREVIA_DIR/.dropins-nuevos"
  fi
  for n in servidor portal migraciones; do [ -e "$CARPETA/$n" ] || { echo "Falta $CARPETA/$n y no está en $PREVIA_DIR." >&2; return 1; }; done
}
act_recargar_caddy() {
  systemctl daemon-reload
  # Sin el drop-in nuevo, MySQL vuelve a su estado anterior: debe estar arriba antes de cargar el respaldo previo.
  if [ "$ACT_MYSQL_CAMBIO" = 1 ] && [ "$MYSQL_MODO" = instalar ]; then
    systemctl restart "$UNIDAD_MYSQL" || aviso "MySQL no reinició sin el endurecimiento nuevo."
    esperar_mysql "$CARPETA/mysql/bin/mysqladmin" 90 --defaults-extra-file="$MY_MIG" ping || aviso "MySQL no respondió sin el endurecimiento nuevo."
    esperar_mysql "$CLIENTE_MYSQL" 90 --defaults-extra-file="$MY_MIG" -e "SELECT 1" "$BASE" || aviso "MySQL no aceptó consultas sin el endurecimiento nuevo."
  fi
  systemctl is-active --quiet "$UNIDAD_CADDY" || return 0
  # IT-1263: con "admin off" no hay recarga; el Caddyfile anterior solo se toma reiniciando.
  if [ "$ACT_UNIDAD_CADDY_CAMBIO" = 1 ] || [ "$ACT_CADDYFILE_CAMBIO" = 1 ]; then
    systemctl restart "$UNIDAD_CADDY" || aviso "Caddy no reinició con su configuración anterior."
  fi
}

# IT-735: un volcado solo sirve si se descomprime entero y termina con la línea que escribe mysqldump al acabar. Devuelve 0 si está íntegro.
act_volcado_integro() {  # ARCHIVO
  [ -s "$1" ] && gzip -t "$1" 2> /dev/null && [ "$(gunzip -c "$1" 2> /dev/null | tail -n 1 | cut -c1-17)" = "-- Dump completed" ]
}
# IT-735: carga el respaldo previo y comprueba que quedó entero (mismas tablas que el volcado y mismas filas de core_migracion que había al respaldar).
# Si falla o queda incompleto se reintenta una vez, esperando antes a que MySQL acepte consultas. MySQL no se reinicia durante la carga.
act_cargar_y_verificar() {  # RESPALDO
  local intento tablas_esperadas tablas filas
  tablas_esperadas="$(gunzip -c "$1" | grep -c '^CREATE TABLE' || true)"
  for intento in 1 2; do
    esperar_mysql "$CLIENTE_MYSQL" 90 --defaults-extra-file="$MY_MIG" -e "SELECT 1" || true
    if cargar_base "$MY_MIG" "$CLIENTE_MYSQL" "$BASE" "$1"; then
      tablas="$("$CLIENTE_MYSQL" --defaults-extra-file="$MY_MIG" -N -e "SELECT COUNT(*) FROM information_schema.tables WHERE table_schema=DATABASE() AND table_type='BASE TABLE'" "$BASE" 2> /dev/null || echo ?)"
      filas="$("$CLIENTE_MYSQL" --defaults-extra-file="$MY_MIG" -N -e "SELECT COUNT(*) FROM core_migracion" "$BASE" 2> /dev/null || echo ?)"
      info "Restauración (intento $intento): $tablas tablas (el volcado trae $tablas_esperadas), core_migracion con $filas filas (había ${ACT_FILAS_ANTES:-?})."
      if [ "$tablas" = "$tablas_esperadas" ] && { [ -z "${ACT_FILAS_ANTES:-}" ] || [ "$filas" = "$ACT_FILAS_ANTES" ]; }; then return 0; fi
    else
      info "La carga del respaldo previo falló (intento $intento)."
    fi
    sleep 3
  done
  return 1
}

# Diagnóstico sin filtrar lo importante (sin las trazas de pila de un volcado de memoria): estado, propiedades y últimas líneas del servicio y de MySQL.
act_diagnostico_servicio() {
  echo "---- diagnóstico del servicio tras volver atrás ----"
  systemctl status "$UNIDAD" --no-pager -l 2>&1 | grep -v '^ *#[0-9]' | head -25 || true
  systemctl show -p ActiveState,SubState,Result,NRestarts,ExecMainStatus "$UNIDAD" 2>&1 || true
  journalctl -u "$UNIDAD" -u "$UNIDAD_MYSQL" -o cat --no-pager -n 400 2> /dev/null | grep -v '^ *#[0-9]\|Stack trace\|^ *$\|ELF object\|Module \|Metadata' | cut -c1-500 | tail -40 || true
  tail -15 "$CARPETA/datos/mysql-error.log" 2> /dev/null || true
  echo "---- fin del diagnóstico ----"
}

# ---------------------------------------------------------------- volver atrás
# act_conservar_base volver-atras|recuperar: quita el arranque automático, detiene el servicio y vuelca la base tal como está (lo que las PC
# capturaron con la versión nueva). Si no puede volcar: servicio detenido y sin arranque automático, marca conservada, sale con 1 (DEC-214).
act_conservar_base() {
  local momento="$1" texto sin_quitar=0
  case "$momento" in recuperar) texto="recuperar";; volver-atras) texto="volver a la versión anterior";; *) die "act_conservar_base: momento desconocido '$momento'";; esac
  systemctl disable "$UNIDAD" > /dev/null 2>&1 || sin_quitar=1
  systemctl stop "$UNIDAD" 2> /dev/null || true
  ! systemctl is-active --quiet "$UNIDAD" || die "No se pudo detener el servicio; no se restauró nada. Ver LEEME, sección Recuperación."
  [ "$sin_quitar" = 0 ] || die "No se pudo quitar el arranque automático del servicio; no se volcó ni se restauró nada. El servicio quedó detenido: no reinicie el equipo. Ver LEEME, sección Recuperación."
  BASE_CONSERVADA="$RESP/$(date -u +%Y%m%d-%H%M%S)-$$-antes-de-$momento.sql.gz"
  if ! volcar_base "$MY_MIG" "$DUMP_MYSQL" "$BASE" "$BASE_CONSERVADA"; then
    die "No se pudo volcar la base actual antes de $texto; no se restauró nada y la marca $MARCA sigue. El servicio quedó DETENIDO y no arranca solo (DEC-214). Corrija la causa (espacio en disco, MySQL en marcha) y vuelva a correr el instalador. Ver LEEME, sección Recuperación."
  fi
  act_sync "$BASE_CONSERVADA"
  info "La base actual se conservó antes de $texto en: $BASE_CONSERVADA"
}
# act_detenido TEXTO: la versión anterior no respondió (H2): nadie debe seguir capturando; marca conservada; sale con 1.
act_detenido() {
  local sin_quitar=0
  systemctl disable "$UNIDAD" > /dev/null 2>&1 || sin_quitar=1
  systemctl stop "$UNIDAD" 2> /dev/null || true
  if [ "$sin_quitar" = 1 ] || systemctl is-active --quiet "$UNIDAD"; then
    die "H2: $1 y NO se pudo dejar el servicio detenido y sin arranque automático: hágalo a mano antes de que alguien capture. La marca $MARCA sigue. Ver LEEME, sección Recuperación."
  fi
  die "H2: $1. El servicio quedó DETENIDO y sin arranque automático, y la marca $MARCA sigue. Corrija la causa y vuelva a correr el instalador. Ver LEEME, sección Recuperación."
}
# act_volver_atras MOMENTO MENSAJE (@BASE@ = el volcado conservado): devuelve la versión y la base anteriores; termina siempre con 1.
act_volver_atras() {
  local momento="$1"
  act_conservar_base "$momento"
  act_restaurar_archivos || die "No se pudieron restaurar los archivos de la versión anterior (están en $PREVIA_DIR). Ver LEEME, sección Recuperación."
  act_recargar_caddy
  [ -f "$RESPALDO" ] || die "No está el respaldo previo $RESPALDO; no se tocó la base. Ver LEEME, sección Recuperación."
  act_volcado_integro "$RESPALDO" || die "El respaldo previo $RESPALDO no está íntegro; no se tocó la base. Ver LEEME, sección Recuperación."
  act_cargar_y_verificar "$RESPALDO" || die "No se pudo restaurar la base (o quedó incompleta). El respaldo está en $RESPALDO; ver LEEME, sección Recuperación."
  # El migrar de la versión devuelta vuelve a conceder a la cuenta de operar lo de esa versión.
  "$CARPETA/comando.sh" migrar < /dev/null > "$TMP_MYSQL/migrar-atras.txt" 2>&1 \
    || { tail -10 "$TMP_MYSQL/migrar-atras.txt" >&2; act_detenido "se restauró la base pero no se pudieron reajustar los privilegios de la cuenta de operar"; }
  # IT-735: tras los reinicios de MySQL y las paradas anteriores el servicio puede quedar «failed» o con el contador de arranques agotado.
  systemctl reset-failed "$UNIDAD" > /dev/null 2>&1 || true
  if ! { systemctl enable "$UNIDAD" > /dev/null 2>&1 && { systemctl is-active --quiet "$UNIDAD" || systemctl start "$UNIDAD"; } && verificar_instalacion; }; then
    act_diagnostico_servicio >&2
    act_detenido "se restauró, pero la versión anterior no responde"
  fi
  act_poner "$CARPETA/HUELLA" "$ACT_PREVIA_HUELLA" || die "No se pudo devolver la HUELLA anterior; la marca $MARCA sigue."
  rm -f "$MARCA" "$ACT_HUELLA_PREVIA"
  die "${2//@BASE@/$BASE_CONSERVADA}"
}

# ---------------------------------------------------------------- la función que llama instalar.sh
actualizar_central() {
  local rc=0 recuperar=0 d
  ARCHIVO_REGISTRO="$CARPETA/registro/instalacion.log"
  RESP="$CARPETA/respaldos"; MARCA="$CARPETA/actualizacion-en-curso"; PREVIA_DIR="$CARPETA/previa"
  ACT_HUELLA_PREVIA="$CARPETA/actualizacion-en-curso.huella"
  RESPALDO=""; ACT_PREVIA_HUELLA=""; ACT_CADDYFILE_CAMBIO=0; ACT_UNIDAD_CADDY_CAMBIO=0; ACT_MYSQL_CAMBIO=0; ACT_FILAS_ANTES=""
  # 1. La marca de una actualización cortada se mira antes que todo.
  if [ -f "$MARCA" ]; then
    if [ "$VERSION_INSTALADA" = "$(act_marca DESTINO)" ]; then
      rm -f "$MARCA"   # esa actualización sí terminó; solo faltó quitar la marca
    else
      ACT_PREVIA_HUELLA="$(act_marca PREVIA_HUELLA)"; RESPALDO="$(act_marca RESPALDO)"
      [ -n "$ACT_PREVIA_HUELLA" ] && [ -n "$RESPALDO" ] && [ "$VERSION_INSTALADA" = "$(act_marca PREVIA)" ] \
        || niega "La marca $MARCA está incompleta o no corresponde a la versión instalada ($VERSION_INSTALADA). Ver LEEME, sección Recuperación."
      act_respaldo_valido "$RESPALDO" || niega "La marca $MARCA nombra un respaldo previo que no es de $RESP (<fecha>-v<versión>.sql.gz). Ver LEEME, sección Recuperación."
      recuperar=1
    fi
  fi
  # IT-731 (B2): antes de cambiar nada, el paquete no puede traer más que archivos regulares y carpetas.
  act_rechazar_especiales "$PAQUETE" || niega "El paquete trae enlaces o archivos especiales que su huella no cubre."
  # 2. Comprobaciones: salen con 3 sin cambiar nada.
  [ -f "$SERVIDOR_BIN" ] && [ -f "$ARCHIVO_ENTORNO" ] && [ -s "$CARPETA/HUELLA" ] && [ -s "$SEC/mysql-aplicacion.clave" ] && [ -s "$SEC/mysql-migracion.clave" ] \
    || niega "'$CARPETA' no tiene una instalación completa del central (faltan el servidor, servidor.env o las contraseñas de MySQL)."
  [ "$(valor_guardado ROL)" = central ] || niega "'$CARPETA' no es un central (ROL=central)."
  ! version_menor "$VERSION" "$VERSION_INSTALADA" || [ "$recuperar" = 1 ] || niega "El paquete ($VERSION) es más viejo que la versión instalada ($VERSION_INSTALADA)."
  [ "$REEMPLAZAR_FIRMA" = 0 ] || niega "Actualizar nunca reemplaza la clave de firma: reemplácela después, con la misma versión (--reemplazar-clave-firma)."
  [ -z "$CLAVE_FIRMA" ] || info "Al actualizar se ignora --clave-firma: la clave de firma existente no se toca."
  act_cargar_secretos
  act_preparar_mysql
  # 3. Candado del respaldo: el respaldo programado y esta actualización no corren a la vez.
  # IT-731 (B1): el mismo control de enlaces que instalar.sh; root no abre ni cambia nada a través de un enlace.
  for d in "$CARPETA/datos" "$CARPETA/datos/respaldo.lock" "$RESP"; do
    [ ! -L "$d" ] || niega "'$d' es un enlace simbólico, no una carpeta o un archivo normal. No se sigue."
  done
  exec 8> "$CARPETA/datos/respaldo.lock"
  flock -w 1800 8 || niega "Hay un respaldo en curso y no terminó en 30 minutos."
  ( umask 077; mkdir -p "$RESP" )
  [ -d "$RESP" ] && [ ! -L "$RESP" ] || niega "'$RESP' no es una carpeta normal. No se sigue."
  [ "$(stat -c '%a %U' "$RESP")" = "700 root" ] || { chmod 700 "$RESP" && chown -h root:root "$RESP" || die "No se pudo asegurar la carpeta $RESP."; }
  if [ "$recuperar" = 1 ]; then
    info "La actualización de $VERSION_INSTALADA a $(act_marca DESTINO) quedó cortada a medias (apagón, reinicio o error). Se devuelven la versión $VERSION_INSTALADA y su base del respaldo previo ($RESPALDO)."
    [ -f "$RESPALDO" ] || die "No está el respaldo previo $RESPALDO; no se tocó nada. Ver LEEME, sección Recuperación."
    act_volver_atras recuperar "La actualización de $VERSION_INSTALADA a $(act_marca DESTINO) quedó cortada: se recuperó la versión $VERSION_INSTALADA con su base. La base que había antes de recuperar quedó en @BASE@. Vuelva a correr el instalador para actualizar."
  fi
  info "Actualizando de $VERSION_INSTALADA a $VERSION"
  # La HUELLA anterior: la del archivo, o la guardada aparte si una corrida anterior se cortó entre el centinela y la marca (sin marca no se movió nada).
  ACT_PREVIA_HUELLA="$(tr -d '[:space:]' < "$CARPETA/HUELLA")"
  if [ "$ACT_PREVIA_HUELLA" = actualizacion-en-curso ]; then
    ACT_PREVIA_HUELLA="$(tr -d '[:space:]' < "$ACT_HUELLA_PREVIA" 2> /dev/null || true)"
    [ -n "$ACT_PREVIA_HUELLA" ] || die "HUELLA vale actualizacion-en-curso y no hay HUELLA anterior guardada. Ver LEEME, sección Recuperación."
  fi
  # 4. Respaldo previo, con el servicio detenido (IT-155 A2: tiene todo lo recibido hasta la parada).
  systemctl stop "$UNIDAD" 2> /dev/null || true
  for _ in 1 2 3 4 5 6 7 8 9 10; do systemctl is-active --quiet "$UNIDAD" || break; sleep 1; done
  ! systemctl is-active --quiet "$UNIDAD" || die "No se pudo detener el servicio; no se volcó ni se cambió nada."
  RESPALDO="$RESP/$(date -u +%Y%m%d-%H%M%S)-v$VERSION_INSTALADA.sql.gz"
  if ! volcar_base "$MY_MIG" "$DUMP_MYSQL" "$BASE" "$RESPALDO"; then
    systemctl start "$UNIDAD" 2> /dev/null || true
    esperar_salud_interna 90 || aviso "El servicio no volvió a responder la salud tras el respaldo fallido; revise 'journalctl -u $UNIDAD'."
    die "No se pudo hacer el respaldo previo; no se cambió nada."
  fi
  act_volcado_integro "$RESPALDO" || { rm -f "$RESPALDO"; systemctl start "$UNIDAD" 2> /dev/null || true; die "El respaldo previo no quedó íntegro (gzip -t o falta '-- Dump completed'); no se cambió nada."; }
  ACT_FILAS_ANTES="$(mysql_mig -N -e "SELECT COUNT(*) FROM core_migracion" "$BASE" 2> /dev/null || true)"
  info "Respaldo previo: $RESPALDO"
  # 5. Centinela y marca, antes de mover nada. VERSION nunca se mueve: sin ella instalar.sh tomaría esto por una instalación nueva.
  # Orden (IT-716, revisión): primero la HUELLA anterior se guarda aparte, luego el centinela y al final la marca. Así no existe el estado «marca con
  # HUELLA vieja» (repetir la misma versión entraría como «igual» sin recuperar): con el centinela y sin marca todavía no se movió nada, y repetir la
  # versión nueva lo continúa con la HUELLA guardada; repetir la anterior sale con 3.
  rm -rf "$PREVIA_DIR"
  act_poner "$ACT_HUELLA_PREVIA" "$ACT_PREVIA_HUELLA" || die "No se pudo guardar la HUELLA anterior; no se cambió nada."
  act_poner "$CARPETA/HUELLA" "actualizacion-en-curso" || die "No se pudo escribir el centinela en HUELLA."
  ( umask 077; act_poner "$MARCA" "PREVIA=$VERSION_INSTALADA
PREVIA_HUELLA=$ACT_PREVIA_HUELLA
DESTINO=$VERSION
RESPALDO=$RESPALDO" ) || die "No se pudo escribir la marca de actualización; no se movió ningún archivo."
  # 6. Archivos, parámetros, entorno, migrar, arranque y verificación; en un subshell con -e, para que cualquier falla (también un die) lleve a volver atrás.
  set +e; ( set -e; act_aplicar ); rc=$?; set -e
  if [ "$rc" -ne 0 ]; then
    journalctl -u "$UNIDAD" -n 40 --no-pager >&2 || true
    info "La actualización falló: se restaura el respaldo previo y la versión $VERSION_INSTALADA."
    act_volver_atras volver-atras "La actualización a $VERSION falló y se restauró la versión $VERSION_INSTALADA con su base. La base que había antes de volver atrás quedó en @BASE@."
  fi
  # 7. Al terminar bien: HUELLA nueva, quitar la marca y VERSION nueva, en ese orden.
  act_poner "$CARPETA/HUELLA" "$HUELLA" || die "No se pudo anotar la HUELLA nueva."
  rm -f "$MARCA" "$ACT_HUELLA_PREVIA"; act_sync "$CARPETA"
  act_poner "$CARPETA/VERSION" "$VERSION" || die "No se pudo anotar la versión nueva."
  info "Actualización a $VERSION terminada."
  conservar_previos "$RESP" "$RESPALDO" > /dev/null || aviso "No se pudieron depurar los respaldos previos de $RESP."
  exec 8>&-
  # Avisos y llamadas a IT-717 (si sus archivos están en el paquete).
  [ "$CERT_MODO" != archivo ] || aviso "Certificado de PRUEBA (--certificado-archivo): no es para producción; las sucursales lo rechazarán."
  if [ -s "$ARCHIVO_FIRMA" ] && [ ! -e "$CONF/firma-copias-confirmadas" ]; then
    aviso "No se confirmaron las copias de la clave de firma (COPIAS HECHAS). Al actualizar no se pide la ceremonia; hágala con el instalador de la misma versión."
  fi
  revisar_ssh_y_actualizaciones
  if [ -n "$RESP_DESTINO" ]; then
    if [ -f "$PAQUETE/lib/respaldo-remoto.sh" ]; then
      # shellcheck source=/dev/null
      . "$PAQUETE/lib/respaldo-remoto.sh"
      configurar_respaldo_remoto || aviso "El respaldo remoto no quedó configurado."
    else
      aviso "El respaldo remoto ($RESP_DESTINO) necesita lib/respaldo-remoto.sh (IT-717), que este paquete aún no trae."
    fi
  else
    aviso "Sin destino de respaldo (--respaldo-destino): no hay respaldo programado."
  fi
  if [ -f "$PAQUETE/lib/alerta-certificado.sh" ]; then
    # shellcheck source=/dev/null
    . "$PAQUETE/lib/alerta-certificado.sh"
    configurar_alerta_certificado || aviso "La alerta de vencimiento del certificado no quedó configurada."
  fi
  configurar_renovacion_certificado || aviso "La renovación diaria del certificado no quedó programada."   # IT-1266: solo en red local
  info "Central actualizado de $VERSION_INSTALADA a $VERSION: https://$DOMINIO (salud y portal responden). Certificado vence: $(vencimiento_certificado || true)."
  if [ ${#AVISOS[@]} -gt 0 ]; then
    info "Terminó con ${#AVISOS[@]} aviso(s): revíselos arriba."
    return 4
  fi
  return 0
}
# Los pasos que cambian algo; corren con -e en un subshell (ver actualizar_central).
act_aplicar() {
  act_mover_archivos
  escribir_si_cambia "$PARAMETROS" 600 root:root "$(act_texto_parametros)" || true
  escribir_entorno
  escribir_comando
  escribir_unidad || true
  # IT-735: con el servicio detenido, el endurecimiento de MySQL se reaplica y MySQL solo reinicia si cambió. Caddy lo reaplica instalar_caddy.
  if [ "$MYSQL_MODO" = instalar ]; then endurecer_mysql "$MY_MIG" || true; fi
  info "Aplicando las migraciones (comando migrar)"
  "$CARPETA/comando.sh" migrar < /dev/null > "$TMP_MYSQL/migrar.txt" 2>&1 || { tail -15 "$TMP_MYSQL/migrar.txt" >&2; registrar "migrar falló"; exit 1; }
  registrar "migrar: $(tail -1 "$TMP_MYSQL/migrar.txt")"
  systemctl enable "$UNIDAD" > /dev/null 2>&1
  systemctl start "$UNIDAD"
  [ "$RED" != local ] || [ "$CERT_MODO" = archivo ] || preparar_red_local   # IT-1264: conserva la autoridad; solo emite si falta o vence
  instalar_caddy
  verificar_instalacion || exit 1
}
