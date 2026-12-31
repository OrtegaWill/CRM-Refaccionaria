#!/usr/bin/env bash
# Autoridad propia del central en red local (IT-1264; enmienda de SPEC-INS-002 §3.1, DEC-342). Se carga con "source" desde instalar.sh y lib/actualizar.sh.
# Usa del instalador: PKI, SEC, DOMINIO, IP_CENTRAL, USUARIO_CADDY, info/die. La autoridad limita nombres: SOLO el nombre del central y, si se dio
# --ip, solo esa IP (si no, todas las IPv4 e IPv6 quedan excluidas). La llave de la autoridad es de root, 600, y ni Caddy ni el servicio la leen (CA-22).
# Las rutas se calculan al usarlas: PKI y SEC los define el instalador después de cargar esta biblioteca.
aut_rutas() { AUT_CERT="$PKI/autoridad-central.crt"; AUT_LLAVE="$SEC/autoridad/autoridad-central.llave"; }
AUT_VIGENCIA_DIAS=3650; CERT_VIGENCIA_DIAS=90; CERT_RENOVAR_ANTES_DIAS=30

# aut_restricciones DOMINIO IP: el texto de la restricción de nombres (crítica) en la sintaxis de OpenSSL.
aut_restricciones() {
  # «permitted;DNS:nombre» admite también sus subdominios; el «excluded;DNS:.nombre» los quita: solo el nombre exacto.
  local r="permitted;DNS:$1, excluded;DNS:.$1"
  if [ -n "${2:-}" ]; then
    r="$r, permitted;IP:$2/255.255.255.255, excluded;IP:0:0:0:0:0:0:0:0/0:0:0:0:0:0:0:0"
  else
    r="$r, excluded;IP:0.0.0.0/0.0.0.0, excluded;IP:0:0:0:0:0:0:0:0/0:0:0:0:0:0:0:0"
  fi
  printf '%s' "$r"
}

# autoridad_admite DOMINIO IP: 0 si la autoridad guardada admite exactamente ese nombre y esa IP (o ninguna IP); 1 si no.
autoridad_admite() {
  aut_rutas
  local texto; texto="$(openssl x509 -in "$AUT_CERT" -noout -ext nameConstraints 2> /dev/null)" || return 1
  grep -oE 'DNS:[^ ,]+' <<< "$texto" | grep -qxF "DNS:$1" || return 1   # comparación literal: el nombre no se usa como expresión regular
  grep -oE 'DNS:[^ ,]+' <<< "$texto" | grep -qxF "DNS:.$1" || return 1
  if [ -n "${2:-}" ]; then
    grep -qF "IP:$2/255.255.255.255" <<< "$texto" || return 1
  else
    grep -qF "IP:0.0.0.0/0.0.0.0" <<< "$texto" || return 1
    ! grep -qE "IP:[0-9]+\.[0-9]+\.[0-9]+\.[0-9]+/255\.255\.255\.255" <<< "$texto" || return 1
  fi
  grep -qiE "IP:(0:0:0:0:0:0:0:0|::)/" <<< "$texto"
}

# autoridad_generar CERT LLAVE: crea una autoridad (RSA 3072, 10 años, pathlen 0, solo serverAuth, restricción de nombres crítica) en esas dos rutas.
autoridad_generar() {
  local cert="$1" llave="$2" tmp; tmp="$(mktemp -d)"; chmod 700 "$tmp"
  install -d -m 700 -o root -g root "$(dirname "$llave")"
  ( umask 077; openssl genrsa -out "$tmp/llave" 3072 2> /dev/null ) || { rm -rf "$tmp"; die "No se pudo generar la llave de la autoridad del central."; }
  cat > "$tmp/aut.cnf" <<CNF
[req]
distinguished_name = dn
prompt = no
x509_extensions = v3
[dn]
CN = Autoridad del central $DOMINIO
[v3]
basicConstraints = critical, CA:TRUE, pathlen:0
keyUsage = critical, keyCertSign, cRLSign
extendedKeyUsage = serverAuth
subjectKeyIdentifier = hash
nameConstraints = critical, $(aut_restricciones "$DOMINIO" "${IP_CENTRAL:-}")
CNF
  openssl req -x509 -new -key "$tmp/llave" -sha256 -days "$AUT_VIGENCIA_DIAS" -config "$tmp/aut.cnf" -out "$tmp/aut.crt" 2> /dev/null \
    || { rm -rf "$tmp"; die "No se pudo crear la autoridad del central."; }
  install -m 600 -o root -g root "$tmp/llave" "$llave"
  install -m 644 -o root -g root "$tmp/aut.crt" "$cert"
  rm -rf "$tmp"
}
# autoridad_crear: crea la autoridad solo si no existe.
autoridad_crear() {
  aut_rutas
  [ -s "$AUT_CERT" ] && [ -s "$AUT_LLAVE" ] && return 0
  autoridad_generar "$AUT_CERT" "$AUT_LLAVE"
  info "Autoridad propia del central creada (vale 10 años y solo para este nombre)."
}

