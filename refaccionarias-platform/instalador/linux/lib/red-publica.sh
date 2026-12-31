#!/usr/bin/env bash
# Funciones del modo --red publico de la sucursal (IT-1268; enmienda de SPEC-INS-001, DEC-342 §6). Se carga con "source"; no se ejecuta.
# Nada de aquí escribe en el sistema: solo comprueba y devuelve 0 (sí) o distinto de 0 (no), y dice la causa por la salida estándar.
# Regla: ninguna comprobación tiene una opción que la salte (CA-33). Las pruebas la satisfacen con un equipo que de verdad la cumple.

# ---------------------------------------------------------------- lista de IP o rangos permitidos (--permitir-desde)
# Una lista separada por comas de IPv4/IPv6, con o sin prefijo. Nunca admite todo internet: ni 0.0.0.0/0 ni ::/0 (ni una dirección "cero" con
# cualquier prefijo menor que 8 en IPv4 o 16 en IPv6, que equivalen a abrir media internet).
rp_ipv4_valida() {  # a.b.c.d[/n]
  local d="$1" p="" o IFS=.
  [[ "$d" == */* ]] && { p="${d#*/}"; d="${d%/*}"; }
  [[ "$d" =~ ^[0-9]{1,3}(\.[0-9]{1,3}){3}$ ]] || return 1
  for o in $d; do [ "$((10#$o))" -le 255 ] || return 1; done
  [ -z "$p" ] || { [[ "$p" =~ ^[0-9]{1,2}$ ]] && [ "$((10#$p))" -le 32 ]; }
}
rp_ipv6_valida() {  # direcciones IPv6 con o sin prefijo; solo caracteres y estructura sensatos (la validación fina la hace el cortafuegos)
  local d="$1" p=""
  [[ "$d" == */* ]] && { p="${d#*/}"; d="${d%/*}"; }
  [[ "$d" == *:* ]] && [[ "$d" =~ ^[0-9A-Fa-f:]+$ ]] || return 1
  [[ "$d" != *:::* ]] || return 1
  [ "$(grep -o '::' <<< "$d" | wc -l)" -le 1 ] || return 1
  [ -z "$p" ] || { [[ "$p" =~ ^[0-9]{1,3}$ ]] && [ "$((10#$p))" -le 128 ]; }
}
rp_demasiado_amplia() {  # 0 si el rango deja entrar a (casi) todo internet
  local d="$1" p=""
  [[ "$d" == */* ]] && { p="${d#*/}"; d="${d%/*}"; }
  # Por la longitud del prefijo, con CUALQUIER dirección (203.0.113.7/0 o 128.0.0.0/1 abren media internet igual que 0.0.0.0/0): IPv4 < 8, IPv6 < 16.
  # Sin prefijo, solo se rechaza la dirección «cero» (0.0.0.0, ::).
  if [[ "$d" == *:* ]]; then
    if [ -n "$p" ]; then [ "$((10#$p))" -lt 16 ]; else [[ "$d" =~ ^(0*:)+0*$ || "$d" == "::" ]]; fi
  else
    if [ -n "$p" ]; then [ "$((10#$p))" -lt 8 ]; else [[ "$d" =~ ^0+(\.0+){3}$ ]]; fi
  fi
}
# Imprime una IP o rango por línea, sin espacios, si TODA la lista es válida y acotada. Si no, no imprime nada, dice por qué en la salida de
# error y devuelve 1 (vacía), 2 (mal formada) o 3 (demasiado amplia).
rp_lista_permitida() {
  local lista="$1" e ok=0 salida=""
  [ -n "${lista//[[:space:],]/}" ] || { echo "la lista está vacía" >&2; return 1; }
  IFS=',' read -ra elementos <<< "$lista"
  for e in "${elementos[@]}"; do
    e="$(printf '%s' "$e" | tr -d '[:space:]')"; [ -n "$e" ] || continue
    if rp_ipv4_valida "$e" || rp_ipv6_valida "$e"; then :; else echo "'$e' no es una IP ni un rango (use 203.0.113.7, 198.51.100.0/24 o 2001:db8::/32)" >&2; return 2; fi
    if rp_demasiado_amplia "$e"; then echo "'$e' deja entrar a todo internet; la lista debe nombrar solo las IP o los rangos que de verdad necesitan entrar" >&2; return 3; fi
    salida="$salida$e"$'\n'; ok=1
  done
  [ "$ok" = 1 ] || { echo "la lista está vacía" >&2; return 1; }
  printf '%s' "$salida"
}

# ---------------------------------------------------------------- direcciones del equipo y del dominio
rp_ip_es_privada() {
  local a b c d; IFS=. read -r a b c d <<< "$1"
  [[ "$a$b$c$d" =~ ^[0-9]+$ ]] || return 1
  [ "$a" -eq 10 ] && return 0
  [ "$a" -eq 172 ] && [ "$b" -ge 16 ] && [ "$b" -le 31 ] && return 0
  [ "$a" -eq 192 ] && [ "$b" -eq 168 ] && return 0
  [ "$a" -eq 100 ] && [ "$b" -ge 64 ] && [ "$b" -le 127 ] && return 0
  return 1
}
rp_ip_es_publica() {  # ni privada, ni de loopback, ni de enlace local, ni IPv6 local
  local ip="$1"
  [[ "$ip" == *:* ]] && { [[ "$ip" =~ ^(::1|[fF][cCdD]|[fF][eE]80) ]] && return 1; return 0; }
  rp_ip_es_privada "$ip" && return 1
  [[ "$ip" =~ ^(127\.|169\.254\.|0\.) ]] && return 1
  return 0
}
rp_direcciones_locales() { ip -o addr show 2> /dev/null | awk '{print $4}' | cut -d/ -f1; }
# 0 si algún IP del nombre es de ESTE equipo y es pública.
rp_dominio_resuelve_a_ip_publica_aqui() {
  local ip locales; locales="$(rp_direcciones_locales)"
  for ip in $(getent ahosts "$1" | awk '{print $1}' | sort -u); do
    grep -qxF "$ip" <<< "$locales" && rp_ip_es_publica "$ip" && return 0
  done
  return 1
}
rp_dominio_resuelve_aqui() {  # 0 si algún IP del nombre es de este equipo (pública o no)
  local ip locales; locales="$(rp_direcciones_locales)"
  for ip in $(getent ahosts "$1" | awk '{print $1}' | sort -u); do grep -qxF "$ip" <<< "$locales" && return 0; done
  return 1
}
rp_dominio_valido() {  # un solo nombre de dominio con al menos un punto; ni IP, ni localhost, ni .local, ni comodines, ni comas
  local d="$1"
  [[ "$d" =~ ^[A-Za-z0-9]([A-Za-z0-9-]{0,61}[A-Za-z0-9])?(\.[A-Za-z0-9]([A-Za-z0-9-]{0,61}[A-Za-z0-9])?)+$ ]] || return 1
  [[ "$d" =~ ^[0-9.]+$ ]] && return 1
  [[ "${d,,}" == localhost || "${d,,}" == *.localhost || "${d,,}" == *.local ]] && return 1
  return 0
}
rp_correo_valido() { [[ "$1" =~ ^[A-Za-z0-9._%+-]+@[A-Za-z0-9-]+(\.[A-Za-z0-9-]+)+$ ]]; }

# ---------------------------------------------------------------- cortafuegos (SPEC-INS-001 §5: se niega si no cumple; el instalador no lo activa)
# rp_cortafuegos_comprobar PUERTO: imprime la causa y devuelve 1 si el cortafuegos no está activo y negando por omisión (IPv4 e IPv6), o si ya hay
# una regla que abre el puerto a todos. De momento solo se admite ufw (el de Ubuntu); con firewalld, nftables o iptables a mano no se puede
# garantizar y se niega, diciéndolo.
rp_cortafuegos_comprobar() {
  local puerto="$1" estado v6 linea to from base
  command -v ufw > /dev/null 2>&1 || { echo "no hay ufw; en publico solo se admite ufw (firewalld, nftables o iptables a mano no se pueden comprobar)" >&2; return 1; }
  estado="$(ufw status verbose 2> /dev/null || true)"
  grep -q '^Status: active' <<< "$estado" || { echo "ufw está instalado pero apagado" >&2; return 1; }
  grep -Eq '^Default: deny \(incoming\)' <<< "$estado" || { echo "ufw no niega por omisión la entrada (Default: deny (incoming))" >&2; return 1; }
  v6="$(sed -n 's/^IPV6=//p' /etc/default/ufw 2> /dev/null | head -1 | tr -d '"[:space:]')"
  [ "${v6,,}" = yes ] || { echo "ufw no cubre IPv6 (falta IPV6=yes en /etc/default/ufw): una IP fuera de la lista entraría por IPv6" >&2; return 1; }
  # Reglas de entrada que dejan pasar a cualquiera: al puerto (solo o en rango), a todo, o por perfil de aplicación que lo incluya.
  while IFS='|' read -r to from; do
    [ -n "$to" ] || continue
    from="${from% (v6)}"; to="${to% (v6)}"
    [ "$from" = Anywhere ] || continue
    base="${to%/tcp}"; base="${base%/udp}"
    if [ "$to" = Anywhere ] || [ "$base" = "$puerto" ]; then echo "ufw ya tiene una regla que deja entrar a cualquiera: $to ALLOW Anywhere" >&2; return 1; fi
    if [[ "$base" =~ ^([0-9]+):([0-9]+)$ ]] && [ "$puerto" -ge "${BASH_REMATCH[1]}" ] && [ "$puerto" -le "${BASH_REMATCH[2]}" ] && [[ "$to" != */udp ]]; then
      echo "ufw ya tiene una regla que deja entrar a cualquiera: $to ALLOW Anywhere" >&2; return 1
    fi
    if [[ ! "$base" =~ ^[0-9:]+$ ]] && ufw app info "$base" 2> /dev/null | grep -E '^Ports?:' -A1 | tr ',' '\n' | grep -Eq "(^|[^0-9])$puerto(/tcp)?([^0-9]|\$)"; then
      echo "ufw ya tiene una regla (perfil '$base') que deja entrar a cualquiera al puerto $puerto" >&2; return 1
    fi
  done < <(ufw status 2> /dev/null | awk '
    match($0, /[ ]+(ALLOW|LIMIT)( IN)?[ ]+/) { to=substr($0,1,RSTART-1); from=substr($0,RSTART+RLENGTH); gsub(/[ ]+$/,"",to); gsub(/[ ]+$/,"",from); print to "|" from }')
  return 0
}
