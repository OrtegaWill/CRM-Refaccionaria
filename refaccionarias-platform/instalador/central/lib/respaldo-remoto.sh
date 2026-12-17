#!/usr/bin/env bash
# Respaldo remoto del central (SPEC-INS-002 §2.1, IT-717). Se carga con "source" desde instalar.sh (y desde respaldo.sh para la instantánea).
# Reglas: configurar_respaldo_remoto devuelve distinto de 0 ante un destino malo y NUNCA hace exit (instalar.sh lo toma como aviso);
# la clave de recuperación se muestra una sola vez, con printf a la terminal, y nunca con info (que escribe el registro).

# destino_respaldo_valido RUTA: 0 si sirve; si no, da un aviso con la causa y devuelve 1. No cambia nada.
destino_respaldo_valido() {
  local d="$1"
  [[ "$d" != *' '* ]] || { aviso "El destino del respaldo no puede llevar espacios (una unidad de systemd no los admite): '$d'."; return 1; }
  [[ "$d" =~ ^/[A-Za-z0-9_./-]+$ ]] || { aviso "El destino del respaldo debe ser una ruta absoluta con letras, números y . _ / -: '$d'."; return 1; }
  ruta_normal "$d" || { aviso "El destino del respaldo no admite '.', '..' ni '//': '$d'."; return 1; }
  [ -d "$d" ] || { aviso "El destino del respaldo no existe o no es una carpeta ya montada: '$d'. El instalador no monta nada."; return 1; }
  ! camino_con_enlaces "$d" || { aviso "Un componente del destino del respaldo es un enlace simbólico: '$d'."; return 1; }
  [[ "$d/" != "$CARPETA/"* ]] || { aviso "El destino del respaldo no puede estar dentro de $CARPETA."; return 1; }
  local prueba
  prueba="$(mktemp "$d/.prueba-escritura.XXXXXX" 2> /dev/null)" || { aviso "root no puede escribir en el destino del respaldo: '$d'."; return 1; }
  rm -f "$prueba"
  if mismo_volumen "$d" "$CARPETA"; then
    aviso "El destino del respaldo está en el mismo sistema de archivos que $CARPETA (¿falta montar la unidad remota?): '$d'."
    return 1
  fi
  return 0
}

configurar_respaldo_remoto() {
  local d="$RESP_DESTINO" cambio=0 clave conf unidad temporizador recargar=0
  destino_respaldo_valido "$d" || return 1
  if [ ! -f "$CARPETA/respaldo.sh" ]; then
    aviso "Falta $CARPETA/respaldo.sh: el paquete no trae el respaldo."
    return 1
  fi
  if [ ! -s "$SEC/respaldo.clave" ]; then
    clave="$(clave_nueva)"
    ( umask 077; printf '%s' "$clave" > "$SEC/respaldo.clave" )
    chown root:root "$SEC/respaldo.clave"; chmod 600 "$SEC/respaldo.clave"
    cambio=1
    # Solo a la terminal, una vez: nada de info ni registrar (escriben registro/).
    printf '\n== CLAVE DE RECUPERACIÓN DE LOS RESPALDOS (se muestra una sola vez; no se guarda en el registro) ==\n' >&2
    printf '   %s\n' "$(clave_para_mostrar "$clave")" >&2
    printf 'Guárdela FUERA de este servidor. Sin ella un respaldo no se restaura en otro equipo.\n' >&2
    printf 'El respaldo incluye las llaves del portal (la llave de cifrado del portal y la clave adicional): quien tenga la clave y el archivo puede leerlas.\n' >&2
    clave=""
  fi
  conf="SERVICIO=$SERVICIO
BASE=$BASE
DESTINO=$d
DIAS=$RESP_DIAS
MYSQL_ANF=$MYSQL_ANF
MYSQL_PUERTO=$MYSQL_PUERTO"
  escribir_si_cambia "$CONF/respaldo.conf" 600 root:root "$conf" && cambio=1
  unidad="$(llenar "$PAQUETE/plantillas/respaldo.service" "SERVICIO=$SERVICIO" "CARPETA=$CARPETA" "DESTINO=$d" "UNIDAD=$UNIDAD")"
  temporizador="$(llenar "$PAQUETE/plantillas/respaldo.timer" "SERVICIO=$SERVICIO" "HORA=$RESP_HORA")"
  escribir_si_cambia "/etc/systemd/system/$SERVICIO-respaldo.service" 644 root:root "$unidad" && recargar=1
  escribir_si_cambia "/etc/systemd/system/$SERVICIO-respaldo.timer" 644 root:root "$temporizador" && recargar=1
  [ "$recargar" = 0 ] || { systemctl daemon-reload; cambio=1; }
  systemctl enable "$SERVICIO-respaldo.timer" > /dev/null 2>&1
  if [ "$recargar" = 1 ] || ! systemctl is-active --quiet "$SERVICIO-respaldo.timer"; then systemctl restart "$SERVICIO-respaldo.timer"; fi
  info "Respaldo diario a las $RESP_HORA en $d, conservado $RESP_DIAS días."
  # En una instalación nueva todavía no hay VERSION (se anota al final): el primer respaldo se hace al repetir el instalador o a mano.
  if [ "$cambio" = 1 ] && [ -f "$CARPETA/VERSION" ]; then
    info "Haciendo el primer respaldo para comprobar el destino y la clave."
    "$CARPETA/respaldo.sh" || aviso "El primer respaldo falló: corrija el destino y pruebe con $CARPETA/respaldo.sh."
  fi
  return 0
}

# combinar_instantaneas ANTES DESPUES: imprime, por sucursal, el MÍNIMO de recibido_hasta de las dos lecturas, solo si la época es la misma en ambas
# (D-2). Formato de cada archivo: SUCURSAL(32 hexadecimales)<TAB>época<TAB>recibido_hasta. Los números se comparan como cadenas (longitud y luego
# orden) para no perder precisión por encima de 2^53.
combinar_instantaneas() {
  awk -F'\t' '
    function menor(a, b) { a = a ""; b = b ""; if (length(a) != length(b)) return (length(a) < length(b)) ? a : b; return (a < b) ? a : b }
    NR == FNR { epoca[$1] = $2 ""; recibido[$1] = $3 ""; next }
    ($1 in epoca) && (epoca[$1] == ($2 "")) { print $1 "\t" $2 "\t" menor(recibido[$1], $3) }
  ' "$1" "$2"
}