# Rotación de la autoridad (IT-1266, CA-20; enmienda §4.1), en dos pasos para no cortar: --preparar-autoridad crea la SIGUIENTE (misma restricción de nombres) y muestra su
# huella; se agrega en cada sucursal con confiar-central; --activar-autoridad empieza a usarla. Al final, confiar-central --quitar <huella> retira la anterior.
aut_rutas_siguiente() { AUT_SIG_CERT="$PKI/autoridad-central-siguiente.crt"; AUT_SIG_LLAVE="$SEC/autoridad/siguiente/autoridad-central.llave"; }
autoridad_preparar_siguiente() {
  aut_rutas; aut_rutas_siguiente
  [ -s "$AUT_CERT" ] && [ -s "$AUT_LLAVE" ] || die "Este central no tiene autoridad propia: no hay nada que rotar."
  if [ -s "$AUT_SIG_CERT" ] && [ -s "$AUT_SIG_LLAVE" ]; then info "Ya hay una autoridad siguiente preparada (no se crea otra)."
  else
    autoridad_generar "$AUT_SIG_CERT" "$AUT_SIG_LLAVE"
    info "Autoridad siguiente preparada (vale 10 años y solo para este nombre). Todavía NO se usa."
  fi
  echo "Huella SHA-256 de la autoridad SIGUIENTE (entréguela por otro medio; agréguela en cada sucursal con confiar-central y luego active con --activar-autoridad):"
  autoridad_huella_de "$AUT_SIG_CERT" | sed 's/^/  /'
}
autoridad_activar_siguiente() {
  aut_rutas; aut_rutas_siguiente
  [ -s "$AUT_SIG_CERT" ] && [ -s "$AUT_SIG_LLAVE" ] || return 3   # sin prepararla no se activa
  [ -s "$AUT_CERT" ] && [ -s "$AUT_LLAVE" ] || die "Falta la autoridad actual o su llave: no se cambió nada."
  local ant_dir="$SEC/autoridad/anterior"
  install -d -m 700 -o root -g root "$ant_dir"
  # La anterior se conserva (para volver atrás y para quitarla en las sucursales): se copia ANTES de los mv. Si algo se corta entre los cuatro mv, la autoridad actual puede
  # quedar con la llave de una y el certificado de otra, y NADA lo repara solo: se restaura a mano desde pki/autoridad-central-anterior.crt y secretos/autoridad/anterior/.
  cp -p "$AUT_CERT" "$PKI/autoridad-central-anterior.crt"; cp -p "$AUT_LLAVE" "$ant_dir/autoridad-central.llave"
  mv -f "$AUT_SIG_LLAVE" "$AUT_LLAVE.nueva" && mv -f "$AUT_SIG_CERT" "$AUT_CERT.nueva" && mv -f "$AUT_LLAVE.nueva" "$AUT_LLAVE" && mv -f "$AUT_CERT.nueva" "$AUT_CERT"
  rmdir "$(dirname "$AUT_SIG_LLAVE")" 2> /dev/null || true
  certificado_emitir
  info "Autoridad nueva activa: el certificado del central ya lo firma ella."
}
autoridad_huella_de() {  # CERT: huella en renglones de ocho pares
  openssl x509 -in "$1" -noout -fingerprint -sha256 2> /dev/null | cut -d= -f2 | awk -F: '{ for (i = 1; i <= NF; i++) { printf "%s%s", $i, (i % 8 == 0 ? "\n" : (i == NF ? "\n" : ":")) } }'
}

# certificado_vigente: 0 si el certificado del servidor existe, lo firmó esta autoridad, cubre el nombre (y la IP) y le quedan más de 30 días.
certificado_vigente() {
  aut_rutas
  local crt="$PKI/central.crt"
  [ -s "$crt" ] && [ -s "$SEC/certificado.llave" ] || return 1
  # IT-1266: la llave debe ser la pareja del certificado (una renovación cortada entre los dos cambios dejaría un par roto: se vuelve a emitir)
  [ "$(openssl x509 -in "$crt" -noout -pubkey 2> /dev/null | sha256sum)" = "$(openssl pkey -in "$SEC/certificado.llave" -pubout 2> /dev/null | sha256sum)" ] || return 1
  openssl verify -CAfile "$AUT_CERT" "$crt" > /dev/null 2>&1 || return 1
  openssl x509 -in "$crt" -noout -checkend $((CERT_RENOVAR_ANTES_DIAS * 86400)) > /dev/null 2>&1 || return 1
  openssl x509 -in "$crt" -noout -checkhost "$DOMINIO" 2> /dev/null | grep -q 'does match' || return 1
  [ -z "${IP_CENTRAL:-}" ] || openssl x509 -in "$crt" -noout -checkip "$IP_CENTRAL" 2> /dev/null | grep -q 'does match' || return 1
  return 0
}

# certificado_emitir: certificado del servidor de 90 días, firmado por la autoridad; su llave queda 640 de root y del grupo de Caddy.
certificado_emitir() {
  aut_rutas
  local tmp san; tmp="$(mktemp -d)"; chmod 700 "$tmp"
  san="DNS:$DOMINIO"; [ -z "${IP_CENTRAL:-}" ] || san="$san,IP:$IP_CENTRAL"
  ( umask 077; openssl ecparam -name prime256v1 -genkey -noout -out "$tmp/llave" 2> /dev/null ) || { rm -rf "$tmp"; die "No se pudo generar la llave del certificado."; }
  openssl req -new -key "$tmp/llave" -subj "/CN=$DOMINIO" -out "$tmp/solicitud" 2> /dev/null || { rm -rf "$tmp"; die "No se pudo preparar la solicitud del certificado."; }
  cat > "$tmp/ext.cnf" <<CNF
subjectAltName = $san
basicConstraints = critical, CA:FALSE
keyUsage = critical, digitalSignature
extendedKeyUsage = serverAuth
CNF
  openssl x509 -req -in "$tmp/solicitud" -CA "$AUT_CERT" -CAkey "$AUT_LLAVE" -CAcreateserial -CAserial "$tmp/serie" -days "$CERT_VIGENCIA_DIAS" -sha256 \
    -extfile "$tmp/ext.cnf" -out "$tmp/servidor.crt" 2> /dev/null || { rm -rf "$tmp"; die "No se pudo emitir el certificado del central."; }
  # IT-1266 (CA-19): antes de cambiar nada se comprueba el nuevo contra la autoridad y que la llave es su pareja; luego se escriben junto a los vigentes y se
  # cambian con mv (atómico): si algo falla antes, el certificado vigente queda intacto. Un corte entre los dos mv lo corrige certificado_vigente (par roto).
  openssl verify -CAfile "$AUT_CERT" -purpose sslserver "$tmp/servidor.crt" > /dev/null 2>&1 || { rm -rf "$tmp"; die "El certificado emitido no valida con la autoridad: no se cambió nada."; }
  [ "$(openssl x509 -in "$tmp/servidor.crt" -noout -pubkey | sha256sum)" = "$(openssl pkey -in "$tmp/llave" -pubout | sha256sum)" ] || { rm -rf "$tmp"; die "La llave emitida no es la pareja del certificado: no se cambió nada."; }
  install -m 640 -o root -g "$USUARIO_CADDY" "$tmp/llave" "$SEC/certificado.llave.nueva" && install -m 644 -o root -g root "$tmp/servidor.crt" "$PKI/central.crt.nuevo" \
    || { rm -rf "$tmp" "$SEC/certificado.llave.nueva" "$PKI/central.crt.nuevo"; die "No se pudo escribir el certificado nuevo: no se cambió nada."; }
  mv -f "$SEC/certificado.llave.nueva" "$SEC/certificado.llave" && mv -f "$PKI/central.crt.nuevo" "$PKI/central.crt"
  rm -rf "$tmp"
  info "Certificado del central emitido (90 días)."
}

# configurar_renovacion_certificado: la tarea diaria de renovación (solo en red local; en publico Caddy renueva con ACME y se quita lo que hubiera).
configurar_renovacion_certificado() {
  local unidad temporizador recargar=0 s="/etc/systemd/system/$SERVICIO-renovar-certificado"
  if [ "${RED:-}" != local ]; then
    if [ -e "$s.timer" ] || [ -e "$s.service" ]; then
      systemctl disable --now "$SERVICIO-renovar-certificado.timer" > /dev/null 2>&1 || true
      rm -f "$s.timer" "$s.service"; systemctl daemon-reload; systemctl reset-failed "$SERVICIO-renovar-certificado.service" > /dev/null 2>&1 || true
      info "Red pública: se quitó la renovación diaria del certificado propio."
    fi
    return 0
  fi
  [ -f "$CARPETA/renovar-certificado-central.sh" ] || { aviso "Falta $CARPETA/renovar-certificado-central.sh: el paquete no trae la renovación del certificado."; return 1; }
  unidad="$(llenar "$PAQUETE/plantillas/renovar-certificado-central.service" "SERVICIO=$SERVICIO" "CARPETA=$CARPETA" "UNIDAD_CADDY=$UNIDAD_CADDY")"
  temporizador="$(llenar "$PAQUETE/plantillas/renovar-certificado-central.timer" "SERVICIO=$SERVICIO")"
  escribir_si_cambia "$s.service" 644 root:root "$unidad" && recargar=1
  escribir_si_cambia "$s.timer" 644 root:root "$temporizador" && recargar=1
  [ "$recargar" = 0 ] || systemctl daemon-reload
  systemctl enable "$SERVICIO-renovar-certificado.timer" > /dev/null 2>&1
  if [ "$recargar" = 1 ] || ! systemctl is-active --quiet "$SERVICIO-renovar-certificado.timer"; then systemctl restart "$SERVICIO-renovar-certificado.timer"; fi
  info "Renovación diaria del certificado propio (con menos de 30 días emite otro de 90)."
  return 0
}

# preparar_red_local: autoridad y certificado, sin tocar lo que ya sirve. Repetir el instalador no cambia archivos ni llaves.
preparar_red_local() {
  autoridad_crear
  certificado_vigente || certificado_emitir
}

# aviso_llave_autoridad: el aviso de P-4 (RL-5, CA-23) que sale al configurar el respaldo y cuando falta su destino, solo en red local.
aviso_llave_autoridad() {
  printf '%s' "La llave de la autoridad de este central (secretos/autoridad/autoridad-central.llave) va en el respaldo cifrado: la pérdida de esa llave, o del respaldo y su clave, obliga a reinstalar la confianza en todas las sucursales."
}

# autoridad_huella: huella SHA-256 del certificado de la autoridad, en cuatro renglones de ocho pares (para dictarla).
autoridad_huella() {
  aut_rutas
  openssl x509 -in "$AUT_CERT" -noout -fingerprint -sha256 2> /dev/null | cut -d= -f2 | awk -F: '{ for (i = 1; i <= NF; i++) { printf "%s%s", $i, (i % 8 == 0 ? "\n" : (i == NF ? "\n" : ":")) } }'
}
mostrar_autoridad() {
  aut_rutas
  echo "Autoridad del central: $AUT_CERT"
  echo "Huella SHA-256 (entréguela por otro medio que el archivo; no se descarga del propio central):"
  autoridad_huella | sed 's/^/  /'
}
